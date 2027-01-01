using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DMTool.Core;
using Microsoft.Win32;

namespace DMTool.Views
{
    public partial class MainWindow : Window
    {
        private static readonly Thickness StageMargin = new(58, 60, 284, 28);

        private readonly Settings _settings;
        private readonly TableSession _session = new();
        private readonly TableOutput _table;
        private readonly StageEditor _editor;
        private readonly BrowserLink _browser;
        private readonly Random _random = new();
        private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(2) };
        private readonly DispatcherTimer _displayChange = new() { Interval = TimeSpan.FromMilliseconds(700) };
        private readonly DispatcherTimer _hintTimer = new() { Interval = TimeSpan.FromSeconds(5) };
        private readonly TaskCompletionSource _restored = new();

        private const int PasteHotKey = 1;

        private bool _isFullscreen;
        private bool _pinChrome;
        private WindowState _stateBeforeFullscreen;
        private Rect _boundsBeforeFullscreen;
        private bool _updating;
        private int _gridRun;
        private string _columnsShown = "";

        public MainWindow(Settings settings)
        {
            _settings = settings;
            InitializeComponent();

            _table = new TableOutput(_session, settings);
            _editor = new StageEditor(Stage, _session, settings);
            _browser = new BrowserLink(AcceptFromBrowser);
            Stage.Scene = _session.Draft;
            Stage.Margin = StageMargin;
            LeftChrome.Margin = new Thickness(12, 60, 0, 0);
            RightChrome.Margin = new Thickness(0, 48, 0, 28);
            ImageList.ItemsSource = _session.Draft.Images;

            _session.Changed += () =>
            {
                _autosave.Stop();
                _autosave.Start();
                UpdateUi();
            };
            _editor.StateChanged += UpdateUi;
            _editor.Hint += ShowHint;
            _editor.GridMeasured += ApplyGrid;
            _autosave.Tick += (_, _) => { _autosave.Stop(); Save(); };
            _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); UpdateUi(); };
            _displayChange.Tick += (_, _) => { _displayChange.Stop(); _table.Detect(); UpdateUi(); };

            DarkTitleBar.Apply(this);
            SourceInitialized += (_, _) =>
            {
                var source = (HwndSource)PresentationSource.FromVisual(this);
                source.AddHook(OnWindowMessage);
                // Gilt auch, wenn gerade ein anderes Programm im Vordergrund ist, und nur solange DM Tool läuft
                if (!RegisterHotKey(source.Handle, PasteHotKey, 0x4003, 0x56)) // Strg+Alt+V, ohne Wiederholung
                    ShowHint("Strg+Alt+V ist schon von einem anderen Programm belegt.");
            };
            Loaded += async (_, _) => await RestoreAsync();
            Closing += (_, _) =>
            {
                _autosave.Stop();
                _browser.Stop();
                if (_restored.Task.IsCompleted) SessionStore.SaveAsync(_session).Wait(3000);
                _table.Close();
            };

            PreviewKeyDown += OnKeyDown;
            PreviewMouseMove += (_, e) => RevealChrome(e.GetPosition(Root));
            DragEnter += OnDrag;
            DragOver += OnDrag;
            DragLeave += OnDragLeave;
            Drop += OnDrop;

            _editor.Tool = Tool.Brush;
        }

        private async Task RestoreAsync()
        {
            try
            {
                var missing = await SessionStore.RestoreAsync(_session);
                var inUse = _session.Draft.Images.Select(i => i.Path).Append(_session.Draft.Map?.Path ?? "").ToList();
                if (missing.Count == 0) _ = Task.Run(() => IncomingImages.CleanUp(inUse));
                if (missing.Count > 0) ShowHint("Nicht gefunden: " + string.Join(", ", missing));
            }
            finally
            {
                // Erst nach dem Wiederherstellen auf den Tisch, damit dort nichts aufblitzt
                _table.Detect();
                _restored.TrySetResult();
                if (!_browser.Start()) ShowHint("Die Browser-Erweiterung ist nicht erreichbar, weil ihr Port belegt ist.");
                UpdateUi();
                Stage.Focus();
            }
        }

        private void Save()
        {
            if (_restored.Task.IsCompleted) _ = SessionStore.SaveAsync(_session);
        }

        private IntPtr OnWindowMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x007E) // WM_DISPLAYCHANGE: kurz warten, Windows meldet beim Umstecken mehrfach
            {
                _displayChange.Stop();
                _displayChange.Start();
            }
            else if (msg == 0x0312 && w.ToInt32() == PasteHotKey) // WM_HOTKEY
            {
                handled = true;
                _ = PasteAsync(asMap: false);
            }
            return IntPtr.Zero;
        }

        private async Task PasteAsync(bool asMap)
        {
            await _restored.Task;
            try
            {
                await AcceptAsync(await IncomingImages.FromClipboardAsync(), asMap, "In der Zwischenablage ist kein Bild.");
            }
            catch (Exception ex)
            {
                ShowHint("Einfügen nicht möglich: " + ex.Message);
            }
        }

        private async Task<bool> AcceptFromBrowser(IncomingImages incoming)
        {
            var files = (await incoming.SaveAsync()).Where(MapDocument.IsImage).ToList();
            if (files.Count > 0) await await Dispatcher.InvokeAsync(() => AddImagesAsync(files));
            return files.Count > 0;
        }

        private async Task AcceptAsync(IncomingImages incoming, bool asMap, string nothingFound)
        {
            ShowHint("Bild wird geholt …");
            var files = await incoming.SaveAsync();
            if (!asMap) files = files.Where(MapDocument.IsImage).ToList();
            _hintTimer.Stop();
            UpdateUi();
            if (files.Count == 0) ShowHint(nothingFound);
            else if (asMap) await OpenMapAsync(files[0]);
            else await AddImagesAsync(files);
        }

        /// <summary>Dateien von der Befehlszeile oder aus dem Explorer-Kontextmenü.</summary>
        public async Task OpenFilesAsync(IReadOnlyList<string> files)
        {
            await _restored.Task;
            var vtt = files.FirstOrDefault(UniversalVtt.IsVttFile);
            if (vtt != null) await OpenMapAsync(vtt);
            await AddImagesAsync(files.Where(MapDocument.IsImage).ToList());
        }

        public void BringToFront()
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
        }

        // ---- Anzeige ----

        private void UpdateUi()
        {
            _updating = true;
            var draft = _session.Draft;
            bool player = PlayerViewButton.IsChecked == true;

            Stage.IsPlayerView = player;
            // Beim Ausmessen müssen die Linien der Karte gut zu sehen sein
            Stage.FogOpacity = _editor.Tool == Tool.Grid ? Math.Min(0.1, _settings.GmFogOpacity) : _settings.GmFogOpacity;
            Stage.PendingFog = _session.PendingFog;
            _editor.IsEnabled = !player;
            Stage.ForceGrid = !player && _editor.Tool == Tool.Grid;
            Stage.ShowSurroundings = !player && _editor.Tool == Tool.Map && draft.Map != null;
            Stage.Scene = player ? _session.Live : draft;
            Stage.Opacity = player && _session.IsBlackout ? 0 : 1;

            UndoButton.IsEnabled = _session.CanUndo && !player;
            RedoButton.IsEnabled = _session.CanRedo && !player;
            LiveMode.IsChecked = !_session.IsPreparing;
            PrepareMode.IsChecked = _session.IsPreparing;
            PublishBar.Visibility = _session.IsPreparing ? Visibility.Visible : Visibility.Collapsed;
            PublishButton.IsEnabled = DiscardButton.IsEnabled = _session.HasPendingChanges;
            BlackoutButton.IsChecked = _session.IsBlackout;

            foreach (var b in new[] { ToolSelect, ToolMap, ToolBrush, ToolRectangle, ToolPolygon, ToolRoom })
                b.IsChecked = (string)b.Tag == _editor.Tool.ToString();
            ToolMap.IsEnabled = draft.Map != null;
            ToolRoom.IsEnabled = draft.Map?.HasWalls == true;
            if ((_editor.Tool is Tool.Map or Tool.Grid && draft.Map == null) || (_editor.Tool == Tool.Room && draft.Map?.HasWalls != true))
                _editor.Tool = Tool.Brush;

            bool fogTool = _editor.Tool is Tool.Brush or Tool.Rectangle or Tool.Polygon or Tool.Room;
            FogOptions.Visibility = fogTool ? Visibility.Visible : Visibility.Collapsed;
            BrushOptions.Visibility = _editor.Tool == Tool.Brush ? Visibility.Visible : Visibility.Collapsed;
            RevealMode.IsChecked = _editor.Reveals;
            CoverMode.IsChecked = !_editor.Reveals;
            BrushSize.Value = _settings.FogRevealSize;
            if (!_hintTimer.IsEnabled) ToolHint.Text = HintFor(_editor.Tool);

            MapName.Text = draft.Map?.FileName ?? "Keine Karte geladen";
            MapOptions.Visibility = draft.Map != null ? Visibility.Visible : Visibility.Collapsed;
            MapEye.IsEnabled = draft.Map != null;
            RemoveMapButton.Visibility = MapOptions.Visibility;
            CropButton.IsChecked = _editor.Tool == Tool.Map;
            ScaleText.Text = DescribeScale();
            MeasureButton.IsChecked = _editor.Tool == Tool.Grid;
            GridOptions.Visibility = _editor.Tool == Tool.Grid ? Visibility.Visible : Visibility.Collapsed;
            if (!GridCount.IsKeyboardFocused) GridCount.Text = _editor.MeasureCount.ToString();
            if (draft.Map != null)
            {
                double zoom = draft.Placement.Scale / _session.Fitted(draft.Map, draft.Placement.Rotation).Scale;
                ZoomSlider.Value = Math.Log2(zoom);
                ZoomText.Text = zoom.ToString("P0");
            }
            MapEye.IsChecked = draft.Map != null && draft.Placement.IsVisible;
            InchButton.IsEnabled = draft.Placement.Columns > 0;
            GridCheck.IsEnabled = draft.Placement.Columns > 0;
            GridCheck.IsChecked = draft.Placement.ShowGrid;
            if (!Columns.IsKeyboardFocused)
                Columns.Text = _columnsShown = draft.Placement.Columns > 0 ? draft.Placement.Columns.ToString("0.##") : "";

            FogCheck.IsChecked = draft.FogEnabled;
            FogPanel.IsEnabled = draft.FogEnabled;
            FogOpacity.Value = _settings.GmFogOpacity;

            NoImages.Visibility = draft.Images.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            HideAllButton.Visibility = draft.Images.Any(i => i.IsVisible) ? Visibility.Visible : Visibility.Collapsed;
            ImageList.SelectedItem = _editor.Selected;

            UpdateStatus();
            _updating = false;
        }

        private string DescribeScale()
        {
            var p = _session.Draft.Placement;
            if (_session.Draft.Map is not { } map || p.Columns <= 0) return "Felder ausmessen oder eintragen, dann stimmt der Maßstab.";
            double field = map.Width / p.Columns * p.Scale;
            string text = $"Auf dem Tisch: {TableScene.StageWidth / field:0.#} × {_session.Draft.StageHeight / field:0.#} Felder";
            return UnitsPerInch > 0 ? $"{text}, 1 Feld = {field / UnitsPerInch:0.##} Zoll" : text;
        }

        private void UpdateStatus()
        {
            var monitor = _table.Monitor;
            bool seen = monitor != null && !_session.IsBlackout;
            string text =
                monitor == null ? (_table.MonitorCount < 2
                    ? "Kein Spieltisch gefunden. Bildschirm anschließen und in Windows „Erweitern“ wählen (Win+P)."
                    : "Der gewählte Spieltisch ist nicht angeschlossen. Anderen Bildschirm in den Einstellungen wählen.")
                : _session.IsBlackout ? "Spieltisch ist schwarz"
                : _session.HasPendingChanges ? "Spieler sehen noch den alten Stand"
                : "Spieler sehen den Tisch";

            StatusEye.Tag = Resources_(seen ? "IconEye" : "IconEyeOff");
            StatusText.Text = text;
            StatusText.Foreground = (Brush)Resources_(_session.HasPendingChanges ? "Accent" : "Text");
            ScreenText.Text = monitor == null ? "" : $"{monitor.Name}   {monitor.Bounds.Width} × {monitor.Bounds.Height}";

            Notice.Visibility = _isFullscreen && !BottomChrome.IsVisible && (!seen || _session.HasPendingChanges)
                ? Visibility.Visible : Visibility.Collapsed;
            NoticeText.Text = text;
        }

        private static object Resources_(string key) => Application.Current.FindResource(key);

        private static string HintFor(Tool tool) => tool switch
        {
            Tool.Select => "Bild ziehen zum Verschieben, Mausrad für die Größe, Umschalt+Mausrad zum Drehen",
            Tool.Map => "Der helle Rahmen ist der Spieltisch. Ziehen verschiebt die Karte, Mausrad oder Strg + und - ändert ihre Größe",
            Tool.Brush => "Rechte Maustaste macht das Gegenteil, Mausrad ändert die Pinselgröße",
            Tool.Rectangle => "Rechteck aufziehen, rechte Maustaste macht das Gegenteil",
            Tool.Polygon => "Ecken anklicken, Doppelklick schließt ab, rechte Maustaste bricht ab",
            Tool.Room => "Raum anklicken deckt ihn auf, rechte Maustaste deckt ihn zu, Klick auf eine Tür öffnet sie",
            Tool.Grid => "Rechteck über einige Felder ziehen, von Linie zu Linie. Mausrad ändert die Felderzahl",
            _ => ""
        };

        private void ShowHint(string text)
        {
            ToolHint.Text = text;
            _hintTimer.Stop();
            _hintTimer.Start();
        }

        // ---- Vollbild ----

        private void ToggleFullscreen()
        {
            _isFullscreen = !_isFullscreen;
            _pinChrome = false;
            if (_isFullscreen)
            {
                _stateBeforeFullscreen = WindowState;
                _boundsBeforeFullscreen = RestoreBounds;
                var handle = new WindowInteropHelper(this).Handle;
                var screen = Monitors.BoundsOf(handle);
                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                Monitors.Place(handle, screen, topmost: false);
            }
            else
            {
                ResizeMode = ResizeMode.CanResize;
                WindowStyle = WindowStyle.SingleBorderWindow;
                (Left, Top) = (_boundsBeforeFullscreen.Left, _boundsBeforeFullscreen.Top);
                (Width, Height) = (_boundsBeforeFullscreen.Width, _boundsBeforeFullscreen.Height);
                WindowState = _stateBeforeFullscreen;
            }
            Stage.EdgeMargin = _isFullscreen ? 0 : 16;
            Stage.Margin = _isFullscreen ? new Thickness(0) : StageMargin;
            ShowChrome(!_isFullscreen, !_isFullscreen, !_isFullscreen, !_isFullscreen);
            Stage.ResetZoom();
            Stage.Refresh();
            Stage.Focus();
        }

        /// <summary>Im Vollbild erscheint jede Leiste erst, wenn der Mauszeiger ihren Rand berührt.</summary>
        private void RevealChrome(Point p)
        {
            if (!_isFullscreen || _pinChrome || _editor.IsDragging || Mouse.LeftButton == MouseButtonState.Pressed) return;
            const double edge = 3;
            bool Keep(FrameworkElement bar, bool atEdge)
            {
                if (atEdge || !bar.IsVisible) return atEdge;
                // Etwas Spielraum, damit die Leiste auf dem Weg vom Rand zu ihr nicht verschwindet
                var area = bar.TransformToAncestor(Root).TransformBounds(new Rect(bar.RenderSize));
                area.Inflate(14, 14);
                return area.Contains(p);
            }
            bool top = Keep(TopChrome, p.Y <= edge), bottom = Keep(BottomChrome, p.Y >= Root.ActualHeight - edge);
            ShowChrome(top, Keep(LeftChrome, p.X <= edge), Keep(RightChrome, p.X >= Root.ActualWidth - edge), bottom);
        }

        private void ShowChrome(bool top, bool left, bool right, bool bottom)
        {
            static Visibility V(bool on) => on ? Visibility.Visible : Visibility.Collapsed;
            void Show(FrameworkElement bar, bool on)
            {
                if (on && bar.Visibility != Visibility.Visible)
                    bar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
                bar.Visibility = V(on);
            }
            if (TopChrome.Visibility == V(top) && LeftChrome.Visibility == V(left) &&
                RightChrome.Visibility == V(right) && BottomChrome.Visibility == V(bottom)) return;
            Show(TopChrome, top);
            Show(LeftChrome, left);
            Show(RightChrome, right);
            Show(BottomChrome, bottom);
            UpdateStatus();
        }

        // ---- Tastatur ----

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            bool typing = Keyboard.FocusedElement is TextBox;
            bool editable = !_editor.IsDragging && _editor.IsEnabled;
            bool draftHasMap = _session.Draft.Map != null;
            e.Handled = true;

            switch (e.Key)
            {
                case Key.F1: HelpWindow.ShowFor(this); return;
                case Key.F7: TogglePlayerView(); return;
                case Key.F8: _session.IsBlackout = !_session.IsBlackout; return;
                case Key.F11: ToggleFullscreen(); return;
                case Key.Enter when ctrl && _session.IsPreparing: _session.Publish(); return;
                case Key.O when ctrl: OpenMap_Click(this, e); return;
                case Key.I when ctrl: AddImages_Click(this, e); return;
                case Key.V when ctrl && !typing && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt):
                    if (!_editor.IsDragging) _ = PasteAsync(asMap: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                    return;
                case Key.Z when ctrl && !typing: if (editable) _session.Undo(); return;
                case Key.Y when ctrl && !typing: if (editable) _session.Redo(); return;
                case Key.OemPlus or Key.Add when ctrl && editable: ZoomKey(1); return;
                case Key.OemMinus or Key.Subtract when ctrl && editable: ZoomKey(-1); return;
                case Key.D0 or Key.NumPad0 when ctrl: Stage.ResetZoom(); return;
                case Key.Tab when _isFullscreen && !typing:
                    _pinChrome = !_pinChrome;
                    ShowChrome(_pinChrome, _pinChrome, _pinChrome, _pinChrome);
                    return;
                case Key.Escape when !typing:
                    if (!_editor.Cancel() && _isFullscreen) ToggleFullscreen();
                    return;
            }

            if (!typing && !ctrl && editable && Keyboard.Modifiers == ModifierKeys.None)
            {
                switch (e.Key)
                {
                    case Key.V: _editor.Tool = Tool.Select; return;
                    case Key.K when ToolMap.IsEnabled: _editor.Tool = Tool.Map; return;
                    case Key.B: _editor.Tool = Tool.Brush; return;
                    case Key.R: _editor.Tool = Tool.Rectangle; return;
                    case Key.P: _editor.Tool = Tool.Polygon; return;
                    case Key.Z when ToolRoom.IsEnabled: _editor.Tool = Tool.Room; return;
                    case Key.X: _editor.Reveals = !_editor.Reveals; UpdateUi(); return;
                    case Key.G when draftHasMap: _editor.Tool = Tool.Grid; return;
                    case Key.Left when _editor.Tool == Tool.Grid: _editor.TuneGrid(-1, 0, 0); return;
                    case Key.Right when _editor.Tool == Tool.Grid: _editor.TuneGrid(1, 0, 0); return;
                    case Key.Up when _editor.Tool == Tool.Grid: _editor.TuneGrid(0, -1, 0); return;
                    case Key.Down when _editor.Tool == Tool.Grid: _editor.TuneGrid(0, 1, 0); return;
                    case Key.Left when _editor.Tool == Tool.Map: _editor.NudgeMap(-1, 0); return;
                    case Key.Right when _editor.Tool == Tool.Map: _editor.NudgeMap(1, 0); return;
                    case Key.Up when _editor.Tool == Tool.Map: _editor.NudgeMap(0, -1); return;
                    case Key.Down when _editor.Tool == Tool.Map: _editor.NudgeMap(0, 1); return;
                    case Key.Enter when _editor.Tool == Tool.Polygon: _editor.FinishPolygon(); return;
                    case Key.Delete when _editor.Selected != null: _session.RemoveImages(new[] { _editor.Selected }); return;
                    case Key.Space: return; // Leertaste + Ziehen verschiebt die Ansicht, soll aber keine Knöpfe auslösen
                }
            }
            e.Handled = false;
        }

        // ---- Karte ----

        private async void OpenMap_Click(object sender, RoutedEventArgs e)
        {
            string Patterns(IEnumerable<string> list) => string.Join(";", list.Select(x => "*" + x));
            var all = MapDocument.VttExtensions.Concat(MapDocument.ImageExtensions).Concat(MapDocument.VideoExtensions);
            var dialog = new OpenFileDialog
            {
                Title = "Karte öffnen",
                Filter = $"Alle Karten|{Patterns(all)}|Universal VTT|{Patterns(MapDocument.VttExtensions)}|Bilder|{Patterns(MapDocument.ImageExtensions)}|Videos|{Patterns(MapDocument.VideoExtensions)}"
            };
            if (dialog.ShowDialog(this) == true) await OpenMapAsync(dialog.FileName);
        }

        private async Task OpenMapAsync(string path)
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                var map = await MapDocument.LoadAsync(path);
                _session.SetMap(map, InitialPlacement(map), fogEnabled: _settings.NewMapCovered ? true : null);
                if (map.HasWalls) _editor.Tool = Tool.Room;
            }
            catch (Exception ex)
            {
                Mouse.OverrideCursor = null;
                ShowError($"„{Path.GetFileName(path)}“ lässt sich nicht öffnen.", ex);
            }
            finally
            {
                Mouse.OverrideCursor = null;
            }
        }

        /// <summary>Ist die Größe von Feld und Tisch bekannt, gleich im echten Maßstab, sonst die ganze Karte.</summary>
        private MapPlacement InitialPlacement(MapDocument map)
        {
            var fitted = _session.Fitted(map, 0) with { IsVisible = true, Columns = map.Vtt?.Columns ?? 0, ShowGrid = false, GridX = 0, GridY = 0 };
            return TrueScale(map, fitted) is { } scale ? _session.Scaled(map, fitted, scale, map.Vtt!.Focus) : fitted;
        }

        /// <summary>Tischeinheiten pro Zoll; 0, solange die Diagonale fehlt.</summary>
        private double UnitsPerInch
        {
            get
            {
                double w = TableScene.StageWidth, h = _session.Draft.StageHeight;
                return _settings.TableDiagonal > 0 ? Math.Sqrt(w * w + h * h) / _settings.TableDiagonal : 0;
            }
        }

        private double? TrueScale(MapDocument map, MapPlacement p) =>
            p.Columns > 0 && UnitsPerInch > 0 ? UnitsPerInch * p.Columns / map.Width : null;

        /// <summary>Echter Maßstab; was gerade in der Tischmitte liegt, bleibt dort.</summary>
        private void ApplyTrueScale()
        {
            if (_session.Draft.Map is not { } map || TrueScale(map, _session.Draft.Placement) is not { } scale) return;
            var toMap = _session.Draft.MapMatrix;
            toMap.Invert();
            var center = toMap.Transform(new Point(TableScene.StageWidth / 2, _session.Draft.StageHeight / 2));
            ChangePlacement(p => _session.Scaled(map, p, scale, new Vec(center.X / map.Width, center.Y / map.Height)));
        }

        private void RemoveMap_Click(object sender, RoutedEventArgs e)
        {
            _session.SetMap(null, default);
            ShowHint("Karte entfernt. Strg+Z holt sie zurück.");
        }

        private void Crop_Click(object sender, RoutedEventArgs e)
        {
            _editor.Tool = _editor.Tool == Tool.Map ? Tool.Brush : Tool.Map;
            Stage.Focus();
        }

        private void ShowError(string what, Exception ex) =>
            MessageBox.Show(this, $"{what}\n\n{ex.Message}", "DM Tool", MessageBoxButton.OK, MessageBoxImage.Warning);

        private void ChangePlacement(Func<MapPlacement, MapPlacement> change)
        {
            var before = _session.Draft.Placement;
            _session.SetPlacement(change(before));
            _session.PushPlacementUndo(before);
        }

        private void MapEye_Click(object sender, RoutedEventArgs e) =>
            ChangePlacement(p => p with { IsVisible = !p.IsVisible });

        private void FitMap_Click(object sender, RoutedEventArgs e) =>
            ChangePlacement(p => _session.Fitted(_session.Draft.Map!, p.Rotation));

        private void RotateMap_Click(object sender, RoutedEventArgs e) =>
            ChangePlacement(p => _session.Fitted(_session.Draft.Map!, (p.Rotation + 90) % 360));

        private void ZoomIn_Click(object sender, RoutedEventArgs e) => _editor.ScaleMap(1.1);
        private void ZoomOut_Click(object sender, RoutedEventArgs e) => _editor.ScaleMap(1 / 1.1);

        private void Zoom_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updating || !IsLoaded || _session.Draft.Map is not { } map) return;
            var p = _session.Draft.Placement;
            _editor.ScaleMap(Math.Pow(2, e.NewValue) * _session.Fitted(map, p.Rotation).Scale / p.Scale);
        }

        /// <summary>Strg + und -: beim Ausmessen die Feldgröße, mit Karte sonst deren Größe im Ausschnitt, sonst die eigene Ansicht.</summary>
        private void ZoomKey(int direction)
        {
            if (_editor.Tool == Tool.Grid) _editor.TuneGrid(0, 0, direction);
            else if (_editor.Tool == Tool.Map) _editor.ScaleMap(Math.Pow(1.05, direction));
            else Stage.ZoomAt(new Point(Stage.ActualWidth / 2, Stage.ActualHeight / 2), Math.Pow(1.2, direction));
        }

        // ---- Raster ausmessen ----

        private void Measure_Click(object sender, RoutedEventArgs e)
        {
            _editor.Tool = _editor.Tool == Tool.Grid ? Tool.Map : Tool.Grid;
            Stage.Focus();
        }

        private void GridCount_Changed(object sender, TextChangedEventArgs e)
        {
            if (!_updating && int.TryParse(GridCount.Text, out int count) && count is >= 1 and <= 200) _editor.MeasureCount = count;
        }

        private async void ApplyGrid(Rect area)
        {
            if (_session.Draft.Map is not { } map) return;
            // Bei gedrehter Karte zählt die Felderzahl entlang der anderen Kante des Kartenbilds
            int count = _editor.MeasureCount;
            if (_session.Draft.Placement.Rotation % 180 != 0) count = Math.Max(1, (int)Math.Round(area.Width / (area.Height / count)));
            var guess = GridFinder.FromArea(area.X, area.Y, area.Width, area.Height, count);

            // Dreht das Mausrad inzwischen weiter, gilt nur das letzte Ergebnis
            int run = ++_gridRun;
            var refined = await map.RefineGridAsync(guess);
            if (run != _gridRun || _session.Draft.Map != map) return;

            var fit = refined ?? guess;
            var before = _session.Draft.Placement;
            _session.SetPlacement(before with { Columns = map.Width / fit.Cell, GridX = fit.OffsetX, GridY = fit.OffsetY });
            _session.PushPlacementUndo(before, merge: true);
            ShowHint("Liegen die Linien auf denen der Karte? Sonst Mausrad für die Felderzahl, Pfeiltasten zum Schieben.");
        }

        private void InchScale_Click(object sender, RoutedEventArgs e)
        {
            if (_settings.TableDiagonal <= 0)
            {
                MessageBox.Show(this, "Dafür muss DM Tool die Größe des Spieltischs kennen. Trage die Bildschirmdiagonale in den Einstellungen ein.",
                    "DM Tool", MessageBoxButton.OK, MessageBoxImage.Information);
                OpenSettings();
                return;
            }
            ApplyTrueScale();
        }

        private void Columns_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key is Key.Enter or Key.Escape) Stage.Focus();
        }

        private void Columns_Commit(object sender, RoutedEventArgs e)
        {
            if (Columns.Text == _columnsShown) return; // angezeigt wird gerundet, unverändert also nichts übernehmen
            double columns = double.TryParse(Columns.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var c) && c is >= 1 and <= 1000 ? c : 0;
            if (_session.Draft.Map != null && Math.Abs(columns - _session.Draft.Placement.Columns) > 0.001)
                ChangePlacement(p => p with { Columns = columns, ShowGrid = p.ShowGrid && columns > 0 });
            UpdateUi();
        }

        private void Grid_Click(object sender, RoutedEventArgs e) => ChangePlacement(p => p with { ShowGrid = !p.ShowGrid });

        // ---- Nebel ----

        private void Fog_Click(object sender, RoutedEventArgs e) => _session.SetFogEnabled(FogCheck.IsChecked == true);
        private void CoverAll_Click(object sender, RoutedEventArgs e) => _session.EditFog(f => f.Fill(false));
        private void RevealAll_Click(object sender, RoutedEventArgs e) => _session.EditFog(f => f.Fill(true));

        private void FogMode_Click(object sender, RoutedEventArgs e)
        {
            _editor.Reveals = RevealMode.IsChecked == true;
            Stage.Focus();
        }

        private void FogOpacity_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updating || !IsLoaded) return;
            _settings.GmFogOpacity = e.NewValue;
            Stage.FogOpacity = e.NewValue;
            Stage.Refresh();
        }

        private void BrushSize_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!_updating && IsLoaded) _settings.FogRevealSize = e.NewValue;
        }

        // ---- Bilder ----

        private async void AddImages_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Bilder hinzufügen",
                Filter = "Bilder|" + string.Join(";", MapDocument.ImageExtensions.Select(x => "*" + x)),
                Multiselect = true
            };
            if (dialog.ShowDialog(this) == true) await AddImagesAsync(dialog.FileNames);
        }

        private async Task AddImagesAsync(IReadOnlyList<string> files)
        {
            var items = new List<ImageItem>();
            var failed = new List<string>();
            foreach (var file in files)
            {
                try
                {
                    var item = await Task.Run(() => ImageItem.Load(file));
                    item.Pose = InitialPose(item);
                    item.IsVisible = !_settings.NewImagesHidden;
                    items.Add(item);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"{file}: {ex.Message}");
                    failed.Add(Path.GetFileName(file));
                }
            }
            if (items.Count > 0)
            {
                _session.AddImages(items);
                _editor.Tool = Tool.Select;
                _editor.Selected = items[^1];
            }
            if (failed.Count > 0) ShowHint("Nicht lesbar: " + string.Join(", ", failed));
        }

        private ImagePose InitialPose(ImageItem item)
        {
            double w = item.Image.PixelWidth, h = item.Image.PixelHeight, sw = TableScene.StageWidth, sh = _session.Draft.StageHeight;
            double scale = Math.Min(_settings.MaxImageSize / Math.Max(w, h), Math.Min(sw / w, sh / h) * 0.95);
            if (!_settings.RandomPlacement) return new ImagePose(sw / 2, sh / 2, scale, 0);

            double angle = (_random.NextDouble() * 20 - 10) * Math.PI / 180;
            // Halbe Ausdehnung des gedrehten Bildes: so liegt es immer vollständig auf dem Tisch
            double halfW = (w * Math.Cos(angle) + h * Math.Abs(Math.Sin(angle))) * scale / 2;
            double halfH = (h * Math.Cos(angle) + w * Math.Abs(Math.Sin(angle))) * scale / 2;
            if (halfW * 2 > sw || halfH * 2 > sh) return new ImagePose(sw / 2, sh / 2, scale, 0);
            return new ImagePose(
                halfW + _random.NextDouble() * (sw - 2 * halfW), halfH + _random.NextDouble() * (sh - 2 * halfH),
                scale, StageEditor.Normalize(angle * 180 / Math.PI));
        }

        private void RemoveImage_Click(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is ImageItem i) _session.RemoveImages(new[] { i });
        }

        private void HideAll_Click(object sender, RoutedEventArgs e) =>
            _session.Batch(() => { foreach (var i in _session.Draft.Images) i.IsVisible = false; });

        private void ImageList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updating || ImageList.SelectedItem is not ImageItem i) return;
            _editor.Tool = Tool.Select;
            _editor.Selected = i;
        }

        // ---- Spieltisch ----

        private void Mode_Click(object sender, RoutedEventArgs e)
        {
            if (PrepareMode.IsChecked == true) _session.StartPreparing();
            else if (_session.IsPreparing)
            {
                if (_session.HasPendingChanges)
                {
                    var answer = MessageBox.Show(this, "Es gibt Änderungen, die die Spieler noch nicht sehen. Jetzt live schalten?\n\n„Nein“ verwirft sie.",
                        "DM Tool", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (answer == MessageBoxResult.No) _session.Discard();
                    if (answer == MessageBoxResult.Cancel) { UpdateUi(); return; }
                }
                _session.GoLive();
            }
            Stage.Focus();
        }

        private void Publish_Click(object sender, RoutedEventArgs e) => _session.Publish();
        private void Discard_Click(object sender, RoutedEventArgs e) => _session.Discard();
        private void Undo_Click(object sender, RoutedEventArgs e) => _session.Undo();
        private void Redo_Click(object sender, RoutedEventArgs e) => _session.Redo();
        private void Blackout_Click(object sender, RoutedEventArgs e) => _session.IsBlackout = BlackoutButton.IsChecked == true;
        private void PlayerView_Click(object sender, RoutedEventArgs e) => UpdateUi();
        private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();
        private void Help_Click(object sender, RoutedEventArgs e) => HelpWindow.ShowFor(this);
        private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

        private void TogglePlayerView()
        {
            PlayerViewButton.IsChecked = PlayerViewButton.IsChecked != true;
            UpdateUi();
        }

        private void Tool_Click(object sender, RoutedEventArgs e)
        {
            _editor.Tool = Enum.Parse<Tool>((string)((FrameworkElement)sender).Tag);
            Stage.Focus();
        }

        private void OpenSettings()
        {
            double diagonal = _settings.TableDiagonal;
            new SettingsWindow(_settings) { Owner = this }.ShowDialog();
            _settings.Save();
            _table.Detect();
            if (Math.Abs(_settings.TableDiagonal - diagonal) > 0.01) ApplyTrueScale();
            UpdateUi();
        }

        // ---- Dateien hereinziehen ----

        private static string[] DroppedFiles(DragEventArgs e) => e.Data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>();

        private void OnDrag(object sender, DragEventArgs e)
        {
            var files = DroppedFiles(e);
            bool other = files.Length == 0 && IncomingImages.MayContainImage(e.Data);
            bool map = other || (files.Length == 1 && MapDocument.IsMap(files[0])), image = other || files.Any(MapDocument.IsImage);
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (!map && !image) return;

            DropZones.Visibility = Visibility.Visible;
            bool left = e.GetPosition(DropZones).X < DropZones.ActualWidth / 2;
            DropMap.Opacity = map ? 1 : 0.35;
            DropImage.Opacity = image ? 1 : 0.35;
            DropMap.BorderBrush = (Brush)Resources_(left && map ? "Accent" : "Line");
            DropImage.BorderBrush = (Brush)Resources_(!left && image ? "Accent" : "Line");
            if (left ? map : image) e.Effects = DragDropEffects.Copy;
        }

        private void OnDragLeave(object sender, DragEventArgs e)
        {
            var p = e.GetPosition(Root);
            if (p.X <= 0 || p.Y <= 0 || p.X >= Root.ActualWidth || p.Y >= Root.ActualHeight) DropZones.Visibility = Visibility.Collapsed;
        }

        private async void OnDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            bool left = e.GetPosition(DropZones).X < DropZones.ActualWidth / 2;
            DropZones.Visibility = Visibility.Collapsed;
            if (left && DroppedFiles(e).Length > 1) return;
            await AcceptAsync(IncomingImages.Read(e.Data), left, "Darin war kein lesbares Bild. Im Browser hilft „Bild kopieren“ und dann Strg+V.");
        }

        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    }
}
