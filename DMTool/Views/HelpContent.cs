using System.Collections.Generic;
using DMTool.Core;

namespace DMTool.Views
{
    public sealed record HelpText(string Text);
    public sealed record HelpRow(string Label, string Text);
    public sealed record HelpTopic(string Title, params object[] Entries);

    public static class HelpContent
    {
        private static HelpText P(string text) => new(text);
        private static HelpRow R(string label, string text) => new(label, text);

        public static IReadOnlyList<HelpTopic> Topics { get; } = new HelpTopic[]
        {
            new("Erste Schritte",
                P("DM Tool zeigt deinen Spielern auf einem zweiten Bildschirm Karte, Nebel und Bilder. Du siehst denselben Tisch in diesem Fenster und bearbeitest ihn hier."),
                R("1. Bildschirm", "TV oder Monitor anschließen und in Windows mit Win+P „Erweitern“ wählen, nicht „Duplizieren“."),
                R("2. Größe", "In den Einstellungen den Spieltisch wählen und seine Bildschirmdiagonale eintragen. Danach stimmt der Maßstab für Miniaturen."),
                R("3. Karte", "Oben auf „Karte öffnen“ klicken oder die Datei ins Fenster ziehen. Neue Karten liegen vollständig im Nebel."),
                R("4. Aufdecken", "Mit gedrückter linker Maustaste malen. Die Spieler sehen die Stelle sofort."),
                P("Unten links steht immer, was die Spieler gerade sehen.")),

            new("Live und Vorbereiten",
                R("Live", "Jede Änderung erscheint sofort auf dem Spieltisch."),
                R("Vorbereiten", "Der Spieltisch bleibt stehen, während du Karte, Nebel und Bilder änderst. Geänderter Nebel ist ockerfarben, geänderte Bilder tragen einen Punkt."),
                R("Live schalten", "Zeigt alle vorbereiteten Änderungen auf einmal (Strg+Enter)."),
                R("Verwerfen", "Kehrt zu dem zurück, was die Spieler gerade sehen."),
                R("Spielersicht", "Zeigt dir genau das Bild der Spieler (F7)."),
                R("Tisch schwarz", "Schaltet den Spieltisch sofort schwarz, ohne etwas zu verändern (F8).")),

            new("Auge und Sichtbarkeit",
                R("Auge", "Die Spieler sehen das Bild oder die Karte."),
                R("Durchgestrichen", "Nur du siehst es, blass und gestrichelt umrandet."),
                P("Neue Bilder kommen verdeckt an. Erst ein Klick auf das Auge zeigt sie den Spielern. Das lässt sich in den Einstellungen ändern.")),

            new("Nebel",
                R("Pinsel (B)", "Freihand aufdecken. Das Mausrad ändert die Pinselgröße."),
                R("Rechteck (R)", "Rechteck aufziehen."),
                R("Vieleck (P)", "Ecken anklicken. Doppelklick, Enter oder ein Klick auf die erste Ecke schließt ab, die rechte Maustaste bricht ab."),
                R("Auf- und zudecken", "Oben umschalten oder mit X. Bei Pinsel, Rechteck und Raum macht die rechte Maustaste immer das Gegenteil."),
                R("Deckkraft bei mir", "Wie stark der Nebel deine eigene Ansicht verdunkelt. Die Spieler sehen ihn immer ganz schwarz."),
                P("Bilder liegen über dem Nebel. Figuren und Handouts bleiben also sichtbar, auch wenn die Karte darunter verdeckt ist.")),

            new("Karten",
                R("Formate", "Bilder (JPG, PNG, BMP, GIF, WebP), Videos (am besten MP4) und Universal VTT (.dd2vtt, .uvtt, .df2vtt)."),
                R("Ausschnitt ändern (K)", "Der helle Rahmen ist der Spieltisch. Ziehen verschiebt die Karte, Mausrad oder Strg + und - ändert ihre Größe, Pfeiltasten versetzen sie um ein Feld."),
                R("Größe", "Regler für die Kartengröße. 100 % bedeutet, dass die ganze Karte auf den Tisch passt."),
                R("X neben dem Auge", "Entfernt die Karte. Strg+Z holt sie samt Nebel zurück."),
                P("Ohne Karte ist der Spieltisch durchsichtig, solange der Nebel aus ist. So lässt sich eine Karte aus einem anderen Programm darunter zeigen. In den Einstellungen abschaltbar.")),

            new("Maßstab und Raster",
                R("Ganze Karte", "Alles ist zu sehen. Ein Feld ist dann so groß, wie es sich gerade ergibt, gut für Übersichtskarten."),
                R("1 Feld = 1 Zoll", "Ein Feld ist auf dem Tisch genau 2,54 cm breit, passend für Miniaturen. Große Karten zeigen dann nur einen Ausschnitt. Braucht die Bildschirmdiagonale und die Zahl der Felder."),
                R("Felder in der Breite", "Steht in Universal-VTT-Dateien schon drin. Bei Bildern ausmessen oder eintragen."),
                R("Raster ausmessen (G)", "Ein Rechteck genau über einige Felder ziehen, von Linie zu Linie. Das Mausrad ändert, wie viele Felder darin liegen, auch nach dem Loslassen. Sind auf der Karte Linien zu sehen, richtet DM Tool das Raster genau daran aus."),
                R("Nachstellen", "Solange Ausmessen aktiv ist: Pfeiltasten schieben das Raster, Strg + und - ändern die Feldgröße in kleinen Schritten."),
                R("Raster auf dem Tisch", "Zeigt die Linien auch den Spielern. Nur nötig, wenn die Karte selbst keine hat."),
                P("Bei einem Bild mit Feldern also: Ausmessen, dann „1 Feld = 1 Zoll“, dann den Ausschnitt verschieben.")),
            new("Räume und Türen",
                P("Karten im Format Universal VTT enthalten Wände, Türen und Fenster. In Dungeon Alchemist: Format „UniversalVTT Export“, File Type „Image, JPEG“."),
                R("Raum (Z)", "Ein Klick deckt den ganzen Raum bis zu Wänden und geschlossenen Türen auf."),
                R("Tür", "Ockerfarbene Linie. Klicken öffnet oder schließt sie. Durch offene Türen reicht das Aufdecken in den nächsten Raum."),
                R("Fenster", "Dünne helle Linie. Gilt als geschlossen, lässt sich aber ebenso öffnen."),
                P("Das Gelände draußen gilt als ein einziger großer Raum. Dort ist der Pinsel meist besser.")),

            new("Bilder",
                R("Aus einem Ordner", "Ins Fenster ziehen, links als Karte oder rechts als Bild ablegen. Oder im Explorer rechtsklicken und „Sende an DM-Tool“ wählen, in Windows 11 unter „Weitere Optionen anzeigen“."),
                R("Aus dem Browser", "Ins Fenster ziehen, oder „Bild kopieren“ und einfügen. Mit der Erweiterung für Chrome und Edge auch per Rechtsklick, einzurichten in den Einstellungen."),
                R("Aus einer PDF", "Mit Win+Umschalt+S einen Bereich ausschneiden und einfügen."),
                R("Einfügen", "Strg+V als Bild, Strg+Umschalt+V als Karte. Strg+Alt+V fügt auch ein, während ein anderes Programm vorn ist."),
                R("Auswählen (V)", "Ziehen verschiebt, die Ecken ändern die Größe, der runde Griff dreht. Mit Umschalt dreht er in Schritten von 15 Grad."),
                R("Mausrad", "Ändert die Größe des ausgewählten Bildes, mit Umschalt dreht es."),
                P("„Sende an DM-Tool“ gibt es nur, solange DM Tool läuft.")),

            new("Vollbild und Ansicht",
                R("F11", "Nur der Tisch, ohne Leisten. Esc oder F11 beendet das Vollbild."),
                R("Leisten zeigen", "Mit der Maus an den Bildschirmrand fahren, oder Tab für alle auf einmal."),
                R("Strg+Mausrad", "Vergrößert deine Ansicht. Der Spieltisch ändert sich dadurch nicht."),
                R("Mittlere Maustaste", "Verschiebt die vergrößerte Ansicht, ebenso Leertaste und Ziehen."),
                R("Strg+0", "Ansicht zurücksetzen.")),

            new("Tastenkürzel",
                R("F1", "Hilfe"),
                R("F7", "Spielersicht"),
                R("F8", "Tisch schwarz"),
                R("F11, Tab", "Vollbild, Leisten im Vollbild"),
                R("Strg+O, Strg+I", "Karte öffnen, Bilder hinzufügen"),
                R("Strg+V", "Als Bild einfügen"),
                R("Strg+Umschalt+V", "Als Karte einfügen"),
                R("Strg+Alt+V", "Als Bild einfügen, aus jedem Programm heraus"),
                R("Strg+Enter", "Vorbereitetes live schalten"),
                R("Strg+Z, Strg+Y", "Rückgängig, Wiederholen"),
                R("V, K, G", "Auswählen, Ausschnitt, Raster ausmessen"),
                R("Strg +, Strg -", "Karte größer oder kleiner (im Ausschnitt), sonst deine Ansicht"),
                R("B, R, P, Z", "Pinsel, Rechteck, Vieleck, Raum"),
                R("X", "Zwischen Aufdecken und Zudecken wechseln"),
                R("Entf", "Ausgewähltes Bild entfernen"),
                R("Esc", "Abbrechen, Auswahl aufheben, Vollbild beenden")),

            new("Wenn etwas hakt",
                R("Kein Spieltisch", "Windows steht vermutlich auf „Duplizieren“. Mit Win+P auf „Erweitern“ umstellen."),
                R("Falscher Bildschirm", "In den Einstellungen den richtigen wählen. DM Tool merkt ihn sich, auch wenn er zwischendurch abgesteckt wird."),
                R("Felder nicht 2,54 cm breit", "Diagonale in den Einstellungen prüfen. Am Fernseher die Bildanpassung (Overscan) ausschalten."),
                R("Bild fehlt im Browser-Menü", "Manche Seiten legen etwas Unsichtbares über das Bild. Dann ausschneiden und mit Strg+Alt+V einfügen."),
                R("Video öffnet nicht", "Als MP4 speichern. WebM kann Windows hier oft nicht abspielen."),
                R("Nach einem Neustart schwarz", "Beim letzten Beenden war „Vorbereiten“ aktiv. F8 zeigt den Tisch wieder.")),

            new("Über DM Tool",
                R("Version", AppInfo.Version),
                R("Autor", AppInfo.Author),
                R("Projektseite", AppInfo.Website),
                R("Spielstand", "Wird automatisch gesichert in " + Settings.Folder),
                R("Datenschutz", "DM Tool sendet keine Daten. Ins Internet geht es nur, um ein Bild zu laden, das du aus dem Browser übernimmst."),
                P(AppInfo.AiNotice + "."))
        };
    }
}
