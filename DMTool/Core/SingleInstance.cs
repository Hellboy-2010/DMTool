using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DMTool.Core
{
    /// <summary>
    /// Sorgt dafür, dass DMTool nur einmal läuft. Weitere Starts (z.B. über das
    /// Explorer-Kontextmenü) reichen ihre Dateipfade an die laufende Instanz weiter.
    /// </summary>
    public static class SingleInstance
    {
        private const string MutexName = @"Local\DMTool.SingleInstance";
        private const int ConnectTimeoutMs = 15000;

        // Pipe-Namen gelten rechnerweit, daher pro Windows-Sitzung eindeutig machen
        private static readonly string PipeName =
            $"DMTool.SingleInstance.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

        // Referenz halten, damit der Mutex bis zum Prozessende bestehen bleibt
        private static Mutex? _mutex;

        /// <summary>Gibt true zurück, wenn dies die erste laufende Instanz ist.</summary>
        public static bool TryBecomePrimary()
        {
            _mutex = new Mutex(false, MutexName, out bool createdNew);
            return createdNew;
        }

        /// <summary>Übergibt die Dateipfade an die bereits laufende Instanz.</summary>
        public static bool SendToPrimary(string[] args)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                pipe.Connect(ConnectTimeoutMs);
                using var writer = new StreamWriter(pipe);
                foreach (var file in args.Where(File.Exists))
                {
                    // Absolut übergeben, da die laufende Instanz ein anderes Arbeitsverzeichnis hat
                    writer.WriteLine(Path.GetFullPath(file));
                }
                return true;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Übergabe an laufende Instanz fehlgeschlagen: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Nimmt Dateipfade weiterer Starts entgegen. Der Callback läuft auf einem Hintergrund-Thread;
        /// ein leeres Array bedeutet, dass die App ohne Datei erneut gestartet wurde.
        /// </summary>
        public static void StartListening(Action<string[]> onReceived)
        {
            Task.Run(async () =>
            {
                while (true)
                {
                    try
                    {
                        // Die Pipe bleibt zwischen zwei Verbindungen bestehen, damit gleichzeitige
                        // Starts (Mehrfachauswahl im Explorer) der Reihe nach bedient werden
                        using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                        while (true)
                        {
                            await pipe.WaitForConnectionAsync();
                            string text;
                            using (var reader = new StreamReader(pipe, leaveOpen: true))
                            {
                                text = await reader.ReadToEndAsync();
                            }
                            pipe.Disconnect();
                            onReceived(text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine($"Fehler beim Empfang von Dateien: {ex.Message}");
                        await Task.Delay(200);
                    }
                }
            });
        }
    }
}
