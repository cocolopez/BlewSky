using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using Microsoft.Win32;

namespace ImplantPlan
{
    /// <summary>Una malla que se puede elegir en la ventana de edición.</summary>
    public sealed class MeshEditSource
    {
        public string Name = "";
        public TriMesh Mesh;
        /// <summary>Si no es null, el botón "Reemplazar el original" deja la malla editada en su lugar.</summary>
        public Action<TriMesh> Replace;
    }

    /// <summary>
    /// Ventana "Editar malla" (construida en código): reparar, suavizar, recortar, cerrar base, quitar zonas, reducir, vaciar,
    /// unir y exportar STL, con deshacer / rehacer. Los algoritmos están en Core/ (MeshOps).
    /// </summary>
    public sealed class MeshEditWindow : Window
    {
        enum Pick { None, Curve, Region }

        readonly List<MeshEditSource> sources;
        readonly Action<string, TriMesh> addAsModel;
        readonly MeshHistory history = new MeshHistory();
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D meshVisual = new ModelVisual3D();
        readonly ModelVisual3D markVisual = new ModelVisual3D();
        readonly ComboBox sourceCombo = new ComboBox();
        readonly TextBlock infoText = new TextBlock();
        readonly TextBlock msgText = new TextBlock();
        readonly StackPanel leftPanel = new StackPanel();
        readonly List<Vector3> curve = new List<Vector3>();
        Pick pick = Pick.None;
        bool loadingSource;

        Button undoBtn, redoBtn, replaceBtn, addBtn, exportBtn, curveBtn, regionBtn;
        TextBox holeMax, minPct, smoothIt, smoothStrength, planePos, baseExtra, regionRadius, reduceTarget;
        TextBox hollowWall, hollowVoxel, hollowDrains, hollowDrainDia, hollowCell, hollowStrut, unionVoxel;
        ComboBox smoothKind, planeAxis, planeSide, baseDir, hollowDir, infillKind, unionOther, unionOp;
        CheckBox planeCap;
        TextBlock boundsHint;

        Brush bgBrush, txtBrush, dimBrush, accentBrush;

        public MeshEditWindow(List<MeshEditSource> sources, Action<string, TriMesh> addAsModel, int selectIndex)
        {
            this.sources = sources ?? new List<MeshEditSource>();
            this.addAsModel = addAsModel;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Blewsky;component/Theme.xaml") }); }
            catch (Exception ex) { ErrorLog.Add(ex, "Editar malla: tema"); }
            bgBrush = Res("Bg", new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B)));
            txtBrush = Res("Txt", new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA)));
            dimBrush = Res("TxtDim", new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3)));
            accentBrush = Res("Accent", new SolidColorBrush(Color.FromRgb(0x2E, 0x8F, 0xF0)));

            Title = "Editar malla";
            Width = 1180; Height = 760; MinWidth = 900; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = bgBrush; Foreground = txtBrush;

            var root = new DockPanel();
            root.Children.Add(BuildTopBar());
            var status = new Border { BorderBrush = dimBrush, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
            DockPanel.SetDock(status, Dock.Bottom);
            var st = new StackPanel();
            infoText.FontWeight = FontWeights.SemiBold; infoText.TextWrapping = TextWrapping.Wrap;
            msgText.Foreground = dimBrush; msgText.TextWrapping = TextWrapping.Wrap;
            st.Children.Add(infoText); st.Children.Add(msgText);
            status.Child = st;
            root.Children.Add(status);

            var scroll = new ScrollViewer { Width = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = leftPanel, Padding = new Thickness(6) };
            DockPanel.SetDock(scroll, Dock.Left);
            BuildSections();
            root.Children.Add(scroll);

            view.ModelUpDirection = new Vector3D(0, 0, 1);
            view.Background = new SolidColorBrush(Color.FromRgb(0x08, 0x11, 0x1F));
            view.ShowCoordinateSystem = true; view.ShowViewCube = true;
            view.Children.Add(new DefaultLights());
            view.Children.Add(meshVisual);
            view.Children.Add(markVisual);
            view.MouseLeftButtonDown += ViewDown;
            root.Children.Add(view);
            Content = root;

            foreach (var s in this.sources) sourceCombo.Items.Add(s.Name);
            sourceCombo.SelectionChanged += (s, e) => LoadSelectedSource();
            if (this.sources.Count > 0) sourceCombo.SelectedIndex = Math.Max(0, Math.Min(selectIndex, this.sources.Count - 1));
            else { Refresh(false); Say("Elegí un archivo con \"Abrir archivo...\" para empezar."); }
        }

        Brush Res(string key, Brush fallback) { return TryFindResource(key) as Brush ?? fallback; }

        // =====================================================================
        //  Armado de la interfaz
        // =====================================================================
        UIElement BuildTopBar()
        {
            var bar = new WrapPanel { Margin = new Thickness(8, 6, 8, 6) };
            DockPanel.SetDock(bar, Dock.Top);
            bar.Children.Add(new TextBlock { Text = "Modelo:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            sourceCombo.Width = 260; sourceCombo.Margin = new Thickness(0, 0, 8, 0);
            bar.Children.Add(sourceCombo);
            bar.Children.Add(Btn("Abrir archivo...", OpenFile, false, new Thickness(0, 0, 12, 0)));
            undoBtn = Btn("↶ Deshacer", () => { if (history.Undo()) { Refresh(false); Say("Deshecho."); } }, false, new Thickness(0, 0, 4, 0));
            redoBtn = Btn("↷ Rehacer", () => { if (history.Redo()) { Refresh(false); Say("Rehecho."); } }, false, new Thickness(0, 0, 12, 0));
            bar.Children.Add(undoBtn); bar.Children.Add(redoBtn);
            exportBtn = Btn("Exportar STL...", ExportStl, false, new Thickness(0, 0, 4, 0));
            addBtn = Btn("Agregar al proyecto", AddToProject, true, new Thickness(0, 0, 4, 0));
            replaceBtn = Btn("Reemplazar el original", ReplaceOriginal, false, new Thickness(0, 0, 4, 0));
            bar.Children.Add(exportBtn); bar.Children.Add(addBtn); bar.Children.Add(replaceBtn);
            return bar;
        }

        Button Btn(string text, Action click, bool accent = false, Thickness? margin = null)
        {
            var b = new Button { Content = text, Margin = margin ?? new Thickness(0, 6, 6, 0), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (s, e) => click();
            if (accent) { var st = TryFindResource("AccentBtn") as Style; if (st != null) b.Style = st; }
            return b;
        }

        TextBlock Lbl(string t) { return new TextBlock { Text = t, Margin = new Thickness(0, 6, 0, 2), TextWrapping = TextWrapping.Wrap, Foreground = dimBrush }; }
        TextBox Box(string v, double w = 64) { return new TextBox { Text = v, Width = w, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center }; }
        ComboBox Combo(params string[] items)
        {
            var c = new ComboBox { Margin = new Thickness(0, 2, 8, 2), MinWidth = 150 };
            foreach (var i in items) c.Items.Add(i);
            c.SelectedIndex = 0;
            return c;
        }
        StackPanel Row(params UIElement[] els)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            foreach (var e in els) p.Children.Add(e);
            return p;
        }
        Expander Sec(string title, bool open, params UIElement[] content)
        {
            var sp = new StackPanel { Margin = new Thickness(8, 4, 4, 10) };
            foreach (var c in content) sp.Children.Add(c);
            return new Expander { Header = title, Content = sp, IsExpanded = open, Foreground = txtBrush, Margin = new Thickness(0, 0, 0, 4) };
        }

        static readonly string[] DirNames = { "Base hacia −Z (abajo)", "Base hacia +Z (arriba)", "Base hacia −Y", "Base hacia +Y", "Base hacia −X", "Base hacia +X" };
        static Vector3 DirOf(int i)
        {
            switch (i)
            {
                case 1: return Vector3.UnitZ;
                case 2: return -Vector3.UnitY;
                case 3: return Vector3.UnitY;
                case 4: return -Vector3.UnitX;
                case 5: return Vector3.UnitX;
                default: return -Vector3.UnitZ;
            }
        }

        void BuildSections()
        {
            // ---- Reparar ----
            holeMax = Box("20"); minPct = Box("2"); smoothIt = Box("10"); smoothStrength = Box("0.5");
            leftPanel.Children.Add(Sec("Reparar", true,
                Lbl("Cerrar agujeros de hasta este perímetro (mm). 0 = todos, incluso la base abierta:"),
                Row(holeMax),
                Btn("Reparar escaneo en un paso", RepairOneStep, true),
                Lbl("Hace: soldar vértices, quitar islas, cerrar agujeros, normales coherentes y suavizado leve."),
                Btn("Cerrar agujeros", () => { double mp = Num(holeMax, 20); Run("Cerrar agujeros", m => MeshOps.FillHoles(m, mp, true, 15)); }),
                Lbl("Quitar partes sueltas menores a este % de la parte más grande:"),
                Row(minPct, Btn("Quitar islas", () => { double p = Num(minPct, 2) / 100.0; RunMsg("Quitar islas", m => { int n; var r = MeshOps.RemoveSmallComponents(m, 50, p, out n); return Tuple.Create(r, n + " parte(s) suelta(s) quitada(s)."); }); }, false, new Thickness(0, 0, 6, 0))),
                Row(Btn("Quedarse con la parte mayor", () => Run("Quedarse con la parte mayor", m => MeshOps.KeepLargestComponent(m)), false, new Thickness(0, 6, 6, 0))),
                Row(Btn("Orientar normales", () => RunMsg("Orientar normales", m => { int n; var r = MeshOps.OrientConsistently(m, out n); return Tuple.Create(r, n + " cara(s) reorientada(s)."); }), false, new Thickness(0, 6, 6, 0)))));

            // ---- Suavizar ----
            smoothKind = Combo("Taubin (conserva el volumen)", "Laplaciano (encoge un poco)");
            leftPanel.Children.Add(Sec("Suavizar", false,
                smoothKind,
                Row(new TextBlock { Text = "Pasadas:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, smoothIt,
                    new TextBlock { Text = "Intensidad (0,1–0,9):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, smoothStrength),
                Btn("Suavizar", () =>
                {
                    int it = (int)Num(smoothIt, 10); float lam = (float)Math.Max(0.05, Math.Min(0.95, Num(smoothStrength, 0.5)));
                    bool taubin = smoothKind.SelectedIndex == 0;
                    Run("Suavizar", m => taubin ? MeshOps.SmoothTaubin(m, it, lam, -lam * 1.06f) : MeshOps.SmoothLaplacian(m, it, lam));
                })));

            // ---- Recortar ----
            planeAxis = Combo("Plano perpendicular a X", "Plano perpendicular a Y", "Plano perpendicular a Z");
            planeAxis.SelectedIndex = 2; planeAxis.SelectionChanged += (s, e) => UpdatePlaneDefault();
            planeSide = Combo("Conservar el lado + (mayor)", "Conservar el lado − (menor)");
            planePos = Box("0", 80); planeCap = new CheckBox { Content = "Tapar el corte", IsChecked = true, Foreground = txtBrush, Margin = new Thickness(0, 4, 0, 2) };
            boundsHint = new TextBlock { Foreground = dimBrush, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) };
            curveBtn = Btn("Dibujar curva sobre el modelo", ToggleCurve);
            leftPanel.Children.Add(Sec("Recortar", false,
                Lbl("Con un plano:"),
                planeAxis, Row(new TextBlock { Text = "Posición (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, planePos), boundsHint,
                planeSide, planeCap,
                Btn("Recortar con el plano", () =>
                {
                    int ax = planeAxis.SelectedIndex; double pos = Num(planePos, 0); bool plus = planeSide.SelectedIndex == 0; bool cap = planeCap.IsChecked == true;
                    var n = ax == 0 ? Vector3.UnitX : ax == 1 ? Vector3.UnitY : Vector3.UnitZ;
                    Run("Recortar con plano", m => MeshOps.ClipPlane(m, n * (float)pos, plus ? n : -n, cap));
                }),
                Lbl("Con una curva dibujada sobre la malla (se proyecta en la dirección en que estás mirando):"),
                curveBtn,
                Row(Btn("Quitar último punto", () => { if (curve.Count > 0) { curve.RemoveAt(curve.Count - 1); UpdateMarks(); } }, false, new Thickness(0, 6, 6, 0)),
                    Btn("Borrar curva", () => { curve.Clear(); UpdateMarks(); }, false, new Thickness(0, 6, 6, 0))),
                Row(Btn("Conservar dentro", () => ClipByCurve(true), true, new Thickness(0, 6, 6, 0)),
                    Btn("Conservar fuera", () => ClipByCurve(false), false, new Thickness(0, 6, 6, 0)))));

            // ---- Cerrar base ----
            baseDir = Combo(DirNames); baseExtra = Box("2");
            leftPanel.Children.Add(Sec("Cerrar base", false,
                baseDir,
                Row(new TextBlock { Text = "Distancia (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, baseExtra),
                Lbl("Positiva: la base queda por debajo del punto más bajo (se extienden las paredes del borde abierto y se tapa). Negativa: el plano corta el modelo y se tapa."),
                Btn("Cerrar base", () => { var d = DirOf(baseDir.SelectedIndex); double ex = Num(baseExtra, 2); Run("Cerrar base", m => MeshOps.CloseBase(m, d, ex)); })));

            // ---- Quitar brackets / attachments ----
            regionRadius = Box("3");
            regionBtn = Btn("Quitar zona: clic en el modelo", ToggleRegion, true);
            leftPanel.Children.Add(Sec("Quitar brackets / attachments", false,
                Lbl("Borra una zona esférica y rellena la superficie de abajo siguiendo el contorno de alrededor. Ideal para escaneos de pacientes con aparatología."),
                Row(new TextBlock { Text = "Radio (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, regionRadius),
                regionBtn,
                Lbl("Con el modo activo, cada clic izquierdo en el modelo borra y rellena. Se puede deshacer.")));

            // ---- Reducir ----
            reduceTarget = Box("50000", 90);
            leftPanel.Children.Add(Sec("Reducir triángulos", false,
                Lbl("Cantidad de triángulos que querés conservar:"),
                Row(reduceTarget),
                Row(Btn("Reducir", () => { int t = (int)Num(reduceTarget, 50000); Run("Reducir triángulos", m => MeshOps.Decimate(m, t)); }, true, new Thickness(0, 6, 6, 0)),
                    Btn("A la mitad", () => Run("Reducir a la mitad", m => MeshOps.Decimate(m, Math.Max(100, m.T.Count / 6))), false, new Thickness(0, 6, 6, 0)))));

            // ---- Vaciar ----
            hollowWall = Box("2"); hollowVoxel = Box("0.3"); hollowDrains = Box("0"); hollowDrainDia = Box("2.5");
            hollowCell = Box("4"); hollowStrut = Box("0.9");
            hollowDir = Combo(DirNames); infillKind = Combo("Sin relleno interno", "Panal (honeycomb)", "Triángulos", "Retícula (lattice)");
            leftPanel.Children.Add(Sec("Vaciar (hollow)", false,
                Lbl("Necesita una malla cerrada (hermética). Si no lo es, primero usá Reparar y Cerrar base."),
                Row(new TextBlock { Text = "Pared (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, hollowWall,
                    new TextBlock { Text = "Vóxel (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, hollowVoxel),
                Row(new TextBlock { Text = "Drenajes:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, hollowDrains,
                    new TextBlock { Text = "Ø (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, hollowDrainDia),
                hollowDir,
                infillKind,
                Row(new TextBlock { Text = "Celda (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, hollowCell,
                    new TextBlock { Text = "Grosor (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, hollowStrut),
                Lbl("Con drenajes o relleno el resultado se vuelve a mallar por vóxeles (pierde detalle más fino que el vóxel). Para relleno, usá un vóxel de 1/3 del grosor o menos."),
                Btn("Vaciar", HollowNow, true)));

            // ---- Unir ----
            unionOther = Combo(); unionOp = Combo("Unión simple (juntar mallas)", "Unión booleana (por vóxeles)", "Restar (A − B)", "Intersección"); unionVoxel = Box("0.25");
            leftPanel.Children.Add(Sec("Unir mallas", false,
                Lbl("Se une la malla que estás editando (A) con otra (B):"),
                unionOther, unionOp,
                Row(new TextBlock { Text = "Vóxel (mm):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }, unionVoxel),
                Lbl("Las booleanas necesitan mallas cerradas y pierden detalle más fino que el vóxel."),
                Row(Btn("Unir con el modelo elegido", () => UnionWith(unionOther.SelectedIndex >= 0 ? OtherSources()[unionOther.SelectedIndex].Mesh : null), true, new Thickness(0, 6, 6, 0))),
                Row(Btn("Unir con un archivo...", UnionWithFile, false, new Thickness(0, 6, 6, 0)))));
        }

        // =====================================================================
        //  Estado y vista
        // =====================================================================
        static double Num(TextBox t, double def)
        {
            double v;
            return double.TryParse((t.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        void Say(string m) { msgText.Text = m; }

        List<MeshEditSource> OtherSources()
        {
            int cur = sourceCombo.SelectedIndex;
            var l = new List<MeshEditSource>();
            for (int i = 0; i < sources.Count; i++) if (i != cur) l.Add(sources[i]);
            return l;
        }

        void RefreshOtherCombo()
        {
            unionOther.Items.Clear();
            foreach (var s in OtherSources()) unionOther.Items.Add(s.Name);
            if (unionOther.Items.Count > 0) unionOther.SelectedIndex = 0;
        }

        void LoadSelectedSource()
        {
            int i = sourceCombo.SelectedIndex;
            if (i < 0 || i >= sources.Count) return;
            loadingSource = true;
            history.Reset(sources[i].Mesh);
            curve.Clear(); pick = Pick.None; UpdatePickButtons();
            RefreshOtherCombo();
            Refresh(true);
            UpdatePlaneDefault();
            reduceTarget.Text = Math.Max(1000, sources[i].Mesh.T.Count / 6).ToString(CultureInfo.InvariantCulture);
            loadingSource = false;
            Say("Elegiste \"" + sources[i].Name + "\". Los cambios no tocan el original hasta que uses \"Reemplazar el original\" o \"Agregar al proyecto\".");
        }

        static MeshGeometry3D ToGeom(TriMesh m)
        {
            var g = new MeshGeometry3D();
            var pts = new Point3DCollection(m.V.Count);
            foreach (var v in m.V) pts.Add(new Point3D(v.X, v.Y, v.Z));
            g.Positions = pts;
            g.TriangleIndices = new Int32Collection(m.T);
            return g;
        }

        void Refresh(bool zoom)
        {
            var m = history.Current;
            undoBtn.IsEnabled = history.CanUndo; redoBtn.IsEnabled = history.CanRedo;
            undoBtn.ToolTip = history.CanUndo ? "Deshacer: " + history.UndoName : null;
            redoBtn.ToolTip = history.CanRedo ? "Rehacer: " + history.RedoName : null;
            int idx = sourceCombo.SelectedIndex;
            replaceBtn.IsEnabled = m != null && idx >= 0 && idx < sources.Count && sources[idx].Replace != null;
            addBtn.IsEnabled = m != null && addAsModel != null;
            exportBtn.IsEnabled = m != null;
            if (m == null || m.T.Count == 0)
            {
                meshVisual.Content = null;
                infoText.Text = m == null ? "Sin malla." : "La malla está vacía.";
                UpdateMarks();
                return;
            }
            var mat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(200, 215, 230)));
            var back = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(230, 120, 60)));   // caras al revés se ven anaranjadas
            meshVisual.Content = new GeometryModel3D(ToGeom(m), mat) { BackMaterial = back };
            if (zoom) view.ZoomExtents();
            UpdateInfo(m);
            UpdateMarks();
            if (!loadingSource) UpdatePlaneDefault();
        }

        void UpdateInfo(TriMesh m)
        {
            var st = MeshOps.Analyze(m);
            Vector3 mn, mx; MeshOps.Bounds(m, out mn, out mx);
            string closed = st.Watertight ? "HERMÉTICA (cerrada)"
                : "NO hermética: " + st.BoundaryEdges + " arista(s) abierta(s)" + (st.NonManifoldEdges > 0 ? ", " + st.NonManifoldEdges + " arista(s) no-manifold" : "");
            infoText.Text = st.Triangles.ToString("N0") + " triángulos · " + closed + " · " +
                            (mx.X - mn.X).ToString("0.0") + " × " + (mx.Y - mn.Y).ToString("0.0") + " × " + (mx.Z - mn.Z).ToString("0.0") + " mm" +
                            (st.Watertight ? " · volumen " + Math.Abs(st.Volume).ToString("N0") + " mm³" : "");
            infoText.Foreground = st.Watertight ? new SolidColorBrush(Color.FromRgb(0x7B, 0xE0, 0x9A)) : new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x7A));
            boundsHint.Text = "Medidas del modelo en X: " + mn.X.ToString("0.0") + " a " + mx.X.ToString("0.0") + " · Y: " + mn.Y.ToString("0.0") + " a " + mx.Y.ToString("0.0") + " · Z: " + mn.Z.ToString("0.0") + " a " + mx.Z.ToString("0.0");
        }

        void UpdatePlaneDefault()
        {
            var m = history.Current;
            if (m == null || m.V.Count == 0 || planeAxis == null) return;
            Vector3 mn, mx; MeshOps.Bounds(m, out mn, out mx);
            int ax = Math.Max(0, planeAxis.SelectedIndex);
            double c = ax == 0 ? (mn.X + mx.X) / 2 : ax == 1 ? (mn.Y + mx.Y) / 2 : (mn.Z + mx.Z) / 2;
            planePos.Text = c.ToString("0.0", CultureInfo.InvariantCulture);
        }

        void UpdateMarks()
        {
            markVisual.Children.Clear();
            var m = history.Current;
            if (curve.Count == 0 || m == null) return;
            Vector3 mn, mx; MeshOps.Bounds(m, out mn, out mx);
            double r = Math.Max(0.05, (mx - mn).Length() * 0.006);
            foreach (var p in curve)
                markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(p.X, p.Y, p.Z), Radius = r, Fill = Brushes.Orange });
            if (curve.Count >= 2)
            {
                var pts = new Point3DCollection();
                for (int i = 0; i + 1 < curve.Count; i++)
                {
                    pts.Add(new Point3D(curve[i].X, curve[i].Y, curve[i].Z)); pts.Add(new Point3D(curve[i + 1].X, curve[i + 1].Y, curve[i + 1].Z));
                }
                if (curve.Count >= 3)
                {
                    var a = curve[curve.Count - 1]; var b = curve[0];
                    pts.Add(new Point3D(a.X, a.Y, a.Z)); pts.Add(new Point3D(b.X, b.Y, b.Z));
                }
                markVisual.Children.Add(new LinesVisual3D { Points = pts, Color = Colors.Orange, Thickness = 2 });
            }
        }

        // =====================================================================
        //  Ejecutar operaciones (en otro hilo, con deshacer)
        // =====================================================================
        void SetBusy(bool busy)
        {
            leftPanel.IsEnabled = !busy;
            sourceCombo.IsEnabled = !busy;
            if (busy) { undoBtn.IsEnabled = false; redoBtn.IsEnabled = false; addBtn.IsEnabled = false; replaceBtn.IsEnabled = false; exportBtn.IsEnabled = false; }
            Mouse.OverrideCursor = busy ? Cursors.Wait : null;
        }

        void Run(string name, Func<TriMesh, TriMesh> op)
        {
            RunMsg(name, m => Tuple.Create(op(m), ""));
        }

        async void RunMsg(string name, Func<TriMesh, Tuple<TriMesh, string>> op)
        {
            if (history.Current == null) { Say("Primero elegí un modelo o abrí un archivo."); return; }
            string note = "";
            try
            {
                SetBusy(true);
                Say(name + "...");
                var before = history.Current.T.Count / 3;
                await history.ApplyAsync(name, m => { var r = op(m); note = r.Item2; return r.Item1; });
                Refresh(false);
                Say(name + ": listo (" + before.ToString("N0") + " → " + (history.Current.T.Count / 3).ToString("N0") + " triángulos). " + note);
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Editar malla: " + name);
                Say(name + ": no se pudo. " + ex.Message);
                MessageBox.Show(this, ex.Message, name, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { SetBusy(false); Refresh(false); }
        }

        void RepairOneStep()
        {
            double mp = Num(holeMax, 20);
            RunMsg("Reparar escaneo", m =>
            {
                RepairReport rep;
                var r = MeshOps.Repair(m, mp, 2, out rep);
                return Tuple.Create(r, rep.ToString());
            });
        }

        void HollowNow()
        {
            var m = history.Current;
            if (m == null) { Say("Primero elegí un modelo."); return; }
            if (!MeshOps.Analyze(m).Watertight)
            {
                MessageBox.Show(this, "Para vaciar, la malla tiene que estar cerrada (hermética). Usá \"Reparar escaneo en un paso\" y \"Cerrar base\" primero.", "Vaciar", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            double wall = Num(hollowWall, 2), vox = Num(hollowVoxel, 0.3), dia = Num(hollowDrainDia, 2.5), cell = Num(hollowCell, 4), strut = Num(hollowStrut, 0.9);
            int drains = (int)Num(hollowDrains, 0);
            var dir = DirOf(hollowDir.SelectedIndex);
            var kind = (InfillKind)infillKind.SelectedIndex;
            if (kind != InfillKind.Ninguno && vox > strut / 2.5)
                if (MessageBox.Show(this, "El vóxel (" + vox.ToString("0.##") + " mm) es grande para un grosor de " + strut.ToString("0.##") + " mm: el relleno puede salir con defectos. ¿Seguir igual?", "Vaciar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Run("Vaciar", mm => MeshOps.Hollow(mm, wall, vox, drains, dia, dir, kind, cell, strut));
        }

        void UnionWith(TriMesh other)
        {
            if (other == null) { Say("No hay otro modelo para unir: usá \"Unir con un archivo...\"."); return; }
            int op = unionOp.SelectedIndex; double vox = Num(unionVoxel, 0.25);
            string name = unionOp.SelectedItem as string ?? "Unir";
            Run("Unir: " + name, m =>
            {
                if (op == 0) return MeshOps.Merge(m, other);
                if (op == 1) return MeshOps.Boolean(m, other, BoolOp.Union, vox);
                if (op == 2) return MeshOps.Boolean(m, other, BoolOp.Subtract, vox);
                return MeshOps.Boolean(m, other, BoolOp.Intersect, vox);
            });
        }

        async void UnionWithFile()
        {
            var dlg = new OpenFileDialog { Filter = "Modelos 3D (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj|Todos|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                SetBusy(true); Say("Leyendo el archivo...");
                string p = dlg.FileName;
                var other = await Task.Run(() => ScanReader.Read(p));
                SetBusy(false);
                UnionWith(other);
            }
            catch (Exception ex) { SetBusy(false); ErrorLog.Add(ex, "Editar malla: leer archivo"); Say("No se pudo leer el archivo: " + ex.Message); }
        }

        // =====================================================================
        //  Curva y zona: clic sobre el modelo
        // =====================================================================
        void UpdatePickButtons()
        {
            curveBtn.Content = pick == Pick.Curve ? "✔ Dibujando curva (clic en el modelo)" : "Dibujar curva sobre el modelo";
            regionBtn.Content = pick == Pick.Region ? "✔ Modo activo: clic en el modelo" : "Quitar zona: clic en el modelo";
            view.Cursor = pick == Pick.None ? Cursors.Arrow : Cursors.Cross;
        }

        void ToggleCurve()
        {
            pick = pick == Pick.Curve ? Pick.None : Pick.Curve;
            UpdatePickButtons();
            if (pick == Pick.Curve) Say("Marcá con clic izquierdo los puntos de la curva (mínimo 3). Girá la vista con el botón derecho. La curva se proyecta en la dirección en que mirás.");
        }

        void ToggleRegion()
        {
            pick = pick == Pick.Region ? Pick.None : Pick.Region;
            UpdatePickButtons();
            if (pick == Pick.Region) Say("Clic izquierdo sobre el bracket o attachment para borrarlo y rellenar. Radio: " + Num(regionRadius, 3).ToString("0.0") + " mm.");
        }

        void ViewDown(object sender, MouseButtonEventArgs e)
        {
            if (pick == Pick.None || history.Current == null || !leftPanel.IsEnabled) return;
            Point3D p; Vector3D n; DependencyObject o;
            if (!view.Viewport.FindNearest(e.GetPosition(view), out p, out n, out o)) return;
            var v = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
            e.Handled = true;
            if (pick == Pick.Curve)
            {
                curve.Add(v); UpdateMarks();
                Say("Puntos de la curva: " + curve.Count + (curve.Count < 3 ? " (faltan para cerrarla)." : ". Elegí \"Conservar dentro\" o \"Conservar fuera\"."));
            }
            else
            {
                double r = Num(regionRadius, 3); int it = 25;
                Run("Quitar zona", m => MeshOps.RemoveRegionAndFill(m, v, r, it));
            }
        }

        void ClipByCurve(bool keepInside)
        {
            if (curve.Count < 3) { Say("La curva necesita al menos 3 puntos."); return; }
            var look = view.Camera.LookDirection;
            var dir = new Vector3((float)look.X, (float)look.Y, (float)look.Z);
            if (dir.Length() < 1e-9f) dir = -Vector3.UnitZ;
            var pts = curve.ToList();
            pick = Pick.None; UpdatePickButtons();
            Run(keepInside ? "Recortar (conservar dentro)" : "Recortar (conservar fuera)", m => MeshOps.ClipPolygon(m, pts, dir, keepInside));
            curve.Clear(); UpdateMarks();
        }

        // =====================================================================
        //  Archivos y salida
        // =====================================================================
        async void OpenFile()
        {
            var dlg = new OpenFileDialog { Filter = "Modelos 3D (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj|Todos|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                SetBusy(true); Say("Leyendo el archivo...");
                string p = dlg.FileName;
                var mesh = await Task.Run(() => ScanReader.Read(p));
                string name = "Archivo: " + Path.GetFileName(p);
                sources.Add(new MeshEditSource { Name = name, Mesh = mesh });
                sourceCombo.Items.Add(name);
                SetBusy(false);
                sourceCombo.SelectedIndex = sources.Count - 1;
            }
            catch (Exception ex)
            {
                SetBusy(false);
                ErrorLog.Add(ex, "Editar malla: abrir archivo");
                MessageBox.Show(this, ex.Message, "No se pudo leer el archivo", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        string CurrentName()
        {
            int i = sourceCombo.SelectedIndex;
            string n = i >= 0 && i < sources.Count ? sources[i].Name : "malla";
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n;
        }

        async void ExportStl()
        {
            var m = history.Current;
            if (m == null) return;
            var dlg = new SaveFileDialog { Filter = "STL binario (*.stl)|*.stl", FileName = CurrentName() + "-editado.stl" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                SetBusy(true); Say("Exportando STL...");
                string p = dlg.FileName; string nm = CurrentName();
                await Task.Run(() => MeshTools.WriteStl(p, m, nm));
                Say("STL guardado: " + p + " (" + (m.T.Count / 3).ToString("N0") + " triángulos).");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Editar malla: exportar"); Say("No se pudo guardar el STL: " + ex.Message); }
            finally { SetBusy(false); Refresh(false); }
        }

        void AddToProject()
        {
            var m = history.Current;
            if (m == null || addAsModel == null) return;
            addAsModel(CurrentName() + " (editado)", m);
            Say("Se agregó al proyecto como un modelo nuevo (visible en el 3D y se guarda en el .bsproj).");
        }

        void ReplaceOriginal()
        {
            var m = history.Current;
            int i = sourceCombo.SelectedIndex;
            if (m == null || i < 0 || i >= sources.Count || sources[i].Replace == null) return;
            if (MessageBox.Show(this, "Se reemplaza el modelo original del proyecto por esta versión editada. Esto se puede deshacer solo dentro de esta ventana mientras no la cierres. ¿Continuar?", "Reemplazar", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            sources[i].Replace(m);
            sources[i].Mesh = m;
            Say("El modelo original fue reemplazado.");
        }
    }
}
