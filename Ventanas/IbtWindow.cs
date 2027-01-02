using System;
using static ImplantPlan.Vista;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    /// <summary>Etapa 6: cementado indirecto (brackets virtuales y cubeta de transferencia).</summary>
    public sealed class IbtWindow : Window
    {
        readonly OrthoCase cs; readonly Action changed;
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D scene = new ModelVisual3D();
        readonly ListBox list = new ListBox { Height = 220 };
        readonly ComboBox arch = new ComboBox();
        readonly CheckBox lingual = new CheckBox { Content = "Lingual", Foreground = Brushes.White };
        readonly TextBox height = new TextBox { Text = "0" }, mesial = new TextBox { Text = "0" }, angle = new TextBox { Text = "0" }, rotation = new TextBox { Text = "0" },
            gap = new TextBox { Text = "0.1" }, thick = new TextBox { Text = "1.5" }, relief = new TextBox { Text = "1" }, cuts = new TextBox(),
            tiltAp = new TextBox { Text = "0" }, tiltLat = new TextBox { Text = "0" };
        readonly TextBlock msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        List<BracketType> library = new List<BracketType>();
        string libraryDir = "";
        SetupEngine engine; TriMesh tray; bool busy;
        List<NVec> wire = new List<NVec>();
        readonly CheckBox undercuts = new CheckBox { Content = "Mostrar retenciones y eje de retiro", Foreground = Brushes.White };
        readonly TextBox windowsAt = new TextBox();
        readonly CheckBox reinforce = new CheckBox { Content = "Refuerzo oclusal", Foreground = Brushes.White };

        List<BracketPlacement> Data { get { return cs.Setup.Brackets; } }

        public IbtWindow(OrthoCase ortho, Action changed)
        {
            cs = ortho; this.changed = changed;
            if (cs.Setup == null) cs.Setup = new SetupData();
            Title = "Cementado indirecto (IBT)"; Width = 1100; Height = 760;
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            var side = new StackPanel { Width = 270, Margin = new Thickness(8) };
            arch.Items.Add("Arcada superior"); arch.Items.Add("Arcada inferior"); arch.SelectedIndex = 0;
            arch.SelectionChanged += (s, e) => { engine = null; tray = null; list.Items.Clear(); scene.Content = null; };
            side.Children.Add(arch);
            AddButton(side, "Cargar dientes", Load);
            AddButton(side, "Biblioteca de brackets (JSON)...", LoadLibrary);
            AddButton(side, "Colocar en todos", PlaceAll);
            side.Children.Add(list);
            list.SelectionChanged += (s, e) => ShowFields();
            Field(side, "Altura (+ incisal), mm", height); Field(side, "Mesial (+), mm", mesial);
            Field(side, "Angulación, °", angle); Field(side, "Rotación, °", rotation);
            side.Children.Add(lingual);
            AddButton(side, "Aplicar al diente", Apply);
            AddButton(side, "Alinear brackets al alambre", () =>
            {
                if (engine == null || Data.Count == 0) { msg.Text = "Cargá los dientes y colocá los brackets."; return; }
                double max;
                wire = Alambre.Alinear(engine.Teeth.ToList(), Data, engine.Occlusal, engine.Frame.Anterior, out max);
                var kept = wire; Changed(); wire = kept; Draw();
                msg.Text = "Brackets alineados. Separación máxima de la base: " + max.ToString("0.00") + " mm" + (max > 1.8 ? " (se limitó a 1,8: revisá los dientes más alejados)." : ".");
            });
            AddButton(side, "Vista oclusal", () => Look(true));
            AddButton(side, "Vista vestibular", () => Look(false));
            Field(side, "Holgura, mm", gap); Field(side, "Espesor, mm", thick); Field(side, "Alivio en encía (desde el margen), mm", relief);
            Field(side, "Dividir después de (FDI, ej. 13,23)", cuts);
            Field(side, "Inclinar eje de retiro hacia adelante, °", tiltAp); Field(side, "Inclinar eje de retiro al costado, °", tiltLat);
            side.Children.Add(undercuts); undercuts.Checked += (s, e) => Draw(); undercuts.Unchecked += (s, e) => Draw();
            tiltAp.TextChanged += (s, e) => Draw(); tiltLat.TextChanged += (s, e) => Draw();
            Field(side, "Ventanas oclusales en (FDI, ej. 16,26)", windowsAt);
            side.Children.Add(reinforce);
            AddButton(side, "Generar cubeta", MakeTray);
            AddButton(side, "Exportar STL...", Export);
            side.Children.Add(msg);
            WindowTools.Attach(this, side, () => busy, () => engine == null ? null : JsonSerializer.Serialize(Data), s => { Data.Clear(); Data.AddRange(JsonSerializer.Deserialize<List<BracketPlacement>>(s)); Changed(); }, view);
            Action outdated = () => { if (tray != null) { tray = null; msg.Text = "Cambió un valor: generá la cubeta de nuevo."; Draw(); } };
            foreach (var field in new[] { gap, thick, relief, cuts, windowsAt, tiltAp, tiltLat }) field.TextChanged += (s, e) => outdated();
            reinforce.Checked += (s, e) => outdated(); reinforce.Unchecked += (s, e) => outdated();
            var root = new DockPanel();
            var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(scroll, Dock.Left); root.Children.Add(scroll);
            view.Children.Add(new DefaultLights()); view.Children.Add(scene);
            root.Children.Add(view);
            Content = root;
        }

        void AddButton(Panel p, string text, Action act)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(6, 3, 6, 3) };
            b.Click += (s, e) => { if (busy) return; try { act(); } catch (Exception ex) { ErrorLog.Add(ex, "IBT"); msg.Text = Mensajes.Explicar(ex); } };
            p.Children.Add(b);
        }

        static void Field(Panel p, string label, TextBox box) { p.Children.Add(new TextBlock { Text = label, Foreground = Brushes.White }); p.Children.Add(box); }

        void Load()
        {
            bool upper = arch.SelectedIndex == 0;
            var mesh = upper ? cs.UpperMesh : cs.LowerMesh; var seg = upper ? cs.UpperSeg : cs.LowerSeg;
            if (mesh == null || seg == null) { msg.Text = "Primero abrí y segmentá esa arcada en Ortodoncia."; return; }
            var occ = NVec.Normalize(seg.Occlusal);
            engine = SetupEngine.FromSegmentation(mesh, seg, new OcclusalFrame { Up = seg.Upper ? -occ : occ, Anterior = seg.Anterior, Center = NVec.Zero });
            tray = null; list.Items.Clear();
            foreach (var t in engine.Teeth.OrderBy(t => t.Fdi)) list.Items.Add(t.Fdi);
            Draw(); view.ZoomExtents();
            msg.Text = engine.Teeth.Count + " dientes cargados.";
        }

        void LoadLibrary()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Biblioteca de brackets (*.json)|*.json" };
            if (d.ShowDialog(this) != true) return;
            library = JsonSerializer.Deserialize<List<BracketType>>(File.ReadAllText(d.FileName), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            libraryDir = Path.GetDirectoryName(d.FileName);
            msg.Text = library.Count + " brackets en la biblioteca. Tocá Colocar en todos.";
        }

        void PlaceAll()
        {
            if (engine == null) { msg.Text = "Cargá los dientes."; return; }
            foreach (var t in engine.Teeth.Where(t => t.Fdi % 10 <= 6))
            {
                var type = library.FirstOrDefault(b => b.Fdi.Contains(t.Fdi)) ?? new BracketType();
                if (type.Stl.Length > 0 && !Path.IsPathRooted(type.Stl)) type.Stl = Path.Combine(libraryDir, type.Stl);
                Data.RemoveAll(p => p.Fdi == t.Fdi);
                Data.Add(new BracketPlacement { Fdi = t.Fdi, Type = type, Lingual = lingual.IsChecked == true });
            }
            Changed();
        }

        void ShowFields()
        {
            var p = list.SelectedItem is int ? Data.FirstOrDefault(x => x.Fdi == (int)list.SelectedItem) : null;
            if (p == null) return;
            height.Text = p.Height.ToString(CultureInfo.InvariantCulture); mesial.Text = p.Mesial.ToString(CultureInfo.InvariantCulture);
            angle.Text = p.Angulation.ToString(CultureInfo.InvariantCulture); rotation.Text = p.Rotation.ToString(CultureInfo.InvariantCulture);
            lingual.IsChecked = p.Lingual;
        }

        void Apply()
        {
            if (engine == null || !(list.SelectedItem is int)) { msg.Text = "Elegí un diente."; return; }
            int fdi = (int)list.SelectedItem;
            var p = Data.FirstOrDefault(x => x.Fdi == fdi);
            if (p == null) { p = new BracketPlacement { Fdi = fdi }; Data.Add(p); }
            p.Height = Num(height); p.Mesial = Num(mesial); p.Angulation = Num(angle); p.Rotation = Num(rotation); p.Lingual = lingual.IsChecked == true;
            Changed();
        }

        void Changed() { tray = null; wire = new List<NVec>(); Draw(); if (changed != null) changed(); }

        readonly Dictionary<string, TriMesh> bracketModels = new Dictionary<string, TriMesh>();

        /// <summary>El STL de cada bracket se lee una sola vez; antes se releía en cada redibujo.</summary>
        TriMesh BracketModel(string path)
        {
            if (!File.Exists(path)) return Ibt.Generic();
            TriMesh m;
            if (!bracketModels.TryGetValue(path, out m)) bracketModels[path] = m = ScanReader.Read(path);
            return m;
        }

        List<TriMesh> Brackets()
        {
            var r = new List<TriMesh>();
            foreach (var p in Data)
            {
                var t = engine.Tooth(p.Fdi);
                if (t == null) continue;
                var m = Ibt.Place(t, p, BracketModel(p.Type.Stl));
                if (m != null) r.Add(m); else msg.Text = "No se pudo apoyar el bracket en el " + p.Fdi + ".";
            }
            return r;
        }

        void Draw()
        {
            if (engine == null) return;
            var group = new Model3DGroup();
            group.Children.Add(Model(engine.Gum, Color.FromRgb(214, 138, 140)));
            var axis = RemovalAxis();
            foreach (var t in engine.Teeth)
            {
                if (undercuts.IsChecked != true) { group.Children.Add(Model(t.Solid, Color.FromRgb(235, 228, 210))); continue; }
                var free = new TriMesh(); var under = new TriMesh();
                free.V.AddRange(t.Solid.V); under.V.AddRange(t.Solid.V);
                for (int i = 0; i + 2 < t.Solid.T.Count; i += 3)
                {
                    NVec p = t.Solid.V[t.Solid.T[i]], q = t.Solid.V[t.Solid.T[i + 1]], r = t.Solid.V[t.Solid.T[i + 2]];
                    // solo la corona, por encima del margen
                    bool red = NVec.Dot(p - t.MarginCenter, t.Frame.Long) > 0.3f && NVec.Dot(NVec.Normalize(NVec.Cross(q - p, r - p)), axis) < -0.05f;
                    var target = red ? under : free;
                    target.T.Add(t.Solid.T[i]); target.T.Add(t.Solid.T[i + 1]); target.T.Add(t.Solid.T[i + 2]);
                }
                group.Children.Add(Model(free, Color.FromRgb(235, 228, 210)));
                if (under.T.Count > 0) group.Children.Add(Model(under, Colors.Red));
            }
            if (undercuts.IsChecked == true && engine.Teeth.Count > 0)
            {
                var c = engine.Teeth.Aggregate(NVec.Zero, (s, t) => s + t.Frame.Center) / engine.Teeth.Count;
                for (int k = 0; k <= 25; k++)
                {
                    var at = c + axis * k;
                    group.Children.Add(Model(Ibt.Box(at - new NVec(k > 21 ? (26 - k) * 0.35f : 0.35f), at + new NVec(k > 21 ? (26 - k) * 0.35f : 0.35f)), Colors.Cyan));
                }
            }
            foreach (var m in Brackets()) group.Children.Add(Model(m, Color.FromRgb(150, 165, 185)));
            // alambre: una hilera de cubos pequeños entre ranuras
            for (int i = 0; i + 1 < wire.Count; i++)
                for (int k = 0; k < 20; k++)
                {
                    var at = NVec.Lerp(wire[i], wire[i + 1], k / 20f);
                    group.Children.Add(Model(Ibt.Box(at - new NVec(0.22f), at + new NVec(0.22f)), Colors.DimGray));
                }
            if (tray != null) group.Children.Add(Model(tray, Color.FromArgb(110, 90, 170, 255)));
            scene.Content = group;
        }

        void Look(bool occlusal)
        {
            if (engine == null) return;
            var o = engine.Occlusal; var a = NVec.Normalize(engine.Frame.Anterior);
            var c = engine.Teeth.Aggregate(NVec.Zero, (s, t) => s + t.Frame.Center) / Math.Max(1, engine.Teeth.Count);
            var from = occlusal ? o : a; var up = occlusal ? a : -o;
            var cam = c + from * 150;
            view.Camera.Position = new Point3D(cam.X, cam.Y, cam.Z);
            view.Camera.LookDirection = new Vector3D(-from.X * 150, -from.Y * 150, -from.Z * 150);
            view.Camera.UpDirection = new Vector3D(up.X, up.Y, up.Z);
            view.ZoomExtents();
        }

        /// <summary>La perpendicular al plano oclusal, inclinada a mano.</summary>
        NVec RemovalAxis()
        {
            var front = NVec.Normalize(engine.Frame.Anterior);
            var sideways = NVec.Normalize(NVec.Cross(engine.Occlusal, front));
            Func<TextBox, float> slope = b => (float)Math.Tan(Math.Max(-45, Math.Min(45, Num(b))) * Math.PI / 180);
            return NVec.Normalize(NVec.Normalize(engine.Occlusal) + front * slope(tiltAp) + sideways * slope(tiltLat));
        }

        async void MakeTray()
        {
            if (engine == null || Data.Count == 0) { msg.Text = "Cargá los dientes y colocá brackets."; return; }
            var br = Brackets();
            var teeth = engine.Teeth.Where(t => Data.Any(p => p.Fdi == t.Fdi)).ToList();
            var cut = cuts.Text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => { int n; return int.TryParse(s, out n) ? n : 0; }).ToList();
            double g = Num(gap), th = Math.Max(0.6, Num(thick)), rel = Num(relief);
            var axis = RemovalAxis();
            var open = windowsAt.Text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(s => { int n; return int.TryParse(s, out n) ? n : 0; }).ToList();
            bool rib = reinforce.IsChecked == true;
            busy = true; msg.Text = "Generando la cubeta, puede tardar...";
            try { tray = await Task.Run(() => Ibt.OpenWindows(Ibt.Tray(teeth, br, g, th, rel, cut, axis, reinforce: rib), teeth, open, axis)); Draw(); msg.Text = "Cubeta lista."; }
            catch (Exception ex) { ErrorLog.Add(ex, "IBT: cubeta"); msg.Text = Mensajes.Explicar(ex); }
            busy = false;
        }

        void Export()
        {
            if (engine == null || Data.Count == 0) { msg.Text = "No hay brackets para exportar."; return; }
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = "brackets.stl", Title = "Guardar brackets (la cubeta se guarda al lado)" };
            if (d.ShowDialog(this) != true) return;
            MeshTools.WriteStl(d.FileName, MeshOps.Merge(Brackets()), "brackets");
            if (tray != null) MeshTools.WriteStl(Path.Combine(Path.GetDirectoryName(d.FileName), "cubeta.stl"), tray, "cubeta");
            msg.Text = tray != null ? "Guardados brackets y cubeta.stl." : "Guardados los brackets (todavía no hay cubeta).";
        }
    }
}
