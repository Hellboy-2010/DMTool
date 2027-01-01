using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DMTool.Core
{
    /// <summary>
    /// Nimmt Bilder der Browser-Erweiterung entgegen. Erreichbar nur vom eigenen Rechner und nur für die
    /// eigene Erweiterung: Den Absender (Origin) setzt der Browser, eine Webseite kann ihn nicht fälschen.
    /// </summary>
    public sealed class BrowserLink
    {
        private const int Port = 47821; // ebenso in BrowserExtension/background.js
        private const int MaxBody = 100 * 1024 * 1024;
        // Ergibt sich aus "key" in BrowserExtension/manifest.json und gilt für Chrome und Edge
        private const string Origin = "chrome-extension://aknpgaioofebpildipjnfjddobfmhhlh";

        private readonly Func<IncomingImages, Task<bool>> _accept;
        private TcpListener? _listener;

        /// <param name="accept">Übernimmt ein Bild; false, wenn es nicht lesbar war. Läuft auf einem Hintergrund-Thread.</param>
        public BrowserLink(Func<IncomingImages, Task<bool>> accept) => _accept = accept;

        /// <summary>Liefert false, wenn der Port belegt ist.</summary>
        public bool Start()
        {
            var listener = new TcpListener(IPAddress.Loopback, Port);
            try { listener.Start(); }
            catch (SocketException) { return false; }
            _listener = listener;

            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var client = await listener.AcceptTcpClientAsync();
                        _ = Task.Run(() => HandleAsync(client));
                    }
                }
                catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* beendet */ }
            });
            return true;
        }

        public void Stop() => _listener?.Stop();

        private async Task HandleAsync(TcpClient client)
        {
            using var _ = client;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                var stream = client.GetStream();
                var (method, path, headers) = ParseHead(await ReadHeadAsync(stream, timeout.Token));
                await RespondAsync(stream, await AnswerAsync(stream, method, path, headers, timeout.Token), timeout.Token);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Browser-Anfrage: {ex.Message}");
            }
        }

        private async Task<int> AnswerAsync(Stream stream, string method, string path, Dictionary<string, string> headers, CancellationToken cancel)
        {
            if (headers.GetValueOrDefault("Origin") != Origin) return 403;
            if (method == "OPTIONS") return 204;
            if (method != "POST") return 405;
            if (path == "/ping") return 204;
            if (path is not ("/image" or "/link")) return 404;

            if (!int.TryParse(headers.GetValueOrDefault("Content-Length"), out int length) || length is <= 0 or > MaxBody) return 413;
            var body = new byte[length];
            await stream.ReadExactlyAsync(body, cancel);

            IncomingImages incoming;
            if (path == "/image") incoming = IncomingImages.FromBytes(body);
            else
            {
                try
                {
                    using var json = JsonDocument.Parse(body);
                    incoming = IncomingImages.FromLink(json.RootElement.GetProperty("url").GetString() ?? "",
                        json.RootElement.TryGetProperty("page", out var page) ? page.GetString() : null);
                }
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return 400; }
            }
            return await _accept(incoming) ? 204 : 422;
        }

        // Byteweise, damit vom Inhalt nichts verschluckt wird; der Kopf ist nur wenige hundert Byte lang
        private static async Task<string> ReadHeadAsync(Stream stream, CancellationToken cancel)
        {
            var head = new StringBuilder();
            var one = new byte[1];
            while (head.Length < 16384)
            {
                await stream.ReadExactlyAsync(one, cancel);
                head.Append((char)one[0]);
                if (one[0] == '\n' && head.Length >= 4 && head.ToString(head.Length - 4, 4) == "\r\n\r\n") return head.ToString();
            }
            throw new InvalidDataException("Anfragekopf zu lang");
        }

        private static (string Method, string Path, Dictionary<string, string> Headers) ParseHead(string head)
        {
            var lines = head.Split("\r\n");
            var request = lines[0].Split(' ');
            if (request.Length < 2) throw new InvalidDataException("Keine HTTP-Anfrage");
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in lines)
            {
                int colon = line.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 0) headers[line[..colon]] = line[(colon + 2)..].Trim();
            }
            return (request[0], request[1], headers);
        }

        private static async Task RespondAsync(Stream stream, int status, CancellationToken cancel)
        {
            var allow = status == 403 ? "" :
                $"Access-Control-Allow-Origin: {Origin}\r\nAccess-Control-Allow-Methods: POST\r\nAccess-Control-Allow-Headers: Content-Type\r\nAccess-Control-Allow-Private-Network: true\r\n";
            var length = status == 204 ? "" : "Content-Length: 0\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(HttpStatusCode)status}\r\n{allow}{length}Connection: close\r\n\r\n"), cancel);
        }

        /// <summary>Legt die mitgelieferte Erweiterung als Ordner ab, aus dem Chrome und Edge sie laden können.</summary>
        public static string ExtractExtension()
        {
            const string prefix = "BrowserExtension/";
            var folder = Path.Combine(Settings.Folder, "Browser-Erweiterung");
            Directory.CreateDirectory(folder);
            var assembly = Assembly.GetExecutingAssembly();
            foreach (var name in assembly.GetManifestResourceNames())
            {
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                using var source = assembly.GetManifestResourceStream(name)!;
                using var target = File.Create(Path.Combine(folder, name[prefix.Length..]));
                source.CopyTo(target);
            }
            return folder;
        }
    }
}
