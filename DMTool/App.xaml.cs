using System;
using System.Windows;
using DMTool.Core;
using DMTool.Views;

namespace DMTool
{
    public partial class App : Application
    {
        private Settings? _settings;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Läuft DMTool bereits, die Dateien dorthin übergeben und diese Instanz beenden
            if (!SingleInstance.TryBecomePrimary())
            {
                if (!SingleInstance.SendToPrimary(e.Args))
                    MessageBox.Show("DM Tool läuft bereits, antwortet aber nicht.", "DM Tool", MessageBoxButton.OK, MessageBoxImage.Warning);
                Shutdown();
                return;
            }

            _settings = Settings.Load();
            if (_settings.InstallContextMenu)
            {
                try { ExplorerMenu.Apply(true); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Explorer-Eintrag: {ex.Message}"); }
            }

            var window = new MainWindow(_settings);
            MainWindow = window;
            window.Show();
            _ = window.OpenFilesAsync(e.Args);

            SingleInstance.StartListening(files => Dispatcher.BeginInvoke(() =>
            {
                if (files.Length == 0) window.BringToFront();
                else _ = window.OpenFilesAsync(files);
            }));
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Eine weitere Instanz hat keine Einstellungen geladen und darf sie nicht überschreiben
            if (_settings != null)
            {
                _settings.Save();
                try { ExplorerMenu.Apply(false); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Explorer-Eintrag: {ex.Message}"); }
            }
            base.OnExit(e);
        }
    }
}
