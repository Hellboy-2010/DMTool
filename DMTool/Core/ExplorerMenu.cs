using System;
using System.IO;
using Microsoft.Win32;

namespace DMTool.Core
{
    /// <summary>Eintrag „Sende an DM-Tool“ im Kontextmenü des Explorers.</summary>
    public static class ExplorerMenu
    {
        private static readonly string[] Extensions = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };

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
                if (!install)
                {
                    Registry.CurrentUser.DeleteSubKeyTree(Key(extension), false);
                    continue;
                }
                using var key = Registry.CurrentUser.CreateSubKey(Key(extension));
                key.SetValue("", "Sende an DM-Tool");
                using var command = key.CreateSubKey("command");
                command.SetValue("", $"\"{exe}\" \"%1\"");
            }
        }
    }
}
