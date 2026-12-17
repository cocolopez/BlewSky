using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    /// <summary>Una pieza dentaria (o estructura muy densa) separada del resto.</summary>
    public sealed class ToothSeg
    {
        public int Id;
        public TriMesh Mesh;
        public double Mm3;
        public Vector3 Center;
    }

    /// <summary>
    /// Segmentación clásica (sin inteligencia artificial) de las estructuras más densas junto al arco: coronas, restauraciones
    /// y la parte de las raíces que se distingue del hueso. Las raíces dentro del hueso alveolar suelen tener una densidad
    /// parecida a la del hueso cortical, así que muchas veces solo se ven las coronas: es una ayuda para ver y medir distancias,
    /// no una segmentación diagnóstica.
    /// </summary>
    public static class Segmenter
    {
        public static List<ToothSeg> Teeth(Volume v, double boneThr, ArchCurve curve, double bandMm, double toothThrIn,
                                           out double usedThr, Action<string> log, double minMm3 = 20.0)
        {
            int W = v.W, H = v.H, D = v.D;
            long Nl = (long)W * H * D;
            if (Nl > int.MaxValue) throw new InvalidOperationException("El volumen es demasiado grande para segmentar.");
            int N = (int)Nl, WH = W * H;
            double vox = v.Sx * v.Sy * v.Sz;

            // 1) banda alrededor del arco (en el plano axial)
            log("Delimitando la zona del arco...");
            var band = new bool[WH];
            if (curve == null) { for (int i = 0; i < WH; i++) band[i] = true; }
            else
            {
                Parallel.For(0, H, y =>
                {
                    for (int x = 0; x < W; x++)
                    {
                        double d;
                        curve.Nearest(x * v.Sx, y * v.Sy, out d);
                        band[x + W * y] = d <= bandMm;
                    }
                });
            }

            // 2) umbral: el indicado, o Otsu sobre los vóxeles densos de la banda
            double thrT = toothThrIn;
            if (thrT <= 0)
            {
                log("Calculando el umbral automático...");
                const int bins = 150; const double bw = 20.0;
                var hist = new long[bins];
                for (int z = 0; z < D; z++)
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            if (!band[x + W * y]) continue;
                            double val = v.Data[x + W * (y + H * z)];
                            if (val <= boneThr) continue;
                            int b = (int)((val - boneThr) / bw);
                            if (b >= bins) b = bins - 1;
                            hist[b]++;
                        }
                thrT = boneThr + OtsuBin(hist) * bw;
                thrT = Math.Max(thrT, boneThr + 300);
            }
            usedThr = thrT;

            // 3) máscara
            log("Buscando estructuras densas...");
            var mask = new BitArray(N);
            long cnt = 0;
            for (int z = 0; z < D; z++)
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        if (!band[x + W * y]) continue;
                        int i = x + W * (y + H * z);
                        if (v.Data[i] > thrT) { mask[i] = true; cnt++; }
                    }
            if (cnt == 0) throw new InvalidOperationException("No hay vóxeles por encima del umbral de dientes (" + thrT.ToString("0") + "). Probá bajarlo.");
            if (cnt > 40000000L) throw new InvalidOperationException("El umbral de dientes es demasiado bajo (queda casi todo el hueso). Subilo.");

            // 4) separar piezas que se tocan: se erosiona un vóxel, se etiquetan los núcleos y se los hace crecer de nuevo dentro de la máscara
            log("Separando piezas...");
            var eroded = new BitArray(N);
            for (int z = 1; z < D - 1; z++)
                for (int y = 1; y < H - 1; y++)
                    for (int x = 1; x < W - 1; x++)
                    {
                        int i = x + W * (y + H * z);
                        if (mask[i] && mask[i - 1] && mask[i + 1] && mask[i - W] && mask[i + W] && mask[i - WH] && mask[i + WH]) eroded[i] = true;
                    }

            var lab = new byte[N];
            int next = 0;
            var q = new Queue<int>();
            // núcleos (componentes de la máscara erosionada)
            var stack = new Stack<int>();
            for (int s = 0; s < N; s++)
            {
                if (!eroded[s] || lab[s] != 0) continue;
                int id = Math.Min(250, next + 1);
                int size = 0;
                var members = new List<int>();
                stack.Push(s); lab[s] = (byte)id;
                while (stack.Count > 0)
                {
                    int c = stack.Pop(); members.Add(c); size++;
                    int x = c % W, y = (c / W) % H, z = c / WH;
                    if (x > 0) TryPush(eroded, lab, stack, c - 1, id);
                    if (x < W - 1) TryPush(eroded, lab, stack, c + 1, id);
                    if (y > 0) TryPush(eroded, lab, stack, c - W, id);
                    if (y < H - 1) TryPush(eroded, lab, stack, c + W, id);
                    if (z > 0) TryPush(eroded, lab, stack, c - WH, id);
                    if (z < D - 1) TryPush(eroded, lab, stack, c + WH, id);
                }
                if (size < 3) { foreach (var m in members) lab[m] = 0; }   // núcleo diminuto: se absorbe después
                else if (next < 250) next++;
            }
            for (int i = 0; i < N; i++) if (lab[i] != 0) q.Enqueue(i);

            // crecimiento: cada vóxel de la máscara toma la etiqueta del núcleo más cercano
            while (q.Count > 0)
            {
                int c = q.Dequeue(); byte l = lab[c];
                int x = c % W, y = (c / W) % H, z = c / WH;
                if (x > 0) TryGrow(mask, lab, q, c - 1, l);
                if (x < W - 1) TryGrow(mask, lab, q, c + 1, l);
                if (y > 0) TryGrow(mask, lab, q, c - W, l);
                if (y < H - 1) TryGrow(mask, lab, q, c + W, l);
                if (z > 0) TryGrow(mask, lab, q, c - WH, l);
                if (z < D - 1) TryGrow(mask, lab, q, c + WH, l);
            }
            // lo que quedó sin etiqueta (no tenía núcleo) forma sus propias piezas
            for (int s = 0; s < N; s++)
            {
                if (!mask[s] || lab[s] != 0) continue;
                int id = Math.Min(250, next + 1);
                stack.Push(s); lab[s] = (byte)id;
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    int x = c % W, y = (c / W) % H, z = c / WH;
                    if (x > 0) TryPush(mask, lab, stack, c - 1, id);
                    if (x < W - 1) TryPush(mask, lab, stack, c + 1, id);
                    if (y > 0) TryPush(mask, lab, stack, c - W, id);
                    if (y < H - 1) TryPush(mask, lab, stack, c + W, id);
                    if (z > 0) TryPush(mask, lab, stack, c - WH, id);
                    if (z < D - 1) TryPush(mask, lab, stack, c + WH, id);
                }
                if (next < 250) next++;
            }

            // 5) estadísticas por etiqueta
            int L = next + 1;
            var count = new long[L + 1];
            var x0 = Enumerable.Repeat(int.MaxValue, L + 1).ToArray(); var x1 = new int[L + 1];
            var y0 = Enumerable.Repeat(int.MaxValue, L + 1).ToArray(); var y1 = new int[L + 1];
            var z0 = Enumerable.Repeat(int.MaxValue, L + 1).ToArray(); var z1 = new int[L + 1];
            var sx = new double[L + 1]; var sy = new double[L + 1]; var sz = new double[L + 1];
            for (int z = 0; z < D; z++)
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int l = lab[x + W * (y + H * z)];
                        if (l == 0) continue;
                        count[l]++; sx[l] += x; sy[l] += y; sz[l] += z;
                        if (x < x0[l]) x0[l] = x; if (x > x1[l]) x1[l] = x;
                        if (y < y0[l]) y0[l] = y; if (y > y1[l]) y1[l] = y;
                        if (z < z0[l]) z0[l] = z; if (z > z1[l]) z1[l] = z;
                    }

            // 6) mallas
            var keep = new List<int>();
            for (int l = 1; l <= L; l++) if (count[l] * vox >= minMm3) keep.Add(l);
            // las piezas se numeran de un lado al otro del arco (por X), para que el orden tenga sentido en pantalla
            keep = keep.OrderBy(l => sx[l] / count[l]).ToList();
            var result = new List<ToothSeg>();
            int n = 0;
            foreach (var l in keep)
            {
                n++;
                log("Generando la malla de la pieza " + n + " de " + keep.Count + "...");
                var mesh = LabelMesh(v, lab, l, x0[l], x1[l], y0[l], y1[l], z0[l], z1[l]);
                if (mesh.T.Count == 0) continue;
                result.Add(new ToothSeg
                {
                    Id = result.Count + 1,
                    Mesh = mesh,
                    Mm3 = count[l] * vox,
                    Center = new Vector3((float)(sx[l] / count[l] * v.Sx), (float)(sy[l] / count[l] * v.Sy), (float)(sz[l] / count[l] * v.Sz))
                });
            }
            return result;
        }

        static void TryPush(BitArray set, byte[] lab, Stack<int> st, int i, int id)
        {
            if (!set[i] || lab[i] != 0) return;
            lab[i] = (byte)id; st.Push(i);
        }

        static void TryGrow(BitArray mask, byte[] lab, Queue<int> q, int i, byte l)
        {
            if (!mask[i] || lab[i] != 0) return;
            lab[i] = l; q.Enqueue(i);
        }

        /// <summary>Otsu sobre un histograma: devuelve el índice del contenedor que mejor separa dos grupos.</summary>
        static int OtsuBin(long[] hist)
        {
            long total = hist.Sum();
            if (total == 0) return 0;
            double sumAll = 0; for (int i = 0; i < hist.Length; i++) sumAll += (double)i * hist[i];
            double wB = 0, sumB = 0, best = -1; int bestI = 0;
            for (int i = 0; i < hist.Length; i++)
            {
                wB += hist[i]; if (wB == 0) continue;
                double wF = total - wB; if (wF == 0) break;
                sumB += (double)i * hist[i];
                double mB = sumB / wB, mF = (sumAll - sumB) / wF;
                double between = wB * wF * (mB - mF) * (mB - mF);
                if (between > best) { best = between; bestI = i; }
            }
            return bestI;
        }

        static TriMesh LabelMesh(Volume v, byte[] lab, int id, int x0, int x1, int y0, int y1, int z0, int z1)
        {
            const int pad = 2;
            int bw = x1 - x0 + 1, bh = y1 - y0 + 1, bd = z1 - z0 + 1;
            int nx = bw + 2 * pad, ny = bh + 2 * pad, nz = bd + 2 * pad;
            var f = new float[nx * ny * nz];
            for (int i = 0; i < f.Length; i++) f[i] = -1f;
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        if (lab[x + v.W * (y + v.H * z)] == id)
                            f[(x - x0 + pad) + nx * ((y - y0 + pad) + ny * (z - z0 + pad))] = 1f;
            GuideBuilder.Blur(f, nx, ny, nz);
            var m = MeshTools.SurfaceNets(f, nx, ny, nz);
            for (int i = 0; i < m.V.Count; i++)
            {
                var p = m.V[i];
                m.V[i] = new Vector3((float)((p.X - pad + x0) * v.Sx), (float)((p.Y - pad + y0) * v.Sy), (float)((p.Z - pad + z0) * v.Sz));
            }
            return m;
        }

        /// <summary>Une varias mallas en una sola.</summary>
        public static TriMesh Merge(IEnumerable<TriMesh> meshes)
        {
            var r = new TriMesh();
            foreach (var m in meshes)
            {
                int o = r.V.Count;
                r.V.AddRange(m.V);
                foreach (var t in m.T) r.T.Add(t + o);
            }
            return r;
        }
    }
}
