using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Resultado de reparar una malla en un paso.</summary>
    public sealed class RepairReport
    {
        public int IslandsRemoved, HolesFilled, FacesFlipped;
        public MeshStats Before, After;
        public override string ToString()
        {
            return "Islas quitadas: " + IslandsRemoved + ", agujeros cerrados: " + HolesFilled + ", caras reorientadas: " + FacesFlipped + ". Antes: " + Before + ". Después: " + After + ".";
        }
    }

    /// <summary>Bordes abiertos, relleno de agujeros, islas, orientación y reparación (se suma a MeshOps).</summary>
    public static partial class MeshOps
    {
        static long EdgeKey(int a, int b) { return a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a; }

        static HashSet<long> UndirectedEdges(TriMesh m)
        {
            var s = new HashSet<long>(LongKeyComparer.I);
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                s.Add(EdgeKey(m.T[t], m.T[t + 1])); s.Add(EdgeKey(m.T[t + 1], m.T[t + 2])); s.Add(EdgeKey(m.T[t + 2], m.T[t]));
            }
            return s;
        }

        /// <summary>
        /// Bordes abiertos (agujeros) de la malla, cada uno como lista ordenada de vértices. El orden es el que deben seguir
        /// los triángulos que lo cierren para quedar bien orientados.
        /// </summary>
        public static List<int[]> BoundaryLoops(TriMesh m)
        {
            var dir = new HashSet<long>(LongKeyComparer.I);
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2];
                dir.Add(((long)a << 32) | (uint)b); dir.Add(((long)b << 32) | (uint)c); dir.Add(((long)c << 32) | (uint)a);
            }
            var next = new SortedDictionary<int, List<int>>();
            foreach (long k in dir)
            {
                int a = (int)(k >> 32), b = (int)(k & 0xFFFFFFFF);
                if (dir.Contains(((long)b << 32) | (uint)a)) continue;
                List<int> l;
                if (!next.TryGetValue(b, out l)) { l = new List<int>(); next[b] = l; }
                l.Add(a);   // arista de relleno b -> a
            }
            foreach (var l in next.Values) l.Sort();
            var used = new HashSet<long>(LongKeyComparer.I);
            var loops = new List<int[]>();
            foreach (var kv in next)
                foreach (int to0 in kv.Value)
                {
                    int start = kv.Key;
                    if (used.Contains(((long)start << 32) | (uint)to0)) continue;
                    var loop = new List<int>();
                    int cur = start, nx = to0;
                    bool ok = false;
                    while (true)
                    {
                        used.Add(((long)cur << 32) | (uint)nx);
                        loop.Add(cur);
                        cur = nx;
                        if (cur == start) { ok = true; break; }
                        int pick = -1;
                        List<int> cand;
                        if (next.TryGetValue(cur, out cand))
                            foreach (int c in cand) if (!used.Contains(((long)cur << 32) | (uint)c)) { pick = c; break; }
                        if (pick < 0 || loop.Count > m.V.Count) break;
                        nx = pick;
                    }
                    if (ok && loop.Count >= 3) loops.Add(loop.ToArray());
                }
            return loops;
        }

        public static double LoopPerimeter(TriMesh m, int[] loop)
        {
            double p = 0;
            for (int i = 0; i < loop.Length; i++) p += Vector3.Distance(m.V[loop[i]], m.V[loop[(i + 1) % loop.Length]]);
            return p;
        }

        // ---------------------------------------------------------------------
        //  Triangulación de un contorno
        // ---------------------------------------------------------------------
        static List<int[]> TriangulateLoop(TriMesh m, int[] L, HashSet<long> edges)
        {
            int n = L.Length;
            if (n == 3) return new List<int[]> { new[] { L[0], L[1], L[2] } };
            if (n <= 90)
            {
                var r = TriangulateMinArea(m.V, L, edges);
                if (r != null) return r;
            }
            return TriangulateEar(m.V, L);
        }

        /// <summary>Triangulación de área mínima (programación dinámica). Evita crear aristas que ya existen en la malla.</summary>
        static List<int[]> TriangulateMinArea(List<Vector3> V, int[] L, HashSet<long> edges)
        {
            int n = L.Length;
            var w = new double[n, n];
            var kk = new int[n, n];
            const double INF = 1e300;
            for (int gap = 2; gap < n; gap++)
                for (int i = 0; i + gap < n; i++)
                {
                    int j = i + gap;
                    bool chord = !(i == 0 && j == n - 1);
                    if (chord && edges.Contains(EdgeKey(L[i], L[j]))) { w[i, j] = INF; continue; }
                    double best = INF; int bk = -1;
                    for (int k = i + 1; k < j; k++)
                    {
                        if (w[i, k] >= INF || w[k, j] >= INF) continue;
                        double area = 0.5 * Vector3.Cross(V[L[k]] - V[L[i]], V[L[j]] - V[L[i]]).Length();
                        double c = w[i, k] + w[k, j] + area;
                        if (c < best) { best = c; bk = k; }
                    }
                    w[i, j] = best; kk[i, j] = bk;
                }
            if (w[0, n - 1] >= INF) return null;
            var tris = new List<int[]>();
            var st = new Stack<int[]>();
            st.Push(new[] { 0, n - 1 });
            while (st.Count > 0)
            {
                var ij = st.Pop();
                int i = ij[0], j = ij[1];
                if (j - i < 2) continue;
                int k = kk[i, j];
                tris.Add(new[] { L[i], L[k], L[j] });
                st.Push(new[] { i, k }); st.Push(new[] { k, j });
            }
            return tris;
        }

        /// <summary>Recorte de orejas sobre el plano medio del contorno. Sirve para contornos grandes (por ejemplo la base abierta de un escaneo).</summary>
        static List<int[]> TriangulateEar(List<Vector3> V, int[] L)
        {
            int n = L.Length;
            var N = Vector3.Zero;
            for (int i = 0; i < n; i++)
            {
                var a = V[L[i]]; var b = V[L[(i + 1) % n]];
                N += new Vector3((a.Y - b.Y) * (a.Z + b.Z), (a.Z - b.Z) * (a.X + b.X), (a.X - b.X) * (a.Y + b.Y));
            }
            var tris = new List<int[]>();
            if (N.Length() < 1e-12f)
            {
                for (int i = 1; i + 1 < n; i++) tris.Add(new[] { L[0], L[i], L[i + 1] });
                return tris;
            }
            N = Vector3.Normalize(N);
            var u = Vector3.Cross(N, Math.Abs(N.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY); u = Vector3.Normalize(u);
            var v = Vector3.Cross(N, u);
            var x = new double[n]; var y = new double[n];
            for (int i = 0; i < n; i++) { x[i] = Vector3.Dot(V[L[i]], u); y[i] = Vector3.Dot(V[L[i]], v); }
            double area2 = 0;
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; area2 += x[i] * y[j] - x[j] * y[i]; }
            double s = area2 >= 0 ? 1 : -1;
            var prev = new int[n]; var nxt = new int[n];
            for (int i = 0; i < n; i++) { prev[i] = (i + n - 1) % n; nxt[i] = (i + 1) % n; }
            int remaining = n, cur = 0, guard = 0;
            Func<int, int, int, double> cross = (p, c, q) => s * ((x[c] - x[p]) * (y[q] - y[p]) - (y[c] - y[p]) * (x[q] - x[p]));
            while (remaining > 3 && guard++ < n * 4)
            {
                int found = -1; int bestIdx = -1; double bestVal = double.NegativeInfinity;
                int idx = cur;
                for (int step = 0; step < remaining; step++, idx = nxt[idx])
                {
                    int p = prev[idx], q = nxt[idx];
                    double cr = cross(p, idx, q);
                    if (cr > bestVal) { bestVal = cr; bestIdx = idx; }
                    if (cr <= 1e-12) continue;
                    bool inside = false;
                    for (int t = nxt[q]; t != p; t = nxt[t])
                    {
                        double c1 = s * ((x[idx] - x[p]) * (y[t] - y[p]) - (y[idx] - y[p]) * (x[t] - x[p]));
                        double c2 = s * ((x[q] - x[idx]) * (y[t] - y[idx]) - (y[q] - y[idx]) * (x[t] - x[idx]));
                        double c3 = s * ((x[p] - x[q]) * (y[t] - y[q]) - (y[p] - y[q]) * (x[t] - x[q]));
                        if (c1 >= 0 && c2 >= 0 && c3 >= 0) { inside = true; break; }
                    }
                    if (!inside) { found = idx; break; }
                }
                if (found < 0) found = bestIdx;   // contorno raro: se recorta el vértice más convexo
                int fp = prev[found], fq = nxt[found];
                tris.Add(new[] { L[fp], L[found], L[fq] });
                nxt[fp] = fq; prev[fq] = fp;
                cur = fq; remaining--;
            }
            if (remaining == 3)
            {
                int a = cur, b = nxt[a], c = nxt[b];
                tris.Add(new[] { L[a], L[b], L[c] });
            }
            return tris;
        }

        // ---------------------------------------------------------------------
        //  Relleno de agujeros
        // ---------------------------------------------------------------------
        /// <summary>
        /// Cierra los agujeros de la malla. maxPerimeterMm limita el tamaño (0 = todos). Con 'refine' el parche se subdivide hasta tener
        /// triángulos parecidos a los del borde y se suaviza (membrana) para que siga la forma vecina.
        /// </summary>
        public static TriMesh FillHoles(TriMesh m, double maxPerimeterMm = 0, bool refine = true, int smoothIterations = 15)
        {
            int filled;
            return FillHoles(m, maxPerimeterMm, refine, smoothIterations, null, out filled);
        }

        public static TriMesh FillHoles(TriMesh m, double maxPerimeterMm, bool refine, int smoothIterations, Func<int[], bool> loopFilter, out int filled)
        {
            filled = 0;
            var r = Clone(m);
            var edges = UndirectedEdges(r);
            foreach (var loop in BoundaryLoops(r))
            {
                if (loopFilter != null && !loopFilter(loop)) continue;
                double per = LoopPerimeter(r, loop);
                if (maxPerimeterMm > 0 && per > maxPerimeterMm) continue;
                var tris = TriangulateLoop(r, loop, edges);
                if (tris.Count == 0) continue;
                if (refine && loop.Length >= 4) RefinePatch(r, tris, loop, per / loop.Length, smoothIterations);
                foreach (var t in tris)
                {
                    if (t[0] == t[1] || t[1] == t[2] || t[0] == t[2]) continue;
                    r.T.Add(t[0]); r.T.Add(t[1]); r.T.Add(t[2]);
                }
                filled++;
                edges = UndirectedEdges(r);
            }
            return r;
        }

        static Vector3 TriNormal(Vector3 a, Vector3 b, Vector3 c) { return Vector3.Cross(b - a, c - a); }

        /// <summary>Subdivide el parche (centroides + giros de aristas, estilo Liepa) y suaviza los vértices nuevos.</summary>
        static void RefinePatch(TriMesh r, List<int[]> tris, int[] loop, double targetLen, int smoothIters)
        {
            var V = r.V;
            int origCount = V.Count;
            double sq2 = Math.Sqrt(2.0);
            for (int pass = 0; pass < 12 && tris.Count < 20000; pass++)
            {
                bool changed = false;
                int cnt = tris.Count;
                for (int ti = 0; ti < cnt; ti++)
                {
                    var t = tris[ti];
                    var a = V[t[0]]; var b = V[t[1]]; var c = V[t[2]];
                    var ce = (a + b + c) / 3f;
                    double dmin = Math.Min(Vector3.Distance(ce, a), Math.Min(Vector3.Distance(ce, b), Vector3.Distance(ce, c)));
                    if (sq2 * dmin > targetLen && TriNormal(a, b, c).Length() > 1e-9f)
                    {
                        int ci = V.Count; V.Add(ce);
                        tris[ti] = new[] { t[0], t[1], ci };
                        tris.Add(new[] { t[1], t[2], ci });
                        tris.Add(new[] { t[2], t[0], ci });
                        changed = true;
                    }
                }
                for (int sweep = 0; sweep < 6; sweep++)
                {
                    if (!FlipPass(V, tris)) break;
                    changed = true;
                }
                if (!changed) break;
            }
            if (smoothIters > 0)
            {
                var nb = new Dictionary<int, HashSet<int>>();
                foreach (var t in tris)
                    for (int e = 0; e < 3; e++)
                    {
                        int a = t[e], b = t[(e + 1) % 3];
                        if (a >= origCount) { HashSet<int> s; if (!nb.TryGetValue(a, out s)) { s = new HashSet<int>(); nb[a] = s; } s.Add(b); }
                        if (b >= origCount) { HashSet<int> s; if (!nb.TryGetValue(b, out s)) { s = new HashSet<int>(); nb[b] = s; } s.Add(a); }
                    }
                var ids = nb.Keys.ToArray();
                var tmp = new Vector3[ids.Length];
                for (int it = 0; it < smoothIters; it++)
                {
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var avg = Vector3.Zero; var s = nb[ids[i]];
                        foreach (int q in s) avg += V[q];
                        avg /= s.Count;
                        tmp[i] = V[ids[i]] + 0.6f * (avg - V[ids[i]]);
                    }
                    for (int i = 0; i < ids.Length; i++) V[ids[i]] = tmp[i];
                }
            }
        }

        /// <summary>Un barrido de giros de aristas dentro del parche (arista más corta como diagonal). Devuelve true si giró alguna.</summary>
        static bool FlipPass(List<Vector3> V, List<int[]> tris)
        {
            var map = new Dictionary<long, List<int>>(LongKeyComparer.I);
            for (int ti = 0; ti < tris.Count; ti++)
                for (int e = 0; e < 3; e++)
                {
                    long k = EdgeKey(tris[ti][e], tris[ti][(e + 1) % 3]);
                    List<int> l; if (!map.TryGetValue(k, out l)) { l = new List<int>(2); map[k] = l; }
                    l.Add(ti);
                }
            var touched = new HashSet<int>();
            bool any = false;
            foreach (var kv in map)
            {
                if (kv.Value.Count != 2) continue;
                int t1 = kv.Value[0], t2 = kv.Value[1];
                if (touched.Contains(t1) || touched.Contains(t2)) continue;
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xFFFFFFFF);
                // orientar para que el triángulo 1 tenga a->b
                var T1 = tris[t1]; var T2 = tris[t2];
                int ia = Array.IndexOf(T1, a);
                if (T1[(ia + 1) % 3] != b) { int tmp = a; a = b; b = tmp; ia = Array.IndexOf(T1, a); }
                if (T1[(ia + 1) % 3] != b) continue;
                int c = T1[(ia + 2) % 3];
                int ib = Array.IndexOf(T2, b);
                if (T2[(ib + 1) % 3] != a) continue;
                int d = T2[(ib + 2) % 3];
                if (c == d) continue;
                if (map.ContainsKey(EdgeKey(c, d))) continue;
                float lab = Vector3.Distance(V[a], V[b]), lcd = Vector3.Distance(V[c], V[d]);
                if (lcd >= 0.95f * lab) continue;
                var n1 = TriNormal(V[a], V[b], V[c]); var n2 = TriNormal(V[b], V[a], V[d]);
                var navg = n1 + n2;
                var m1 = TriNormal(V[c], V[a], V[d]); var m2 = TriNormal(V[c], V[d], V[b]);
                if (Vector3.Dot(m1, navg) <= 0 || Vector3.Dot(m2, navg) <= 0) continue;
                tris[t1] = new[] { c, a, d };
                tris[t2] = new[] { c, d, b };
                touched.Add(t1); touched.Add(t2);
                any = true;
            }
            return any;
        }

        // ---------------------------------------------------------------------
        //  Aristas no-manifold (típicas de la extracción por vóxeles)
        // ---------------------------------------------------------------------
        /// <summary>
        /// Quita los triángulos que comparten una arista con más de dos caras (o con la misma orientación) y vuelve a cerrar los huecos chicos.
        /// Repite hasta 'iterations' veces. Cambia una porción mínima de la malla (típicamente menos del 0,1 %).
        /// </summary>
        public static TriMesh RepairNonManifold(TriMesh m, int iterations = 4, double maxHoleMm = 4.0)
        {
            Func<TriMesh, int> problems = x => { var a = Analyze(x); return a.BoundaryEdges + a.NonManifoldEdges; };
            var cur = m; var best = m; int bestScore = problems(m);
            if (bestScore == 0) return m;
            for (int it = 0; it < iterations; it++)
            {
                var dir = new Dictionary<long, List<int>>(LongKeyComparer.I);
                int nt = cur.T.Count / 3;
                for (int t = 0; t < nt; t++)
                    for (int e = 0; e < 3; e++)
                    {
                        long k = ((long)cur.T[t * 3 + e] << 32) | (uint)cur.T[t * 3 + (e + 1) % 3];
                        List<int> l; if (!dir.TryGetValue(k, out l)) { l = new List<int>(1); dir[k] = l; }
                        l.Add(t);
                    }
                var bad = new HashSet<int>();
                foreach (var kv in dir) if (kv.Value.Count > 1) foreach (int t in kv.Value) bad.Add(t);
                if (bad.Count == 0) break;
                var r = new TriMesh();
                r.V.AddRange(cur.V);
                for (int t = 0; t < nt; t++)
                    if (!bad.Contains(t)) { r.T.Add(cur.T[t * 3]); r.T.Add(cur.T[t * 3 + 1]); r.T.Add(cur.T[t * 3 + 2]); }
                int filled;
                cur = FillHoles(Compact(r), maxHoleMm, false, 0, null, out filled);
                int sc = problems(cur);
                if (sc < bestScore) { best = cur; bestScore = sc; if (sc == 0) break; }   // solo se conserva si de verdad mejora
            }
            return best;
        }

        // ---------------------------------------------------------------------
        //  Islas (componentes pequeños)
        // ---------------------------------------------------------------------
        /// <summary>Etiqueta cada triángulo con su componente (triángulos que comparten vértices). Devuelve la cantidad de componentes.</summary>
        static int ComponentLabels(TriMesh m, out int[] triLabel)
        {
            int nv = m.V.Count;
            var parent = new int[nv];
            for (int i = 0; i < nv; i++) parent[i] = i;
            Func<int, int> find = null;
            find = x => { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; };
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = find(m.T[t]), b = find(m.T[t + 1]), c = find(m.T[t + 2]);
                parent[b] = a; parent[find(c)] = find(a);
            }
            int nt = m.T.Count / 3;
            triLabel = new int[nt];
            var ids = new Dictionary<int, int>();
            for (int t = 0; t < nt; t++)
            {
                int root = find(m.T[t * 3]);
                int id; if (!ids.TryGetValue(root, out id)) { id = ids.Count; ids[root] = id; }
                triLabel[t] = id;
            }
            return ids.Count;
        }

        /// <summary>Quita los componentes con menos de 'minTriangles' triángulos o con menos de 'minFractionOfLargest' del más grande.</summary>
        public static TriMesh RemoveSmallComponents(TriMesh m, int minTriangles = 100, double minFractionOfLargest = 0.02)
        {
            int removed;
            return RemoveSmallComponents(m, minTriangles, minFractionOfLargest, out removed);
        }

        public static TriMesh RemoveSmallComponents(TriMesh m, int minTriangles, double minFractionOfLargest, out int removedComponents)
        {
            int[] lab; int n = ComponentLabels(m, out lab);
            removedComponents = 0;
            if (n <= 1) return Clone(m);
            var count = new int[n];
            foreach (int l in lab) count[l]++;
            int largest = count.Max();
            double thr = Math.Max(minTriangles, minFractionOfLargest * largest);
            var keep = new bool[n];
            for (int i = 0; i < n; i++) { keep[i] = count[i] >= thr || count[i] == largest; if (!keep[i]) removedComponents++; }
            var r = new TriMesh();
            r.V.AddRange(m.V);
            for (int t = 0; t < lab.Length; t++)
                if (keep[lab[t]]) { r.T.Add(m.T[t * 3]); r.T.Add(m.T[t * 3 + 1]); r.T.Add(m.T[t * 3 + 2]); }
            return Compact(r);
        }

        /// <summary>Se queda solo con el componente más grande.</summary>
        public static TriMesh KeepLargestComponent(TriMesh m)
        {
            int rem;
            return RemoveSmallComponents(m, int.MaxValue, 0, out rem);
        }

        // ---------------------------------------------------------------------
        //  Orientación coherente de las normales
        // ---------------------------------------------------------------------
        /// <summary>Hace que todas las caras de cada componente miren al mismo lado y, si el componente es cerrado, hacia afuera.</summary>
        public static TriMesh OrientConsistently(TriMesh m, out int flipped)
        {
            var r = Clone(m);
            int nt = r.T.Count / 3;
            flipped = 0;
            var emap = new Dictionary<long, List<int>>(LongKeyComparer.I);
            for (int t = 0; t < nt; t++)
                for (int e = 0; e < 3; e++)
                {
                    long k = EdgeKey(r.T[t * 3 + e], r.T[t * 3 + (e + 1) % 3]);
                    List<int> l; if (!emap.TryGetValue(k, out l)) { l = new List<int>(2); emap[k] = l; }
                    l.Add(t);
                }
            var visited = new bool[nt];
            var flip = new bool[nt];
            Func<int, int, int, bool> hasDir = (t, a, b) =>
            {
                for (int e = 0; e < 3; e++)
                    if (r.T[t * 3 + e] == a && r.T[t * 3 + (e + 1) % 3] == b) return true;
                return false;
            };
            for (int s = 0; s < nt; s++)
            {
                if (visited[s]) continue;
                var comp = new List<int>();
                var q = new Queue<int>(); q.Enqueue(s); visited[s] = true;
                while (q.Count > 0)
                {
                    int t = q.Dequeue(); comp.Add(t);
                    for (int e = 0; e < 3; e++)
                    {
                        int a = r.T[t * 3 + e], b = r.T[t * 3 + (e + 1) % 3];
                        var l = emap[EdgeKey(a, b)];
                        if (l.Count != 2) continue;
                        int o = l[0] == t ? l[1] : l[0];
                        if (visited[o]) continue;
                        // con la orientación actual de t (considerando su giro): arista a->b si no está girado
                        bool tDirAB = !flip[t];
                        bool oSame = hasDir(o, a, b);   // o usa a->b sin girar
                        // si t recorre a->b, o debe recorrer b->a (consistente)
                        bool oNeedsFlip = tDirAB ? oSame : !oSame;
                        flip[o] = oNeedsFlip;
                        visited[o] = true; q.Enqueue(o);
                    }
                }
                // volumen con signo del componente (con los giros ya decididos)
                double vol = 0;
                foreach (int t in comp)
                {
                    var a = r.V[r.T[t * 3]]; var b = r.V[r.T[t * 3 + 1]]; var c = r.V[r.T[t * 3 + 2]];
                    double v = Vector3.Dot(a, Vector3.Cross(b, c)) / 6.0;
                    vol += flip[t] ? -v : v;
                }
                if (vol < 0) foreach (int t in comp) flip[t] = !flip[t];
            }
            for (int t = 0; t < nt; t++)
                if (flip[t]) { int tmp = r.T[t * 3 + 1]; r.T[t * 3 + 1] = r.T[t * 3 + 2]; r.T[t * 3 + 2] = tmp; flipped++; }
            return r;
        }

        // ---------------------------------------------------------------------
        //  Reparar escaneo en un paso
        // ---------------------------------------------------------------------
        /// <summary>
        /// Soldar vértices, quitar islas, cerrar agujeros (hasta maxHolePerimeterMm; 0 = todos), normales coherentes y suavizado leve (Taubin).
        /// </summary>
        public static TriMesh Repair(TriMesh m, double maxHolePerimeterMm, int smoothIterations, out RepairReport report)
        {
            report = new RepairReport { Before = Analyze(m) };
            var r = Weld(m, 1e-4);
            int islands;
            r = RemoveSmallComponents(r, 50, 0.02, out islands);
            report.IslandsRemoved = islands;
            int filled;
            r = FillHoles(r, maxHolePerimeterMm, true, 15, null, out filled);
            report.HolesFilled = filled;
            int flipped;
            r = OrientConsistently(r, out flipped);
            report.FacesFlipped = flipped;
            if (smoothIterations > 0) r = SmoothTaubin(r, smoothIterations);
            report.After = Analyze(r);
            return r;
        }
    }
}
