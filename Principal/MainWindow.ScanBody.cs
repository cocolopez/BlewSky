using System;
using System.Collections.Generic;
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
    /// <summary>Ubica un implante a partir del scan body que aparece en el escaneo.</summary>
    public partial class MainWindow
    {
        void ScanBody_Click(object sender, RoutedEventArgs e)
        {
            if (scanOrig == null || !scanAligned || scanXf == null) { MessageBox.Show(this, "Primero importá el escaneo y alinealo con el CBCT."); return; }
            var open = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Scan body (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj",
                Title = "STL del scan body: origen en la plataforma del implante y eje Z hacia oclusal"
            };
            if (open.ShowDialog(this) != true) return;
            TriMesh library;
            try { library = ScanReader.Read(open.FileName); }
            catch (Exception ex) { ErrorLog.Add(ex, "Scan body"); MessageBox.Show(this, ex.Message); return; }
            var scan = scanXf.Apply(scanOrig);

            var left = new List<NVec>(); var right = new List<NVec>();
            var dock = new DockPanel();
            var side = new StackPanel { Width = 220, Margin = new Thickness(8) };
            var msg = new TextBlock { TextWrapping = TextWrapping.Wrap };
            side.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = "Con Shift + clic marcá 3 o más puntos en el scan body (izquierda) y los mismos, en el mismo orden, en el escaneo (derecha)." });
            var clear = new Button { Content = "Borrar puntos", Margin = new Thickness(0, 6, 0, 6) };
            var go = new Button { Content = "Registrar y colocar implante", Margin = new Thickness(0, 0, 0, 6) };
            side.Children.Add(clear); side.Children.Add(go); side.Children.Add(msg);
            DockPanel.SetDock(side, Dock.Left); dock.Children.Add(side);
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition()); dock.Children.Add(grid);

            var marks = new List<Action>();
            Action count = () => msg.Text = "Scan body: " + left.Count + " puntos. Escaneo: " + right.Count + " puntos.";
            Action<TriMesh, List<NVec>, int> pane = (mesh, points, column) =>
            {
                var view = new HelixViewport3D(); view.Children.Add(new DefaultLights());
                view.Children.Add(new ModelVisual3D { Content = MakeModel(ToGeometry(mesh), Color.FromArgb(255, 215, 205, 185)) });
                var dots = new ModelVisual3D(); view.Children.Add(dots);
                Action draw = () =>
                {
                    var group = new Model3DGroup();
                    for (int i = 0; i < points.Count; i++)
                        group.Children.Add(MakeModel(ToGeometry(Ibt.Box(points[i] - new NVec(0.15f), points[i] + new NVec(0.15f))),
                            i == 0 ? Colors.Red : i == 1 ? Colors.Lime : i == 2 ? Colors.Blue : Colors.Yellow));
                    dots.Content = group;
                };
                marks.Add(draw);
                view.PreviewMouseLeftButtonDown += (s, a) =>
                {
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
                    a.Handled = true;
                    var hit = Viewport3DHelper.FindNearestPoint(view.Viewport, a.GetPosition(view));
                    if (hit == null) return;
                    points.Add(new NVec((float)hit.Value.X, (float)hit.Value.Y, (float)hit.Value.Z));
                    draw(); count();
                };
                Grid.SetColumn(view, column); grid.Children.Add(view);
            };
            pane(library, left, 0); pane(scan, right, 1);
            var w = new Window { Title = "Registro de scan body", Width = 1100, Height = 650, Owner = this, Content = dock };
            clear.Click += (s, a) => { left.Clear(); right.Clear(); foreach (var draw in marks) draw(); count(); };
            go.Click += async (s, a) =>
            {
                if (left.Count < 3 || left.Count != right.Count) { msg.Text = "Marcá la misma cantidad de puntos (3 o más) en los dos."; return; }
                go.IsEnabled = false; msg.Text = "Registrando...";
                try
                {
                    var fit = await Task.Run(() =>
                    {
                        double err;
                        var t = ScanBody.Registrar(library, scan, left, right, out err);
                        return Tuple.Create(t, err);
                    });
                    if (fit.Item2 > 0.15 && MessageBox.Show(w, "El ajuste tiene " + (fit.Item2 > 100 ? "un error que no se pudo medir" : fit.Item2.ToString("0.00") + " mm de error medio") + ". ¿Colocar el implante igual?",
                        "Registro dudoso", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { go.IsEnabled = true; return; }
                    var head = fit.Item1.Apply(NVec.Zero);
                    double tx, ty; bool lower;
                    ScanBody.Inclinacion(fit.Item1.Apply(-NVec.UnitZ) - head, out tx, out ty, out lower);
                    var im = new ImplantItem
                    {
                        Dia = DiaCombo.SelectedItem is double d ? d : 4.1, Len = LenCombo.SelectedItem is double len ? len : 10,
                        Head = new Point3D(head.X, head.Y, head.Z), TiltX = tx, TiltY = ty, Inferior = lower
                    };
                    if (ModelCombo.SelectedItem is ImplantModel model) ApplyModelToImplant(im, model);
                    if (SleeveCombo.SelectedItem is SleeveModel sleeve) ApplySleeve(im, sleeve);
                    PushUndo(); implants.Add(im); RefreshImplantList(); Select(im); Rebuild3D();
                    w.Close();
                    SetStatus("Implante colocado desde el scan body (error " + fit.Item2.ToString("0.00") + " mm). Verificalo en los cortes.");
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Scan body"); msg.Text = Mensajes.Explicar(ex); go.IsEnabled = true; }
            };
            count(); w.ShowDialog();
        }
    }
}
