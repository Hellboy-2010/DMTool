using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DMTool.Core;

namespace DMTool.Views
{
    public enum Tool { Select, Brush, Rectangle, Polygon, Room, Map, Grid }

    /// <summary>Maus- und Tastaturbedienung der Tischansicht.</summary>
    public sealed class StageEditor
    {
        private enum Drag { None, Pan, Fog, Rectangle, MoveImage, ScaleImage, RotateImage, MoveMap, MeasureGrid }

        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0xC8, 0x9B, 0x4A));
        private static readonly Brush Light = new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0));
        private static readonly Brush Surround = new SolidColorBrush(Color.FromArgb(0x90, 0x14, 0x15, 0x16));
        private static readonly Brush Shade = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0));
        private static readonly Geometry EyeOff = Geometry.Parse((string)Application.Current.Resources["EyeOffData"]);

        private readonly StageView _view;
        private readonly TableSession _session;
        private readonly Settings _settings;
        private readonly List<Point> _polygon = new();

        private Tool _tool = Tool.Brush;
        private Drag _drag;
        private bool _dragReveals;
        private Point _start, _last;
        private Point? _cursor;
        private FogData? _fogBefore;
        private PixelRect _fogRect;
        private ImagePose _poseBefore;
        private MapPlacement _placementBefore;
        private ImageItem? _selected;
        private int _measureCount = 5;
        private int _wheel;
        private Rect? _measured;

        public event Action? StateChanged;
        public event Action<string>? Hint;

        /// <summary>true: linke Maustaste deckt auf, false: deckt zu. Die rechte Taste macht jeweils das Gegenteil.</summary>
        public bool Reveals { get; set; } = true;
        public bool IsEnabled { get; set; } = true;
        /// <summary>Felder in der Breite des Rechtecks, das beim Ausmessen aufgezogen wird.</summary>
        public int MeasureCount
        {
            get => _measureCount;
            set
            {
                value = Math.Clamp(value, 1, 200);
                if (_measureCount == value) return;
                _measureCount = value;
                _view.RefreshOverlay();
                StateChanged?.Invoke();
                if (_drag == Drag.None && _measured is { } area) GridMeasured?.Invoke(area);
            }
        }
        /// <summary>Liefert den umrahmten Bereich in Kartenpixeln, erneut bei geänderter Felderzahl.</summary>
        public event Action<Rect>? GridMeasured;
        public bool IsDragging => _drag != Drag.None;

        public StageEditor(StageView view, TableSession session, Settings settings)
        {
            _view = view;
            _session = session;
            _settings = settings;
            view.PaintOverlay = Paint;
            view.MouseDown += OnDown;
            view.MouseMove += OnMove;
            view.MouseUp += OnUp;
            view.MouseWheel += OnWheel;
            view.MouseLeave += (_, _) => { _cursor = null; view.RefreshOverlay(); };
            view.LostMouseCapture += (_, _) => EndDrag();
            session.Changed += () =>
            {
                if (_selected != null && !session.Draft.Images.Contains(_selected)) Selected = null;
            };
        }

        public Tool Tool
        {
            get => _tool;
            set
            {
                _tool = value;
                _measured = null;
                _polygon.Clear();
                _view.Cursor = value switch
                {
                    Tool.Select => Cursors.Arrow,
                    Tool.Brush => Cursors.None,
                    Tool.Map => Cursors.SizeAll,
                    Tool.Room => Cursors.Hand,
                    _ => Cursors.Cross
                };
                _view.RefreshOverlay();
                StateChanged?.Invoke();
            }
        }

        public ImageItem? Selected
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                _view.RefreshOverlay();
                StateChanged?.Invoke();
            }
        }

        // ---- Maus ----

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _view.Focus();
            var p = e.GetPosition(_view);
            if (_drag != Drag.None) return;
            _last = p;
            _start = _view.ToStage(p);

            if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && Keyboard.IsKeyDown(Key.Space)))
            {
                Begin(Drag.Pan);
                return;
            }
            if (!IsEnabled || e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
            bool left = e.ChangedButton == MouseButton.Left;
            _dragReveals = left == Reveals;

            switch (_tool)
            {
                case Tool.Select when left: BeginSelect(p); break;
                case Tool.Map when left && _session.Draft.Map != null:
                    _placementBefore = _session.Draft.Placement;
                    Begin(Drag.MoveMap);
                    break;
                case Tool.Grid when left && _session.Draft.Map != null: Begin(Drag.MeasureGrid); break;
                case Tool.Brush when FogReady():
                    _fogBefore = _session.Draft.Fog.Data.Clone();
                    _fogRect = PixelRect.Empty;
                    Begin(Drag.Fog);
                    PaintFog(_start, _start);
                    break;
                case Tool.Rectangle when FogReady(): Begin(Drag.Rectangle); break;
                case Tool.Polygon when FogReady():
                    if (!left) { _polygon.Clear(); _view.RefreshOverlay(); }
                    else if (e.ClickCount >= 2 || (_polygon.Count >= 3 && (_view.ToView(_polygon[0]) - p).Length < 10)) FinishPolygon();
                    else { _polygon.Add(_start); _view.RefreshOverlay(); }
                    break;
                case Tool.Room: ClickRoom(p); break;
            }
        }

        private bool FogReady()
        {
            if (_session.Draft.FogEnabled) return true;
            Hint?.Invoke("Der Nebel ist ausgeschaltet. Rechts im Bereich „Nebel“ einschalten.");
            return false;
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            var p = e.GetPosition(_view);
            var now = _view.ToStage(p);
            _cursor = p;

            switch (_drag)
            {
                case Drag.Pan: _view.PanBy(p - _last); break;
                case Drag.Fog: PaintFog(_view.ToStage(_last), now); break;
                case Drag.MoveMap:
                    _session.SetPlacement(_placementBefore with
                    {
                        CenterX = _placementBefore.CenterX + now.X - _start.X,
                        CenterY = _placementBefore.CenterY + now.Y - _start.Y
                    });
                    break;
                case Drag.MoveImage when _selected != null:
                    _selected.Pose = _poseBefore with
                    {
                        CenterX = Math.Clamp(_poseBefore.CenterX + now.X - _start.X, 0, TableScene.StageWidth),
                        CenterY = Math.Clamp(_poseBefore.CenterY + now.Y - _start.Y, 0, _session.Draft.StageHeight)
                    };
                    break;
                case Drag.ScaleImage when _selected != null:
                {
                    var c = new Point(_poseBefore.CenterX, _poseBefore.CenterY);
                    double factor = (now - c).Length / Math.Max(1, (_start - c).Length);
                    SetScale(_selected, _poseBefore.Scale * factor);
                    break;
                }
                case Drag.RotateImage when _selected != null:
                {
                    double angle = Math.Atan2(now.Y - _poseBefore.CenterY, now.X - _poseBefore.CenterX) * 180 / Math.PI + 90;
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) angle = Math.Round(angle / 15) * 15;
                    _selected.Pose = _selected.Pose with { Rotation = Normalize(angle) };
                    break;
                }
            }
            _last = p;
            _view.RefreshOverlay();
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (_drag != Drag.None) _view.ReleaseMouseCapture();
        }

        private void Begin(Drag drag)
        {
            _drag = drag;
            _view.CaptureMouse();
        }

        private void EndDrag()
        {
            var drag = _drag;
            _drag = Drag.None;
            switch (drag)
            {
                case Drag.Fog:
                    _session.PushFogUndo(_fogBefore!, _fogRect);
                    _fogBefore = null;
                    break;
                case Drag.Rectangle:
                    var end = _view.ToStage(_last);
                    if (Math.Abs(end.X - _start.X) > 2 && Math.Abs(end.Y - _start.Y) > 2)
                        FillPolygon(new[] { _start, new Point(end.X, _start.Y), end, new Point(_start.X, end.Y) }, _dragReveals);
                    break;
                case Drag.MoveMap: _session.PushPlacementUndo(_placementBefore); break;
                case Drag.MeasureGrid: FinishMeasure(); break;
                case Drag.MoveImage or Drag.ScaleImage or Drag.RotateImage when _selected != null:
                    _session.PushPoseUndo(_selected, _poseBefore);
                    break;
            }
            _view.RefreshOverlay();
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            double steps = e.Delta / 120.0;
            var p = e.GetPosition(_view);
            if (_tool == Tool.Grid && IsEnabled && !Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
            {
                // Touchpads melden viele kleine Schritte, daher aufsummieren
                _wheel += e.Delta;
                int notches = _wheel / 120;
                _wheel -= notches * 120;
                if (_drag is Drag.None or Drag.MeasureGrid) MeasureCount += notches;
                return;
            }
            // Beim Ausschnitt meint auch Strg+Mausrad (und die Zoomgeste am Touchpad) die Karte
            if (_tool == Tool.Map && IsEnabled && _session.Draft.Map != null)
            {
                if (_drag == Drag.None) ScaleMap(Math.Pow(1.05, steps), _view.ToStage(p));
            }
            else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || !IsEnabled) _view.ZoomAt(p, Math.Pow(1.2, steps));
            else if (_drag != Drag.None) return;
            else if (_tool == Tool.Brush)
            {
                _settings.FogRevealSize = Math.Clamp(_settings.FogRevealSize * Math.Pow(1.15, steps), 10, 600);
                StateChanged?.Invoke();
                _view.RefreshOverlay();
            }
            else if (_tool == Tool.Select && _selected != null)
            {
                var before = _selected.Pose;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    _selected.Pose = before with { Rotation = Normalize(before.Rotation + 5 * steps) };
                else SetScale(_selected, before.Scale * Math.Pow(1.08, steps));
                _session.PushPoseUndo(_selected, before);
            }
            else _view.ZoomAt(p, Math.Pow(1.2, steps));
        }

        // ---- Karte ----

        public void ScaleMap(double factor, Point anchor)
        {
            if (_session.Draft.Map is not { } map) return;
            var before = _session.Draft.Placement;
            double fitted = _session.Fitted(map, before.Rotation).Scale;
            factor = Math.Clamp(before.Scale * factor, fitted * MinZoom, fitted * MaxZoom) / before.Scale;
            _session.SetPlacement(before with
            {
                Scale = before.Scale * factor,
                CenterX = anchor.X + (before.CenterX - anchor.X) * factor,
                CenterY = anchor.Y + (before.CenterY - anchor.Y) * factor
            });
            _session.PushPlacementUndo(before, merge: true);
        }

        /// <summary>Vergrößerung gegenüber „Ganze Karte“.</summary>
        public const double MinZoom = 0.25, MaxZoom = 16;

        /// <summary>Um die Tischmitte vergrößern.</summary>
        public void ScaleMap(double factor) =>
            ScaleMap(factor, new Point(TableScene.StageWidth / 2, _session.Draft.StageHeight / 2));

        private Rect MeasuredArea()
        {
            var toMap = _session.Draft.MapMatrix;
            toMap.Invert();
            return new Rect(toMap.Transform(_start), toMap.Transform(_view.ToStage(_last)));
        }

        private void FinishMeasure()
        {
            var size = _view.ToView(_start) - _last;
            if (Math.Abs(size.X) < 12 || Math.Abs(size.Y) < 12) return;
            _measured = MeasuredArea();
            GridMeasured?.Invoke(_measured.Value);
        }

        /// <summary>Feinkorrektur des Rasters: verschieben um Bildschirmpixel, Feldgröße in Promille.</summary>
        public void TuneGrid(int dx, int dy, int size)
        {
            if (_session.Draft.Map is not { } map || _session.Draft.Placement is not { Columns: > 0 } before) return;
            var move = new Vector(dx, dy) / (_view.ViewScale * before.Scale);
            var turn = Matrix.Identity;
            turn.Rotate(-before.Rotation);
            move = turn.Transform(move);
            _session.SetPlacement(before with
            {
                Columns = before.Columns / (1 + size / 1000.0),
                GridX = before.GridX + move.X,
                GridY = before.GridY + move.Y
            });
            _session.PushPlacementUndo(before, merge: true);
        }

        /// <summary>Pfeiltasten: Karte um ein Feld versetzen.</summary>
        public void NudgeMap(int dx, int dy)
        {
            if (_session.Draft.Map is not { } map) return;
            var before = _session.Draft.Placement;
            double step = before.Columns > 0 ? map.Width / before.Columns * before.Scale : 40;
            _session.SetPlacement(before with { CenterX = before.CenterX - dx * step, CenterY = before.CenterY - dy * step });
            _session.PushPlacementUndo(before);
        }

        // ---- Nebel ----

        private Matrix StageToMask
        {
            get { var m = _session.Draft.FogMatrix; m.Invert(); return m; }
        }

        private static Vec V(Point p) => new(p.X, p.Y);

        private void PaintFog(Point a, Point b)
        {
            var m = StageToMask;
            double radius = _settings.FogRevealSize / 2 * m.Transform(new Vector(1, 0)).Length;
            var r = _session.Draft.Fog.Data.Stroke(V(m.Transform(a)), V(m.Transform(b)), radius, _dragReveals);
            _fogRect = _fogRect.Union(r);
            _session.FogChanged(r);
        }

        private void FillPolygon(IReadOnlyList<Point> stagePoints, bool reveal)
        {
            var m = StageToMask;
            _session.EditFog(f => f.Polygon(stagePoints.Select(p => V(m.Transform(p))).ToList(), reveal));
        }

        public void FinishPolygon()
        {
            if (_polygon.Count >= 3) FillPolygon(_polygon.ToList(), Reveals);
            _polygon.Clear();
            _view.RefreshOverlay();
        }

        /// <summary>Bricht ab, was gerade läuft. Liefert false, wenn nichts offen war.</summary>
        public bool Cancel()
        {
            if (_polygon.Count > 0) { _polygon.Clear(); _view.RefreshOverlay(); return true; }
            if (_selected != null) { Selected = null; return true; }
            return false;
        }

        private void ClickRoom(Point p)
        {
            var map = _session.Draft.Map;
            if (map == null || !map.HasWalls)
            {
                Hint?.Invoke("Räume erkennt DM Tool nur bei Karten im Format Universal VTT (.dd2vtt).");
                return;
            }
            var door = map.Vtt!.Doors.Select(d => (Door: d, View: DoorLine(d)))
                .FirstOrDefault(d => Distance(p, d.View.A, d.View.B) < 9).Door;
            if (door != null)
            {
                door.IsOpen = !door.IsOpen;
                Hint?.Invoke((door.IsWindow ? "Fenster " : "Tür ") + (door.IsOpen ? "geöffnet" : "geschlossen"));
                _session.Notify();
                return;
            }
            if (!FogReady()) return;

            var seed = StageToMask.Transform(_view.ToStage(p));
            var fog = _session.Draft.Fog.Data;
            if (seed.X < 0 || seed.Y < 0 || seed.X >= fog.Width || seed.Y >= fog.Height) return;
            Segment Scale(Segment s) => new(new Vec(s.A.X * fog.Width, s.A.Y * fog.Height), new Vec(s.B.X * fog.Width, s.B.Y * fog.Height));
            var walls = map.Vtt.Walls.Concat(map.Vtt.Doors.Where(d => !d.IsOpen).Select(d => d.Line)).Select(Scale);
            int grow = (int)Math.Round(fog.Width / map.Vtt.Columns * 0.15);
            var room = RoomFinder.Find(fog.Width, fog.Height, walls, V(seed), grow);
            if (room is { } r) _session.EditFog(f => f.Apply(r.Area, r.Bounds, _dragReveals));
        }

        private (Point A, Point B) DoorLine(Door d)
        {
            var map = _session.Draft.Map!;
            var m = _session.Draft.MapMatrix;
            Point P(Vec v) => _view.ToView(m.Transform(new Point(v.X * map.Width, v.Y * map.Height)));
            return (P(d.Line.A), P(d.Line.B));
        }

        private static double Distance(Point p, Point a, Point b)
        {
            var d = b - a;
            double t = d.LengthSquared > 0 ? Math.Clamp((p - a) * d / d.LengthSquared, 0, 1) : 0;
            return (p - (a + t * d)).Length;
        }

        // ---- Bilder ----

        private void BeginSelect(Point p)
        {
            if (_selected != null)
            {
                var (corners, knob) = Handles(_selected);
                _poseBefore = _selected.Pose;
                if ((knob - p).Length < 12) { Begin(Drag.RotateImage); return; }
                if (corners.Any(c => (c - p).Length < 11)) { Begin(Drag.ScaleImage); return; }
            }
            Selected = _session.Draft.Images.Reverse().FirstOrDefault(i => Hit(i, _start));
            if (_selected == null) return;
            _poseBefore = _selected.Pose;
            Begin(Drag.MoveImage);
        }

        private static bool Hit(ImageItem i, Point stage)
        {
            var m = new RotateTransform(-i.Pose.Rotation, i.Pose.CenterX, i.Pose.CenterY);
            return i.Rect.Contains(m.Transform(stage));
        }

        private (Point[] Corners, Point Knob) Handles(ImageItem i)
        {
            var rot = new RotateTransform(i.Pose.Rotation, i.Pose.CenterX, i.Pose.CenterY);
            var r = i.Rect;
            Point P(double x, double y) => _view.ToView(rot.Transform(new Point(x, y)));
            var corners = new[] { P(r.Left, r.Top), P(r.Right, r.Top), P(r.Right, r.Bottom), P(r.Left, r.Bottom) };
            return (corners, P(r.Left + r.Width / 2, r.Top - 24 / _view.ViewScale));
        }

        public static void SetScale(ImageItem i, double scale)
        {
            double longest = Math.Max(i.Image.PixelWidth, i.Image.PixelHeight);
            i.Pose = i.Pose with { Scale = Math.Clamp(scale, 20 / longest, 4000 / longest) };
        }

        public static double Normalize(double angle) => Math.Round(((angle % 360) + 360) % 360, 1);

        // ---- Zeichnen ----

        private void Paint(DrawingContext dc)
        {
            if (!IsEnabled) return;

            if (_view.ShowSurroundings)
            {
                var frame = new Rect(_view.ToView(new Point(0, 0)), _view.ToView(new Point(TableScene.StageWidth, _session.Draft.StageHeight)));
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude,
                    new RectangleGeometry(new Rect(_view.RenderSize)), new RectangleGeometry(frame));
                dc.DrawGeometry(Surround, null, outside);
                dc.DrawRectangle(null, new Pen(Shade, 4), frame);
                dc.DrawRectangle(null, new Pen(Light, 1.5), frame);
            }

            foreach (var i in _session.Draft.Images)
            {
                if (i.IsVisible) continue;
                DrawBadge(dc, _view.ToView(new Point(i.Pose.CenterX, i.Pose.CenterY)));
            }

            if (_tool == Tool.Room && _session.Draft.Map?.Vtt is { } vtt)
            {
                foreach (var d in vtt.Doors)
                {
                    var (a, b) = DoorLine(d);
                    dc.DrawLine(new Pen(Shade, 8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, a, b);
                    var pen = new Pen(d.IsOpen || d.IsWindow ? Light : Accent, d.IsOpen || d.IsWindow ? 2 : 4);
                    if (d.IsOpen) pen.DashStyle = DashStyles.Dash;
                    dc.DrawLine(pen, a, b);
                }
            }

            if (_selected != null && _tool == Tool.Select)
            {
                var (corners, knob) = Handles(_selected);
                var outline = new StreamGeometry();
                using (var g = outline.Open())
                {
                    g.BeginFigure(corners[0], false, true);
                    g.PolyLineTo(corners.Skip(1).ToList(), true, false);
                }
                dc.DrawGeometry(null, new Pen(Shade, 3), outline);
                dc.DrawGeometry(null, new Pen(Light, 1), outline);
                dc.DrawLine(new Pen(Light, 1), corners[0] + (corners[1] - corners[0]) / 2, knob);
                dc.DrawEllipse(Light, new Pen(Shade, 1), knob, 5, 5);
                foreach (var c in corners) dc.DrawRectangle(Light, new Pen(Shade, 1), new Rect(c.X - 4, c.Y - 4, 8, 8));
            }

            if (_drag == Drag.MeasureGrid)
            {
                var r = new Rect(_view.ToView(_start), _last);
                int columns = MeasureCount, rows = Math.Clamp((int)Math.Round(r.Height / Math.Max(1, r.Width / columns)), 1, 400);
                dc.DrawRectangle(null, new Pen(Shade, 4), r);
                dc.DrawRectangle(null, new Pen(Accent, 1.5), r);
                for (int i = 1; i < columns; i++)
                    dc.DrawLine(new Pen(Accent, 1), new Point(r.X + r.Width * i / columns, r.Top), new Point(r.X + r.Width * i / columns, r.Bottom));
                for (int i = 1; i < rows; i++)
                    dc.DrawLine(new Pen(Accent, 1), new Point(r.Left, r.Y + r.Height * i / rows), new Point(r.Right, r.Y + r.Height * i / rows));
            }

            if (_drag == Drag.Rectangle)
            {
                var r = new Rect(_view.ToView(_start), _last);
                dc.DrawRectangle(null, new Pen(Shade, 3), r);
                dc.DrawRectangle(null, new Pen(Light, 1), r);
            }

            if (_polygon.Count > 0)
            {
                var points = _polygon.Select(_view.ToView).ToList();
                if (_cursor is { } c) points.Add(c);
                for (int i = 1; i < points.Count; i++)
                {
                    dc.DrawLine(new Pen(Shade, 3), points[i - 1], points[i]);
                    dc.DrawLine(new Pen(Light, 1), points[i - 1], points[i]);
                }
                dc.DrawEllipse(Light, new Pen(Shade, 1), points[0], 5, 5);
            }

            if (_tool == Tool.Brush && _cursor is { } cursor && _drag != Drag.Pan)
            {
                double radius = _settings.FogRevealSize / 2 * _view.ViewScale;
                dc.DrawEllipse(null, new Pen(Shade, 3), cursor, radius, radius);
                dc.DrawEllipse(null, new Pen(Light, 1), cursor, radius, radius);
            }
        }

        private static void DrawBadge(DrawingContext dc, Point center)
        {
            dc.DrawEllipse(Shade, null, center, 15, 15);
            dc.PushTransform(new TranslateTransform(center.X - 10, center.Y - 10));
            dc.DrawGeometry(null, new Pen(Light, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, EyeOff);
            dc.Pop();
        }
    }
}
