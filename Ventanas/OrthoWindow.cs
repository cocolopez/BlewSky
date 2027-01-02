using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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
    /// <summary>Las dos arcadas de un caso de ortodoncia (escaneos en el mismo sistema de coordenadas, en oclusión) y su segmentación.</summary>
    public sealed class OrthoCase
    {
        public TriMesh UpperMesh, LowerMesh;
        public string UpperName = "", LowerName = "";
        public SegmentationData UpperSeg, LowerSeg;
        /// <summary>Setup de las dos arcadas (movimientos por diente, IPR, attachments, etapas y opciones de salida).</summary>
        public SetupData Setup = new SetupData();
        public bool IsEmpty { get { return UpperMesh == null && LowerMesh == null; } }
    }

    /// <summary>
    /// Módulo Ortodoncia, etapa 5a: análisis (ventana construida en código). Se cargan las dos arcadas, se segmentan y numeran (FDI) y se calculan
    /// anchos por diente, Bolton, espacio disponible / requerido, resalte, sobremordida, líneas medias y anchos transversales (Core/OrthoAnalysis.cs).
    /// </summary>
    public sealed class OrthoWindow : Window
    {
        readonly OrthoCase cs;
        readonly Action changed;
        readonly TriMesh bone; readonly List<ProjectImage> images;
        SetupWindow setupWin;
        readonly HelixViewport3D view = new HelixViewport3D();
        readonly ModelVisual3D upperVisual = new ModelVisual3D(), lowerVisual = new ModelVisual3D(), markVisual = new ModelVisual3D();
        readonly TextBlock upperInfo = new TextBlock(), lowerInfo = new TextBlock(), msgText = new TextBlock();
        readonly TextBox reportBox = new TextBox();
        OrthoResult last;
        bool busy;
        Brush bgBrush, txtBrush, dimBrush;
        Button analyzeBtn, exportBtn, csvBtn;

        public OrthoWindow(OrthoCase ortho, Action changed, TriMesh boneRef = null, List<ProjectImage> projectImages = null)
        {
            cs = ortho; this.changed = changed; bone = boneRef; images = projectImages;
            try { Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Blewsky;component/Theme.xaml") }); }
            catch (Exception ex) { ErrorLog.Add(ex, "Ortodoncia: tema"); }
            bgBrush = TryFindResource("Bg") as Brush ?? new SolidColorBrush(Color.FromRgb(0x0E, 0x1A, 0x2B));
            txtBrush = TryFindResource("Txt") as Brush ?? new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA));
            dimBrush = TryFindResource("TxtDim") as Brush ?? new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3));
            Title = "Ortodoncia: análisis de las arcadas";
            Width = 1240; Height = 800; MinWidth = 980; MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = bgBrush; Foreground = txtBrush;

            var root = new DockPanel();
            var top = new WrapPanel { Margin = new Thickness(8, 6, 8, 6) };
            DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(Btn("Abrir arcada superior (STL)...", () => OpenArch(true)));
            top.Children.Add(Btn("Abrir arcada inferior (STL)...", () => OpenArch(false)));
            top.Children.Add(Btn("Segmentar y numerar la superior...", () => Segment(true), true));
            top.Children.Add(Btn("Segmentar y numerar la inferior...", () => Segment(false), true));
            analyzeBtn = Btn("Calcular el análisis", Analyze, true);
            exportBtn = Btn("Exportar informe (TXT)...", ExportReport);
            csvBtn = Btn("Exportar tabla de dientes (CSV)...", ExportCsv);
            top.Children.Add(analyzeBtn); top.Children.Add(exportBtn); top.Children.Add(csvBtn);
            top.Children.Add(Btn("Setup, etapas y salida...", OpenSetup, true));
            root.Children.Add(top);

            var status = new Border { BorderBrush = dimBrush, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 5, 10, 5) };
            DockPanel.SetDock(status, Dock.Bottom);
            var st = new StackPanel();
            upperInfo.TextWrapping = TextWrapping.Wrap; lowerInfo.TextWrapping = TextWrapping.Wrap;
            msgText.Foreground = dimBrush; msgText.TextWrapping = TextWrapping.Wrap;
            st.Children.Add(upperInfo); st.Children.Add(lowerInfo); st.Children.Add(msgText); status.Child = st;
            root.Children.Add(status);

            reportBox.IsReadOnly = true; reportBox.FontFamily = new FontFamily("Consolas"); reportBox.FontSize = 12; reportBox.TextWrapping = TextWrapping.NoWrap;
            reportBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; reportBox.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            reportBox.Background = new SolidColorBrush(Color.FromRgb(0x08, 0x11, 0x1F)); reportBox.Foreground = txtBrush; reportBox.Width = 560; reportBox.Margin = new Thickness(6);
            DockPanel.SetDock(reportBox, Dock.Left);
            root.Children.Add(reportBox);

            view.ModelUpDirection = new Vector3D(0, 0, 1);
            view.Background = new SolidColorBrush(Color.FromRgb(0x08, 0x11, 0x1F));
            view.ShowCoordinateSystem = true; view.ShowViewCube = true;
            view.Children.Add(new DefaultLights());
            view.Children.Add(upperVisual); view.Children.Add(lowerVisual); view.Children.Add(markVisual);
            root.Children.Add(view);
            Content = root;
            reportBox.Text = "Pasos:\r\n 1. Abrí la arcada superior y la inferior (STL). Tienen que estar en el MISMO sistema de coordenadas y en oclusión,\r\n    como salen de un escaneo con registro de mordida.\r\n 2. \"Segmentar y numerar\" cada arcada (elegí la cara oclusal, la arcada y hacia dónde están los incisivos; numerá los dientes con FDI).\r\n 3. \"Calcular el análisis\".\r\n\r\nLos valores son orientativos y no reemplazan la medición clínica.";
            Refresh(true);
        }

        Button Btn(string text, Action click, bool accent = false)
        {
            var b = new Button { Content = text, Margin = new Thickness(0, 6, 6, 0), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left };
            b.Click += (s, e) => click();
            if (accent) { var style = TryFindResource("AccentBtn") as Style; if (style != null) b.Style = style; }
            return b;
        }
        void Say(string m) { msgText.Text = m; }

        static GeometryModel3D Solid(TriMesh m, Color c)
        {
            var g = new MeshGeometry3D(); var pts = new Point3DCollection(m.V.Count);
            foreach (var v in m.V) pts.Add(new Point3D(v.X, v.Y, v.Z));
            g.Positions = pts; g.TriangleIndices = new Int32Collection(m.T);
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        string ArchInfo(string name, TriMesh m, SegmentationData seg)
        {
            if (m == null) return name + ": sin cargar.";
            int n = seg == null ? 0 : seg.Teeth.Count(t => t.Fdi > 0), tot = seg == null ? 0 : seg.Teeth.Count;
            return name + ": " + m.V.Count.ToString("N0") + " vértices · " + (seg == null || seg.VertexLabels == null ? "sin segmentar" : tot + " diente(s) segmentado(s), " + n + " numerado(s)");
        }

        void Refresh(bool zoom)
        {
            upperVisual.Content = cs.UpperMesh != null ? Solid(cs.UpperMesh, Color.FromRgb(150, 190, 240)) : null;
            lowerVisual.Content = cs.LowerMesh != null ? Solid(cs.LowerMesh, Color.FromRgb(240, 200, 150)) : null;
            upperInfo.Text = ArchInfo("Superior", cs.UpperMesh, cs.UpperSeg); lowerInfo.Text = ArchInfo("Inferior", cs.LowerMesh, cs.LowerSeg);
            analyzeBtn.IsEnabled = cs.UpperMesh != null && cs.LowerMesh != null && !busy;
            exportBtn.IsEnabled = last != null; csvBtn.IsEnabled = last != null;
            Marks();
            if (zoom && (cs.UpperMesh != null || cs.LowerMesh != null)) view.ZoomExtents();
        }

        void Marks()
        {
            markVisual.Children.Clear();
            if (last == null) return;
            double r = 0.5;
            foreach (var t in last.Upper) markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(t.Center.X, t.Center.Y, t.Center.Z), Radius = r, Fill = Brushes.RoyalBlue });
            foreach (var t in last.Lower) markVisual.Children.Add(new SphereVisual3D { Center = new Point3D(t.Center.X, t.Center.Y, t.Center.Z), Radius = r, Fill = Brushes.DarkOrange });
        }

        async void OpenArch(bool upper)
        {
            var dlg = new OpenFileDialog { Filter = "Modelos 3D (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj|Todos|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                Mouse.OverrideCursor = Cursors.Wait; Say("Leyendo el archivo...");
                string p = dlg.FileName;
                var m = await Task.Run(() => ScanReader.Read(p));
                // otra arcada en el mismo lugar: los movimientos y brackets de la anterior no le corresponden
                if ((upper ? cs.UpperMesh : cs.LowerMesh) != null)
                {
                    if (MessageBox.Show(this, "Se reemplaza la arcada y se descartan el setup y los brackets hechos sobre las arcadas actuales. ¿Continuar?",
                        "Reemplazar arcada", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    if (setupWin != null) setupWin.Close();
                    cs.Setup = new SetupData();
                }
                last = null;     // el análisis anterior deja de valer
                if (upper) { cs.UpperMesh = m; cs.UpperName = Path.GetFileName(p); cs.UpperSeg = null; }
                else { cs.LowerMesh = m; cs.LowerName = Path.GetFileName(p); cs.LowerSeg = null; }
                last = null;
                Refresh(true);
                if (changed != null) changed();
                Say((upper ? "Arcada superior" : "Arcada inferior") + " cargada. Segmentala y numerá los dientes.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Ortodoncia: abrir arcada"); Say("No se pudo leer el archivo: " + ex.Message); MessageBox.Show(this, ex.Message, "No se pudo leer el archivo", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { Mouse.OverrideCursor = null; }
        }

        void Segment(bool upper)
        {
            var mesh = upper ? cs.UpperMesh : cs.LowerMesh;
            if (mesh == null) { Say("Abrí primero la arcada " + (upper ? "superior." : "inferior.")); return; }
            var seg = upper ? cs.UpperSeg : cs.LowerSeg;
            var init = seg ?? new SegmentationData { Upper = upper, Occlusal = upper ? -NVec.UnitZ : NVec.UnitZ, Anterior = NVec.UnitY };
            string id = upper ? "ortho-upper" : "ortho-lower";
            var w = new SegmentationWindow(mesh, mesh, null, upper ? cs.UpperName : cs.LowerName, init, true, d =>
            {
                d.MeshId = id; d.Upper = upper;
                if (upper) cs.UpperSeg = d; else cs.LowerSeg = d;
                last = null;
                Refresh(false);
                if (changed != null) changed();
                Say("Segmentación " + (upper ? "superior" : "inferior") + " guardada en el caso. Cuando estén las dos, \"Calcular el análisis\".");
            }) { Owner = this };
            w.Show();
        }

        OcclusalFrame Frame(out string note)
        {
            note = "";
            NVec upV = NVec.Zero; int c = 0;
            if (cs.UpperSeg != null) { upV += -NVec.Normalize(cs.UpperSeg.Occlusal); c++; }
            if (cs.LowerSeg != null) { upV += NVec.Normalize(cs.LowerSeg.Occlusal); c++; }
            if (cs.UpperSeg != null && cs.LowerSeg != null && NVec.Dot(NVec.Normalize(cs.UpperSeg.Occlusal), NVec.Normalize(cs.LowerSeg.Occlusal)) > -0.5f)
                note = "Las caras oclusales de las dos arcadas no se miran (deberían apuntar en sentidos opuestos): revisá la orientación de cada una o si están en oclusión.";
            var ant = cs.UpperSeg != null ? cs.UpperSeg.Anterior : (cs.LowerSeg != null ? cs.LowerSeg.Anterior : NVec.UnitY);
            return new OcclusalFrame { Up = c > 0 ? NVec.Normalize(upV) : NVec.UnitZ, Anterior = ant, Center = NVec.Zero };
        }

        async void Analyze()
        {
            if (cs.UpperMesh == null || cs.LowerMesh == null) { Say("Abrí las dos arcadas."); return; }
            if (cs.UpperSeg == null || cs.LowerSeg == null) { Say("Segmentá y numerá las dos arcadas primero."); return; }
            string note; var frame = Frame(out note);
            var um = cs.UpperMesh; var lm = cs.LowerMesh; var us = cs.UpperSeg; var ls = cs.LowerSeg;
            try
            {
                busy = true; Refresh(false); Mouse.OverrideCursor = Cursors.Wait; Say("Calculando...");
                var res = await Task.Run(() =>
                {
                    var u = OrthoAnalyzer.FromSegmentation(um, us); var l = OrthoAnalyzer.FromSegmentation(lm, ls);
                    return OrthoAnalyzer.Analyze(u, l, frame);
                });
                if (note != "") res.Notes.Insert(0, note);
                last = res; busy = false;
                reportBox.Text = res.ToText().Replace("\n", "\r\n");
                Refresh(false);
                Say("Análisis calculado con " + res.Upper.Count + " dientes superiores y " + res.Lower.Count + " inferiores. Es orientativo: revisalo con tu criterio clínico.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Ortodoncia: análisis"); Say("No se pudo calcular: " + ex.Message); }
            finally { busy = false; Mouse.OverrideCursor = null; Refresh(false); }
        }

        void OpenSetup()
        {
            if (setupWin != null) { setupWin.Activate(); return; }
            try
            {
                setupWin = new SetupWindow(cs, bone, images, changed) { Owner = this };
                setupWin.Closed += (s, e) => setupWin = null;
                setupWin.Show();
            }
            catch (Exception ex) { setupWin = null; ErrorLog.Add(ex, "Ortodoncia: abrir setup"); Say("No se pudo abrir el setup: " + ex.Message); }
        }

        void ExportReport()
        {
            if (last == null) return;
            var dlg = new SaveFileDialog { Filter = "Texto (*.txt)|*.txt", FileName = "analisis-ortodoncico.txt" };
            if (dlg.ShowDialog(this) != true) return;
            try { File.WriteAllText(dlg.FileName, last.ToText().Replace("\n", "\r\n"), new UTF8Encoding(true)); Say("Informe guardado: " + dlg.FileName); }
            catch (Exception ex) { ErrorLog.Add(ex, "Ortodoncia: exportar informe"); Say("No se pudo guardar: " + ex.Message); }
        }

        void ExportCsv()
        {
            if (last == null) return;
            var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "dientes.csv" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder();
                sb.AppendLine("arcada;fdi;mesiodistal_mm;vestibulolingual_mm;altura_mm");
                foreach (var t in last.Upper.OrderBy(x => x.Fdi)) sb.AppendLine("superior;" + t.Fdi + ";" + t.MdWidth.ToString("0.00", inv) + ";" + t.VlWidth.ToString("0.00", inv) + ";" + t.Height.ToString("0.00", inv));
                foreach (var t in last.Lower.OrderBy(x => x.Fdi)) sb.AppendLine("inferior;" + t.Fdi + ";" + t.MdWidth.ToString("0.00", inv) + ";" + t.VlWidth.ToString("0.00", inv) + ";" + t.Height.ToString("0.00", inv));
                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
                Say("Tabla guardada: " + dlg.FileName);
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Ortodoncia: exportar CSV"); Say("No se pudo guardar: " + ex.Message); }
        }
    }
}
