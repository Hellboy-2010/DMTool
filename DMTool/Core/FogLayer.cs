using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DMTool.Core
{
    /// <summary>Nebelmaske samt Bitmap für die Anzeige.</summary>
    public sealed class FogLayer
    {
        private const int LongestSide = 2560;

        public FogData Data { get; }
        public WriteableBitmap Bitmap { get; }

        public FogLayer(FogData data)
        {
            Data = data;
            Bitmap = NewBitmap(data);
            Refresh(data.Bounds);
        }

        /// <summary>Vollständig verdeckte Maske mit dem Seitenverhältnis der Fläche.</summary>
        public static FogLayer For(double width, double height)
        {
            double f = LongestSide / Math.Max(width, height);
            return new FogLayer(new FogData(Math.Max(1, (int)Math.Round(width * f)), Math.Max(1, (int)Math.Round(height * f))));
        }

        public FogLayer Clone() => new(Data.Clone());

        public static WriteableBitmap NewBitmap(FogData data) =>
            new(data.Width, data.Height, 96, 96, PixelFormats.Pbgra32, null);

        /// <summary>Überträgt den geänderten Bereich in die Bitmap (Schwarz mit Alpha).</summary>
        public void Refresh(PixelRect r)
        {
            if (r.IsEmpty) return;
            var pixels = new int[r.Width * r.Height];
            int i = 0;
            for (int y = r.Top; y < r.Bottom; y++)
                for (int x = r.Left; x < r.Right; x++)
                    pixels[i++] = Data.Alpha[y * Data.Width + x] << 24;
            Bitmap.WritePixels(new Int32Rect(r.Left, r.Top, r.Width, r.Height), pixels, r.Width * 4, 0);
        }
    }
}
