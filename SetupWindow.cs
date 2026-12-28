using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using HelixToolkit.Wpf;
using Microsoft.Win32;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    /// <summary>
    /// Módulo Ortodoncia, etapa 5b–5d: setup (mover los dientes en sus ejes locales), IPR, attachments, plan de etapas con animación y salida
    /// (modelos por etapa y retenedores). Ventana construida en código; los algoritmos están en Core/.
    /// </summary>
    public sealed partial class SetupWindow : Window
    {
        sealed class ToothVis { public SetupEngine Eng; public SetupTooth Tooth; public bool Upper; public GeometryModel3D Model; public List<GeometryModel3D> Atts = new List<GeometryModel3D>(); }

        readonly OrthoCase cs; readonly TriMesh bone; readonly List<ProjectImage> images; readonly Action changed;
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D teethVisual = new ModelVisual3D(), gumVisual = new ModelVisual3D(), axesVisual = new ModelVisual3D(), boneVisual = new ModelVisual3D(), previewVisual = new ModelVisual3D();
        readonly Model3DGroup teethGroup = new Model3DGroup(), gumGroup = new Model3DGroup();
        readonly Dictionary<int, ToothVis> vis = new Dictionary<int, ToothVis>();
        readonly UndoRedoStack<string> hist = new UndoRedoStack<string>(s => s.Length * 2L, 100, 100L * 1024 * 1024);
        readonly TextBlock msgText = new TextBlock(), infoText = new TextBlock();
        readonly ListBox toothList = new ListBox();
        readonly TabControl tabs = new TabControl();
        readonly DispatcherTimer analysisTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        SetupEngine upEng, loEng;
        StagePlan plan;
        int viewStage = -1;
        bool busy, updatingFields, analysisRunning;
        HashSet<string> overlapKeys = new HashSet<string>();
        Brush bgBrush, txtBrush, dimBrush;
        Button undoBtn, redoBtn;
        TextBox[] moveBoxes = new TextBox[6];
        CheckBox mirrorChk, deformChk, boneChk;

        SetupData Data { get { return cs.Setup; } }

        static readonly string[] CompNames = { "Mesial (+) / distal (−), mm", "Vestibular (+) / lingual (−), mm", "Extrusión (+) / intrusión (−), mm", "Tip (+ corona hacia mesial), °", "Torque (+ corona hacia vestibular), °", "Rotación sobre el eje largo, °" };
        static readonly double[] CompStep = { 0.1, 0.1, 0.1, 1, 1, 1 };

        public SetupWindow(OrthoCase ortho, TriMesh boneRef, List<ProjectImage> projectImages, Action changed)
        {
            cs = ortho; bone = boneRef; images = projectImages ?? new List<ProjectImage>(); this.changed = changed;
            InitDrag();
            if (cs.Setup == null) cs.Setup = new SetupData();
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Blewsky;component/Theme.xaml") }); }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: tema"); }
            bgBrush = TryFindResource("Bg") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            txtBrush = TryFindResource("Txt") as Brush ?? new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA));
            dimBrush = TryFindResource("TxtDim") as Brush ?? new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3));
            Title = "Ortodoncia: setup, etapas y salida";
            Width = 1320; Height = 840; MinWidth = 1000; MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = bgBrush; Foreground = txtBrush;

            var root = new DockPanel();
            var top = new WrapPanel { Margin = new Thickness(8, 6, 8, 6) };
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(Btn("Cargar los dientes de las segmentaciones", Prepare, true));
            undoBtn = Btn("↶ Deshacer", () => { string p, n; if (hist.TryUndo(Snapshot(), out p, out n)) Restore(p); });
            redoBtn = Btn("↷ Rehacer", () => { string p, n; if (hist.TryRedo(Snapshot(), out p, out n)) Restore(p); });
            top.Children.Add(undoBtn); top.Children.Add(redoBtn);
            top.Children.Add(Btn("Fotos y radiografías...", OpenDiagnostics));
            root.Children.Add(top);

            var status = new Border { BorderBrush = dimBrush, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
            DockPanel.SetDock(status, Dock.Bottom);
            var st = new StackPanel();
            infoText.FontWeight = FontWeights.SemiBold; infoText.TextWrapping = TextWrapping.Wrap;
            msgText.Foreground = dimBrush; msgText.TextWrapping = TextWrapping.Wrap;
            st.Children.Add(infoText); st.Children.Add(msgText); status.Child = st;
            root.Children.Add(status);

            tabs.Width = 430; tabs.Margin = new Thickness(6);
            DockPanel.SetDock(tabs, Dock.Left);
            tabs.Items.Add(Tab("Dientes", BuildTeethTab()));
            tabs.Items.Add(Tab("IPR y espacio", BuildSpaceTab()));
            tabs.Items.Add(Tab("Attachments", BuildAttachmentsTab()));
            tabs.Items.Add(Tab("Etapas", BuildStagesTab()));
            tabs.Items.Add(Tab("Salida", BuildOutputTab()));
            root.Children.Add(tabs);

            view.ModelUpDirection = new Vector3D(0, 0, 1);
            view.Background = new SolidColorBrush(Color.FromRgb(0x08, 0x11, 0x1F));
            view.ShowCoordinateSystem = true; view.ShowViewCube = true;
            view.Children.Add(new DefaultLights());
            teethVisual.Content = teethGroup; gumVisual.Content = gumGroup;
            view.Children.Add(boneVisual); view.Children.Add(gumVisual); view.Children.Add(teethVisual); view.Children.Add(axesVisual); view.Children.Add(previewVisual);
            root.Children.Add(view);
            Content = root;

            analysisTimer.Tick += (s, e) => { analysisTimer.Stop(); RunAnalysis(); };
            Closed += (s, e) => { analysisTimer.Stop(); StopPlay(); };
            UpdateButtons();
            Say("Tocá \"Cargar los dientes de las segmentaciones\" (las dos arcadas tienen que estar segmentadas y numeradas).");
        }

        // =====================================================================
        //  Utilidades de interfaz
        // =====================================================================
        Button Btn(string text, Action click, bool accent = false)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 6, 6, 0), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (s, e) => click();
            if (accent) { var style = TryFindResource("AccentBtn") as Style; if (style != null) b.Style = style; }
            return b;
        }
        TextBlock Lbl(string t) { return new TextBlock { Text = t, Margin = new Thickness(0, 6, 0, 2), TextWrapping = TextWrapping.Wrap, Foreground = dimBrush }; }
        TextBox Box(string v, double w = 60) { return new TextBox { Text = v, Width = w, Margin = new Thickness(0, 0, 6, 0), VerticalContentAlignment = VerticalAlignment.Center }; }
        ComboBox Combo(params string[] items) { var c = new ComboBox { Margin = new Thickness(0, 2, 6, 2), MinWidth = 130 }; foreach (var i in items) c.Items.Add(i); c.SelectedIndex = 0; return c; }
        StackPanel Row(params UIElement[] els) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) }; foreach (var e in els) p.Children.Add(e); return p; }
        TextBlock Tag(string t) { return new TextBlock { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) }; }
        CheckBox Chk(string t, bool v) { return new CheckBox { Content = t, IsChecked = v, Foreground = txtBrush, Margin = new Thickness(0, 4, 0, 2) }; }
        TabItem Tab(string header, UIElement content) { return new TabItem { Header = header, Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6) } }; }
        static double Num(TextBox t, double def)
        {
            double v;
            return double.TryParse((t.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }
        static string F(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }
        void Say(string m) { msgText.Text = m; }

        static Matrix3D ToM3(System.Numerics.Matrix4x4 m)
        {
            return new Matrix3D(m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44);
        }

        static MeshGeometry3D Geom(TriMesh m)
        {
            var g = new MeshGeometry3D(); var pts = new Point3DCollection(m.V.Count);
            foreach (var v in m.V) pts.Add(new Point3D(v.X, v.Y, v.Z));
            g.Positions = pts; g.TriangleIndices = new Int32Collection(m.T);
            return g;
        }

        static GeometryModel3D Solid(TriMesh m, Color c) { var mat = new DiffuseMaterial(new SolidColorBrush(c)); return new GeometryModel3D(Geom(m), mat) { BackMaterial = mat }; }

        IEnumerable<SetupEngine> Engines() { if (upEng != null) yield return upEng; if (loEng != null) yield return loEng; }

        SetupEngine EngineOf(int fdi) { return vis.ContainsKey(fdi) ? vis[fdi].Eng : null; }

        void UpdateButtons() { undoBtn.IsEnabled = hist.CanUndo; redoBtn.IsEnabled = hist.CanRedo; }

        // =====================================================================
        //  Preparar los motores
        // =====================================================================
        OcclusalFrame FrameOf(SegmentationData seg)
        {
            var occ = NVec.Normalize(seg.Occlusal);
            return new OcclusalFrame { Up = seg.Upper ? -occ : occ, Anterior = seg.Anterior, Center = NVec.Zero };
        }

        async void Prepare()
        {
            if (busy) return;
            bool hasU = cs.UpperMesh != null && cs.UpperSeg != null && cs.UpperSeg.VertexLabels != null && cs.UpperSeg.Teeth.Any(t => t.Fdi > 0);
            bool hasL = cs.LowerMesh != null && cs.LowerSeg != null && cs.LowerSeg.VertexLabels != null && cs.LowerSeg.Teeth.Any(t => t.Fdi > 0);
            if (!hasU && !hasL) { Say("Segmentá y numerá (FDI) al menos una arcada en la ventana de análisis de ortodoncia."); return; }
            try
            {
                busy = true; Mouse.OverrideCursor = Cursors.Wait; Say("Preparando los dientes (puede tardar unos segundos)...");
                var um = cs.UpperMesh; var us = cs.UpperSeg; var lm = cs.LowerMesh; var ls = cs.LowerSeg;
                var res = await Task.Run(() => Tuple.Create(hasU ? SetupEngine.FromSegmentation(um, us, FrameOf(us)) : null, hasL ? SetupEngine.FromSegmentation(lm, ls, FrameOf(ls)) : null));
                upEng = res.Item1; loEng = res.Item2;
                BuildScene();
                busy = false;
                hist.Clear(); UpdateButtons();
                RefreshAll(true);
                Say("Listo: " + vis.Count + " dientes. Elegí uno en la lista y movelo con los campos (los ejes locales se ven en el 3D).");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: preparar"); Say("No se pudo preparar: " + ex.Message); }
            finally { busy = false; Mouse.OverrideCursor = null; }
        }

        void BuildScene()
        {
            vis.Clear(); teethGroup.Children.Clear(); gumGroup.Children.Clear();
            foreach (var eng in Engines())
            {
                var gm = Solid(eng.Gum, eng.Upper ? Color.FromRgb(225, 160, 165) : Color.FromRgb(215, 150, 160));
                gm.SetValue(FrameworkElement.TagProperty, eng.Upper);
                gumGroup.Children.Add(gm);
                foreach (var t in eng.Teeth)
                {
                    var v = new ToothVis { Eng = eng, Tooth = t, Upper = eng.Upper, Model = Solid(t.Solid, ToothColor(eng.Upper, false, false)) };
                    vis[t.Fdi] = v; teethGroup.Children.Add(v.Model);
                }
            }
            foreach (var spec in Data.Attachments) AddAttachmentModel(spec);
            if (bone != null && boneChk != null && boneChk.IsChecked == true) boneVisual.Content = Solid(bone, Color.FromArgb(90, 235, 225, 200)); else boneVisual.Content = null;
            view.ZoomExtents();
        }

        static Color ToothColor(bool upper, bool selected, bool overlap)
        {
            if (overlap) return Color.FromRgb(235, 70, 70);
            if (selected) return Color.FromRgb(255, 220, 80);
            return upper ? Color.FromRgb(175, 205, 245) : Color.FromRgb(245, 215, 175);
        }

        void AddAttachmentModel(AttachmentSpec spec)
        {
            ToothVis v; if (!vis.TryGetValue(spec.Fdi, out v)) return;
            var m = AttachmentLibrary.Place(v.Tooth, spec);
            if (m == null) return;
            var gm = Solid(m, Color.FromRgb(255, 150, 60));
            v.Atts.Add(gm); teethGroup.Children.Add(gm);
        }

        // =====================================================================
        //  Posiciones en la vista
        // =====================================================================
        ToothMove PoseOf(int fdi) { return viewStage >= 0 && plan != null ? plan.Pose(fdi, viewStage) : Data.GetMove(fdi); }

        HashSet<int> Selected() { return new HashSet<int>(toothList.SelectedItems.Cast<ListBoxItem>().Select(i => (int)i.Tag)); }

        void ApplyPoses()
        {
            var sel = Selected();
            foreach (var kv in vis)
            {
                var M = ToM3(ToothMotion.Matrix(kv.Value.Tooth.Frame, PoseOf(kv.Key)));
                bool ov = overlapKeys.Any(k => { var p = k.Split('-'); return p[0] == kv.Key.ToString() || p[1] == kv.Key.ToString(); });
                var mat = new DiffuseMaterial(new SolidColorBrush(ToothColor(kv.Value.Upper, sel.Contains(kv.Key), ov)));
                kv.Value.Model.Material = mat; kv.Value.Model.BackMaterial = mat;
                kv.Value.Model.Transform = new MatrixTransform3D(M);
                foreach (var a in kv.Value.Atts) a.Transform = new MatrixTransform3D(M);
            }
            DrawAxes();
        }

        void DrawAxes()
        {
            axesVisual.Children.Clear();
            var first = Selected().FirstOrDefault(f => vis.ContainsKey(f));
            if (first == 0 || !vis.ContainsKey(first)) return;
            var t = vis[first].Tooth; var fr = ToothMotion.Moved(t.Frame, PoseOf(first));
            Action<NVec, Color> line = (d, c) =>
            {
                var a = fr.Center; var b = fr.Center + d * 7f;
                axesVisual.Children.Add(new LinesVisual3D { Points = new Point3DCollection { new Point3D(a.X, a.Y, a.Z), new Point3D(b.X, b.Y, b.Z) }, Color = c, Thickness = 4 });
            };
            line(fr.Mesial, Colors.Red); line(fr.Vestibular, Colors.LimeGreen); line(fr.Long, Colors.DodgerBlue);
        }

        async void RefreshGum()
        {
            if (deformChk == null || deformChk.IsChecked != true) return;
            var poses = vis.Keys.ToDictionary(f => f, f => PoseOf(f));
            try
            {
                var res = await Task.Run(() => Engines().Select(e => GumDeformer.Deform(e.Gum, e.Teeth, poses)).ToList());
                gumGroup.Children.Clear(); int i = 0;
                foreach (var e in Engines()) gumGroup.Children.Add(Solid(res[i++], Color.FromRgb(225, 160, 165)));
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: encía"); }
        }

        void ResetGum()
        {
            gumGroup.Children.Clear();
            foreach (var e in Engines()) gumGroup.Children.Add(Solid(e.Gum, Color.FromRgb(225, 160, 165)));
        }

        void RefreshAll(bool zoom)
        {
            RefreshList(); ApplyPoses(); RefreshTeethFields(); UpdateButtons(); RebuildLists();
            infoText.Text = vis.Count + " dientes · " + Data.Moves.Count(kv => !kv.Value.IsZero) + " con movimiento · " + Data.Attachments.Count + " attachment(s) · " + Data.Ipr.Count(kv => kv.Value > 0) + " contacto(s) con IPR" + (plan != null ? " · " + plan.Stages + " etapas" : "");
            ScheduleAnalysis();
            if (zoom) view.ZoomExtents();
        }

        // =====================================================================
        //  Deshacer
        // =====================================================================
        string Snapshot() { return JsonSerializer.Serialize(Data); }

        void PushUndo(string name) { hist.Push(name, Snapshot()); UpdateButtons(); }

        void Restore(string json)
        {
            try
            {
                cs.Setup = JsonSerializer.Deserialize<SetupData>(json) ?? new SetupData();
                foreach (var v in vis.Values) { foreach (var a in v.Atts) teethGroup.Children.Remove(a); v.Atts.Clear(); }
                foreach (var spec in Data.Attachments) AddAttachmentModel(spec);
                plan = null; stageSlider.Maximum = 0; viewStage = -1;
                RefreshAll(false); if (changed != null) changed();
                if (deformChk != null && deformChk.IsChecked == true) RefreshGum();
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: deshacer"); Say("No se pudo deshacer: " + ex.Message); }
        }

        void MarkChanged() { if (changed != null) changed(); }

        void OpenDiagnostics()
        {
            if (images.Count == 0) { Say("El proyecto no tiene fotos ni radiografías: abrí la carpeta del caso en el programa principal (pestaña Proyecto)."); return; }
            try { new ImageViewerWindow(images, images[0]) { Owner = this }.Show(); }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: imágenes"); Say("No se pudo abrir el visor de imágenes: " + ex.Message); }
        }
    }
}
