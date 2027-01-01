using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ImplantPlan
{
    /// <summary>Aviso médico del primer inicio (construido en código). DialogResult = true si el usuario lo acepta.</summary>
    public sealed class NoticeWindow : Window
    {
        public NoticeWindow()
        {
            Title = "Aviso importante";
            Width = 560;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            Foreground = new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA));

            var accent = new SolidColorBrush(Color.FromRgb(0x2E, 0x8F, 0xF0));
            var panel = new StackPanel { Margin = new Thickness(28, 24, 28, 22) };
            panel.Children.Add(new TextBlock { Text = "Aviso importante", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            panel.Children.Add(new TextBlock
            {
                Text = Legal.MedicalNotice, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x7A)),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12)
            });
            foreach (var p in Legal.Points)
            {
                var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var dot = new TextBlock { Text = "•", Foreground = accent, FontWeight = FontWeights.Bold };
                var txt = new TextBlock { Text = p, TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(txt, 1);
                row.Children.Add(dot); row.Children.Add(txt);
                panel.Children.Add(row);
            }
            panel.Children.Add(new TextBlock
            {
                Text = "Al continuar declarás haber leído este aviso. Lo podés volver a leer en Ayuda → Uso y aviso importante.",
                TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3)), Margin = new Thickness(0, 14, 0, 16)
            });

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var exit = new Button { Content = "Salir", Padding = new Thickness(18, 5, 18, 5), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            var ok = new Button { Content = "Entendido, continuar", Padding = new Thickness(18, 5, 18, 5), IsDefault = true };
            var accentStyle = TryFindResource("AccentBtn") as Style;
            if (accentStyle != null) ok.Style = accentStyle;
            ok.Click += (s, e) => { DialogResult = true; };
            buttons.Children.Add(exit); buttons.Children.Add(ok);
            panel.Children.Add(buttons);
            Content = panel;
        }
    }
}
