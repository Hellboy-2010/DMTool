using System;
using System.Windows;
using DMTool.Core;
using DMTool.Views;

namespace DMTool
{
    public partial class App : Application
    {
        private Settings? _settings;

        protected override async void OnStartup(StartupEventArgs e)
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

            var splash = new SplashWindow();
            splash.Show();
            var window = new MainWindow(_settings);
            MainWindow = window; // sonst gälte das Startbild als Hauptfenster und beendete die App
            _ = window.OpenFilesAsync(e.Args);

            SingleInstance.StartListening(files => Dispatcher.BeginInvoke(() =>
            {
                if (files.Length > 0) _ = window.OpenFilesAsync(files);
                else if (window.IsLoaded) window.BringToFront();
            }));

            await splash.WaitAsync(TimeSpan.FromSeconds(2.8));
            window.Show();
            splash.Close();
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
