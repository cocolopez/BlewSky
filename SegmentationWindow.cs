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
using Microsoft.Win32;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    /// <summary>
    /// Segmentación de dientes en un escaneo (ventana construida en código): semillas + watershed por curvatura, pincel, dividir, fusionar,
    /// margen gingival dibujado, medidas por diente, numeración FDI y exportación. Los algoritmos están en Core/ToothSegmentation.cs.
    /// </summary>
    public sealed class SegmentationWindow : Window
    {
        enum Mode { None, ToothSeed, GumSeed, BrushTooth, BrushGum, SplitA, SplitB, Margin }

        readonly Action<SegmentationData> onSave;
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D meshVisual = new ModelVisual3D(), boneVisual = new ModelVisual3D(), markVisual = new ModelVisual3D();
        readonly StackPanel leftPanel = new StackPanel();
        readonly ListBox toothList = new ListBox();
        readonly TextBlock infoText = new TextBlock(), msgText = new TextBlock();
        readonly UndoRedoStack<int[]> hist = new UndoRedoStack<int[]>(a => a.Length * 4L, 40, 300L * 1024 * 1024);

        TriMesh mesh, exportMesh, boneRef;
        bool canSave, listBusy;
        MeshGraph graph; float[] curv; VertexLocator loc;
        int[] labels;                                   // por vértice: 0 = encía, 1.. = dientes
        readonly List<ToothInfo> teeth = new List<ToothInfo>();
        readonly Dictionary<int, int[]> seedVerts = new Dictionary<int, int[]>();
        readonly List<int> gumSeeds = new List<int>();
        readonly List<NVec> curve = new List<NVec>();
        int nextLabel = 1, splitA = -1, activeLabel = -1;
        Mode mode = Mode.None; bool painting, busy; NVec lastBrush;
        Dictionary<int, ToothMetrics> metrics = new Dictionary<int, ToothMetrics>();
        Brush bgBrush, txtBrush, dimBrush;

        ComboBox occAxis, archKind, antAxis;
        TextBox brushRadius, concavity, gumFraction, mergeDepth;
        CheckBox autoGum, closeBase, showBone, cleanAfter;
        int rightCountSetting;
        Button undoBtn, redoBtn, saveBtn, segBtn;

        static readonly Color[] Palette =
        {
            Color.FromRgb(120, 180, 255), Color.FromRgb(255, 190, 90), Color.FromRgb(130, 220, 140), Color.FromRgb(220, 140, 230), Color.FromRgb(250, 235, 110),
            Color.FromRgb(110, 220, 220), Color.FromRgb(255, 140, 120), Color.FromRgb(170, 170, 255), Color.FromRgb(190, 230, 100), Color.FromRgb(255, 160, 200)
        };

        public SegmentationWindow(TriMesh mesh, TriMesh exportMesh, TriMesh boneRef, string name, SegmentationData initial, bool canSave, Action<SegmentationData> onSave)
        {
            this.onSave = onSave; this.canSave = canSave;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Blewsky;component/Theme.xaml") }); }
            catch (Exception ex) { ErrorLog.Add(ex, "Segmentación: tema"); }
            bgBrush = TryFindResource("Bg") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            txtBrush = TryFindResource("Txt") as Brush ?? new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA));
            dimBrush = TryFindResource("TxtDim") as Brush ?? new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3));
            Title = "Segmentación de dientes";
            Width = 1240; Height = 800; MinWidth = 980; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = bgBrush; Foreground = txtBrush;

            var root = new DockPanel();
            var top = new WrapPanel { Margin = new Thickness(8, 6, 8, 6) };
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(Btn("Abrir escaneo (STL)...", OpenFile));
            undoBtn = Btn("↶ Deshacer", () => { int[] p; string n; if (hist.TryUndo(labels, out p, out n)) { labels = p; AfterChange("Deshecho."); } });
            redoBtn = Btn("↷ Rehacer", () => { int[] p; string n; if (hist.TryRedo(labels, out p, out n)) { labels = p; AfterChange("Rehecho."); } });
            top.Children.Add(undoBtn); top.Children.Add(redoBtn);
            top.Children.Add(Btn("Exportar dientes (STL)...", ExportTeeth));
            saveBtn = Btn("Guardar en el proyecto", SaveToProject, true);
            top.Children.Add(saveBtn);
            root.Children.Add(top);

            var status = new Border { BorderBrush = dimBrush, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
            DockPanel.SetDock(status, Dock.Bottom);
            var st = new StackPanel();
            infoText.FontWeight = FontWeights.SemiBold; infoText.TextWrapping = TextWrapping.Wrap;
            msgText.Foreground = dimBrush; msgText.TextWrapping = TextWrapping.Wrap;
            st.Children.Add(infoText); st.Children.Add(msgText); status.Child = st;
            root.Children.Add(status);

            var scroll = new ScrollViewer { Width = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = leftPanel, Padding = new Thickness(6) };
            DockPanel.SetDock(scroll, Dock.Left);
            BuildSections();
            root.Children.Add(scroll);

            view.ModelUpDirection = new Vector3D(0, 0, 1);
            view.Background = new SolidColorBrush(Color.FromRgb(0x08, 0x11, 0x1F));
            view.ShowCoordinateSystem = true; view.ShowViewCube = true;
            view.Children.Add(new DefaultLights());
            view.Children.Add(boneVisual); view.Children.Add(meshVisual); view.Children.Add(markVisual);
            view.MouseLeftButtonDown += ViewDown; view.MouseMove += ViewMove; view.MouseLeftButtonUp += ViewUp;
            root.Children.Add(view);
            Content = root;

            if (mesh != null) { this.boneRef = boneRef; SetMesh(mesh, exportMesh ?? mesh, name, initial); }
            else { UpdateButtons(); Say("Abrí un escaneo (STL) para empezar."); }
        }

        // =====================================================================
        //  Interfaz
        // =====================================================================
        Button Btn(string text, Action click, bool accent = false)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 6, 6, 0), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (s, e) => click();
            if (accent) { var style = TryFindResource("AccentBtn") as Style; if (style != null) b.Style = style; }
            return b;
        }
        TextBlock Lbl(string t) { return new TextBlock { Text = t, Margin = new Thickness(0, 6, 0, 2), TextWrapping = TextWrapping.Wrap, Foreground = dimBrush }; }
        TextBox Box(string v, double w = 56) { return new TextBox { Text = v, Width = w, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center }; }
        ComboBox Combo(params string[] items) { var c = new ComboBox { Margin = new Thickness(0, 2, 8, 2), MinWidth = 150 }; foreach (var i in items) c.Items.Add(i); c.SelectedIndex = 0; return c; }
        StackPanel Row(params UIElement[] els) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) }; foreach (var e in els) p.Children.Add(e); return p; }
        TextBlock Tag(string t) { return new TextBlock { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }; }
        Expander Sec(string title, bool open, params UIElement[] content)
        {
            var sp = new StackPanel { Margin = new Thickness(8, 4, 4, 10) };
            foreach (var c in content) sp.Children.Add(c);
            return new Expander { Header = title, Content = sp, IsExpanded = open, Foreground = txtBrush, Margin = new Thickness(0, 0, 0, 4) };
        }
        static double Num(TextBox t, double def)
        {
            double v;
            return double.TryParse((t.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        void BuildSections()
        {
            occAxis = Combo("Cara oclusal hacia +Z", "Cara oclusal hacia −Z", "Cara oclusal hacia +Y", "Cara oclusal hacia −Y", "Cara oclusal hacia +X", "Cara oclusal hacia −X");
            archKind = Combo("Arcada superior", "Arcada inferior");
            antAxis = Combo("Adelante = +Y", "Adelante = −Y", "Adelante = +X", "Adelante = −X");
            leftPanel.Children.Add(Sec("1. Orientación del escaneo", true,
                Lbl("Hacia dónde mira la cara de masticación de los dientes, qué arcada es y hacia dónde están los incisivos (sirve para las medidas y la numeración FDI):"),
                occAxis, archKind, antAxis));

            concavity = Box("25"); gumFraction = Box("6"); mergeDepth = Box("1.5");
            cleanAfter = new CheckBox { Content = "Limpiar islas y bordes dentados después de segmentar", IsChecked = true, Foreground = txtBrush, Margin = new Thickness(0, 4, 0, 2) };
            autoGum = new CheckBox { Content = "Detectar la encía sola (borde del escaneo y parte baja)", IsChecked = true, Foreground = txtBrush, Margin = new Thickness(0, 4, 0, 2) };
            segBtn = Btn("Segmentar", Segment, true);
            leftPanel.Children.Add(Sec("2. Semillas y segmentación", true,
                Lbl("Opción rápida: el programa propone una semilla por diente (picos de altura). Es una SUGERENCIA: revisala, y quitá o agregá semillas a mano."),
                Btn("Sugerir semillas automáticamente", SuggestSeedsUi, true),
                Row(Tag("Fusión de cúspides (mm):"), mergeDepth),
                Lbl("Más alto = junta más cúspides en un mismo diente (útil en molares); más bajo = separa más (útil en incisivos con bordes parejos)."),
                Lbl("O marcá UN punto sobre la corona de cada diente (en la cara oclusal o incisal). Si la encía no se detecta bien, marcá algunos puntos de encía."),
                Btn("Marcar un diente (un clic por diente)", () => SetMode(Mode.ToothSeed)),
                Btn("Marcar encía (opcional)", () => SetMode(Mode.GumSeed)),
                Btn("Quitar la última semilla", RemoveLastSeed),
                autoGum, cleanAfter,
                Row(Tag("Parte baja como encía (%):"), gumFraction),
                Row(Tag("Peso de las concavidades:"), concavity),
                Lbl("Más peso = los bordes siguen mejor los surcos (margen gingival y entre dientes)."),
                Btn("Marcar dientes automáticamente", AutoMark),
                segBtn,
                Lbl("Segmentar vuelve a calcular todo desde las semillas (se pierden las correcciones manuales; se puede deshacer).")));

            brushRadius = Box("1.5");
            leftPanel.Children.Add(Sec("3. Corrección manual", false,
                Lbl("Elegí un diente en la lista y pintá sobre la malla (clic y arrastre; girá la vista con el botón derecho):"),
                Row(Tag("Radio del pincel (mm):"), brushRadius),
                Btn("Pincel: agregar al diente elegido", () => SetMode(Mode.BrushTooth)),
                Btn("Pincel: pasar a encía", () => SetMode(Mode.BrushGum)),
                Btn("Dividir un diente: clic en una parte y luego en la otra", () => SetMode(Mode.SplitA)),
                Btn("Fusionar el diente elegido con otro...", MergeSelected),
                Lbl("Margen gingival: dibujá una curva CERRADA alrededor del cuello del diente elegido (se pega al surco)."),
                Btn("Dibujar el margen del diente elegido", () => SetMode(Mode.Margin)),
                Row(Btn("Aplicar el margen", ApplyMargin, true), Btn("Borrar curva", () => { curve.Clear(); Marks(); })),
                Btn("Limpiar bordes e islas", () => { if (labels == null) return; Push("Limpiar"); labels = SegmentCleanup.Clean(mesh, labels); AfterChange("Bordes suavizados. Ctrl+Z deshace."); }),
                Lbl("Atajos: Ctrl+Z / Ctrl+Y, [ y ] cambian el pincel, B pincel de diente, G encía, Esc termina."),
                Btn("Terminar el modo actual", () => SetMode(Mode.None))));

            toothList.Height = 220; toothList.SelectionChanged += (s, e) => { if (listBusy) return; var it = toothList.SelectedItem as ListBoxItem; activeLabel = it == null ? -1 : (int)it.Tag; Rebuild(false); };
            closeBase = new CheckBox { Content = "Cerrar la base de cada diente al exportar", IsChecked = true, Foreground = txtBrush, Margin = new Thickness(0, 4, 0, 2) };
            showBone = new CheckBox { Content = "Mostrar el hueso del CBCT de referencia", IsChecked = true, Foreground = txtBrush, Margin = new Thickness(0, 4, 0, 2) };
            showBone.Checked += (s, e) => Rebuild(false); showBone.Unchecked += (s, e) => Rebuild(false);
            leftPanel.Children.Add(Sec("4. Dientes, medidas y numeración", true,
                toothList,
                Row(Btn("Asignar FDI...", AssignFdi), Btn("Numerar automático", AutoFdi), Btn("Línea media...", SetMidline)),
                Lbl("La numeración automática detecta ausencias por los huecos entre dientes y parte la arcada por la mitad (o por la línea media que indiques): revisala."),
                closeBase, showBone));
        }

        // =====================================================================
        //  Malla, vista y estado
        // =====================================================================
        /// <summary>Atajos para corregir sin ir al panel.</summary>
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.OriginalSource is TextBox || labels == null) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (ctrl && (e.Key == Key.Z || e.Key == Key.Y))
            {
                int[] p; string n;
                if (e.Key == Key.Z ? hist.TryUndo(labels, out p, out n) : hist.TryRedo(labels, out p, out n)) { labels = p; AfterChange(e.Key == Key.Z ? "Deshecho." : "Rehecho."); }
            }
            else if (ctrl) return;
            else if (e.Key == Key.OemOpenBrackets || e.Key == Key.OemCloseBrackets)
            {
                double r = Math.Max(0.2, Math.Min(8, Num(brushRadius, 1.5) + (e.Key == Key.OemCloseBrackets ? 0.25 : -0.25)));
                brushRadius.Text = r.ToString("0.00"); Say("Pincel: " + brushRadius.Text + " mm");
            }
            else if (e.Key == Key.B) SetMode(Mode.BrushTooth);
            else if (e.Key == Key.G) SetMode(Mode.BrushGum);
            else if (e.Key == Key.Escape) SetMode(Mode.None);
            else return;
            e.Handled = true;
        }

        void Say(string m) { msgText.Text = m; }

        void UpdateButtons()
        {
            undoBtn.IsEnabled = hist.CanUndo; redoBtn.IsEnabled = hist.CanRedo;
            saveBtn.IsEnabled = canSave && mesh != null && labels != null && teeth.Count > 0 && onSave != null;
            segBtn.IsEnabled = mesh != null && !busy;
        }

        NVec Occlusal()
        {
            int a = Math.Max(0, occAxis.SelectedIndex);
            return a == 0 ? NVec.UnitZ : a == 1 ? -NVec.UnitZ : a == 2 ? NVec.UnitY : a == 3 ? -NVec.UnitY : a == 4 ? NVec.UnitX : -NVec.UnitX;
        }
        NVec Anterior()
        {
            int a = Math.Max(0, antAxis.SelectedIndex);
            return a == 0 ? NVec.UnitY : a == 1 ? -NVec.UnitY : a == 2 ? NVec.UnitX : -NVec.UnitX;
        }
        bool Upper() { return archKind.SelectedIndex != 1; }

        OcclusalFrame Frame()
        {
            var occ = Occlusal();
            var up = Upper() ? -occ : occ;       // de la mandíbula hacia el maxilar
            return new OcclusalFrame { Up = up, Anterior = Anterior(), Center = NVec.Zero };
        }

        async void SetMesh(TriMesh m, TriMesh exp, string name, SegmentationData initial)
        {
            try
            {
                busy = true; Mouse.OverrideCursor = Cursors.Wait; Say("Preparando la malla (curvatura)...");
                mesh = m; exportMesh = exp;
                var g = await Task.Run(() => new MeshGraph(m));
                var k = await Task.Run(() => ToothSegmentation.MeanCurvature(g, 2));
                graph = g; curv = k; loc = new VertexLocator(m);
                teeth.Clear(); seedVerts.Clear(); gumSeeds.Clear(); curve.Clear(); hist.Clear(); metrics.Clear();
                labels = new int[m.V.Count]; nextLabel = 1; activeLabel = -1;
                if (initial != null)
                {
                    if (initial.VertexLabels != null && initial.VertexLabels.Length == m.V.Count)
                    {
                        labels = (int[])initial.VertexLabels.Clone();
                        foreach (var t in initial.Teeth) { teeth.Add(new ToothInfo { Label = t.Label, Fdi = t.Fdi }); nextLabel = Math.Max(nextLabel, t.Label + 1); }
                    }
                    archKind.SelectedIndex = initial.Upper ? 0 : 1;
                    var o = initial.Occlusal; occAxis.SelectedIndex = o.Z > 0.5f ? 0 : o.Z < -0.5f ? 1 : o.Y > 0.5f ? 2 : o.Y < -0.5f ? 3 : o.X > 0.5f ? 4 : 5;
                    var a = initial.Anterior; antAxis.SelectedIndex = a.Y > 0.5f ? 0 : a.Y < -0.5f ? 1 : a.X > 0.5f ? 2 : 3;
                }
                busy = false;
                Title = "Segmentación de dientes — " + name;
                AfterChange(teeth.Count > 0 && labels.Any(x => x != 0) ? "Segmentación cargada." : "Malla lista: " + m.V.Count.ToString("N0") + " vértices. Indicá la orientación y marcá un punto en cada diente.", true);
            }
            catch (Exception ex) { busy = false; ErrorLog.Add(ex, "Segmentación: preparar"); Say("No se pudo preparar la malla: " + ex.Message); }
            finally { busy = false; Mouse.OverrideCursor = null; UpdateButtons(); }
        }

        async void OpenFile()
        {
            var dlg = new OpenFileDialog { Filter = "Modelos 3D (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj|Todos|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                Mouse.OverrideCursor = Cursors.Wait; Say("Leyendo el archivo...");
                string p = dlg.FileName;
                var m = await Task.Run(() => ScanReader.Read(p));
                canSave = false; boneRef = null;
                SetMesh(m, m, Path.GetFileName(p), null);
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Segmentación: abrir"); Say("No se pudo leer el archivo: " + ex.Message); MessageBox.Show(this, ex.Message, "No se pudo leer el archivo", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { Mouse.OverrideCursor = null; }
        }

        static Color Shade(Color c, double f) { return Color.FromRgb((byte)Math.Min(255, c.R * f), (byte)Math.Min(255, c.G * f), (byte)Math.Min(255, c.B * f)); }

        Color LabelColor(int label)
        {
            if (label == 0) return Color.FromRgb(236, 170, 170);
            var c = Palette[(label - 1) % Palette.Length];
            return label == activeLabel ? Shade(c, 1.25) : c;
        }

        void Rebuild(bool zoom)
        {
            if (mesh == null || labels == null) { meshVisual.Content = null; boneVisual.Content = null; return; }
            var tl = ToothSegmentation.ToTriangleLabels(mesh, labels);
            var group = new Model3DGroup();
            var byLabel = new Dictionary<int, List<int>>();
            for (int t = 0; t < tl.Length; t++) { List<int> l; if (!byLabel.TryGetValue(tl[t], out l)) { l = new List<int>(); byLabel[tl[t]] = l; } l.Add(t); }
            foreach (var kv in byLabel)
            {
                var g = new MeshGeometry3D(); var pts = new Point3DCollection(); var idx = new Int32Collection(); var remap = new Dictionary<int, int>();
                foreach (int t in kv.Value)
                    for (int e = 0; e < 3; e++)
                    {
                        int v = mesh.T[t * 3 + e]; int id;
                        if (!remap.TryGetValue(v, out id)) { id = pts.Count; remap[v] = id; pts.Add(new Point3D(mesh.V[v].X, mesh.V[v].Y, mesh.V[v].Z)); }
                        idx.Add(id);
                    }
                g.Positions = pts; g.TriangleIndices = idx;
                var mat = new DiffuseMaterial(new SolidColorBrush(LabelColor(kv.Key)));
                group.Children.Add(new GeometryModel3D(g, mat) { BackMaterial = mat });
            }
            meshVisual.Content = group;
            if (boneRef != null && showBone.IsChecked == true)
            {
                var bg = new MeshGeometry3D(); var bp = new Point3DCollection();
                foreach (var v in boneRef.V) bp.Add(new Point3D(v.X, v.Y, v.Z));
                bg.Positions = bp; bg.TriangleIndices = new Int32Collection(boneRef.T);
                var bm = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(120, 235, 225, 200)));
                boneVisual.Content = new GeometryModel3D(bg, bm) { BackMaterial = bm };
            }
            else boneVisual.Content = null;
            if (zoom) view.ZoomExtents();
            Marks();
        }

        void Marks()
        {
            markVisual.Children.Clear();
            if (mesh == null) return;
            NVec mn, mx; MeshOps.Bounds(mesh, out mn, out mx);
            double r = Math.Max(0.15, (mx - mn).Length() * 0.005);
            foreach (var kv in seedVerts)
            {
                var v = mesh.V[kv.Value[0]];
                markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(v.X, v.Y, v.Z), Radius = r * 1.3, Fill = Brushes.LimeGreen });
            }
            foreach (int gsd in gumSeeds) { var v = mesh.V[gsd]; markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(v.X, v.Y, v.Z), Radius = r, Fill = Brushes.DeepSkyBlue }); }
            foreach (var p in curve) markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(p.X, p.Y, p.Z), Radius = r, Fill = Brushes.Orange });
            if (curve.Count >= 2)
            {
                var pts = new Point3DCollection();
                for (int i = 0; i < curve.Count; i++)
                {
                    var a = curve[i]; var b = curve[(i + 1) % curve.Count];
                    if (i + 1 == curve.Count && curve.Count < 3) break;
                    pts.Add(new Point3D(a.X, a.Y, a.Z)); pts.Add(new Point3D(b.X, b.Y, b.Z));
                }
                markVisual.Children.Add(new LinesVisual3D { Points = pts, Color = Colors.Orange, Thickness = 2 });
            }
        }

        string ToothName(ToothInfo t) { return t.Fdi > 0 ? "FDI " + t.Fdi : "Diente " + t.Label; }

        void RefreshList()
        {
            listBusy = true;
            toothList.Items.Clear();
            ListBoxItem sel = null;
            foreach (var t in teeth.OrderBy(x => x.Fdi == 0 ? 1000 + x.Label : x.Fdi))
            {
                ToothMetrics m; metrics.TryGetValue(t.Label, out m);
                string text = ToothName(t) + (m != null && m.Vertices > 3 ? "  ·  MD " + m.MdWidth.ToString("0.0") + " × VL " + m.VlWidth.ToString("0.0") + " × alt. " + m.Height.ToString("0.0") + " mm" : "  ·  (solo semilla)");
                var it = new ListBoxItem { Content = text, Tag = t.Label, Foreground = new SolidColorBrush(Shade(Palette[(t.Label - 1) % Palette.Length], 1.0)) };
                toothList.Items.Add(it);
                if (t.Label == activeLabel) sel = it;
            }
            if (sel != null) toothList.SelectedItem = sel;
            listBusy = false;
        }

        void RecomputeMetrics()
        {
            metrics.Clear();
            if (graph == null || labels == null) return;
            NVec c = NVec.Zero; int n = 0;
            foreach (var kv in seedVerts) { c += mesh.V[kv.Value[0]]; n++; }
            if (n == 0) { NVec mn, mx; MeshOps.Bounds(mesh, out mn, out mx); c = (mn + mx) / 2; } else c /= n;
            foreach (var t in teeth) metrics[t.Label] = ToothSegmentation.Measure(graph, labels, t.Label, Occlusal(), c);
        }

        void AfterChange(string msg, bool zoom = false)
        {
            teeth.RemoveAll(t => !labels.Contains(t.Label) && !seedVerts.ContainsKey(t.Label));
            RecomputeMetrics();
            RefreshList();
            Rebuild(zoom);
            UpdateButtons();
            int tc = labels.Count(x => x > 0);
            infoText.Text = mesh == null ? "" : teeth.Count + " diente(s) · " + (tc * 100.0 / Math.Max(1, labels.Length)).ToString("0") + " % de la superficie en dientes · " + mesh.V.Count.ToString("N0") + " vértices" + (boneRef != null ? " · con hueso de referencia" : "");
            Say(msg);
        }

        void Push(string name) { hist.Push(name, labels); labels = (int[])labels.Clone(); }

        // =====================================================================
        //  Modos y clics
        // =====================================================================
        void SetMode(Mode m)
        {
            mode = m; splitA = -1; painting = false;
            view.Cursor = m == Mode.None ? Cursors.Arrow : Cursors.Cross;
            switch (m)
            {
                case Mode.ToothSeed: Say("Un clic sobre la corona de cada diente (cara oclusal o incisal)."); break;
                case Mode.GumSeed: Say("Clic en la encía (opcional): ayuda cuando la detección automática no alcanza."); break;
                case Mode.BrushTooth: if (activeLabel <= 0) { Say("Elegí primero un diente en la lista."); mode = Mode.None; view.Cursor = Cursors.Arrow; } else Say("Pintá con clic y arrastre para agregar al diente elegido."); break;
                case Mode.BrushGum: Say("Pintá con clic y arrastre lo que tiene que pasar a encía."); break;
                case Mode.SplitA: if (activeLabel <= 0) { Say("Elegí primero el diente que querés dividir."); mode = Mode.None; view.Cursor = Cursors.Arrow; } else Say("Dividir: clic en una parte del diente (A), después en la otra (B)."); break;
                case Mode.Margin: if (activeLabel <= 0) { Say("Elegí primero un diente en la lista."); mode = Mode.None; view.Cursor = Cursors.Arrow; } else Say("Clic alrededor del cuello del diente (curva cerrada, 6 puntos o más) y después \"Aplicar el margen\"."); break;
                default: Say("Modo terminado."); break;
            }
        }

        int HitVertex(MouseEventArgs e)
        {
            Point3D p; Vector3D n; DependencyObject o;
            if (!view.Viewport.FindNearest(e.GetPosition(view), out p, out n, out o)) return -1;
            if (o != meshVisual) return -1;
            return loc.Nearest(new NVec((float)p.X, (float)p.Y, (float)p.Z));
        }

        void ViewDown(object sender, MouseButtonEventArgs e)
        {
            if (mode == Mode.None || mesh == null || labels == null || busy) return;
            int v = HitVertex(e);
            if (v < 0) return;
            e.Handled = true;
            switch (mode)
            {
                case Mode.ToothSeed:
                {
                    int label = nextLabel++;
                    seedVerts[label] = ToothSegmentation.BrushVertices(graph, v, 0.8).ToArray();
                    teeth.Add(new ToothInfo { Label = label, Fdi = 0 });
                    activeLabel = label;
                    RefreshList(); Marks(); UpdateButtons();
                    Say("Diente " + teeth.Count + " marcado. Seguí con el resto y después tocá \"Segmentar\".");
                    break;
                }
                case Mode.GumSeed: gumSeeds.Add(v); Marks(); Say("Semillas de encía: " + gumSeeds.Count + "."); break;
                case Mode.BrushTooth: case Mode.BrushGum:
                    Push(mode == Mode.BrushTooth ? "Pincel (diente)" : "Pincel (encía)");
                    painting = true; Paint(v); view.CaptureMouse(); break;
                case Mode.SplitA:
                    if (labels[v] != activeLabel) { Say("Ese punto no está en el diente elegido."); break; }
                    splitA = v; mode = Mode.SplitB; Say("Ahora un clic en la otra parte del diente (B)."); break;
                case Mode.SplitB:
                    if (labels[v] != activeLabel) { Say("Ese punto no está en el diente elegido."); break; }
                    DoSplit(splitA, v); mode = Mode.SplitA; break;
                case Mode.Margin:
                    curve.Add(mesh.V[v]); Marks(); Say("Puntos del margen: " + curve.Count + (curve.Count < 6 ? " (recomendado 6 o más; se cierra solo)." : ". \"Aplicar el margen\" cuando termines.")); break;
            }
        }

        void ViewMove(object sender, MouseEventArgs e)
        {
            if (!painting || e.LeftButton != MouseButtonState.Pressed) return;
            int v = HitVertex(e);
            if (v >= 0) Paint(v);
        }

        void ViewUp(object sender, MouseButtonEventArgs e)
        {
            if (!painting) return;
            painting = false; view.ReleaseMouseCapture();
            AfterChange("Pincel aplicado.");
        }

        void Paint(int v)
        {
            double r = Math.Max(0.2, Num(brushRadius, 1.5));
            if (mode == Mode.BrushTooth) ToothSegmentation.Brush(graph, labels, v, r, activeLabel, new[] { 0 });
            else ToothSegmentation.Brush(graph, labels, v, r, 0, activeLabel > 0 ? new[] { activeLabel } : null);
        }

        // =====================================================================
        //  Acciones
        // =====================================================================
        SegParams Params() { return new SegParams { Concavity = Math.Max(1, Num(concavity, 25)) }; }

        /// <summary>Propone los puntos de los dientes; después se corrigen a mano y se segmenta.</summary>
        void AutoMark()
        {
            if (mesh == null || graph == null) return;
            if (seedVerts.Count > 0) { Say("Ya hay dientes marcados: la marcación automática es para empezar de cero."); return; }
            var found = AutoSeeds.Find(mesh, Occlusal());
            foreach (int v in found)
            {
                int label = nextLabel++;
                seedVerts[label] = ToothSegmentation.BrushVertices(graph, v, 0.8).ToArray();
                teeth.Add(new ToothInfo { Label = label, Fdi = 0 });
                activeLabel = label;
            }
            AfterChange(found.Count + " dientes propuestos. Tocá Segmentar y revisá: fusioná los duplicados y agregá los que falten.");
        }

        async void Segment()
        {
            if (mesh == null) return;
            if (seedVerts.Count == 0) { Say("Marcá primero un punto en cada diente."); return; }
            var seeds = teeth.Where(t => seedVerts.ContainsKey(t.Label)).OrderBy(t => t.Label).ToList();
            var arr = seeds.Select(t => seedVerts[t.Label]).ToList();
            var gum = new List<int>(gumSeeds);
            if (autoGum.IsChecked == true) gum.AddRange(ToothSegmentation.AutoGumSeeds(graph, Occlusal(), Math.Max(0, Math.Min(0.4, Num(gumFraction, 6) / 100.0))));
            var p = Params(); var g = graph; var c = curv;
            try
            {
                busy = true; UpdateButtons(); Mouse.OverrideCursor = Cursors.Wait; Say("Segmentando...");
                var res = await Task.Run(() => ToothSegmentation.Segment(g, c, arr, gum, p));
                if (labels != null && labels.Any(x => x != 0)) Push("Segmentar"); else hist.Push("Segmentar", labels);
                // las etiquetas internas de Segment son 1..N por orden: se traducen a las de cada diente
                var map = new Dictionary<int, int>(); for (int i = 0; i < seeds.Count; i++) map[i + 1] = seeds[i].Label;
                var fin = new int[res.Length];
                for (int i = 0; i < res.Length; i++) { int m; fin[i] = res[i] == 0 ? 0 : (map.TryGetValue(res[i], out m) ? m : 0); }
                int cleaned = 0;
                if (cleanAfter.IsChecked == true) cleaned = await Task.Run(() => ToothSegmentation.CleanLabels(g, fin, 60, 2));
                labels = fin;
                busy = false;
                AfterChange((cleaned > 0 ? "Limpieza: " + cleaned.ToString("N0") + " vértices corregidos. " : "") + "Segmentación lista. Revisá y corregí con el pincel, dividir, fusionar o el margen. Si un borde no sigue el surco, subí el peso de las concavidades.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Segmentación"); Say("No se pudo segmentar: " + ex.Message); }
            finally { busy = false; Mouse.OverrideCursor = null; UpdateButtons(); }
        }

        async void SuggestSeedsUi()
        {
            if (mesh == null) { Say("Primero abrí un escaneo."); return; }
            if (labels != null && labels.Any(x => x != 0) && MessageBox.Show(this, "Ya hay una segmentación. Las semillas nuevas la reemplazan al tocar \"Segmentar\". ¿Seguir?", "Sugerir semillas", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var g = graph; var c = curv; var occ = Occlusal();
            var sd = new SeedParams { MergeDepth = Math.Max(0.1, Num(mergeDepth, 1.5)) };
            var sp = Params();
            try
            {
                busy = true; UpdateButtons(); Mouse.OverrideCursor = Cursors.Wait; Say("Buscando los dientes...");
                var found = await Task.Run(() => ToothSegmentation.SuggestSeeds(g, c, occ, sd, sp));
                teeth.Clear(); seedVerts.Clear(); nextLabel = 1; activeLabel = -1;
                foreach (var seeds in found.OrderBy(x => NVec.Dot(mesh.V[x[0]], Right())))
                {
                    int label = nextLabel++;
                    seedVerts[label] = seeds; teeth.Add(new ToothInfo { Label = label, Fdi = 0 });
                }
                busy = false;
                RefreshList(); Marks(); UpdateButtons();
                Say(found.Count + " semilla(s) sugerida(s) (marcadas en verde). Revisalas: si hay un diente partido o dos pegados, ajustá \"Fusión de cúspides\" y volvé a sugerir, o corregí a mano. Después tocá \"Segmentar\".");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Sugerir semillas"); Say("No se pudieron sugerir las semillas: " + ex.Message); }
            finally { busy = false; Mouse.OverrideCursor = null; UpdateButtons(); }
        }

        NVec Right() { return NVec.Normalize(NVec.Cross(Anterior(), Upper() ? -Occlusal() : Occlusal())); }

        void RemoveLastSeed()
        {
            if (mode == Mode.Margin && curve.Count > 0) { curve.RemoveAt(curve.Count - 1); Marks(); return; }
            if (gumSeeds.Count > 0 && mode == Mode.GumSeed) { gumSeeds.RemoveAt(gumSeeds.Count - 1); Marks(); return; }
            if (seedVerts.Count == 0) return;
            int last = seedVerts.Keys.Max();
            seedVerts.Remove(last);
            if (!labels.Contains(last)) teeth.RemoveAll(t => t.Label == last);
            if (activeLabel == last) activeLabel = -1;
            RefreshList(); Marks(); UpdateButtons();
        }

        void DoSplit(int a, int b)
        {
            int label = activeLabel;
            Push("Dividir diente");
            int nl = nextLabel++;
            int moved = ToothSegmentation.Split(graph, curv, labels, label, ToothSegmentation.BrushVertices(graph, a, 0.8), ToothSegmentation.BrushVertices(graph, b, 0.8), nl, Params());
            if (moved == 0) { labels = hist.TryUndo(labels, out var prev, out var _n) ? prev : labels; Say("No se pudo dividir: los dos puntos tienen que estar en partes distintas del diente."); return; }
            teeth.Add(new ToothInfo { Label = nl, Fdi = 0 });
            activeLabel = nl;
            AfterChange("Diente dividido en dos (" + moved.ToString("N0") + " vértices pasaron al nuevo diente).");
        }

        void MergeSelected()
        {
            if (activeLabel <= 0 || teeth.Count < 2) { Say("Elegí un diente en la lista (y tiene que haber otro para fusionar)."); return; }
            var others = teeth.Where(t => t.Label != activeLabel).OrderBy(t => t.Label).ToList();
            var fields = new List<FormField> { new FormField { Label = "Fusionar \"" + ToothName(teeth.First(t => t.Label == activeLabel)) + "\" dentro de:", Options = others.Select(ToothName).ToArray(), Text = ToothName(others[0]) } };
            string[] v;
            if (FormDialog.Ask(this, "Fusionar dientes", "El diente elegido desaparece y su superficie pasa al otro.", fields, out v, "Fusionar") != 1) return;
            int idx; if (!int.TryParse(v[0], out idx) || idx < 0 || idx >= others.Count) return;
            Push("Fusionar");
            int into = others[idx].Label, from = activeLabel;
            ToothSegmentation.Merge(labels, from, into);
            teeth.RemoveAll(t => t.Label == from); seedVerts.Remove(from);
            activeLabel = into;
            AfterChange("Dientes fusionados.");
        }

        void ApplyMargin()
        {
            if (activeLabel <= 0) { Say("Elegí un diente en la lista."); return; }
            if (curve.Count < 3) { Say("Dibujá la curva del margen (al menos 3 puntos)."); return; }
            int anchor = -1; float best = float.MinValue; var occ = Occlusal();
            for (int i = 0; i < labels.Length; i++) if (labels[i] == activeLabel) { float h = NVec.Dot(mesh.V[i], occ); if (h > best) { best = h; anchor = i; } }
            if (anchor < 0) { Say("Ese diente todavía no está segmentado: tocá \"Segmentar\" primero."); return; }
            var copy = (int[])labels.Clone(); string msg;
            if (!ToothSegmentation.SetMargin(graph, curv, loc, copy, curve, activeLabel, anchor, out msg)) { Say(msg); return; }
            hist.Push("Margen gingival", labels);
            labels = copy; curve.Clear();
            AfterChange("Margen gingival aplicado.");
        }

        static readonly int[] FdiAll = Enumerable.Range(1, 4).SelectMany(q => Enumerable.Range(1, 8).Select(n => q * 10 + n)).ToArray();

        void AssignFdi()
        {
            if (activeLabel <= 0) { Say("Elegí un diente en la lista."); return; }
            var t = teeth.First(x => x.Label == activeLabel);
            var opts = new[] { "(sin número)" }.Concat(FdiAll.Select(n => n.ToString())).ToArray();
            var fields = new List<FormField> { new FormField { Label = "Número FDI del diente elegido", Options = opts, Text = t.Fdi > 0 ? t.Fdi.ToString() : opts[0] } };
            string[] v;
            if (FormDialog.Ask(this, "Numeración FDI", "11–18 superior derecho, 21–28 superior izquierdo, 31–38 inferior izquierdo, 41–48 inferior derecho.", fields, out v, "Asignar") != 1) return;
            int idx; if (!int.TryParse(v[0], out idx)) return;
            t.Fdi = idx <= 0 ? 0 : FdiAll[idx - 1];
            RefreshList(); Say(ToothName(t) + " asignado.");
        }

        void AutoFdi()
        {
            var segmented = teeth.Where(t => metrics.ContainsKey(t.Label) && metrics[t.Label].Vertices > 3).ToList();
            if (segmented.Count < 2) { Say("Segmentá primero los dientes."); return; }
            var list = segmented.Select(t => new ToothSegmentation.FdiTooth { Label = t.Label, Center = metrics[t.Label].Center, Width = metrics[t.Label].MdWidth }).ToList();
            List<string> notes;
            var fdi = ToothSegmentation.SuggestFdi(list, Frame(), Upper(), rightCountSetting, out notes);
            foreach (var t in segmented) { int f; t.Fdi = fdi.TryGetValue(t.Label, out f) ? f : 0; }
            RefreshList();
            Say("Numeración sugerida para " + segmented.Count + " dientes (de la derecha a la izquierda del paciente). " + string.Join(" ", notes) + " Revisala.");
        }

        void SetMidline()
        {
            var fields = new List<FormField> { new FormField { Label = "Cantidad de dientes en el lado DERECHO del paciente (0 = automático: la mitad)", Text = rightCountSetting.ToString(CultureInfo.InvariantCulture),
                Hint = "Es la forma de indicar dónde está la línea media. Después tocá \"Numerar automático\"." } };
            string[] v;
            if (FormDialog.Ask(this, "Línea media", "Dónde se parte la arcada entre derecha e izquierda.", fields, out v, "Guardar") != 1) return;
            rightCountSetting = (int)Math.Max(0, FormDialog.Num(v[0], 0));
            Say(rightCountSetting == 0 ? "Línea media automática." : "Línea media: " + rightCountSetting + " diente(s) a la derecha del paciente.");
        }

        async void ExportTeeth()
        {
            if (mesh == null || labels == null || teeth.Count == 0) { Say("Segmentá los dientes primero."); return; }
            var dlg = new OpenFolderDialog { Title = "Carpeta donde guardar los dientes (STL)" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                Mouse.OverrideCursor = Cursors.Wait; Say("Exportando...");
                string dir = dlg.FolderName; bool close = closeBase.IsChecked == true;
                var occ = Occlusal(); var vl = (int[])labels.Clone(); var em = exportMesh; var tl = teeth.ToList();
                int n = await Task.Run(() =>
                {
                    int c = 0;
                    foreach (var t in tl)
                    {
                        if (!vl.Contains(t.Label)) continue;
                        var m = ToothSegmentation.ToothMesh(em, vl, t.Label, close, occ);
                        if (m.T.Count == 0) continue;
                        string name = t.Fdi > 0 ? "diente-" + t.Fdi : "diente-" + t.Label.ToString("00");
                        MeshTools.WriteStl(Path.Combine(dir, name + ".stl"), m, name); c++;
                    }
                    var gum = ToothSegmentation.ToothMesh(em, vl, 0, false, occ);
                    if (gum.T.Count > 0) MeshTools.WriteStl(Path.Combine(dir, "encia.stl"), gum, "encia");
                    return c;
                });
                Say(n + " diente(s) y la encía exportados en " + dir + (close ? " (con base cerrada)." : "."));
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Segmentación: exportar"); Say("No se pudo exportar: " + ex.Message); }
            finally { Mouse.OverrideCursor = null; }
        }

        void SaveToProject()
        {
            if (!canSave || onSave == null || labels == null) return;
            onSave(new SegmentationData
            {
                MeshId = "scan", VertexLabels = (int[])labels.Clone(), Teeth = teeth.Select(t => new ToothInfo { Label = t.Label, Fdi = t.Fdi }).ToList(),
                Upper = Upper(), Occlusal = Occlusal(), Anterior = Anterior()
            });
            Say("Segmentación guardada en el proyecto (se incluye al guardar el .bsproj).");
        }
    }
}
