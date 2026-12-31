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
    /// <summary>Etapa 8: coronas y puentes.</summary>
    public sealed class CadWindow : Window
    {
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D scene = new ModelVisual3D();
        readonly List<CrownUnit> units = new List<CrownUnit>();
        TriMesh scan, antagonist, result;
        readonly ListBox list = new ListBox { Height = 80 };
        readonly ComboBox mode = new ComboBox();
        readonly CheckBox snap = new CheckBox { Content = "Imán a la curvatura", IsChecked = true, Foreground = Brushes.White },
            map = new CheckBox { Content = "Mapa de contactos", Foreground = Brushes.White };
        readonly Dictionary<string, TextBox> box = new Dictionary<string, TextBox>();
        readonly TextBlock msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        bool busy;
        int dragged = -1;

        public CadWindow()
        {
            Title = "Coronas y puentes"; Width = 1150; Height = 780;
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            var side = new StackPanel { Width = 290, Margin = new Thickness(8) };
            Add(side, "Abrir escaneo...", () => { var m = Open(); if (m != null) { scan = m; units.Clear(); Refresh(); view.ZoomExtents(); } });
            Add(side, "Abrir antagonista...", () => { antagonist = Open() ?? antagonist; Draw(); });
            foreach (var s in new[] { "Shift+clic: marcar margen (empezá por mesial)", "Shift+clic: empujar/tirar la corona", "Shift+clic: suavizar la corona", "Shift+clic: margen automático (clic arriba del muñón)" }) mode.Items.Add(s);
            mode.SelectedIndex = 0; side.Children.Add(mode); side.Children.Add(snap);
            Add(side, "Nueva unidad sobre muñón", () => New(UnitKind.Munon));
            Add(side, "Nuevo póntico (1 punto)", () => New(UnitKind.Pontico));
            Add(side, "Nueva sobre implante (centro del scan body)", () => New(UnitKind.Implante));
            side.Children.Add(list);
            list.SelectionChanged += (s, e) => Draw();
            Add(side, "Quitar último punto", () => { var u = Current(); if (u != null && u.Points.Count > 0) { u.Points.RemoveAt(u.Points.Count - 1); Stale(u); } });
            Add(side, "Girar mesial al siguiente punto", () =>
            {
                var u = Current(); if (u == null || u.Points.Count < 2) return;
                var first = u.Points[0]; u.Points.RemoveAt(0); u.Points.Add(first); Stale(u);
                msg.Text = "Mesial es ahora el punto resaltado en naranja.";
            });
            Add(side, "Usar la vista actual como eje de inserción", () =>
            {
                var u = Current(); if (u == null) return;
                var l = view.Camera.LookDirection; u.Axis = NVec.Normalize(new NVec((float)-l.X, (float)-l.Y, (float)-l.Z)); Stale(u);
            });
            Field(side, "height", "Altura de la corona, mm", "7"); Field(side, "sx", "Escala mesiodistal", "1"); Field(side, "sy", "Escala vestibulolingual", "1"); Field(side, "tooth", "Forma genérica (pieza FDI)", "16");
            Add(side, "Diente de biblioteca (STL)...", () => { var u = Current(); var m = u == null ? null : Open(); if (m != null) { u.Library = m; Stale(u); } });
            Add(side, "Ajustar anatomía", () => { var u = Current(); if (u != null && u.Points.Count > 0) { Apply(u); u.Outer = CrownCad.Outer(u, (int)Num("tooth")); result = null; Draw(); } });
            Field(side, "push", "Empujar (+) / tirar (−), mm", "0.2"); Field(side, "radius", "Radio de la herramienta, mm", "1.5");
            Add(side, "Ajustar contactos automáticamente", () =>
            {
                if (scan == null || !units.Any(u => u.Outer != null)) { msg.Text = "Ajustá la anatomía primero."; return; }
                var dies = units.Where(u => u.Kind == UnitKind.Munon && u.Points.Count > 2).Select(u => u.Points.Aggregate(NVec.Zero, (s, p) => s + p) / u.Points.Count).ToList();
                var near = CrownCad.Surface(scan).Where(o => !dies.Any(c => NVec.Distance(o.P, c) < 5.5f)).ToList();
                if (antagonist != null) near.AddRange(CrownCad.Surface(antagonist));
                int n = units.Where(u => u.Outer != null).Sum(u => CrownCad.Relieve(u.Outer, near));
                result = null; Draw(); msg.Text = n + " puntos ajustados. Volvé a generar la restauración.";
            });
            side.Children.Add(map); map.Checked += (s, e) => Draw(); map.Unchecked += (s, e) => Draw();
            Field(side, "gap", "Cemento, mm", "0.06"); Field(side, "margin", "Franja sin espaciador en el margen, mm", "0.8"); Field(side, "min", "Espesor mínimo, mm", "0.8");
            Field(side, "conn", "Sección del conector, mm²", "9"); Field(side, "abase", "Pilar: diámetro base, mm", "4.5"); Field(side, "atop", "Pilar: diámetro superior, mm", "3.5");
            Field(side, "ah", "Pilar: altura, mm", "5"); Field(side, "screw", "Chimenea, mm", "2.3");
            Add(side, "Generar restauración", Generate);
            Add(side, "Exportar restauración y pilares...", () => Export(false));
            Add(side, "Exportar mock-up (encerado)...", () => Export(true));
            side.Children.Add(msg);
            WindowTools.Attach(this, side, () => busy, () => Capture()?.ToJsonString(), s => { int keep = list.SelectedIndex; Restore(System.Text.Json.Nodes.JsonNode.Parse(s)); list.SelectedIndex = Math.Min(Math.Max(0, keep), units.Count - 1); }, view);
            var root = new DockPanel();
            var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(scroll, Dock.Left); root.Children.Add(scroll);
            view.Children.Add(new DefaultLights()); view.Children.Add(scene);
            view.PreviewMouseLeftButtonDown += Click;
            view.PreviewMouseMove += (s, e) =>
            {
                var u = Current();
                if (dragged < 0 || u == null || dragged >= u.Points.Count) return;
                var hit = Viewport3DHelper.FindNearestPoint(view.Viewport, e.GetPosition(view));
                if (hit == null) return;
                var p = new NVec((float)hit.Value.X, (float)hit.Value.Y, (float)hit.Value.Z);
                // los cubos amarillos están sobre el escaneo: se ignoran los saltos sobre el propio punto
                if (NVec.Distance(p, u.Points[dragged]) > 0.4f) { u.Points[dragged] = p; u.Outer = null; result = null; Draw(); }
            };
            view.PreviewMouseLeftButtonUp += (s, e) =>
            {
                var u = Current();
                if (dragged < 0) return;
                if (u != null && dragged < u.Points.Count && u.Kind == UnitKind.Munon && snap.IsChecked == true) u.Points[dragged] = CrownCad.Snap(scan, u.Points[dragged]);
                dragged = -1; view.ReleaseMouseCapture(); e.Handled = true; Draw();
            };
            root.Children.Add(view);
            Content = root;
        }

        void Add(Panel p, string text, Action act)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(6, 3, 6, 3) };
            b.Click += (s, e) => { if (busy) return; try { act(); } catch (Exception ex) { ErrorLog.Add(ex, "CAD"); msg.Text = ex.Message; } };
            p.Children.Add(b);
        }

        void Field(Panel p, string key, string label, string value)
        {
            p.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White });
            p.Children.Add(box[key] = new TextBox { Text = value });
        }

        double Num(string key) { double v; return double.TryParse(box[key].Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        CrownUnit Current() { return list.SelectedIndex >= 0 && list.SelectedIndex < units.Count ? units[list.SelectedIndex] : null; }
        void Stale(CrownUnit u) { u.Outer = null; result = null; Draw(); }
        void Apply(CrownUnit u) { u.Height = (float)Math.Max(2, Num("height")); u.Sx = (float)Math.Max(0.3, Num("sx")); u.Sy = (float)Math.Max(0.3, Num("sy")); }

        sealed class Unit
        {
            public UnitKind Kind { get; set; } public List<float[]> Points { get; set; } public float[] Values { get; set; }
            public string Library { get; set; } public string Outer { get; set; }
        }

        sealed class Work
        {
            public string Scan { get; set; } public string Antagonist { get; set; } public string Result { get; set; }
            public List<Unit> Units { get; set; } public Dictionary<string, string> Fields { get; set; }
        }

        static string Pack(TriMesh m) { return m == null ? null : DentureWindow.Encode(m); }
        static TriMesh Unpack(string s) { return s == null ? null : DentureWindow.Decode(s); }

        /// <summary>Estado completo del trabajo. Null si no hay escaneo.</summary>
        public System.Text.Json.Nodes.JsonNode Capture()
        {
            if (scan == null) return null;
            return System.Text.Json.JsonSerializer.SerializeToNode(new Work
            {
                Scan = Pack(scan), Antagonist = Pack(antagonist), Result = Pack(result), Fields = box.ToDictionary(b => b.Key, b => b.Value.Text),
                Units = units.Select(u => new Unit
                {
                    Kind = u.Kind, Library = Pack(u.Library), Outer = Pack(u.Outer), Points = u.Points.Select(p => new[] { p.X, p.Y, p.Z }).ToList(),
                    Values = new[] { u.Axis.X, u.Axis.Y, u.Axis.Z, u.Sx, u.Sy, u.Sz, u.Height }
                }).ToList()
            });
        }

        public void Restore(System.Text.Json.Nodes.JsonNode node)
        {
            var w = System.Text.Json.JsonSerializer.Deserialize<Work>(node);
            scan = Unpack(w.Scan); antagonist = Unpack(w.Antagonist);
            foreach (var f in w.Fields) if (box.ContainsKey(f.Key)) box[f.Key].Text = f.Value;
            units.Clear();
            foreach (var s in w.Units)
                units.Add(new CrownUnit
                {
                    Kind = s.Kind, Library = Unpack(s.Library), Outer = Unpack(s.Outer), Points = s.Points.Select(p => new NVec(p[0], p[1], p[2])).ToList(),
                    Axis = new NVec(s.Values[0], s.Values[1], s.Values[2]), Sx = s.Values[3], Sy = s.Values[4], Sz = s.Values[5], Height = s.Values[6]
                });
            Refresh();
            result = Unpack(w.Result);
            // los pilares salen de la generación: se vuelven a crear con Generar
            Draw(); view.ZoomExtents();
        }

        TriMesh Open()
        {
            bool fromFile;
            var own = CasoActual.Elegir(this, out fromFile);
            if (!fromFile) return own;
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Mallas (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj" };
            return d.ShowDialog(this) == true ? ScanReader.Read(d.FileName) : null;
        }

        void New(UnitKind kind)
        {
            if (scan == null) { msg.Text = "Abrí el escaneo."; return; }
            var l = view.Camera.LookDirection;
            units.Add(new CrownUnit { Kind = kind, Axis = NVec.Normalize(new NVec((float)-l.X, (float)-l.Y, (float)-l.Z)) });
            mode.SelectedIndex = 0; Refresh(); list.SelectedIndex = units.Count - 1;
            msg.Text = "Mirá desde oclusal y marcá con Shift+clic. Para un puente, creá las unidades en orden.";
        }

        void Refresh()
        {
            int keep = list.SelectedIndex;
            list.Items.Clear();
            for (int i = 0; i < units.Count; i++) list.Items.Add((i + 1) + ". " + units[i].Kind);
            list.SelectedIndex = Math.Min(keep, units.Count - 1);
            result = null; Draw();
        }

        void Click(object sender, MouseButtonEventArgs e)
        {
            var u = Current();
            if (u == null || scan == null || busy) return;
            if (Keyboard.Modifiers == ModifierKeys.None)
            {
                // arrastrar un punto ya marcado
                var at = e.GetPosition(view);
                for (int i = 0; i < u.Points.Count; i++)
                {
                    var q = u.Points[i];
                    if ((Viewport3DHelper.Point3DtoPoint2D(view.Viewport, new Point3D(q.X, q.Y, q.Z)) - at).Length < 8)
                    { dragged = i; view.CaptureMouse(); e.Handled = true; return; }
                }
                return;
            }
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
            e.Handled = true;
            var hit = Viewport3DHelper.FindNearestPoint(view.Viewport, e.GetPosition(view));
            if (hit == null) return;
            var p = new NVec((float)hit.Value.X, (float)hit.Value.Y, (float)hit.Value.Z);
            if (mode.SelectedIndex == 2)
            {
                if (u.Outer == null) { msg.Text = "Primero tocá Ajustar anatomía."; return; }
                CrownCad.Smooth(u.Outer, p, (float)Math.Max(0.5, Num("radius"))); result = null;
            }
            else if (mode.SelectedIndex == 3)
            {
                if (u.Kind != UnitKind.Munon) { msg.Text = "El margen automático es para muñones."; return; }
                var line = CrownCad.AutoMargin(scan, p, u.Axis);
                if (line == null) { msg.Text = "No se encontró la línea de terminación; marcala a mano."; return; }
                u.Points = line; u.Outer = null; result = null; mode.SelectedIndex = 0;
                msg.Text = "Margen propuesto: revisalo y arrastrá los puntos. El punto naranja es mesial: cambialo con Girar mesial.";
            }
            else if (mode.SelectedIndex == 1)
            {
                if (u.Outer == null) { msg.Text = "Primero tocá Ajustar anatomía."; return; }
                CrownCad.Push(u.Outer, p, (float)Num("push"), (float)Math.Max(0.3, Num("radius"))); result = null;
            }
            else
            {
                if (u.Kind != UnitKind.Munon) u.Points.Clear();
                u.Points.Add(u.Kind == UnitKind.Munon && snap.IsChecked == true ? CrownCad.Snap(scan, p) : p);
                u.Outer = null; result = null;
            }
            Draw();
        }

        async void Generate()
        {
            if (scan == null || units.Count == 0 || units.Any(u => u.Points.Count < (u.Kind == UnitKind.Munon ? 6 : 1)))
            { msg.Text = "Cada muñón necesita al menos 6 puntos de margen; póntico e implante, 1."; return; }
            foreach (var u in units) if (u.Outer == null) Apply(u);
            var prm = new CrownParams
            {
                Gap = Num("gap"), Margin = Num("margin"), MinThickness = Math.Max(0.3, Num("min")), Connector = Math.Max(4, Num("conn")),
                AbBase = Num("abase"), AbTop = Num("atop"), AbHeight = Num("ah"), Screw = Num("screw")
            };
            var set = units.ToList(); int tooth = (int)Num("tooth");
            busy = true; msg.Text = "Generando, puede tardar...";
            try { result = await Task.Run(() => CrownCad.Build(scan, set, prm, tooth)); Draw(); msg.Text = "Restauración lista."; }
            catch (Exception ex) { ErrorLog.Add(ex, "CAD: generar"); msg.Text = ex.Message; }
            busy = false;
        }

        void Export(bool mockup)
        {
            var mesh = mockup ? (units.Any(u => u.Outer != null) ? MeshOps.Merge(units.Where(u => u.Outer != null).Select(u => u.Outer).ToArray()) : null) : result;
            if (mesh == null) { msg.Text = mockup ? "Ajustá la anatomía primero." : "Generá la restauración primero."; return; }
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = mockup ? "mockup.stl" : "restauracion.stl" };
            if (d.ShowDialog(this) != true) return;
            MeshTools.WriteStl(d.FileName, mesh, "restauracion");
            if (!mockup)
                for (int i = 0; i < units.Count; i++)
                    if (units[i].Abutment != null) MeshTools.WriteStl(Path.Combine(Path.GetDirectoryName(d.FileName), "pilar_" + (i + 1) + ".stl"), units[i].Abutment, "pilar");
            msg.Text = "STL guardado.";
        }

        static GeometryModel3D Model(TriMesh m, IEnumerable<int> tris, Color c)
        {
            var g = new MeshGeometry3D();
            foreach (var v in m.V) g.Positions.Add(new Point3D(v.X, v.Y, v.Z));
            foreach (int i in tris) g.TriangleIndices.Add(i);
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        void Draw()
        {
            var group = new Model3DGroup(); var cur = Current();
            if (scan != null)
            {
                // mapa de socavados: en rojo lo que no se ve desde el eje de inserción
                var ok = new List<int>(); var under = new List<int>();
                var die = cur != null && cur.Kind == UnitKind.Munon && cur.Points.Count > 2;
                var center = die ? cur.Points.Aggregate(NVec.Zero, (s, p) => s + p) / cur.Points.Count : NVec.Zero;
                for (int i = 0; i + 2 < scan.T.Count; i += 3)
                {
                    NVec a = scan.V[scan.T[i]], b = scan.V[scan.T[i + 1]], c = scan.V[scan.T[i + 2]];
                    bool red = die && NVec.Distance(a, center) < 6 && NVec.Dot(a - center, cur.Axis) > 0.2f && NVec.Dot(NVec.Normalize(NVec.Cross(b - a, c - a)), cur.Axis) < -0.03f;
                    var t = red ? under : ok; t.Add(scan.T[i]); t.Add(scan.T[i + 1]); t.Add(scan.T[i + 2]);
                }
                group.Children.Add(Model(scan, ok, Color.FromRgb(200, 190, 170)));
                if (under.Count > 0) group.Children.Add(Model(scan, under, Colors.Red));
            }
            if (antagonist != null) group.Children.Add(Model(antagonist, antagonist.T, Color.FromArgb(80, 200, 200, 200)));
            var shown = result != null ? new List<TriMesh> { result } : units.Where(u => u.Outer != null).Select(u => u.Outer).ToList();
            List<(NVec P, NVec N)> others = null;
            if (map.IsChecked == true && scan != null)
            {
                // del escaneo se quitan los muñones, para medir solo contra los vecinos
                var dies = units.Where(u => u.Kind == UnitKind.Munon && u.Points.Count > 2)
                    .Select(u => u.Points.Aggregate(NVec.Zero, (s, p) => s + p) / u.Points.Count).ToList();
                others = CrownCad.Surface(scan).Where(o => !dies.Any(c => NVec.Distance(o.P, c) < 5.5f)).ToList();
                if (antagonist != null) others.AddRange(CrownCad.Surface(antagonist));
            }
            float deepest = 0;
            foreach (var m in shown)
            {
                if (others == null) { group.Children.Add(Model(m, m.T, Color.FromArgb(215, 245, 238, 220))); continue; }
                // violeta: penetra; rojo: toca (< 0,05 mm); amarillo: cerca (< 0,3 mm); verde: separado
                var d = CrownCad.Distances(m, others);
                var bands = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };
                deepest = Math.Min(deepest, d.Min());
                for (int i = 0; i + 2 < m.T.Count; i += 3)
                {
                    float near = Math.Min(d[m.T[i]], Math.Min(d[m.T[i + 1]], d[m.T[i + 2]]));
                    var t = bands[near < -0.02f ? 3 : near < 0.05f ? 0 : near < 0.3f ? 1 : 2]; t.Add(m.T[i]); t.Add(m.T[i + 1]); t.Add(m.T[i + 2]);
                }
                var colors = new[] { Colors.Red, Colors.Gold, Colors.SeaGreen, Colors.Magenta };
                for (int k = 0; k < 4; k++) if (bands[k].Count > 0) group.Children.Add(Model(m, bands[k], colors[k]));
            }
            if (others != null && shown.Count > 0) msg.Text = deepest < -0.02f ? "Penetración máxima: " + (-deepest).ToString("0.00") + " mm (en violeta)." : "Sin penetración.";
            if (cur != null) foreach (var p in cur.Points) { var cube = Ibt.Box(p - new NVec(0.25f), p + new NVec(0.25f)); group.Children.Add(Model(cube, cube.T, p == cur.Points[0] ? Colors.Orange : Colors.Yellow)); }
            scene.Content = group;
        }
    }
}
