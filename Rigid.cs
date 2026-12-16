using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    public sealed class IcpResult
    {
        public RigidTransform Xf;
        public double Rms;
    }

    /// <summary>Transformación rígida (rotación + traslación) y registro de superficies.</summary>
    public sealed class RigidTransform
    {
        public double[,] R = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
        public double[] T = { 0, 0, 0 };

        public Vector3 Apply(Vector3 p)
        {
            return new Vector3(
                (float)(R[0, 0] * p.X + R[0, 1] * p.Y + R[0, 2] * p.Z + T[0]),
                (float)(R[1, 0] * p.X + R[1, 1] * p.Y + R[1, 2] * p.Z + T[1]),
                (float)(R[2, 0] * p.X + R[2, 1] * p.Y + R[2, 2] * p.Z + T[2]));
        }

        public TriMesh Apply(TriMesh m)
        {
            var r = new TriMesh();
            foreach (var v in m.V) r.V.Add(Apply(v));
            r.T.AddRange(m.T);
            return r;
        }

        public static RigidTransform Translation(double dx, double dy, double dz)
        {
            var t = new RigidTransform();
            t.T = new[] { dx, dy, dz };
            return t;
        }

        /// <summary>Rotación de 'deg' grados alrededor del eje (0=X, 1=Y, 2=Z) que pasa por el punto (cx,cy,cz).</summary>
        public static RigidTransform Rotation(int axis, double deg, double cx, double cy, double cz)
        {
            double a = deg * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
            double[,] R;
            if (axis == 0) R = new double[,] { { 1, 0, 0 }, { 0, c, -s }, { 0, s, c } };
            else if (axis == 1) R = new double[,] { { c, 0, s }, { 0, 1, 0 }, { -s, 0, c } };
            else R = new double[,] { { c, -s, 0 }, { s, c, 0 }, { 0, 0, 1 } };
            var t = new RigidTransform();
            t.R = R;
            t.T = new[]
            {
                cx - (R[0, 0] * cx + R[0, 1] * cy + R[0, 2] * cz),
                cy - (R[1, 0] * cx + R[1, 1] * cy + R[1, 2] * cz),
                cz - (R[2, 0] * cx + R[2, 1] * cy + R[2, 2] * cz)
            };
            return t;
        }

        /// <summary>Aplica primero esta transformación y después 'd'.</summary>
        public RigidTransform Then(RigidTransform d)
        {
            var r = new RigidTransform();
            var nr = new double[3, 3];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    nr[i, j] = d.R[i, 0] * R[0, j] + d.R[i, 1] * R[1, j] + d.R[i, 2] * R[2, j];
            r.R = nr;
            r.T = new[]
            {
                d.R[0, 0] * T[0] + d.R[0, 1] * T[1] + d.R[0, 2] * T[2] + d.T[0],
                d.R[1, 0] * T[0] + d.R[1, 1] * T[1] + d.R[1, 2] * T[2] + d.T[1],
                d.R[2, 0] * T[0] + d.R[2, 1] * T[1] + d.R[2, 2] * T[2] + d.T[2]
            };
            return r;
        }

        // ---- ajuste por puntos (método de Horn) ----
        public static RigidTransform Fit(IList<Vector3> a, IList<Vector3> b)
        {
            int n = a.Count;
            if (n < 3 || b.Count != n) throw new Exception("Se necesitan al menos 3 pares de puntos.");
            double[] ca = new double[3], cb = new double[3];
            for (int i = 0; i < n; i++)
            {
                ca[0] += a[i].X; ca[1] += a[i].Y; ca[2] += a[i].Z;
                cb[0] += b[i].X; cb[1] += b[i].Y; cb[2] += b[i].Z;
            }
            for (int k = 0; k < 3; k++) { ca[k] /= n; cb[k] /= n; }
            double Sxx = 0, Sxy = 0, Sxz = 0, Syx = 0, Syy = 0, Syz = 0, Szx = 0, Szy = 0, Szz = 0;
            for (int i = 0; i < n; i++)
            {
                double ax = a[i].X - ca[0], ay = a[i].Y - ca[1], az = a[i].Z - ca[2];
                double bx = b[i].X - cb[0], by = b[i].Y - cb[1], bz = b[i].Z - cb[2];
                Sxx += ax * bx; Sxy += ax * by; Sxz += ax * bz;
                Syx += ay * bx; Syy += ay * by; Syz += ay * bz;
                Szx += az * bx; Szy += az * by; Szz += az * bz;
            }
            var N = new double[4, 4]
            {
                { Sxx + Syy + Szz, Syz - Szy, Szx - Sxz, Sxy - Syx },
                { Syz - Szy, Sxx - Syy - Szz, Sxy + Syx, Szx + Sxz },
                { Szx - Sxz, Sxy + Syx, -Sxx + Syy - Szz, Syz + Szy },
                { Sxy - Syx, Szx + Sxz, Syz + Szy, -Sxx - Syy + Szz }
            };
            double[] q = TopEigenvector(N);
            double q0 = q[0], q1 = q[1], q2 = q[2], q3 = q[3];
            var t = new RigidTransform();
            t.R = new double[3, 3]
            {
                { q0*q0 + q1*q1 - q2*q2 - q3*q3, 2*(q1*q2 - q0*q3), 2*(q1*q3 + q0*q2) },
                { 2*(q1*q2 + q0*q3), q0*q0 - q1*q1 + q2*q2 - q3*q3, 2*(q2*q3 - q0*q1) },
                { 2*(q1*q3 - q0*q2), 2*(q2*q3 + q0*q1), q0*q0 - q1*q1 - q2*q2 + q3*q3 }
            };
            for (int r = 0; r < 3; r++)
                t.T[r] = cb[r] - (t.R[r, 0] * ca[0] + t.R[r, 1] * ca[1] + t.R[r, 2] * ca[2]);
            return t;
        }

        static double[] TopEigenvector(double[,] A)
        {
            const int n = 4;
            var a = (double[,])A.Clone();
            var V = new double[n, n];
            for (int i = 0; i < n; i++) V[i, i] = 1;
            for (int sweep = 0; sweep < 80; sweep++)
            {
                double off = 0;
                for (int p = 0; p < n - 1; p++) for (int q = p + 1; q < n; q++) off += a[p, q] * a[p, q];
                if (off < 1e-22) break;
                for (int p = 0; p < n - 1; p++)
                    for (int q = p + 1; q < n; q++)
                    {
                        if (Math.Abs(a[p, q]) < 1e-300) continue;
                        double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                        double t = theta == 0 ? 1 : Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                        double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                        for (int k = 0; k < n; k++)
                        {
                            double akp = a[k, p], akq = a[k, q];
                            a[k, p] = c * akp - s * akq; a[k, q] = s * akp + c * akq;
                        }
                        for (int k = 0; k < n; k++)
                        {
                            double apk = a[p, k], aqk = a[q, k];
                            a[p, k] = c * apk - s * aqk; a[q, k] = s * apk + c * aqk;
                        }
                        for (int k = 0; k < n; k++)
                        {
                            double vkp = V[k, p], vkq = V[k, q];
                            V[k, p] = c * vkp - s * vkq; V[k, q] = s * vkp + c * vkq;
                        }
                    }
            }
            int m = 0;
            for (int i = 1; i < n; i++) if (a[i, i] > a[m, m]) m = i;
            return new[] { V[0, m], V[1, m], V[2, m], V[3, m] };
        }

        // ---- envoltorios con Point3D ----
        public static RigidTransform FitPoints(IList<Point3D> src, IList<Point3D> dst)
        {
            return Fit(src.Select(p => new Vector3((float)p.X, (float)p.Y, (float)p.Z)).ToList(),
                       dst.Select(p => new Vector3((float)p.X, (float)p.Y, (float)p.Z)).ToList());
        }

        public static double RmsPoints(RigidTransform xf, IList<Point3D> src, IList<Point3D> dst)
        {
            double s = 0;
            for (int i = 0; i < src.Count; i++)
            {
                var p = xf.Apply(new Vector3((float)src[i].X, (float)src[i].Y, (float)src[i].Z));
                double dx = p.X - dst[i].X, dy = p.Y - dst[i].Y, dz = p.Z - dst[i].Z;
                s += dx * dx + dy * dy + dz * dz;
            }
            return Math.Sqrt(s / src.Count);
        }
    }

    public static class Rigid
    {
        /// <summary>Verdadero si cerca del punto hay valores del volumen por encima de 'metalHU' (restauraciones metálicas, artefactos).</summary>
        static bool IsMetal(Volume vol, Vector3 p, double metalHU)
        {
            const double r = 2.0;
            if (vol.Sample(p.X, p.Y, p.Z) > metalHU) return true;
            if (vol.Sample(p.X + r, p.Y, p.Z) > metalHU || vol.Sample(p.X - r, p.Y, p.Z) > metalHU) return true;
            if (vol.Sample(p.X, p.Y + r, p.Z) > metalHU || vol.Sample(p.X, p.Y - r, p.Z) > metalHU) return true;
            if (vol.Sample(p.X, p.Y, p.Z + r) > metalHU || vol.Sample(p.X, p.Y, p.Z - r) > metalHU) return true;
            return false;
        }

        /// <summary>Distancia (mm, máx. 4) de cada vértice del escaneo a la superficie del CBCT; 4 = sin superficie cercana.</summary>
        public static float[] Errors(TriMesh scan, TriMesh target, Volume vol, double metalHU)
        {
            float mnx = float.MaxValue, mny = float.MaxValue, mnz = float.MaxValue, mxx = float.MinValue, mxy = float.MinValue, mxz = float.MinValue;
            foreach (var p in scan.V)
            {
                mnx = Math.Min(mnx, p.X); mxx = Math.Max(mxx, p.X);
                mny = Math.Min(mny, p.Y); mxy = Math.Max(mxy, p.Y);
                mnz = Math.Min(mnz, p.Z); mxz = Math.Max(mxz, p.Z);
            }
            const float pad = 6f;
            var tgt = new List<Vector3>();
            foreach (var v in target.V)
                if (v.X >= mnx - pad && v.X <= mxx + pad && v.Y >= mny - pad && v.Y <= mxy + pad && v.Z >= mnz - pad && v.Z <= mxz + pad)
                { if (vol == null || !IsMetal(vol, v, metalHU)) tgt.Add(v); }
            int stepT = Math.Max(1, tgt.Count / 300000);
            if (stepT > 1) tgt = tgt.Where((v, i) => i % stepT == 0).ToList();
            var err = new float[scan.V.Count];
            for (int i = 0; i < err.Length; i++) err[i] = 4f;
            if (tgt.Count < 50) return err;

            const double cell = 2.0;
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < tgt.Count; i++)
            {
                long k = Key((int)Math.Floor(tgt[i].X / cell), (int)Math.Floor(tgt[i].Y / cell), (int)Math.Floor(tgt[i].Z / cell));
                List<int> l;
                if (!grid.TryGetValue(k, out l)) { l = new List<int>(); grid[k] = l; }
                l.Add(i);
            }
            System.Threading.Tasks.Parallel.For(0, scan.V.Count, i =>
            {
                var p = scan.V[i];
                int cx = (int)Math.Floor(p.X / cell), cy = (int)Math.Floor(p.Y / cell), cz = (int)Math.Floor(p.Z / cell);
                double bd = 16.0;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            List<int> l;
                            if (!grid.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out l)) continue;
                            foreach (int j in l)
                            {
                                double ex = tgt[j].X - p.X, ey = tgt[j].Y - p.Y, ez = tgt[j].Z - p.Z;
                                double dd = ex * ex + ey * ey + ez * ez;
                                if (dd < bd) bd = dd;
                            }
                        }
                err[i] = (float)Math.Sqrt(bd);
            });
            return err;
        }

        static long Key(int x, int y, int z)
        {
            return (((long)(x + 100000)) * 200003L + (y + 100000)) * 200003L + (z + 100000);
        }

        /// <summary>
        /// Refina la alineación del escaneo (origen) contra la superficie del CBCT (destino) con ICP recortado.
        /// 'init' lleva el escaneo aproximadamente a su lugar.
        /// </summary>
        public static IcpResult Register(TriMesh scan, TriMesh target, RigidTransform init, Volume vol = null, double metalHU = 1e9)
        {
            // fuente: submuestreo del escaneo
            int stepS = Math.Max(1, scan.V.Count / 6000);
            var src = new List<Vector3>();
            for (int i = 0; i < scan.V.Count; i += stepS) src.Add(scan.V[i]);

            // caja del escaneo ya alineado
            float mnx = float.MaxValue, mny = float.MaxValue, mnz = float.MaxValue, mxx = float.MinValue, mxy = float.MinValue, mxz = float.MinValue;
            foreach (var s in src)
            {
                var p = init.Apply(s);
                mnx = Math.Min(mnx, p.X); mxx = Math.Max(mxx, p.X);
                mny = Math.Min(mny, p.Y); mxy = Math.Max(mxy, p.Y);
                mnz = Math.Min(mnz, p.Z); mxz = Math.Max(mxz, p.Z);
            }
            const float pad = 6f;
            var tgt = new List<Vector3>();
            foreach (var v in target.V)
                if (v.X >= mnx - pad && v.X <= mxx + pad && v.Y >= mny - pad && v.Y <= mxy + pad && v.Z >= mnz - pad && v.Z <= mxz + pad)
                { if (vol == null || !IsMetal(vol, v, metalHU)) tgt.Add(v); }
            int stepT = Math.Max(1, tgt.Count / 250000);
            if (stepT > 1) tgt = tgt.Where((v, i) => i % stepT == 0).ToList();
            if (tgt.Count < 50) return new IcpResult { Xf = init, Rms = double.NaN };

            const double cell = 2.0;
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < tgt.Count; i++)
            {
                long k = Key((int)Math.Floor(tgt[i].X / cell), (int)Math.Floor(tgt[i].Y / cell), (int)Math.Floor(tgt[i].Z / cell));
                List<int> l;
                if (!grid.TryGetValue(k, out l)) { l = new List<int>(); grid[k] = l; }
                l.Add(i);
            }

            var cur = init; double prev = double.MaxValue, rms = double.NaN;
            for (int it = 0; it < 40; it++)
            {
                var a = new List<Vector3>(); var b = new List<Vector3>(); var d = new List<double>();
                foreach (var s in src)
                {
                    var p = cur.Apply(s);
                    int cx = (int)Math.Floor(p.X / cell), cy = (int)Math.Floor(p.Y / cell), cz = (int)Math.Floor(p.Z / cell);
                    double bd = 4.0 * 4.0; int bj = -1;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                List<int> l;
                                if (!grid.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out l)) continue;
                                foreach (int j in l)
                                {
                                    double ex = tgt[j].X - p.X, ey = tgt[j].Y - p.Y, ez = tgt[j].Z - p.Z;
                                    double dd = ex * ex + ey * ey + ez * ez;
                                    if (dd < bd) { bd = dd; bj = j; }
                                }
                            }
                    if (bj >= 0) { a.Add(s); b.Add(tgt[bj]); d.Add(Math.Sqrt(bd)); }
                }
                if (a.Count < 30) break;
                var order = Enumerable.Range(0, a.Count).OrderBy(i => d[i]).Take((int)(a.Count * 0.75)).ToList();
                var aa = order.Select(i => a[i]).ToList();
                var bb = order.Select(i => b[i]).ToList();
                cur = RigidTransform.Fit(aa, bb);
                rms = Math.Sqrt(order.Sum(i => d[i] * d[i]) / order.Count);
                if (Math.Abs(prev - rms) < 1e-4) break;
                prev = rms;
            }
            return new IcpResult { Xf = cur, Rms = rms };
        }
    }
}
