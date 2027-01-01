using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>
    /// Trazado semiautomático del conducto dentario: entre los puntos marcados por el usuario busca, en cada corte
    /// transversal del arco, el centro de un tubo menos denso rodeado de hueso más denso, y elige el recorrido
    /// más continuo con programación dinámica. Es una ayuda: el resultado siempre hay que revisarlo.
    /// </summary>
    public static class NerveTracer
    {
        public sealed class Result
        {
            public List<Point3D> Points = new List<Point3D>();
            public double MeanContrast;
            public int Steps, WeakSteps;
        }

        const double Win = 6.0, Grid = 0.5;
        const int Half = 12, M = 2 * Half + 1;

        public static Result Trace(Volume vol, ArchCurve cv, IList<Point3D> seeds)
        {
            int n = seeds.Count;
            if (n < 2) throw new Exception("Marcá al menos 2 puntos del nervio (uno en cada extremo del tramo).");
            var ids = new int[n]; var so = new double[n]; var sz = new double[n];
            for (int k = 0; k < n; k++)
            {
                double d; int i = cv.Nearest(seeds[k].X, seeds[k].Y, out d);
                ids[k] = i;
                so[k] = (seeds[k].X - cv.X[i]) * cv.NX[i] + (seeds[k].Y - cv.Y[i]) * cv.NY[i];
                sz[k] = seeds[k].Z;
            }
            if (ids[n - 1] - ids[0] < 16) throw new Exception("Los puntos están muy juntos sobre el arco: marcá los extremos del tramo a trazar.");

            // índices de los cortes: cada 2 mm + los puntos marcados
            var idxSet = new SortedSet<int>(ids);
            for (int i = ids[0]; i <= ids[n - 1]; i += 8) idxSet.Add(i);
            var idx = idxSet.ToArray();
            int S = idx.Length;
            var hard = new bool[S];
            for (int s = 0; s < S; s++) hard[s] = ids.Contains(idx[s]);

            // recorrido base (interpolación lineal entre los puntos marcados)
            var bo = new double[S]; var bz = new double[S];
            for (int s = 0; s < S; s++)
            {
                int k = 0;
                while (k < n - 2 && idx[s] > ids[k + 1]) k++;
                int a = ids[k], b = ids[k + 1];
                double t = b == a ? 0 : Math.Max(0, Math.Min(1, (double)(idx[s] - a) / (b - a)));
                bo[s] = so[k] + (so[k + 1] - so[k]) * t;
                bz[s] = sz[k] + (sz[k + 1] - sz[k]) * t;
            }

            var contrast = new double[S, M * M];
            var node = new double[S, M * M];
            Parallel.For(0, S, s =>
            {
                int i = idx[s];
                double cx = cv.X[i], cy = cv.Y[i], nx = cv.NX[i], ny = cv.NY[i];
                for (int a = 0; a < M; a++)          // desplazamiento lateral
                    for (int b = 0; b < M; b++)      // altura
                    {
                        double da = (a - Half) * Grid, db = (b - Half) * Grid;
                        double off = bo[s] + da, z = bz[s] + db;
                        double c = Contrast(vol, cx, cy, nx, ny, off, z);
                        contrast[s, a * M + b] = c;
                        double cc = Math.Max(0, Math.Min(500, c));
                        node[s, a * M + b] = -cc / 150.0 + 0.35 * (da * da + db * db) / (Win * Win);
                    }
            });

            // programación dinámica
            const double INF = 1e18;
            var best = new double[S, M * M]; var back = new int[S, M * M];
            int center = Half * M + Half;
            for (int c = 0; c < M * M; c++) best[0, c] = c == center ? node[0, c] : INF;
            for (int s = 1; s < S; s++)
                for (int a = 0; a < M; a++)
                    for (int b = 0; b < M; b++)
                    {
                        int c = a * M + b;
                        if (hard[s] && c != center) { best[s, c] = INF; continue; }
                        double bv = INF; int bi = -1;
                        for (int pa = Math.Max(0, a - 2); pa <= Math.Min(M - 1, a + 2); pa++)
                            for (int pb = Math.Max(0, b - 2); pb <= Math.Min(M - 1, b + 2); pb++)
                            {
                                double pv = best[s - 1, pa * M + pb];
                                if (pv >= INF) continue;
                                double v = pv + 0.3 * ((pa - a) * (pa - a) + (pb - b) * (pb - b));
                                if (v < bv) { bv = v; bi = pa * M + pb; }
                            }
                        best[s, c] = bi < 0 ? INF : bv + node[s, c];
                        back[s, c] = bi;
                    }
            int cur = center;
            if (best[S - 1, cur] >= INF) throw new Exception("No se pudo encontrar un recorrido continuo entre los puntos.");
            var path = new int[S];
            for (int s = S - 1; s >= 0; s--) { path[s] = cur; if (s > 0) cur = back[s, cur]; }

            var res = new Result { Steps = S };
            double sum = 0; int cnt = 0;
            for (int s = 0; s < S; s++)
            {
                int a = path[s] / M, b = path[s] % M;
                int i = idx[s];
                double off = bo[s] + (a - Half) * Grid, z = bz[s] + (b - Half) * Grid;
                res.Points.Add(new Point3D(cv.X[i] + cv.NX[i] * off, cv.Y[i] + cv.NY[i] * off, z));
                if (!hard[s])
                {
                    double c = contrast[s, path[s]];
                    sum += c; cnt++;
                    if (c < 30) res.WeakSteps++;
                }
            }
            res.MeanContrast = cnt > 0 ? sum / cnt : 0;
            return res;
        }

        /// <summary>Promedio del anillo (r 2,6–3,6 mm) menos promedio del disco central (r ≤ 0,8 mm) en el plano del corte.</summary>
        static double Contrast(Volume vol, double cx, double cy, double nx, double ny, double off, double z)
        {
            Func<double, double, double> S = (o, h) => vol.Sample(cx + nx * o, cy + ny * o, h);
            double disc = S(off, z);
            for (int k = 0; k < 8; k++)
            {
                double ang = k * Math.PI / 4;
                disc += S(off + 0.8 * Math.Cos(ang), z + 0.8 * Math.Sin(ang));
            }
            disc /= 9;
            double ring = 0; int cnt = 0;
            for (int k = 0; k < 8; k++)
            {
                double ang = k * Math.PI / 4;
                ring += S(off + 2.6 * Math.Cos(ang), z + 2.6 * Math.Sin(ang));
                ring += S(off + 3.6 * Math.Cos(ang + Math.PI / 8), z + 3.6 * Math.Sin(ang + Math.PI / 8));
                cnt += 2;
            }
            ring /= cnt;
            return ring - disc;
        }
    }
}
