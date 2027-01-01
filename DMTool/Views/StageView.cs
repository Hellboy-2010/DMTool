using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using DMTool.Core;

namespace DMTool.Views
{
    /// <summary>
    /// Zeichnet den Tisch. Dieselbe Klasse läuft auf dem Spieltisch und in der Ansicht des
    /// Spielleiters, damit beide Bilder zwangsläufig übereinstimmen.
    /// </summary>
    public sealed class StageView : FrameworkElement
    {
        private static readonly Brush SurroundBrush = Frozen(Color.FromRgb(0x14, 0x15, 0x16));
        private static readonly Brush HiddenOutline = Frozen(Color.FromArgb(0xC0, 0xD8, 0xD8, 0xD8));

        private static readonly Pen EdgePen = new(Brushes.Black, 4);

        private readonly VisualCollection _children;
        private readonly ContainerVisual _stage = new();
        private readonly DrawingVisual _back = new(), _map = new(), _grid = new(), _fog = new(), _pending = new(), _items = new(), _overlay = new();
        private TableScene _scene = new();
        private double _zoom = 1;
        private Vector _pan;

        public StageView()
        {
            _children = new VisualCollection(this) { _stage, _overlay };
            foreach (var v in new Visual[] { _back, _map, _grid, _fog, _pending, _items }) _stage.Children.Add(v);
            RenderOptions.SetBitmapScalingMode(_map, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_items, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_fog, BitmapScalingMode.Linear);
            ClipToBounds = true;
        }

        /// <summary>true: exakt das, was die Spieler sehen.</summary>
        public bool IsPlayerView { get; set; }
        /// <summary>Hintergrund durchscheinen lassen, solange keine Karte liegt (nur Spieltisch).</summary>
        public bool IsTransparent { get; set; }
        public double FogOpacity { get; set; } = 1;
        public double EdgeMargin { get; set; }
        /// <summary>Raster nur in dieser Ansicht zeigen, zum Ausmessen.</summary>
        public bool ForceGrid { get; set; }
        /// <summary>Verkleinert den Tisch und zeigt auch, was von der Karte außerhalb liegt.</summary>
        public bool ShowSurroundings { get; set; }
        public ImageSource? PendingFog { get; set; }
        /// <summary>Zeichnet Werkzeuge und Markierungen in Bildschirmkoordinaten.</summary>
        public Action<DrawingContext>? PaintOverlay { get; set; }

        public TableScene Scene
        {
            get => _scene;
            set { _scene = value; Refresh(); }
        }

        public double Zoom => _zoom;
        /// <summary>Bildschirmeinheiten pro Tischeinheit.</summary>
        public double ViewScale { get; private set; } = 1;

        private Vector Offset { get; set; }

        public Point ToStage(Point p) => new((p.X - Offset.X) / ViewScale, (p.Y - Offset.Y) / ViewScale);
        public Point ToView(Point p) => new(p.X * ViewScale + Offset.X, p.Y * ViewScale + Offset.Y);

        public void ZoomAt(Point center, double factor)
        {
            var anchor = ToStage(center);
            _zoom = Math.Clamp(_zoom * factor, 1, 12);
            UpdateTransform();
            _pan += center - ToView(anchor);
            UpdateTransform();
            RefreshOverlay();
        }

        public void PanBy(Vector delta)
        {
            _pan += delta;
            UpdateTransform();
            RefreshOverlay();
        }

        public void ResetZoom()
        {
            _zoom = 1;
            _pan = default;
            UpdateTransform();
            RefreshOverlay();
        }

        private void UpdateTransform()
        {
            double w = Math.Max(1, ActualWidth - 2 * EdgeMargin), h = Math.Max(1, ActualHeight - 2 * EdgeMargin);
            ViewScale = Math.Min(w / TableScene.StageWidth, h / _scene.StageHeight) * _zoom * (ShowSurroundings ? 0.5 : 1);
            double sw = TableScene.StageWidth * ViewScale, sh = _scene.StageHeight * ViewScale;

            // Der Tisch lässt sich nicht aus dem Fenster schieben
            double limitX = Math.Max(0, (sw - w) / 2), limitY = Math.Max(0, (sh - h) / 2);
            _pan = new Vector(Math.Clamp(_pan.X, -limitX, limitX), Math.Clamp(_pan.Y, -limitY, limitY));

            Offset = new Vector((ActualWidth - sw) / 2 + _pan.X, (ActualHeight - sh) / 2 + _pan.Y);
            var m = Matrix.Identity;
            m.Scale(ViewScale, ViewScale);
            m.Translate(Offset.X, Offset.Y);
            _stage.Transform = new MatrixTransform(m);
            _stage.Clip = ShowSurroundings ? null : new RectangleGeometry(new Rect(0, 0, TableScene.StageWidth, _scene.StageHeight));
        }

        public void Refresh()
        {
            UpdateTransform();
            var stage = new Rect(0, 0, TableScene.StageWidth, _scene.StageHeight);

            using (var dc = _back.RenderOpen())
                if (!IsTransparent) dc.DrawRectangle(Brushes.Black, null, stage);

            bool showMap = _scene.Map != null && (_scene.Placement.IsVisible || !IsPlayerView);
            _map.Opacity = _scene.Placement.IsVisible || IsPlayerView ? 1 : 0.3;
            using (var dc = _map.RenderOpen())
            {
                if (showMap)
                {
                    dc.PushTransform(new MatrixTransform(_scene.MapMatrix));
                    dc.DrawImage(_scene.Map!.Image, new Rect(0, 0, _scene.Map.Width, _scene.Map.Height));
                }
            }

            using (var dc = _grid.RenderOpen())
                if (showMap && _scene.Placement.Columns > 0 && (_scene.Placement.ShowGrid || ForceGrid)) DrawGrid(dc);

            _fog.Opacity = IsPlayerView ? 1 : FogOpacity;
            using (var dc = _fog.RenderOpen())
                if (_scene.FogEnabled) DrawMask(dc, _scene.Fog.Bitmap, EdgePen);

            using (var dc = _pending.RenderOpen())
                if (!IsPlayerView && _scene.FogEnabled && PendingFog != null) DrawMask(dc, PendingFog);

            using (var dc = _items.RenderOpen())
            {
                foreach (var i in _scene.Images)
                {
                    if (!i.IsVisible && IsPlayerView) continue;
                    dc.PushOpacity(i.IsVisible ? 1 : 0.4);
                    dc.PushTransform(new RotateTransform(i.Pose.Rotation, i.Pose.CenterX, i.Pose.CenterY));
                    dc.DrawImage(i.Image, i.Rect);
                    if (!i.IsVisible)
                        dc.DrawRectangle(null, new Pen(HiddenOutline, 1.5 / ViewScale) { DashStyle = new DashStyle(new double[] { 5, 4 }, 0) }, i.Rect);
                    dc.Pop();
                    dc.Pop();
                }
            }
            RefreshOverlay();
        }

        public void RefreshOverlay()
        {
            using var dc = _overlay.RenderOpen();
            PaintOverlay?.Invoke(dc);
        }

        private void DrawMask(DrawingContext dc, ImageSource mask, Pen? edge = null)
        {
            dc.PushTransform(new MatrixTransform(_scene.FogMatrix));
            var area = new Rect(0, 0, _scene.Fog.Data.Width, _scene.Fog.Data.Height);
            dc.DrawImage(mask, area);
            // Sonst schimmert die geglättete Kartenkante als feine Linie durch
            if (edge != null) dc.DrawRectangle(null, edge, area);
            dc.Pop();
        }

        private void DrawGrid(DrawingContext dc)
        {
            var map = _scene.Map!;
            double cell = map.Width / _scene.Placement.Columns;
            if (cell * _scene.Placement.Scale < 4 || map.Width / cell > 1000 || map.Height / cell > 1000) return;
            var lines = new StreamGeometry();
            using (var g = lines.Open())
            {
                for (double x = GridFinder.Wrap(_scene.Placement.GridX, cell); x <= map.Width + 0.5; x += cell) { g.BeginFigure(new Point(x, 0), false, false); g.LineTo(new Point(x, map.Height), true, false); }
                for (double y = GridFinder.Wrap(_scene.Placement.GridY, cell); y <= map.Height + 0.5; y += cell) { g.BeginFigure(new Point(0, y), false, false); g.LineTo(new Point(map.Width, y), true, false); }
            }
            lines.Freeze();
            dc.PushTransform(new MatrixTransform(_scene.MapMatrix));
            double t = 1 / _scene.Placement.Scale;
            dc.DrawGeometry(null, new Pen(Frozen(Color.FromArgb(0x50, 0, 0, 0)), 2.5 * t), lines);
            dc.DrawGeometry(null, new Pen(Frozen(ForceGrid ? Color.FromArgb(0xD0, 0xC8, 0x9B, 0x4A) : Color.FromArgb(0x60, 255, 255, 255)), t), lines);
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            // Füllt die Fläche, damit Mausereignisse überall ankommen
            if (!IsPlayerView || !IsTransparent)
                dc.DrawRectangle(EdgeMargin > 0 ? SurroundBrush : Brushes.Black, null, new Rect(RenderSize));
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);
            Refresh();
        }

        protected override int VisualChildrenCount => _children.Count;
        protected override Visual GetVisualChild(int index) => _children[index];

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }
    }
}
