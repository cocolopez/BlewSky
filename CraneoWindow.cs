using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using HelixToolkit.Wpf;
using Vec2 = System.Numerics.Vector2;

namespace ImplantPlan
{
    /// <summary>Etapa 9: vía aérea, segmentación ósea y cefalometría.</summary>
    public sealed class CraneoWindow : Window
    {
        sealed class State
        {
            public List<int[]> Seeds { get; set; } = new List<int[]>();     // x, y, z, etiqueta (0 = vía aérea)
            public List<int[]> Cuts { get; set; } = new List<int[]>();
            public List<int[]> Paint { get; set; } = new List<int[]>();     // x, y, z, etiqueta
            public Dictionary<string, double[]> Points { get; set; } = new Dictionary<string, double[]>();   // píxeles de la lateral
            public double MmPerPixel { get; set; }
            public string Image { get; set; }                                // lateral importada (base64)
            public Dictionary<string, string> Meshes { get; set; } = new Dictionary<string, string>();
            public Dictionary<string, string> Fields { get; set; } = new Dictionary<string, string>();
        }

        readonly Volume vol;
        State st = new State();
        readonly Canvas canvas = new Canvas();
        readonly Image image = new Image();
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D scene = new ModelVisual3D();
        readonly ComboBox mode = new ComboBox(), tool = new ComboBox(), point = new ComboBox();
        readonly Slider slice = new Slider { Minimum = 0 };
        readonly Dictionary<string, TextBox> box = new Dictionary<string, TextBox>();
        readonly TextBlock msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        readonly Dictionary<string, TriMesh> meshes = new Dictionary<string, TriMesh>();
        AirwayResult air;
        double pixel = 1;        // mm por píxel de lo que se muestra
        bool busy;
        string dragged;
        Point stroke;

        public CraneoWindow(Volume volume)
        {
            vol = volume;
            Title = "Vía aérea, hueso y cefalometría"; Width = 1250; Height = 800;
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            var side = new StackPanel { Width = 280, Margin = new Thickness(8) };
            foreach (var s in new[] { "Corte axial", "Corte sagital", "Lateral de cráneo" }) mode.Items.Add(s);
            foreach (var s in new[] { "Semilla de vía aérea", "Semilla de cráneo", "Semilla de maxilar", "Semilla de mandíbula", "Corte (ATM o contacto dental)", "Pincel: es cráneo", "Pincel: es maxilar", "Pincel: es mandíbula" }) tool.Items.Add(s);
            foreach (var s in Craneo.Points) point.Items.Add(s);
            mode.SelectedIndex = tool.SelectedIndex = point.SelectedIndex = 0;
            side.Children.Add(mode); side.Children.Add(slice); side.Children.Add(Label("En los cortes, el clic pone:")); side.Children.Add(tool);
            Add(side, "Borrar semillas y cortes", () => { st.Seeds.Clear(); st.Cuts.Clear(); st.Paint.Clear(); Show2D(); });
            Add(side, "Deshacer último corte o pincelada", () =>
            {
                var last = tool.SelectedIndex > 4 ? st.Paint : st.Cuts;
                if (last.Count > 0) last.RemoveAt(last.Count - 1);
                Show2D();
            });
            Field(side, "airHi", "Aire: umbral máximo (HU)", "-400");
            Field(side, "zMin", "Vía aérea: corte inferior", "0"); Field(side, "zMax", "Vía aérea: corte superior", (vol.D - 1).ToString());
            Add(side, "Segmentar vía aérea", SegmentAirway);
            Field(side, "bone", "Hueso: umbral (HU)", "300"); Field(side, "cut", "Radio de corte, mm", "4");
            Add(side, "Separar cráneo / maxilar / mandíbula", SegmentBone);
            side.Children.Add(Label("En la lateral, el clic marca:")); side.Children.Add(point);
            Add(side, "Importar lateral (imagen)...", Import);
            Field(side, "pitch", "Orientar lateral: cabeceo, °", "0"); Field(side, "roll", "Orientar lateral: inclinación, °", "0"); Field(side, "yaw", "Orientar lateral: giro, °", "0");
            Add(side, "Generar lateral desde el CBCT", () => { st.Image = null; st.Points.Clear(); st.MmPerPixel = 0; mode.SelectedIndex = 2; Show2D(); });
            Field(side, "ruler", "Calibrar imagen importada: mm entre S y N", "70");
            Add(side, "Calibrar con S y N", () =>
            {
                double[] a, b;
                if (st.Image == null || !st.Points.TryGetValue("S", out a) || !st.Points.TryGetValue("N", out b)) { msg.Text = "Importá la imagen y marcá S y N."; return; }
                st.MmPerPixel = Num("ruler") / Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2)); Show2D();
            });
            foreach (var n in Craneo.Norms) Field(side, "n" + n.Name, "Norma " + n.Name + " (media;DE)", n.Norm + ";" + n.Sd);
            Add(side, "Ver medidas", () => msg.Text = Report());
            Add(side, "Exportar STL y reporte...", Export);
            side.Children.Add(msg);
            WindowTools.Attach(this, side, () => busy, () => Capture().ToJsonString(), s => Restore(JsonNode.Parse(s)), view);
            var root = new DockPanel();
            var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(scroll, Dock.Left); root.Children.Add(scroll);
            var split = new Grid(); split.ColumnDefinitions.Add(new ColumnDefinition()); split.ColumnDefinitions.Add(new ColumnDefinition());
            canvas.Children.Add(image);
            split.Children.Add(new Viewbox { Child = canvas, Stretch = Stretch.Uniform });
            view.Children.Add(new DefaultLights()); view.Children.Add(scene); Grid.SetColumn(view, 1); split.Children.Add(view);
            root.Children.Add(split); Content = root;
            mode.SelectionChanged += (s, e) => Show2D();
            slice.ValueChanged += (s, e) => Show2D();
            point.SelectionChanged += (s, e) => Show2D();
            canvas.MouseLeftButtonDown += (s, e) =>
            {
                var at = e.GetPosition(canvas); stroke = at;
                // un punto ya marcado se arrastra
                if (mode.SelectedIndex == 2)
                    dragged = st.Points.Where(q => Math.Abs(q.Value[0] - at.X) < 7 && Math.Abs(q.Value[1] - at.Y) < 7).Select(q => q.Key).FirstOrDefault();
                if (dragged == null) Click(at); else canvas.CaptureMouse();
            };
            canvas.MouseMove += (s, e) =>
            {
                if (dragged == null && e.LeftButton == System.Windows.Input.MouseButtonState.Pressed && mode.SelectedIndex < 2 && tool.SelectedIndex >= 4)
                {
                    var now = e.GetPosition(canvas);
                    if ((now - stroke).Length * pixel > 1.5) { stroke = now; Click(now); }
                    return;
                }
                if (dragged == null) return;
                var at = e.GetPosition(canvas); st.Points[dragged] = new[] { at.X, at.Y }; Show2D();
            };
            canvas.MouseLeftButtonUp += (s, e) => { if (dragged == null) return; dragged = null; canvas.ReleaseMouseCapture(); msg.Text = Report(); };
            Show2D();
        }

        static TextBlock Label(string t) { return new TextBlock { Text = t, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }; }
        void Add(Panel p, string text, Action act)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(6, 3, 6, 3) };
            b.Click += (s, e) => { if (busy) return; try { act(); } catch (Exception ex) { ErrorLog.Add(ex, "Cráneo"); msg.Text = ex.Message; } };
            p.Children.Add(b);
        }
        void Field(Panel p, string key, string label, string value) { p.Children.Add(Label(label)); p.Children.Add(box[key] = new TextBox { Text = value }); }
        double Num(string key) { double v; return double.TryParse(box[key].Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }

        BitmapSource Gray(int w, int h, byte[] data) { return BitmapSource.Create(w, h, 96, 96, PixelFormats.Gray8, null, data, w); }
        static byte Level(double hu) { return (byte)Math.Max(0, Math.Min(255, (hu + 1000) * 255 / 3000)); }

        /// <summary>Corte axial, sagital o lateral (proyección de todo el ancho), con píxeles cuadrados.</summary>
        BitmapSource Render()
        {
            int m = mode.SelectedIndex;
            if (m == 2 && st.Image != null)
            {
                var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = new MemoryStream(Convert.FromBase64String(st.Image)); img.EndInit();
                pixel = st.MmPerPixel;
                return img;
            }
            pixel = Math.Min(vol.Sx, Math.Min(vol.Sy, vol.Sz));
            double wmm = m == 0 ? vol.W * vol.Sx : vol.H * vol.Sy, hmm = m == 0 ? vol.H * vol.Sy : vol.D * vol.Sz;
            int w = (int)(wmm / pixel), h = (int)(hmm / pixel);
            var data = new byte[w * h];
            var turn = Craneo.Turn(Num("pitch"), Num("roll"), Num("yaw"));
            slice.Maximum = m == 0 ? vol.D - 1 : vol.W - 1;
            int at = (int)Math.Min(slice.Value, slice.Maximum);
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    if (m == 0)
                        data[x + w * y] = Level(vol.Data[Math.Min(vol.W - 1, (int)(x * pixel / vol.Sx)) + vol.W * (Math.Min(vol.H - 1, (int)(y * pixel / vol.Sy)) + vol.H * at)]);
                    else
                    {
                        int j = Math.Min(vol.H - 1, (int)(x * pixel / vol.Sy)), k = Math.Min(vol.D - 1, (int)((h - 1 - y) * pixel / vol.Sz));
                        if (m == 1) data[x + w * y] = Level(vol.Data[at + vol.W * (j + vol.H * k)]);
                        else
                        {
                            double sum = 0;
                            for (int i = 0; i < vol.W; i++) sum += Math.Max(-1000, (int)Craneo.Sample(vol, turn, i * vol.Sx, x * pixel, (h - 1 - y) * pixel));
                            data[x + w * y] = (byte)Math.Max(0, Math.Min(255, (sum / vol.W + 1000) * 255 / 1500));
                        }
                    }
                }
            });
            return Gray(w, h, data);
        }

        void Show2D()
        {
            var bmp = Render();
            image.Source = bmp; image.Width = canvas.Width = bmp.PixelWidth; image.Height = canvas.Height = bmp.PixelHeight;
            canvas.Children.RemoveRange(1, canvas.Children.Count - 1);
            int m = mode.SelectedIndex, at = (int)slice.Value;
            if (m < 2)
            {
                foreach (var s in st.Seeds.Where(q => Math.Abs((m == 0 ? q[2] : q[0]) - at) < 4))
                    Dot(m == 0 ? s[0] * vol.Sx / pixel : s[1] * vol.Sy / pixel, m == 0 ? s[1] * vol.Sy / pixel : bmp.PixelHeight - s[2] * vol.Sz / pixel, Brushes.Lime, "");
                foreach (var s in st.Cuts.Where(q => Math.Abs((m == 0 ? q[2] : q[0]) - at) < 4))
                    Dot(m == 0 ? s[0] * vol.Sx / pixel : s[1] * vol.Sy / pixel, m == 0 ? s[1] * vol.Sy / pixel : bmp.PixelHeight - s[2] * vol.Sz / pixel, Brushes.Red, "");
                return;
            }
            // trazado
            foreach (var pair in new[] { "S-N", "N-A", "N-B", "Po-Or", "Go-Me", "N-Me" })
            {
                var n = pair.Split('-'); double[] a, b;
                if (st.Points.TryGetValue(n[0], out a) && st.Points.TryGetValue(n[1], out b))
                    canvas.Children.Add(new Line { X1 = a[0], Y1 = a[1], X2 = b[0], Y2 = b[1], Stroke = Brushes.Cyan, StrokeThickness = 1.5 });
            }
            foreach (var p in st.Points) Dot(p.Value[0], p.Value[1], Brushes.Yellow, p.Key);
        }

        void Dot(double x, double y, Brush color, string name)
        {
            var e = new Ellipse { Width = 6, Height = 6, Fill = color };
            Canvas.SetLeft(e, x - 3); Canvas.SetTop(e, y - 3); canvas.Children.Add(e);
            var t = new TextBlock { Text = name, Foreground = color };
            Canvas.SetLeft(t, x + 4); Canvas.SetTop(t, y - 8); canvas.Children.Add(t);
        }

        void Click(Point p)
        {
            int m = mode.SelectedIndex;
            if (m == 2)
            {
                st.Points[(string)point.SelectedItem] = new[] { p.X, p.Y };
                if (point.SelectedIndex < point.Items.Count - 1) point.SelectedIndex++;
                Show2D(); return;
            }
            int at = (int)slice.Value, h = (int)canvas.Height;
            int x = m == 0 ? (int)(p.X * pixel / vol.Sx) : at;
            int y = m == 0 ? (int)(p.Y * pixel / vol.Sy) : (int)(p.X * pixel / vol.Sy);
            int z = m == 0 ? at : (int)((h - p.Y) * pixel / vol.Sz);
            x = Math.Max(0, Math.Min(vol.W - 1, x)); y = Math.Max(0, Math.Min(vol.H - 1, y)); z = Math.Max(0, Math.Min(vol.D - 1, z));
            if (tool.SelectedIndex == 4) st.Cuts.Add(new[] { x, y, z });
            else if (tool.SelectedIndex > 4) st.Paint.Add(new[] { x, y, z, tool.SelectedIndex - 4 });
            else st.Seeds.Add(new[] { x, y, z, tool.SelectedIndex });
            Show2D();
        }

        async void SegmentAirway()
        {
            var seeds = st.Seeds.Where(s => s[3] == 0).Select(s => (s[0], s[1], s[2], 1)).ToList();
            if (seeds.Count == 0) { msg.Text = "Poné una semilla dentro de la vía aérea."; return; }
            double hi = Num("airHi"); int z0 = (int)Num("zMin"), z1 = (int)Num("zMax");
            var cuts = st.Cuts.Select(c => (c[0], c[1], c[2])).ToList(); double radius = Num("cut");
            busy = true; msg.Text = "Segmentando...";
            try
            {
                air = await Task.Run(() => Craneo.Airway(Craneo.Grow(vol, short.MinValue, hi, seeds, cuts, radius, z0, z1)));
                meshes["via_aerea"] = air.Mesh; Draw();
                msg.Text = Report() + (air.Leaks ? "\nATENCIÓN: la región llega al borde del volumen; ajustá los límites o agregá cortes." : "");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Vía aérea"); msg.Text = ex.Message; }
            busy = false;
        }

        async void SegmentBone()
        {
            var paint = st.Paint.Select(q => (q[0], q[1], q[2], q[3])).ToList();
            var seeds = st.Seeds.Where(s => s[3] > 0).Select(s => (s[0], s[1], s[2], s[3])).ToList();
            if (seeds.Count == 0) { msg.Text = "Poné semillas en cráneo, maxilar y mandíbula."; return; }
            double lo = Num("bone"), radius = Num("cut"); var cuts = st.Cuts.Select(c => (c[0], c[1], c[2])).ToList();
            busy = true; msg.Text = "Segmentando...";
            try
            {
                var found = await Task.Run(() =>
                {
                    var g = Craneo.Grow(vol, lo, short.MaxValue, seeds, cuts, radius, 0, vol.D - 1);
                    Craneo.Paint(g, paint, radius);
                    return new[] { "craneo", "maxilar", "mandibula" }.Select((n, i) => (n, Craneo.Mesh(g, i + 1))).Where(r => r.Item2.T.Count > 0).ToList();
                });
                foreach (var r in found) meshes[r.n] = r.Item2;
                Draw(); msg.Text = found.Count == 0 ? "Las semillas no cayeron en hueso." : "Mallas: " + string.Join(", ", found.Select(r => r.n)) + ".";
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Segmentación ósea"); msg.Text = ex.Message; }
            busy = false;
        }

        void Draw()
        {
            var group = new Model3DGroup();
            var colors = new Dictionary<string, Color> { { "craneo", Color.FromArgb(120, 230, 220, 195) }, { "maxilar", Color.FromRgb(240, 190, 90) }, { "mandibula", Color.FromRgb(120, 200, 140) } };
            foreach (var pair in meshes)
            {
                var m = pair.Value;
                if (pair.Key != "via_aerea") { group.Children.Add(Model(m, m.T, colors[pair.Key])); continue; }
                if (air == null) { group.Children.Add(Model(m, m.T, Colors.DeepSkyBlue)); continue; }
                // rojo: área cercana a la mínima; amarillo: intermedia; celeste: amplia
                var bands = new[] { new List<int>(), new List<int>(), new List<int>() };
                for (int i = 0; i + 2 < m.T.Count; i += 3)
                {
                    double z = m.V[m.T[i]].Z, area = air.Areas.OrderBy(a => Math.Abs(a.Z - z)).First().Area;
                    var t = bands[area < air.MinAreaMm2 * 1.3 ? 0 : area < air.MinAreaMm2 * 2.2 ? 1 : 2];
                    t.Add(m.T[i]); t.Add(m.T[i + 1]); t.Add(m.T[i + 2]);
                }
                var c = new[] { Colors.Red, Colors.Gold, Colors.DeepSkyBlue };
                for (int k = 0; k < 3; k++) group.Children.Add(Model(m, bands[k], c[k]));
            }
            scene.Content = group; view.ZoomExtents();
        }

        static GeometryModel3D Model(TriMesh m, IEnumerable<int> tris, Color c)
        {
            var g = new MeshGeometry3D();
            foreach (var v in m.V) g.Positions.Add(new Point3D(v.X, v.Y, v.Z));
            foreach (int i in tris) g.TriangleIndices.Add(i);
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        void Import()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Imágenes (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
            if (d.ShowDialog(this) != true) return;
            st.Image = Convert.ToBase64String(File.ReadAllBytes(d.FileName)); st.Points.Clear(); st.MmPerPixel = 0;
            mode.SelectedIndex = 2; Show2D();
        }

        internal string Report()
        {
            var s = new StringBuilder();
            if (air != null) s.AppendLine("Vía aérea: volumen " + air.VolumeCm3.ToString("0.0") + " cm³; área mínima " + air.MinAreaMm2.ToString("0") + " mm² (altura " + air.MinZ.ToString("0.0") + " mm).");
            double scale = st.Image != null ? st.MmPerPixel : Math.Min(vol.Sx, Math.Min(vol.Sy, vol.Sz));
            var mm = st.Points.ToDictionary(p => p.Key, p => new Vec2((float)p.Value[0], (float)p.Value[1]) * (float)(scale > 0 ? scale : 1));
            foreach (var r in Craneo.Measure(mm))
            {
                if (r.Key == "N-Me mm" && scale <= 0) continue;     // sin calibrar no hay milímetros
                var n = box["n" + r.Key].Text.Split(';'); double mean, sd;
                string mark = "";
                if (n.Length == 2 && double.TryParse(n[0].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out mean)
                    && double.TryParse(n[1].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sd))
                    mark = r.Value > mean + sd ? " ↑" : r.Value < mean - sd ? " ↓" : "";
                s.AppendLine(r.Key + ": " + r.Value.ToString("0.0") + " (norma " + box["n" + r.Key].Text + ")" + mark);
            }
            return s.Length == 0 ? "Todavía no hay medidas." : s.ToString();
        }

        void Export()
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "Reporte (*.txt)|*.txt", FileName = "reporte_craneo.txt" };
            if (d.ShowDialog(this) != true) return;
            var dir = System.IO.Path.GetDirectoryName(d.FileName);
            File.WriteAllText(d.FileName, Report());
            foreach (var m in meshes) MeshTools.WriteStl(System.IO.Path.Combine(dir, m.Key + ".stl"), m.Value, m.Key);
            msg.Text = "Guardado: reporte y " + meshes.Count + " STL.";
        }

        /// <summary>Semillas, cortes, puntos, normas, lateral importada y mallas.</summary>
        public JsonNode Capture()
        {
            st.Fields = box.ToDictionary(b => b.Key, b => b.Value.Text);
            st.Meshes = meshes.ToDictionary(m => m.Key, m => DentureWindow.Encode(m.Value));
            return JsonSerializer.SerializeToNode(st);
        }

        public void Restore(JsonNode node)
        {
            st = JsonSerializer.Deserialize<State>(node) ?? new State();
            foreach (var f in st.Fields) if (box.ContainsKey(f.Key)) box[f.Key].Text = f.Value;
            meshes.Clear(); air = null;
            foreach (var m in st.Meshes) meshes[m.Key] = DentureWindow.Decode(m.Value);
            Draw(); Show2D();
        }
    }
}
