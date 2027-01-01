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
            int on = 1;
            DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 20, ref on, 4); // DWMWA_USE_IMMERSIVE_DARK_MODE
        };

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
