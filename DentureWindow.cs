using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
    /// <summary>Etapa 7: prótesis removible.</summary>
    public sealed class DentureWindow : Window
    {
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D scene = new ModelVisual3D();
        readonly List<NVec> plane = new List<NVec>(), arch = new List<NVec>(), border = new List<NVec>();
        List<NVec> picking;
        TriMesh ridge, rim, old, basePart, teethPart;
        List<DentureTooth> teeth = new List<DentureTooth>();
        readonly ListBox list = new ListBox { Height = 140 };
        readonly CheckBox upper = new CheckBox { Content = "Arcada superior", IsChecked = true, Foreground = Brushes.White },
            mono = new CheckBox { Content = "Monolítica (una sola pieza)", Foreground = Brushes.White },
            useOld = new CheckBox { Content = "Copiar: usar la prótesis vieja como base", Foreground = Brushes.White };
        readonly TextBox planeHeight = new TextBox { Text = "10" }, size = new TextBox { Text = "1" }, spee = new TextBox { Text = "1.5" }, wilson = new TextBox { Text = "5" },
            thick = new TextBox { Text = "2" }, dx = new TextBox { Text = "0" }, dy = new TextBox { Text = "0" }, dz = new TextBox { Text = "0" }, rot = new TextBox { Text = "0" };
        readonly TextBlock msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        bool busy;

        public DentureWindow()
        {
            Title = "Prótesis removible"; Width = 1150; Height = 780;
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            var side = new StackPanel { Width = 290, Margin = new Thickness(8) };
            side.Children.Add(upper);
            Add(side, "Abrir reborde...", () => { var m = Open(); if (m != null) { ridge = m; plane.Clear(); arch.Clear(); border.Clear(); Reset(); Draw(); view.ZoomExtents(); } });
            Add(side, "Abrir rodete / mordida (opcional)...", () => { rim = Open() ?? rim; Draw(); });
            Add(side, "Abrir prótesis vieja (opcional)...", () => { old = Open() ?? old; Draw(); });
            Add(side, "1. Marcar plano oclusal (3 puntos)", () => Pick(plane, "Marcá 3 puntos con Shift + clic."));
            Field(side, "Elevar el plano, mm (0 si marcaste sobre el rodete)", planeHeight);
            Add(side, "2. Marcar curva de arco", () => Pick(arch, "Shift + clic sobre la cresta, de la derecha a la izquierda del paciente."));
            Add(side, "3. Marcar límite periférico", () => Pick(border, "Shift + clic alrededor de la zona de la base, en orden."));
            Field(side, "Tamaño de los dientes (escala)", size); Field(side, "Curva de Spee, mm", spee); Field(side, "Curva de Wilson, °", wilson);
            Add(side, "Enfilar automáticamente", Arrange);
            Add(side, "Biblioteca de dientes (carpeta con 11.stl...)", Library);
            side.Children.Add(list);
            list.SelectionChanged += (s, e) =>
            {
                var t = Current(); if (t == null) return;
                dx.Text = Text(t.Dx); dy.Text = Text(t.Dy); dz.Text = Text(t.Dz); rot.Text = Text(t.Rot);
            };
            Field(side, "Mesial, mm", dx); Field(side, "Vestibular, mm", dy); Field(side, "Oclusal, mm", dz); Field(side, "Rotación, °", rot);
            Add(side, "Aplicar al diente", () =>
            {
                var t = Current(); if (t == null) return;
                t.Dx = (float)Num(dx); t.Dy = (float)Num(dy); t.Dz = (float)Num(dz); t.Rot = (float)Num(rot); Reset(); Draw();
            });
            Field(side, "Espesor de la base, mm", thick);
            side.Children.Add(mono); side.Children.Add(useOld);
            Add(side, "Generar la prótesis", Generate);
            Add(side, "Exportar STL...", Export);
            side.Children.Add(msg);
            var root = new DockPanel();
            var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(scroll, Dock.Left); root.Children.Add(scroll);
            view.Children.Add(new DefaultLights()); view.Children.Add(scene);
            view.PreviewMouseLeftButtonDown += Click;
            root.Children.Add(view);
            Content = root;
        }

        void Add(Panel p, string text, Action act)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(6, 3, 6, 3) };
            b.Click += (s, e) => { if (busy) return; try { act(); } catch (Exception ex) { ErrorLog.Add(ex, "Prótesis"); msg.Text = ex.Message; } };
            p.Children.Add(b);
        }

        static void Field(Panel p, string label, TextBox box) { p.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }); p.Children.Add(box); }
        static string Text(float v) { return v.ToString(CultureInfo.InvariantCulture); }
        static double Num(TextBox b) { double v; return double.TryParse(b.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        DentureTooth Current() { return list.SelectedItem is int ? teeth.FirstOrDefault(t => t.Fdi == (int)list.SelectedItem) : null; }
        void Reset() { basePart = null; teethPart = null; }

        TriMesh Open()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Mallas (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj" };
            return d.ShowDialog(this) == true ? ScanReader.Read(d.FileName) : null;
        }

        void Pick(List<NVec> target, string help) { target.Clear(); picking = target; msg.Text = help; Draw(); }

        void Click(object sender, MouseButtonEventArgs e)
        {
            if (picking == null || (Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
            var p = Viewport3DHelper.FindNearestPoint(view.Viewport, e.GetPosition(view));
            e.Handled = true;
            if (p == null) return;
            picking.Add(new NVec((float)p.Value.X, (float)p.Value.Y, (float)p.Value.Z));
            msg.Text = picking.Count + " puntos.";
            if (picking == plane && plane.Count == 3) picking = null;
            Draw();
        }

        /// <summary>Normal del plano, orientada como las caras externas del reborde.</summary>
        NVec Up()
        {
            if (ridge == null || plane.Count < 3) throw new InvalidOperationException("Abrí el reborde y marcá el plano oclusal.");
            var n = NVec.Normalize(NVec.Cross(plane[1] - plane[0], plane[2] - plane[0]));
            var sum = NVec.Zero;
            for (int i = 0; i + 2 < ridge.T.Count; i += 3) sum += NVec.Cross(ridge.V[ridge.T[i + 1]] - ridge.V[ridge.T[i]], ridge.V[ridge.T[i + 2]] - ridge.V[ridge.T[i]]);
            return NVec.Dot(sum, n) < 0 ? -n : n;
        }

        void Arrange()
        {
            var up = Up();
            if (arch.Count < 3) { msg.Text = "Marcá al menos 3 puntos de la curva de arco."; return; }
            teeth = Denture.Setup(arch, plane[0] + up * (float)Num(planeHeight), up, upper.IsChecked == true, Math.Max(0.5, Num(size)), Num(spee), Num(wilson));
            list.Items.Clear();
            foreach (var t in teeth) list.Items.Add(t.Fdi);
            Reset(); Draw();
            msg.Text = teeth.Count + " dientes enfilados" + (teeth.Count < 14 ? " (la curva es corta para los 14)." : ".");
        }

        void Library()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "STL (*.stl)|*.stl", Title = "Elegí cualquier diente de la carpeta" };
            if (d.ShowDialog(this) != true) return;
            int n = 0;
            foreach (var t in teeth)
            {
                var f = Path.Combine(Path.GetDirectoryName(d.FileName), t.Fdi + ".stl");
                if (File.Exists(f)) { t.Model = ScanReader.Read(f); n++; }
            }
            Reset(); Draw(); msg.Text = n + " dientes reemplazados.";
        }

        async void Generate()
        {
            try
            {
                var up = Up();
                if (teeth.Count == 0) { msg.Text = "Primero enfilá los dientes."; return; }
                bool copy = useOld.IsChecked == true, one = mono.IsChecked == true;
                if (copy && old == null) { msg.Text = "Abrí la prótesis vieja."; return; }
                if (!copy && border.Count < 3) { msg.Text = "Marcá el límite periférico."; return; }
                var b = copy ? old : Denture.Base(ridge, border, up, Math.Max(1, Num(thick)));
                var set = teeth.ToList();
                busy = true; msg.Text = "Generando, puede tardar...";
                var r = await Task.Run(() => { TriMesh a, c; Denture.Build(b, set, one, out a, out c); return Tuple.Create(a, c); });
                basePart = r.Item1; teethPart = r.Item2; Draw(); msg.Text = "Prótesis lista.";
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Prótesis: generar"); msg.Text = ex.Message; }
            busy = false;
        }

        void Export()
        {
            if (basePart == null) { msg.Text = "Primero generá la prótesis."; return; }
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = "protesis_base.stl" };
            if (d.ShowDialog(this) != true) return;
            MeshTools.WriteStl(d.FileName, basePart, "base");
            if (teethPart != null) MeshTools.WriteStl(Path.Combine(Path.GetDirectoryName(d.FileName), "protesis_dientes.stl"), teethPart, "dientes");
            msg.Text = "STL guardado.";
        }

        static GeometryModel3D Model(TriMesh m, Color c)
        {
            var g = new MeshGeometry3D();
            foreach (var v in m.V) g.Positions.Add(new Point3D(v.X, v.Y, v.Z));
            foreach (int i in m.T) g.TriangleIndices.Add(i);
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        void Draw()
        {
            var group = new Model3DGroup();
            if (basePart != null)
            {
                group.Children.Add(Model(basePart, Color.FromRgb(214, 120, 125)));
                if (teethPart != null) group.Children.Add(Model(teethPart, Color.FromRgb(240, 232, 215)));
            }
            else
            {
                if (ridge != null) group.Children.Add(Model(ridge, Color.FromRgb(200, 150, 140)));
                foreach (var t in teeth) group.Children.Add(Model(t.Posed(), Color.FromRgb(240, 232, 215)));
                if (rim != null) group.Children.Add(Model(rim, Color.FromArgb(90, 230, 180, 90)));
                if (old != null) group.Children.Add(Model(old, Color.FromArgb(90, 90, 170, 255)));
                foreach (var p in plane.Concat(arch).Concat(border)) group.Children.Add(Model(Ibt.Box(p - new NVec(0.5f), p + new NVec(0.5f)), Colors.Yellow));
            }
            scene.Content = group;
        }
    }
}
