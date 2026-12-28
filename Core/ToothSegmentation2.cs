using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public sealed class SeedParams
    {
        /// <summary>Distancia mínima (mm, por la superficie) entre dos picos candidatos.</summary>
        public double PeakRadius = 2.0;
        /// <summary>Dos picos vecinos se consideran el MISMO diente si el valle que los separa baja menos que esto (mm): valores chicos separan más (y pueden partir un molar), valores grandes fusionan más (y pueden pegar dos incisivos).</summary>
        public double MergeDepth = 1.5;
        /// <summary>Solo se buscan picos en la parte alta del escaneo (fracción de la altura: 0,55 = el 45 % más alto).</summary>
        public double MinHeightFraction = 0.55;
        public double MinAreaMm2 = 6;
        /// <summary>Si dos picos que se fusionarían están más lejos que esto (mm), se dejan separados.</summary>
        public double MaxToothWidth = 13;
    }

    /// <summary>Mejoras de la segmentación: sugerencia automática de semillas, limpieza de islas y bordes, y numeración FDI con ausencias.</summary>
    public static partial class ToothSegmentation
    {
        static float[] SmoothScalar(MeshGraph g, float[] f, int passes)
        {
            var cur = (float[])f.Clone();
            for (int pass = 0; pass < passes; pass++)
            {
                var t = new float[cur.Length];
                for (int v = 0; v < cur.Length; v++)
                {
                    float sum = cur[v]; int c = 1;
                    for (int i = g.Start[v]; i < g.Start[v + 1]; i++) { sum += cur[g.Nb[i]]; c++; }
                    t[v] = sum / c;
                }
                cur = t;
            }
            return cur;
        }

        // =====================================================================
        //  Semillas automáticas (sugerencia)
        // =====================================================================
        /// <summary>
        /// Sugiere una semilla por diente: busca picos de altura (cúspides y bordes incisales), hace crecer una región desde cada pico y une los picos
        /// cuyo valle de separación es poco profundo (surcos de un mismo molar). Es una SUGERENCIA para revisar: la separación entre dientes
        /// muy apiñados o con bordes incisales parejos puede fallar; las semillas se pueden quitar y agregar a mano.
        /// </summary>
        public static List<int[]> SuggestSeeds(MeshGraph g, float[] curv, Vector3 occlusal, SeedParams p, SegParams sp)
        {
            int n = g.Count;
            occlusal = Vector3.Normalize(occlusal);
            var h = new float[n];
            for (int i = 0; i < n; i++) h[i] = Vector3.Dot(g.Mesh.V[i], occlusal);
            var hs = SmoothScalar(g, h, 3);
            float hmin = hs.Min(), hmax = hs.Max();
            float hthr = hmin + (float)p.MinHeightFraction * (hmax - hmin);   // zona de coronas: la parte alta del rango de alturas (no de la cantidad de vértices)

            // picos = máximos locales de la altura suavizada; mayor altura primero y se anulan los vecinos a menos de PeakRadius
            var cand = new List<int>();
            for (int v = 0; v < n; v++)
            {
                if (hs[v] < hthr) continue;
                bool isMax = true;
                for (int i = g.Start[v]; i < g.Start[v + 1] && isMax; i++) if (hs[g.Nb[i]] > hs[v]) isMax = false;
                if (isMax) cand.Add(v);
            }
            var order = cand.OrderByDescending(i => hs[i]).ToList();
            var suppressed = new bool[n]; var peaks = new List<int>();
            foreach (int v in order)
            {
                if (suppressed[v]) continue;
                peaks.Add(v);
                foreach (int w in BrushVertices(g, v, p.PeakRadius)) suppressed[w] = true;
                if (peaks.Count > 400) break;
            }
            if (peaks.Count == 0) return new List<int[]>();

            var gum = AutoGumSeeds(g, occlusal, 0.06);
            var seedSets = peaks.Select(v => BrushVertices(g, v, 0.5).ToArray()).ToList();
            var lab = Segment(g, curv, seedSets, gum, sp);          // etiqueta i+1 = pico i
            int regions = peaks.Count;
            var peakH = new Dictionary<int, float>(); var peakV = new Dictionary<int, int>();
            for (int i = 0; i < regions; i++) { peakH[i + 1] = hs[peaks[i]]; peakV[i + 1] = peaks[i]; }

            // valle (silla) entre regiones vecinas: el punto más alto de la frontera entre las dos
            var saddle = new Dictionary<long, float>();
            Func<int, int, long> key = (a, b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            for (int v = 0; v < n; v++)
            {
                int la = lab[v]; if (la <= 0) continue;
                for (int i = g.Start[v]; i < g.Start[v + 1]; i++)
                {
                    int w = g.Nb[i], lb = lab[w];
                    if (lb <= 0 || lb == la) continue;
                    float hv = Math.Min(hs[v], hs[w]); long k = key(la, lb); float old;
                    if (!saddle.TryGetValue(k, out old) || hv > old) saddle[k] = hv;
                }
            }
            // fusión jerárquica por profundidad del valle
            while (true)
            {
                long bestK = -1; float bestDepth = float.MaxValue;
                foreach (var kv in saddle)
                {
                    int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xFFFFFFFF);
                    float depth = Math.Min(peakH[a], peakH[b]) - kv.Value;
                    if (depth < bestDepth && depth < p.MergeDepth && Vector3.Distance(g.Mesh.V[peakV[a]], g.Mesh.V[peakV[b]]) <= p.MaxToothWidth) { bestDepth = depth; bestK = kv.Key; }
                }
                if (bestK < 0) break;
                int A = (int)(bestK >> 32), B = (int)(bestK & 0xFFFFFFFF);
                if (peakH[B] > peakH[A]) { peakH[A] = peakH[B]; peakV[A] = peakV[B]; }
                for (int v = 0; v < n; v++) if (lab[v] == B) lab[v] = A;
                var ns = new Dictionary<long, float>();
                foreach (var kv in saddle)
                {
                    int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xFFFFFFFF);
                    if (a == B) a = A; if (b == B) b = A;
                    if (a == b) continue;
                    long k = key(a, b); float old;
                    if (!ns.TryGetValue(k, out old) || kv.Value > old) ns[k] = kv.Value;
                }
                saddle = ns; peakH.Remove(B); peakV.Remove(B);
            }
            // regiones muy chicas = ruido
            double meshArea = 0;
            for (int t = 0; t + 2 < g.Mesh.T.Count; t += 3) meshArea += 0.5 * Vector3.Cross(g.Mesh.V[g.Mesh.T[t + 1]] - g.Mesh.V[g.Mesh.T[t]], g.Mesh.V[g.Mesh.T[t + 2]] - g.Mesh.V[g.Mesh.T[t]]).Length();
            double perVertex = meshArea / n;
            var res = new List<int[]>();
            foreach (var kv in peakV.OrderBy(x => x.Key))
            {
                int count = 0; for (int v = 0; v < n; v++) if (lab[v] == kv.Key) count++;
                if (count * perVertex < p.MinAreaMm2) continue;
                res.Add(BrushVertices(g, kv.Value, 0.8).ToArray());
            }
            return res;
        }

        // =====================================================================
        //  Limpieza de la segmentación
        // =====================================================================
        /// <summary>
        /// Limpia lo que deja el crecimiento por semillas en escaneos reales: partes sueltas chicas de un diente y islas chicas de encía pasan a la etiqueta
        /// que las rodea, y los bordes dentados se alisan (voto por mayoría entre vecinos). Modifica 'labels' y devuelve la cantidad de vértices cambiados.
        /// </summary>
        public static int CleanLabels(MeshGraph g, int[] labels, int minIslandVertices = 60, int smoothPasses = 2)
        {
            int n = g.Count, changed = 0;
            var comp = new int[n]; for (int i = 0; i < n; i++) comp[i] = -1;
            var comps = new List<List<int>>(); var compLabel = new List<int>();
            var st = new Stack<int>();
            for (int s0 = 0; s0 < n; s0++)
            {
                if (comp[s0] >= 0) continue;
                int id = comps.Count; var list = new List<int>(); comps.Add(list); compLabel.Add(labels[s0]);
                comp[s0] = id; st.Push(s0);
                while (st.Count > 0)
                {
                    int v = st.Pop(); list.Add(v);
                    for (int i = g.Start[v]; i < g.Start[v + 1]; i++) { int w = g.Nb[i]; if (comp[w] < 0 && labels[w] == labels[s0]) { comp[w] = id; st.Push(w); } }
                }
            }
            var largest = new Dictionary<int, int>();
            for (int c = 0; c < comps.Count; c++)
            {
                int l = compLabel[c], cur;
                if (l <= 0) continue;
                if (!largest.TryGetValue(l, out cur) || comps[c].Count > comps[cur].Count) largest[l] = c;
            }
            for (int c = 0; c < comps.Count; c++)
            {
                int l = compLabel[c];
                if (l > 0 && largest[l] == c) continue;               // la parte principal de cada diente
                if (comps[c].Count >= minIslandVertices) continue;    // solo se limpian las partes chicas
                var votes = new Dictionary<int, int>();
                foreach (int v in comps[c])
                    for (int i = g.Start[v]; i < g.Start[v + 1]; i++) { int w = g.Nb[i]; if (comp[w] != c) { int k; votes.TryGetValue(labels[w], out k); votes[labels[w]] = k + 1; } }
                if (votes.Count == 0) continue;
                int target = votes.OrderByDescending(x => x.Value).First().Key;
                foreach (int v in comps[c]) { labels[v] = target; changed++; }
            }
            for (int pass = 0; pass < smoothPasses; pass++)
            {
                var next = (int[])labels.Clone(); int c2 = 0;
                for (int v = 0; v < n; v++)
                {
                    int cnt = g.Start[v + 1] - g.Start[v]; if (cnt == 0) continue;
                    var votes = new Dictionary<int, int>();
                    for (int i = g.Start[v]; i < g.Start[v + 1]; i++) { int k; votes.TryGetValue(labels[g.Nb[i]], out k); votes[labels[g.Nb[i]]] = k + 1; }
                    var top = votes.OrderByDescending(x => x.Value).First();
                    if (top.Key != labels[v] && top.Value > 0.6 * cnt) { next[v] = top.Key; c2++; }
                }
                if (c2 == 0) break;
                Array.Copy(next, labels, n); changed += c2;
            }
            return changed;
        }

        // =====================================================================
        //  Numeración FDI con ausencias y línea media elegible
        // =====================================================================
        public sealed class FdiTooth { public int Label; public Vector3 Center; public double Width; }

        /// <summary>
        /// Numeración FDI ordenando los dientes por la arcada (de la derecha a la izquierda del paciente). Detecta ausencias por los huecos entre dientes
        /// (distancia entre centros mayor a lo esperado por sus anchos) y deja ese número sin usar. 'rightCount' = cuántos dientes hay en el lado derecho
        /// (la línea media); si es ≤ 0 se parte la arcada por la mitad. Hay que revisar el resultado.
        /// </summary>
        public static Dictionary<int, int> SuggestFdi(IList<FdiTooth> teeth, OcclusalFrame frame, bool upper, int rightCount, out List<string> notes)
        {
            notes = new List<string>();
            var res = new Dictionary<int, int>();
            if (teeth.Count == 0) return res;
            var c0 = Vector3.Zero; foreach (var t in teeth) c0 += t.Center; c0 /= teeth.Count;
            var up = Vector3.Normalize(frame.Up);
            var ant = Vector3.Normalize(frame.Anterior - up * Vector3.Dot(frame.Anterior, up));
            var right = Vector3.Normalize(Vector3.Cross(ant, up));
            var ordered = teeth.OrderByDescending(t =>
            {
                var d = t.Center - c0;
                return Math.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, ant));
            }).ToList();
            // casilleros: dientes y huecos (ausencias)
            var slots = new List<FdiTooth>();       // null = ausencia
            int missing = 0;
            for (int i = 0; i < ordered.Count; i++)
            {
                if (i > 0)
                {
                    var a = ordered[i - 1]; var b = ordered[i];
                    double dist = Vector3.Distance(a.Center, b.Center), expected = Math.Max(3.0, (a.Width + b.Width) / 2);
                    double avg = (a.Width + b.Width) / 2;
                    if (dist > 1.7 * expected)
                    {
                        int k = (int)Math.Max(1, Math.Min(3, Math.Round(dist / Math.Max(3.0, avg) - 1)));
                        for (int j = 0; j < k; j++) { slots.Add(null); missing++; }
                    }
                }
                slots.Add(ordered[i]);
            }
            int right0 = rightCount > 0 ? rightCount : ordered.Count / 2;
            // posición del corte entre derecha e izquierda dentro de los casilleros: después del diente número 'right0' (contando los huecos que lo preceden)
            int split = slots.Count, seen = 0;
            for (int i = 0; i < slots.Count; i++) { if (slots[i] != null) { seen++; if (seen == right0) { split = i + 1; break; } } }
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] == null) continue;
                int num = i < split ? split - i : i - split + 1;
                if (num > 8) { notes.Add("Hay más de 8 casilleros en un lado: revisá la línea media."); num = 8; }
                res[slots[i].Label] = (i < split ? (upper ? 10 : 40) : (upper ? 20 : 30)) + num;
            }
            if (missing > 0) notes.Add("Se detectaron " + missing + " ausencia(s) por huecos entre dientes: esos números quedaron sin usar.");
            if (rightCount <= 0 && ordered.Count % 2 == 1) notes.Add("La cantidad de dientes es impar: la línea media es una suposición, indicala a mano.");
            return res;
        }
    }
}
