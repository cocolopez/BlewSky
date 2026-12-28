using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace ImplantPlan
{
    /// <summary>Un diente numerado con sus medidas (coordenadas del escaneo; las dos arcadas tienen que estar en el mismo sistema, en oclusión).</summary>
    public sealed class OrthoTooth
    {
        public int Fdi, Label;
        public Vector3 Center, Tip;
        public double MdWidth, VlWidth, Height;
    }

    public sealed class SpaceAnalysis
    {
        public bool Computed;
        public double Available, Required;
        public double Discrepancy { get { return Available - Required; } }
        public int TeethUsed;
        public double ArchAxisX;      // eje de simetría de la forma de arcada (mm, sobre el eje "derecha del paciente")
        public List<string> Notes = new List<string>();
        public string Category
        {
            get
            {
                if (!Computed) return "no calculado";
                double d = Discrepancy;
                if (d >= 2) return "espacios (" + d.ToString("0.0", CultureInfo.GetCultureInfo("es-AR")) + " mm de sobra)";
                if (d > -1) return "sin discrepancia significativa";
                if (d > -4) return "apiñamiento leve";
                if (d > -7) return "apiñamiento moderado";
                return "apiñamiento severo";
            }
        }
    }

    public sealed class OrthoResult
    {
        public List<OrthoTooth> Upper = new List<OrthoTooth>(), Lower = new List<OrthoTooth>();
        public double? BoltonAnterior, BoltonOverall;
        public string BoltonAnteriorNote = "", BoltonOverallNote = "";
        public double? Overjet, Overbite;
        public double? UpperMidlineOffset, LowerMidlineOffset, MidlineDiscrepancy;
        public double? IntercanineUpper, IntercanineLower, IntermolarUpper, IntermolarLower;
        public SpaceAnalysis UpperSpace = new SpaceAnalysis(), LowerSpace = new SpaceAnalysis();
        public List<string> Notes = new List<string>();

        static string F(double v) { return v.ToString("0.0", CultureInfo.GetCultureInfo("es-AR")); }
        static string F(double? v) { return v.HasValue ? F(v.Value) : "—"; }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("ANÁLISIS ORTODÓNCICO (a partir de los escaneos)");
            sb.AppendLine("Valores orientativos: no reemplazan la medición clínica ni el criterio del profesional.");
            sb.AppendLine();
            Action<string, List<OrthoTooth>> table = (name, list) =>
            {
                sb.AppendLine(name + ":");
                if (list.Count == 0) { sb.AppendLine("  (sin dientes numerados)"); return; }
                foreach (var t in list.OrderBy(x => x.Fdi))
                    sb.AppendLine("  " + t.Fdi + "   MD " + F(t.MdWidth) + "   VL " + F(t.VlWidth) + "   alto " + F(t.Height) + " mm");
            };
            table("Arcada superior (ancho mesiodistal MD, vestibulolingual VL, altura de corona)", Upper);
            table("Arcada inferior", Lower);
            sb.AppendLine();
            sb.AppendLine("Relación de Bolton (referencia: anterior 77,2 ± 1,65 %; total 91,3 ± 1,91 %)");
            sb.AppendLine("  Anterior (13–23 / 33–43): " + (BoltonAnterior.HasValue ? F(BoltonAnterior.Value) + " %   " + BoltonAnteriorNote : "no calculable   " + BoltonAnteriorNote));
            sb.AppendLine("  Total (16–26 / 36–46): " + (BoltonOverall.HasValue ? F(BoltonOverall.Value) + " %   " + BoltonOverallNote : "no calculable   " + BoltonOverallNote));
            sb.AppendLine();
            Action<string, SpaceAnalysis> space = (name, s) =>
            {
                sb.AppendLine("Análisis de espacio, " + name + ":");
                if (!s.Computed) { sb.AppendLine("  no calculable. " + string.Join(" ", s.Notes)); return; }
                sb.AppendLine("  Espacio disponible " + F(s.Available) + " mm   requerido " + F(s.Required) + " mm   discrepancia " + F(s.Discrepancy) + " mm → " + s.Category);
                foreach (var n in s.Notes) sb.AppendLine("  · " + n);
            };
            space("arcada superior", UpperSpace); space("arcada inferior", LowerSpace);
            sb.AppendLine();
            sb.AppendLine("Relación entre arcadas (con las arcadas en oclusión):");
            sb.AppendLine("  Resalte (overjet): " + F(Overjet) + " mm   Sobremordida (overbite): " + F(Overbite) + " mm   (referencia aproximada 2–3 mm)");
            sb.AppendLine("  Línea media superior respecto del eje de su arcada: " + F(UpperMidlineOffset) + " mm   inferior: " + F(LowerMidlineOffset) + " mm   diferencia superior − inferior: " + F(MidlineDiscrepancy) + " mm (+ = hacia la derecha del paciente)");
            sb.AppendLine("  Ancho intercanino (entre puntas) superior " + F(IntercanineUpper) + " mm, inferior " + F(IntercanineLower) + " mm");
            sb.AppendLine("  Ancho intermolar (entre centros de las coronas de los primeros molares) superior " + F(IntermolarUpper) + " mm, inferior " + F(IntermolarLower) + " mm");
            if (Notes.Count > 0) { sb.AppendLine(); sb.AppendLine("Observaciones:"); foreach (var n in Notes) sb.AppendLine("  · " + n); }
            return sb.ToString();
        }
    }

    public static class OrthoAnalyzer
    {
        static readonly int[] BoltonAntUpper = { 13, 12, 11, 21, 22, 23 }, BoltonAntLower = { 33, 32, 31, 41, 42, 43 };
        static readonly int[] BoltonAllUpper = { 16, 15, 14, 13, 12, 11, 21, 22, 23, 24, 25, 26 }, BoltonAllLower = { 36, 35, 34, 33, 32, 31, 41, 42, 43, 44, 45, 46 };
        static readonly int[] RequiredUpper = { 15, 14, 13, 12, 11, 21, 22, 23, 24, 25 }, RequiredLower = { 45, 44, 43, 42, 41, 31, 32, 33, 34, 35 };

        /// <summary>Mide cada diente numerado de una segmentación (coordenadas de la malla).</summary>
        public static List<OrthoTooth> FromSegmentation(TriMesh mesh, SegmentationData seg)
        {
            var g = new MeshGraph(mesh);
            var res = new List<OrthoTooth>();
            var info = seg.Teeth.Where(t => t.Fdi > 0).ToList();
            if (info.Count == 0) return res;
            var c = Vector3.Zero; int n = 0;
            foreach (var t in info)
            {
                var sum = Vector3.Zero; int k = 0;
                for (int i = 0; i < seg.VertexLabels.Length; i++) if (seg.VertexLabels[i] == t.Label) { sum += mesh.V[i]; k++; }
                if (k > 0) { c += sum / k; n++; }
            }
            if (n > 0) c /= n;
            foreach (var t in info)
            {
                var m = ToothSegmentation.Measure(g, seg.VertexLabels, t.Label, seg.Occlusal, c);
                if (m.Vertices < 20) continue;
                res.Add(new OrthoTooth { Fdi = t.Fdi, Label = t.Label, Center = m.Center, Tip = m.Tip, MdWidth = m.MdWidth, VlWidth = m.VlWidth, Height = m.Height });
            }
            return res;
        }

        static OrthoTooth Find(IList<OrthoTooth> l, int fdi) { return l.FirstOrDefault(t => t.Fdi == fdi); }

        /// <summary>
        /// Análisis completo a partir de los dientes medidos de las dos arcadas. 'frame': Up = de la mandíbula hacia el maxilar, Anterior = hacia adelante.
        /// Las dos arcadas deben estar en el mismo sistema de coordenadas y en oclusión (como salen de un escaneo con registro de mordida).
        /// </summary>
        public static OrthoResult Analyze(IList<OrthoTooth> upper, IList<OrthoTooth> lower, OcclusalFrame frame)
        {
            var r = new OrthoResult { Upper = upper.ToList(), Lower = lower.ToList() };
            var up = Vector3.Normalize(frame.Up);
            var ant = Vector3.Normalize(frame.Anterior - up * Vector3.Dot(frame.Anterior, up));
            var right = Vector3.Normalize(Vector3.Cross(ant, up));
            var all = upper.Concat(lower).ToList();
            if (all.Count == 0) { r.Notes.Add("No hay dientes numerados: segmentá y numerá (FDI) las arcadas primero."); return r; }
            var origin = Vector3.Zero; foreach (var t in all) origin += t.Center; origin /= all.Count;
            Func<Vector3, double> X = p => Vector3.Dot(p - origin, right);
            Func<Vector3, double> Y = p => Vector3.Dot(p - origin, ant);
            var cult = CultureInfo.GetCultureInfo("es-AR");

            // ---- Bolton ----
            Func<IList<OrthoTooth>, int[], double?> sum = (l, set) => { double s = 0; foreach (int f in set) { var t = Find(l, f); if (t == null) return null; s += t.MdWidth; } return s; };
            Action<int[], int[], bool> bolton = (setU, setL, anterior) =>
            {
                var su = sum(upper, setU); var sl = sum(lower, setL);
                string note;
                double? ratio = null;
                if (!su.HasValue || !sl.HasValue)
                    note = "faltan dientes numerados (" + string.Join(", ", setU.Where(f => Find(upper, f) == null).Concat(setL.Where(f => Find(lower, f) == null)).Select(f => f.ToString())) + ").";
                else
                {
                    ratio = sl.Value / su.Value * 100.0;
                    double mean = anterior ? 77.2 : 91.3, sd = anterior ? 1.65 : 1.91;
                    double diff = ratio.Value - mean;
                    string state = Math.Abs(diff) <= sd ? "dentro de lo esperado" : (Math.Abs(diff) <= 2 * sd ? "algo fuera (1–2 DE)" : "fuera de lo esperado (más de 2 DE)");
                    string excess = "";
                    if (Math.Abs(diff) > sd)
                    {
                        if (diff > 0) excess = " Exceso de material dentario inferior ≈ " + (sl.Value - su.Value * mean / 100.0).ToString("0.0", cult) + " mm.";
                        else excess = " Exceso de material dentario superior ≈ " + (su.Value - sl.Value / (mean / 100.0)).ToString("0.0", cult) + " mm.";
                    }
                    note = state + "." + excess + " (sup. " + su.Value.ToString("0.0", cult) + " mm, inf. " + sl.Value.ToString("0.0", cult) + " mm)";
                }
                if (anterior) { r.BoltonAnterior = ratio; r.BoltonAnteriorNote = note; } else { r.BoltonOverall = ratio; r.BoltonOverallNote = note; }
            };
            bolton(BoltonAntUpper, BoltonAntLower, true);
            bolton(BoltonAllUpper, BoltonAllLower, false);

            // ---- análisis de espacio sobre la forma de arcada ----
            r.UpperSpace = Space(upper, RequiredUpper, 16, 26, X, Y);
            r.LowerSpace = Space(lower, RequiredLower, 36, 46, X, Y);

            // ---- resalte y sobremordida ----
            var upC = new[] { Find(upper, 11), Find(upper, 21) }.Where(t => t != null).ToList();
            var loC = new[] { Find(lower, 31), Find(lower, 41) }.Where(t => t != null).ToList();
            if (upC.Count > 0 && loC.Count > 0)
            {
                var ut = Vector3.Zero; foreach (var t in upC) ut += t.Tip; ut /= upC.Count;
                var lt = Vector3.Zero; foreach (var t in loC) lt += t.Tip; lt /= loC.Count;
                r.Overjet = Vector3.Dot(ut - lt, ant);
                r.Overbite = Vector3.Dot(lt - ut, up);
            }
            else r.Notes.Add("Resalte y sobremordida: faltan incisivos centrales numerados (11/21 y 31/41).");

            // ---- líneas medias ----
            var axisU = r.UpperSpace.Computed ? r.UpperSpace.ArchAxisX : ArchAxis(upper, X, Y);
            var axisL = r.LowerSpace.Computed ? r.LowerSpace.ArchAxisX : ArchAxis(lower, X, Y);
            double? midU = null, midL = null;
            if (Find(upper, 11) != null && Find(upper, 21) != null) midU = (X(Find(upper, 11).Center) + X(Find(upper, 21).Center)) / 2;
            if (Find(lower, 31) != null && Find(lower, 41) != null) midL = (X(Find(lower, 31).Center) + X(Find(lower, 41).Center)) / 2;
            if (midU.HasValue && axisU.HasValue) r.UpperMidlineOffset = midU.Value - axisU.Value;
            if (midL.HasValue && axisL.HasValue) r.LowerMidlineOffset = midL.Value - axisL.Value;
            if (midU.HasValue && midL.HasValue) r.MidlineDiscrepancy = midU.Value - midL.Value;

            // ---- anchos transversales ----
            Func<IList<OrthoTooth>, int, int, bool, double?> width = (l, a, b, tips) =>
            {
                var ta = Find(l, a); var tb = Find(l, b);
                if (ta == null || tb == null) return null;
                var pa = tips ? ta.Tip : ta.Center; var pb = tips ? tb.Tip : tb.Center;
                var d = pa - pb; d -= up * Vector3.Dot(d, up);          // en el plano oclusal
                return d.Length();
            };
            r.IntercanineUpper = width(upper, 13, 23, true); r.IntercanineLower = width(lower, 33, 43, true);
            r.IntermolarUpper = width(upper, 16, 26, false); r.IntermolarLower = width(lower, 36, 46, false);

            // ---- chequeos de consistencia ----
            if (r.Overbite.HasValue && r.Overbite.Value < -8) r.Notes.Add("La sobremordida da muy negativa: las arcadas quizá no están en oclusión o la dirección vertical está al revés.");
            if (r.Overjet.HasValue && Math.Abs(r.Overjet.Value) > 15) r.Notes.Add("El resalte es enorme: revisá que las dos arcadas estén en el mismo sistema de coordenadas y en oclusión, y la dirección \"adelante\".");
            return r;
        }

        /// <summary>Espacio disponible / requerido de una sola arcada (para la barra de espacio del setup).</summary>
        public static SpaceAnalysis SpaceBar(IList<OrthoTooth> teeth, bool upper, OcclusalFrame frame)
        {
            if (teeth.Count == 0) return new SpaceAnalysis { Notes = { "No hay dientes." } };
            var up = Vector3.Normalize(frame.Up);
            var ant = Vector3.Normalize(frame.Anterior - up * Vector3.Dot(frame.Anterior, up));
            var right = Vector3.Normalize(Vector3.Cross(ant, up));
            var origin = Vector3.Zero; foreach (var t in teeth) origin += t.Center; origin /= teeth.Count;
            Func<Vector3, double> X = p => Vector3.Dot(p - origin, right);
            Func<Vector3, double> Y = p => Vector3.Dot(p - origin, ant);
            return upper ? Space(teeth, RequiredUpper, 16, 26, X, Y) : Space(teeth, RequiredLower, 36, 46, X, Y);
        }

        // =====================================================================
        //  Forma de arcada: y = a0 + a2 (x−xc)² + a4 (x−xc)⁴ (simétrica) ajustada a los centros de los dientes
        // =====================================================================
        static bool FitFor(List<Tuple<double, double>> pts, double xc, out double a0, out double a2, out double a4, out double sse)
        {
            a0 = a2 = a4 = 0; sse = double.MaxValue;
            if (pts.Count < 4) return false;
            double[,] A = new double[3, 3]; double[] b = new double[3];
            foreach (var p in pts)
            {
                double u = p.Item1 - xc, u2 = u * u, u4 = u2 * u2; double[] f = { 1, u2, u4 };
                for (int i = 0; i < 3; i++) { b[i] += f[i] * p.Item2; for (int j = 0; j < 3; j++) A[i, j] += f[i] * f[j]; }
            }
            // eliminación de Gauss 3x3
            for (int i = 0; i < 3; i++)
            {
                int piv = i; for (int k = i + 1; k < 3; k++) if (Math.Abs(A[k, i]) > Math.Abs(A[piv, i])) piv = k;
                if (Math.Abs(A[piv, i]) < 1e-12) return false;
                if (piv != i) { for (int j = 0; j < 3; j++) { var t = A[i, j]; A[i, j] = A[piv, j]; A[piv, j] = t; } var tb = b[i]; b[i] = b[piv]; b[piv] = tb; }
                for (int k = i + 1; k < 3; k++) { double f = A[k, i] / A[i, i]; for (int j = i; j < 3; j++) A[k, j] -= f * A[i, j]; b[k] -= f * b[i]; }
            }
            double[] x = new double[3];
            for (int i = 2; i >= 0; i--) { double s = b[i]; for (int j = i + 1; j < 3; j++) s -= A[i, j] * x[j]; x[i] = s / A[i, i]; }
            a0 = x[0]; a2 = x[1]; a4 = x[2]; sse = 0;
            foreach (var p in pts) { double u = p.Item1 - xc; double e = a0 + a2 * u * u + a4 * u * u * u * u - p.Item2; sse += e * e; }
            return true;
        }

        sealed class ArchFit { public double Xc, A0, A2, A4; }

        static ArchFit Fit(IList<OrthoTooth> teeth, Func<Vector3, double> X, Func<Vector3, double> Y)
        {
            var pts = teeth.Select(t => Tuple.Create(X(t.Center), Y(t.Center))).ToList();
            ArchFit best = null; double bestSse = double.MaxValue;
            for (double xc = -6; xc <= 6.0001; xc += 0.1)
            {
                double a0, a2, a4, sse;
                if (FitFor(pts, xc, out a0, out a2, out a4, out sse) && sse < bestSse) { bestSse = sse; best = new ArchFit { Xc = xc, A0 = a0, A2 = a2, A4 = a4 }; }
            }
            return best;
        }

        static double? ArchAxis(IList<OrthoTooth> teeth, Func<Vector3, double> X, Func<Vector3, double> Y)
        {
            var f = Fit(teeth, X, Y);
            return f == null ? (double?)null : f.Xc;
        }

        static double ArcLength(ArchFit f, double x1, double x2)
        {
            if (x1 > x2) { var t = x1; x1 = x2; x2 = t; }
            int n = 400; double h = (x2 - x1) / n, s = 0;
            Func<double, double> g = x => { double u = x - f.Xc; double d = 2 * f.A2 * u + 4 * f.A4 * u * u * u; return Math.Sqrt(1 + d * d); };
            for (int i = 0; i <= n; i++) { double w = (i == 0 || i == n) ? 1 : (i % 2 == 1 ? 4 : 2); s += w * g(x1 + i * h); }
            return s * h / 3;
        }

        static SpaceAnalysis Space(IList<OrthoTooth> teeth, int[] requiredSet, int molarR, int molarL, Func<Vector3, double> X, Func<Vector3, double> Y)
        {
            var sp = new SpaceAnalysis();
            var mr = Find(teeth, molarR); var ml = Find(teeth, molarL);
            if (mr == null || ml == null) { sp.Notes.Add("Faltan los primeros molares numerados (" + molarR + " y " + molarL + "): el espacio disponible se mide entre ellos."); return sp; }
            var fit = Fit(teeth, X, Y);
            if (fit == null) { sp.Notes.Add("Hacen falta al menos 4 dientes numerados para ajustar la forma de la arcada."); return sp; }
            sp.ArchAxisX = fit.Xc;
            double total = ArcLength(fit, X(mr.Center), X(ml.Center));
            sp.Available = total - mr.MdWidth / 2 - ml.MdWidth / 2;
            double req = 0; var absent = new List<int>();
            foreach (int f in requiredSet) { var t = Find(teeth, f); if (t == null) absent.Add(f); else { req += t.MdWidth; sp.TeethUsed++; } }
            sp.Required = req; sp.Computed = true;
            if (absent.Count > 0) sp.Notes.Add("Sin medir (ausentes o sin numerar): " + string.Join(", ", absent) + ". El espacio requerido solo suma los presentes: si faltan dientes, el resultado no es comparable.");
            sp.Notes.Add("Espacio disponible = largo de la forma de arcada entre las caras mesiales de los primeros molares; requerido = suma de los anchos mesiodistales de los 10 dientes de adelante.");
            return sp;
        }
    }
}
