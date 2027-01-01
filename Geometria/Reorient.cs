using System;
using System.Threading.Tasks;

namespace ImplantPlan
{
    /// <summary>
    /// Lleva un volumen DICOM (en el orden nativo columna/fila/corte) al sistema LPS del paciente:
    /// x → izquierda del paciente, y → posterior, z → superior.
    /// Si los ejes nativos están alineados con los ejes del paciente solo permuta/invierte ejes (sin perder calidad);
    /// si no (corte oblicuo, gantry inclinado) remuestrea con interpolación trilineal.
    /// </summary>
    public static class Reorient
    {
        static double Len(double[] a) { return Math.Sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]); }

        /// <param name="r">Coseno director de las columnas (dirección en que aumenta el índice de columna).</param>
        /// <param name="c">Coseno director de las filas.</param>
        /// <param name="d">Vector (mm) entre un corte y el siguiente.</param>
        public static Volume Apply(Volume v, double[] r, double[] c, double[] d, Action<string> log)
        {
            var col = new double[3][];
            col[0] = new[] { r[0] * v.Sx, r[1] * v.Sx, r[2] * v.Sx };
            col[1] = new[] { c[0] * v.Sy, c[1] * v.Sy, c[2] * v.Sy };
            col[2] = d;
            var len = new[] { Len(col[0]), Len(col[1]), Len(col[2]) };

            var ax = new int[3]; var sg = new int[3];
            var used = new bool[3];
            bool aligned = true;
            for (int n = 0; n < 3; n++)
            {
                int k = 0;
                for (int q = 1; q < 3; q++) if (Math.Abs(col[n][q]) > Math.Abs(col[n][k])) k = q;
                if (Math.Abs(col[n][k]) / len[n] < 0.998 || used[k]) { aligned = false; break; }
                used[k] = true; ax[n] = k; sg[n] = col[n][k] > 0 ? 1 : -1;
            }

            if (aligned)
            {
                bool identity = ax[0] == 0 && ax[1] == 1 && ax[2] == 2 && sg[0] > 0 && sg[1] > 0 && sg[2] > 0;
                if (identity)
                {
                    v.Sx = len[0]; v.Sy = len[1]; v.Sz = len[2];
                    return v;
                }
                log("Reorientando el volumen (permutación de ejes)...");
                return Permute(v, ax, sg, len);
            }
            log("Corte oblicuo o gantry inclinado: remuestreando el volumen...");
            return Resample(v, col, len);
        }

        static Volume Permute(Volume v, int[] ax, int[] sg, double[] len)
        {
            int[] dimN = { v.W, v.H, v.D };
            var od = new int[3]; var os = new double[3];
            for (int n = 0; n < 3; n++) { od[ax[n]] = dimN[n]; os[ax[n]] = len[n]; }
            var o = new Volume(od[0], od[1], od[2], os[0], os[1], os[2]);
            int W = v.W, H = v.H;
            var src = v.Data; var dst = o.Data;
            Parallel.For(0, od[2], z =>
            {
                var idx = new int[3];
                for (int y = 0; y < od[1]; y++)
                    for (int x = 0; x < od[0]; x++)
                    {
                        int[] oc = { x, y, z };
                        for (int n = 0; n < 3; n++) idx[n] = sg[n] > 0 ? oc[ax[n]] : dimN[n] - 1 - oc[ax[n]];
                        dst[x + od[0] * (y + od[1] * z)] = src[idx[0] + W * (idx[1] + H * idx[2])];
                    }
            });
            return o;
        }

        static Volume Resample(Volume v, double[][] col, double[] len)
        {
            // matriz M (columnas = col[n]) e inversa
            double[,] M = new double[3, 3];
            for (int n = 0; n < 3; n++) for (int q = 0; q < 3; q++) M[q, n] = col[n][q];
            double[,] Mi = Invert(M);

            // caja envolvente en LPS
            double[] mn = { double.MaxValue, double.MaxValue, double.MaxValue };
            double[] mx = { double.MinValue, double.MinValue, double.MinValue };
            for (int ci = 0; ci < 2; ci++)
                for (int cj = 0; cj < 2; cj++)
                    for (int ck = 0; ck < 2; ck++)
                    {
                        double i = ci * (v.W - 1), j = cj * (v.H - 1), k = ck * (v.D - 1);
                        for (int q = 0; q < 3; q++)
                        {
                            double p = M[q, 0] * i + M[q, 1] * j + M[q, 2] * k;
                            if (p < mn[q]) mn[q] = p; if (p > mx[q]) mx[q] = p;
                        }
                    }
            double s = Math.Min(len[0], Math.Min(len[1], len[2]));
            int nx, ny, nz;
            while (true)
            {
                nx = (int)Math.Ceiling((mx[0] - mn[0]) / s) + 1;
                ny = (int)Math.Ceiling((mx[1] - mn[1]) / s) + 1;
                nz = (int)Math.Ceiling((mx[2] - mn[2]) / s) + 1;
                if ((long)nx * ny * nz <= 150000000L) break;
                s *= 1.15;
            }
            var o = new Volume(nx, ny, nz, s, s, s);
            int W = v.W, H = v.H, D = v.D;
            var src = v.Data; var dst = o.Data;
            double m00 = Mi[0, 0], m01 = Mi[0, 1], m02 = Mi[0, 2];
            double m10 = Mi[1, 0], m11 = Mi[1, 1], m12 = Mi[1, 2];
            double m20 = Mi[2, 0], m21 = Mi[2, 1], m22 = Mi[2, 2];
            double mn0 = mn[0], mn1 = mn[1], mn2 = mn[2];
            Parallel.For(0, nz, z =>
            {
                double pz = mn2 + z * s;
                for (int y = 0; y < ny; y++)
                {
                    double py = mn1 + y * s;
                    for (int x = 0; x < nx; x++)
                    {
                        double px = mn0 + x * s;
                        double fi = m00 * px + m01 * py + m02 * pz;
                        double fj = m10 * px + m11 * py + m12 * pz;
                        double fk = m20 * px + m21 * py + m22 * pz;
                        short val;
                        if (fi < 0 || fj < 0 || fk < 0 || fi > W - 1 || fj > H - 1 || fk > D - 1) val = -1000;
                        else
                        {
                            int i0 = Math.Min((int)fi, W - 2), j0 = Math.Min((int)fj, H - 2), k0 = Math.Min((int)fk, D - 2);
                            if (i0 < 0) i0 = 0; if (j0 < 0) j0 = 0; if (k0 < 0) k0 = 0;
                            int i1 = Math.Min(i0 + 1, W - 1), j1 = Math.Min(j0 + 1, H - 1), k1 = Math.Min(k0 + 1, D - 1);
                            double tx = fi - i0, ty = fj - j0, tz = fk - k0;
                            double c000 = src[i0 + W * (j0 + H * k0)], c100 = src[i1 + W * (j0 + H * k0)];
                            double c010 = src[i0 + W * (j1 + H * k0)], c110 = src[i1 + W * (j1 + H * k0)];
                            double c001 = src[i0 + W * (j0 + H * k1)], c101 = src[i1 + W * (j0 + H * k1)];
                            double c011 = src[i0 + W * (j1 + H * k1)], c111 = src[i1 + W * (j1 + H * k1)];
                            double a0 = (c000 * (1 - tx) + c100 * tx) * (1 - ty) + (c010 * (1 - tx) + c110 * tx) * ty;
                            double a1 = (c001 * (1 - tx) + c101 * tx) * (1 - ty) + (c011 * (1 - tx) + c111 * tx) * ty;
                            val = (short)Math.Round(a0 * (1 - tz) + a1 * tz);
                        }
                        dst[x + nx * (y + ny * z)] = val;
                    }
                }
            });
            return o;
        }

        static double[,] Invert(double[,] m)
        {
            double a = m[0, 0], b = m[0, 1], c = m[0, 2];
            double d = m[1, 0], e = m[1, 1], f = m[1, 2];
            double g = m[2, 0], h = m[2, 1], i = m[2, 2];
            double det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
            if (Math.Abs(det) < 1e-12) throw new Exception("Orientación DICOM inválida (matriz singular).");
            double id = 1.0 / det;
            var r = new double[3, 3];
            r[0, 0] = (e * i - f * h) * id; r[0, 1] = (c * h - b * i) * id; r[0, 2] = (b * f - c * e) * id;
            r[1, 0] = (f * g - d * i) * id; r[1, 1] = (a * i - c * g) * id; r[1, 2] = (c * d - a * f) * id;
            r[2, 0] = (d * h - e * g) * id; r[2, 1] = (b * g - a * h) * id; r[2, 2] = (a * e - b * d) * id;
            return r;
        }
    }
}
