using System;
using System.Collections.Generic;

namespace DMTool.Core
{
    /// <summary>Rechteck in Pixeln; rechte und untere Kante gehören nicht dazu.</summary>
    public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
    {
        public static readonly PixelRect Empty = new(0, 0, 0, 0);
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool IsEmpty => Width <= 0 || Height <= 0;

        public PixelRect Union(PixelRect o) =>
            IsEmpty ? o : o.IsEmpty ? this :
            new(Math.Min(Left, o.Left), Math.Min(Top, o.Top), Math.Max(Right, o.Right), Math.Max(Bottom, o.Bottom));
    }

    public readonly record struct Vec(double X, double Y);

    /// <summary>
    /// Nebelmaske: ein Byte pro Pixel, 255 = verdeckt, 0 = aufgedeckt.
    /// Alle Zeichenoperationen liefern den geänderten Bereich zurück.
    /// </summary>
    public sealed class FogData
    {
        public const byte Covered = 255;

        public int Width { get; }
        public int Height { get; }
        public byte[] Alpha { get; }

        public FogData(int width, int height, byte[]? alpha = null)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (alpha != null && alpha.Length != width * height) throw new ArgumentException("Falsche Maskengröße", nameof(alpha));
            Width = width;
            Height = height;
            Alpha = alpha ?? NewCovered(width * height);
        }

        private static byte[] NewCovered(int length)
        {
            var a = new byte[length];
            Array.Fill(a, Covered);
            return a;
        }

        public PixelRect Bounds => new(0, 0, Width, Height);
        public FogData Clone() => new(Width, Height, (byte[])Alpha.Clone());

        public PixelRect Fill(bool reveal)
        {
            Array.Fill(Alpha, reveal ? (byte)0 : Covered);
            return Bounds;
        }

        /// <summary>Pinselstrich als Strecke mit runden Enden und leicht weichem Rand.</summary>
        public PixelRect Stroke(Vec a, Vec b, double radius, bool reveal)
        {
            radius = Math.Max(1, radius);
            var rect = Clip(Math.Min(a.X, b.X) - radius, Math.Min(a.Y, b.Y) - radius,
                            Math.Max(a.X, b.X) + radius, Math.Max(a.Y, b.Y) + radius);
            double soft = Math.Max(1, radius * 0.12);
            double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;

            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                for (int x = rect.Left; x < rect.Right; x++)
                {
                    double px = x + 0.5 - a.X, py = y + 0.5 - a.Y;
                    double t = len2 > 0 ? Math.Clamp((px * dx + py * dy) / len2, 0, 1) : 0;
                    double ex = px - t * dx, ey = py - t * dy;
                    double coverage = (radius - Math.Sqrt(ex * ex + ey * ey)) / soft;
                    if (coverage > 0) Blend(y * Width + x, Math.Min(1, coverage), reveal);
                }
            }
            return rect;
        }

        public PixelRect Polygon(IReadOnlyList<Vec> points, bool reveal)
        {
            if (points.Count < 3) return PixelRect.Empty;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in points)
            {
                minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
            }
            var rect = Clip(minX, minY, maxX, maxY);
            var crossings = new List<double>();

            for (int y = rect.Top; y < rect.Bottom; y++)
            {
                double cy = y + 0.5;
                crossings.Clear();
                for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
                {
                    var p = points[i];
                    var q = points[j];
                    if (p.Y > cy != q.Y > cy) crossings.Add(p.X + (cy - p.Y) / (q.Y - p.Y) * (q.X - p.X));
                }
                crossings.Sort();
                for (int i = 0; i + 1 < crossings.Count; i += 2)
                {
                    int from = Math.Max(rect.Left, (int)Math.Ceiling(crossings[i] - 0.5));
                    int to = Math.Min(rect.Right - 1, (int)Math.Floor(crossings[i + 1] - 0.5));
                    for (int x = from; x <= to; x++) Blend(y * Width + x, 1, reveal);
                }
            }
            return rect;
        }

        public PixelRect Apply(bool[] area, PixelRect rect, bool reveal)
        {
            for (int y = rect.Top; y < rect.Bottom; y++)
                for (int x = rect.Left; x < rect.Right; x++)
                    if (area[y * Width + x]) Blend(y * Width + x, 1, reveal);
            return rect;
        }

        public byte[] Copy(PixelRect r)
        {
            var part = new byte[r.Width * r.Height];
            for (int y = 0; y < r.Height; y++)
                Buffer.BlockCopy(Alpha, (r.Top + y) * Width + r.Left, part, y * r.Width, r.Width);
            return part;
        }

        public void Paste(PixelRect r, byte[] part)
        {
            for (int y = 0; y < r.Height; y++)
                Buffer.BlockCopy(part, y * r.Width, Alpha, (r.Top + y) * Width + r.Left, r.Width);
        }

        private void Blend(int index, double coverage, bool reveal)
        {
            byte value = (byte)Math.Round(255 * (reveal ? 1 - coverage : coverage));
            if (reveal ? value < Alpha[index] : value > Alpha[index]) Alpha[index] = value;
        }

        private PixelRect Clip(double left, double top, double right, double bottom)
        {
            var r = new PixelRect(
                (int)Math.Clamp(Math.Floor(left), 0, Width), (int)Math.Clamp(Math.Floor(top), 0, Height),
                (int)Math.Clamp(Math.Ceiling(right), 0, Width), (int)Math.Clamp(Math.Ceiling(bottom), 0, Height));
            return r.IsEmpty ? PixelRect.Empty : r;
        }
    }
}
