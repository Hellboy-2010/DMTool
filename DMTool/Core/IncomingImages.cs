using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using IDataObject = System.Windows.IDataObject;

namespace DMTool.Core
{
    /// <summary>
    /// Holt Bilder aus Drag-and-drop und Zwischenablage: Dateien, Bilder aus dem Browser, Bildschirmausschnitte.
    /// Was keine dauerhafte Datei ist, wird im eigenen Ordner abgelegt, damit der Spielstand es wiederfindet.
    /// </summary>
    public sealed class IncomingImages
    {
        private const int MaxBytes = 100 * 1024 * 1024;
        private const string Descriptor = "FileGroupDescriptorW", Contents = "FileContents", Url = "UniformResourceLocatorW";
        private static readonly HttpClient Http = CreateClient();
        private static string Folder => Path.Combine(Settings.Folder, "Bilder");

        private readonly List<string> _files = new();
        private readonly List<byte[]> _data = new();
        private readonly List<string> _links = new();
        private byte[]? _bitmap;
        private Uri? _page;

        private static HttpClient CreateClient()
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = MaxBytes };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
            http.DefaultRequestHeaders.Accept.ParseAdd("image/png,image/jpeg,image/webp,image/*;q=0.8");
            return http;
        }

        /// <summary>Schnelle Prüfung beim Ziehen, ohne die Daten abzurufen.</summary>
        public static bool MayContainImage(IDataObject data) =>
            new[] { Descriptor, Url, DataFormats.Html, "PNG", DataFormats.Bitmap, DataFormats.Dib }.Any(f => data.GetDataPresent(f));

        /// <summary>Liest alles Nötige sofort aus; die Quelle ist nach dem Ablegen nicht mehr erreichbar.</summary>
        public static IncomingImages Read(IDataObject data)
        {
            var result = new IncomingImages();
            if (Try(() => data.GetData(DataFormats.FileDrop)) is string[] files)
                result._files.AddRange(files.Where(f => MapDocument.IsMap(f) && File.Exists(f)));
            if (result._files.Count > 0) return result;

            // Der Browser liefert das Originalbild als "virtuelle Datei"
            if (Has(data, Descriptor) && Try(() => ReadFileContents(data)) is { Length: > 0 } content) result._data.Add(content);
            if (Try(() => data.GetData("PNG")) is MemoryStream png) result._data.Add(png.ToArray());

            if (Try(() => data.GetData(DataFormats.Html)) is string html)
            {
                var image = Regex.Match(html, @"<img\b[^>]*?\bsrc\s*=\s*(?:""([^""]+)""|'([^']+)')", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (image.Success) result._links.Add(WebUtility.HtmlDecode(image.Groups[1].Value + image.Groups[2].Value));
            }
            if (Try(() => data.GetData(Url)) is MemoryStream url)
                result._links.Add(System.Text.Encoding.Unicode.GetString(url.ToArray()).Split('\0')[0]);

            if (Try(() => data.GetData(DataFormats.Bitmap)) is BitmapSource bitmap) result._bitmap = Encode(bitmap);
            return result;
        }

        public static IncomingImages FromBytes(byte[] image)
        {
            var result = new IncomingImages();
            result._data.Add(image);
            return result;
        }

        /// <param name="page">Seite, auf der das Bild steht; manche Server liefern es nur mit dieser Angabe aus.</param>
        public static IncomingImages FromLink(string link, string? page)
        {
            var result = new IncomingImages();
            result._links.Add(link);
            if (Uri.TryCreate(page, UriKind.Absolute, out var uri) && uri.Scheme is ("http" or "https")) result._page = uri;
            return result;
        }

        /// <summary>Die Zwischenablage ist oft kurz von anderen Programmen gesperrt, daher mehrere Versuche.</summary>
        public static async Task<IncomingImages> FromClipboardAsync()
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    return Clipboard.GetDataObject() is { } data ? Read(data) : new IncomingImages();
                }
                catch (COMException) when (attempt < 5)
                {
                    await Task.Delay(80);
                }
            }
        }

        /// <summary>Liefert die Pfade der Bilder; leer, wenn nichts Brauchbares dabei war.</summary>
        public async Task<List<string>> SaveAsync()
        {
            if (_files.Count > 0) return await Task.Run(() => _files.Select(KeepFile).ToList());

            // Alle Einträge beschreiben dasselbe Bild in unterschiedlicher Form: der erste lesbare gewinnt
            foreach (var bytes in _data)
                if (await Task.Run(() => Store(bytes)) is { } path) return new() { path };
            foreach (var link in _links.Distinct())
                if (await DownloadAsync(link, _page) is { } bytes && await Task.Run(() => Store(bytes)) is { } path) return new() { path };
            if (_bitmap != null && await Task.Run(() => Store(_bitmap)) is { } last) return new() { last };
            return new();
        }

        /// <summary>Räumt eigene Kopien weg, die lange nicht mehr gebraucht werden.</summary>
        public static void CleanUp(IEnumerable<string> inUse)
        {
            try
            {
                if (!Directory.Exists(Folder)) return;
                var keep = new HashSet<string>(inUse, StringComparer.OrdinalIgnoreCase);
                foreach (var file in Directory.GetFiles(Folder))
                    if (!keep.Contains(file) && File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-30)) File.Delete(file);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Aufräumen: {ex.Message}");
            }
        }

        private static async Task<byte[]?> DownloadAsync(string link, Uri? page)
        {
            try
            {
                if (link.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                {
                    int comma = link.IndexOf(',');
                    return link[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase)
                        ? Convert.FromBase64String(Uri.UnescapeDataString(link[(comma + 1)..])) : null;
                }
                if (link.StartsWith("//", StringComparison.Ordinal)) link = "https:" + link;
                if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.Referrer = page;
                using var response = await Http.SendAsync(request);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsByteArrayAsync();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"{link}: {ex.Message}");
                return null;
            }
        }

        private static string NewPath(string extension)
        {
            Directory.CreateDirectory(Folder);
            string name = $"Bild {DateTime.Now:yyyy-MM-dd HH-mm-ss}";
            for (int i = 1; ; i++)
            {
                var path = Path.Combine(Folder, name + (i > 1 ? $" ({i})" : "") + extension);
                if (!File.Exists(path)) return path;
            }
        }

        private static string? Store(byte[] bytes)
        {
            try
            {
                var decoder = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var frame = decoder.Frames[0];
                if (frame.PixelWidth < 2 || frame.PixelHeight < 2) return null; // Zählpixel
                var path = NewPath(decoder switch
                {
                    JpegBitmapDecoder => ".jpg",
                    PngBitmapDecoder => ".png",
                    GifBitmapDecoder => ".gif",
                    BmpBitmapDecoder => ".bmp",
                    _ => ".webp"
                });
                File.WriteAllBytes(path, bytes);
                return path;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Kein lesbares Bild: {ex.Message}");
                return null;
            }
        }

        // Manche Programme legen gezogene Bilder nur kurz im Temp-Ordner ab
        private static string KeepFile(string file)
        {
            try
            {
                if (!Path.GetFullPath(file).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) return file;
                var copy = NewPath(Path.GetExtension(file));
                File.Copy(file, copy);
                return copy;
            }
            catch (IOException)
            {
                return file;
            }
        }

        private static byte[] Encode(BitmapSource source)
        {
            // Bildschirmausschnitte tragen oft einen leeren Alphakanal und wären sonst unsichtbar
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0)));
            using var stream = new MemoryStream();
            png.Save(stream);
            return stream.ToArray();
        }

        private static bool Has(IDataObject data, string format) => Try(() => (object)data.GetDataPresent(format)) is true;

        private static T? Try<T>(Func<T?> read) where T : class
        {
            try { return read(); }
            catch (COMException ex) when ((uint)ex.HResult == 0x800401D0) { throw; } // Zwischenablage gesperrt
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Format nicht lesbar: {ex.Message}");
                return null;
            }
        }

        // WPF kann bei "FileContents" die Dateinummer nicht angeben, Browser verlangen sie aber
        private static byte[]? ReadFileContents(IDataObject data)
        {
            if (data is not ComDataObject com) return null;
            var format = new FORMATETC
            {
                cfFormat = (short)DataFormats.GetDataFormat(Contents).Id,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = 0,
                tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL
            };
            com.GetData(ref format, out var medium);
            try
            {
                if (medium.tymed == TYMED.TYMED_HGLOBAL)
                {
                    long size = (long)GlobalSize(medium.unionmember);
                    if (size is <= 0 or > MaxBytes) return null;
                    var bytes = new byte[size];
                    var source = GlobalLock(medium.unionmember);
                    if (source == IntPtr.Zero) return null;
                    try { Marshal.Copy(source, bytes, 0, bytes.Length); }
                    finally { GlobalUnlock(medium.unionmember); }
                    return bytes;
                }
                if (medium.tymed != TYMED.TYMED_ISTREAM) return null;

                var stream = (IStream)Marshal.GetObjectForIUnknown(medium.unionmember);
                using var target = new MemoryStream();
                var buffer = new byte[81920];
                var count = Marshal.AllocCoTaskMem(4);
                try
                {
                    while (target.Length <= MaxBytes)
                    {
                        stream.Read(buffer, buffer.Length, count);
                        int read = Marshal.ReadInt32(count);
                        if (read <= 0) break;
                        target.Write(buffer, 0, read);
                    }
                }
                finally { Marshal.FreeCoTaskMem(count); }
                return target.Length <= MaxBytes ? target.ToArray() : null;
            }
            finally
            {
                ReleaseStgMedium(ref medium);
            }
        }

        [DllImport("kernel32.dll")] private static extern nuint GlobalSize(IntPtr h);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr h);
        [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
    }
}
