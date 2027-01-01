using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DMTool.Core;

namespace DMTool.Views
{
    /// <summary>Randloses Fenster auf dem Spieltisch. Nimmt keine Eingaben an.</summary>
    public sealed class TableWindow : Window
    {
        private readonly StageView _view;
        private readonly Border _black = new() { Background = Brushes.Black, Visibility = Visibility.Collapsed };
        private Int32Rect _bounds;

        public bool IsSeeThrough { get; }

        public TableWindow(TableScene scene, Int32Rect bounds, bool seeThrough)
        {
            IsSeeThrough = seeThrough;
            _bounds = bounds;
            Title = "DM Tool - Spieltisch";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = seeThrough;
            Background = seeThrough ? Brushes.Transparent : Brushes.Black;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Cursor = Cursors.None;
            IsHitTestVisible = false;
            _view = new StageView { IsPlayerView = true, IsTransparent = seeThrough, Scene = scene };
            Content = new Grid { Children = { _view, _black } };
            SourceInitialized += (_, _) =>
            {
                var handle = new WindowInteropHelper(this).Handle;
                // Klicks durchlassen, nicht aktivieren, nicht in Alt+Tab zeigen
                SetWindowLong(handle, GwlExStyle, GetWindowLong(handle, GwlExStyle) | 0x20 | 0x80 | 0x08000000);
                Place(_bounds);
            };
            Loaded += (_, _) => Place(_bounds);
        }

        public void Place(Int32Rect bounds)
        {
            _bounds = bounds;
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero) Monitors.Place(handle, bounds, topmost: true);
        }

        public void Update(bool blackout)
        {
            _black.Visibility = blackout ? Visibility.Visible : Visibility.Collapsed;
            _view.Refresh();
        }

        private const int GwlExStyle = -20;
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
    }

    /// <summary>Sorgt dafür, dass die Spieleransicht auf dem richtigen Bildschirm liegt, oder nirgends.</summary>
    public sealed class TableOutput
    {
        private readonly TableSession _session;
        private readonly Settings _settings;
        private TableWindow? _window;

        public MonitorInfo? Monitor { get; private set; }
        public int MonitorCount { get; private set; }

        public TableOutput(TableSession session, Settings settings)
        {
            _session = session;
            _settings = settings;
            session.Changed += Update;
        }

        /// <summary>Bildschirme neu einlesen, z.B. nach Ein- oder Ausstecken.</summary>
        public void Detect()
        {
            IReadOnlyList<MonitorInfo> all = Monitors.All();
            MonitorCount = all.Count;
            Monitor = Monitors.FindTable(all, _settings.TableScreenId, _settings.TableScreenName);
            if (Monitor == null)
            {
                Close();
                return;
            }
            _session.SetStageHeight(TableScene.StageWidth * Monitor.Bounds.Height / Monitor.Bounds.Width);
            _window?.Place(Monitor.Bounds);
            Update();
        }

        private void Update()
        {
            if (Monitor == null) return;
            bool seeThrough = _session.Live.Map == null && _settings.TransparentWithoutMap;
            if (_window == null || _window.IsSeeThrough != seeThrough)
            {
                // Durchsichtigkeit lässt sich nur beim Erzeugen festlegen; das neue Fenster deckt das alte erst ab
                var old = _window;
                _window = new TableWindow(_session.Live, Monitor.Bounds, seeThrough);
                _window.Update(_session.IsBlackout);
                _window.Show();
                old?.Close();
            }
            _window.Update(_session.IsBlackout);
        }

        public void Close()
        {
            _window?.Close();
            _window = null;
        }
    }
}
