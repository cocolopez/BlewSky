using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    public enum SplintBorder { Recto, Festoneado }
    public enum SplintCoverage { Herradura, PlacaCompleta }
    public enum SplintOcclusal { SeguirAnatomia, Plano, PlanoConRampas, Indentaciones }

    public sealed class SplintParams
    {
        /// <summary>Dirección en que se retira la férula (unitaria). Los dientes quedan del lado contrario.</summary>
        public Vector3 Removal = Vector3.UnitZ;
        public double Thickness = 2.0;       // espesor mínimo de la cáscara (mm)
        public double Gap = 0.10;            // holgura entre los dientes y la férula (mm)
        public double Voxel = 0.15;          // tamaño de vóxel del cálculo (mm); más grueso = más rápido pero menos ajuste
        public double Cell = 0.12;           // tamaño de celda del mapa de alturas (mm); se usa como máximo 0,12 aunque el vóxel sea más grueso
        /// <summary>Con indentaciones dinámicas: la arcada opuesta se barre por todas las posiciones que se pasen (ver BuildSplint con lista).</summary>
        public SplintBorder Border = SplintBorder.Festoneado;
        public double BorderOffset = 0;      // sube (+) o baja (−) el borde (mm)
        public SplintCoverage Coverage = SplintCoverage.Herradura;
        public SplintOcclusal Occlusal = SplintOcclusal.Plano;
        public double ImprintClearance = 0.0;   // holgura de las indentaciones del antagonista (mm)
        public List<Vector3> RampPoints = new List<Vector3>();   // puntos (sobre la malla) donde van las rampas caninas
        public double RampHeight = 2.0, RampLength = 6.0, RampWidth = 4.5;
    }

    public sealed class SplintResult
    {
        public TriMesh Mesh;
        public MeshStats Stats;
        public double VoxelUsed;
        public List<string> Warnings = new List<string>();
        /// <summary>Verificación sobre la arcada real: vértices del diente evaluados, atrapados dentro de la férula, atrapados al retirarla, y holgura mínima real (mm).</summary>
        public int VerifiedVertices, TrappedVertices, RemovalTrapped;
        public double MinClearance = double.NaN;
        public string FitSummary = "";
    }

    /// <summary>Mapa de alturas: para cada celda del plano (u,v), la mayor altura w de la superficie (lo que se ve desde el lado por el que se retira la férula).</summary>
    public sealed class HeightMap
    {
        public int NU, NV; public double U0, V0, Cell;
        public float[] H; public bool[] Has;
        public Vector3 U, V, W;
        public int Idx(int i, int j) { return i + NU * j; }

        public static void Basis(Vector3 w, out Vector3 u, out Vector3 v)
        {
            w = Vector3.Normalize(w);
            u = Vector3.Normalize(Vector3.Cross(w, Math.Abs(w.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY));
            v = Vector3.Cross(w, u);
        }

        public static HeightMap Build(TriMesh m, Vector3 w, double cell, double margin, double maxCells = 4e6)
        {
            var hm = new HeightMap { W = Vector3.Normalize(w), Cell = cell };
            Vector3 u, v; Basis(hm.W, out u, out v); hm.U = u; hm.V = v;
            double umin = double.MaxValue, vmin = double.MaxValue, umax = double.MinValue, vmax = double.MinValue;
            foreach (var p in m.V)
            {
                double a = Vector3.Dot(p, u), b = Vector3.Dot(p, v);
                umin = Math.Min(umin, a); umax = Math.Max(umax, a); vmin = Math.Min(vmin, b); vmax = Math.Max(vmax, b);
            }
            while (((umax - umin + 2 * margin) / hm.Cell) * ((vmax - vmin + 2 * margin) / hm.Cell) > maxCells) hm.Cell *= 1.25;
            hm.U0 = umin - margin; hm.V0 = vmin - margin;
            hm.NU = (int)Math.Ceiling((umax - umin + 2 * margin) / hm.Cell) + 1;
            hm.NV = (int)Math.Ceiling((vmax - vmin + 2 * margin) / hm.Cell) + 1;
            hm.H = new float[hm.NU * hm.NV]; hm.Has = new bool[hm.NU * hm.NV];
            hm.Rasterize(m);
            return hm;
        }

        /// <summary>Mapa de alturas de otra malla con exactamente la misma grilla y base que 'frame' (para combinar varias posiciones de la arcada opuesta).</summary>
        public static HeightMap BuildInFrame(TriMesh m, HeightMap frame)
        {
            var hm = new HeightMap { W = frame.W, U = frame.U, V = frame.V, Cell = frame.Cell, U0 = frame.U0, V0 = frame.V0, NU = frame.NU, NV = frame.NV };
            hm.H = new float[hm.NU * hm.NV]; hm.Has = new bool[hm.NU * hm.NV];
            hm.Rasterize(m);
            return hm;
        }

        void Rasterize(TriMesh m)
        {
            var hm = this; var u = U; var v = V;
            for (int i = 0; i < hm.H.Length; i++) hm.H[i] = float.MinValue;
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                var pa = m.V[m.T[t]]; var pb = m.V[m.T[t + 1]]; var pc = m.V[m.T[t + 2]];
                double ax = Vector3.Dot(pa, u), ay = Vector3.Dot(pa, v), az = Vector3.Dot(pa, hm.W);
                double bx = Vector3.Dot(pb, u), by = Vector3.Dot(pb, v), bz = Vector3.Dot(pb, hm.W);
                double cx = Vector3.Dot(pc, u), cy = Vector3.Dot(pc, v), cz = Vector3.Dot(pc, hm.W);
                double det = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
                if (Math.Abs(det) < 1e-12) continue;
                int i0 = Math.Max(0, (int)Math.Floor((Math.Min(ax, Math.Min(bx, cx)) - hm.U0) / hm.Cell));
                int i1 = Math.Min(hm.NU - 1, (int)Math.Ceiling((Math.Max(ax, Math.Max(bx, cx)) - hm.U0) / hm.Cell));
                int j0 = Math.Max(0, (int)Math.Floor((Math.Min(ay, Math.Min(by, cy)) - hm.V0) / hm.Cell));
                int j1 = Math.Min(hm.NV - 1, (int)Math.Ceiling((Math.Max(ay, Math.Max(by, cy)) - hm.V0) / hm.Cell));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double px = hm.U0 + i * hm.Cell - ax, py = hm.V0 + j * hm.Cell - ay;
                        double s = (px * (cy - ay) - (cx - ax) * py) / det;
                        double q = ((bx - ax) * py - px * (by - ay)) / det;
                        if (s < -1e-9 || q < -1e-9 || s + q > 1 + 1e-9) continue;
                        float h = (float)(az + s * (bz - az) + q * (cz - az));
                        int k = i + hm.NU * j;
                        if (h > hm.H[k]) { hm.H[k] = h; hm.Has[k] = true; }
                    }
            }
        }

        public bool TryCell(double u, double v, out int i, out int j)
        {
            i = (int)Math.Round((u - U0) / Cell); j = (int)Math.Round((v - V0) / Cell);
            return i >= 0 && j >= 0 && i < NU && j < NV;
        }
    }

    public static partial class MeshOps
    {
        // =====================================================================
        //  Mapa de socavados
        // =====================================================================
        /// <summary>
        /// Por cada vértice, cuánto queda "escondido" bajo la superficie que se ve desde el lado por el que se retira la férula (mm).
        /// 0 = no es socavado; valores altos = socavado profundo (ahí la férula necesita blockout).
        /// </summary>
        public static float[] UndercutMap(TriMesh m, Vector3 removal, double cell = 0.2)
        {
            var hm = HeightMap.Build(m, removal, cell, 2.0);
            var res = new float[m.V.Count];
            Parallel.For(0, m.V.Count, vi =>
            {
                var p = m.V[vi];
                int i, j;
                if (!hm.TryCell(Vector3.Dot(p, hm.U), Vector3.Dot(p, hm.V), out i, out j)) return;
                float w = Vector3.Dot(p, hm.W), hmin = float.MaxValue;
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        int a = i + di, b = j + dj;
                        if (a < 0 || b < 0 || a >= hm.NU || b >= hm.NV || !hm.Has[hm.Idx(a, b)]) continue;
                        hmin = Math.Min(hmin, hm.H[hm.Idx(a, b)]);
                    }
                if (hmin != float.MaxValue) res[vi] = Math.Max(0f, hmin - w - 0.02f);
            });
            return res;
        }

        /// <summary>Dirección de inserción sugerida: la que menos superficie deja mirando "para atrás" (menos socavado aproximado).</summary>
        public static Vector3 SuggestInsertion(TriMesh m, int samples = 400)
        {
            var area = new float[m.T.Count / 3]; var nrm = new Vector3[m.T.Count / 3];
            for (int t = 0; t < area.Length; t++)
            {
                var c = Vector3.Cross(m.V[m.T[t * 3 + 1]] - m.V[m.T[t * 3]], m.V[m.T[t * 3 + 2]] - m.V[m.T[t * 3]]);
                float l = c.Length(); area[t] = 0.5f * l; nrm[t] = l > 1e-12f ? c / l : Vector3.UnitZ;
            }
            Vector3 best = Vector3.UnitZ; double bestScore = double.MaxValue;
            double ga = Math.PI * (3 - Math.Sqrt(5));
            for (int s = 0; s < samples; s++)
            {
                double z = 1 - 2.0 * (s + 0.5) / samples, r = Math.Sqrt(Math.Max(0, 1 - z * z)), a = s * ga;
                var d = new Vector3((float)(r * Math.Cos(a)), (float)(r * Math.Sin(a)), (float)z);
                double score = 0;
                for (int t = 0; t < area.Length; t++) { float dp = Vector3.Dot(nrm[t], d); if (dp < 0) score += area[t] * -dp; }
                if (score < bestScore) { bestScore = score; best = d; }
            }
            return best;
        }

        // =====================================================================
        //  Mapa de contactos
        // =====================================================================
        /// <summary>Distancia (mm) de cada vértice de A a la superficie de B (se corta en maxDist).</summary>
        public static float[] DistanceMap(TriMesh a, TriMesh b, double maxDist)
        {
            Vector3 mn, mx; Bounds(b, out mn, out mx);
            float cs = (float)Math.Max(0.5, maxDist);
            int nx = (int)((mx.X - mn.X) / cs) + 3, ny = (int)((mx.Y - mn.Y) / cs) + 3, nz = (int)((mx.Z - mn.Z) / cs) + 3;
            var cells = new Dictionary<long, List<int>>();
            Func<int, int, int, long> key = (x, y, z) => ((long)x * 100003L + y) * 100019L + z;
            for (int t = 0; t + 2 < b.T.Count; t += 3)
            {
                var lo = Vector3.Min(b.V[b.T[t]], Vector3.Min(b.V[b.T[t + 1]], b.V[b.T[t + 2]]));
                var hi = Vector3.Max(b.V[b.T[t]], Vector3.Max(b.V[b.T[t + 1]], b.V[b.T[t + 2]]));
                int x0 = (int)Math.Floor((lo.X - mn.X) / cs) , x1 = (int)Math.Floor((hi.X - mn.X) / cs);
                int y0 = (int)Math.Floor((lo.Y - mn.Y) / cs), y1 = (int)Math.Floor((hi.Y - mn.Y) / cs);
                int z0 = (int)Math.Floor((lo.Z - mn.Z) / cs), z1 = (int)Math.Floor((hi.Z - mn.Z) / cs);
                for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                {
                    List<int> l; long k = key(x, y, z);
                    if (!cells.TryGetValue(k, out l)) { l = new List<int>(); cells[k] = l; }
                    l.Add(t);
                }
            }
            var res = new float[a.V.Count];
            float md2 = (float)(maxDist * maxDist);
            Parallel.For(0, a.V.Count, vi =>
            {
                var p = a.V[vi];
                int cx = (int)Math.Floor((p.X - mn.X) / cs), cy = (int)Math.Floor((p.Y - mn.Y) / cs), cz = (int)Math.Floor((p.Z - mn.Z) / cs);
                float best = md2;
                for (int dz = -1; dz <= 1; dz++) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    List<int> l;
                    if (!cells.TryGetValue(key(cx + dx, cy + dy, cz + dz), out l)) continue;
                    foreach (int t in l)
                    {
                        float d2 = DistSqPointTri(p, b.V[b.T[t]], b.V[b.T[t + 1]], b.V[b.T[t + 2]]);
                        if (d2 < best) best = d2;
                    }
                }
                res[vi] = (float)Math.Sqrt(best);
            });
            return res;
        }

        /// <summary>Abre (o cierra) una arcada: la mueve 'mm' a lo largo de 'dir' y la gira 'degrees' alrededor de un eje de bisagra aproximado.</summary>
        public static TriMesh OpenAboutHinge(TriMesh m, Vector3 translate, Vector3 pivot, Vector3 axis, double degrees)
        {
            var xf = Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromAxisAngle(Vector3.Normalize(axis), (float)(degrees * Math.PI / 180.0)) * Matrix4x4.CreateTranslation(pivot) * Matrix4x4.CreateTranslation(translate);
            return Transform(m, xf);
        }

        // =====================================================================
        //  Sólido a partir del mapa de alturas
        // =====================================================================
        static TriMesh TerrainSolid(HeightMap hm, bool[] mask, float wFar, float[] heights = null)
        {
            var H = heights ?? hm.H;
            var id = new int[hm.NU * hm.NV];
            var top = new TriMesh();
            for (int j = 0; j < hm.NV; j++)
                for (int i = 0; i < hm.NU; i++)
                {
                    int k = hm.Idx(i, j);
                    if (!mask[k]) { id[k] = -1; continue; }
                    id[k] = top.V.Count;
                    double u = hm.U0 + i * hm.Cell, v = hm.V0 + j * hm.Cell;
                    top.V.Add(hm.U * (float)u + hm.V * (float)v + hm.W * H[k]);
                }
            int n = top.V.Count;
            var r = new TriMesh();
            r.V.AddRange(top.V);
            for (int q = 0; q < n; q++) r.V.Add(top.V[q] - hm.W * (Vector3.Dot(top.V[q], hm.W) - wFar));   // mismo (u,v), altura wFar
            var edgeCount = new Dictionary<long, int>(LongKeyComparer.I);
            var edgeDir = new Dictionary<long, long>(LongKeyComparer.I);
            for (int j = 0; j + 1 < hm.NV; j++)
                for (int i = 0; i + 1 < hm.NU; i++)
                {
                    int a = id[hm.Idx(i, j)], b = id[hm.Idx(i + 1, j)], c = id[hm.Idx(i + 1, j + 1)], d = id[hm.Idx(i, j + 1)];
                    if (a < 0 || b < 0 || c < 0 || d < 0) continue;
                    r.T.Add(a); r.T.Add(b); r.T.Add(c); r.T.Add(a); r.T.Add(c); r.T.Add(d);
                    r.T.Add(n + a); r.T.Add(n + c); r.T.Add(n + b); r.T.Add(n + a); r.T.Add(n + d); r.T.Add(n + c);
                    foreach (var e in new[] { new[] { a, b }, new[] { b, c }, new[] { c, d }, new[] { d, a } })
                    {
                        long k = EdgeKey(e[0], e[1]); int cnt; edgeCount.TryGetValue(k, out cnt); edgeCount[k] = cnt + 1;
                    }
                }
            foreach (var kv in edgeCount)
            {
                if (kv.Value != 1) continue;
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xFFFFFFFF);
                r.T.Add(a); r.T.Add(b); r.T.Add(n + b); r.T.Add(a); r.T.Add(n + b); r.T.Add(n + a);
            }
            int flipped;
            return OrientConsistently(r, out flipped);
        }

        static bool[] DilateMask(bool[] m, int nu, int nv, int r)
        {
            var cur = m;
            for (int it = 0; it < r; it++)
            {
                var nx = (bool[])cur.Clone();
                for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++)
                {
                    if (cur[i + nu * j]) continue;
                    if ((i > 0 && cur[i - 1 + nu * j]) || (i < nu - 1 && cur[i + 1 + nu * j]) || (j > 0 && cur[i + nu * (j - 1)]) || (j < nv - 1 && cur[i + nu * (j + 1)])) nx[i + nu * j] = true;
                }
                cur = nx;
            }
            return cur;
        }

        static bool[] ErodeMask(bool[] m, int nu, int nv, int r)
        {
            var inv = m.Select(x => !x).ToArray();
            return DilateMask(inv, nu, nv, r).Select(x => !x).ToArray();
        }

        static bool[] LargestComponent2D(bool[] m, int nu, int nv)
        {
            var lab = new int[m.Length]; int next = 0; int best = -1, bestN = 0;
            var counts = new List<int>();
            var st = new Stack<int>();
            for (int s = 0; s < m.Length; s++)
            {
                if (!m[s] || lab[s] != 0) continue;
                next++; int cnt = 0; lab[s] = next; st.Push(s);
                while (st.Count > 0)
                {
                    int p = st.Pop(); cnt++;
                    int i = p % nu, j = p / nu;
                    if (i > 0 && m[p - 1] && lab[p - 1] == 0) { lab[p - 1] = next; st.Push(p - 1); }
                    if (i < nu - 1 && m[p + 1] && lab[p + 1] == 0) { lab[p + 1] = next; st.Push(p + 1); }
                    if (j > 0 && m[p - nu] && lab[p - nu] == 0) { lab[p - nu] = next; st.Push(p - nu); }
                    if (j < nv - 1 && m[p + nu] && lab[p + nu] == 0) { lab[p + nu] = next; st.Push(p + nu); }
                }
                counts.Add(cnt); if (cnt > bestN) { bestN = cnt; best = next; }
            }
            var res = new bool[m.Length];
            for (int p = 0; p < m.Length; p++) res[p] = lab[p] == best;
            return res;
        }

        static bool InPolygon(IList<Vector2> poly, double x, double y)
        {
            bool c = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].Y > y) != (poly[j].Y > y) && x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) c = !c;
            return c;
        }

        // =====================================================================
        //  Férula
        // =====================================================================
        /// <summary>
        /// Genera la férula como una cáscara alrededor de los dientes. 'border' es la curva cerrada (puntos sobre la malla) que marca el límite.
        /// Hace blockout de los socavados según p.Removal, deja holgura p.Gap y un espesor mínimo p.Thickness, y corta el borde recto o festoneado.
        /// 'antagonist' (opcional, ya colocado a la dimensión vertical elegida) se usa para las indentaciones.
        /// </summary>
        public static SplintResult BuildSplint(TriMesh arch, IList<Vector3> border, TriMesh antagonist, SplintParams p)
        {
            return BuildSplintMulti(arch, border, antagonist == null ? null : new List<TriMesh> { antagonist }, p);
        }

        /// <summary>
        /// Igual que arriba pero con varias posiciones de la arcada opuesta (reposo y excursiones): la superficie oclusal queda con la huella del
        /// barrido de todas ellas (indentaciones dinámicas).
        /// </summary>
        public static SplintResult BuildSplintMulti(TriMesh arch, IList<Vector3> border, IList<TriMesh> antagonists, SplintParams p)
        {
            if (arch == null || arch.T.Count == 0) throw new ArgumentException("Falta la arcada.");
            if (border == null || border.Count < 3) throw new ArgumentException("Dibujá el límite de la férula (al menos 3 puntos).");
            var res = new SplintResult();
            var W = Vector3.Normalize(p.Removal);
            var hm = HeightMap.Build(arch, W, Math.Min(p.Cell, 0.12), 6.0 + p.Gap + p.Thickness);
            int nu = hm.NU, nv = hm.NV; int N = nu * nv;

            // curva del límite en (u,v,w), remuestreada cada ~1 mm
            var cur = new List<Vector3>();
            for (int i = 0; i < border.Count; i++)
            {
                var a = border[i]; var b = border[(i + 1) % border.Count];
                int steps = Math.Max(1, (int)Math.Ceiling(Vector3.Distance(a, b) / 1.0f));
                for (int s = 0; s < steps; s++) cur.Add(Vector3.Lerp(a, b, (float)s / steps));
            }
            var cu = cur.Select(q => (float)Vector3.Dot(q, hm.U)).ToArray();
            var cv = cur.Select(q => (float)Vector3.Dot(q, hm.V)).ToArray();
            var cw = cur.Select(q => (float)Vector3.Dot(q, hm.W)).ToArray();
            var poly = cur.Select((q, i) => new Vector2(cu[i], cv[i])).ToList();
            float wMean = cw.Average();

            // altura del borde en cada celda (festoneado: interpolación de las alturas de la curva; recto: plano)
            var wLim = new float[N];
            Parallel.For(0, nv, j =>
            {
                for (int i = 0; i < nu; i++)
                {
                    if (p.Border == SplintBorder.Recto) { wLim[i + nu * j] = wMean + (float)p.BorderOffset; continue; }
                    double u = hm.U0 + i * hm.Cell, v = hm.V0 + j * hm.Cell, sw = 0, sv = 0;
                    for (int k = 0; k < cu.Length; k++)
                    {
                        double d2 = (cu[k] - u) * (cu[k] - u) + (cv[k] - v) * (cv[k] - v);
                        double wgt = 1.0 / (d2 * d2 + 1e-6);   // pesos fuertes para los puntos cercanos
                        sw += wgt; sv += wgt * cw[k];
                    }
                    wLim[i + nu * j] = (float)(sv / sw) + (float)p.BorderOffset;
                }
            });

            // huella: dentro de la curva (placa completa) o donde la superficie queda por encima del borde (herradura)
            var F = new bool[N];
            int near = (int)Math.Ceiling(2.0 / hm.Cell);
            var inPoly = new bool[N];
            Parallel.For(0, nv, j =>
            {
                for (int i = 0; i < nu; i++)
                    inPoly[i + nu * j] = InPolygon(poly, hm.U0 + i * hm.Cell, hm.V0 + j * hm.Cell);
            });
            var nearPoly = DilateMask(inPoly, nu, nv, near);
            for (int k = 0; k < N; k++)
            {
                bool above = hm.Has[k] && hm.H[k] >= wLim[k];
                F[k] = p.Coverage == SplintCoverage.PlacaCompleta ? (inPoly[k] || (nearPoly[k] && above)) : (nearPoly[k] && above);
            }
            F = ErodeMask(DilateMask(F, nu, nv, 3), nu, nv, 3);   // cierra huecos chicos
            F = LargestComponent2D(F, nu, nv);
            // la pared del bloque pasa por los centros de las celdas del borde: se ensancha una celda para que quede por FUERA de la silueta del diente
            var F0 = (bool[])F.Clone();
            F = DilateMask(F, nu, nv, 1);

            // alturas en la huella (se rellenan los huecos de datos)
            var H = (float[])hm.H.Clone(); var has = (bool[])hm.Has.Clone();
            // la celda extra del borde toma la altura MÁXIMA de sus vecinas: la pared sale vertical justo después de la silueta (error siempre hacia afuera, nunca dentro del diente)
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++)
            {
                int k = i + nu * j;
                if (!F[k] || F0[k]) continue;
                float mxh = float.MinValue; bool any = false;
                for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                {
                    int a = i + di, b = j + dj;
                    if (a < 0 || b < 0 || a >= nu || b >= nv) continue;
                    int kk = a + nu * b;
                    if (F0[kk] && hm.Has[kk]) { mxh = Math.Max(mxh, hm.H[kk]); any = true; }
                }
                if (any) { H[k] = mxh; has[k] = true; }
            }
            for (int pass = 0; pass < 80; pass++)
            {
                bool any = false;
                var nh = (float[])H.Clone(); var nhas = (bool[])has.Clone();
                for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++)
                {
                    int k = i + nu * j;
                    if (!F[k] || has[k]) continue;
                    float s = 0; int c = 0;
                    if (i > 0 && has[k - 1]) { s += H[k - 1]; c++; } if (i < nu - 1 && has[k + 1]) { s += H[k + 1]; c++; }
                    if (j > 0 && has[k - nu]) { s += H[k - nu]; c++; } if (j < nv - 1 && has[k + nu]) { s += H[k + nu]; c++; }
                    if (c > 0) { nh[k] = s / c; nhas[k] = true; any = true; }
                }
                H = nh; has = nhas;
                if (!any) break;
            }
            for (int k = 0; k < N; k++) if (F[k] && !has[k]) F[k] = false;
            F = LargestComponent2D(F, nu, nv);
            if (!F.Any(x => x)) throw new InvalidOperationException("No se pudo delimitar la zona de la férula: revisá la curva del límite y la dirección de inserción.");

            // sólido del bloque de dientes (con blockout): todo lo que está bajo la superficie visible dentro de la huella
            float wMinLim = float.MaxValue, wMaxH = float.MinValue;
            for (int k = 0; k < N; k++) if (F[k]) { wMinLim = Math.Min(wMinLim, wLim[k]); wMaxH = Math.Max(wMaxH, H[k]); }
            float wFar = wMinLim - 1.5f;
            var block = TerrainSolid(hm, F, wFar, H);
            res.VoxelUsed = p.Voxel;

            double total = p.Gap + p.Thickness;
            Vector3 mn, mx; Bounds(block, out mn, out mx);
            double extraTop = total + 1.0 + (p.Occlusal == SplintOcclusal.PlanoConRampas ? p.RampHeight + 1 : 0);
            var lo = mn - new Vector3((float)(total + 1));
            var hi = mx + new Vector3((float)(total + 1)) + W * (float)extraTop;
            var g = MakeGrid(Vector3.Min(lo, mn), Vector3.Max(hi, mx), p.Voxel, 3 * p.Voxel, 30000000);
            if (g.Step > p.Voxel * 1.001) { res.VoxelUsed = g.Step; res.Warnings.Add("La zona es grande: el vóxel se agrandó a " + g.Step.ToString("0.00") + " mm para que entre en memoria (menos precisión)."); }
            var f = SignedDistance(block, g);   // negativo dentro del bloque

            // distancia 2D (mm) al borde de la huella, negativa adentro
            var d2in = new float[N]; var d2out = new float[N];
            for (int k = 0; k < N; k++) { d2in[k] = F[k] ? 1e20f : 0f; d2out[k] = F[k] ? 0f : 1e20f; }
            Edt(d2in, nu, nv, 1); Edt(d2out, nu, nv, 1);
            var foot = new float[N];
            for (int k = 0; k < N; k++) foot[k] = F[k] ? -(float)((Math.Sqrt(d2in[k]) - 0.5) * hm.Cell) : (float)((Math.Sqrt(d2out[k]) - 0.5) * hm.Cell);

            // sólido del antagonista (indentaciones)
            float[] fa = null;
            if (p.Occlusal == SplintOcclusal.Indentaciones)
            {
                var ants = antagonists == null ? new List<TriMesh>() : antagonists.Where(a => a != null && a.T.Count > 0).ToList();
                if (ants.Count == 0) res.Warnings.Add("Para las indentaciones hace falta importar la arcada opuesta: se hizo una superficie plana.");
                else
                {
                    // barrido: por celda, la superficie más baja de todas las posiciones (el envolvente de la arcada opuesta)
                    var am = HeightMap.Build(ants[0], -W, hm.Cell, 2.0);
                    for (int q = 1; q < ants.Count; q++)
                    {
                        var other = HeightMap.BuildInFrame(ants[q], am);
                        for (int k = 0; k < am.H.Length; k++)
                            if (other.Has[k] && (!am.Has[k] || other.H[k] > am.H[k])) { am.H[k] = other.H[k]; am.Has[k] = true; }
                    }
                    var amask = new bool[am.NU * am.NV];
                    var footDil = new Func<double, double, bool>((u, v) => { int i, j; return hm.TryCell(u, v, out i, out j) && foot[i + nu * j] < total + 2.0; });
                    int cnt = 0;
                    for (int j = 0; j < am.NV; j++) for (int i = 0; i < am.NU; i++)
                    {
                        int k = i + am.NU * j;
                        if (!am.Has[k]) continue;
                        var wp = am.U * (float)(am.U0 + i * am.Cell) + am.V * (float)(am.V0 + j * am.Cell);
                        if (footDil(Vector3.Dot(wp, hm.U), Vector3.Dot(wp, hm.V))) { amask[k] = true; cnt++; }
                    }
                    if (cnt > 10)
                    {
                        float aFar = (float)(am.H.Where((h, k) => amask[k]).Min() - 25.0);
                        var asolid = TerrainSolid(am, amask, aFar);
                        fa = SignedDistance(asolid, g);
                        if (ants.Count > 1) res.Warnings.Add("Indentaciones dinámicas: se barrieron " + ants.Count + " posiciones de la arcada opuesta.");
                    }
                    else res.Warnings.Add("La arcada opuesta no se superpone con la férula: revisá la dimensión vertical.");
                }
            }
            Vector3[] wedges = null; var wedgeMeshes = new List<TriMesh>();
            float wPlane = wMaxH + (float)total;
            if (p.Occlusal == SplintOcclusal.PlanoConRampas)
                foreach (var rp in p.RampPoints)
                {
                    var wedge = BuildRamp(rp, W, hm, F, nu, nv, wPlane, p);
                    if (wedge != null) wedgeMeshes.Add(wedge);
                }
            var wedgeSd = wedgeMeshes.Select(wm => SignedDistance(wm, g)).ToList();

            // armado del campo final (positivo adentro de la férula)
            var org = g.Origin; float step = g.Step; int gx = g.NX, gy = g.NY;
            long cells = g.Count;
            float gap = (float)p.Gap, tot = (float)total;
            bool plane = p.Occlusal != SplintOcclusal.SeguirAnatomia;
            var U = hm.U; var V = hm.V; double U0 = hm.U0, V0 = hm.V0, cell = hm.Cell;
            Parallel.For(0, (int)((cells + 65535) / 65536), blk =>
            {
                long s0 = blk * 65536L, e0 = Math.Min(cells, s0 + 65536);
                for (long idx = s0; idx < e0; idx++)
                {
                    float sd = f[idx];
                    float inner = gap - sd;            // dentro del bloque + holgura
                    float outer = tot - sd;            // dentro del bloque + holgura + espesor
                    int i = (int)(idx % gx); long rest = idx / gx; int j = (int)(rest % gy); int k = (int)(rest / gy);
                    var pos = org + new Vector3(i * step, j * step, k * step);
                    float u = Vector3.Dot(pos, U), v = Vector3.Dot(pos, V), w = Vector3.Dot(pos, W);
                    int ci = (int)Math.Round((u - U0) / cell), cj = (int)Math.Round((v - V0) / cell);
                    bool inGrid = ci >= 0 && cj >= 0 && ci < nu && cj < nv;
                    int ck = inGrid ? ci + nu * cj : 0;
                    if (plane && inGrid)
                    {
                        float slab = Math.Min(wPlane - w, tot - foot[ck]);   // losa plana sobre la huella (ensanchada por holgura + espesor)
                        if (slab > outer) outer = slab;
                    }
                    for (int q = 0; q < wedgeSd.Count; q++) if (-wedgeSd[q][idx] > outer) outer = -wedgeSd[q][idx];
                    if (fa != null) { float imp = fa[idx] - (float)p.ImprintClearance; if (imp < outer) outer = imp; }
                    float val = Math.Min(outer, -inner);
                    if (inGrid) { float cut = w - wLim[ck]; if (cut < val) val = cut; }
                    else val = -1f;
                    f[idx] = val;
                }
            });
            VerifyFit(arch, f, g, hm, F, wLim, W, res);
            var mesh = Extract(f, g);
            mesh = KeepLargestComponent(mesh);
            mesh = RepairNonManifold(mesh);
            mesh = SmoothTaubin(mesh, 3);
            res.Mesh = mesh; res.Stats = Analyze(mesh);
            if (!res.Stats.Watertight) res.Warnings.Add("La malla de la férula no quedó perfectamente cerrada (" + res.Stats.NonManifoldEdges + " aristas problemáticas): revisala en Editar malla antes de imprimir.");
            return res;
        }

        static float SampleField(float[] f, Grid g, Vector3 pos, out bool ok)
        {
            float x = (pos.X - g.Origin.X) / g.Step, y = (pos.Y - g.Origin.Y) / g.Step, z = (pos.Z - g.Origin.Z) / g.Step;
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y), k = (int)Math.Floor(z);
            ok = i >= 0 && j >= 0 && k >= 0 && i < g.NX - 1 && j < g.NY - 1 && k < g.NZ - 1;
            if (!ok) return 0;
            float fx = x - i, fy = y - j, fz = z - k;
            long b = i + (long)g.NX * (j + (long)g.NY * k);
            long sx = 1, sy = g.NX, sz = (long)g.NX * g.NY;
            float c00 = f[b] * (1 - fx) + f[b + sx] * fx, c10 = f[b + sy] * (1 - fx) + f[b + sy + sx] * fx;
            float c01 = f[b + sz] * (1 - fx) + f[b + sz + sx] * fx, c11 = f[b + sz + sy] * (1 - fx) + f[b + sz + sy + sx] * fx;
            float c0 = c00 * (1 - fy) + c10 * fy, c1 = c01 * (1 - fy) + c11 * fy;
            return c0 * (1 - fz) + c1 * fz;
        }

        /// <summary>
        /// Controla el resultado sobre la arcada real: holgura mínima (distancia de los dientes a la cara interior de la férula),
        /// vértices que quedan dentro de la férula y vértices que quedan atrapados al retirarla en la dirección de inserción.
        /// </summary>
        static void VerifyFit(TriMesh arch, float[] f, Grid g, HeightMap hm, bool[] F, float[] wLim, Vector3 W, SplintResult res)
        {
            int verified = 0, trapped = 0, moveTrapped = 0; double minClear = double.MaxValue;
            float[] steps = { 0.3f, 1.0f, 3.0f };
            int stride = Math.Max(1, arch.V.Count / 200000);
            for (int vi = 0; vi < arch.V.Count; vi += stride)
            {
                var pos = arch.V[vi];
                int ci, cj;
                if (!hm.TryCell(Vector3.Dot(pos, hm.U), Vector3.Dot(pos, hm.V), out ci, out cj)) continue;
                int ck = ci + hm.NU * cj;
                if (!F[ck] || Vector3.Dot(pos, hm.W) < wLim[ck] + 0.3f) continue;     // solo lo que queda dentro de la férula, por encima del borde
                bool ok; float fv = SampleField(f, g, pos, out ok);
                if (!ok) continue;
                verified++;
                if (fv > 0.02f) trapped++; else minClear = Math.Min(minClear, -fv);
                foreach (float t in steps)
                {
                    bool ok2; float fm = SampleField(f, g, pos - W * t, out ok2);
                    if (ok2 && fm > 0.02f) { moveTrapped++; break; }
                }
            }
            res.VerifiedVertices = verified; res.TrappedVertices = trapped; res.RemovalTrapped = moveTrapped;
            res.MinClearance = minClear == double.MaxValue ? double.NaN : minClear;
            if (verified == 0) { res.FitSummary = "No hubo vértices para verificar el ajuste."; return; }
            res.FitSummary = "Ajuste verificado en " + verified.ToString("N0") + " puntos de la arcada: holgura mínima " + (double.IsNaN(res.MinClearance) ? "—" : res.MinClearance.ToString("0.00")) + " mm, " +
                             trapped + " dentro de la férula, " + moveTrapped + " atrapados al retirarla.";
            if (trapped > 0.002 * verified || moveTrapped > 0)
                res.Warnings.Add("Verificación del ajuste: " + moveTrapped + " punto(s) de la arcada quedarían atrapados al retirar la férula y " + trapped + " dentro de ella. Probá con un vóxel más fino, otra dirección de inserción o más holgura.");
        }

        /// <summary>Rampa canina simple: una cuña apoyada sobre el plano oclusal, alta del lado de adentro del arco y baja hacia afuera.</summary>
        static TriMesh BuildRamp(Vector3 point, Vector3 W, HeightMap hm, bool[] F, int nu, int nv, float wPlane, SplintParams p)
        {
            double cu = 0, cv = 0; int n = 0;
            for (int j = 0; j < nv; j++) for (int i = 0; i < nu; i++) if (F[i + nu * j]) { cu += hm.U0 + i * hm.Cell; cv += hm.V0 + j * hm.Cell; n++; }
            if (n == 0) return null;
            cu /= n; cv /= n;
            double pu = Vector3.Dot(point, hm.U), pv = Vector3.Dot(point, hm.V);
            var outDir = new Vector2((float)(pu - cu), (float)(pv - cv));
            if (outDir.Length() < 1e-3f) return null;
            outDir = Vector2.Normalize(outDir);
            var tan = new Vector2(-outDir.Y, outDir.X);
            Func<double, double, double, Vector3> P = (a, b, h) =>
            {
                double uu = pu + outDir.X * a + tan.X * b, vv = pv + outDir.Y * a + tan.Y * b;
                return hm.U * (float)uu + hm.V * (float)vv + W * (float)h;
            };
            double L = p.RampLength / 2, Wd = p.RampWidth / 2, h0 = wPlane - 0.3, h1 = wPlane + p.RampHeight;
            // cuña: base rectangular en el plano; la cara alta (hacia adentro) mide RampHeight y baja a 0 hacia afuera
            var m = new TriMesh();
            m.V.Add(P(-L, -Wd, h0)); m.V.Add(P(L, -Wd, h0)); m.V.Add(P(L, Wd, h0)); m.V.Add(P(-L, Wd, h0));
            m.V.Add(P(-L, -Wd, h1)); m.V.Add(P(-L, Wd, h1));
            m.V.Add(P(L, -Wd, wPlane)); m.V.Add(P(L, Wd, wPlane));
            int[][] faces = { new[] {0,2,1}, new[] {0,3,2}, new[] {0,1,6}, new[] {0,6,4}, new[] {3,5,7}, new[] {3,7,2}, new[] {0,4,5}, new[] {0,5,3}, new[] {1,2,7}, new[] {1,7,6}, new[] {4,6,7}, new[] {4,7,5} };
            foreach (var f in faces) { m.T.Add(f[0]); m.T.Add(f[1]); m.T.Add(f[2]); }
            int fl; return OrientConsistently(m, out fl);
        }
    }
}
