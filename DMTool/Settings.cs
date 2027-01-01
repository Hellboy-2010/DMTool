using System;
using System.IO;
using System.Xml.Serialization;

namespace DMTool
{
    public class Settings
    {
        /// <summary>Größe neu hinzugefügter Bilder (längste Seite, Tischbreite = 1920).</summary>
        public double MaxImageSize { get; set; } = 400;
        /// <summary>Pinseldurchmesser (Tischbreite = 1920).</summary>
        public double FogRevealSize { get; set; } = 120;
        /// <summary>Deckkraft des Nebels in der Ansicht des Spielleiters; die Spieler sehen ihn immer deckend.</summary>
        public double GmFogOpacity { get; set; } = 0.55;
        public bool InstallContextMenu { get; set; } = true;
        public bool NewImagesHidden { get; set; } = true;
        public bool RandomPlacement { get; set; } = true;
        public bool NewMapCovered { get; set; } = true;
        /// <summary>Ohne Karte bleibt der Spieltisch durchsichtig, z.B. für Karten aus anderen Programmen.</summary>
        public bool TransparentWithoutMap { get; set; } = true;
        /// <summary>Bildschirmdiagonale des Spieltischs in Zoll (0 = unbekannt).</summary>
        public double TableDiagonal { get; set; }
        public string TableScreenId { get; set; } = "";
        public string TableScreenName { get; set; } = "";

        public static string Folder { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DMTool");

        private static string FilePath => Path.Combine(Folder, "settings.xml");

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                using var writer = new StreamWriter(FilePath);
                new XmlSerializer(typeof(Settings)).Serialize(writer, this);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Fehler beim Speichern der Einstellungen: {ex.Message}");
            }
        }

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    using var reader = new StreamReader(FilePath);
                    return (Settings)new XmlSerializer(typeof(Settings)).Deserialize(reader)!;
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Fehler beim Laden der Einstellungen: {ex.Message}");
            }
            return new Settings();
        }
    }
}
