using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using HelixToolkit.Wpf;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    /// <summary>Etapa 10: capturas, video, informe PDF, visor, análisis facial e impresión.</summary>
    public sealed class ComunicacionWindow : Window
    {
        readonly Func<Dictionary<string, string>> fields;
        readonly string logo;
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D scene = new ModelVisual3D();
        readonly ComboBox source = new ComboBox(), background = new ComboBox(), facialTool = new ComboBox();
        readonly TextBox scale = new TextBox { Text = "3" }, frames = new TextBox { Text = "90" },
            template = new TextBox { AcceptsReturn = true, Height = 160, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly TextBlock msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
        readonly List<BitmapSource> captures = new List<BitmapSource>();
        List<Window> windows = new List<Window>();
        TriMesh face, reference;
        List<Point> faceUv; Brush faceTexture;
        readonly List<NVec> facePts = new List<NVec>(), refPts = new List<NVec>(), midline = new List<NVec>(), occlusal = new List<NVec>(), smile = new List<NVec>();
        readonly string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Blewsky");
        List<PrintProfile> profiles = new List<PrintProfile> { new PrintProfile(), new PrintProfile { Name = "Modelo dental con soportes", Supports = true, TiltX = 15 } };
        readonly ComboBox profile = new ComboBox();
        bool busy;

        public ComunicacionWindow(Func<Dictionary<string, string>> fields, string logo)
        {
            this.fields = fields; this.logo = logo;
            Title = "Comunicación, informes y exportación"; Width = 1100; Height = 780;
            Background = new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            var side = new StackPanel { Width = 300, Margin = new Thickness(8) };
            Label(side, "Vista a capturar (ventanas abiertas)"); side.Children.Add(source);
            source.DropDownOpened += (s, e) => Sources();
            foreach (var b in new[] { "Fondo transparente", "Fondo blanco", "Fondo negro", "Fondo azul" }) background.Items.Add(b);
            background.SelectedIndex = 0; side.Children.Add(background);
            Label(side, "Escala de la captura (1 a 6)"); side.Children.Add(scale);
            Add(side, "Guardar captura PNG...", SaveCapture);
            Add(side, "Agregar captura al informe", () => { captures.Add(Capture(Target())); msg.Text = captures.Count + " imágenes en el informe."; });
            Label(side, "Cuadros de la animación"); side.Children.Add(frames);
            Add(side, "Animación orbital / de etapas...", Animate);
            Label(side, "Plantilla del informe ({paciente}, {documento}, {profesional}, {consultorio}, {fecha}, {implantes}, {ortodoncia}, {ibt}, {protesis}, {coronas}, {cefalometria}; una línea con | es una fila de tabla)");
            var templatePath = Path.Combine(dataDir, "plantilla_informe.txt");
            template.Text = File.Exists(templatePath) ? File.ReadAllText(templatePath)
                : "# Informe de planificación\nPaciente | {paciente}\nDocumento | {documento}\nProfesional | {profesional}\nFecha | {fecha}\n\n{implantes}\n{ortodoncia}\n{ibt}\n{protesis}\n{coronas}\n{cefalometria}\n\nBlewsky no es un dispositivo médico certificado: verificar toda la planificación.";
            side.Children.Add(template);
            Add(side, "Guardar plantilla", () => { Directory.CreateDirectory(dataDir); File.WriteAllText(templatePath, template.Text); msg.Text = "Plantilla guardada."; });
            Add(side, "Vista previa del informe", () =>
            {
                var temp = Path.Combine(Path.GetTempPath(), "blewsky_vista_previa_" + DateTime.Now.Ticks + ".pdf");
                Report(temp);
                Process.Start(new ProcessStartInfo(temp) { UseShellExecute = true });
            });
            Add(side, "Generar informe PDF...", () => { var path = AskSave("PDF (*.pdf)|*.pdf", "informe.pdf"); if (path != null) Report(path); });
            Add(side, "Visor de un proyecto (solo lectura)...", Viewer);
            Label(side, "Análisis facial (Shift+clic)");
            Add(side, "Abrir escaneo facial (OBJ/PLY)...", () => { OpenFace(); });
            Add(side, "Abrir referencia (escaneo o hueso STL)...", () => { var m = Open(); if (m != null) { reference = m; refPts.Clear(); Draw(); view.ZoomExtents(); } });
            foreach (var t in new[] { "Punto en la cara (alinear)", "Punto en la referencia (alinear)", "Línea media (2)", "Plano oclusal (3)", "Sonrisa" }) facialTool.Items.Add(t);
            facialTool.SelectedIndex = 0; side.Children.Add(facialTool);
            Add(side, "Alinear (3 o más pares, en el mismo orden)", Align);
            var profilePath = Path.Combine(dataDir, "perfiles_impresora.json");
            if (File.Exists(profilePath)) try { profiles = JsonSerializer.Deserialize<List<PrintProfile>>(File.ReadAllText(profilePath)); } catch (Exception ex) { ErrorLog.Add(ex, "Perfiles"); }
            else try { Directory.CreateDirectory(dataDir); File.WriteAllText(profilePath, JsonSerializer.Serialize(profiles, new JsonSerializerOptions { WriteIndented = true })); } catch (Exception ex) { ErrorLog.Add(ex, "Perfiles"); }
            Label(side, "Impresión (editar perfiles en " + profilePath + ")");
            foreach (var p in profiles) profile.Items.Add(p.Name);
            profile.SelectedIndex = 0; side.Children.Add(profile);
            try
            {
                var wanted = Casos.Leer<Preferencias>(MainWindow.ArchivoPreferencias).Impresora;
                int found = profiles.FindIndex(p => p.Name == wanted);
                if (found >= 0) profile.SelectedIndex = found;
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Preferencias"); }
            profile.SelectionChanged += (s, e) =>
            {
                try
                {
                    var p = Casos.Leer<Preferencias>(MainWindow.ArchivoPreferencias);
                    p.Impresora = profiles[profile.SelectedIndex].Name; Casos.Escribir(MainWindow.ArchivoPreferencias, p);
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Preferencias"); }
            };
            Add(side, "Preparar STL para imprimir...", Print);
            side.Children.Add(msg);
            WindowTools.Attach(this, side, () => busy);
            var root = new DockPanel();
            var scroll = new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(scroll, Dock.Left); root.Children.Add(scroll);
            view.Children.Add(new DefaultLights()); view.Children.Add(scene);
            view.PreviewMouseLeftButtonDown += Click;
            root.Children.Add(view); Content = root;
            Loaded += (s, e) => Sources();
        }

        static void Label(Panel p, string t) { p.Children.Add(new TextBlock { Text = t, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap }); }
        void Add(Panel p, string text, Action act)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(6, 3, 6, 3) };
            b.Click += (s, e) => { if (busy) return; try { act(); } catch (Exception ex) { ErrorLog.Add(ex, "Comunicación"); msg.Text = ex.Message; } };
            p.Children.Add(b);
        }

        /// <summary>Informe en un paso, con la plantilla guardada y la vista de la ventana indicada.</summary>
        internal void InformeRapido(string path, Window source_)
        {
            captures.Clear();
            try { captures.Add(Capture(source_)); }
            catch (Exception ex) { ErrorLog.Add(ex, "Captura del informe"); }
            Report(path);
        }

        static HelixViewport3D Find(DependencyObject o)
        {
            var found = o as HelixViewport3D;
            if (found != null) return found;
            foreach (var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())
            {
                var r = Find(child);
                if (r != null) return r;
            }
            return null;
        }

        void Sources()
        {
            int keep = source.SelectedIndex;
            windows = Application.Current.Windows.OfType<Window>().Where(w => w.IsVisible && Find(w) != null).ToList();
            source.Items.Clear();
            foreach (var w in windows) source.Items.Add(w.Title);
            source.SelectedIndex = keep >= 0 && keep < windows.Count ? keep : 0;
        }

        Window Target() { if (source.SelectedIndex < 0 || source.SelectedIndex >= windows.Count) Sources(); return windows[source.SelectedIndex]; }

        static double Num(TextBox b, double fallback) { double v; return double.TryParse(b.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback; }

        BitmapSource Capture(Window w)
        {
            var v = Find(w).Viewport;
            double k = Math.Max(1, Math.Min(6, Num(scale, 3)));
            // tamaño par: lo exige el codificador de video
            int width = (int)(v.ActualWidth * k) / 2 * 2, height = (int)(v.ActualHeight * k) / 2 * 2;
            var area = new Rect(0, 0, v.ActualWidth, v.ActualHeight);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                var fill = new[] { null, Brushes.White, Brushes.Black, Brushes.MidnightBlue }[background.SelectedIndex];
                if (fill != null) dc.DrawRectangle(fill, null, area);
            }
            var bmp = new RenderTargetBitmap(width, height, 96 * k, 96 * k, PixelFormats.Pbgra32);
            bmp.Render(visual); bmp.Render(v);
            return bmp;
        }

        static void SavePng(BitmapSource bmp, string path)
        {
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) enc.Save(f);
        }

        string AskSave(string filter, string name)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = name };
            return d.ShowDialog(this) == true ? d.FileName : null;
        }

        void SaveCapture()
        {
            var path = AskSave("PNG (*.png)|*.png", "captura.png");
            if (path != null) { SavePng(Capture(Target()), path); msg.Text = "Captura guardada."; }
        }

        async void Animate()
        {
            var path = AskSave("Video MP4 (*.mp4)|*.mp4", "animacion.mp4");
            if (path == null) return;
            busy = true;
            try
            {
                var w = Target(); var camera = Find(w).Camera as ProjectionCamera;
                var setup = w as SetupWindow;
                int n = Math.Max(2, (int)Num(frames, 90));
                var dir = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + "_cuadros");
                Directory.CreateDirectory(dir);
                var position = camera.Position; var look = camera.LookDirection; var up = camera.UpDirection;
                var target = position + look; var axis = up; axis.Normalize();
                for (int i = 0; i < n && !Cancelacion.Pedida; i++)
                {
                    // ida y vuelta de 60° en la vista actual, avanzando las etapas si es el setup
                    double angle = 30 * Math.Sin(2 * Math.PI * i / n);
                    var m = new RotateTransform3D(new AxisAngleRotation3D(axis, angle)).Value;
                    var turned = m.Transform(look);
                    camera.LookDirection = turned; camera.Position = target - turned; camera.UpDirection = m.Transform(up);
                    if (setup != null) setup.ShowProgress((double)i / (n - 1));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    SavePng(Capture(w), Path.Combine(dir, "c" + i.ToString("0000") + ".png"));
                }
                camera.Position = position; camera.LookDirection = look; camera.UpDirection = up;
                var local = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe");
                try
                {
                    var info = new ProcessStartInfo(File.Exists(local) ? local : "ffmpeg") { UseShellExecute = false, CreateNoWindow = true };
                    info.Arguments = "-y -framerate 30 -i \"" + Path.Combine(dir, "c%04d.png") + "\" -pix_fmt yuv420p \"" + path + "\"";
                    var process = Process.Start(info);
                    await Task.Run(() => process.WaitForExit());
                    msg.Text = process.ExitCode == 0 ? "Video guardado." : "ffmpeg falló; quedó la secuencia PNG en " + dir;
                }
                catch (System.ComponentModel.Win32Exception) { msg.Text = "No hay ffmpeg: quedó la secuencia PNG en " + dir; }
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Animación"); msg.Text = ex.Message; }
            busy = false;
        }

        void Report(string path)
        {
            var text = template.Text;
            foreach (var f in fields()) text = text.Replace("{" + f.Key + "}", f.Value);
            var doc = new PdfDocument();
            var title = new XFont("Arial", 16); var font = new XFont("Arial", 10);
            PdfPage page = null; XGraphics g = null; double y = 0;
            Action newPage = () => { if (g != null) g.Dispose(); page = doc.AddPage(); g = XGraphics.FromPdfPage(page); y = 40; };
            Action<double> room = h => { if (y + h > page.Height.Point - 40) newPage(); };
            newPage();
            if (!string.IsNullOrWhiteSpace(logo) && File.Exists(logo))
            {
                var image = XImage.FromStream(new MemoryStream(File.ReadAllBytes(logo)));
                double w = 50.0 * image.PixelWidth / image.PixelHeight;
                g.DrawImage(image, 40, y, w, 50); y += 60;
            }
            double full = page.Width.Point - 80;
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                bool heading = raw.StartsWith("# ");
                var cells = (heading ? raw.Substring(2) : raw).Split('|');
                bool table = cells.Length > 1;
                double width = full / cells.Length;
                var used = heading ? title : font;
                var columns = cells.Select(c => Wrap(g, c.Trim(), used, width - 8)).ToList();
                int rows = columns.Max(c => c.Count);
                for (int r = 0; r < rows; r++)
                {
                    room(used.Size + 5);
                    for (int i = 0; i < cells.Length; i++)
                    {
                        if (table) g.DrawRectangle(XPens.LightGray, 40 + i * width, y, width, used.Size + 5);
                        if (r < columns[i].Count) g.DrawString(columns[i][r], used, XBrushes.Black, 44 + i * width, y + used.Size);
                    }
                    y += used.Size + 5;
                }
            }
            foreach (var shot in captures)
            {
                var s = new MemoryStream(); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(shot)); enc.Save(s); s.Position = 0;
                var image = XImage.FromStream(s);
                double w = full, h = w * image.PixelHeight / image.PixelWidth;
                if (h > 320) { h = 320; w = h * image.PixelWidth / image.PixelHeight; }
                room(h + 10); g.DrawImage(image, 40, y, w, h); y += h + 10;
            }
            g.Dispose(); doc.Save(path); msg.Text = "Informe guardado.";
        }

        static List<string> Wrap(XGraphics g, string text, XFont font, double width)
        {
            var lines = new List<string>(); var line = "";
            foreach (var word in text.Split(' '))
            {
                var next = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && g.MeasureString(next, font).Width > width) { lines.Add(line); line = word; }
                else line = next;
            }
            lines.Add(line);
            return lines;
        }

        async void Viewer()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Proyecto Blewsky (*.bsproj)|*.bsproj" };
            if (d.ShowDialog(this) != true) return;
            try
            {
                var lr = await Task.Run(() => BsProjectFile.Load(d.FileName));
                var v = new HelixViewport3D(); v.Children.Add(new DefaultLights());
                var panel = new StackPanel { Width = 200 };
                int i = 0;
                foreach (var entry in lr.Project.Meshes)
                {
                    TriMesh m;
                    if (!lr.Meshes.TryGetValue(entry.Id, out m)) continue;
                    var visual = new ModelVisual3D { Content = Model(m, m.T, Color.FromRgb(220, 210, 190)) };
                    v.Children.Add(visual);
                    var check = new CheckBox { Content = entry.Role + " " + ++i, IsChecked = true };
                    check.Checked += (s, e) => v.Children.Add(visual); check.Unchecked += (s, e) => v.Children.Remove(visual);
                    panel.Children.Add(check);
                }
                // trabajos de prótesis, coronas y cráneo guardados dentro del proyecto
                var extra = new List<(string Name, string Data)>();
                Action<string, System.Text.Json.Nodes.JsonNode> take = (name, node) => { if (node != null) extra.Add((name, node.GetValue<string>())); };
                if (lr.Project.Denture?["Meshes"] is System.Text.Json.Nodes.JsonObject dm)
                    foreach (var pair in dm) take("Prótesis " + pair.Key, pair.Value);
                take("Coronas: escaneo", lr.Project.Cad?["Scan"]);
                take("Coronas: restauración", lr.Project.Cad?["Result"]);
                if (lr.Project.Craneo?["Meshes"] is System.Text.Json.Nodes.JsonObject cm)
                    foreach (var pair in cm) take("Cráneo " + pair.Key, pair.Value);
                foreach (var item in extra)
                {
                    var m = DentureWindow.Decode(item.Data);
                    var visual = new ModelVisual3D { Content = Model(m, m.T, Color.FromRgb(200, 205, 215)) };
                    var check = new CheckBox { Content = item.Name };
                    check.Checked += (s, e) => v.Children.Add(visual); check.Unchecked += (s, e) => v.Children.Remove(visual);
                    panel.Children.Add(check);
                }
                var dock = new DockPanel(); DockPanel.SetDock(panel, Dock.Left); dock.Children.Add(panel); dock.Children.Add(v);
                new Window { Title = "Visor (solo lectura): " + Path.GetFileName(d.FileName), Width = 900, Height = 650, Content = dock, Owner = this }.Show();
                v.ZoomExtents();
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Visor"); msg.Text = ex.Message; }
        }

        TriMesh Open()
        {
            bool fromFile;
            var own = CasoActual.Elegir(this, out fromFile);
            if (!fromFile) return own;
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Mallas (*.obj;*.ply;*.stl)|*.obj;*.ply;*.stl" };
            return d.ShowDialog(this) == true ? ScanReader.Read(d.FileName) : null;
        }

        void OpenFace()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Escaneo facial (*.obj;*.ply;*.stl)|*.obj;*.ply;*.stl" };
            if (d.ShowDialog(this) != true) return;
            faceUv = null; faceTexture = null;
            if (d.FileName.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
            {
                var t = TexturedMesh.Load(d.FileName);
                face = t.Mesh;
                var file = t.Texture;
                if (file == null)
                {
                    var pick = new Microsoft.Win32.OpenFileDialog { Title = "Textura (opcional: Cancelar para seguir sin ella)", Filter = "Imagen (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
                    if (pick.ShowDialog(this) == true) file = pick.FileName;
                }
                if (file != null)
                {
                    var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.UriSource = new Uri(Path.GetFullPath(file)); image.EndInit();
                    faceTexture = new ImageBrush(image) { ViewportUnits = BrushMappingMode.Absolute, TileMode = TileMode.Tile };
                    faceUv = t.Uv.Select(u => new Point(u.X, 1 - u.Y)).ToList();
                }
            }
            else if (d.FileName.EndsWith(".ply", StringComparison.OrdinalIgnoreCase))
            {
                bool palette;
                var t = PlyTexture.Load(d.FileName, out palette);
                face = t.Mesh;
                BitmapSource image = null;
                if (palette)
                {
                    var pixels = new byte[64 * 64 * 3];
                    for (int i = 0; i < 4096; i++) { pixels[3 * i] = (byte)(i / 256 * 16 + 8); pixels[3 * i + 1] = (byte)(i / 16 % 16 * 16 + 8); pixels[3 * i + 2] = (byte)(i % 16 * 16 + 8); }
                    image = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Rgb24, null, pixels, 64 * 3);
                }
                else if (t.Texture != null) image = new BitmapImage(new Uri(Path.GetFullPath(t.Texture)));
                if (image != null)
                {
                    faceTexture = new ImageBrush(image) { ViewportUnits = BrushMappingMode.Absolute, TileMode = TileMode.Tile };
                    faceUv = t.Uv.Select(u => new Point(u.X, 1 - u.Y)).ToList();
                }
            }
            else face = ScanReader.Read(d.FileName);
            facePts.Clear(); midline.Clear(); occlusal.Clear(); smile.Clear(); Draw(); view.ZoomExtents();
            msg.Text = faceTexture != null ? "Cara cargada con textura." : "Cara cargada sin textura.";
        }

        GeometryModel3D Textured()
        {
            var g = new MeshGeometry3D();
            foreach (var v in face.V) g.Positions.Add(new Point3D(v.X, v.Y, v.Z));
            foreach (int i in face.T) g.TriangleIndices.Add(i);
            foreach (var u in faceUv) g.TextureCoordinates.Add(u);
            var mat = new DiffuseMaterial(faceTexture);
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        void Click(object sender, MouseButtonEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Shift) == 0) return;
            e.Handled = true;
            var hit = Viewport3DHelper.FindNearestPoint(view.Viewport, e.GetPosition(view));
            if (hit == null) return;
            var list = new[] { facePts, refPts, midline, occlusal, smile }[facialTool.SelectedIndex];
            int max = new[] { 12, 12, 2, 3, 40 }[facialTool.SelectedIndex];
            if (list.Count >= max) list.Clear();
            list.Add(new NVec((float)hit.Value.X, (float)hit.Value.Y, (float)hit.Value.Z));
            Draw();
        }

        void Align()
        {
            if (face == null || facePts.Count < 3 || facePts.Count != refPts.Count) { msg.Text = "Marcá la misma cantidad de puntos (3 o más) en la cara y en la referencia."; return; }
            var t = RigidTransform.Fit(facePts, refPts);
            face = t.Apply(face);
            foreach (var list in new[] { facePts, midline, smile, occlusal })
                for (int i = 0; i < list.Count; i++) list[i] = t.Apply(list[i]);
            Draw(); view.ZoomExtents(); msg.Text = "Cara alineada.";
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
            var group = new Model3DGroup();
            if (reference != null) group.Children.Add(Model(reference, reference.T, Color.FromRgb(235, 228, 210)));
            if (face != null) group.Children.Add(faceUv != null ? Textured() : Model(face, face.T, Color.FromArgb(150, 225, 170, 140)));
            Action<NVec, Color> dot = (p, c) => { var b = Ibt.Box(p - new NVec(0.7f), p + new NVec(0.7f)); group.Children.Add(Model(b, b.T, c)); };
            // líneas como hileras de puntos
            Action<List<NVec>, Color, bool> path = (l, c, closed) =>
            {
                for (int i = 0; i < l.Count; i++)
                {
                    dot(l[i], c);
                    if (i + 1 >= l.Count && !(closed && l.Count > 2)) continue;
                    var next = l[(i + 1) % l.Count];
                    int steps = (int)(NVec.Distance(l[i], next) / 0.8f);
                    for (int s = 1; s < steps; s++) dot(NVec.Lerp(l[i], next, (float)s / steps), c);
                }
            };
            foreach (var p in facePts) dot(p, Colors.Yellow);
            foreach (var p in refPts) dot(p, Colors.Lime);
            path(midline, Colors.Red, false); path(occlusal, Colors.DeepSkyBlue, true); path(smile, Colors.Magenta, false);
            scene.Content = group;
        }

        void Print()
        {
            var m = Open();
            if (m == null) return;
            var p = profiles[profile.SelectedIndex];
            var path = AskSave("STL (*.stl)|*.stl", "impresion.stl");
            if (path == null) return;
            MeshTools.WriteStl(path, PrintPrep.Prepare(m, p), "impresion");
            File.WriteAllText(Path.ChangeExtension(path, ".txt"), "Perfil: " + p.Name + "\nAltura de capa: " + p.Layer + " mm\nSoportes: " + (p.Supports ? "sí" : "no"));
            msg.Text = "STL preparado.";
        }
    }
}
