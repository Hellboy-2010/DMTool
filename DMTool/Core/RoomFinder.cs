using System;
using System.Collections.Generic;

namespace DMTool.Core
{
    public readonly record struct Segment(Vec A, Vec B);

    /// <summary>Findet die von Wänden umschlossene Fläche um einen Punkt (Koordinaten in Maskenpixeln).</summary>
    public static class RoomFinder
    {
        /// <param name="grow">Um so viele Pixel wird die Fläche erweitert, damit die Wände selbst sichtbar werden.</param>
        public static (bool[] Area, PixelRect Bounds)? Find(int width, int height, IEnumerable<Segment> walls, Vec seed, int grow)
        {
            var blocked = new bool[width * height];
            foreach (var w in walls) DrawWall(blocked, width, height, w);

            int start = FreePixelNear(blocked, width, height, (int)Math.Floor(seed.X), (int)Math.Floor(seed.Y));
            if (start < 0) return null;

            var area = new bool[width * height];
            var stack = new Stack<int>();
            stack.Push(start);
            area[start] = true;
            int minX = width, minY = height, maxX = -1, maxY = -1;

            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % width, y = i / width;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                if (x > 0) Visit(i - 1);
                if (x < width - 1) Visit(i + 1);
                if (y > 0) Visit(i - width);
                if (y < height - 1) Visit(i + width);
            }

            void Visit(int i)
            {
                if (area[i] || blocked[i]) return;
                area[i] = true;
                stack.Push(i);
            }

            var bounds = new PixelRect(Math.Max(0, minX - grow), Math.Max(0, minY - grow),
                                       Math.Min(width, maxX + 1 + grow), Math.Min(height, maxY + 1 + grow));
            if (grow > 0) area = Grow(area, width, bounds, grow);
            return (area, bounds);
        }

        // Kantenweise verbundene Linie, damit die Füllung nicht diagonal hindurchschlüpft
        private static void DrawWall(bool[] blocked, int width, int height, Segment w)
        {
            double dx = w.B.X - w.A.X, dy = w.B.Y - w.A.Y;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(dx), Math.Abs(dy)) * 2));
            for (int s = 0; s <= steps; s++)
            {
                int x = (int)Math.Floor(w.A.X + dx * s / steps), y = (int)Math.Floor(w.A.Y + dy * s / steps);
                Mark(x, y);
                Mark(x + 1, y);
                Mark(x, y + 1);
            }

            void Mark(int x, int y)
            {
                if (x >= 0 && y >= 0 && x < width && y < height) blocked[y * width + x] = true;
            }
        }

        private static int FreePixelNear(bool[] blocked, int width, int height, int x, int y)
        {
            for (int r = 0; r <= 6; r++)
                for (int yy = y - r; yy <= y + r; yy++)
                    for (int xx = x - r; xx <= x + r; xx++)
                        if (xx >= 0 && yy >= 0 && xx < width && yy < height && !blocked[yy * width + xx])
                            return yy * width + xx;
            return -1;
        }

        // Quadratische Erweiterung in zwei Durchgängen (erst Zeilen, dann Spalten)
        private static bool[] Grow(bool[] area, int width, PixelRect b, int grow)
        {
            var rows = new bool[area.Length];
            for (int y = b.Top; y < b.Bottom; y++)
            {
                int last = int.MinValue / 2;
                for (int x = b.Left; x < b.Right; x++)
                {
                    if (area[y * width + x]) last = x;
                    if (x - last <= grow) rows[y * width + x] = true;
                }
                last = int.MaxValue / 2;
                for (int x = b.Right - 1; x >= b.Left; x--)
                {
                    if (area[y * width + x]) last = x;
                    if (last - x <= grow) rows[y * width + x] = true;
                }
            }
            var result = new bool[area.Length];
            for (int x = b.Left; x < b.Right; x++)
            {
                int last = int.MinValue / 2;
                for (int y = b.Top; y < b.Bottom; y++)
                {
                    if (rows[y * width + x]) last = y;
                    if (y - last <= grow) result[y * width + x] = true;
                }
                last = int.MaxValue / 2;
                for (int y = b.Bottom - 1; y >= b.Top; y--)
                {
                    if (rows[y * width + x]) last = y;
                    if (last - y <= grow) result[y * width + x] = true;
                }
            }
            return result;
        }
    }
}
