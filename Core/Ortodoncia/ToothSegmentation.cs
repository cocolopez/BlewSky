using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Vecinos de cada vértice y normales (para recorrer la superficie).</summary>
    public sealed class MeshGraph
    {
        public readonly TriMesh Mesh;
        public readonly int[] Start, Nb;
        public readonly float[] Len;           // largo de cada arista, alineado con Nb
        public readonly Vector3[] Normals;

        public MeshGraph(TriMesh m)
        {
            Mesh = m;
            MeshOps.Adjacency(m, out Start, out Nb);
            Normals = MeshOps.VertexNormals(m);
            Len = new float[Nb.Length];
            for (int v = 0; v < m.V.Count; v++)
                for (int k = Start[v]; k < Start[v + 1]; k++) Len[k] = Vector3.Distance(m.V[v], m.V[Nb[k]]);
        }

        public int Count { get { return Mesh.V.Count; } }
    }

    /// <summary>Búsqueda del vértice más cercano a un punto (grilla uniforme).</summary>
    public sealed class VertexLocator
    {
        readonly TriMesh m; readonly float cs; readonly Vector3 mn;
        readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>(LongKeyComparer.I);

        long Key(int x, int y, int z) { return ((long)(x + 1000) * 4093L + (y + 1000)) * 4099L + (z + 1000); }

        public VertexLocator(TriMesh mesh, float cellMm = 1.5f)
        {
            m = mesh; cs = cellMm;
            Vector3 mx; MeshOps.Bounds(mesh, out mn, out mx);
            for (int i = 0; i < m.V.Count; i++)
            {
                var p = m.V[i];
                long k = Key((int)Math.Floor((p.X - mn.X) / cs), (int)Math.Floor((p.Y - mn.Y) / cs), (int)Math.Floor((p.Z - mn.Z) / cs));
                List<int> l; if (!cells.TryGetValue(k, out l)) { l = new List<int>(); cells[k] = l; }
                l.Add(i);
            }
        }

        public int Nearest(Vector3 p)
        {
            int cx = (int)Math.Floor((p.X - mn.X) / cs), cy = (int)Math.Floor((p.Y - mn.Y) / cs), cz = (int)Math.Floor((p.Z - mn.Z) / cs);
            int best = -1; float bd = float.MaxValue;
            for (int r = 0; r < 200 && (best < 0 || r * cs < Math.Sqrt(bd) + cs); r++)
            {
                for (int z = cz - r; z <= cz + r; z++) for (int y = cy - r; y <= cy + r; y++) for (int x = cx - r; x <= cx + r; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Max(Math.Abs(y - cy), Math.Abs(z - cz))) != r) continue;
                    List<int> l;
                    if (!cells.TryGetValue(Key(x, y, z), out l)) continue;
                    foreach (int i in l) { float d = Vector3.DistanceSquared(m.V[i], p); if (d < bd) { bd = d; best = i; } }
                }
            }
            return best;
        }
    }

    public sealed class SegParams
    {
        /// <summary>Cuánto cuesta cruzar una concavidad: más alto = los bordes siguen más fielmente los surcos (margen gingival, espacios entre dientes).</summary>
        public double Concavity = 25;
        /// <summary>Curvatura (1/mm) a partir de la cual una concavidad "pesa" por completo.</summary>
        public double CurvatureRef = 0.6;
        public int CurvatureSmoothing = 2;
    }

    public sealed class ToothMetrics
    {
        public int Label;
        public Vector3 Center, MarginCenter, LongAxis, Mesiodistal, Vestibulolingual;
        /// <summary>Punta de la corona (cúspide o borde incisal): centro de los puntos más altos según el eje del diente.</summary>
        public Vector3 Tip;
        public double MdWidth, VlWidth, Height, AreaMm2;
        public int Vertices;
    }

    /// <summary>
    /// Segmentación de dientes en un escaneo intraoral SIN inteligencia artificial: curvatura de la superficie + crecimiento competitivo desde semillas
    /// (los bordes caen en las concavidades: margen gingival y espacios entre dientes), con herramientas de corrección manual.
    /// Etiquetas: 0 = encía, 1..N = dientes.
    /// </summary>
    public static partial class ToothSegmentation
    {
        // =====================================================================
        //  Curvatura
        // =====================================================================
        /// <summary>Curvatura media con signo por vértice (1/mm): positiva en lo convexo (cúspides, bordes), negativa en lo cóncavo (surcos).</summary>
        public static float[] MeanCurvature(MeshGraph g, int smoothPasses = 2)
        {
            int n = g.Count; var k = new float[n];
            for (int v = 0; v < n; v++)
            {
                int s = g.Start[v], e = g.Start[v + 1];
                if (e == s) continue;
                var avg = Vector3.Zero; double l2 = 0;
                for (int i = s; i < e; i++) { avg += g.Mesh.V[g.Nb[i]]; l2 += g.Len[i] * g.Len[i]; }
                avg /= (e - s); l2 /= (e - s);
                if (l2 < 1e-12) continue;
                float d = Vector3.Dot(avg - g.Mesh.V[v], g.Normals[v]);
                k[v] = (float)(-2.0 * d / l2);
            }
            for (int pass = 0; pass < smoothPasses; pass++)
            {
                var t = new float[n];
                for (int v = 0; v < n; v++)
                {
                    int s = g.Start[v], e = g.Start[v + 1];
                    float sum = k[v]; int c = 1;
                    for (int i = s; i < e; i++) { sum += k[g.Nb[i]]; c++; }
                    t[v] = sum / c;
                }
                k = t;
            }
            return k;
        }

        // =====================================================================
        //  Segmentación con semillas
        // =====================================================================
        /// <summary>Vértices de encía supuestos: el borde abierto del escaneo y la franja más baja (lejos de las coronas, según 'occlusal').</summary>
        public static List<int> AutoGumSeeds(MeshGraph g, Vector3 occlusal, double lowFraction = 0.06)
        {
            var seeds = new HashSet<int>();
            foreach (var loop in MeshOps.BoundaryLoops(g.Mesh)) foreach (int v in loop) seeds.Add(v);
            var h = new float[g.Count];
            for (int i = 0; i < h.Length; i++) h[i] = Vector3.Dot(g.Mesh.V[i], occlusal);
            var sorted = (float[])h.Clone(); Array.Sort(sorted);
            float thr = sorted[Math.Max(0, Math.Min(sorted.Length - 1, (int)(sorted.Length * lowFraction)))];
            for (int i = 0; i < h.Length; i++) if (h[i] <= thr) seeds.Add(i);
            return seeds.ToList();
        }

        static double EdgeCost(MeshGraph g, float[] curv, int a, int bIdx, int b, SegParams p)
        {
            float km = 0.5f * (curv[a] + curv[b]);
            double conc = km < 0 ? Math.Min(3.0, -km / p.CurvatureRef) : 0;
            return g.Len[bIdx] * (1.0 + p.Concavity * conc);
        }

        /// <summary>
        /// Crecimiento competitivo (watershed): cada semilla se expande por la superficie con costo mayor al cruzar concavidades;
        /// cada vértice queda con la etiqueta de la semilla "más barata". toothSeeds[i] tiene etiqueta i+1; las de encía, 0.
        /// </summary>
        public static int[] Segment(MeshGraph g, float[] curv, IList<int[]> toothSeeds, IList<int> gumSeeds, SegParams p)
        {
            int n = g.Count;
            var label = new int[n]; var dist = new double[n];
            for (int i = 0; i < n; i++) { label[i] = -1; dist[i] = double.MaxValue; }
            var pq = new PriorityQueue<int, double>();
            Action<int, int> seed = (v, l) => { if (v >= 0 && v < n && dist[v] > 0) { dist[v] = 0; label[v] = l; pq.Enqueue(v, 0); } };
            if (gumSeeds != null) foreach (int v in gumSeeds) seed(v, 0);
            for (int t = 0; t < toothSeeds.Count; t++) foreach (int v in toothSeeds[t]) { dist[v] = double.MaxValue; seed(v, t + 1); }   // los dientes ganan sobre la encía en sus propias semillas
            while (pq.Count > 0)
            {
                double d; int v;
                pq.TryDequeue(out v, out d);
                if (d > dist[v]) continue;
                for (int i = g.Start[v]; i < g.Start[v + 1]; i++)
                {
                    int w = g.Nb[i];
                    double nd = d + EdgeCost(g, curv, v, i, w, p);
                    if (nd < dist[w]) { dist[w] = nd; label[w] = label[v]; pq.Enqueue(w, nd); }
                }
            }
            for (int i = 0; i < n; i++) if (label[i] < 0) label[i] = 0;
            return label;
        }

        // =====================================================================
        //  Herramientas de corrección
        // =====================================================================
        /// <summary>Vértices a distancia por la superficie menor a 'radius' del vértice 'center'.</summary>
        public static List<int> BrushVertices(MeshGraph g, int center, double radius)
        {
            var res = new List<int>(); var dist = new Dictionary<int, double> { { center, 0 } };
            var pq = new PriorityQueue<int, double>(); pq.Enqueue(center, 0);
            while (pq.Count > 0)
            {
                double d; int v; pq.TryDequeue(out v, out d);
                if (d > dist[v]) continue;
                res.Add(v);
                for (int i = g.Start[v]; i < g.Start[v + 1]; i++)
                {
                    int w = g.Nb[i]; double nd = d + g.Len[i];
                    if (nd > radius) continue;
                    double old; if (!dist.TryGetValue(w, out old) || nd < old) { dist[w] = nd; pq.Enqueue(w, nd); }
                }
            }
            return res;
        }

        /// <summary>Pincel: pasa los vértices del círculo a 'newLabel'. Si 'onlyFrom' no es null, solo cambia los que hoy tienen esas etiquetas.</summary>
        public static int Brush(MeshGraph g, int[] labels, int center, double radius, int newLabel, ICollection<int> onlyFrom = null)
        {
            int c = 0;
            foreach (int v in BrushVertices(g, center, radius))
                if (labels[v] != newLabel && (onlyFrom == null || onlyFrom.Contains(labels[v]))) { labels[v] = newLabel; c++; }
            return c;
        }

        /// <summary>Fusiona el segmento 'from' dentro de 'into'.</summary>
        public static int Merge(int[] labels, int from, int into)
        {
            int c = 0;
            for (int i = 0; i < labels.Length; i++) if (labels[i] == from) { labels[i] = into; c++; }
            return c;
        }

        /// <summary>Divide un segmento con dos grupos de semillas dentro de él: el grupo B pasa a 'newLabel'.</summary>
        public static int Split(MeshGraph g, float[] curv, int[] labels, int label, IList<int> seedsA, IList<int> seedsB, int newLabel, SegParams p)
        {
            int n = g.Count; var dist = new double[n]; var lab = new int[n];
            for (int i = 0; i < n; i++) { dist[i] = double.MaxValue; lab[i] = -1; }
            var pq = new PriorityQueue<int, double>();
            foreach (int v in seedsA) if (labels[v] == label) { dist[v] = 0; lab[v] = 0; pq.Enqueue(v, 0); }
            foreach (int v in seedsB) if (labels[v] == label) { dist[v] = 0; lab[v] = 1; pq.Enqueue(v, 0); }
            while (pq.Count > 0)
            {
                double d; int v; pq.TryDequeue(out v, out d);
                if (d > dist[v]) continue;
                for (int i = g.Start[v]; i < g.Start[v + 1]; i++)
                {
                    int w = g.Nb[i];
                    if (labels[w] != label) continue;
                    double nd = d + EdgeCost(g, curv, v, i, w, p);
                    if (nd < dist[w]) { dist[w] = nd; lab[w] = lab[v]; pq.Enqueue(w, nd); }
                }
            }
            int moved = 0;
            for (int i = 0; i < n; i++) if (labels[i] == label && lab[i] == 1) { labels[i] = newLabel; moved++; }
            return moved;
        }

        /// <summary>Camino más corto por la superficie entre dos vértices; con 'followGroove' prefiere las concavidades (para que la curva siga el surco).</summary>
        public static List<int> SurfacePath(MeshGraph g, float[] curv, int a, int b, bool followGroove)
        {
            int n = g.Count; var dist = new Dictionary<int, double> { { a, 0 } }; var prev = new Dictionary<int, int>();
            var pq = new PriorityQueue<int, double>(); pq.Enqueue(a, 0);
            while (pq.Count > 0)
            {
                double d; int v; pq.TryDequeue(out v, out d);
                if (v == b) break;
                if (d > dist[v]) continue;
                for (int i = g.Start[v]; i < g.Start[v + 1]; i++)
                {
                    int w = g.Nb[i];
                    float km = 0.5f * (curv[v] + curv[w]);
                    double cost = g.Len[i] * (followGroove ? 1.0 + 6.0 * Math.Min(3.0, Math.Max(0, km) / 0.6) : 1.0);
                    double nd = d + cost, old;
                    if (!dist.TryGetValue(w, out old) || nd < old) { dist[w] = nd; prev[w] = v; pq.Enqueue(w, nd); }
                }
            }
            var path = new List<int>();
            if (!prev.ContainsKey(b) && a != b) return path;
            for (int v = b; ; v = prev[v]) { path.Add(v); if (v == a) break; }
            path.Reverse();
            return path;
        }

        /// <summary>
        /// Margen gingival dibujado: la curva (puntos sobre la malla) se pega a la superficie siguiendo el surco y forma un lazo cerrado; el diente es todo lo que
        /// se alcanza desde 'anchor' sin cruzar el lazo. Lo que el diente tenía de más pasa a encía; lo que la encía tenía adentro pasa al diente.
        /// Devuelve false si el lazo no cierra bien (la región se escapa a casi toda la malla).
        /// </summary>
        public static bool SetMargin(MeshGraph g, float[] curv, VertexLocator loc, int[] labels, IList<Vector3> curve, int toothLabel, int anchor, out string message)
        {
            message = "";
            if (curve == null || curve.Count < 3) { message = "La curva necesita al menos 3 puntos."; return false; }
            var snapped = curve.Select(p => loc.Nearest(p)).ToList();
            var barrier = new HashSet<int>();
            for (int i = 0; i < snapped.Count; i++)
            {
                var path = SurfacePath(g, curv, snapped[i], snapped[(i + 1) % snapped.Count], true);
                if (path.Count == 0) { message = "No se pudo unir los puntos de la curva por la superficie."; return false; }
                foreach (int v in path) barrier.Add(v);
            }
            if (barrier.Contains(anchor)) { message = "El punto de referencia del diente cayó sobre la curva: dibujala más abajo."; return false; }
            var seen = new HashSet<int> { anchor }; var st = new Stack<int>(); st.Push(anchor);
            while (st.Count > 0)
            {
                int v = st.Pop();
                for (int i = g.Start[v]; i < g.Start[v + 1]; i++)
                {
                    int w = g.Nb[i];
                    if (labels[w] != 0 && labels[w] != toothLabel) continue;      // los dientes vecinos ya segmentados no se atraviesan
                    if (barrier.Contains(w) || !seen.Add(w)) continue;
                    st.Push(w);
                }
            }
            if (seen.Count > 0.6 * g.Count) { message = "La curva no cierra el diente (la región se escapa por debajo): revisá que sea un lazo completo alrededor del cuello."; return false; }
            // control de fuga: el diente no puede "ganar" mucha más encía de la que ya tiene en tamaño
            int prev = 0, gained = 0;
            for (int v = 0; v < labels.Length; v++)
            {
                if (labels[v] == toothLabel) prev++;
                else if (labels[v] == 0 && (seen.Contains(v) || barrier.Contains(v))) gained++;
            }
            if (gained > 1.2 * prev + 300) { message = "La curva no cierra el diente (la región se escapa hacia la encía): revisá que sea un lazo completo alrededor del cuello."; return false; }
            for (int v = 0; v < labels.Length; v++)
            {
                bool inside = seen.Contains(v) || barrier.Contains(v);
                if (inside) { if (labels[v] == 0 || labels[v] == toothLabel) labels[v] = toothLabel; }
                else if (labels[v] == toothLabel) labels[v] = 0;
            }
            return true;
        }

        // =====================================================================
        //  Medidas por diente
        // =====================================================================
        static double Percentile(List<double> sorted, double q)
        {
            if (sorted.Count == 0) return 0;
            double pos = q * (sorted.Count - 1); int i = (int)Math.Floor(pos); int j = Math.Min(sorted.Count - 1, i + 1);
            return sorted[i] + (sorted[j] - sorted[i]) * (pos - i);
        }

        /// <summary>
        /// Eje longitudinal, centro, anchos mesiodistal y vestibulolingual y altura de la corona. 'occlusal' apunta de la raíz hacia la cara oclusal / incisal;
        /// 'archCenter' es el centro de la arcada (para saber qué lado es vestibular).
        /// </summary>
        public static ToothMetrics Measure(MeshGraph g, int[] labels, int label, Vector3 occlusal, Vector3 archCenter)
        {
            var verts = new List<int>();
            for (int i = 0; i < labels.Length; i++) if (labels[i] == label) verts.Add(i);
            var res = new ToothMetrics { Label = label, Vertices = verts.Count };
            if (verts.Count < 4) return res;
            occlusal = Vector3.Normalize(occlusal);
            var P = g.Mesh.V;
            var c = Vector3.Zero; foreach (int v in verts) c += P[v]; c /= verts.Count;
            res.Center = c;
            // centro del margen: vértices del diente que tocan algo que no es el diente
            var margin = Vector3.Zero; int mc = 0;
            foreach (int v in verts)
            {
                bool edge = false;
                for (int i = g.Start[v]; i < g.Start[v + 1] && !edge; i++) if (labels[g.Nb[i]] != label) edge = true;
                if (edge) { margin += P[v]; mc++; }
            }
            res.MarginCenter = mc > 0 ? margin / mc : c;
            var hs = verts.Select(v => (double)Vector3.Dot(P[v], occlusal)).OrderBy(x => x).ToList();
            double h80 = Percentile(hs, 0.8);
            var top = Vector3.Zero; int tc = 0;
            foreach (int v in verts) if (Vector3.Dot(P[v], occlusal) >= h80) { top += P[v]; tc++; }
            var axis = tc > 0 ? top / tc - res.MarginCenter : occlusal;
            axis = axis.Length() < 1e-4f ? occlusal : Vector3.Normalize(axis);
            res.LongAxis = axis;
            var radial = c - archCenter; radial -= axis * Vector3.Dot(radial, axis);
            if (radial.Length() < 1e-4f) radial = Vector3.Cross(axis, Math.Abs(axis.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY);
            radial = Vector3.Normalize(radial);
            var tangent = Vector3.Normalize(Vector3.Cross(axis, radial));
            res.Vestibulolingual = radial; res.Mesiodistal = tangent;
            Func<Vector3, double> width = dir =>
            {
                var l = verts.Select(v => (double)Vector3.Dot(P[v], dir)).OrderBy(x => x).ToList();
                return Percentile(l, 0.99) - Percentile(l, 0.01);
            };
            res.VlWidth = width(radial); res.Height = width(axis);
            // ancho mesiodistal "clínico": se mide en la franja de la corona donde están los puntos de contacto (25–90 % de la altura), no en el cuello
            var ax = verts.Select(v => (double)Vector3.Dot(P[v], axis)).OrderBy(x => x).ToList();
            double aLo = Percentile(ax, 0.005), aHi = Percentile(ax, 0.995), hh = aHi - aLo;
            var band = verts.Where(v => { double a = Vector3.Dot(P[v], axis); return a >= aLo + 0.25 * hh && a <= aLo + 0.90 * hh; }).ToList();
            if (band.Count < 8) band = verts;
            var bl = band.Select(v => (double)Vector3.Dot(P[v], tangent)).OrderBy(x => x).ToList();
            res.MdWidth = Percentile(bl, 0.99) - Percentile(bl, 0.01);
            var tipSet = verts.Where(v => Vector3.Dot(P[v], axis) >= aLo + 0.97 * hh).ToList();
            if (tipSet.Count == 0) tipSet = verts.OrderByDescending(v => Vector3.Dot(P[v], axis)).Take(5).ToList();
            var tp = Vector3.Zero; foreach (int v in tipSet) tp += P[v]; res.Tip = tp / tipSet.Count;
            double area = 0;
            for (int t = 0; t + 2 < g.Mesh.T.Count; t += 3)
                if (labels[g.Mesh.T[t]] == label && labels[g.Mesh.T[t + 1]] == label && labels[g.Mesh.T[t + 2]] == label)
                    area += 0.5 * Vector3.Cross(P[g.Mesh.T[t + 1]] - P[g.Mesh.T[t]], P[g.Mesh.T[t + 2]] - P[g.Mesh.T[t]]).Length();
            res.AreaMm2 = area;
            return res;
        }

        // =====================================================================
        //  Numeración FDI
        // =====================================================================
        /// <summary>
        /// Sugiere la numeración FDI ordenando los dientes por la arcada, de la derecha a la izquierda del paciente. Supone dientes consecutivos
        /// (sin ausencias) y parte la arcada por la mitad: hay que revisarla. 'upper' = arcada superior.
        /// </summary>
        public static Dictionary<int, int> SuggestFdi(IList<KeyValuePair<int, Vector3>> centers, OcclusalFrame frame, bool upper)
        {
            var res = new Dictionary<int, int>();
            if (centers.Count == 0) return res;
            var c0 = Vector3.Zero; foreach (var kv in centers) c0 += kv.Value; c0 /= centers.Count;
            var up = Vector3.Normalize(frame.Up);
            var ant = Vector3.Normalize(frame.Anterior - up * Vector3.Dot(frame.Anterior, up));
            var right = Vector3.Normalize(Vector3.Cross(ant, up));
            var ordered = centers.OrderByDescending(kv =>
            {
                var d = kv.Value - c0;
                return Math.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, ant));
            }).ToList();
            int nR = ordered.Count / 2;
            for (int i = 0; i < ordered.Count; i++)
            {
                int fdi;
                if (i < nR) fdi = (upper ? 10 : 40) + (nR - i);
                else fdi = (upper ? 20 : 30) + (i - nR + 1);
                res[ordered[i].Key] = fdi;
            }
            return res;
        }

        // =====================================================================
        //  Etiquetas por triángulo, guardado y exportación
        // =====================================================================
        public static int[] ToTriangleLabels(TriMesh m, int[] vl)
        {
            var tl = new int[m.T.Count / 3];
            for (int t = 0; t < tl.Length; t++)
            {
                int a = vl[m.T[t * 3]], b = vl[m.T[t * 3 + 1]], c = vl[m.T[t * 3 + 2]];
                tl[t] = a == b || a == c ? a : (b == c ? b : (a != 0 ? a : (b != 0 ? b : c)));
            }
            return tl;
        }

        public static int[] ToVertexLabels(TriMesh m, int[] tl)
        {
            var count = new Dictionary<long, int>();
            for (int t = 0; t < tl.Length; t++)
                for (int e = 0; e < 3; e++)
                {
                    long k = ((long)m.T[t * 3 + e] << 32) | (uint)tl[t];
                    int c; count.TryGetValue(k, out c); count[k] = c + 1;
                }
            var best = new int[m.V.Count]; var bc = new int[m.V.Count];
            foreach (var kv in count)
            {
                int v = (int)(kv.Key >> 32), l = (int)(kv.Key & 0xFFFFFFFF);
                if (kv.Value > bc[v] || (kv.Value == bc[v] && l != 0)) { bc[v] = kv.Value; best[v] = l; }
            }
            return best;
        }

        /// <summary>Etiquetas comprimidas a texto (para guardarlas en el proyecto).</summary>
        public static string EncodeLabels(int[] labels)
        {
            using (var ms = new MemoryStream())
            {
                using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true))
                using (var bw = new BinaryWriter(ds))
                {
                    int i = 0;
                    while (i < labels.Length)
                    {
                        int j = i; while (j < labels.Length && labels[j] == labels[i]) j++;
                        bw.Write(labels[i]); bw.Write(j - i); i = j;
                    }
                }
                return Convert.ToBase64String(ms.ToArray());
            }
        }

        public static int[] DecodeLabels(string text, int expectedLength)
        {
            var res = new int[expectedLength];
            using (var ms = new MemoryStream(Convert.FromBase64String(text)))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
            using (var br = new BinaryReader(ds))
            {
                int pos = 0;
                while (pos < expectedLength)
                {
                    int l = br.ReadInt32(), n = br.ReadInt32();
                    if (n < 0 || pos + n > expectedLength) throw new InvalidDataException("La segmentación guardada no coincide con la malla.");
                    for (int k = 0; k < n; k++) res[pos++] = l;
                }
            }
            return res;
        }

        /// <summary>Malla de un diente. Con 'closeBase' se cierra el cuello con una base plana (queda hermético y sirve para mover el diente como sólido).</summary>
        public static TriMesh ToothMesh(TriMesh m, int[] vertexLabels, int label, bool closeBase, Vector3 occlusal)
        {
            var tl = ToTriangleLabels(m, vertexLabels);
            var r = new TriMesh(); r.V.AddRange(m.V);
            for (int t = 0; t < tl.Length; t++)
                if (tl[t] == label) { r.T.Add(m.T[t * 3]); r.T.Add(m.T[t * 3 + 1]); r.T.Add(m.T[t * 3 + 2]); }
            r = MeshOps.Compact(r);
            if (closeBase && r.T.Count > 0) r = MeshOps.CloseBase(r, -Vector3.Normalize(occlusal), 0.6);
            return r;
        }
    }
}
