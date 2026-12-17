using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ImplantPlan
{
    /// <summary>
    /// Pinta la barra de título nativa con los colores del programa en las ventanas secundarias (diálogos).
    /// Windows 11: barra azul oscura, borde y texto del tema. Windows 10: barra oscura. Si algo falla, no pasa nada.
    /// </summary>
    static class DwmHelper
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWA_BORDER_COLOR = 34;
        const int DWMWA_CAPTION_COLOR = 35;
        const int DWMWA_TEXT_COLOR = 36;

        // COLORREF = 0x00BBGGRR
        static int Rgb(byte r, byte g, byte b) { return r | (g << 8) | (b << 16); }

        static void Set(IntPtr h, int attr, int value)
        {
            try { DwmSetWindowAttribute(h, attr, ref value, sizeof(int)); }
            catch (Exception) { }
        }

        public static void Apply(Window w)
        {
            try
            {
                var h = new WindowInteropHelper(w).Handle;
                if (h == IntPtr.Zero) return;
                Set(h, DWMWA_USE_IMMERSIVE_DARK_MODE, 1);
                Set(h, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, 1);
                Set(h, DWMWA_CAPTION_COLOR, Rgb(0x0B, 0x18, 0x2A));
                Set(h, DWMWA_BORDER_COLOR, Rgb(0x24, 0x40, 0x5F));
                Set(h, DWMWA_TEXT_COLOR, Rgb(0xE3, 0xEE, 0xFA));
                Set(h, DWMWA_WINDOW_CORNER_PREFERENCE, 2); // esquinas redondeadas (Windows 11)
            }
            catch (Exception) { }
        }
    }
}
