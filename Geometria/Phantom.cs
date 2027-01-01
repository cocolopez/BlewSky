using System;
using System.Threading.Tasks;

namespace ImplantPlan
{
    /// <summary>Caso de demostración: mandíbula sintética con conducto dentario, para probar sin tomografía.</summary>
    public static class Phantom
    {
        public static Volume Create()
        {
            int W = 200, H = 200, D = 140;
            double s = 0.35;
            var v = new Volume(W, H, D, s, s, s);
            double cx = W * s / 2, cy = H * s * 0.35;
            int n = 240;
            var ax = new double[n]; var ay = new double[n];
            for (int i = 0; i < n; i++)
            {
                double x = -24 + 48.0 * i / (n - 1);
                ax[i] = cx + x; ay[i] = cy + 0.045 * x * x;
            }
            double zb = 22, ea = 6.5, eb = 12;
            Parallel.For(0, W, i =>
            {
                var rnd = new Random(1000 + i);
                double px = i * s;
                for (int j = 0; j < H; j++)
                {
                    double py = j * s;
                    int best = 0; double bd = double.MaxValue;
                    for (int k = 0; k < n; k++)
                    {
                        double dx = ax[k] - px, dy = ay[k] - py;
                        double d2 = dx * dx + dy * dy;
                        if (d2 < bd) { bd = d2; best = k; }
                    }
                    int a = Math.Max(best - 1, 0), b = Math.Min(best + 1, n - 1);
                    double tx = ax[b] - ax[a], ty = ay[b] - ay[a];
                    double tl = Math.Sqrt(tx * tx + ty * ty); tx /= tl; ty /= tl;
                    double rx = px - ax[best], ry = py - ay[best];
                    double signed = tx * ry - ty * rx;
                    for (int k = 0; k < D; k++)
                    {
                        double z = k * s;
                        double q = (signed / ea) * (signed / ea) + ((z - zb) / eb) * ((z - zb) / eb);
                        double val;
                        if (q < 1)
                        {
                            val = q > 0.72 ? 1500 : 450;
                            double cd = signed - 1.0, cz = z - (zb - 6);
                            if (cd * cd + cz * cz < 1.3 * 1.3) val = 60;
                        }
                        else if (q < 1.9) val = 55;
                        else val = -1000;
                        val += rnd.Next(-15, 16);
                        v.Data[i + W * (j + H * k)] = (short)val;
                    }
                }
            });
            return v;
        }
    }
}
