using System;

namespace DMTool.Core
{
    /// <summary>Quadratisches Raster in Kartenpixeln: Feldgröße und Lage der ersten Linie.</summary>
    public readonly record struct GridFit(double Cell, double OffsetX, double OffsetY);

    /// <summary>Richtet ein von Hand ausgemessenes Raster an den Linien aus, die im Kartenbild zu sehen sind.</summary>
    public static class GridFinder
    {
        public static double Wrap(double offset, double cell) => offset - Math.Floor(offset / cell) * cell;

        /// <summary>Raster aus einem Rechteck, das <paramref name="count"/> Felder breit ist.</summary>
        public static GridFit FromArea(double x, double y, double width, double height, int count)
        {
            int rows = Math.Max(1, (int)Math.Round(height / (width / count)));
            double cell = (width + height) / (count + rows);
            return new GridFit(cell, Wrap(x + width / 2 - count * cell / 2, cell), Wrap(y + height / 2 - rows * cell / 2, cell));
        }

        /// <returns>null, wenn in der Nähe der Messung keine Linien erkennbar sind.</returns>
        public static GridFit? Refine(byte[] gray, int width, int height, GridFit guess)
        {
            if (guess.Cell < 6 || guess.Cell > Math.Min(width, height) / 2.0) return null;
            var columns = Profile(gray, width, height, vertical: true);
            var rows = Profile(gray, width, height, vertical: false);

            // So fein, dass sich der Fehler über die ganze Karte auf weniger als einen halben Pixel summiert
            double step = 0.35 * guess.Cell / Math.Max(width, height), range = guess.Cell * 0.03;
            double best = 0;
            var result = guess;
            for (double cell = guess.Cell - range; cell <= guess.Cell + range; cell += step)
            {
                var (sx, ox) = BestOffset(columns, cell, CenterOffset(guess.OffsetX, guess.Cell, cell, width));
                var (sy, oy) = BestOffset(rows, cell, CenterOffset(guess.OffsetY, guess.Cell, cell, height));
                if (sx + sy <= best) continue;
                best = sx + sy;
                result = new GridFit(cell, ox, oy);
            }
            // Zufällige Strukturen liegen nahe 1, echte Linien deutlich darüber
            if (best / 2 <= 1.6) return null;

            // Ausgleichsgerade durch die gefundenen Linien: genauer als jede einzelne
            for (int round = 0; round < 3; round++)
            {
                var x = FitLines(columns, result.Cell, result.OffsetX);
                var y = FitLines(rows, result.Cell, result.OffsetY);
                double cell = (x.Cell * x.Weight + y.Cell * y.Weight) / (x.Weight + y.Weight);
                result = new GridFit(cell, Wrap(x.First, cell), Wrap(y.First, cell));
            }
            return result;
        }

        private static (double Cell, double First, double Weight) FitLines(double[] profile, double cell, double offset)
        {
            int reach = Math.Max(2, (int)(cell * 0.08));
            double sw = 0, sk = 0, sp = 0, skk = 0, skp = 0;
            int k = 0;
            for (double at = offset; at < profile.Length; at += cell, k++)
            {
                // Schwerpunkt der Kanten rund um die erwartete Linie
                double w = 0, wp = 0;
                for (int i = Math.Max(0, (int)at - reach); i <= Math.Min(profile.Length - 1, (int)at + reach); i++)
                {
                    double v = Math.Max(0, profile[i] - 1);
                    w += v * v;
                    wp += v * v * i;
                }
                if (w <= 0) continue;
                double p = wp / w, weight = Math.Min(w, 20);
                sw += weight; sk += weight * k; sp += weight * p; skk += weight * k * k; skp += weight * k * p;
            }
            double spread = sw > 0 ? skk - sk * sk / sw : 0;
            if (spread < 1) return (cell, offset, 0.001);
            double slope = (skp - sk * sp / sw) / spread;
            if (Math.Abs(slope - cell) > cell * 0.02) return (cell, offset, 0.001);
            return (slope, (sp - slope * sk) / sw, spread);
        }

        // Die Messung stimmt in der Bildmitte am ehesten, dort soll die Linie beim Ändern der Feldgröße bleiben
        private static double CenterOffset(double offset, double cell, double newCell, int length)
        {
            double line = offset + Math.Round((length / 2.0 - offset) / cell) * cell;
            return Wrap(line, newCell);
        }

        private static (double Score, double Offset) BestOffset(double[] profile, double cell, double guess)
        {
            double best = 0, at = guess;
            for (double d = -cell * 0.25; d <= cell * 0.25; d += 0.5)
            {
                double offset = Wrap(guess + d, cell), sum = 0;
                int n = 0;
                for (double p = offset; p < profile.Length; p += cell, n++) sum += At(profile, p);
                if (n > 0 && sum / n > best) (best, at) = (sum / n, offset);
            }
            return (best, at);
        }

        private static double At(double[] profile, double p)
        {
            int i = (int)p;
            return i + 1 < profile.Length ? profile[i] + (profile[i + 1] - profile[i]) * (p - i) : profile[i];
        }

        // Wie stark unterscheidet sich jede Spalte (Zeile) von ihren Nachbarn? Mittelwert ist 1.
        private static double[] Profile(byte[] gray, int width, int height, bool vertical)
        {
            int length = vertical ? width : height, other = vertical ? height : width;
            int along = vertical ? 1 : width, across = vertical ? width : 1;
            var profile = new double[length];
            double mean = 0;
            for (int i = 2; i < length - 2; i++)
            {
                long sum = 0;
                for (int j = 0, p = i * along; j < other; j++, p += across)
                    sum += 2 * gray[p] - gray[p - 2 * along] - gray[p + 2 * along];
                profile[i] = Math.Abs(sum);
                mean += profile[i] / length;
            }
            if (mean > 0) for (int i = 0; i < length; i++) profile[i] = Math.Min(profile[i] / mean, 12);
            return profile;
        }
    }
}
