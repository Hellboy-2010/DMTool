using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DMTool.Core
{
    public sealed class Door
    {
        public required Segment Line { get; init; }
        public bool IsOpen { get; set; }
        public bool IsWindow { get; init; }
    }

    /// <summary>
    /// Inhalt einer Universal-VTT-Datei (.dd2vtt, .uvtt, .df2vtt), wie sie u.a. Dungeon Alchemist exportiert.
    /// Wände und Türen sind auf die Kartengröße normiert (0..1).
    /// </summary>
    public sealed class UniversalVtt
    {
        private const int MaxSegments = 50000;

        public required byte[] Image { get; init; }
        public required double Columns { get; init; }
        public required double Rows { get; init; }
        public List<Segment> Walls { get; } = new();
        public List<Door> Doors { get; } = new();

        public static bool IsVttFile(string path) =>
            Path.GetExtension(path).ToLowerInvariant() is ".dd2vtt" or ".uvtt" or ".df2vtt";

        public static UniversalVtt Parse(Stream stream)
        {
            using var json = JsonDocument.Parse(stream);
            var root = json.RootElement;

            if (!root.TryGetProperty("resolution", out var resolution) || !resolution.TryGetProperty("map_size", out var size))
                throw new InvalidDataException("Die Datei enthält keine Angaben zur Kartengröße.");
            if (!root.TryGetProperty("image", out var image) || image.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Die Datei enthält kein Kartenbild.");

            var extent = ReadPoint(size);
            if (!(extent.X > 0 && extent.Y > 0)) throw new InvalidDataException("Die Kartengröße ist ungültig.");
            var origin = resolution.TryGetProperty("map_origin", out var o) ? ReadPoint(o) : new Vec(0, 0);

            var text = image.GetString()!;
            int comma = text.StartsWith("data:", StringComparison.Ordinal) ? text.IndexOf(',') : -1;
            var vtt = new UniversalVtt
            {
                Image = Convert.FromBase64String(comma >= 0 ? text[(comma + 1)..] : text),
                Columns = extent.X,
                Rows = extent.Y
            };

            Vec Normalize(Vec p) => new((p.X - origin.X) / extent.X, (p.Y - origin.Y) / extent.Y);

            foreach (var line in Items(root, "line_of_sight"))
            {
                if (line.ValueKind != JsonValueKind.Array) continue;
                if (vtt.Walls.Count > MaxSegments) throw new InvalidDataException("Die Datei enthält ungewöhnlich viele Wände.");
                Vec? previous = null;
                foreach (var point in line.EnumerateArray())
                {
                    var p = Normalize(ReadPoint(point));
                    if (previous is { } q && IsPlausible(q) && IsPlausible(p)) vtt.Walls.Add(new Segment(q, p));
                    previous = p;
                }
            }

            foreach (var portal in Items(root, "portals"))
            {
                if (vtt.Doors.Count > MaxSegments) break;
                if (!portal.TryGetProperty("bounds", out var bounds) || bounds.ValueKind != JsonValueKind.Array || bounds.GetArrayLength() < 2) continue;
                var line = new Segment(Normalize(ReadPoint(bounds[0])), Normalize(ReadPoint(bounds[1])));
                if (!IsPlausible(line.A) || !IsPlausible(line.B)) continue;
                vtt.Doors.Add(new Door
                {
                    Line = line,
                    // Türen stehen mit closed = true in der Datei, Fenster mit false; beide sind anfangs zu
                    IsWindow = portal.TryGetProperty("closed", out var closed) && closed.ValueKind == JsonValueKind.False
                });
            }
            return vtt;
        }

        // Beschädigte oder präparierte Dateien könnten sonst mit riesigen Koordinaten die App lahmlegen
        private static bool IsPlausible(Vec p) => p.X is > -2 and < 3 && p.Y is > -2 and < 3;

        /// <summary>Mitte des bebauten Bereichs (0..1), sinnvoller Startpunkt auf großen Karten.</summary>
        public Vec Focus
        {
            get
            {
                if (Walls.Count == 0) return new Vec(0.5, 0.5);
                double minX = 1, minY = 1, maxX = 0, maxY = 0;
                foreach (var w in Walls)
                {
                    minX = Math.Min(minX, Math.Min(w.A.X, w.B.X)); maxX = Math.Max(maxX, Math.Max(w.A.X, w.B.X));
                    minY = Math.Min(minY, Math.Min(w.A.Y, w.B.Y)); maxY = Math.Max(maxY, Math.Max(w.A.Y, w.B.Y));
                }
                return new Vec((minX + maxX) / 2, (minY + maxY) / 2);
            }
        }

        private static IEnumerable<JsonElement> Items(JsonElement root, string name) =>
            root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray()
                : Array.Empty<JsonElement>();

        private static Vec ReadPoint(JsonElement e) => new(e.GetProperty("x").GetDouble(), e.GetProperty("y").GetDouble());
    }
}
