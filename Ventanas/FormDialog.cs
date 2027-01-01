using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ImplantPlan
{
    /// <summary>Un campo del formulario: texto, lista de opciones o casilla.</summary>
    public sealed class FormField
    {
        public string Label = "";
        /// <summary>Texto inicial. Con Options: el texto de la opción elegida al comienzo. Con IsCheck: "1" tildada, "0" no.</summary>
        public string Text = "";
        public string[] Options;
        public bool IsCheck;
        public string Hint = "";
    }

    /// <summary>Formulario simple construido en código (para los diálogos de ajustes). Devuelve los valores como texto.</summary>
    public sealed class FormDialog : Window
    {
        readonly List<Control> controls = new List<Control>();
        public int Result;            // 0 = cancelar, 1 = aceptar, 2 = botón extra
        public string[] Values = new string[0];

        public FormDialog(string title, string intro, IList<FormField> fields, string okText, string extraText)
        {
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Blewsky;component/Theme.xaml") }); }
            catch (Exception ex) { ErrorLog.Add(ex, "Formulario: tema"); }
            Title = title; Width = 480; SizeToContent = SizeToContent.Height; MaxHeight = 760;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = TryFindResource("Bg") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            Foreground = TryFindResource("Txt") as Brush ?? new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA));
            var dim = TryFindResource("TxtDim") as Brush ?? new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3));

            var root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
            if (!string.IsNullOrEmpty(intro))
                root.Children.Add(new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(0, 0, 0, 10) });
            foreach (var f in fields)
            {
                Control c;
                if (f.IsCheck)
                    c = new CheckBox { Content = f.Label, IsChecked = f.Text == "1", Foreground = Foreground, Margin = new Thickness(0, 6, 0, 2) };
                else
                {
                    root.Children.Add(new TextBlock { Text = f.Label, Margin = new Thickness(0, 6, 0, 2), TextWrapping = TextWrapping.Wrap });
                    if (f.Options != null)
                    {
                        var cb = new ComboBox();
                        foreach (var o in f.Options) cb.Items.Add(o);
                        int idx = Array.IndexOf(f.Options, f.Text);
                        cb.SelectedIndex = idx >= 0 ? idx : 0;
                        c = cb;
                    }
                    else c = new TextBox { Text = f.Text, VerticalContentAlignment = VerticalAlignment.Center };
                }
                controls.Add(c);
                root.Children.Add(c);
                if (!string.IsNullOrEmpty(f.Hint))
                    root.Children.Add(new TextBlock { Text = f.Hint, TextWrapping = TextWrapping.Wrap, Foreground = dim, FontSize = 11, Margin = new Thickness(0, 1, 0, 0) });
            }
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = new Button { Content = "Cancelar", Padding = new Thickness(16, 5, 16, 5), Margin = new Thickness(0, 0, 8, 0), IsCancel = true };
            buttons.Children.Add(cancel);
            if (!string.IsNullOrEmpty(extraText))
            {
                var extra = new Button { Content = extraText, Padding = new Thickness(16, 5, 16, 5), Margin = new Thickness(0, 0, 8, 0) };
                extra.Click += (s, e) => { Collect(); Result = 2; DialogResult = true; };
                buttons.Children.Add(extra);
            }
            var ok = new Button { Content = okText, Padding = new Thickness(18, 5, 18, 5), IsDefault = true };
            var accentStyle = TryFindResource("AccentBtn") as Style;
            if (accentStyle != null) ok.Style = accentStyle;
            ok.Click += (s, e) => { Collect(); Result = 1; DialogResult = true; };
            buttons.Children.Add(ok);
            root.Children.Add(buttons);
            Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }

        void Collect()
        {
            Values = new string[controls.Count];
            for (int i = 0; i < controls.Count; i++)
            {
                var c = controls[i];
                if (c is CheckBox) Values[i] = ((CheckBox)c).IsChecked == true ? "1" : "0";
                else if (c is ComboBox) Values[i] = ((ComboBox)c).SelectedIndex.ToString(CultureInfo.InvariantCulture);
                else Values[i] = ((TextBox)c).Text ?? "";
            }
        }

        /// <summary>Muestra el formulario. Devuelve 0 (cancelar), 1 (aceptar) o 2 (botón extra).</summary>
        public static int Ask(Window owner, string title, string intro, IList<FormField> fields, out string[] values, string okText = "Aceptar", string extraText = null)
        {
            var d = new FormDialog(title, intro, fields, okText, extraText) { Owner = owner };
            bool? r = d.ShowDialog();
            values = d.Values;
            return r == true ? d.Result : 0;
        }

        public static double Num(string s, double def)
        {
            double v;
            return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }
    }
}
