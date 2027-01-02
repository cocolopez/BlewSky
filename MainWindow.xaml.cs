using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using Microsoft.Win32;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    public partial class MainWindow : Window
    {
        enum Tool { Nav, Implant, Nerve, Arch, Ruler, Mental, GuideCurve, Cavity }

        // ---- estado ----
        Volume vol;
        string volumeFolder = "";
        Point3D cross;
        double level = 400, width = 2000;
        readonly byte[] lut = new byte[65536];
        readonly List<ImplantItem> implants = new List<ImplantItem>();
        ImplantItem sel;
        readonly List<Point3D> nerve = new List<Point3D>();
        readonly List<Point3D> arch = new List<Point3D>();
        ArchCurve curve;
        bool panoDirty = true;
        Tool tool = Tool.Nav;
        Point3D? rulerA, rulerB;
        bool ready, updating;
        ImplantItem dragging; Vector3D dragOff; bool navDrag;

        // marco del corte transversal
        bool hasFrame; int fIdx; double fCx, fCy, fTx, fTy, fNx, fNy;
        const double CrossHalf = 30;
        double panoHalf = 6; bool panoMip;

        // deshacer / rehacer
        sealed class Snap
        {
            public ImplantItem[] Imps; public int Sel;
            public Point3D[] Nerve, Arch; public GuideWindow[] Wins;
        }
        readonly List<Snap> undoSt = new List<Snap>(), redoSt = new List<Snap>();
        string lastUndoKey; DateTime lastUndoT = DateTime.MinValue;

        byte[] bufA, bufC, bufS;
        List<ImplantModel> catalog = new List<ImplantModel>();
        TriMesh scanOrig, scanWorld;
        GeometryModel3D scanModel;
        bool scanAligned, pickingLandmarks;
        readonly List<Point3D> landmarks = new List<Point3D>();
        TriMesh boneMesh, guideMesh;
        GeometryModel3D boneModel, guideModel;

        // escaneo: ruta y transformación (se guardan en el plan), índice de cortes, mapa de error
        PatientInfo patient = new PatientInfo();
        string scanPath;
        RigidTransform scanXf;
        SliceIndex scanIndex;
        TriMesh scanDisplay;
        GeometryModel3D scanErrModel, retModel;
        ModelVisual3D guideVisual;
        readonly List<GuideWindow> windows = new List<GuideWindow>();
        GuideText guideText;
        bool pickingWin, pickingText;
        List<SleeveModel> sleeves = new List<SleeveModel>();

        public MainWindow()
        {
            InitializeComponent(); IniciarFlujo();
            AxialView.Title = "AXIAL"; CoronalView.Title = "CORONAL"; SagittalView.Title = "SAGITAL";
            PanoView.Title = "PANORÁMICA"; CrossView.Title = "TRANSVERSAL";
            PanoView.Message = "Marcá el arco dentario en la vista axial\n(herramienta \"Marcar arco\", 3 o más puntos)";
            CrossView.Message = "Disponible cuando hay arco dentario";
            AxialView.Message = CoronalView.Message = SagittalView.Message = "Abrí una carpeta DICOM o cargá el caso de demostración\n(menú Archivo)";

            LoadCatalog();
            LoadSleeves();

            SetupProjections();
            InitLayout();
            foreach (var v in new[] { AxialView, CoronalView, SagittalView, PanoView, CrossView })
            {
                v.Picked += View_Picked;
                v.PickEnd += View_PickEnd;
                v.Scrolled += View_Scrolled;
                v.LayoutChanged += DrawOverlay;
            }
            BuildLut();
            ready = true;
            InitWizard();
            InitCore();
            Rebuild3D();
        }

        // =====================================================================
        //  Proyecciones de cada vista: mm 3D <-> (u,v) del plano
        // =====================================================================
        void SetupProjections()
        {
            AxialView.Proj = p => (p.X, p.Y, p.Z - cross.Z);
            AxialView.Unproj = (u, v) => new Point3D(u, v, cross.Z);

            CoronalView.Proj = p => (p.X, vol.ZTop - p.Z, p.Y - cross.Y);
            CoronalView.Unproj = (u, v) => new Point3D(u, cross.Y, vol.ZTop - v);

            SagittalView.Proj = p => (p.Y, vol.ZTop - p.Z, p.X - cross.X);
            SagittalView.Unproj = (u, v) => new Point3D(cross.X, u, vol.ZTop - v);

            PanoView.Proj = p =>
            {
                if (curve == null) return (0.0, 0.0, 999.0);
                double dist;
                int i = curve.Nearest(p.X, p.Y, out dist);
                double off = (p.X - curve.X[i]) * curve.NX[i] + (p.Y - curve.Y[i]) * curve.NY[i];
                return (i * ArchCurve.Step, vol.ZTop - p.Z, off);
            };
            PanoView.Unproj = (u, v) =>
            {
                if (curve == null) return null;
                int i = Math.Max(0, Math.Min(curve.Count - 1, (int)Math.Round(u / ArchCurve.Step)));
                return new Point3D(curve.X[i], curve.Y[i], vol.ZTop - v);
            };

            CrossView.Proj = p =>
            {
                if (!hasFrame) return (0.0, 0.0, 999.0);
                double rx = p.X - fCx, ry = p.Y - fCy;
                double along = rx * fTx + ry * fTy, off = rx * fNx + ry * fNy;
                return (off + CrossHalf, vol.ZTop - p.Z, along);
            };
            CrossView.Unproj = (u, v) =>
            {
                if (!hasFrame) return null;
                double o = u - CrossHalf;
                return new Point3D(fCx + fNx * o, fCy + fNy * o, vol.ZTop - v);
            };
        }

        // =====================================================================
        //  Ventana / nivel
        // =====================================================================
        void BuildLut()
        {
            lutVer++;
            double lo = level - width / 2;
            for (int i = 0; i < 65536; i++)
            {
                double t = ((i - 32768) - lo) / width;
                lut[i] = (byte)(t <= 0 ? 0 : (t >= 1 ? 255 : (int)(t * 255)));
            }
        }

        byte Lut(double hu)
        {
            int i = (int)Math.Round(hu);
            if (i < -32768) i = -32768; if (i > 32767) i = 32767;
            return lut[i + 32768];
        }

        void Win_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ready || updating) return;
            level = LevelSlider.Value; width = Math.Max(1, WidthSlider.Value);
            BuildLut(); panoDirty = true; RefreshAll(true);
        }

        void AutoWin_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) return;
            double l, w; vol.AutoWindow(out l, out w);
            SetWindow(l, w);
            panoDirty = true; RefreshAll(true);
        }

        void SetWindow(double l, double w)
        {
            level = l; width = w;
            updating = true;
            LevelSlider.Value = Math.Max(LevelSlider.Minimum, Math.Min(LevelSlider.Maximum, l));
            WidthSlider.Value = Math.Max(WidthSlider.Minimum, Math.Min(WidthSlider.Maximum, w));
            updating = false;
            BuildLut();
        }

        // =====================================================================
        //  Carga de volumen
        // =====================================================================
        void SetStatus(string s) { StatusText.Text = s; }

        async void OpenDicom_Click(object sender, RoutedEventArgs e)
        { if (!ConfirmarReemplazo()) return;
            var dlg = new OpenFolderDialog { Title = "Carpeta del proyecto (raíz) o de los cortes DICOM" };
            if (dlg.ShowDialog(this) == true) await OpenProjectAsync(dlg.FolderName);
        }

        async Task LoadDicomAsync(string folder)
        {
            try
            {
                SetStatus("Cargando DICOM...");
                IsEnabled = false;
                var v = await Task.Run(() => DicomLoader.Load(folder, s => Dispatcher.BeginInvoke(new Action(() => SetStatus(s)))));
                volumeFolder = folder;
                SetVolume(v);
                if (!string.IsNullOrEmpty(DicomLoader.LastWarning))
                    MessageBox.Show(this, DicomLoader.LastWarning, "Tamaño del vóxel", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Cargar DICOM");
                MessageBox.Show(this, ex.Message, "Error al cargar DICOM", MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus("Error al cargar.");
            }
            finally { IsEnabled = true; }
        }

        async void Demo_Click(object sender, RoutedEventArgs e) { if (!ConfirmarReemplazo()) return; await LoadDemoAsync(); }

        async Task LoadDemoAsync()
        {
            try
            {
                SetStatus("Generando caso de demostración...");
                IsEnabled = false;
                var v = await Task.Run(() => Phantom.Create());
                volumeFolder = "DEMO";
                SetVolume(v);
            }
            finally { IsEnabled = true; }
        }

        void SetVolume(Volume v)
        {
            RevisarTrabajosAlCambiarVolumen();
            vol = v;
            stripKey = "";
            implants.Clear(); sel = null; nerve.Clear(); arch.Clear(); curve = null; hasFrame = false;
            ResetPhase2();
            rulerA = rulerB = null; ResetUndo();
            volGrid = null;
            boneMesh = null; guideMesh = null; boneModel = null; guideModel = null;
            cross = new Point3D(v.ExtX / 2, v.ExtY / 2, v.ZTop / 2);
            double l, w; v.AutoWindow(out l, out w); SetWindow(l, w);
            panoDirty = true;
            RefreshImplantList(); UpdateSelectionControls();
            RefreshAll(false);
            Rebuild3D();
            UpdateCaseInfo();
            SetStatus("Volumen " + v.W + "×" + v.H + "×" + v.D + "  (" + v.Sx.ToString("0.###") + " × " + v.Sy.ToString("0.###") + " × " + v.Sz.ToString("0.###") + " mm). Generando hueso 3D...");
            var ignore = GenerateBoneAsync();
        }

        // =====================================================================
        //  Render de las vistas
        // =====================================================================
        void RefreshAll(bool keepFrame)
        {
            if (vol == null) return;
            if (!keepFrame) UpdateCrossFrame();
            RenderMpr();
            RenderCross();
            RenderRot();
            UpdateCrossStrip();
            if (panoDirty) RenderPano();
            DrawOverlay(AxialView); DrawOverlay(CoronalView); DrawOverlay(SagittalView);
            DrawOverlay(PanoView); DrawOverlay(CrossView);
            if (RotVisible) DrawOverlay(RotView);
            UpdateReport();
            UpdateStatusInfo();
        }

        void UpdateStatusInfo()
        {
            if (vol == null) return;
            double hu = vol.Sample(cross.X, cross.Y, cross.Z);
            string extra = "";
            if (rulerA.HasValue && rulerB.HasValue) extra = "   |   Regla: " + (rulerB.Value - rulerA.Value).Length.ToString("0.00") + " mm";
            SetStatus("X " + cross.X.ToString("0.0") + "  Y " + cross.Y.ToString("0.0") + "  Z " + cross.Z.ToString("0.0") + " mm   |   Valor: " + hu.ToString("0") + extra);
        }

        void RenderMpr()
        {
            int i = Math.Max(0, Math.Min(vol.W - 1, (int)Math.Round(cross.X / vol.Sx)));
            int j = Math.Max(0, Math.Min(vol.H - 1, (int)Math.Round(cross.Y / vol.Sy)));
            int k = Math.Max(0, Math.Min(vol.D - 1, (int)Math.Round(cross.Z / vol.Sz)));
            int W = vol.W, H = vol.H, D = vol.D;
            var data = vol.Data;
            var lt = lut;

            if (bufA == null || bufA.Length != W * H) bufA = new byte[W * H];
            var a = bufA;
            Parallel.For(0, H, y =>
            {
                int b = W * (y + H * k);
                for (int x = 0; x < W; x++) a[y * W + x] = lt[data[b + x] + 32768];
            });
            AxialView.SetImage(a, W, H, vol.Sx, vol.Sy);
            AxialView.Info = "Z = " + (k * vol.Sz).ToString("0.0") + " mm   corte " + (k + 1) + "/" + D;

            if (bufC == null || bufC.Length != W * D) bufC = new byte[W * D];
            var c = bufC;
            Parallel.For(0, D, r =>
            {
                int z = D - 1 - r;
                int b = W * (j + H * z);
                for (int x = 0; x < W; x++) c[r * W + x] = lt[data[b + x] + 32768];
            });
            CoronalView.SetImage(c, W, D, vol.Sx, vol.Sz);
            CoronalView.Info = "Y = " + (j * vol.Sy).ToString("0.0") + " mm   corte " + (j + 1) + "/" + H;

            if (bufS == null || bufS.Length != H * D) bufS = new byte[H * D];
            var s = bufS;
            Parallel.For(0, D, r =>
            {
                int z = D - 1 - r;
                for (int y = 0; y < H; y++) s[r * H + y] = lt[data[i + W * (y + H * z)] + 32768];
            });
            SagittalView.SetImage(s, H, D, vol.Sy, vol.Sz);
            SagittalView.Info = "X = " + (i * vol.Sx).ToString("0.0") + " mm   corte " + (i + 1) + "/" + W;
        }

        void RenderPano()
        {
            panoDirty = false;
            if (curve == null) { PanoView.SetImage(null, 0, 0, 1, 1); return; }
            int n = curve.Count, hh = vol.D;
            int ns = Math.Max(3, (int)Math.Ceiling(panoHalf * 2 / 0.5) + 1);
            double stp = panoHalf * 2 / (ns - 1);
            bool mip = panoMip; double ph = panoHalf;
            var buf = new byte[n * hh];
            var cv = curve; var vl = vol;
            Parallel.For(0, n, i =>
            {
                double cx = cv.X[i], cy = cv.Y[i], nx = cv.NX[i], ny = cv.NY[i];
                for (int r = 0; r < hh; r++)
                {
                    double z = vl.ZTop - r * vl.Sz, acc = mip ? double.MinValue : 0;
                    for (int s = 0; s < ns; s++)
                    {
                        double o = -ph + s * stp;
                        double sv = vl.Sample(cx + nx * o, cy + ny * o, z);
                        if (mip) { if (sv > acc) acc = sv; } else acc += sv;
                    }
                    buf[r * n + i] = Lut(mip ? acc : acc / ns);
                }
            });
            PanoView.SetImage(buf, n, hh, ArchCurve.Step, vol.Sz);
            PanoView.Info = (panoMip ? "MIP" : "Promedio") + ", espesor " + (panoHalf * 2).ToString("0.#") + " mm   longitud del arco " + (n * ArchCurve.Step).ToString("0") + " mm";
        }

        void UpdateCrossFrame()
        {
            if (curve == null || vol == null) { hasFrame = false; return; }
            double d;
            int i = curve.Nearest(cross.X, cross.Y, out d);
            SetFrame(i);
        }

        void SetFrame(int i)
        {
            fIdx = i; hasFrame = true;
            fCx = curve.X[i]; fCy = curve.Y[i]; fTx = curve.TX[i]; fTy = curve.TY[i]; fNx = curve.NX[i]; fNy = curve.NY[i];
        }

        void RenderCross()
        {
            if (curve == null || !hasFrame) { CrossView.SetImage(null, 0, 0, 1, 1); return; }
            int nu = (int)(CrossHalf * 2 / ArchCurve.Step) + 1, nv = vol.D;
            var buf = new byte[nu * nv];
            double cx = fCx, cy = fCy, tx = fTx, ty = fTy, nx = fNx, ny = fNy;
            var vl = vol;
            Parallel.For(0, nu, c =>
            {
                double o = -CrossHalf + c * ArchCurve.Step;
                double bx = cx + nx * o, by = cy + ny * o;
                for (int r = 0; r < nv; r++)
                {
                    double z = vl.ZTop - r * vl.Sz, s = 0;
                    for (int a = -1; a <= 1; a++) s += vl.Sample(bx + tx * a, by + ty * a, z);
                    buf[r * nu + c] = Lut(s / 3);
                }
            });
            CrossView.SetImage(buf, nu, nv, ArchCurve.Step, vol.Sz);
            CrossView.Info = "Posición en el arco " + (fIdx * ArchCurve.Step).ToString("0.0") + " mm";
        }

        // =====================================================================
        //  Superposición vectorial
        // =====================================================================
        static double Num(TextBox tb, double def)
        {
            double d;
            return double.TryParse(tb.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : def;
        }

        void DrawOverlay(SliceView v)
        {
            v.Clear();
            if (vol == null || v.NU == 0 || v.Proj == null) return;
            double safety = Num(SafetyBox, 2.0), nerveDia = Num(NerveBox, 2.0);

            // cruz
            var c = v.Proj(cross);
            if (!IsStripNeighbor(v))
            {
                v.Line(c.u, -v.Dv, c.u, v.ExtV, Brushes.Lime, 1, 0.65);
                v.Line(-v.Du, c.v, v.ExtU, c.v, Brushes.Lime, 1, 0.65);
            }

            // plano del corte transversal / arco (solo axial)
            if (v == AxialView)
            {
                if (hasFrame)
                    v.Line(fCx - fNx * CrossHalf, fCy - fNy * CrossHalf, fCx + fNx * CrossHalf, fCy + fNy * CrossHalf, Brushes.Orange, 1, 0.8);
                foreach (var p in arch) v.Dot(p.X, p.Y, 3.5, Brushes.Cyan, Brushes.Black);
                if (curve != null)
                    for (int i = 0; i + 4 < curve.Count; i += 4)
                        v.Line(curve.X[i], curve.Y[i], curve.X[i + 4], curve.Y[i + 4], Brushes.Cyan, 1.5, 0.8);
            }

            // nervio
            for (int i = 0; i < nerve.Count; i++)
            {
                var a = v.Proj(nerve[i]);
                if (i + 1 < nerve.Count)
                {
                    var b = v.Proj(nerve[i + 1]);
                    bool near = Math.Min(Math.Abs(a.d), Math.Abs(b.d)) < 4 || a.d * b.d < 0;
                    v.Line(a.u, a.v, b.u, b.v, Brushes.Gold, Math.Max(2, nerveDia * v.Scale), near ? 0.55 : 0.15);
                }
                if (Math.Abs(a.d) < 2.5) v.Dot(a.u, a.v, 3, Brushes.Gold, Brushes.Black);
            }

            DrawPhase2Overlay(v);

            // contorno del escaneo
            if (scanIndex != null && ScanContourCheck.IsChecked == true && ShowScan.IsChecked == true)
            {
                var segs = new List<double[]>();
                if (v == AxialView)
                    foreach (var s in scanIndex.Slice(2, (float)cross.Z)) segs.Add(new double[] { s[0], s[1], s[3], s[4] });
                else if (v == CoronalView)
                    foreach (var s in scanIndex.Slice(1, (float)cross.Y)) segs.Add(new double[] { s[0], vol.ZTop - s[2], s[3], vol.ZTop - s[5] });
                else if (v == SagittalView)
                    foreach (var s in scanIndex.Slice(0, (float)cross.X)) segs.Add(new double[] { s[1], vol.ZTop - s[2], s[4], vol.ZTop - s[5] });
                if (segs.Count > 0) v.Segments(segs, Brushes.Aqua, 1.2);
            }

            // implantes
            foreach (var im in implants)
            {
                var h = v.Proj(im.Head); var ap = v.Proj(im.Apex);
                double dmin = Math.Min(Math.Abs(h.d), Math.Abs(ap.d));
                bool cut = h.d * ap.d < 0;
                double reach = im.Dia / 2 + safety + 2;
                if (!cut && dmin > reach) continue;
                double op = (cut || dmin < im.Dia / 2) ? 0.75 : 0.3;
                Brush br = new SolidColorBrush(ImplantColor(im, im == sel));
                if (im.Tapered) v.Taper(h.u, h.v, ap.u, ap.v, im.Dia, im.Dia * im.ApexRatio, br, op);
                else v.Line(h.u, h.v, ap.u, ap.v, br, Math.Max(2, im.Dia * v.Scale), op);
                v.Line(h.u, h.v, ap.u, ap.v, Brushes.White, 1, 0.9);
                var up = im.Head - im.Dir * 10;
                var u2 = v.Proj(up);
                v.Line(h.u, h.v, u2.u, u2.v, Brushes.White, 1, 0.6, true);
                if (nerve.Count > 0)
                    v.Ring(ap.u, ap.v, (im.Dia / 2 + safety) * v.Scale, Brushes.Red, 0.9);
            }

            // regla
            if (rulerA.HasValue)
            {
                var a = v.Proj(rulerA.Value);
                v.Dot(a.u, a.v, 3, Brushes.Magenta, Brushes.White);
                if (rulerB.HasValue)
                {
                    var b = v.Proj(rulerB.Value);
                    v.Dot(b.u, b.v, 3, Brushes.Magenta, Brushes.White);
                    v.Line(a.u, a.v, b.u, b.v, Brushes.Magenta, 1.5, 0.9);
                    v.Text((a.u + b.u) / 2, (a.v + b.v) / 2, (rulerB.Value - rulerA.Value).Length.ToString("0.0") + " mm", Brushes.Magenta);
                }
            }
        }

        // =====================================================================
        //  Interacción con las vistas
        // =====================================================================
        Point3D Clamp3(Point3D p)
        {
            return new Point3D(Math.Max(0, Math.Min(vol.ExtX, p.X)), Math.Max(0, Math.Min(vol.ExtY, p.Y)), Math.Max(0, Math.Min(vol.ZTop, p.Z)));
        }

        void SetCross(Point3D p, bool keepFrame)
        {
            cross = Clamp3(p);
            RefreshAll(keepFrame);
        }

        ImplantItem HitImplant(SliceView v, double u, double vv)
        {
            ImplantItem best = null; double bd = double.MaxValue;
            foreach (var im in implants)
            {
                var h = v.Proj(im.Head); var ap = v.Proj(im.Apex);
                if (!(h.d * ap.d < 0) && Math.Min(Math.Abs(h.d), Math.Abs(ap.d)) > im.Dia) continue;
                double d = Geo.DistPointSeg2D(u, vv, h.u, h.v, ap.u, ap.v);
                if (d < Math.Max(2.5, im.Dia * 0.7) && d < bd) { bd = d; best = im; }
            }
            return best;
        }

        void View_Picked(SliceView v, double u, double vv, bool isDown)
        {
            if (vol == null || v.Unproj == null) return;
            var pp = v.Unproj(u, vv);
            if (!pp.HasValue) return;
            var P = Clamp3(pp.Value);
            bool fromCross = v == CrossView;

            if (isDown)
            {
                switch (tool)
                {
                    case Tool.Cavity: CavityPick(P); break;
                    case Tool.Nav:
                        {
                            var hit = HitImplant(v, u, vv);
                            if (hit != null)
                            {
                                PushUndo();
                                Select(hit);
                                dragging = hit; dragOff = hit.Head - P;
                            }
                            else { navDrag = true; SetCross(P, fromCross); }
                            break;
                        }
                    case Tool.Implant:
                        {
                            var im = new ImplantItem
                            {
                                Dia = DiaCombo.SelectedItem is double ? (double)DiaCombo.SelectedItem : 4.1,
                                Len = LenCombo.SelectedItem is double ? (double)LenCombo.SelectedItem : 10,
                                Inferior = ArcadaCombo.SelectedIndex == 0,
                                Head = P
                            };
                            { var mm = ModelCombo.SelectedItem as ImplantModel; if (mm != null) ApplyModelToImplant(im, mm); }
                            { var ss = SleeveCombo.SelectedItem as SleeveModel; if (ss != null) ApplySleeve(im, ss); }
                            PushUndo();
                            implants.Add(im);
                            RefreshImplantList(); Select(im);
                            dragging = im; dragOff = new Vector3D(0, 0, 0);
                            SetCross(P, true);
                            break;
                        }
                    case Tool.Nerve:
                        {
                            PushUndo();
                            var np = P;
                            if (curve != null)
                            {
                                int ic = NerveIdx(P);
                                if (v == PanoView && nerve.Count > 0)
                                {
                                    // en la panorámica el clic no tiene profundidad: se conserva el desplazamiento vestíbulo-lingual del trazado
                                    double off = NerveOffsetAt(ic);
                                    np = Clamp3(new Point3D(curve.X[ic] + curve.NX[ic] * off, curve.Y[ic] + curve.NY[ic] * off, P.Z));
                                }
                                if (NerveSortCheck.IsChecked == true)
                                {
                                    int pos = nerve.Count;
                                    int inew = NerveIdx(np);
                                    for (int k = 0; k < nerve.Count; k++) if (NerveIdx(nerve[k]) > inew) { pos = k; break; }
                                    nerve.Insert(pos, np);
                                }
                                else nerve.Add(np);
                            }
                            else nerve.Add(np);
                            SetCross(np, fromCross || IsStripNeighbor(v));
                            break;
                        }
                    case Tool.Arch:
                        if (v == AxialView) { PushUndo(); arch.Add(P); RebuildCurve(); }
                        else SetStatus("El arco se marca en la vista axial.");
                        break;
                    case Tool.Ruler:
                        if (!rulerA.HasValue || rulerB.HasValue) { rulerA = P; rulerB = null; }
                        else rulerB = P;
                        RefreshAll(true);
                        break;
                    case Tool.Mental:
                        HandleMentalPick(P, fromCross);
                        break;
                    case Tool.GuideCurve:
                        HandleCurvePick(v, P);
                        break;
                }
            }
            else
            {
                if (curveDrag >= 0 && curveDrag < guidePoly.Count && v == AxialView)
                {
                    guidePoly[curveDrag] = new Point3D(P.X, P.Y, guidePoly[curveDrag].Z);
                    RefreshAll(true);
                    return;
                }
                if (dragging != null)
                {
                    var np = P + dragOff;
                    dragging.Head = Clamp3(np);
                    RefreshAll(true);
                }
                else if (navDrag && tool == Tool.Nav) SetCross(P, fromCross);
            }
        }

        void View_PickEnd(SliceView v)
        {
            if (dragging != null) { dragging = null; RefreshAll(true); }
            if (curveDrag >= 0) { curveDrag = -1; Rebuild3D(); }
            navDrag = false;
        }

        void View_Scrolled(SliceView v, int dir)
        {
            if (vol == null) return;
            var p = cross;
            if (v == AxialView) p.Z += dir * vol.Sz;
            else if (v == CoronalView) p.Y += dir * vol.Sy;
            else if (v == SagittalView) p.X += dir * vol.Sx;
            else if (curve != null && hasFrame)
            {
                int i = Math.Max(0, Math.Min(curve.Count - 1, fIdx + dir * 4));
                SetFrame(i);
                cross = Clamp3(new Point3D(curve.X[i], curve.Y[i], cross.Z));
                RefreshAll(true);
                return;
            }
            SetCross(p, false);
        }

        void RebuildCurve()
        {
            curve = arch.Count >= 2 ? ArchCurve.Build(arch) : null;
            panoDirty = true;
            hasFrame = false;
            RefreshAll(false);
            if (curve != null) SetStatus("Arco definido: se generaron la panorámica y los cortes transversales.");
        }

        // =====================================================================
        //  Implantes: selección y propiedades
        // =====================================================================
        void Select(ImplantItem im)
        {
            sel = im;
            RefreshImplantList(); UpdateSelectionControls();
            RefreshAll(true);
        }

        void RefreshImplantList()
        {
            updating = true;
            ImplantList.Items.Clear();
            for (int i = 0; i < implants.Count; i++) ImplantList.Items.Add("#" + (i + 1) + "  " + implants[i]);
            if (sel != null) ImplantList.SelectedIndex = implants.IndexOf(sel);
            updating = false;
        }

        void UpdateSelectionControls()
        {
            updating = true;
            if (sel != null)
            {
                var cm = catalog.FirstOrDefault(x => x.Display == sel.Model);
                if (cm != null)
                {
                    ModelCombo.SelectedItem = cm;
                    DiaCombo.ItemsSource = cm.Diameters; LenCombo.ItemsSource = cm.Lengths;
                }
                DiaCombo.SelectedItem = sel.Dia; LenCombo.SelectedItem = sel.Len;
                TiltXSlider.Value = sel.TiltX; TiltYSlider.Value = sel.TiltY;
                SleeveCombo.SelectedItem = sleeves.FirstOrDefault(x => x.Name == sel.SleeveName);
                CrownMD.Text = sel.CrownMD.ToString("0.##", CultureInfo.InvariantCulture);
                CrownVL.Text = sel.CrownVL.ToString("0.##", CultureInfo.InvariantCulture);
                CrownH.Text = sel.CrownH.ToString("0.##", CultureInfo.InvariantCulture);
            }
            updating = false;
        }

        void ImplantList_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updating) return;
            int i = ImplantList.SelectedIndex;
            if (i >= 0 && i < implants.Count) { sel = implants[i]; UpdateSelectionControls(); RefreshAll(true); }
        }

        // ---- catálogo de implantes ----
        void LoadCatalog()
        {
            string warn;
            catalog = Catalog.Load(out warn);
            bool wasUpdating = updating;
            updating = true;
            ModelCombo.ItemsSource = null;
            ModelCombo.ItemsSource = catalog;
            ModelCombo.SelectedIndex = 0;
            updating = wasUpdating;
            ApplyModelToCombos(catalog[0], 4.1, 10);
            if (warn != null) SetStatus(warn);
        }

        static double NearestValue(double[] a, double v)
        {
            return a.OrderBy(x => Math.Abs(x - v)).First();
        }

        void ApplyModelToCombos(ImplantModel m, double dia, double len)
        {
            bool wasUpdating = updating;
            updating = true;
            DiaCombo.ItemsSource = m.Diameters; LenCombo.ItemsSource = m.Lengths;
            DiaCombo.SelectedItem = NearestValue(m.Diameters, dia);
            LenCombo.SelectedItem = NearestValue(m.Lengths, len);
            updating = wasUpdating;
        }

        static void ApplyModelToImplant(ImplantItem im, ImplantModel m)
        {
            im.Model = m.Display; im.Tapered = m.Tapered; im.ApexRatio = m.ApexRatio; im.SleeveDia = m.SleeveDia;
        }

        void Model_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updating) return;
            var m = ModelCombo.SelectedItem as ImplantModel;
            if (m == null) return;
            double d = DiaCombo.SelectedItem is double ? (double)DiaCombo.SelectedItem : 4.1;
            double l = LenCombo.SelectedItem is double ? (double)LenCombo.SelectedItem : 10;
            ApplyModelToCombos(m, d, l);
            if (sel != null && !EndoBloqueado())
            {
                PushUndo("model");
                ApplyModelToImplant(sel, m);
                sel.Dia = (double)DiaCombo.SelectedItem; sel.Len = (double)LenCombo.SelectedItem;
                RefreshImplantList(); RefreshAll(true); Rebuild3D();
            }
        }

        void EditCatalog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string warn; Catalog.Load(out warn);   // asegura que el archivo exista
                System.Diagnostics.Process.Start("notepad.exe", "\"" + Catalog.FilePath + "\"");
                SetStatus("Editá el catálogo, guardalo y tocá \"Recargar catálogo\". Archivo: " + Catalog.FilePath);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo abrir el catálogo"); }
        }

        void ReloadCatalog_Click(object sender, RoutedEventArgs e)
        {
            LoadCatalog();
            UpdateSelectionControls();
            SetStatus("Catálogo recargado (" + catalog.Count + " modelos).");
        }

        void Dim_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updating || sel == null || EndoBloqueado()) return;
            PushUndo("dim");
            if (DiaCombo.SelectedItem is double) sel.Dia = (double)DiaCombo.SelectedItem;
            if (LenCombo.SelectedItem is double) sel.Len = (double)LenCombo.SelectedItem;
            RefreshImplantList(); RefreshAll(true); Rebuild3D();
        }

        void Tilt_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ready || updating || sel == null) return;
            PushUndo("tilt" + implants.IndexOf(sel));
            sel.TiltX = TiltXSlider.Value; sel.TiltY = TiltYSlider.Value;
            RefreshAll(true); Rebuild3D();
        }

        void Arcada_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updating || sel == null) return;
            PushUndo();
            sel.Inferior = ArcadaCombo.SelectedIndex == 0;
            RefreshAll(true); Rebuild3D();
        }

        void DeleteImplant_Click(object sender, RoutedEventArgs e) { DeleteSelected(); }

        void DeleteSelected()
        {
            if (sel == null) return;
            PushUndo();
            implants.Remove(sel); sel = null;
            RefreshImplantList(); RefreshAll(true); Rebuild3D();
        }

        void Tool_Checked(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            var rb = sender as RadioButton;
            if (rb == null) return;
            tool = (Tool)Enum.Parse(typeof(Tool), (string)rb.Tag);
            switch (tool)
            {
                case Tool.Nav: SetStatus("Clic: mover la cruz · clic sobre un implante: seleccionarlo y arrastrarlo."); break;
                case Tool.Implant: SetStatus("Clic en cualquier vista para colocar la plataforma del implante; arrastrá para ajustar."); break;
                case Tool.Nerve: SetStatus("Clic sobre el conducto dentario en el transversal / panorámica para sumar puntos."); break;
                case Tool.Arch: SetStatus("Clic en la vista axial siguiendo el centro de la cresta (3 o más puntos)."); break;
                case Tool.Ruler: SetStatus("Dos clics para medir distancias."); break;
            }
        }

        void Param_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            RefreshAll(true); Rebuild3D();
        }

        void UndoNerve_Click(object sender, RoutedEventArgs e) { PushUndo(); if (nerve.Count > 0) nerve.RemoveAt(nerve.Count - 1); RefreshAll(true); Rebuild3D(); }
        void ClearNerve_Click(object sender, RoutedEventArgs e) { PushUndo(); nerve.Clear(); RefreshAll(true); Rebuild3D(); }
        void UndoArch_Click(object sender, RoutedEventArgs e) { PushUndo(); if (arch.Count > 0) arch.RemoveAt(arch.Count - 1); RebuildCurve(); }
        void ClearArch_Click(object sender, RoutedEventArgs e) { PushUndo(); arch.Clear(); RebuildCurve(); }

        // ---- trazado del nervio a lo largo del arco ----
        int NerveIdx(Point3D p)
        {
            double d;
            return curve.Nearest(p.X, p.Y, out d);
        }

        double OffsetOf(Point3D p, int i)
        {
            return (p.X - curve.X[i]) * curve.NX[i] + (p.Y - curve.Y[i]) * curve.NY[i];
        }

        /// <summary>Desplazamiento lateral del trazado en la posición 'idx' del arco (interpolado entre los puntos vecinos).</summary>
        double NerveOffsetAt(int idx)
        {
            int lo = -1, hi = -1;
            for (int k = 0; k < nerve.Count; k++)
            {
                int ik = NerveIdx(nerve[k]);
                if (ik <= idx && (lo < 0 || ik >= NerveIdx(nerve[lo]))) lo = k;
                if (ik >= idx && (hi < 0 || ik <= NerveIdx(nerve[hi]))) hi = k;
            }
            if (lo < 0 && hi < 0) return 0;
            if (lo < 0) return OffsetOf(nerve[hi], NerveIdx(nerve[hi]));
            if (hi < 0) return OffsetOf(nerve[lo], NerveIdx(nerve[lo]));
            int il = NerveIdx(nerve[lo]), ih = NerveIdx(nerve[hi]);
            double ol = OffsetOf(nerve[lo], il), oh = OffsetOf(nerve[hi], ih);
            if (ih == il) return ol;
            double t = (double)(idx - il) / (ih - il);
            return ol + (oh - ol) * Math.Max(0, Math.Min(1, t));
        }

        void SortNerve_Click(object sender, RoutedEventArgs e)
        {
            if (curve == null) { SetStatus("Primero marcá el arco dentario."); return; }
            if (nerve.Count < 2) return;
            PushUndo();
            var sorted = nerve.OrderBy(p => NerveIdx(p)).ToList();
            nerve.Clear(); nerve.AddRange(sorted);
            RefreshAll(true); Rebuild3D();
            SetStatus("Puntos del nervio ordenados a lo largo del arco.");
        }

        async void AutoNerve_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null || curve == null) { SetStatus("Primero marcá el arco dentario."); return; }
            if (nerve.Count < 2) { SetStatus("Marcá al menos 2 puntos del nervio (uno en cada extremo del tramo)."); return; }
            var seeds = nerve.OrderBy(p => NerveIdx(p)).ToList();
            var cv = curve; var vl = vol;
            try
            {
                IsEnabled = false;
                SetStatus("Buscando el conducto dentario...");
                var res = await Task.Run(() => NerveTracer.Trace(vl, cv, seeds));
                PushUndo();
                nerve.Clear(); nerve.AddRange(res.Points);
                RefreshAll(true); Rebuild3D();
                SetStatus("Nervio detectado (" + res.Points.Count + " puntos). Contraste medio " + res.MeanContrast.ToString("0") + " HU" +
                          (res.WeakSteps > 0 ? "; " + res.WeakSteps + " cortes con conducto poco visible: revisalos y corregí a mano." : ".") +
                          " Verificalo en los cortes transversales; Ctrl+Z deshace.");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo detectar el nervio", MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { IsEnabled = true; }
        }

        // ---- panorámica ----
        void Pano_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ready) return;
            panoHalf = Math.Max(0.5, PanoThick.Value / 2);
            panoDirty = true;
            if (vol != null) RefreshAll(true);
        }

        void Pano_ModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!ready) return;
            panoMip = PanoModeCombo.SelectedIndex == 1;
            panoDirty = true;
            if (vol != null) RefreshAll(true);
        }

        // ---- deshacer / rehacer ----
        Snap TakeSnap()
        {
            return new Snap
            {
                Imps = implants.Select(i => i.Clone()).ToArray(),
                Sel = sel == null ? -1 : implants.IndexOf(sel),
                Nerve = nerve.ToArray(), Arch = arch.ToArray(),
                Wins = windows.Select(w => new GuideWindow { P = w.P, N = w.N, R = w.R }).ToArray()
            };
        }

        /// <summary>Guarda el estado actual antes de un cambio. Con 'key', los cambios seguidos del mismo tipo (sliders, flechas) se agrupan en uno.</summary>
        void PushUndo(string key = null)
        {
            if (!ready) return;
            var now = DateTime.Now;
            if (key != null && key == lastUndoKey && (now - lastUndoT).TotalMilliseconds < 1000) { lastUndoT = now; return; }
            undoSt.Add(TakeSnap());
            if (undoSt.Count > 100) undoSt.RemoveAt(0);
            redoSt.Clear();
            lastUndoKey = key; lastUndoT = now;
        }

        void RestoreSnap(Snap s)
        {
            implants.Clear();
            foreach (var i in s.Imps) implants.Add(i.Clone());
            sel = s.Sel >= 0 && s.Sel < implants.Count ? implants[s.Sel] : null;
            nerve.Clear(); nerve.AddRange(s.Nerve);
            arch.Clear(); arch.AddRange(s.Arch);
            windows.Clear();
            foreach (var w in s.Wins) windows.Add(new GuideWindow { P = w.P, N = w.N, R = w.R });
            curve = arch.Count >= 2 ? ArchCurve.Build(arch) : null;
            panoDirty = true; hasFrame = false;
            RefreshImplantList(); UpdateSelectionControls();
            RefreshAll(false); Rebuild3D();
        }

        void ResetUndo() { undoSt.Clear(); redoSt.Clear(); lastUndoKey = null; }

        void Undo_Click(object sender, RoutedEventArgs e) { DoUndo(); }
        void Redo_Click(object sender, RoutedEventArgs e) { DoRedo(); }

        void DoUndo()
        {
            if (vol == null) return;
            if (undoSt.Count == 0) { SetStatus("No hay nada para deshacer."); return; }
            redoSt.Add(TakeSnap());
            var s = undoSt[undoSt.Count - 1]; undoSt.RemoveAt(undoSt.Count - 1);
            lastUndoKey = null;
            RestoreSnap(s);
            SetStatus("Deshecho. Quedan " + undoSt.Count + " pasos para deshacer.");
        }

        void DoRedo()
        {
            if (vol == null) return;
            if (redoSt.Count == 0) { SetStatus("No hay nada para rehacer."); return; }
            undoSt.Add(TakeSnap());
            var s = redoSt[redoSt.Count - 1]; redoSt.RemoveAt(redoSt.Count - 1);
            lastUndoKey = null;
            RestoreSnap(s);
            SetStatus("Rehecho.");
        }

        void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F11) { FullScreen_Click(null, null); e.Handled = true; return; }
            if (HandleMaxKeys(e)) { e.Handled = true; return; }
            var f = Keyboard.FocusedElement;
            if (f is TextBox) return;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                if (e.Key == Key.Z && !shift) { DoUndo(); e.Handled = true; return; }
                if (e.Key == Key.Y || (e.Key == Key.Z && shift)) { DoRedo(); e.Handled = true; return; }
            }
            if (vol == null || sel == null) return;
            if (f is ComboBox || f is Slider || f is ListBox) return;
            double st = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 1.0 : 0.25;
            var h = sel.Head;
            switch (e.Key)
            {
                case Key.Left: h.X -= st; break;
                case Key.Right: h.X += st; break;
                case Key.Up: h.Y -= st; break;
                case Key.Down: h.Y += st; break;
                case Key.PageUp: h.Z += st; break;
                case Key.PageDown: h.Z -= st; break;
                case Key.Delete: DeleteSelected(); e.Handled = true; return;
                default: return;
            }
            PushUndo("key");
            sel.Head = Clamp3(h);
            e.Handled = true;
            RefreshAll(true); Rebuild3D();
        }

        // =====================================================================
        //  Informe de seguridad
        // =====================================================================
        void UpdateReport()
        {
            var sb = new StringBuilder();
            double safety = Num(SafetyBox, 2.0), nd = Num(NerveBox, 2.0);
            for (int i = 0; i < implants.Count; i++)
            {
                var im = implants[i];
                sb.Append("#" + (i + 1) + " " + im);
                if (nerve.Count > 0)
                {
                    double d = Geo.ImplantToNerve(im, nerve, nd);
                    sb.Append("  nervio " + d.ToString("0.0") + " mm " + (d < safety ? "⚠" : "✔"));
                }
                sb.AppendLine();
            }
            for (int i = 0; i < implants.Count; i++)
                for (int j = i + 1; j < implants.Count; j++)
                {
                    double d = Geo.ImplantToImplant(implants[i], implants[j]);
                    if (d < 6) sb.AppendLine("#" + (i + 1) + "–#" + (j + 1) + ": " + d.ToString("0.0") + " mm entre implantes " + (d < 3 ? "⚠" : "✔"));
                }
            ReportText.Text = sb.Length == 0 ? "Sin implantes." : sb.ToString().TrimEnd();
        }

        // =====================================================================
        //  Vista 3D
        // =====================================================================
        static MeshGeometry3D ToGeometry(TriMesh m)
        {
            var g = new MeshGeometry3D();
            var pts = new Point3DCollection(m.V.Count);
            foreach (var v in m.V) pts.Add(new Point3D(v.X, v.Y, v.Z));
            g.Positions = pts;
            g.TriangleIndices = new Int32Collection(m.T);
            g.Freeze();
            return g;
        }

        static GeometryModel3D MakeModel(MeshGeometry3D g, Color c)
        {
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            mat.Freeze();
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        async Task GenerateBoneAsync()
        {
            if (vol == null) return;
            var v = vol; double thr = Num(ThrBox, 300);
            try
            {
                var m = await Task.Run(() => MeshTools.BoneMesh(v, thr));
                if (v != vol) return;
                boneMesh = m;
                boneModel = m.T.Count > 0 ? MakeModel(ToGeometry(m), Color.FromRgb(232, 222, 200)) : null;
                reductionBoneModel = null;
                if (reduction.HasValue) ApplyReductionModels();
                Rebuild3D();
                View3D.ZoomExtents();
                SetStatus("Hueso 3D listo (" + (m.T.Count / 3) + " triángulos).");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Generar hueso 3D"); SetStatus("No se pudo generar el 3D: " + ex.Message); }
        }

        async void GenBone_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Generando hueso 3D...");
            await GenerateBoneAsync();
        }

        void Show_Changed(object sender, RoutedEventArgs e) { if (ready) Rebuild3D(); }

        // =====================================================================
        //  Escaneo intraoral
        // =====================================================================
        static TriMesh ForDisplay(TriMesh m)
        {
            return m.T.Count > 400000 ? MeshOps.Cluster(m, 0.15) : m;
        }

        async void ImportScan_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Escaneo intraoral (*.stl;*.ply;*.obj)|*.stl;*.ply;*.obj" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                IsEnabled = false; SetStatus("Leyendo el STL...");
                scanOrig = await Task.Run(() => ScanReader.Read(dlg.FileName)); segData = null;
                scanPath = dlg.FileName;
                scanWorld = null; scanModel = null; scanAligned = false; landmarks.Clear();
                scanXf = null; scanIndex = null; scanDisplay = null; scanErrModel = null; retModel = null;
                LandmarkToggle.IsChecked = false;
                ScanStatus.Text = "Escaneo importado (" + (scanOrig.T.Count / 3) + " triángulos), todavía sin alinear. Seguí con los pasos 1 y 2.";
                SetStatus("Escaneo importado.");
                Rebuild3D();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo leer el STL", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { IsEnabled = true; }
        }

        void Landmark_Toggled(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            pickingLandmarks = LandmarkToggle.IsChecked == true;
            if (pickingLandmarks)
            {
                Tabs.SelectedIndex = 0;
                if (boneModel == null) SetStatus("Primero esperá a que se genere el hueso 3D.");
                else SetStatus("Clic sobre puntos reconocibles de los dientes en el 3D (cúspides, bordes incisales). Marcá 3 o más, bien repartidos, y luego usá el paso 2.");
            }
        }

        void View3D_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (!pickingLandmarks && !pickingWin && !pickingText) return;
            Point3D p; Vector3D n; DependencyObject o;
            if (View3D.Viewport.FindNearest(e.GetPosition(View3D), out p, out n, out o))
            {
                if (!pickingLandmarks) { PlaceOnGuide(p, n, o); return; }
                landmarks.Add(p);
                Rebuild3D();
                SetStatus("Puntos marcados en el CBCT: " + landmarks.Count + ". Cuando termines, tocá el paso 2.");
            }
        }

        async void AlignScan_Click(object sender, RoutedEventArgs e)
        {
            if (scanOrig == null) { MessageBox.Show(this, "Primero importá el escaneo (STL)."); return; }
            if (landmarks.Count < 3) { MessageBox.Show(this, "Marcá al menos 3 puntos en el CBCT (paso 1)."); return; }
            var win = new ScanPickWindow(scanOrig, landmarks.Count) { Owner = this };
            if (win.ShowDialog() != true) return;
            try
            {
                var xf = RigidTransform.FitPoints(win.Points, landmarks);
                double rmsPts = RigidTransform.RmsPoints(xf, win.Points, landmarks);
                double icpRms = double.NaN;
                bool icp = IcpCheck.IsChecked == true && boneMesh != null && boneMesh.T.Count > 0;
                IsEnabled = false;
                if (icp)
                {
                    SetStatus("Refinando la alineación (ICP)...");
                    var init = xf; var sc = scanOrig; var bm = boneMesh; var vv = vol; double mHU = Num(MetalBox, 2500);
                    var res = await Task.Run(() => Rigid.Register(sc, bm, init, vv, mHU));
                    xf = res.Xf; icpRms = res.Rms;
                }
                SetScanWorld(xf);
                landmarks.Clear(); LandmarkToggle.IsChecked = false; pickingLandmarks = false;
                ScanStatus.Text = "Escaneo alineado. Error en los puntos marcados: " + rmsPts.ToString("0.00") + " mm" +
                                  (double.IsNaN(icpRms) ? "." : "; ICP: error medio " + icpRms.ToString("0.00") + " mm.") +
                                  " Verificá visualmente en el 3D que calce sobre los dientes.";
                SetStatus("Escaneo alineado.");
                Rebuild3D();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo alinear", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { IsEnabled = true; }
        }

        void ClearScan_Click(object sender, RoutedEventArgs e)
        {
            scanOrig = null; scanWorld = null; scanModel = null; scanAligned = false; segData = null;
            scanPath = null; scanXf = null; scanIndex = null; scanDisplay = null; scanErrModel = null; retModel = null;
            ErrMapCheck.IsChecked = false;
            landmarks.Clear(); LandmarkToggle.IsChecked = false; pickingLandmarks = false;
            ScanStatus.Text = "Sin escaneo. Con un escaneo alineado, la guía se diseña sobre él.";
            Rebuild3D();
            if (vol != null) RefreshAll(true);
        }

        void Rebuild3D()
        {
            if (!ready) return;
            View3D.Children.Clear();
            View3D.Children.Add(new DefaultLights());
            AddPhase2Models();
            if (boneModel != null && ShowBone.IsChecked == true)
                View3D.Children.Add(new ModelVisual3D { Content = reductionBoneModel ?? boneModel });
            AddPlanningModels();
            ScheduleSafetyCheck();
            guideVisual = null;
            if (guideModel != null && ShowGuide.IsChecked == true)
            {
                guideVisual = new ModelVisual3D { Content = guideModel };
                View3D.Children.Add(guideVisual);
            }
            if (scanModel != null && ShowScan.IsChecked == true)
                View3D.Children.Add(new ModelVisual3D { Content = (ErrMapCheck.IsChecked == true && scanErrModel != null) ? scanErrModel : scanModel });
            if (retModel != null)
                View3D.Children.Add(new ModelVisual3D { Content = retModel });
            AddProjectModels();
            if (CrownShow.IsChecked == true)
                foreach (var im in implants)
                {
                    var cg = ToGeometry(Crown.Build(im, curve));
                    View3D.Children.Add(new ModelVisual3D { Content = MakeModel(cg, Color.FromRgb(245, 240, 225)) });
                }
            foreach (var w in windows)
            {
                var wn = w.N; wn.Normalize();
                var wb = new MeshBuilder(false, false);
                wb.AddCylinder(w.P - wn * 0.6, w.P + wn * 0.6, w.R * 2, 28);
                View3D.Children.Add(new ModelVisual3D { Content = MakeModel(wb.ToMesh(), Colors.Magenta) });
            }
            if (guideText != null)
            {
                var tb = new MeshBuilder(false, false);
                tb.AddSphere(guideText.P, 0.9, 12, 8);
                View3D.Children.Add(new ModelVisual3D { Content = MakeModel(tb.ToMesh(), Colors.Orange) });
            }
            foreach (var lm in landmarks)
            {
                var lb = new MeshBuilder(false, false);
                lb.AddSphere(lm, 0.8, 12, 8);
                View3D.Children.Add(new ModelVisual3D { Content = MakeModel(lb.ToMesh(), Colors.Red) });
            }

            double nd = Num(NerveBox, 2.0);
            foreach (var im in implants)
            {
                var cmod = catalog.FirstOrDefault(x => x.Display == im.Model);
                var shape = cmod != null ? ImplantMesh.Build(im, cmod.MeshFile) : null;
                GeometryModel3D gm;
                if (shape != null) gm = MakeModel(shape, ImplantColor(im, im == sel));
                else
                {
                    var mb = new MeshBuilder(false, false);
                    if (im.Tapered) mb.AddCone(im.Head, im.Dir, im.Dia / 2, im.Dia / 2 * im.ApexRatio, im.Len, true, true, 24);
                    else mb.AddCylinder(im.Head, im.Apex, im.Dia, 24);
                    mb.AddCylinder(im.Head, im.Head - im.Dir * 1.5, im.Dia + 0.8, 24);
                    gm = MakeModel(mb.ToMesh(), ImplantColor(im, im == sel));
                }
                View3D.Children.Add(new ModelVisual3D { Content = gm });
                var ax = new MeshBuilder(false, false);
                ax.AddCylinder(im.Head - im.Dir * 1.5, im.Head - im.Dir * 14, 0.3, 8);
                View3D.Children.Add(new ModelVisual3D { Content = MakeModel(ax.ToMesh(), Colors.White) });
            }
            if (nerve.Count >= 2)
            {
                var mb = new MeshBuilder(false, false);
                mb.AddTube(new List<Point3D>(nerve), nd, 16, false);
                View3D.Children.Add(new ModelVisual3D { Content = MakeModel(mb.ToMesh(), Colors.Gold) });
            }
            else if (nerve.Count == 1)
            {
                var mb = new MeshBuilder(false, false);
                mb.AddSphere(nerve[0], nd / 2, 16, 12);
                View3D.Children.Add(new ModelVisual3D { Content = MakeModel(mb.ToMesh(), Colors.Gold) });
            }
        }

        // =====================================================================
        //  Guía quirúrgica
        // =====================================================================
        // ---- manguitos ----
        void LoadSleeves()
        {
            string warn;
            sleeves = SleeveCatalog.Load(out warn);
            bool wasUpdating = updating;
            updating = true;
            SleeveCombo.ItemsSource = null;
            SleeveCombo.ItemsSource = sleeves;
            SleeveCombo.SelectedIndex = 0;
            updating = wasUpdating;
            if (warn != null) SetStatus(warn);
        }

        static void ApplySleeve(ImplantItem im, SleeveModel s)
        {
            im.SleeveName = s.Name; im.SleeveInner = s.Inner; im.SleeveOuter = s.Outer; im.SleeveHeight = s.Height;
        }

        void Sleeve_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || updating) return;
            var s = SleeveCombo.SelectedItem as SleeveModel;
            if (s == null || sel == null || EndoBloqueado()) return;
            PushUndo("sleeve");
            ApplySleeve(sel, s);
            SetStatus("Manguito del implante seleccionado: " + s.Name + ". Volvé a generar la guía.");
        }

        void EditSleeves_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string warn; SleeveCatalog.Load(out warn);
                System.Diagnostics.Process.Start("notepad.exe", "\"" + SleeveCatalog.FilePath + "\"");
                SetStatus("Editá la biblioteca de manguitos, guardala y tocá \"Recargar manguitos\". Archivo: " + SleeveCatalog.FilePath);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo abrir la biblioteca de manguitos"); }
        }

        void ReloadSleeves_Click(object sender, RoutedEventArgs e)
        {
            LoadSleeves();
            UpdateSelectionControls();
            SetStatus("Biblioteca de manguitos recargada (" + sleeves.Count + ").");
        }

        // ---- escaneo: transformación, ajuste fino, contorno, mapa de error ----
        void SetScanWorld(RigidTransform xf)
        {
            scanXf = xf;
            scanWorld = xf.Apply(scanOrig);
            scanDisplay = ForDisplay(scanWorld);
            scanModel = MakeModel(ToGeometry(scanDisplay), Color.FromRgb(190, 230, 190));
            scanIndex = new SliceIndex(scanWorld);
            scanErrModel = null; retModel = null;
            scanAligned = true;
            if (ErrMapCheck.IsChecked == true) { var ig = ComputeErrMapAsync(); }
        }

        void Nudge_Click(object sender, RoutedEventArgs e)
        {
            if (!scanAligned || scanXf == null || scanDisplay == null) { SetStatus("Primero alineá el escaneo."); return; }
            var tag = (sender as Button).Tag as string;
            double step = Math.Max(0.01, Num(NudgeStep, 0.2));
            int axis = Math.Max(0, NudgeAxis.SelectedIndex);
            double sgn = tag.EndsWith("+") ? 1 : -1;
            RigidTransform d;
            if (tag.StartsWith("T"))
                d = RigidTransform.Translation(axis == 0 ? sgn * step : 0, axis == 1 ? sgn * step : 0, axis == 2 ? sgn * step : 0);
            else
            {
                double cx = 0, cy = 0, cz = 0;
                foreach (var p in scanDisplay.V) { cx += p.X; cy += p.Y; cz += p.Z; }
                int n = Math.Max(1, scanDisplay.V.Count);
                d = RigidTransform.Rotation(axis, sgn * step, cx / n, cy / n, cz / n);
            }
            SetScanWorld(scanXf.Then(d));
            Rebuild3D();
            RefreshAll(true);
            SetStatus("Escaneo ajustado a mano (" + tag + " eje " + "XYZ"[axis] + ", " + step.ToString("0.##", CultureInfo.InvariantCulture) + ").");
        }

        void Contour_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || vol == null) return;
            RefreshAll(true);
        }

        async void ErrMap_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            if (ErrMapCheck.IsChecked == true && scanAligned && scanErrModel == null) await ComputeErrMapAsync();
            else Rebuild3D();
        }

        async Task ComputeErrMapAsync()
        {
            if (scanDisplay == null || boneMesh == null || boneMesh.T.Count == 0)
            {
                SetStatus("El mapa de error necesita el escaneo alineado y el hueso 3D generado.");
                return;
            }
            var disp = scanDisplay; var bm = boneMesh; var v = vol; double mHU = Num(MetalBox, 2500);
            try
            {
                SetStatus("Calculando mapa de error...");
                var err = await Task.Run(() => Rigid.Errors(disp, bm, v, mHU));
                if (!ReferenceEquals(disp, scanDisplay)) return;   // el escaneo cambió mientras tanto
                scanErrModel = MakeErrorModel(disp, err);
                double sum = 0; int cnt = 0;
                foreach (var x in err) if (x < 4f) { sum += x; cnt++; }
                SetStatus(cnt > 0 ? "Mapa de error listo. Distancia media al hueso donde hay superficie cercana: " + (sum / cnt).ToString("0.00") + " mm."
                                  : "Mapa de error listo (sin superficie cercana en el CBCT).");
                Rebuild3D();
            }
            catch (Exception ex) { SetStatus("No se pudo calcular el mapa de error: " + ex.Message); }
        }

        static GeometryModel3D MakeErrorModel(TriMesh m, float[] err)
        {
            var g = new MeshGeometry3D();
            var pts = new Point3DCollection(m.V.Count);
            var tc = new PointCollection(m.V.Count);
            for (int i = 0; i < m.V.Count; i++)
            {
                var v = m.V[i];
                pts.Add(new Point3D(v.X, v.Y, v.Z));
                tc.Add(new Point(Math.Min(1.0, err[i] / 2.0), 0.5));
            }
            g.Positions = pts;
            g.TextureCoordinates = tc;
            g.TriangleIndices = new Int32Collection(m.T);
            g.Freeze();
            var br = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            br.GradientStops.Add(new GradientStop(Color.FromRgb(60, 200, 80), 0.0));
            br.GradientStops.Add(new GradientStop(Color.FromRgb(240, 220, 60), 0.5));
            br.GradientStops.Add(new GradientStop(Color.FromRgb(230, 50, 50), 1.0));
            br.Freeze();
            var mat = new DiffuseMaterial(br);
            mat.Freeze();
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        // ---- ventanas, texto y retención ----
        void PickMode_Toggled(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            if (sender == WinToggle && WinToggle.IsChecked == true) TextToggle.IsChecked = false;
            if (sender == TextToggle && TextToggle.IsChecked == true) WinToggle.IsChecked = false;
            pickingWin = WinToggle.IsChecked == true;
            pickingText = TextToggle.IsChecked == true;
            if (pickingWin || pickingText)
            {
                LandmarkToggle.IsChecked = false; pickingLandmarks = false;
                Tabs.SelectedIndex = 0;
                if (guideModel == null) SetStatus("Primero generá la guía: las ventanas y el texto se ubican con clic sobre ella.");
                else SetStatus(pickingWin ? "Clic sobre la guía donde quieras una ventana de inspección." : "Clic sobre la guía donde quieras el texto grabado.");
            }
        }

        void PlaceOnGuide(Point3D p, Vector3D n, DependencyObject o)
        {
            var mv = o as ModelVisual3D;
            bool onGuide = guideVisual != null && (ReferenceEquals(o, guideVisual) || (mv != null && ReferenceEquals(mv.Content, guideModel)));
            if (!onGuide) { SetStatus("Hacé clic sobre la guía (celeste), no sobre otro objeto."); return; }
            var cam = View3D.Camera as ProjectionCamera;
            if (cam != null && Vector3D.DotProduct(n, cam.Position - p) < 0) n = -n;
            n.Normalize();
            if (pickingWin)
            {
                PushUndo();
                windows.Add(new GuideWindow { P = p, N = n, R = Math.Max(1, Num(WinRadius, 3)) });
                SetStatus("Ventanas: " + windows.Count + ". Volvé a generar la guía para aplicarlas.");
            }
            else if (pickingText)
            {
                string txt = (EngraveBox.Text ?? "").Trim();
                if (txt.Length == 0) { SetStatus("Escribí el texto a grabar."); return; }
                double hmm = Math.Max(2, Num(EngraveSize, 4));
                var t = BuildText(txt, hmm);
                t.P = p; t.N = n;
                guideText = t;
                SetStatus("Texto ubicado. Volvé a generar la guía para grabarlo.");
            }
            Rebuild3D();
        }

        static GuideText BuildText(string text, double heightMm)
        {
            var tf = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 48, Brushes.Black, 1.0);
            int w = Math.Max(4, Math.Min(2000, (int)Math.Ceiling(ft.Width) + 2));
            int h = Math.Max(4, (int)Math.Ceiling(ft.Height) + 2);
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawText(ft, new Point(1, 1));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var px = new byte[w * h * 4];
            rtb.CopyPixels(px, w * 4, 0);
            var mask = new bool[w, h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                    mask[i, j] = px[(j * w + i) * 4 + 3] > 128;
            return new GuideText { Text = text, Mask = mask, PxMm = heightMm / h };
        }

        void ClearWindows_Click(object sender, RoutedEventArgs e)
        {
            PushUndo();
            windows.Clear(); Rebuild3D();
            SetStatus("Ventanas borradas. Volvé a generar la guía.");
        }

        void ClearText_Click(object sender, RoutedEventArgs e)
        {
            guideText = null; Rebuild3D();
            SetStatus("Texto quitado. Volvé a generar la guía.");
        }

        NVec retBest; bool hasRetBest;

        /// <summary>Dirección de inserción (retiro) de la guía según la opción elegida.</summary>
        NVec InsertionAxis(List<ImplantItem> list, bool inf)
        {
            NVec axis = new NVec(0, 0, inf ? 1 : -1);
            int mode = InsertCombo.SelectedIndex;
            if (mode == 1)
            {
                double ax = 0, ay = 0, az = 0;
                foreach (var im in list) { ax -= im.Dir.X; ay -= im.Dir.Y; az -= im.Dir.Z; }
                var a = new NVec((float)ax, (float)ay, (float)az);
                if (a.Length() > 1e-4f) axis = NVec.Normalize(a);
            }
            else if (mode == 2 && hasRetBest) axis = retBest;
            return axis;
        }

        async void Retention_Click(object sender, RoutedEventArgs e)
        {
            if (!scanAligned || scanWorld == null) { MessageBox.Show(this, "El análisis de retención necesita un escaneo intraoral alineado."); return; }
            if (implants.Count == 0) { MessageBox.Show(this, "Colocá al menos un implante."); return; }
            var sc = scanWorld; var list = implants.ToList();
            bool inf = ArcadaCombo.SelectedIndex == 0;
            NVec axis = InsertionAxis(list, inf);
            try
            {
                IsEnabled = false;
                SetStatus("Analizando retención...");
                var cur = await Task.Run(() => Retention.Analyze(sc, list, axis, 10, 0.05, true));
                var best = await Task.Run(() => { double bp; var bd = Retention.BestDirection(sc, list, axis, 10, 0.05, out bp); return Tuple.Create(bd, bp); });
                retModel = cur.Red.T.Count > 0 ? MakeModel(ToGeometry(cur.Red), Colors.Red) : null;
                double dot = Math.Max(-1, Math.Min(1, NVec.Dot(NVec.Normalize(axis), NVec.Normalize(best.Item1))));
                double ang = Math.Acos(dot) * 180 / Math.PI;
                retBest = NVec.Normalize(best.Item1); hasRetBest = true;
                RetentionText.Text = "Socavado en la zona de los implantes (radio 10 mm): " + cur.Pct.ToString("0.0") + " % del área con la dirección elegida." +
                    (cur.Pct < 2 ? " Inserción prácticamente libre." : " Las zonas rojas del escaneo se oponen a la inserción.") +
                    "\nMejor dirección probada: " + best.Item2.ToString("0.0") + " % de socavado, inclinada " + ang.ToString("0") + "° respecto de la elegida" +
                    " (vector " + best.Item1.X.ToString("0.00") + "; " + best.Item1.Y.ToString("0.00") + "; " + best.Item1.Z.ToString("0.00") + ").";
                SetStatus("Retención analizada.");
                Rebuild3D();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo analizar la retención", MessageBoxButton.OK, MessageBoxImage.Warning); }
            finally { IsEnabled = true; }
        }

        async void GenGuide_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { MessageBox.Show(this, "Primero cargá un volumen."); return; }
            if (implants.Count == 0) { MessageBox.Show(this, "Colocá al menos un implante."); return; }
            var v = vol; var list = implants.ToList();
            bool inf = ArcadaCombo.SelectedIndex == 0;
            double thr = Num(ThrBox, 300), thick = Math.Max(1.5, Num(ThickBox, 3.0));
            try
            {
                IsEnabled = false;
                SetStatus("Generando guía quirúrgica...");
                Action<string> lg = s => Dispatcher.BeginInvoke(new Action(() => SetStatus(s)));
                GuideBuilder.Outline = ValidCurveOutline();
                var gp = CurrentGuideParams(thr, thick, Math.Max(0.05, Num(ClearBox, 0.2)));
                var scanW = (scanAligned && (gp == null || gp.UseScan)) ? scanWorld : null;
                double clear = Math.Max(0.05, Num(ClearBox, 0.2));
                var wl = windows.ToList(); var gt = guideText;
                NVec? rem = (BlockoutCheck.IsChecked == true && scanW != null) ? (NVec?)InsertionAxis(list, inf) : null;
                var m = await Task.Run(() => scanW != null ? GuideFromScan.Build(scanW, list, inf, thick, clear, lg, wl, gt, rem, gp != null ? gp.Coverage : 0) : GuideBuilder.Build(v, list, inf, thr, thick, lg, wl, gt, gp));
                guideMesh = m;
                FijarFirmaGuia();
                guideModel = MakeModel(ToGeometry(m), Color.FromArgb(255, 90, 200, 230));
                Rebuild3D();
                Tabs.SelectedIndex = 0;
                SetStatus("Guía lista (" + (m.T.Count / 3) + " triángulos). Podés exportarla desde Archivo → Exportar guía quirúrgica (STL).");
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Generar guía");
                MessageBox.Show(this, ex.Message, "No se pudo generar la guía", MessageBoxButton.OK, MessageBoxImage.Warning);
                SetStatus("Guía no generada.");
            }
            finally { IsEnabled = true; }
        }

        void ExportBone_Click(object sender, RoutedEventArgs e)
        {
            if (boneMesh == null || boneMesh.T.Count == 0) { MessageBox.Show(this, "Todavía no hay hueso 3D generado."); return; }
            var dlg = new SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = "hueso.stl" };
            if (dlg.ShowDialog(this) == true) { MeshTools.WriteStl(dlg.FileName, boneMesh, "Hueso ImplantPlan"); SetStatus("Exportado: " + dlg.FileName); }
        }

        void ExportGuide_Click(object sender, RoutedEventArgs e)
        { if (!ExigirGuiaVigente() || !ConfirmarSeguridad()) return;
            if (guideMesh == null) { MessageBox.Show(this, "Primero generá la guía quirúrgica."); return; }
            var dlg = new SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = "guia_quirurgica.stl" };
            if (dlg.ShowDialog(this) == true) { MeshTools.WriteStl(dlg.FileName, guideMesh, "Guia ImplantPlan"); SetStatus("Exportado: " + dlg.FileName); }
        }

        void ExportCrowns_Click(object sender, RoutedEventArgs e)
        {
            if (implants.Count == 0) { MessageBox.Show(this, "Primero colocá al menos un implante."); return; }
            var dlg = new SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = "dientes_virtuales.stl" };
            if (dlg.ShowDialog(this) == true)
            {
                MeshTools.WriteStl(dlg.FileName, Crown.BuildAll(implants, curve), "Dientes ImplantPlan");
                SetStatus("Exportado: " + dlg.FileName);
            }
        }

        void Crown_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready || updating) return;
            if (sel != null)
            {
                double md = Num(CrownMD, sel.CrownMD), vl = Num(CrownVL, sel.CrownVL), h = Num(CrownH, sel.CrownH);
                if (Math.Abs(md - sel.CrownMD) > 1e-9 || Math.Abs(vl - sel.CrownVL) > 1e-9 || Math.Abs(h - sel.CrownH) > 1e-9)
                {
                    PushUndo("crown");
                    sel.CrownMD = Math.Max(3, md); sel.CrownVL = Math.Max(3, vl); sel.CrownH = Math.Max(3, h);
                }
            }
            Rebuild3D();
        }

        void CrownAll_Click(object sender, RoutedEventArgs e)
        {
            if (sel == null) { SetStatus("Seleccioná un implante."); return; }
            PushUndo();
            foreach (var im in implants) { im.CrownMD = sel.CrownMD; im.CrownVL = sel.CrownVL; im.CrownH = sel.CrownH; }
            Rebuild3D();
            SetStatus("Medidas del diente aplicadas a todos los implantes.");
        }

        void Patient_Click(object sender, RoutedEventArgs e)
        {
            var w = new PatientWindow(patient) { Owner = this };
            if (w.ShowDialog() == true)
            {
                UpdateCaseInfo();
                SetStatus("Datos del paciente y profesional actualizados (se guardan en el plan y salen en el informe).");
            }
        }

        void ExportShot_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "PNG (*.png)|*.png", FileName = "plan.png" };
            if (dlg.ShowDialog(this) != true) return;
            var rtb = new RenderTargetBitmap((int)ViewsGrid.ActualWidth, (int)ViewsGrid.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(ViewsGrid);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(dlg.FileName)) enc.Save(fs);
            SetStatus("Captura guardada: " + dlg.FileName);
        }

        // =====================================================================
        //  Guardar / abrir plan
        // =====================================================================
        public class ImplantDto
        {
            public double Dia { get; set; }
            public double Len { get; set; }
            public double TiltX { get; set; }
            public double TiltY { get; set; }
            public bool Inferior { get; set; }
            public string Model { get; set; }
            public bool Tapered { get; set; }
            public double ApexRatio { get; set; } = 0.75;
            public double SleeveDia { get; set; }
            public string SleeveName { get; set; }
            public double SleeveInner { get; set; }
            public double SleeveOuter { get; set; }
            public double SleeveHeight { get; set; }
            public double CrownMD { get; set; } = 7;
            public double CrownVL { get; set; } = 8;
            public double CrownH { get; set; } = 10;
            public double X { get; set; }
            public double Y { get; set; }
            public double Z { get; set; }
        }

        public class PlanDto
        {
            public string VolumeFolder { get; set; }
            public double NerveDia { get; set; }
            public List<ImplantDto> Implants { get; set; } = new List<ImplantDto>();
            public List<double[]> Nerve { get; set; } = new List<double[]>();
            public List<double[]> Arch { get; set; } = new List<double[]>();
            public PatientInfo Patient { get; set; }
            public string ScanPath { get; set; }
            public double[] ScanR { get; set; }
            public double[] ScanT { get; set; }
            public List<double[]> Windows { get; set; } = new List<double[]>();
            public List<double[]> Mental { get; set; } = new List<double[]>();
            public List<double[]> GuideCurve { get; set; } = new List<double[]>();
            public bool GuideCurveClosed { get; set; }
            // etapa 2 (se agregan sin romper los planes viejos)
            public List<CavityDto> Cavities { get; set; } = new List<CavityDto>();
            public double[] Reduction { get; set; }          // punto (3) + normal hacia el hueso que se conserva (3)
            public string GuideType { get; set; }
        }

        public class CavityDto
        {
            public string Name { get; set; }
            public List<double[]> Seeds { get; set; } = new List<double[]>();
            public double Threshold { get; set; } = -400;
        }

        void SavePlan_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "Plan ImplantPlan (*.iplan)|*.iplan", FileName = "plan.iplan" };
            if (dlg.ShowDialog(this) != true) return;
            SavePlanTo(dlg.FileName);
        }

        PlanDto BuildPlan()
        {
            var plan = new PlanDto { VolumeFolder = volumeFolder, NerveDia = Num(NerveBox, 2.0) };
            foreach (var im in implants)
                plan.Implants.Add(new ImplantDto { Dia = im.Dia, Len = im.Len, TiltX = im.TiltX, TiltY = im.TiltY, Inferior = im.Inferior, Model = im.Model, Tapered = im.Tapered, ApexRatio = im.ApexRatio, SleeveDia = im.SleeveDia, SleeveName = im.SleeveName, SleeveInner = im.SleeveInner, SleeveOuter = im.SleeveOuter, SleeveHeight = im.SleeveHeight, CrownMD = im.CrownMD, CrownVL = im.CrownVL, CrownH = im.CrownH, X = im.Head.X, Y = im.Head.Y, Z = im.Head.Z });
            foreach (var p in nerve) plan.Nerve.Add(new[] { p.X, p.Y, p.Z });
            foreach (var p in arch) plan.Arch.Add(new[] { p.X, p.Y, p.Z });
            foreach (var p in mentals) plan.Mental.Add(new[] { p.X, p.Y, p.Z });
            foreach (var p in guidePoly) plan.GuideCurve.Add(new[] { p.X, p.Y, p.Z });
            plan.GuideCurveClosed = guidePolyClosed;
            plan.Patient = patient;
            foreach (var w in windows) plan.Windows.Add(new[] { w.P.X, w.P.Y, w.P.Z, w.N.X, w.N.Y, w.N.Z, w.R });
            if (scanAligned && scanXf != null && !string.IsNullOrEmpty(scanPath))
            {
                plan.ScanPath = scanPath;
                plan.ScanR = new double[9];
                for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) plan.ScanR[i * 3 + j] = scanXf.R[i, j];
                plan.ScanT = (double[])scanXf.T.Clone();
            }
            FillPlanningState(plan);
            return plan;
        }

        void SavePlanTo(string planFile)
        {
            var plan = BuildPlan();
            File.WriteAllText(planFile, JsonSerializer.Serialize(plan, new JsonSerializerOptions { WriteIndented = true }));
            SetStatus("Plan guardado: " + planFile);
        }

        async void OpenPlan_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Plan ImplantPlan (*.iplan)|*.iplan" };
            if (dlg.ShowDialog(this) != true || !ConfirmarReemplazo()) return;
            await OpenPlanFile(dlg.FileName);
        }

        async Task OpenPlanFile(string path)
        {
            try
            {
                var plan = JsonSerializer.Deserialize<PlanDto>(File.ReadAllText(path));
                if (plan == null) throw new Exception("Archivo de plan vacío.");
                await ApplyPlan(plan, path, null);
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Abrir plan"); MessageBox.Show(this, ex.Message, "No se pudo abrir el plan", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        /// <summary>Aplica un plan ya leído (de un .iplan o de un .bsproj). 'embeddedScan' es el escaneo guardado dentro de un .bsproj (null = leerlo del disco). Devuelve false si no se pudo aplicar.</summary>
        async Task<bool> ApplyPlan(PlanDto plan, string label, TriMesh embeddedScan)
        {
            {
                if (plan.VolumeFolder == "DEMO") { if (vol == null || volumeFolder != "DEMO") await LoadDemoAsync(); }
                else if (!string.IsNullOrEmpty(plan.VolumeFolder) && Directory.Exists(plan.VolumeFolder) && (vol == null || volumeFolder != plan.VolumeFolder))
                    await LoadDicomAsync(plan.VolumeFolder);
                if (vol == null) { MessageBox.Show(this, "No se encontró la carpeta DICOM del plan. Abrí el volumen primero y luego el plan."); return false; }

                implants.Clear(); nerve.Clear(); arch.Clear(); sel = null; ResetPhase2();
                foreach (var d in plan.Implants)
                    implants.Add(new ImplantItem { Dia = d.Dia, Len = d.Len, TiltX = d.TiltX, TiltY = d.TiltY, Inferior = d.Inferior, Model = string.IsNullOrEmpty(d.Model) ? "Genérico – Cilíndrico" : d.Model, Tapered = d.Tapered, ApexRatio = d.ApexRatio > 0 ? d.ApexRatio : 0.75, SleeveDia = d.SleeveDia, SleeveName = string.IsNullOrEmpty(d.SleeveName) ? "Automático (diámetro del implante + 0,6)" : d.SleeveName, SleeveInner = d.SleeveInner, SleeveOuter = d.SleeveOuter, SleeveHeight = d.SleeveHeight, CrownMD = d.CrownMD, CrownVL = d.CrownVL, CrownH = d.CrownH, Head = new Point3D(d.X, d.Y, d.Z) });
                foreach (var p in plan.Nerve) nerve.Add(new Point3D(p[0], p[1], p[2]));
                foreach (var p in plan.Arch) arch.Add(new Point3D(p[0], p[1], p[2]));
                if (plan.Mental != null) foreach (var p in plan.Mental) mentals.Add(new Point3D(p[0], p[1], p[2]));
                if (plan.GuideCurve != null) foreach (var p in plan.GuideCurve) guidePoly.Add(new Point3D(p[0], p[1], p[2]));
                guidePolyClosed = plan.GuideCurveClosed && guidePoly.Count >= 3;
                patient = plan.Patient ?? new PatientInfo();
                UpdateCaseInfo();
                windows.Clear();
                if (plan.Windows != null)
                    foreach (var w in plan.Windows)
                        if (w != null && w.Length >= 7) windows.Add(new GuideWindow { P = new Point3D(w[0], w[1], w[2]), N = new Vector3D(w[3], w[4], w[5]), R = w[6] });
                guideText = null; guideMesh = null; guideModel = null;
                string scanMsg = "";
                if (!string.IsNullOrEmpty(plan.ScanPath) && plan.ScanR != null && plan.ScanR.Length == 9 && plan.ScanT != null && plan.ScanT.Length == 3)
                {
                    if (embeddedScan != null || File.Exists(plan.ScanPath))
                    {
                        try
                        {
                            var sp = plan.ScanPath;
                            scanOrig = embeddedScan ?? await Task.Run(() => ScanReader.Read(sp));
                            scanPath = sp;
                            var xf0 = new RigidTransform();
                            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) xf0.R[i, j] = plan.ScanR[i * 3 + j];
                            xf0.T = (double[])plan.ScanT.Clone();
                            SetScanWorld(xf0);
                            scanMsg = " Escaneo restaurado.";
                        }
                        catch (Exception exs) { ErrorLog.Add(exs, "Abrir plan: escaneo"); scanMsg = " No se pudo leer el escaneo guardado."; }
                    }
                    else scanMsg = " No se encontró el archivo del escaneo: " + plan.ScanPath;
                }
                if (plan.NerveDia > 0) NerveBox.Text = plan.NerveDia.ToString("0.0#", CultureInfo.InvariantCulture);
                if (implants.Count > 0) sel = implants[0];
                curve = arch.Count >= 2 ? ArchCurve.Build(arch) : null;
                panoDirty = true; hasFrame = false;
                RefreshImplantList(); UpdateSelectionControls();
                ResetUndo();
                RefreshAll(false); Rebuild3D();
                await RestorePlanningState(plan);
                SetStatus("Plan abierto: " + label + scanMsg);
                return true;
            }
        }

        // =====================================================================
        //  Menú
        // =====================================================================
        void Exit_Click(object sender, RoutedEventArgs e) { Close(); }

        void About_Click(object sender, RoutedEventArgs e)
        {
            var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            MessageBox.Show(this,
                "Blewsky v" + ver.Major + "." + ver.Minor + "." + ver.Build + " — planificación 3D de implantes.\n" +
                (AppPaths.Portable ? "Modo portable. " : "Versión instalada. ") + "Datos de usuario (catálogo, manguitos, modelos STL): " + AppPaths.DataDir + "\n\n" +
                "Flujo de trabajo:\n" +
                "1. Archivo → Abrir carpeta DICOM (o caso de demostración).\n" +
                "2. Herramienta \"Marcar arco\": clics en la vista axial siguiendo la cresta.\n" +
                "3. Herramienta \"Nervio\": clics sobre el conducto (o detección semiautomática entre dos puntos).\n" +
                "4. Herramienta \"Implante\": clic para ubicar la plataforma; ajustá modelo, medidas e inclinación.\n" +
                "5. Revisá distancias en \"Seguridad\", importá el escaneo intraoral si lo tenés y generá la guía (STL).\n" +
                "6. Archivo → Exportar informe (PDF).\n\n" +
                "AVISO: " + Legal.MedicalNotice + "\n" + Legal.DevNotice + " " +
                "No lo uses para decidir ni fabricar guías para pacientes reales sin verificación independiente.\n\n" +
                "Blewsky es software libre (licencia MIT, archivo LICENSE) y se ofrece sin garantía. Licencias de terceros: Ayuda → Licencia y avisos de terceros.",
                "Acerca de Blewsky", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
