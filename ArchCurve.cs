using System;
using System.Collections.Generic;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>Curva del arco dentario (en el plano axial), remuestreada cada 0,25 mm.</summary>
    public sealed class ArchCurve
    {
        public const double Step = 0.25;
        public double[] X, Y, TX, TY, NX, NY;
        public int Count;

        static double CR(double a, double b, double c, double d, double t)
        {
            double t2 = t * t, t3 = t2 * t;
            return 0.5 * ((2 * b) + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t2 + (-a + 3 * b - 3 * c + d) * t3);
        }

        public static ArchCurve Build(IList<Point3D> pts)
        {
            int n = pts.Count;
            var dx = new List<double>(); var dy = new List<double>();
            if (n == 2)
            {
                dx.Add(pts[0].X); dy.Add(pts[0].Y); dx.Add(pts[1].X); dy.Add(pts[1].Y);
            }
            else
            {
                for (int i = 0; i < n - 1; i++)
                {
                    var p0 = pts[Math.Max(i - 1, 0)]; var p1 = pts[i];
                    var p2 = pts[i + 1]; var p3 = pts[Math.Min(i + 2, n - 1)];
                    for (int s = 0; s < 24; s++)
                    {
                        double t = s / 24.0;
                        dx.Add(CR(p0.X, p1.X, p2.X, p3.X, t));
                        dy.Add(CR(p0.Y, p1.Y, p2.Y, p3.Y, t));
                    }
                }
                dx.Add(pts[n - 1].X); dy.Add(pts[n - 1].Y);
            }
            var cum = new double[dx.Count];
            for (int i = 1; i < dx.Count; i++)
            {
                double ex = dx[i] - dx[i - 1], ey = dy[i] - dy[i - 1];
                cum[i] = cum[i - 1] + Math.Sqrt(ex * ex + ey * ey);
            }
            double L = cum[cum.Length - 1];
            int cnt = Math.Max(2, (int)(L / Step) + 1);
            var c = new ArchCurve();
            c.Count = cnt;
            c.X = new double[cnt]; c.Y = new double[cnt];
            c.TX = new double[cnt]; c.TY = new double[cnt];
            c.NX = new double[cnt]; c.NY = new double[cnt];
            int seg = 0;
            for (int k = 0; k < cnt; k++)
            {
                double s = Math.Min(k * Step, L);
                while (seg < dx.Count - 2 && cum[seg + 1] < s) seg++;
                double len = cum[seg + 1] - cum[seg];
                double t = len > 1e-9 ? (s - cum[seg]) / len : 0;
                c.X[k] = dx[seg] + (dx[seg + 1] - dx[seg]) * t;
                c.Y[k] = dy[seg] + (dy[seg + 1] - dy[seg]) * t;
            }
            for (int k = 0; k < cnt; k++)
            {
                int a = Math.Max(k - 1, 0), b = Math.Min(k + 1, cnt - 1);
                double tx = c.X[b] - c.X[a], ty = c.Y[b] - c.Y[a];
                double tl = Math.Sqrt(tx * tx + ty * ty);
                if (tl < 1e-9) { tx = 1; ty = 0; tl = 1; }
                c.TX[k] = tx / tl; c.TY[k] = ty / tl;
                c.NX[k] = -c.TY[k]; c.NY[k] = c.TX[k];
            }
            return c;
        }

        public int Nearest(double x, double y, out double dist)
        {
            int best = 0; double bd = double.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                double dx = X[i] - x, dy = Y[i] - y;
                double d = dx * dx + dy * dy;
                if (d < bd) { bd = d; best = i; }
            }
            dist = Math.Sqrt(bd);
            return best;
        }
    }
}
