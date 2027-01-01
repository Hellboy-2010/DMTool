using System;
using System.IO;
using Microsoft.Win32;

namespace DMTool.Core
{
    /// <summary>
    /// Eintrag „Sende an DM-Tool“ im Kontextmenü des Explorers. Er besteht nur, solange DM Tool läuft;
    /// nach einem Absturz verschwindet er spätestens beim Abmelden, weil die Schlüssel flüchtig sind.
    /// </summary>
    public static class ExplorerMenu
    {
        private static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };

        // Gilt unabhängig davon, welches Programm als Standard für den Dateityp eingestellt ist
        private static string Key(string extension) =>
            $@"Software\Classes\SystemFileAssociations\{extension}\shell\SendToDMTool";

        // Speicherort früherer Versionen
        private static string LegacyKey(string extension) =>
            $@"Software\Classes\{extension}\shell\SendToDMTool";

        public static void Apply(bool install)
        {
            var exe = Environment.ProcessPath;
            if (install && (exe == null || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe)))
                throw new FileNotFoundException("Die ausführbare Datei wurde nicht gefunden.");

            foreach (var extension in Extensions)
            {
                Registry.CurrentUser.DeleteSubKeyTree(LegacyKey(extension), false);
                Registry.CurrentUser.DeleteSubKeyTree(Key(extension), false);
                if (!install) continue;

                // Der übergeordnete Ordner gehört Windows und bleibt dauerhaft
                using (Registry.CurrentUser.CreateSubKey(Path.GetDirectoryName(Key(extension))!)) { }
                using var key = Registry.CurrentUser.CreateSubKey(Key(extension), true, RegistryOptions.Volatile);
                key.SetValue("", "Sende an DM-Tool");
                key.SetValue("Icon", $"\"{exe}\"");
                key.SetValue("MultiSelectModel", "Player"); // sonst fehlt der Eintrag ab 16 markierten Dateien
                using var command = key.CreateSubKey("command", true, RegistryOptions.Volatile);
                command.SetValue("", $"\"{exe}\" \"%1\"");
            }
        }
    }
}
