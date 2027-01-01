using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Reducción de triángulos (se suma a MeshOps).</summary>
    public static partial class MeshOps
    {
        /// <summary>
        /// Reduce la malla a unos 'targetTriangles' triángulos colapsando aristas con la métrica de error cuádrico (Garland-Heckbert).
        /// Cuida los bordes abiertos y evita dar vuelta triángulos. Puede quedarse algo por encima del objetivo si no hay más colapsos válidos.
        /// </summary>
        public static TriMesh Decimate(TriMesh m, int targetTriangles)
        {
            int nv = m.V.Count, nf = m.T.Count / 3;
            if (targetTriangles >= nf || nf == 0) return Clone(m);
            if (targetTriangles < 4) targetTriangles = 4;

            var pos = new Vector3[nv];
            for (int i = 0; i < nv; i++) pos[i] = m.V[i];
            var fv = new int[nf * 3];
            for (int i = 0; i < fv.Length; i++) fv[i] = m.T[i];
            var alive = new bool[nf];
            var vAlive = new bool[nv];
            var vf = new List<int>[nv];
            for (int i = 0; i < nv; i++) vf[i] = new List<int>(6);
            for (int f = 0; f < nf; f++)
            {
                alive[f] = true;
                for (int e = 0; e < 3; e++) { vf[fv[f * 3 + e]].Add(f); vAlive[fv[f * 3 + e]] = true; }
            }

            // cuádricas por vértice: [a²,ab,ac,ad,b²,bc,bd,c²,cd,d²]
            var Q = new double[nv][];
            for (int i = 0; i < nv; i++) Q[i] = new double[10];
            Action<double[], double, double, double, double, double> addPlane = (q, a, b, c, d, w) =>
            {
                q[0] += w * a * a; q[1] += w * a * b; q[2] += w * a * c; q[3] += w * a * d;
                q[4] += w * b * b; q[5] += w * b * c; q[6] += w * b * d;
                q[7] += w * c * c; q[8] += w * c * d; q[9] += w * d * d;
            };
            var edgeFaces = new Dictionary<long, int>(LongKeyComparer.I);
            for (int f = 0; f < nf; f++)
            {
                int a = fv[f * 3], b = fv[f * 3 + 1], c = fv[f * 3 + 2];
                var n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
                double area = 0.5 * n.Length();
                if (area < 1e-14) continue;
                var nn = n / n.Length();
                double d = -Vector3.Dot(nn, pos[a]);
                foreach (int v in new[] { a, b, c }) addPlane(Q[v], nn.X, nn.Y, nn.Z, d, area);
                for (int e = 0; e < 3; e++)
                {
                    long k = EdgeKey(fv[f * 3 + e], fv[f * 3 + (e + 1) % 3]);
                    int cnt; edgeFaces.TryGetValue(k, out cnt); edgeFaces[k] = cnt + 1;
                }
            }
            var isBoundary = new bool[nv];
            foreach (var kv in edgeFaces)
            {
                if (kv.Value != 1) continue;
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xFFFFFFFF);
                isBoundary[a] = true; isBoundary[b] = true;
            }
            // penalización de borde: plano que contiene la arista y es perpendicular a su cara
            for (int f = 0; f < nf; f++)
                for (int e = 0; e < 3; e++)
                {
                    int a = fv[f * 3 + e], b = fv[f * 3 + (e + 1) % 3], c = fv[f * 3 + (e + 2) % 3];
                    if (edgeFaces[EdgeKey(a, b)] != 1) continue;
                    var fn = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
                    if (fn.Length() < 1e-14f) continue;
                    fn = Vector3.Normalize(fn);
                    var pn = Vector3.Cross(pos[b] - pos[a], fn);
                    if (pn.Length() < 1e-14f) continue;
                    pn = Vector3.Normalize(pn);
                    double d = -Vector3.Dot(pn, pos[a]);
                    double w = 100.0 * Vector3.Distance(pos[a], pos[b]);
                    addPlane(Q[a], pn.X, pn.Y, pn.Z, d, w); addPlane(Q[b], pn.X, pn.Y, pn.Z, d, w);
                }

            var ver = new int[nv];
            var pq = new PriorityQueue<(int u, int v, int vu, int vv, float x, float y, float z), double>();
            Func<int, int, bool> boundaryEdge = (u, v) => isBoundary[u] && isBoundary[v] && edgeFaces.ContainsKey(EdgeKey(u, v)) && edgeFaces[EdgeKey(u, v)] == 1;

            Func<double[], Vector3, double> err = (q, p) =>
            {
                double x = p.X, y = p.Y, z = p.Z;
                return q[0] * x * x + 2 * q[1] * x * y + 2 * q[2] * x * z + 2 * q[3] * x + q[4] * y * y + 2 * q[5] * y * z + 2 * q[6] * y + q[7] * z * z + 2 * q[8] * z + q[9];
            };
            Action<int, int> push = (u, v) =>
            {
                var q = new double[10];
                for (int i = 0; i < 10; i++) q[i] = Q[u][i] + Q[v][i];
                Vector3 best; double bestErr;
                var pu = pos[u]; var pv = pos[v];
                if (isBoundary[u] && !isBoundary[v]) { best = pu; bestErr = err(q, pu); }
                else if (isBoundary[v] && !isBoundary[u]) { best = pv; bestErr = err(q, pv); }
                else
                {
                    best = (pu + pv) * 0.5f; bestErr = err(q, best);
                    double eu = err(q, pu), ev = err(q, pv);
                    if (eu < bestErr) { best = pu; bestErr = eu; }
                    if (ev < bestErr) { best = pv; bestErr = ev; }
                    if (!isBoundary[u] && !isBoundary[v])
                    {
                        // posición óptima si el sistema 3x3 tiene solución estable
                        double a = q[0], b = q[1], c = q[2], d = q[4], e = q[5], f = q[7];
                        double det = a * (d * f - e * e) - b * (b * f - e * c) + c * (b * e - d * c);
                        if (Math.Abs(det) > 1e-10)
                        {
                            double r0 = -q[3], r1 = -q[6], r2 = -q[8];
                            double x = (r0 * (d * f - e * e) - b * (r1 * f - e * r2) + c * (r1 * e - d * r2)) / det;
                            double y = (a * (r1 * f - e * r2) - r0 * (b * f - e * c) + c * (b * r2 - r1 * c)) / det;
                            double z = (a * (d * r2 - r1 * e) - b * (b * r2 - r1 * c) + r0 * (b * e - d * c)) / det;
                            var opt = new Vector3((float)x, (float)y, (float)z);
                            if (Vector3.Distance(opt, (pu + pv) * 0.5f) < 2 * Vector3.Distance(pu, pv))
                            {
                                double eo = err(q, opt);
                                if (eo < bestErr) { best = opt; bestErr = eo; }
                            }
                        }
                    }
                }
                pq.Enqueue((u, v, ver[u], ver[v], best.X, best.Y, best.Z), Math.Max(0, bestErr));
            };
            foreach (long k in edgeFaces.Keys) push((int)(k >> 32), (int)(k & 0xFFFFFFFF));

            int faces = nf;
            var neighU = new HashSet<int>();
            while (faces > targetTriangles && pq.Count > 0)
            {
                var it = pq.Dequeue();
                int u = it.u, v = it.v;
                if (!vAlive[u] || !vAlive[v] || ver[u] != it.vu || ver[v] != it.vv) continue;
                var np = new Vector3(it.x, it.y, it.z);

                // caras compartidas y vecinos comunes (condición de enlace: no crear geometría no-manifold)
                int shared = 0;
                neighU.Clear();
                foreach (int f in vf[u])
                {
                    if (!alive[f]) continue;
                    bool hasV = fv[f * 3] == v || fv[f * 3 + 1] == v || fv[f * 3 + 2] == v;
                    if (hasV) shared++;
                    for (int e = 0; e < 3; e++) if (fv[f * 3 + e] != u) neighU.Add(fv[f * 3 + e]);
                }
                if (shared == 0) continue;
                int common = 0;
                var seenV = new HashSet<int>();
                foreach (int f in vf[v])
                {
                    if (!alive[f]) continue;
                    for (int e = 0; e < 3; e++) { int w = fv[f * 3 + e]; if (w != v && w != u && seenV.Add(w) && neighU.Contains(w)) common++; }
                }
                if (common != shared) continue;
                if (isBoundary[u] && isBoundary[v] && !boundaryEdge(u, v)) continue;   // uniría dos bordes distintos

                // no dar vuelta ni aplastar triángulos
                bool bad = false;
                for (int side = 0; side < 2 && !bad; side++)
                {
                    int x = side == 0 ? u : v;
                    foreach (int f in vf[x])
                    {
                        if (!alive[f]) continue;
                        int a = fv[f * 3], b = fv[f * 3 + 1], c = fv[f * 3 + 2];
                        bool hasU = a == u || b == u || c == u, hasV = a == v || b == v || c == v;
                        if (hasU && hasV) continue;
                        var pa = pos[a]; var pb = pos[b]; var pc = pos[c];
                        var n0 = Vector3.Cross(pb - pa, pc - pa);
                        if (a == u || a == v) pa = np; if (b == u || b == v) pb = np; if (c == u || c == v) pc = np;
                        var n1 = Vector3.Cross(pb - pa, pc - pa);
                        float l0 = n0.Length(), l1 = n1.Length();
                        if (l0 < 1e-14f) continue;
                        if (l1 < 1e-12f || Vector3.Dot(n0, n1) / (l0 * l1) < 0.25f) { bad = true; break; }
                    }
                }
                if (bad) continue;

                // colapsar v en u
                pos[u] = np;
                for (int i = 0; i < 10; i++) Q[u][i] += Q[v][i];
                isBoundary[u] = isBoundary[u] || isBoundary[v];
                foreach (int f in vf[v])
                {
                    if (!alive[f]) continue;
                    bool hasU = fv[f * 3] == u || fv[f * 3 + 1] == u || fv[f * 3 + 2] == u;
                    if (hasU) { alive[f] = false; faces--; continue; }
                    for (int e = 0; e < 3; e++) if (fv[f * 3 + e] == v) fv[f * 3 + e] = u;
                    vf[u].Add(f);
                }
                vAlive[v] = false; vf[v].Clear();
                ver[u]++;
                vf[u].RemoveAll(f => !alive[f]);
                var nbs = new HashSet<int>();
                foreach (int f in vf[u]) for (int e = 0; e < 3; e++) if (fv[f * 3 + e] != u) nbs.Add(fv[f * 3 + e]);
                foreach (int w in nbs)
                {
                    long k = EdgeKey(u, w);
                    if (!edgeFaces.ContainsKey(k)) edgeFaces[k] = 2;
                    push(u, w);
                }
            }

            var r = new TriMesh();
            var remap = new int[nv];
            for (int i = 0; i < nv; i++) remap[i] = -1;
            for (int f = 0; f < nf; f++)
            {
                if (!alive[f]) continue;
                int a = fv[f * 3], b = fv[f * 3 + 1], c = fv[f * 3 + 2];
                if (a == b || b == c || a == c) continue;
                foreach (int v in new[] { a, b, c })
                    if (remap[v] < 0) { remap[v] = r.V.Count; r.V.Add(pos[v]); }
                r.T.Add(remap[a]); r.T.Add(remap[b]); r.T.Add(remap[c]);
            }
            return r;
        }
    }
}
