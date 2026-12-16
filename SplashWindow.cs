using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ImplantPlan
{
    /// <summary>Pantalla de inicio con el banner de la marca (solo código).</summary>
    public sealed class SplashWindow : Window
    {
        public SplashWindow(string version, bool portable)
        {
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false; Topmost = true;
            Width = 640; Height = 216;
            Background = new SolidColorBrush(Color.FromRgb(0xF3, 0xF8, 0xFF));
            var grid = new Grid();
            var img = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/banner-claro.png")), Stretch = Stretch.Uniform };
            grid.Children.Add(img);
            grid.Children.Add(new TextBlock
            {
                Text = "v" + version + (portable ? " · portable" : ""),
                Foreground = new SolidColorBrush(Color.FromRgb(0x0B, 0x4F, 0xA8)),
                FontSize = 12, Margin = new Thickness(0, 0, 14, 8),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom
            });
            Content = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(0x2E, 0x8F, 0xF0)), BorderThickness = new Thickness(1), Child = grid };
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
            t.Tick += (s, e) => { t.Stop(); Close(); };
            t.Start();
        }
    }
}
