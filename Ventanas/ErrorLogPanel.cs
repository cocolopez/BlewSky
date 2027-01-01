using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ImplantPlan
{
    /// <summary>Panel (construido en código) que muestra el registro de errores: lista a la izquierda y detalle a la derecha.</summary>
    public sealed class ErrorLogPanel : UserControl
    {
        readonly ListBox list = new ListBox();
        readonly TextBox detail = new TextBox();
        readonly TextBlock title = new TextBlock();
        public Action OnClose;

        static SolidColorBrush Br(byte r, byte g, byte b) { return new SolidColorBrush(Color.FromRgb(r, g, b)); }

        public ErrorLogPanel()
        {
            var bg = Br(0x0E, 0x1A, 0x2B); var fg = Br(0xE3, 0xEE, 0xFA); var edge = Br(0x24, 0x40, 0x5F);
            Background = bg;

            var root = new DockPanel { LastChildFill = true };

            var bar = new DockPanel { Margin = new Thickness(8, 4, 8, 4) };
            DockPanel.SetDock(bar, Dock.Top);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(buttons, Dock.Right);
            buttons.Children.Add(MakeButton("Copiar todo", (s, e) => CopyAll()));
            buttons.Children.Add(MakeButton("Limpiar", (s, e) => ErrorLog.Clear()));
            buttons.Children.Add(MakeButton("Abrir carpeta", (s, e) => OpenFolder()));
            buttons.Children.Add(MakeButton("Cerrar", (s, e) => { if (OnClose != null) OnClose(); }));
            bar.Children.Add(buttons);
            title.FontWeight = FontWeights.SemiBold; title.Foreground = fg; title.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(title);
            root.Children.Add(bar);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
            list.Background = bg; list.Foreground = fg; list.BorderBrush = edge; list.Margin = new Thickness(8, 0, 4, 8);
            list.SelectionChanged += (s, e) => ShowSelected();
            Grid.SetColumn(list, 0);
            detail.IsReadOnly = true; detail.Background = Br(0x08, 0x11, 0x1F); detail.Foreground = fg; detail.BorderBrush = edge;
            detail.FontFamily = new FontFamily("Consolas"); detail.FontSize = 11; detail.TextWrapping = TextWrapping.NoWrap;
            detail.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; detail.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            detail.Margin = new Thickness(4, 0, 8, 8);
            Grid.SetColumn(detail, 1);
            grid.Children.Add(list); grid.Children.Add(detail);
            root.Children.Add(grid);
            Content = root;

            ErrorLog.Added += e => Dispatcher.BeginInvoke(new Action(Reload));
            ErrorLog.Cleared += () => Dispatcher.BeginInvoke(new Action(Reload));
            Reload();
        }

        static Button MakeButton(string text, RoutedEventHandler click)
        {
            var b = new Button { Content = text, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
            b.Click += click;
            return b;
        }

        public void Reload()
        {
            var all = ErrorLog.Snapshot();
            title.Text = "Registro de errores  (" + all.Count + ")";
            list.Items.Clear();
            foreach (var e in all) list.Items.Add(new ListBoxItem { Content = e.ToString(), Tag = e, ToolTip = e.Message });
            if (list.Items.Count > 0)
            {
                list.SelectedIndex = list.Items.Count - 1;
                list.ScrollIntoView(list.SelectedItem);
            }
            else detail.Text = "Sin errores. Si el programa tiene un problema, aparece acá sin cerrarse.";
        }

        void ShowSelected()
        {
            var it = list.SelectedItem as ListBoxItem;
            var e = it == null ? null : it.Tag as ErrorEntry;
            if (e == null) return;
            detail.Text = e.Time.ToString("yyyy-MM-dd HH:mm:ss") + "  [" + e.Source + "]" + (e.Repeats > 1 ? "  (se repitió " + e.Repeats + " veces)" : "") +
                          Environment.NewLine + Environment.NewLine + (string.IsNullOrEmpty(e.Detail) ? e.Message : e.Detail);
        }

        void CopyAll()
        {
            try { Clipboard.SetText(ErrorLog.FormatAll()); } catch (Exception) { }
        }

        void OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(ErrorLog.LogDirectory);
                Process.Start(new ProcessStartInfo { FileName = ErrorLog.LogDirectory, UseShellExecute = true });
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Abrir carpeta del registro"); }
        }
    }
}
