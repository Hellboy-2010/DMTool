using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace DMTool.Core
{
    /// <summary>Angeschlossener Bildschirm; Bounds in physischen Pixeln.</summary>
    public sealed record MonitorInfo(string Id, string Name, Int32Rect Bounds, bool IsPrimary, double DiagonalInches)
    {
        public string Description =>
            $"{Bounds.Width} × {Bounds.Height}" +
            (DiagonalInches > 0 ? $", etwa {DiagonalInches:F0} Zoll" : "") +
            (IsPrimary ? ", Hauptbildschirm" : "");
    }

    public static class Monitors
    {
        public static List<MonitorInfo> All()
        {
            var names = FriendlyNames();
            var list = new List<MonitorInfo>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr handle, IntPtr _, IntPtr _, IntPtr _) =>
            {
                var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
                if (GetMonitorInfo(handle, ref info))
                {
                    var r = info.rcMonitor;
                    names.TryGetValue(info.szDevice, out var named);
                    string name = string.IsNullOrWhiteSpace(named.Name) ? $"Bildschirm {list.Count + 1}" : named.Name;
                    list.Add(new MonitorInfo(named.Path ?? info.szDevice, name,
                        new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top),
                        (info.dwFlags & 1) != 0, Diagonal(info.szDevice)));
                }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        /// <summary>
        /// Sucht den Spieltisch: erst den gemerkten Bildschirm (auch an anderem Anschluss), ohne Auswahl den größten
        /// Zusatzbildschirm. Fehlt der gemerkte, wird bewusst kein anderer genommen, damit die
        /// Spieleransicht nie ungefragt auf dem Bildschirm des Spielleiters landet.
        /// </summary>
        public static MonitorInfo? FindTable(IReadOnlyList<MonitorInfo> all, string id, string name)
        {
            if (id.Length > 0)
            {
                var exact = all.FirstOrDefault(m => m.Id == id);
                if (exact != null) return exact;
                var sameName = all.Where(m => m.Name == name && !m.IsPrimary).ToList();
                return sameName.Count == 1 ? sameName[0] : null;
            }
            return all.Where(m => !m.IsPrimary)
                .OrderByDescending(m => m.DiagonalInches).ThenByDescending(m => (long)m.Bounds.Width * m.Bounds.Height)
                .FirstOrDefault();
        }

        /// <summary>Bildschirm, auf dem das Fenster überwiegend liegt, in physischen Pixeln.</summary>
        public static Int32Rect BoundsOf(IntPtr window)
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            GetMonitorInfo(MonitorFromWindow(window, 2), ref info);
            var r = info.rcMonitor;
            return new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        }

        public static void Place(IntPtr window, Int32Rect bounds, bool topmost)
        {
            // Zweimal: Beim Wechsel auf einen Bildschirm mit anderer Skalierung passt WPF die Größe
            // nach dem ersten Aufruf an, der zweite stellt sie richtig.
            for (int i = 0; i < 2; i++)
                SetWindowPos(window, topmost ? new IntPtr(-1) : IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height, topmost ? 0x0010u : 0x0014u);
        }

        private static double Diagonal(string device)
        {
            var dc = CreateDC(device, null, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) return 0;
            double w = GetDeviceCaps(dc, 4), h = GetDeviceCaps(dc, 6); // HORZSIZE, VERTSIZE in mm
            DeleteDC(dc);
            return Math.Sqrt(w * w + h * h) / 25.4;
        }

        // Windows-Gerätename (\\.\DISPLAY1) auf Modellname und dauerhaften Gerätepfad abbilden
        private static Dictionary<string, (string Name, string? Path)> FriendlyNames()
        {
            var result = new Dictionary<string, (string, string?)>();
            try
            {
                const uint activePaths = 2;
                if (GetDisplayConfigBufferSizes(activePaths, out uint pathCount, out uint modeCount) != 0) return result;
                var paths = new PATH_INFO[pathCount];
                var modes = new MODE_INFO[modeCount];
                if (QueryDisplayConfig(activePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0) return result;

                foreach (var p in paths.Take((int)pathCount))
                {
                    var source = new SOURCE_NAME { type = 1, size = (uint)Marshal.SizeOf<SOURCE_NAME>(), adapter = p.sourceAdapter, id = p.sourceId };
                    var target = new TARGET_NAME { type = 2, size = (uint)Marshal.SizeOf<TARGET_NAME>(), adapter = p.targetAdapter, id = p.targetId };
                    if (DisplayConfigGetDeviceInfo(ref source) != 0 || DisplayConfigGetDeviceInfo(ref target) != 0) continue;
                    // Bei duplizierten Anzeigen teilen sich mehrere Monitore einen Gerätenamen; der erste genügt
                    if (!string.IsNullOrEmpty(source.device))
                        result.TryAdd(source.device, (target.friendlyName, string.IsNullOrEmpty(target.devicePath) ? null : target.devicePath));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Monitornamen nicht lesbar: {ex.Message}");
            }
            return result;
        }

        private delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        // Pack = 4: LUID ist in Windows nur auf 4 Byte ausgerichtet, die Struktur also genau 72 Byte groß
        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct PATH_INFO
        {
            public long sourceAdapter;
            public uint sourceId, sourceMode, sourceFlags;
            public long targetAdapter;
            public uint targetId, targetMode, technology, rotation, scaling, refreshNumerator, refreshDenominator, scanLine;
            public int targetAvailable;
            public uint targetFlags;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential, Size = 64)]
        private struct MODE_INFO { public uint type; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        private struct SOURCE_NAME
        {
            public uint type, size;
            public long adapter;
            public uint id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        private struct TARGET_NAME
        {
            public uint type, size;
            public long adapter;
            public uint id;
            public uint flags, technology;
            public ushort manufacturer, product;
            public uint connector;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string friendlyName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string devicePath;
        }

        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] PATH_INFO[] paths, ref uint modeCount, [Out] MODE_INFO[] modes, IntPtr topology);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME name);
        [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME name);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateDC(string driver, string? device, string? output, IntPtr mode);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr dc, int index);
    }
}
