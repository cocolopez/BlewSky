using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>
    /// Una cavidad aérea trazada en el volumen (seno maxilar, fosa nasal): máscara de vóxeles, distancia a la cavidad y piso.
    /// Las coordenadas son las del volumen (mm; el vóxel (i,j,k) está en (i·Sx, j·Sy, k·Sz)).
    /// </summary>
    public sealed class CavityMask
    {
        public string Name = "Cavidad";
        public int X0, Y0, Z0, NX, NY, NZ;      // recorte (en vóxeles)
        public double Sx = 1, Sy = 1, Sz = 1;
        public bool[] Inside;
        public float[] Dist;                    // mm hasta el vóxel de cavidad más cercano (0 adentro)
        public int VoxelCount;
        public bool Leaked;
        public string Message = "";
        public List<float[]> Seeds = new List<float[]>();   // puntos que marcó el usuario (para volver a trazar al abrir el plan)
        public float Threshold;
        /// <summary>Margen (mm) entre la cavidad y el borde del recorte: fuera del recorte la distancia es al menos este valor.</summary>
        public double PadMm = 8;

        public double VolumeMl { get { return VoxelCount * Sx * Sy * Sz / 1000.0; } }

        int Idx(int i, int j, int k) { return i + NX * (j + NY * k); }

        bool ToLocal(Vector3 p, out int i, out int j, out int k)
        {
            i = (int)Math.Round(p.X / Sx) - X0; j = (int)Math.Round(p.Y / Sy) - Y0; k = (int)Math.Round(p.Z / Sz) - Z0;
            return i >= 0 && j >= 0 && k >= 0 && i < NX && j < NY && k < NZ;
        }

        public bool Contains(Vector3 p)
        {
            int i, j, k;
            return ToLocal(p, out i, out j, out k) && Inside[Idx(i, j, k)];
        }

        /// <summary>Distancia (mm) del punto a la cavidad; 0 si está adentro.</summary>
        public float DistanceTo(Vector3 p)
        {
            int i, j, k;
            if (ToLocal(p, out i, out j, out k)) return Dist[Idx(i, j, k)];
            // fuera del recorte: distancia a la caja + el margen que hay entre la cavidad y el borde del recorte
            double dx = Math.Max(0, Math.Max((X0 * Sx) - p.X, p.X - ((X0 + NX - 1) * Sx)));
            double dy = Math.Max(0, Math.Max((Y0 * Sy) - p.Y, p.Y - ((Y0 + NY - 1) * Sy)));
            double dz = Math.Max(0, Math.Max((Z0 * Sz) - p.Z, p.Z - ((Z0 + NZ - 1) * Sz)));
            return (float)(Math.Sqrt(dx * dx + dy * dy + dz * dz) + PadMm);
        }

        /// <summary>Distancia (mm) entre la superficie del implante y la cavidad (≤ 0 = invade).</summary>
        public double ClearanceTo(PlanImplant im)
        {
            double best = double.MaxValue;
            int n = Math.Max(2, (int)Math.Ceiling(im.Len / 0.5f));
            for (int s = 0; s <= n; s++)
            {
                var c = im.Head + im.Dir * (im.Len * s / n);
                best = Math.Min(best, DistanceTo(c));
            }
            return best - im.Dia / 2.0;
        }

        /// <summary>Altura (z, mm) del punto más bajo de la cavidad en la columna (x, y): el piso del seno.</summary>
        public bool FloorAt(double x, double y, out double z)
        {
            z = 0;
            int i = (int)Math.Round(x / Sx) - X0, j = (int)Math.Round(y / Sy) - Y0;
            if (i < 0 || j < 0 || i >= NX || j >= NY) return false;
            for (int k = 0; k < NZ; k++)
                if (Inside[Idx(i, j, k)]) { z = (k + Z0) * Sz; return true; }
            return false;
        }

        /// <summary>Superficie de la cavidad (coordenadas del volumen).</summary>
        public TriMesh ToMesh()
        {
            int nx = NX + 2, ny = NY + 2, nz = NZ + 2;
            var f = new float[nx * ny * nz];
            for (int k = 0; k < NZ; k++)
                for (int j = 0; j < NY; j++)
                    for (int i = 0; i < NX; i++)
                        f[(i + 1) + nx * ((j + 1) + ny * (k + 1))] = Inside[Idx(i, j, k)] ? 1f : -1f;
            for (int i = 0; i < f.Length; i++) if (f[i] == 0f) f[i] = -1f;
            for (int pass = 0; pass < 2; pass++) Smooth3(f, nx, ny, nz);
            var m = MeshTools.SurfaceNets(f, nx, ny, nz);
            for (int v = 0; v < m.V.Count; v++)
            {
                var p = m.V[v];
                m.V[v] = new Vector3((float)((p.X - 1 + X0) * Sx), (float)((p.Y - 1 + Y0) * Sy), (float)((p.Z - 1 + Z0) * Sz));
            }
            return m;
        }

        /// <summary>Superficie del piso (parte más baja de la cavidad en cada columna), submuestreada cada 'stride' vóxeles.</summary>
        public TriMesh FloorMesh(int stride = 2)
        {
            var m = new TriMesh();
            int gx = (NX + stride - 1) / stride + 1, gy = (NY + stride - 1) / stride + 1;
            var id = new int[gx * gy];
            for (int a = 0; a < id.Length; a++) id[a] = -1;
            for (int gj = 0; gj < gy; gj++)
                for (int gi = 0; gi < gx; gi++)
                {
                    int i = Math.Min(NX - 1, gi * stride), j = Math.Min(NY - 1, gj * stride);
                    for (int k = 0; k < NZ; k++)
                        if (Inside[Idx(i, j, k)])
                        {
                            id[gi + gx * gj] = m.V.Count;
                            m.V.Add(new Vector3((float)((i + X0) * Sx), (float)((j + Y0) * Sy), (float)((k + Z0) * Sz)));
                            break;
                        }
                }
            for (int gj = 0; gj + 1 < gy; gj++)
                for (int gi = 0; gi + 1 < gx; gi++)
                {
                    int a = id[gi + gx * gj], b = id[gi + 1 + gx * gj], c = id[gi + 1 + gx * (gj + 1)], d = id[gi + gx * (gj + 1)];
                    if (a < 0 || b < 0 || c < 0 || d < 0) continue;
                    // no unir columnas con saltos grandes (bordes de la cavidad)
                    if (Math.Abs(m.V[a].Z - m.V[c].Z) > 3 * stride * Sz || Math.Abs(m.V[b].Z - m.V[d].Z) > 3 * stride * Sz) continue;
                    m.T.Add(a); m.T.Add(b); m.T.Add(c); m.T.Add(a); m.T.Add(c); m.T.Add(d);
                }
            return m;
        }

        static void Smooth3(float[] f, int nx, int ny, int nz)
        {
            var t = new float[f.Length];
            for (int axis = 0; axis < 3; axis++)
            {
                for (int k = 0; k < nz; k++)
                    for (int j = 0; j < ny; j++)
                        for (int i = 0; i < nx; i++)
                        {
                            int p = i + nx * (j + ny * k);
                            float s = f[p]; int c = 1;
                            if (axis == 0) { if (i > 0) { s += f[p - 1]; c++; } if (i < nx - 1) { s += f[p + 1]; c++; } }
                            else if (axis == 1) { if (j > 0) { s += f[p - nx]; c++; } if (j < ny - 1) { s += f[p + nx]; c++; } }
                            else { if (k > 0) { s += f[p - nx * ny]; c++; } if (k < nz - 1) { s += f[p + nx * ny]; c++; } }
                            t[p] = s / c;
                        }
                Array.Copy(t, f, f.Length);
            }
        }
    }

    /// <summary>Trazado asistido de seno maxilar y fosa nasal: crecimiento de región por umbral de aire a partir de puntos marcados adentro de la cavidad.</summary>
    public static class CavityTracer
    {
        const float Inf = 1e20f;

        /// <summary>
        /// Crece una región de aire (HU por debajo de airHu) desde los puntos marcados (en mm). La región queda limitada a una esfera de
        /// maxRadiusMm alrededor de los puntos, y 'leakGuardMm' tapa los pasos angostos (por ejemplo el ostium) para no escaparse al aire de afuera.
        /// </summary>
        public static CavityMask Grow(Volume vol, IList<Vector3> seeds, string name, float airHu = -400f, double maxRadiusMm = 40, double leakGuardMm = 1.5)
        {
            if (seeds == null || seeds.Count == 0) throw new ArgumentException("Marcá al menos un punto adentro de la cavidad.");
            var center = Vector3.Zero;
            foreach (var s in seeds) center += s;
            center /= seeds.Count;
            double R = maxRadiusMm;
            foreach (var s in seeds) R = Math.Max(R, Vector3.Distance(s, center) + 12);

            int x0 = Math.Max(0, (int)Math.Floor((center.X - R) / vol.Sx)), x1 = Math.Min(vol.W - 1, (int)Math.Ceiling((center.X + R) / vol.Sx));
            int y0 = Math.Max(0, (int)Math.Floor((center.Y - R) / vol.Sy)), y1 = Math.Min(vol.H - 1, (int)Math.Ceiling((center.Y + R) / vol.Sy));
            int z0 = Math.Max(0, (int)Math.Floor((center.Z - R) / vol.Sz)), z1 = Math.Min(vol.D - 1, (int)Math.Ceiling((center.Z + R) / vol.Sz));
            int nx = x1 - x0 + 1, ny = y1 - y0 + 1, nz = z1 - z0 + 1;
            if (nx < 3 || ny < 3 || nz < 3) throw new InvalidOperationException("Los puntos están fuera del volumen.");
            long total = (long)nx * ny * nz;
            if (total > 60000000L) throw new InvalidOperationException("La zona de trabajo es demasiado grande para este volumen.");
            double step = (vol.Sx + vol.Sy + vol.Sz) / 3.0;

            // aire dentro de la esfera
            var air = new bool[total];
            double R2 = R * R;
            for (int k = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                {
                    double dy = (j + y0) * vol.Sy - center.Y, dz = (k + z0) * vol.Sz - center.Z;
                    long row = (long)nx * (j + (long)ny * k);
                    long vrow = (x0) + (long)vol.W * ((j + y0) + (long)vol.H * (k + z0));
                    for (int i = 0; i < nx; i++)
                    {
                        double dx = (i + x0) * vol.Sx - center.X;
                        if (dx * dx + dy * dy + dz * dz > R2) continue;
                        air[row + i] = vol.Data[vrow + i] < airHu;
                    }
                }

            Func<Vector3, int> seedIndex = p =>
            {
                int i = (int)Math.Round(p.X / vol.Sx) - x0, j = (int)Math.Round(p.Y / vol.Sy) - y0, k = (int)Math.Round(p.Z / vol.Sz) - z0;
                if (i < 0 || j < 0 || k < 0 || i >= nx || j >= ny || k >= nz) return -1;
                return i + nx * (j + ny * k);
            };

            string msg = "";
            bool[] core = null;
            double guard = leakGuardMm;
            var starts = new List<int>();
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (guard > 0)
                {
                    var d = new float[total];
                    for (long i = 0; i < total; i++) d[i] = air[i] ? Inf : 0f;
                    MeshOps.Edt(d, nx, ny, nz);
                    core = new bool[total];
                    double thr2 = (guard / step) * (guard / step);
                    for (long i = 0; i < total; i++) core[i] = air[i] && d[i] >= thr2;
                }
                else core = air;
                starts.Clear();
                foreach (var sp in seeds)
                {
                    int si = seedIndex(sp);
                    if (si < 0) continue;
                    int found = si;
                    if (!core[si]) found = NearestTrue(core, nx, ny, nz, si, (int)Math.Ceiling(4.0 / step));
                    if (found >= 0) starts.Add(found);
                }
                if (starts.Count > 0) break;
                if (guard > 0) { msg = "Los puntos están en un paso muy angosto; se trazó sin la protección contra fugas. "; guard = 0; }
                else break;
            }
            if (starts.Count == 0) throw new InvalidOperationException("Los puntos marcados no están en aire (HU menor a " + airHu.ToString("0") + "). Marcalos adentro de la cavidad o subí el umbral.");

            var grown = Flood(core, nx, ny, nz, starts);
            bool[] fin = grown;
            if (guard > 0)
            {
                var d = new float[total];
                for (long i = 0; i < total; i++) d[i] = grown[i] ? 0f : Inf;
                MeshOps.Edt(d, nx, ny, nz);
                double lim = (guard / step + 0.75); lim *= lim;
                fin = new bool[total];
                for (long i = 0; i < total; i++) fin[i] = air[i] && d[i] <= lim;
            }

            // control de fuga: llegó al borde de la zona de trabajo
            long count = 0; bool leaked = false;
            double edge = (R - 2 * step) * (R - 2 * step);
            for (int k = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        if (!fin[i + nx * (j + (long)ny * k)]) continue;
                        count++;
                        double dx = (i + x0) * vol.Sx - center.X, dy = (j + y0) * vol.Sy - center.Y, dz = (k + z0) * vol.Sz - center.Z;
                        if (dx * dx + dy * dy + dz * dz > edge) leaked = true;
                    }
            if (count == 0) throw new InvalidOperationException("No se pudo trazar la cavidad.");

            // recorte ajustado + margen para la distancia
            int pad = (int)Math.Ceiling(8.0 / step);
            int bx0 = nx, by0 = ny, bz0 = nz, bx1 = -1, by1 = -1, bz1 = -1;
            for (int k = 0; k < nz; k++)
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                        if (fin[i + nx * (j + (long)ny * k)])
                        {
                            if (i < bx0) bx0 = i; if (i > bx1) bx1 = i;
                            if (j < by0) by0 = j; if (j > by1) by1 = j;
                            if (k < bz0) bz0 = k; if (k > bz1) bz1 = k;
                        }
            int cx0 = Math.Max(0, bx0 - pad), cx1 = Math.Min(nx - 1, bx1 + pad);
            int cy0 = Math.Max(0, by0 - pad), cy1 = Math.Min(ny - 1, by1 + pad);
            int cz0 = Math.Max(0, bz0 - pad), cz1 = Math.Min(nz - 1, bz1 + pad);
            var cm = new CavityMask
            {
                Name = name, Sx = vol.Sx, Sy = vol.Sy, Sz = vol.Sz, Threshold = airHu, PadMm = pad * step,
                X0 = x0 + cx0, Y0 = y0 + cy0, Z0 = z0 + cz0, NX = cx1 - cx0 + 1, NY = cy1 - cy0 + 1, NZ = cz1 - cz0 + 1,
                VoxelCount = (int)Math.Min(count, int.MaxValue), Leaked = leaked
            };
            long cn = (long)cm.NX * cm.NY * cm.NZ;
            cm.Inside = new bool[cn];
            var dd = new float[cn];
            for (int k = 0; k < cm.NZ; k++)
                for (int j = 0; j < cm.NY; j++)
                    for (int i = 0; i < cm.NX; i++)
                    {
                        bool v = fin[(i + cx0) + nx * ((j + cy0) + (long)ny * (k + cz0))];
                        long ci = i + cm.NX * (j + (long)cm.NY * k);
                        cm.Inside[ci] = v; dd[ci] = v ? 0f : Inf;
                    }
            MeshOps.Edt(dd, cm.NX, cm.NY, cm.NZ);
            cm.Dist = new float[cn];
            for (long i = 0; i < cn; i++) cm.Dist[i] = dd[i] <= 0f ? 0f : (float)Math.Max(0.0, Math.Sqrt(dd[i]) * step - 0.5 * step);   // al borde del vóxel, no a su centro (estimación conservadora)
            foreach (var s in seeds) cm.Seeds.Add(new[] { s.X, s.Y, s.Z });
            cm.Message = msg + cm.Name + ": " + cm.VolumeMl.ToString("0.0") + " cm³" +
                         (leaked ? ". ATENCIÓN: la región llegó al límite de la zona de trabajo (posible fuga hacia el aire de afuera): revisá el trazado, marcá los puntos más adentro o subí el umbral." : ".");
            return cm;
        }

        static int NearestTrue(bool[] a, int nx, int ny, int nz, int start, int maxR)
        {
            int si = start % nx, sj = (start / nx) % ny, sk = start / (nx * ny);
            for (int r = 1; r <= maxR; r++)
            {
                int best = -1; int bd = int.MaxValue;
                for (int k = Math.Max(0, sk - r); k <= Math.Min(nz - 1, sk + r); k++)
                    for (int j = Math.Max(0, sj - r); j <= Math.Min(ny - 1, sj + r); j++)
                        for (int i = Math.Max(0, si - r); i <= Math.Min(nx - 1, si + r); i++)
                        {
                            int p = i + nx * (j + ny * k);
                            if (!a[p]) continue;
                            int d = (i - si) * (i - si) + (j - sj) * (j - sj) + (k - sk) * (k - sk);
                            if (d < bd) { bd = d; best = p; }
                        }
                if (best >= 0) return best;
            }
            return -1;
        }

        static bool[] Flood(bool[] mask, int nx, int ny, int nz, List<int> starts)
        {
            var res = new bool[mask.Length];
            var stack = new Stack<int>();
            foreach (int s in starts) if (mask[s] && !res[s]) { res[s] = true; stack.Push(s); }
            int sxy = nx * ny;
            while (stack.Count > 0)
            {
                int p = stack.Pop();
                int i = p % nx, j = (p / nx) % ny, k = p / sxy;
                if (i > 0 && mask[p - 1] && !res[p - 1]) { res[p - 1] = true; stack.Push(p - 1); }
                if (i < nx - 1 && mask[p + 1] && !res[p + 1]) { res[p + 1] = true; stack.Push(p + 1); }
                if (j > 0 && mask[p - nx] && !res[p - nx]) { res[p - nx] = true; stack.Push(p - nx); }
                if (j < ny - 1 && mask[p + nx] && !res[p + nx]) { res[p + nx] = true; stack.Push(p + nx); }
                if (k > 0 && mask[p - sxy] && !res[p - sxy]) { res[p - sxy] = true; stack.Push(p - sxy); }
                if (k < nz - 1 && mask[p + sxy] && !res[p + sxy]) { res[p + sxy] = true; stack.Push(p + sxy); }
            }
            return res;
        }
    }
}
