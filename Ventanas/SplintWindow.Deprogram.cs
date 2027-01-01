using static ImplantPlan.Vista;
using System;
using System.Globalization;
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
    /// <summary>Férula incisal: plataforma desprogramadora anterior.</summary>
    public sealed partial class SplintWindow
    {
        void Desprogramar()
        {
            if (busy || splint == null) { Say("Generá la férula primero."); return; }
            var view = new HelixViewport3D(); view.Children.Add(new DefaultLights());
            var g = new MeshGeometry3D();
            foreach (var q in splint.V) g.Positions.Add(new Point3D(q.X, q.Y, q.Z));
            foreach (int i in splint.T) g.TriangleIndices.Add(i);
            var mat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(120, 200, 230)));
            view.Children.Add(new ModelVisual3D { Content = new GeometryModel3D(g, mat) { BackMaterial = mat } });
            var side = new StackPanel { Width = 230, Margin = new Thickness(8) };
            side.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Shift + clic en la férula, en la zona de los incisivos centrales, donde va la plataforma." });
            Func<string, string, TextBox> field = (label, value) =>
            {
                var box = new TextBox { Text = value };
                side.Children.Add(new TextBlock { Text = label }); side.Children.Add(box);
                return box;
            };
            var width = field("Ancho, mm", "10"); var depth = field("Fondo hacia atrás, mm", "6");
            var height = field("Alto sobre la férula, mm", "2"); var angle = field("Inclinación, ° (0 = plana)", "0");
            var msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            side.Children.Add(msg);
            var dock = new DockPanel(); DockPanel.SetDock(side, Dock.Left); dock.Children.Add(side); dock.Children.Add(view);
            var w = new Window { Title = "Desprogramador anterior", Width = 900, Height = 620, Owner = this, Content = dock };
            bool working = false;
            view.PreviewMouseLeftButtonDown += async (s, e) =>
            {
                if (working || (Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
                e.Handled = true;
                var hit = Viewport3DHelper.FindNearestPoint(view.Viewport, e.GetPosition(view));
                if (hit == null) return;
                Func<TextBox, double, double, double?> read = (box, min, max) =>
                {
                    double v;
                    if (double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= min && v <= max) return v;
                    return null;
                };
                var a = read(width, 4, 20); var f = read(depth, 2, 12); var h = read(height, 0.5, 6); var t = read(angle, -20, 20);
                if (a == null || f == null || h == null || t == null) { msg.Text = "Ancho 4 a 20, fondo 2 a 12, alto 0,5 a 6 e inclinación de -20 a 20."; return; }
                working = true; msg.Text = "Calculando...";
                try
                {
                    var fr = Frame();
                    var toAntagonist = splintArch.SelectedIndex == 1 ? fr.Up : -fr.Up;
                    var point = new NVec((float)hit.Value.X, (float)hit.Value.Y, (float)hit.Value.Z);
                    var source = splint; var front = fr.Anterior;
                    splint = await Task.Run(() => Desprogramador.Agregar(source, point, toAntagonist, front, a.Value, f.Value, h.Value, t.Value));
                    w.Close(); Refresh(false);
                    Say("Desprogramador agregado. Aplicá la arcada opuesta y analizá las excursiones: solo deberían tocar los incisivos inferiores.");
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Desprogramador"); msg.Text = Mensajes.Explicar(ex); working = false; }
            };
            w.ShowDialog();
        }
    }
}
