using System.Collections.ObjectModel;
using System.Windows.Media;

namespace DMTool.Core
{
    /// <summary>
    /// Alles, was auf dem Tisch liegt: Karte, darüber Nebel, darüber Bilder.
    /// Tischkoordinaten: Breite immer 1920, Höhe je nach Seitenverhältnis des Spieltischs.
    /// </summary>
    public sealed class TableScene
    {
        public const double StageWidth = 1920;

        public double StageHeight { get; set; } = 1080;
        public MapDocument? Map { get; set; }
        public MapPlacement Placement { get; set; }
        public bool FogEnabled { get; set; }
        public FogLayer Fog { get; set; } = FogLayer.For(StageWidth, 1080);
        public ObservableCollection<ImageItem> Images { get; } = new();

        /// <summary>Kartenpixel nach Tischkoordinaten.</summary>
        public Matrix MapMatrix
        {
            get
            {
                var m = Matrix.Identity;
                if (Map == null) return m;
                m.Translate(-Map.Width / 2, -Map.Height / 2);
                m.Rotate(Placement.Rotation);
                m.Scale(Placement.Scale, Placement.Scale);
                m.Translate(Placement.CenterX, Placement.CenterY);
                return m;
            }
        }

        /// <summary>Maskenpixel nach Tischkoordinaten. Mit Karte haftet der Nebel an der Karte, sonst am Tisch.</summary>
        public Matrix FogMatrix
        {
            get
            {
                var m = Matrix.Identity;
                m.Scale((Map?.Width ?? StageWidth) / Fog.Data.Width, (Map?.Height ?? StageHeight) / Fog.Data.Height);
                m.Append(MapMatrix);
                return m;
            }
        }
    }
}
