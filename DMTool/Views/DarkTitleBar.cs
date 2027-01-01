using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DMTool.Views
{
    public static class DarkTitleBar
    {
        public static void Apply(Window window) => window.SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(window).Handle;
            int on = 1, bar = 0x282624; // Farbe der oberen Leiste (BGR)
            DwmSetWindowAttribute(handle, 20, ref on, 4);  // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(handle, 35, ref bar, 4); // DWMWA_CAPTION_COLOR, ab Windows 11
        };

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
