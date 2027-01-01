using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DMTool.Core
{
    /// <summary>Geladene Karte: Bild, Video oder Universal-VTT-Datei.</summary>
    public sealed class MapDocument
    {
        public static readonly string[] ImageExtensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };
        public static readonly string[] VideoExtensions = { ".mp4", ".webm", ".wmv" };
        public static readonly string[] VttExtensions = { ".dd2vtt", ".uvtt", ".df2vtt" };

        private const long MaxFileSize = 500L * 1024 * 1024;
        private const long MaxPixels = 600_000_000; // rund 24000 x 24000

        private MediaPlayer? _player;

        public required string Path { get; init; }
        public required ImageSource Image { get; init; }
        public required double Width { get; init; }
        public required double Height { get; init; }
        public UniversalVtt? Vtt { get; init; }
        public string FileName => System.IO.Path.GetFileName(Path);
        public bool HasWalls => Vtt is { Walls.Count: > 0 };

        public static bool IsImage(string path) => Has(ImageExtensions, path);
        public static bool IsMap(string path) => IsImage(path) || Has(VideoExtensions, path) || Has(VttExtensions, path);
        private static bool Has(string[] list, string path) =>
            list.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

        public static async Task<MapDocument> LoadAsync(string path)
        {
            if (Has(VideoExtensions, path)) return await LoadVideoAsync(path);

            return await Task.Run(() =>
            {
                if (new FileInfo(path).Length > MaxFileSize) throw new InvalidDataException("Die Datei ist größer als 500 MB.");
                UniversalVtt? vtt = null;
                byte[] bytes;
                if (UniversalVtt.IsVttFile(path))
                {
                    using var file = File.OpenRead(path);
                    vtt = UniversalVtt.Parse(file);
                    bytes = vtt.Image;
                }
                else
                {
                    bytes = File.ReadAllBytes(path);
                }
                var image = Decode(bytes, 8192);
                return new MapDocument { Path = path, Image = image, Width = image.PixelWidth, Height = image.PixelHeight, Vtt = vtt };
            });
        }

        /// <summary>Liest ein Bild vollständig ein; die Datei bleibt danach nicht gesperrt.</summary>
        public static BitmapSource Decode(byte[] bytes, int longestSide)
        {
            var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            int width = frame.PixelWidth, height = frame.PixelHeight;
            if ((long)width * height > MaxPixels) throw new InvalidDataException($"Das Bild ist mit {width} × {height} Pixeln zu groß.");

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(bytes);
            if (Math.Max(width, height) > longestSide)
            {
                if (width >= height) image.DecodePixelWidth = longestSide;
                else image.DecodePixelHeight = longestSide;
            }
            image.EndInit();
            image.Freeze();
            return image;
        }

        private static async Task<MapDocument> LoadVideoAsync(string path)
        {
            var player = new MediaPlayer { IsMuted = true, ScrubbingEnabled = true };
            var opened = new TaskCompletionSource();
            player.MediaOpened += (_, _) => opened.TrySetResult();
            player.MediaFailed += (_, e) => opened.TrySetException(e.ErrorException ?? new InvalidDataException("Video nicht lesbar."));
            player.MediaEnded += (_, _) => { player.Position = TimeSpan.Zero; player.Play(); };
            player.Open(new Uri(System.IO.Path.GetFullPath(path)));
            player.Play();

            try
            {
                if (await Task.WhenAny(opened.Task, Task.Delay(10000)) != opened.Task)
                    throw new InvalidDataException("Windows kann dieses Video nicht öffnen. MP4 (H.264) funktioniert am zuverlässigsten.");
                await opened.Task;
                if (player.NaturalVideoWidth == 0) throw new InvalidDataException("Die Datei enthält kein Videobild.");
            }
            catch
            {
                player.Close();
                throw;
            }

            double w = player.NaturalVideoWidth, h = player.NaturalVideoHeight;
            var drawing = new DrawingGroup();
            drawing.Children.Add(new GeometryDrawing(Brushes.Black, null, new RectangleGeometry(new Rect(0, 0, w, h))));
            drawing.Children.Add(new VideoDrawing { Player = player, Rect = new Rect(0, 0, w, h) });
            return new MapDocument { Path = path, Image = new DrawingImage(drawing), Width = w, Height = h, _player = player };
        }

        /// <summary>Richtet ein ausgemessenes Raster an den Linien im Bild aus; null ohne erkennbare Linien.</summary>
        public Task<GridFit?> RefineGridAsync(GridFit guess)
        {
            if (Image is not BitmapSource source) return Task.FromResult<GridFit?>(null);
            double width = Width;
            return Task.Run<GridFit?>(() =>
            {
                double f = Math.Min(1, 5000.0 / Math.Max(source.PixelWidth, source.PixelHeight));
                BitmapSource small = f < 1 ? new TransformedBitmap(source, new ScaleTransform(f, f)) : source;
                var gray = new FormatConvertedBitmap(small, PixelFormats.Gray8, null, 0);
                int w = gray.PixelWidth, h = gray.PixelHeight;
                var pixels = new byte[w * h];
                gray.CopyPixels(pixels, w, 0);
                double k = w / width;
                return GridFinder.Refine(pixels, w, h, new GridFit(guess.Cell * k, guess.OffsetX * k, guess.OffsetY * k)) is { } fit
                    ? new GridFit(fit.Cell / k, (fit.OffsetX + 0.5) / k, (fit.OffsetY + 0.5) / k)
                    : null;
            });
        }

        public void Close() => _player?.Close();
    }

    /// <summary>
    /// Lage der Karte auf dem Tisch. Columns = Felder in der Breite (0 = unbekannt),
    /// GridX/GridY = Lage der ersten Rasterlinie in Kartenpixeln.
    /// </summary>
    public readonly record struct MapPlacement(
        double CenterX, double CenterY, double Scale, int Rotation, bool IsVisible, double Columns, bool ShowGrid, double GridX = 0, double GridY = 0);
}
