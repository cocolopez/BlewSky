using System;
using System.Windows;

namespace ImplantPlan
{
    /// <summary>
    /// Barra de título propia (botones rojo / amarillo / verde estilo macOS) en lugar del borde de Windows.
    /// La ventana usa WindowChrome: conserva arrastre, doble clic para maximizar, Aero Snap y el redimensionado por los bordes.
    /// </summary>
    public partial class MainWindow
    {
        void Chrome_Close(object sender, RoutedEventArgs e) { Close(); }

        void Chrome_Minimize(object sender, RoutedEventArgs e) { WindowState = WindowState.Minimized; }

        void Chrome_MaxRestore(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        void Window_StateChangedChrome(object sender, EventArgs e) { ApplyChromeState(); }

        /// <summary>
        /// Maximizada, una ventana sin borde de Windows se pasa del monitor por el grosor del marco de redimensionado:
        /// se compensa con un margen. En pantalla completa no hay marco ni barra de título.
        /// </summary>
        void ApplyChromeState()
        {
            if (WinFrame == null || TitleBar == null) return;
            if (isFull)
            {
                TitleBar.Visibility = Visibility.Collapsed;
                WinFrame.Margin = new Thickness(0);
                WinFrame.BorderThickness = new Thickness(0);
                return;
            }
            TitleBar.Visibility = Visibility.Visible;
            bool max = WindowState == WindowState.Maximized;
            var t = SystemParameters.WindowResizeBorderThickness;
            WinFrame.Margin = max ? new Thickness(t.Left, t.Top, t.Right, t.Bottom) : new Thickness(0);
            WinFrame.BorderThickness = max ? new Thickness(0) : new Thickness(1);
        }
    }
}
