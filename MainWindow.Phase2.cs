using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;
using Microsoft.Win32;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        // ------------------------------------------------------------------
        //  Estado de la fase 2
        // ------------------------------------------------------------------
        readonly List<Point3D> mentals = new List<Point3D>();     // agujeros mentonianos marcados
        readonly List<Point3D> guidePoly = new List<Point3D>();   // curva (contorno) de la guía, en el plano axial
        bool guidePolyClosed;
        int curveDrag = -1;

        void ResetPhase2()
        {
            mentals.Clear(); guidePoly.Clear(); guidePolyClosed = false; curveDrag = -1;
            ResetTeeth();
        }

        // ------------------------------------------------------------------
        //  1) Agujero mentoniano semiautomático
        // ------------------------------------------------------------------
        /// <summary>Ajusta un punto marcado a la cavidad cercana mejor rodeada de hueso: el conducto / agujero está
        /// casi rodeado de hueso, mientras que el tejido blando externo solo lo está de un lado.</summary>
        Point3D RefineForamen(Point3D c, out bool found)
        {
            double thr = Num(ThrBox, 300);
            const double R = 6.0;
            double step = Math.Max(0.5, Math.Min(vol.Sx, Math.Min(vol.Sy, vol.Sz)));
            var dirs = new List<Vector3D>();
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (dx == 0 && dy == 0 && dz == 0) continue;
                        var d = new Vector3D(dx, dy, dz); d.Normalize(); dirs.Add(d);
                    }
            double bestScore = double.MinValue, bestEnc = 0;
            Point3D best = c;
            for (double x = -R; x <= R; x += step)
                for (double y = -R; y <= R; y += step)
                    for (double z = -R; z <= R; z += step)
                    {
                        double dist = Math.Sqrt(x * x + y * y + z * z);
                        if (dist > R) continue;
                        var p = new Point3D(c.X + x, c.Y + y, c.Z + z);
                        if (vol.Sample(p.X, p.Y, p.Z) >= thr) continue;
                        int hits = 0;
                        foreach (var d in dirs)
                        {
                            for (double t = 1.0; t <= 3.5; t += 0.5)
                            {
                                if (vol.Sample(p.X + d.X * t, p.Y + d.Y * t, p.Z + d.Z * t) >= thr) { hits++; break; }
                            }
                        }
                        double enc = (double)hits / dirs.Count;
                        double score = enc - 0.02 * dist;
                        if (score > bestScore) { bestScore = score; bestEnc = enc; best = p; }
                    }
            found = bestEnc >= 0.55;
            return found ? best : c;
        }

        void HandleMentalPick(Point3D P, bool fromCross)
        {
            bool found;
            var q = RefineForamen(P, out found);
            int near = -1;
            for (int i = 0; i < mentals.Count; i++) if ((mentals[i] - q).Length < 6) near = i;
            if (near >= 0) mentals[near] = q;
            else { if (mentals.Count >= 4) mentals.RemoveAt(0); mentals.Add(q); }
            SetStatus(found
                ? "Agujero mentoniano ajustado a la cavidad más cercana. Verificalo en los cortes: es una ayuda, no un reemplazo del criterio clínico."
                : "No se encontró una cavidad clara cerca del clic: se marcó el punto tal cual. Probá hacer clic más cerca del agujero.");
            SetCross(q, fromCross);
            Rebuild3D();
        }

        void MentalAsNerveStart_Click(object sender, RoutedEventArgs e)
        {
            if (mentals.Count == 0) { SetStatus("Primero marcá el agujero mentoniano (herramienta Mentoniano)."); return; }
            var m = mentals.OrderBy(p => nerve.Count > 0 ? (p - nerve[0]).Length : 0).First();
            PushUndo();
            nerve.Insert(0, m);
            RefreshAll(true); Rebuild3D();
            SetStatus("El agujero mentoniano pasó a ser el primer punto del nervio. Sumá el otro extremo y usá el trazado semiautomático.");
        }

        void ClearMentals_Click(object sender, RoutedEventArgs e)
        {
            mentals.Clear();
            if (vol != null) RefreshAll(true);
            Rebuild3D();
        }

        // ------------------------------------------------------------------
        //  2) Curva (contorno) de la guía
        // ------------------------------------------------------------------
        void HandleCurvePick(SliceView v, Point3D P)
        {
            if (v != AxialView) { SetStatus("La curva de la guía se dibuja en la vista axial."); return; }
            double tol = 8.0 / Math.Max(0.1, v.Scale);
            int hit = -1; double hd = double.MaxValue;
            for (int i = 0; i < guidePoly.Count; i++)
            {
                double d = Math.Sqrt(Math.Pow(guidePoly[i].X - P.X, 2) + Math.Pow(guidePoly[i].Y - P.Y, 2));
                if (d < tol && d < hd) { hd = d; hit = i; }
            }
            if (hit >= 0)
            {
                if (!guidePolyClosed && hit == 0 && guidePoly.Count >= 3)
                {
                    guidePolyClosed = true;
                    SetStatus("Curva cerrada. Arrastrá los puntos para editarla o hacé clic sobre un lado para sumar uno.");
                }
                else curveDrag = hit;
            }
            else if (guidePolyClosed)
            {
                int seg = -1; double sd = double.MaxValue;
                for (int i = 0; i < guidePoly.Count; i++)
                {
                    var a = guidePoly[i]; var b = guidePoly[(i + 1) % guidePoly.Count];
                    double d = DistToSegment(P.X, P.Y, a.X, a.Y, b.X, b.Y);
                    if (d < sd) { sd = d; seg = i; }
                }
                if (seg >= 0 && sd < tol * 1.5)
                {
                    guidePoly.Insert(seg + 1, new Point3D(P.X, P.Y, guidePoly[seg].Z));
                    curveDrag = seg + 1;
                }
                else SetStatus("Arrastrá un punto para moverlo o hacé clic sobre un lado de la curva para agregar otro.");
            }
            else
            {
                double z = implants.Count > 0 ? implants.Average(i => i.Head.Z) : P.Z;
                guidePoly.Add(new Point3D(P.X, P.Y, z));
                SetStatus(guidePoly.Count < 3 ? "Seguí marcando el contorno de la guía." : "Para cerrar la curva hacé clic sobre el primer punto (o usá el botón Cerrar curva).");
            }
            RefreshAll(true); Rebuild3D();
        }

        static double DistToSegment(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
            double t = l2 < 1e-9 ? 0 : ((px - ax) * dx + (py - ay) * dy) / l2;
            t = Math.Max(0, Math.Min(1, t));
            double cx = ax + t * dx, cy = ay + t * dy;
            return Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
        }

        void CurveDraw_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { SetStatus("Primero cargá un volumen."); return; }
            SelectTool(Tool.GuideCurve);
            SetStatus(guidePolyClosed ? "Curva cerrada: arrastrá puntos para editarla." : "Hacé clic en la vista axial para marcar el contorno de la guía.");
        }

        void CurveClose_Click(object sender, RoutedEventArgs e)
        {
            if (guidePoly.Count < 3) { SetStatus("Hacen falta al menos 3 puntos para cerrar la curva."); return; }
            guidePolyClosed = true;
            RefreshAll(true); Rebuild3D();
        }

        void CurveClear_Click(object sender, RoutedEventArgs e)
        {
            guidePoly.Clear(); guidePolyClosed = false; curveDrag = -1;
            if (vol != null) RefreshAll(true);
            Rebuild3D();
        }

        void CurveAuto_Click(object sender, RoutedEventArgs e)
        {
            if (implants.Count == 0) { SetStatus("Primero colocá al menos un implante."); return; }
            const double margin = 10;
            var pts = new List<double[]>();
            foreach (var im in implants)
                for (int a = 0; a < 360; a += 20)
                    pts.Add(new[] { im.Head.X + margin * Math.Cos(a * Math.PI / 180), im.Head.Y + margin * Math.Sin(a * Math.PI / 180) });
            var hull = Hull(pts);
            double z = implants.Average(i => i.Head.Z);
            guidePoly.Clear();
            foreach (var h in hull) guidePoly.Add(new Point3D(h[0], h[1], z));
            guidePolyClosed = true;
            SetStatus("Curva automática alrededor de los implantes. Podés editarla con la herramienta Curva guía.");
            if (vol != null) RefreshAll(true);
            Rebuild3D();
        }

        static List<double[]> Hull(List<double[]> pts)
        {
            var p = pts.OrderBy(a => a[0]).ThenBy(a => a[1]).ToList();
            if (p.Count < 3) return p;
            Func<double[], double[], double[], double> cross = (o, a, b) => (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0]);
            var h = new List<double[]>();
            foreach (var q in p) { while (h.Count >= 2 && cross(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
            int lower = h.Count + 1;
            for (int i = p.Count - 2; i >= 0; i--) { var q = p[i]; while (h.Count >= lower && cross(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
            h.RemoveAt(h.Count - 1);
            return h;
        }

        /// <summary>Contorno a usar al generar la guía (null = sin contorno).</summary>
        List<double[]> ValidCurveOutline()
        {
            if (!guidePolyClosed || guidePoly.Count < 3) return null;
            var poly = guidePoly.Select(p => new[] { p.X, p.Y }).ToList();
            foreach (var im in implants)
            {
                if (!PointInPoly(im.Head.X, im.Head.Y, poly))
                {
                    MessageBox.Show(this, "Hay implantes fuera de la curva de la guía: se genera la guía sin usar la curva. Editá la curva para que los incluya.", "Curva de la guía", MessageBoxButton.OK, MessageBoxImage.Information);
                    return null;
                }
            }
            return poly;
        }

        static bool PointInPoly(double px, double py, List<double[]> poly)
        {
            bool ins = false; int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
                if (((poly[i][1] > py) != (poly[j][1] > py)) && (px < (poly[j][0] - poly[i][0]) * (py - poly[i][1]) / (poly[j][1] - poly[i][1]) + poly[i][0])) ins = !ins;
            return ins;
        }

        // ------------------------------------------------------------------
        //  Dibujo (cortes y 3D)
        // ------------------------------------------------------------------
        void DrawPhase2Overlay(SliceView v)
        {
            DrawRotTrace(v);
            foreach (var m in mentals)
            {
                var a = v.Proj(m);
                if (Math.Abs(a.d) < 3)
                {
                    v.Ring(a.u, a.v, 9, Brushes.Yellow, 0.95);
                    v.Dot(a.u, a.v, 2.5, Brushes.Yellow, Brushes.Black);
                }
            }
            if (v == AxialView && guidePoly.Count > 0)
            {
                int n = guidePoly.Count;
                for (int i = 0; i + 1 < n; i++) v.Line(guidePoly[i].X, guidePoly[i].Y, guidePoly[i + 1].X, guidePoly[i + 1].Y, Brushes.Orchid, 2, 0.95);
                if (guidePolyClosed && n >= 3) v.Line(guidePoly[n - 1].X, guidePoly[n - 1].Y, guidePoly[0].X, guidePoly[0].Y, Brushes.Orchid, 2, 0.95);
                for (int i = 0; i < n; i++) v.Dot(guidePoly[i].X, guidePoly[i].Y, i == 0 ? 5 : 3.5, i == 0 ? Brushes.White : Brushes.Orchid, Brushes.Black);
            }
        }

        void AddPhase2Models()
        {
            AddTeethModels();
            foreach (var m in mentals)
                View3D.Children.Add(new SphereVisual3D { Center = m, Radius = 1.4, Fill = Brushes.Yellow });
            int n = guidePoly.Count;
            if (n >= 2)
            {
                var pts = new Point3DCollection();
                for (int i = 0; i + 1 < n; i++) { pts.Add(guidePoly[i]); pts.Add(guidePoly[i + 1]); }
                if (guidePolyClosed && n >= 3) { pts.Add(guidePoly[n - 1]); pts.Add(guidePoly[0]); }
                View3D.Children.Add(new LinesVisual3D { Points = pts, Color = Colors.Orchid, Thickness = 2.5 });
            }
        }

        // ------------------------------------------------------------------
        //  3) TC del modelo / prótesis con marcadores
        // ------------------------------------------------------------------
        async void ImpressionCt_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { MessageBox.Show(this, "Primero cargá la tomografía del paciente."); return; }
            var opt = new ImpressionCtWindow(Num(MetalBox, 2500)) { Owner = this };
            if (opt.ShowDialog() != true) return;
            try
            {
                IsEnabled = false;
                SetStatus("Leyendo la TC del modelo...");
                var v1 = vol;
                var v2 = await Task.Run(() => DicomLoader.Load(opt.Folder, s => Dispatcher.BeginInvoke(new Action(() => SetStatus(s)))));
                double mh = opt.MarkerHU, sh = opt.SurfaceHU;
                SetStatus("Buscando marcadores en las dos tomografías...");
                var res = await Task.Run(() =>
                {
                    var P = MarkerTools.Find(v1, mh);
                    var Q = MarkerTools.Find(v2, mh);
                    int inl; double rms;
                    var xf = MarkerTools.Match(Q, P, out inl, out rms);
                    return new { xf, nP = P.Count, nQ = Q.Count, inl, rms };
                });
                if (res.xf == null)
                {
                    MessageBox.Show(this, "No se pudieron emparejar al menos 3 marcadores.\nMarcadores encontrados: " + res.nP + " en el paciente y " + res.nQ + " en el modelo.\nProbá con otro umbral de marcadores.", "Alineación por marcadores", MessageBoxButton.OK, MessageBoxImage.Warning);
                    SetStatus("No se pudo alinear por marcadores.");
                    return;
                }
                SetStatus("Generando la superficie del modelo...");
                var mesh = await Task.Run(() => MeshTools.BoneMesh(v2, sh));
                if (mesh.T.Count == 0) { MessageBox.Show(this, "No se generó superficie con ese umbral. Probá con otro valor."); return; }
                string stl = Path.Combine(AppPaths.DataDir, "tc-modelo.stl");
                try { Directory.CreateDirectory(AppPaths.DataDir); MeshTools.WriteStl(stl, mesh, "TC del modelo"); } catch (Exception) { stl = null; }

                scanOrig = mesh; scanPath = stl; segData = null;
                scanWorld = null; scanModel = null; scanAligned = false; landmarks.Clear();
                scanXf = null; scanIndex = null; scanDisplay = null; scanErrModel = null; retModel = null;
                LandmarkToggle.IsChecked = false;
                SetScanWorld(res.xf);
                ScanStatus.Text = "TC del modelo alineada por " + res.inl + " marcadores (error medio " + res.rms.ToString("0.00") + " mm). Verificá en el 3D que calce sobre los dientes.";
                SetStatus("TC del modelo alineada (" + res.inl + " marcadores, error " + res.rms.ToString("0.00") + " mm).");
                Rebuild3D();
                if (vol != null) RefreshAll(true);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo importar la TC del modelo", MessageBoxButton.OK, MessageBoxImage.Error); }
            finally { IsEnabled = true; }
        }

        // ------------------------------------------------------------------
        //  4) Finalizar caso: plan + guía + informe + pedido de piezas en una carpeta
        // ------------------------------------------------------------------
        static string SafeName(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s ?? "") sb.Append(char.IsLetterOrDigit(ch) || ch == ' ' || ch == '-' || ch == '_' ? ch : '_');
            return sb.ToString().Trim();
        }

        void FinishCase_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { MessageBox.Show(this, "Primero cargá un volumen."); return; }
            var dlg = new OpenFolderDialog { Title = "Carpeta donde guardar el caso (se crea una subcarpeta)" };
            if (dlg.ShowDialog(this) != true) return;
            string baseName = string.IsNullOrWhiteSpace(patient.Name) ? "caso" : SafeName(patient.Name);
            string dir = Path.Combine(dlg.FolderName, baseName + "_" + DateTime.Now.ToString("yyyyMMdd-HHmm"));
            var done = new List<string>();
            try
            {
                Directory.CreateDirectory(dir);
                SavePlanTo(Path.Combine(dir, "plan.iplan")); done.Add("plan.iplan");
                if (guideMesh != null) { MeshTools.WriteStl(Path.Combine(dir, "guia_quirurgica.stl"), guideMesh, "Guia Blewsky"); done.Add("guia_quirurgica.stl"); }
                if (implants.Count > 0) { MeshTools.WriteStl(Path.Combine(dir, "dientes_virtuales.stl"), Crown.BuildAll(implants, curve), "Dientes Blewsky"); done.Add("dientes_virtuales.stl"); }
                ExportReportTo(Path.Combine(dir, "informe.pdf")); done.Add("informe.pdf");
                File.WriteAllText(Path.Combine(dir, "pedido_piezas.txt"), BuildPartsOrder(), new UTF8Encoding(true)); done.Add("pedido_piezas.txt");
                SetStatus("Caso guardado en: " + dir);
                MessageBox.Show(this, "Caso guardado en:\n" + dir + "\n\nArchivos: " + string.Join(", ", done) + (guideMesh == null ? "\n\n(Todavía no se generó la guía, por eso no hay STL de la guía.)" : ""), "Caso guardado");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo guardar el caso", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        string BuildPartsOrder()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.AppendLine("PEDIDO DE PIEZAS - Blewsky");
            sb.AppendLine("Fecha: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            if (!string.IsNullOrWhiteSpace(patient.Name)) sb.AppendLine("Paciente: " + patient.Name);
            if (!string.IsNullOrWhiteSpace(patient.Professional)) sb.AppendLine("Profesional: " + patient.Professional + (string.IsNullOrWhiteSpace(patient.License) ? "" : " (Mat. " + patient.License + ")"));
            if (!string.IsNullOrWhiteSpace(patient.Clinic)) sb.AppendLine("Consultorio: " + patient.Clinic);
            sb.AppendLine();
            sb.AppendLine("IMPLANTES (" + implants.Count + ")");
            int n = 1;
            foreach (var im in implants)
                sb.AppendLine(n++ + ". " + im.Model + "  Ø" + im.Dia.ToString("0.##", inv) + " x " + im.Len.ToString("0.#", inv) + " mm  (" + (im.Inferior ? "mandíbula" : "maxilar") + ")  manguito: " + im.SleeveName);
            sb.AppendLine();
            sb.AppendLine("RESUMEN POR MEDIDA");
            foreach (var g in implants.GroupBy(i => i.Model + "  Ø" + i.Dia.ToString("0.##", inv) + " x " + i.Len.ToString("0.#", inv) + " mm").OrderBy(x => x.Key))
                sb.AppendLine("  " + g.Count() + " x " + g.Key);
            sb.AppendLine();
            sb.AppendLine("MANGUITOS");
            foreach (var g in implants.GroupBy(i => i.SleeveName).OrderBy(x => x.Key))
                sb.AppendLine("  " + g.Count() + " x " + g.Key);
            sb.AppendLine();
            sb.AppendLine("GUÍA: " + (guideMesh != null ? "guia_quirurgica.stl (generada)" : "todavía no generada"));
            if (!string.IsNullOrWhiteSpace(patient.Notes)) { sb.AppendLine(); sb.AppendLine("OBSERVACIONES: " + patient.Notes); }
            sb.AppendLine();
            sb.AppendLine("Importante: las medidas del catálogo son orientativas. Confirmá cada pieza con el catálogo vigente del fabricante antes de pedirla.");
            return sb.ToString();
        }
    }
}
