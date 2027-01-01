using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    public enum BoolOp { Union, Intersect, Subtract }

    /// <summary>
    /// Comparador para claves long de aristas (a&lt;&lt;32|b). El hash por defecto de long hace XOR de las dos mitades y,
    /// con vértices vecinos, casi todas las claves caen en el mismo casillero (se vuelve lentísimo).
    /// </summary>
    sealed class LongKeyComparer : IEqualityComparer<long>
    {
        public static readonly LongKeyComparer I = new LongKeyComparer();
        public bool Equals(long x, long y) { return x == y; }
        public int GetHashCode(long k) { return (int)(((ulong)k * 0x9E3779B97F4A7C15UL) >> 32); }
    }

    /// <summary>Resumen de una malla: tamaño, si es hermética (watertight), área y volumen.</summary>
    public sealed class MeshStats
    {
        public int Vertices, Triangles;
        public int BoundaryEdges;      // aristas abiertas (agujeros)
        public int NonManifoldEdges;   // aristas compartidas por más de dos triángulos o con orientación repetida
        public double Area;            // mm²
        public double Volume;          // mm³ (con signo; positivo si las normales apuntan hacia afuera)
        public bool Watertight { get { return Triangles > 0 && BoundaryEdges == 0 && NonManifoldEdges == 0; } }
        public override string ToString()
        {
            return Triangles + " triángulos, " + (Watertight ? "hermética" : "NO hermética (" + BoundaryEdges + " aristas abiertas)");
        }
    }

    /// <summary>
    /// Operaciones de malla compartidas por todos los módulos (sin interfaz). Ninguna modifica la malla de entrada:
    /// siempre devuelven una malla nueva (por eso el historial de deshacer puede guardar referencias).
    /// Se completa la clase MeshOps que ya existía en StlReader.cs (Cluster).
    /// </summary>
    public static partial class MeshOps
    {
        // =====================================================================
        //  Utilidades básicas
        // =====================================================================
        public static TriMesh Clone(TriMesh m)
        {
            var r = new TriMesh();
            r.V.AddRange(m.V);
            r.T.AddRange(m.T);
            return r;
        }

        public static bool Bounds(TriMesh m, out Vector3 min, out Vector3 max)
        {
            min = new Vector3(float.MaxValue); max = new Vector3(float.MinValue);
            if (m == null || m.V.Count == 0) { min = max = Vector3.Zero; return false; }
            foreach (var v in m.V) { min = Vector3.Min(min, v); max = Vector3.Max(max, v); }
            return true;
        }

        /// <summary>Unión simple: junta varias mallas en una sola (sin booleana; las partes que se cruzan se superponen).</summary>
        public static TriMesh Merge(IEnumerable<TriMesh> meshes)
        {
            var r = new TriMesh();
            foreach (var m in meshes)
            {
                if (m == null) continue;
                int off = r.V.Count;
                r.V.AddRange(m.V);
                foreach (int t in m.T) r.T.Add(t + off);
            }
            return r;
        }

        public static TriMesh Merge(TriMesh a, TriMesh b) { return Merge(new[] { a, b }); }

        public static TriMesh Transform(TriMesh m, Matrix4x4 xf)
        {
            var r = new TriMesh();
            r.V.Capacity = m.V.Count;
            foreach (var v in m.V) r.V.Add(Vector3.Transform(v, xf));
            r.T.AddRange(m.T);
            // una reflexión invierte la orientación de los triángulos
            if (xf.GetDeterminant() < 0) FlipInPlace(r);
            return r;
        }

        public static TriMesh Translate(TriMesh m, Vector3 d) { return Transform(m, Matrix4x4.CreateTranslation(d)); }

        public static TriMesh FlipNormals(TriMesh m)
        {
            var r = Clone(m);
            FlipInPlace(r);
            return r;
        }

        static void FlipInPlace(TriMesh m)
        {
            for (int i = 0; i + 2 < m.T.Count; i += 3) { int t = m.T[i + 1]; m.T[i + 1] = m.T[i + 2]; m.T[i + 2] = t; }
        }

        /// <summary>Quita triángulos degenerados y vértices que ya nadie usa.</summary>
        public static TriMesh Compact(TriMesh m)
        {
            var remap = new int[m.V.Count];
            for (int i = 0; i < remap.Length; i++) remap[i] = -1;
            var r = new TriMesh();
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2];
                if (a == b || b == c || a == c) continue;
                foreach (int k in new[] { a, b, c })
                    if (remap[k] < 0) { remap[k] = r.V.Count; r.V.Add(m.V[k]); }
                r.T.Add(remap[a]); r.T.Add(remap[b]); r.T.Add(remap[c]);
            }
            return r;
        }

        /// <summary>Suelda vértices que están a menos de 'tol' mm (agrupa en celdas; sirve para unir mallas que se tocan).</summary>
        public static TriMesh Weld(TriMesh m, double tol = 0.001)
        {
            if (tol <= 0) tol = 1e-6;
            var map = new Dictionary<(long, long, long), int>();
            var r = new TriMesh();
            var remap = new int[m.V.Count];
            for (int i = 0; i < m.V.Count; i++)
            {
                var v = m.V[i];
                var key = ((long)Math.Round(v.X / tol), (long)Math.Round(v.Y / tol), (long)Math.Round(v.Z / tol));
                int id;
                if (!map.TryGetValue(key, out id)) { id = r.V.Count; r.V.Add(v); map[key] = id; }
                remap[i] = id;
            }
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = remap[m.T[t]], b = remap[m.T[t + 1]], c = remap[m.T[t + 2]];
                if (a == b || b == c || a == c) continue;
                r.T.Add(a); r.T.Add(b); r.T.Add(c);
            }
            return r;
        }

        /// <summary>Normales por vértice (promedio ponderado por el área de los triángulos).</summary>
        public static Vector3[] VertexNormals(TriMesh m)
        {
            var n = new Vector3[m.V.Count];
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2];
                var fn = Vector3.Cross(m.V[b] - m.V[a], m.V[c] - m.V[a]);   // longitud = 2 × área
                n[a] += fn; n[b] += fn; n[c] += fn;
            }
            for (int i = 0; i < n.Length; i++)
            {
                float l = n[i].Length();
                n[i] = l > 1e-20f ? n[i] / l : Vector3.UnitZ;
            }
            return n;
        }

        /// <summary>Cuenta triángulos, aristas abiertas, área y volumen. Una malla hermética tiene 0 aristas abiertas.</summary>
        public static MeshStats Analyze(TriMesh m)
        {
            var s = new MeshStats { Vertices = m.V.Count, Triangles = m.T.Count / 3 };
            var directed = new Dictionary<long, int>(LongKeyComparer.I);
            double area = 0, vol = 0;
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2];
                var va = m.V[a]; var vb = m.V[b]; var vc = m.V[c];
                area += 0.5 * Vector3.Cross(vb - va, vc - va).Length();
                vol += Vector3.Dot(va, Vector3.Cross(vb, vc)) / 6.0;
                AddEdge(directed, a, b); AddEdge(directed, b, c); AddEdge(directed, c, a);
            }
            foreach (var kv in directed)
            {
                int a = (int)(kv.Key >> 32), b = (int)(kv.Key & 0xFFFFFFFF);
                if (kv.Value > 1) s.NonManifoldEdges++;
                if (!directed.ContainsKey(((long)b << 32) | (uint)a)) s.BoundaryEdges++;
            }
            s.Area = area; s.Volume = vol;
            return s;
        }

        static void AddEdge(Dictionary<long, int> d, int a, int b)
        {
            long k = ((long)a << 32) | (uint)b;
            int c; d.TryGetValue(k, out c); d[k] = c + 1;
        }

        // =====================================================================
        //  Suavizado
        // =====================================================================
        /// <summary>Lista de vecinos por vértice en formato compacto: vecinos de i = nb[start[i] .. start[i+1]).</summary>
        internal static void Adjacency(TriMesh m, out int[] start, out int[] nb)
        {
            var keys = new List<long>(m.T.Count * 2);
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2];
                keys.Add(((long)a << 32) | (uint)b); keys.Add(((long)b << 32) | (uint)a);
                keys.Add(((long)b << 32) | (uint)c); keys.Add(((long)c << 32) | (uint)b);
                keys.Add(((long)c << 32) | (uint)a); keys.Add(((long)a << 32) | (uint)c);
            }
            keys.Sort();
            start = new int[m.V.Count + 1];
            var list = new List<int>(keys.Count);
            long prev = -1;
            foreach (long k in keys)
            {
                if (k == prev) continue;
                prev = k;
                int a = (int)(k >> 32);
                start[a + 1]++;
                list.Add((int)(k & 0xFFFFFFFF));
            }
            for (int i = 0; i < m.V.Count; i++) start[i + 1] += start[i];
            nb = list.ToArray();
        }

        /// <summary>Vértices que están en un borde abierto (para no moverlos si se pide fijar el borde).</summary>
        static bool[] BoundaryVertices(TriMesh m)
        {
            var directed = new HashSet<long>(LongKeyComparer.I);
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                int a = m.T[t], b = m.T[t + 1], c = m.T[t + 2];
                directed.Add(((long)a << 32) | (uint)b); directed.Add(((long)b << 32) | (uint)c); directed.Add(((long)c << 32) | (uint)a);
            }
            var res = new bool[m.V.Count];
            foreach (long k in directed)
            {
                int a = (int)(k >> 32), b = (int)(k & 0xFFFFFFFF);
                if (!directed.Contains(((long)b << 32) | (uint)a)) { res[a] = true; res[b] = true; }
            }
            return res;
        }

        static void LaplacianStep(Vector3[] src, Vector3[] dst, int[] start, int[] nb, float lambda, bool[] pinned)
        {
            Parallel.For(0, src.Length, i =>
            {
                int s = start[i], e = start[i + 1];
                if (e == s || (pinned != null && pinned[i])) { dst[i] = src[i]; return; }
                var avg = Vector3.Zero;
                for (int k = s; k < e; k++) avg += src[nb[k]];
                avg /= (e - s);
                dst[i] = src[i] + lambda * (avg - src[i]);
            });
        }

        /// <summary>Suavizado Laplaciano (encoge un poco la malla). lambda entre 0 y 1.</summary>
        public static TriMesh SmoothLaplacian(TriMesh m, int iterations, float lambda = 0.5f, bool pinBoundary = false)
        {
            return Smooth(m, iterations, lambda, 0f, pinBoundary);
        }

        /// <summary>Suavizado de Taubin: alterna lambda (positivo) y mu (negativo), así conserva el volumen.</summary>
        public static TriMesh SmoothTaubin(TriMesh m, int iterations, float lambda = 0.5f, float mu = -0.53f, bool pinBoundary = false)
        {
            return Smooth(m, iterations, lambda, mu, pinBoundary);
        }

        static TriMesh Smooth(TriMesh m, int iterations, float lambda, float mu, bool pinBoundary)
        {
            if (iterations <= 0 || m.V.Count == 0) return Clone(m);
            int[] start, nb;
            Adjacency(m, out start, out nb);
            var pinned = pinBoundary ? BoundaryVertices(m) : null;
            var a = m.V.ToArray();
            var b = new Vector3[a.Length];
            for (int it = 0; it < iterations; it++)
            {
                LaplacianStep(a, b, start, nb, lambda, pinned);
                var t = a; a = b; b = t;
                if (mu != 0f)
                {
                    LaplacianStep(a, b, start, nb, mu, pinned);
                    t = a; a = b; b = t;
                }
            }
            var r = new TriMesh();
            r.V.AddRange(a);
            r.T.AddRange(m.T);
            return r;
        }

        // =====================================================================
        //  Offset
        // =====================================================================
        /// <summary>Offset rápido: mueve cada vértice a lo largo de su normal. Sirve para distancias chicas; en zonas cóncavas puede autointersecarse (para eso usar Offset).</summary>
        public static TriMesh OffsetNormals(TriMesh m, double mm)
        {
            var n = VertexNormals(m);
            var r = new TriMesh();
            r.V.Capacity = m.V.Count;
            for (int i = 0; i < m.V.Count; i++) r.V.Add(m.V[i] + n[i] * (float)mm);
            r.T.AddRange(m.T);
            return r;
        }

        /// <summary>
        /// Offset robusto de una malla cerrada: positivo = engrosar (dilatar), negativo = adelgazar (erosionar).
        /// Usa un campo de distancia por vóxeles, así que no se autointersecta; pierde detalle más fino que el vóxel.
        /// </summary>
        public static TriMesh Offset(TriMesh m, double mm, double voxelMm = 0.25, long maxVoxels = 30000000)
        {
            Vector3 mn, mx;
            if (!Bounds(m, out mn, out mx)) return new TriMesh();
            var g = MakeGrid(mn, mx, voxelMm, Math.Abs(mm) + 4 * voxelMm, maxVoxels);
            var sd = SignedDistance(m, g);
            var f = sd;
            float d = (float)mm;
            Parallel.For(0, f.Length, i => { f[i] = d - sd[i]; });   // positivo = dentro de la superficie desplazada
            return Extract(f, g);
        }

        // =====================================================================
        //  Booleanas (por vóxeles: robustas, con campo de distancia para que la superficie salga lisa)
        // =====================================================================
        /// <summary>
        /// Unión / intersección / resta de dos mallas CERRADAS. voxelMm es el tamaño del vóxel (menor = más detalle y más memoria).
        /// El resultado pierde detalles más finos que el vóxel. Si las mallas no son herméticas el resultado puede tener errores (ver Analyze).
        /// </summary>
        public static TriMesh Boolean(TriMesh a, TriMesh b, BoolOp op, double voxelMm = 0.25, long maxVoxels = 30000000)
        {
            Vector3 amn, amx, bmn, bmx;
            bool ha = Bounds(a, out amn, out amx), hb = Bounds(b, out bmn, out bmx);
            if (!ha && !hb) return new TriMesh();
            if (!ha) return op == BoolOp.Union ? Clone(b) : new TriMesh();
            if (!hb) return op == BoolOp.Intersect ? new TriMesh() : Clone(a);
            var mn = Vector3.Min(amn, bmn); var mx = Vector3.Max(amx, bmx);
            var g = MakeGrid(mn, mx, voxelMm, 4 * voxelMm, maxVoxels);
            var fa = SignedDistance(a, g);
            var fb = SignedDistance(b, g);
            Parallel.For(0, fa.Length, i =>
            {
                float x = -fa[i], y = -fb[i];       // positivo = dentro
                switch (op)
                {
                    case BoolOp.Union: fa[i] = Math.Max(x, y); break;
                    case BoolOp.Intersect: fa[i] = Math.Min(x, y); break;
                    default: fa[i] = Math.Min(x, -y); break;
                }
            });
            return Extract(fa, g);
        }

        public static TriMesh Union(TriMesh a, TriMesh b, double voxelMm = 0.25) { return Boolean(a, b, BoolOp.Union, voxelMm); }
        public static TriMesh Intersect(TriMesh a, TriMesh b, double voxelMm = 0.25) { return Boolean(a, b, BoolOp.Intersect, voxelMm); }
        public static TriMesh Subtract(TriMesh a, TriMesh b, double voxelMm = 0.25) { return Boolean(a, b, BoolOp.Subtract, voxelMm); }

        // ---- grilla de vóxeles ----
        sealed class Grid
        {
            public Vector3 Origin; public float Step; public int NX, NY, NZ;
            public long Count { get { return (long)NX * NY * NZ; } }
        }

        static Grid MakeGrid(Vector3 mn, Vector3 mx, double voxel, double margin, long maxVoxels)
        {
            if (voxel < 0.01) voxel = 0.01;
            double step = voxel;
            for (int guard = 0; guard < 60; guard++)
            {
                double mg = Math.Max(margin, 3 * step);
                long nx = (long)Math.Ceiling((mx.X - mn.X + 2 * mg) / step) + 1;
                long ny = (long)Math.Ceiling((mx.Y - mn.Y + 2 * mg) / step) + 1;
                long nz = (long)Math.Ceiling((mx.Z - mn.Z + 2 * mg) / step) + 1;
                if ((nx + 1) * (ny + 1) * (nz + 1) <= maxVoxels)
                {
                    // la grilla se corre una fracción de vóxel para que las caras planas de la malla no caigan justo sobre
                    // los centros de los vóxeles (esos empates generan aristas no-manifold en la superficie)
                    var shift = new Vector3((float)(0.3183 * step), (float)(0.4142 * step), (float)(0.2360 * step));
                    return new Grid { Origin = mn - new Vector3((float)mg) - shift, Step = (float)step, NX = (int)nx + 1, NY = (int)ny + 1, NZ = (int)nz + 1 };
                }
                step *= 1.2;   // la malla es grande: vóxel más grueso para que entre en memoria
            }
            throw new InvalidOperationException("La malla es demasiado grande para operar por vóxeles.");
        }

        /// <summary>Convierte un campo (positivo = dentro) en malla, en coordenadas del mundo.</summary>
        static TriMesh Extract(float[] f, Grid g)
        {
            var m = MeshTools.SurfaceNets(f, g.NX, g.NY, g.NZ);
            for (int i = 0; i < m.V.Count; i++) m.V[i] = g.Origin + m.V[i] * g.Step;
            return Compact(m);
        }

        /// <summary>Distancia con signo (mm) de cada vóxel a la superficie: negativa dentro, positiva fuera.</summary>
        static float[] SignedDistance(TriMesh m, Grid g)
        {
            Cancelacion.Revisar();
            var inside = VoxelizeSolid(m, g);
            long n = g.Count;
            var dOut = new float[n];   // para los vóxeles de afuera: distancia² al vóxel de adentro más cercano
            Parallel.For(0, (int)((n + 65535) / 65536), blk =>
            {
                long s = blk * 65536L, e = Math.Min(n, s + 65536);
                for (long i = s; i < e; i++) dOut[i] = inside[i] ? 0f : Inf;
            });
            Edt(dOut, g.NX, g.NY, g.NZ);
            var dIn = new float[n];
            Parallel.For(0, (int)((n + 65535) / 65536), blk =>
            {
                long s = blk * 65536L, e = Math.Min(n, s + 65536);
                for (long i = s; i < e; i++) dIn[i] = inside[i] ? Inf : 0f;
            });
            Edt(dIn, g.NX, g.NY, g.NZ);
            float st = g.Step, half = 0.5f * g.Step;
            Parallel.For(0, (int)((n + 65535) / 65536), blk =>
            {
                long s = blk * 65536L, e = Math.Min(n, s + 65536);
                for (long i = s; i < e; i++)
                    dOut[i] = inside[i] ? -((float)Math.Sqrt(dIn[i]) * st - half) : ((float)Math.Sqrt(dOut[i]) * st - half);
            });
            RefineBand(m, g, inside, dOut, dIn);
            return dOut;
        }

        /// <summary>
        /// Cerca de la superficie reemplaza la distancia aproximada (entre centros de vóxeles) por la distancia exacta a los triángulos.
        /// Así la superficie resultante queda con precisión de una fracción de vóxel y no de medio vóxel.
        /// 'scratch' es un arreglo del mismo tamaño que se reutiliza como memoria de trabajo.
        /// </summary>
        static void RefineBand(TriMesh m, Grid g, bool[] inside, float[] sd, float[] scratch)
        {
            const float band = 1.5f;                 // en vóxeles
            const float band2 = band * band;
            int nx = g.NX, ny = g.NY, nz = g.NZ;
            long n = g.Count;
            Parallel.For(0, (int)((n + 65535) / 65536), blk =>
            {
                long s = blk * 65536L, e = Math.Min(n, s + 65536);
                for (long i = s; i < e; i++) scratch[i] = float.MaxValue;
            });
            float inv = 1f / g.Step;
            // los triángulos se reparten por capas (k) y cada capa se procesa en paralelo: cada vóxel pertenece a una sola capa, así que no hay carreras
            int nt = m.T.Count / 3;
            int slabs = Math.Max(1, Math.Min(256, nz / 4));
            int slabH = (nz + slabs - 1) / slabs;
            var lists = new List<int>[slabs];
            for (int q = 0; q < slabs; q++) lists[q] = new List<int>();
            for (int t = 0; t < nt; t++)
            {
                var a = (m.V[m.T[t * 3]] - g.Origin) * inv;
                var b = (m.V[m.T[t * 3 + 1]] - g.Origin) * inv;
                var c = (m.V[m.T[t * 3 + 2]] - g.Origin) * inv;
                float zlo = Math.Min(a.Z, Math.Min(b.Z, c.Z)), zhi = Math.Max(a.Z, Math.Max(b.Z, c.Z));
                int k0 = Math.Max(0, (int)Math.Floor(zlo - band)), k1 = Math.Min(nz - 1, (int)Math.Ceiling(zhi + band));
                for (int q = k0 / slabH; q <= k1 / slabH && q < slabs; q++) lists[q].Add(t);
            }
            Parallel.For(0, slabs, slab =>
            {
                int ks = slab * slabH, ke = Math.Min(nz - 1, ks + slabH - 1);
                foreach (int t in lists[slab])
                {
                    var a = (m.V[m.T[t * 3]] - g.Origin) * inv;
                    var b = (m.V[m.T[t * 3 + 1]] - g.Origin) * inv;
                    var c = (m.V[m.T[t * 3 + 2]] - g.Origin) * inv;
                    var lo = Vector3.Min(a, Vector3.Min(b, c)); var hi = Vector3.Max(a, Vector3.Max(b, c));
                    int i0 = Math.Max(0, (int)Math.Floor(lo.X - band)), i1 = Math.Min(nx - 1, (int)Math.Ceiling(hi.X + band));
                    int j0 = Math.Max(0, (int)Math.Floor(lo.Y - band)), j1 = Math.Min(ny - 1, (int)Math.Ceiling(hi.Y + band));
                    int k0 = Math.Max(ks, (int)Math.Floor(lo.Z - band)), k1 = Math.Min(ke, (int)Math.Ceiling(hi.Z + band));
                    for (int k = k0; k <= k1; k++)
                        for (int j = j0; j <= j1; j++)
                        {
                            long row = nx * ((long)j + (long)ny * k);
                            for (int ii = i0; ii <= i1; ii++)
                            {
                                float d2 = DistSqPointTri(new Vector3(ii, j, k), a, b, c);
                                if (d2 < band2 && d2 < scratch[row + ii]) scratch[row + ii] = d2;
                            }
                        }
                }
            });
            float st = g.Step;
            Parallel.For(0, (int)((n + 65535) / 65536), blk =>
            {
                long s = blk * 65536L, e = Math.Min(n, s + 65536);
                for (long i = s; i < e; i++)
                {
                    float d2 = scratch[i];
                    if (d2 == float.MaxValue) continue;
                    float d = (float)Math.Sqrt(d2) * st;
                    sd[i] = inside[i] ? -d : d;
                }
            });
        }

        /// <summary>Distancia² de un punto a un triángulo (Ericson, Real-Time Collision Detection).</summary>
        static float DistSqPointTri(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = b - a; var ac = c - a; var ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return ap.LengthSquared();
            var bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return bp.LengthSquared();
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) { float v = d1 / (d1 - d3); return (p - (a + v * ab)).LengthSquared(); }
            var cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return cp.LengthSquared();
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) { float w = d2 / (d2 - d6); return (p - (a + w * ac)).LengthSquared(); }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) { float w = (d4 - d3) / ((d4 - d3) + (d5 - d6)); return (p - (b + w * (c - b))).LengthSquared(); }
            float denom = 1f / (va + vb + vc);
            float v2 = vb * denom, w2 = vc * denom;
            return (p - (a + ab * v2 + ac * w2)).LengthSquared();
        }

        const float Inf = 1e20f;

        /// <summary>Distancia euclídea² (en vóxeles) al vóxel con valor 0 más cercano (transformada de distancia de Felzenszwalb).</summary>
        internal static void Edt(float[] a, int nx, int ny, int nz)
        {
            EdtPass(a, nx, ny, nz, 0);
            EdtPass(a, nx, ny, nz, 1);
            EdtPass(a, nx, ny, nz, 2);
        }

        sealed class EdtBuf
        {
            public float[] F, D, Z; public int[] V;
            public EdtBuf(int n) { F = new float[n]; D = new float[n]; Z = new float[n + 1]; V = new int[n]; }
        }

        static void EdtPass(float[] a, int nx, int ny, int nz, int axis)
        {
            int n = axis == 0 ? nx : (axis == 1 ? ny : nz);
            int lines = axis == 0 ? ny * nz : (axis == 1 ? nx * nz : nx * ny);
            long stride = axis == 0 ? 1 : (axis == 1 ? nx : (long)nx * ny);
            Parallel.For(0, lines, () => new EdtBuf(n), (line, state, buf) =>
            {
                long bas;
                if (axis == 0) bas = (long)line * nx;
                else if (axis == 1) { int x = line % nx, z = line / nx; bas = x + (long)nx * ny * z; }
                else bas = line;
                for (int q = 0; q < n; q++) buf.F[q] = a[bas + q * stride];
                Edt1D(buf, n);
                for (int q = 0; q < n; q++) a[bas + q * stride] = buf.D[q];
                return buf;
            }, b => { });
        }

        static void Edt1D(EdtBuf b, int n)
        {
            var f = b.F; var d = b.D; var v = b.V; var z = b.Z;
            int k = 0;
            v[0] = 0; z[0] = float.NegativeInfinity; z[1] = float.PositiveInfinity;
            for (int q = 1; q < n; q++)
            {
                double s;
                while (true)
                {
                    int p = v[k];
                    s = (((double)f[q] + (double)q * q) - ((double)f[p] + (double)p * p)) / (2.0 * q - 2.0 * p);
                    if (s <= z[k]) { k--; if (k < 0) { k = 0; break; } }
                    else break;
                }
                k++;
                v[k] = q; z[k] = (float)s; z[k + 1] = float.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                double dq = q - v[k];
                d[q] = (float)(dq * dq + f[v[k]]);
            }
        }

        /// <summary>
        /// Rellena el interior de una malla cerrada: para cada columna (y,z) lanza un rayo en X, ordena los cruces con los
        /// triángulos y rellena entre pares. Con mallas abiertas los cruces quedan impares y el relleno puede fallar.
        /// </summary>
        static bool[] VoxelizeSolid(TriMesh m, Grid g)
        {
            Cancelacion.Revisar();
            int nx = g.NX, ny = g.NY, nz = g.NZ;
            var cols = new List<float>[ny * nz];
            const double jy = 0.00137, jz = 0.00251;   // el muestreo se corre un poquito para no caer justo sobre aristas
            float inv = 1f / g.Step;
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                var pa = (m.V[m.T[t]] - g.Origin) * inv;
                var pb = (m.V[m.T[t + 1]] - g.Origin) * inv;
                var pc = (m.V[m.T[t + 2]] - g.Origin) * inv;
                double det = (double)(pb.Y - pa.Y) * (pc.Z - pa.Z) - (double)(pc.Y - pa.Y) * (pb.Z - pa.Z);
                if (Math.Abs(det) < 1e-12) continue;
                float minY = Math.Min(pa.Y, Math.Min(pb.Y, pc.Y)), maxY = Math.Max(pa.Y, Math.Max(pb.Y, pc.Y));
                float minZ = Math.Min(pa.Z, Math.Min(pb.Z, pc.Z)), maxZ = Math.Max(pa.Z, Math.Max(pb.Z, pc.Z));
                int j0 = Math.Max(0, (int)Math.Ceiling(minY - jy)), j1 = Math.Min(ny - 1, (int)Math.Floor(maxY - jy));
                int k0 = Math.Max(0, (int)Math.Ceiling(minZ - jz)), k1 = Math.Min(nz - 1, (int)Math.Floor(maxZ - jz));
                for (int k = k0; k <= k1; k++)
                    for (int j = j0; j <= j1; j++)
                    {
                        double py = j + jy - pa.Y, pz = k + jz - pa.Z;
                        double u = (py * (pc.Z - pa.Z) - (pc.Y - pa.Y) * pz) / det;
                        double w = ((pb.Y - pa.Y) * pz - py * (pb.Z - pa.Z)) / det;
                        if (u < 0 || w < 0 || u + w > 1) continue;
                        float x = (float)(pa.X + u * (pb.X - pa.X) + w * (pc.X - pa.X));
                        int ci = j + ny * k;
                        var l = cols[ci];
                        if (l == null) { l = new List<float>(4); cols[ci] = l; }
                        l.Add(x);
                    }
            }
            var inside = new bool[(long)nx * ny * nz];
            Parallel.For(0, nz, k =>
            {
                for (int j = 0; j < ny; j++)
                {
                    var l = cols[j + ny * k];
                    if (l == null || l.Count < 2) continue;
                    l.Sort();
                    long row = nx * ((long)j + (long)ny * k);
                    for (int c = 0; c + 1 < l.Count; c += 2)
                    {
                        int i0 = Math.Max(0, (int)Math.Ceiling(l[c])), i1 = Math.Min(nx - 1, (int)Math.Floor(l[c + 1]));
                        for (int i = i0; i <= i1; i++) inside[row + i] = true;
                    }
                }
            });
            return inside;
        }
    }
}
