using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>
    /// Maximizar una vista: doble clic (con la herramienta Navegar; en el 3D siempre) o tecla M con el mouse encima.
    /// Se restaura con otro doble clic, Esc o el botón "Restaurar". La vista se mueve a una capa que cubre todas las demás y vuelve a su lugar.
    /// </summary>
    public partial class MainWindow
    {
        FrameworkElement maxEl;
        DependencyObject maxParent;
        int maxIdx = -1;

        void InitMaximize()
        {
            PreviewMouseLeftButtonDown += Max_MouseDown;
        }

        static DependencyObject ParentOf(DependencyObject d)
        {
            if (d is Visual || d is Visual3D) return VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d);
            return LogicalTreeHelper.GetParent(d);
        }

        static T FindUp<T>(DependencyObject d) where T : class
        {
            while (d != null)
            {
                var t = d as T;
                if (t != null) return t;
                d = ParentOf(d);
            }
            return null;
        }

        static bool IsInside(DependencyObject d, DependencyObject ancestor)
        {
            while (d != null)
            {
                if (ReferenceEquals(d, ancestor)) return true;
                d = ParentOf(d);
            }
            return false;
        }

        /// <summary>La vista que hay bajo un elemento: un corte 2D, o el bloque 3D / volumen.</summary>
        FrameworkElement ViewUnder(DependencyObject src)
        {
            var sv = FindUp<SliceView>(src);
            if (sv != null) return sv;
            if (Tabs != null && IsInside(src, Tabs)) return Tabs;
            return null;
        }

        void Max_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            var src = e.OriginalSource as DependencyObject;
            if (src == null) return;
            if (maxEl != null)
            {
                if (IsInside(src, MaxHost)) { MaxRestore(); e.Handled = true; }
                return;
            }
            var el = ViewUnder(src);
            if (el == null) return;
            // con otras herramientas el doble clic es doble acción (dos puntos, dos implantes): solo se usa con Navegar
            if (el is SliceView && tool != Tool.Nav) return;
            Maximize(el);
            e.Handled = true;
        }

        bool HandleMaxKeys(KeyEventArgs e)
        {
            if (e.Key == Key.Escape && maxEl != null) { MaxRestore(); return true; }
            if (e.Key == Key.M && Keyboard.Modifiers == ModifierKeys.None && !(Keyboard.FocusedElement is TextBox))
            {
                if (maxEl != null) { MaxRestore(); return true; }
                var el = ViewUnder(Mouse.DirectlyOver as DependencyObject);
                if (el != null) { Maximize(el); return true; }
            }
            return false;
        }

        void Maximize(FrameworkElement el)
        {
            if (el == null || maxEl != null) return;
            var p = el.Parent;
            var panel = p as Panel; var deco = p as Decorator; var cc = p as ContentControl;
            if (panel == null && deco == null && cc == null) return;
            if (panel != null) { maxIdx = panel.Children.IndexOf(el); panel.Children.Remove(el); }
            else if (deco != null) deco.Child = null;
            else cc.Content = null;
            maxParent = p; maxEl = el;
            MaxBody.Child = el;
            MaxHost.Visibility = Visibility.Visible;
            if (vol != null) RefreshAll(true);
        }

        void MaxRestore()
        {
            if (maxEl == null) return;
            var el = maxEl; var p = maxParent;
            MaxBody.Child = null;
            MaxHost.Visibility = Visibility.Collapsed;
            var panel = p as Panel; var deco = p as Decorator; var cc = p as ContentControl;
            if (panel != null) panel.Children.Insert(Math.Max(0, Math.Min(maxIdx, panel.Children.Count)), el);
            else if (deco != null) deco.Child = el;
            else if (cc != null) cc.Content = el;
            maxEl = null; maxParent = null; maxIdx = -1;
            if (vol != null) RefreshAll(true);
        }

        void MaxRestore_Click(object sender, RoutedEventArgs e) { MaxRestore(); }
    }
}
