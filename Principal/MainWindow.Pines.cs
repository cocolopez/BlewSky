using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    /// <summary>Pines de fijación sobre la guía ya generada.</summary>
    public partial class MainWindow
    {
        void Pines_Click(object sender, RoutedEventArgs e)
        {
            if (guideMesh == null) { MessageBox.Show(this, "Primero generá la guía."); return; }
            if (!ExigirGuiaVigente()) return;
            var view = new HelixViewport3D(); view.Children.Add(new DefaultLights());
            var model = new ModelVisual3D { Content = MakeModel(ToGeometry(guideMesh), Color.FromArgb(255, 90, 200, 230)) };
            view.Children.Add(model);
            var hole = new TextBox { Text = "2.0" }; var height = new TextBox { Text = "4" };
            var msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            var undo = new Button { Content = "Quitar el último pin", IsEnabled = false, Margin = new Thickness(0, 6, 0, 0) };
            var side = new StackPanel { Width = 230, Margin = new Thickness(8) };
            side.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Girá la vista hasta mirar en la dirección en que va a entrar el pin y hacé Shift + clic sobre la guía. Si después regenerás la guía, hay que volver a poner los pines." });
            side.Children.Add(new TextBlock { Text = "Orificio, mm" }); side.Children.Add(hole);
            side.Children.Add(new TextBlock { Text = "Alto del tope, mm" }); side.Children.Add(height);
            side.Children.Add(undo); side.Children.Add(msg);
            var dock = new DockPanel(); DockPanel.SetDock(side, Dock.Left); dock.Children.Add(side); dock.Children.Add(view);
            var w = new Window { Title = "Pines de fijación", Width = 900, Height = 650, Owner = this, Content = dock };
            var history = new System.Collections.Generic.Stack<TriMesh>();
            bool working = false;
            Action<TriMesh> apply = m =>
            {
                guideMesh = m; guideModel = MakeModel(ToGeometry(m), Color.FromArgb(255, 90, 200, 230));
                model.Content = guideModel; undo.IsEnabled = history.Count > 0; Rebuild3D();
            };
            undo.Click += (s, a) => { if (!working && history.Count > 0) apply(history.Pop()); };
            view.PreviewMouseLeftButtonDown += async (s, a) =>
            {
                if (working || (Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
                a.Handled = true;
                var hit = Viewport3DHelper.FindNearestPoint(view.Viewport, a.GetPosition(view));
                if (hit == null) return;
                double dia, high;
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                if (!double.TryParse(hole.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, culture, out dia) || dia < 1 || dia > 4
                    || !double.TryParse(height.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, culture, out high) || high < 2 || high > 10)
                { msg.Text = "Orificio de 1 a 4 mm y alto de 2 a 10 mm."; return; }
                var p = new NVec((float)hit.Value.X, (float)hit.Value.Y, (float)hit.Value.Z);
                var look = view.Camera.LookDirection;
                var dir = NVec.Normalize(new NVec((float)look.X, (float)look.Y, (float)look.Z));
                // el pin entra unos 10 mm en el hueso: se revisa contra implantes y nervio
                Func<Point3D, NVec> v = q => new NVec((float)q.X, (float)q.Y, (float)q.Z);
                var end = p + dir * 10;
                bool near = implants.Any(i => Seguridad.Distancia(p, end, v(i.Head), v(i.Apex)) - i.Dia / 2 - dia / 2 < 2);
                for (int k = 0; k + 1 < nerve.Count; k++) near |= Seguridad.Distancia(p, end, v(nerve[k]), v(nerve[k + 1])) < 2 + dia / 2;
                if (near && MessageBox.Show(w, "El pin quedaría a menos de 2 mm de un implante o del nervio. ¿Ponerlo igual?", "Aviso",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                working = true; msg.Text = "Calculando..."; var before = guideMesh;
                try
                {
                    var result = await Task.Run(() => PinFijacion.Agregar(before, p, dir, dia, high));
                    history.Push(before); apply(result); msg.Text = "Pin agregado. Revisá los orificios de los manguitos antes de imprimir.";
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Pin de fijación"); msg.Text = Mensajes.Explicar(ex); }
                working = false;
            };
            w.ShowDialog();
        }
    }
}
