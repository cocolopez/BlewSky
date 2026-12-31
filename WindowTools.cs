using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using HelixToolkit.Wpf;

namespace ImplantPlan
{
    /// <summary>Deshacer/rehacer, progreso y cancelar, iguales en todas las ventanas de trabajo.</summary>
    static class WindowTools
    {
        const int Limite = 10;

        /// <summary>
        /// capture devuelve el estado como texto (o null) y restore lo vuelve a aplicar; si son null no hay historial.
        /// El historial se anota solo, después de cada clic o tecla que cambie el estado.
        /// </summary>
        public static void Attach(Window w, Panel side, Func<bool> busy, Func<string> capture = null, Action<string> restore = null, HelixViewport3D view = null)
        {
            var bar = new ProgressBar { Height = 8, IsIndeterminate = true, Visibility = Visibility.Collapsed };
            var cancel = new Button { Content = "Cancelar", Visibility = Visibility.Collapsed, Margin = new Thickness(0, 3, 0, 3) };
            cancel.Click += (s, e) => Cancelacion.Pedida = true;
            side.Children.Insert(0, cancel); side.Children.Insert(0, bar);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            bool was = false;
            timer.Tick += (s, e) =>
            {
                bool now = busy();
                if (now == was) return;
                was = now;
                bar.Visibility = cancel.Visibility = now ? Visibility.Visible : Visibility.Collapsed;
                if (!now) Cancelacion.Pedida = false;
            };
            timer.Start();
            w.Closed += (s, e) => { timer.Stop(); if (busy()) Cancelacion.Pedida = false; };
            if (capture == null || restore == null) return;

            var undo = new List<string>(); var redo = new List<string>();
            string last = null;
            Action record = () => w.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (busy()) return;
                try
                {
                    var state = capture();
                    if (state == null || state == last) return;
                    if (last != null) { undo.Add(last); if (undo.Count > Limite) undo.RemoveAt(0); redo.Clear(); }
                    last = state;
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Historial"); }
            }));
            Action<bool> step = back =>
            {
                var from = back ? undo : redo; var to = back ? redo : undo;
                if (busy() || from.Count == 0) return;
                var state = from[from.Count - 1]; from.RemoveAt(from.Count - 1);
                if (last != null) to.Add(last);
                var camera = view == null ? null : view.Camera;
                var position = camera == null ? new Point3D() : camera.Position;
                var look = camera == null ? new Vector3D() : camera.LookDirection;
                try { restore(state); last = capture(); }
                catch (Exception ex) { ErrorLog.Add(ex, "Deshacer"); MessageBox.Show(w, ex.Message, "Deshacer"); }
                if (camera != null) { camera.Position = position; camera.LookDirection = look; }
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var back1 = new Button { Content = "↶ Deshacer", Margin = new Thickness(0, 0, 6, 3), Padding = new Thickness(6, 2, 6, 2) };
            var next = new Button { Content = "↷ Rehacer", Margin = new Thickness(0, 0, 0, 3), Padding = new Thickness(6, 2, 6, 2) };
            back1.Click += (s, e) => step(true); next.Click += (s, e) => step(false);
            row.Children.Add(back1); row.Children.Add(next);
            side.Children.Insert(0, row);
            w.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((s, e) =>
            {
                // los propios botones de historial no anotan
                if (e.OriginalSource != back1 && e.OriginalSource != next) record();
            }), true);
            w.AddHandler(UIElement.KeyUpEvent, new KeyEventHandler((s, e) => { if (e.Key == Key.Enter) record(); }), true);
            w.PreviewKeyDown += (s, e) =>
            {
                if (e.OriginalSource is TextBox || (Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
                if (e.Key == Key.Z) { step(true); e.Handled = true; }
                else if (e.Key == Key.Y) { step(false); e.Handled = true; }
            };
            w.Loaded += (s, e) => record();
        }
    }
}

namespace ImplantPlan
{
    static class Escape
    {
        /// <summary>Esc cancela el cálculo en curso, en las ventanas que bloquean su panel mientras calculan.</summary>
        public static void Cancela(Window w, Func<bool> busy)
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            bool asked = false;
            timer.Tick += (s, e) => { if (asked && !busy()) { asked = false; Cancelacion.Pedida = false; timer.Stop(); } };
            w.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Escape || !busy()) return;
                asked = true; Cancelacion.Pedida = true; timer.Start(); e.Handled = true;
            };
            w.Closed += (s, e) => { if (asked) Cancelacion.Pedida = false; timer.Stop(); };
        }
    }
}
