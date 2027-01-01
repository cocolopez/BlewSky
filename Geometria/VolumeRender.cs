using System;
using System.Threading.Tasks;

namespace ImplantPlan
{
    /// <summary>Copia reducida del volumen (promedio por bloques) para renderizar rápido en CPU.</summary>
    public sealed class VolumeGrid
    {
        public int W, H, D;
        public double Sx, Sy, Sz;
        public short[] Data;

        public static VolumeGrid From(Volume v)
        {
            int fx = Math.Max(1, (int)Math.Ceiling(v.W / 192.0));
            int fy = Math.Max(1, (int)Math.Ceiling(v.H / 192.0));
            int fz = Math.Max(1, (int)Math.Ceiling(v.D / 192.0));
            var g = new VolumeGrid { W = Math.Max(1, v.W / fx), H = Math.Max(1, v.H / fy), D = Math.Max(1, v.D / fz) };
            g.Sx = v.Sx * fx; g.Sy = v.Sy * fy; g.Sz = v.Sz * fz;
            g.Data = new short[g.W * g.H * g.D];
            int W = v.W, H = v.H;
            var src = v.Data;
            Parallel.For(0, g.D, k =>
            {
                for (int j = 0; j < g.H; j++)
                    for (int i = 0; i < g.W; i++)
                    {
                        long sum = 0; int cnt = 0;
                        for (int c = 0; c < fz; c++)
                            for (int b = 0; b < fy; b++)
                                for (int a = 0; a < fx; a++)
                                {
                                    int x = i * fx + a, y = j * fy + b, z = k * fz + c;
                                    if (x < W && y < H && z < v.D) { sum += src[x + W * (y + H * z)]; cnt++; }
                                }
                        g.Data[i + g.W * (j + g.H * k)] = (short)(cnt > 0 ? sum / cnt : -1000);
                    }
            });
            return g;
        }

        public int At(int i, int j, int k)
        {
            if (i < 0) i = 0; else if (i >= W) i = W - 1;
            if (j < 0) j = 0; else if (j >= H) j = H - 1;
            if (k < 0) k = 0; else if (k >= D) k = D - 1;
            return Data[i + W * (j + H * k)];
        }
    }

    /// <summary>Renderizado de volumen por trazado de rayos (proyección ortogonal). Modos: 0 hueso sombreado, 1 composición piel + hueso, 2 MIP.</summary>
    public static class VolumeRender
    {
        // Rampa de color por densidad (relativa al umbral): hueso esponjoso cálido -> cortical marfil -> esmalte blanco -> metal celeste.
        static readonly double[] RampPos = { 0, 300, 800, 1400, 2200 };
        static readonly double[][] RampCol =
        {
            new[] { 196.0, 150, 105 }, new[] { 222.0, 188, 140 }, new[] { 242.0, 230, 200 }, new[] { 246.0, 246, 248 }, new[] { 170.0, 220, 255 }
        };

        static void Ramp(double rel, out double r, out double g, out double b)
        {
            if (rel <= RampPos[0]) { r = RampCol[0][0]; g = RampCol[0][1]; b = RampCol[0][2]; return; }
            for (int i = 1; i < RampPos.Length; i++)
            {
                if (rel <= RampPos[i])
                {
                    double t = (rel - RampPos[i - 1]) / (RampPos[i] - RampPos[i - 1]);
                    r = RampCol[i - 1][0] + (RampCol[i][0] - RampCol[i - 1][0]) * t;
                    g = RampCol[i - 1][1] + (RampCol[i][1] - RampCol[i - 1][1]) * t;
                    b = RampCol[i - 1][2] + (RampCol[i][2] - RampCol[i - 1][2]) * t;
                    return;
                }
            }
            int n = RampPos.Length - 1;
            r = RampCol[n][0]; g = RampCol[n][1]; b = RampCol[n][2];
        }

        public static byte[] Render(VolumeGrid g, double yawDeg, double pitchDeg, double zoom, int mode, double thr, int size)
        {
            double yaw = yawDeg * Math.PI / 180, pit = pitchDeg * Math.PI / 180;
            // base: mira hacia +Y (desde adelante del paciente), arriba +Z, derecha +X
            double dx0 = 0, dy0 = Math.Cos(pit), dz0 = Math.Sin(pit);
            double ux0 = 0, uy0 = -Math.Sin(pit), uz0 = Math.Cos(pit);
            double cy = Math.Cos(yaw), sy = Math.Sin(yaw);
            double[] dir = { dx0 * cy - dy0 * sy, dx0 * sy + dy0 * cy, dz0 };
            double[] up = { ux0 * cy - uy0 * sy, ux0 * sy + uy0 * cy, uz0 };
            double[] right = { cy, sy, 0 };

            double ex = (g.W - 1) * g.Sx, ey = (g.H - 1) * g.Sy, ez = (g.D - 1) * g.Sz;
            double cx = ex / 2, cyy = ey / 2, cz = ez / 2;
            double R = 0.5 * Math.Sqrt(ex * ex + ey * ey + ez * ez);
            double pix = 2 * R / (size * Math.Max(0.1, zoom));
            double dt = Math.Max(0.3, Math.Min(g.Sx, Math.Min(g.Sy, g.Sz)));
            int steps = (int)(2 * R / dt);
            var buf = new byte[size * size * 4];

            Parallel.For(0, size, py =>
            {
                for (int px = 0; px < size; px++)
                {
                    double u = (px - size / 2 + 0.5) * pix, v = (size / 2 - py - 0.5) * pix;
                    double ox = cx + right[0] * u + up[0] * v - dir[0] * R;
                    double oy = cyy + right[1] * u + up[1] * v - dir[1] * R;
                    double oz = cz + right[2] * u + up[2] * v - dir[2] * R;
                    double r = 26, gg = 26, b = 26;

                    if (mode == 2)
                    {
                        int best = -1000; bool any = false;
                        for (int s = 0; s < steps; s++)
                        {
                            double t = s * dt;
                            int i = (int)((ox + dir[0] * t) / g.Sx + 0.5), j = (int)((oy + dir[1] * t) / g.Sy + 0.5), k = (int)((oz + dir[2] * t) / g.Sz + 0.5);
                            if (i < 0 || j < 0 || k < 0 || i >= g.W || j >= g.H || k >= g.D) continue;
                            any = true;
                            int val = g.Data[i + g.W * (j + g.H * k)];
                            if (val > best) best = val;
                        }
                        if (any)
                        {
                            double t = (best + 200.0) / 2700.0; t = t < 0 ? 0 : (t > 1 ? 1 : t);
                            r = gg = b = 20 + 235 * t;
                        }
                    }
                    else if (mode == 0 || mode == 3)
                    {
                        for (int s = 0; s < steps; s++)
                        {
                            double t = s * dt;
                            int i = (int)((ox + dir[0] * t) / g.Sx + 0.5), j = (int)((oy + dir[1] * t) / g.Sy + 0.5), k = (int)((oz + dir[2] * t) / g.Sz + 0.5);
                            if (i < 0 || j < 0 || k < 0 || i >= g.W || j >= g.H || k >= g.D) continue;
                            int v0 = g.Data[i + g.W * (j + g.H * k)];
                            if (v0 <= thr) continue;
                            double sh = Shade(g, i, j, k, dir);
                            double depth = 1 - 0.35 * (t / (2 * R));
                            double f = (0.15 + 0.85 * sh) * depth;
                            // hueso menos denso (esponjoso) más cálido, más denso más claro
                            double tone = (v0 - thr) / 1200.0; tone = tone < 0 ? 0 : (tone > 1 ? 1 : tone);
                            double spec = 70 * Math.Pow(sh, 18) * depth;
                            if (mode == 3)
                            {
                                double cr, cg, cb;
                                Ramp(v0 - thr, out cr, out cg, out cb);
                                r = cr * f + spec; gg = cg * f + spec; b = cb * f + spec;
                            }
                            else { r = (214 + 32 * tone) * f + spec; gg = (184 + 56 * tone) * f + spec; b = (140 + 85 * tone) * f + spec; }
                            break;
                        }
                    }
                    else
                    {
                        double a = 0, cr = 0, cg = 0, cb = 0;
                        for (int s = 0; s < steps && a < 0.97; s++)
                        {
                            double t = s * dt;
                            int i = (int)((ox + dir[0] * t) / g.Sx + 0.5), j = (int)((oy + dir[1] * t) / g.Sy + 0.5), k = (int)((oz + dir[2] * t) / g.Sz + 0.5);
                            if (i < 0 || j < 0 || k < 0 || i >= g.W || j >= g.H || k >= g.D) continue;
                            int val = g.Data[i + g.W * (j + g.H * k)];
                            double al; double c0, c1, c2;
                            if (val > thr) { al = 0.9; c0 = 238; c1 = 228; c2 = 205; }
                            else if (val > -350) { al = 0.05 * (val + 350.0) / (thr + 350.0); c0 = 225; c1 = 165; c2 = 140; }
                            else continue;
                            if (al < 0.004) continue;
                            double sh = Shade(g, i, j, k, dir);
                            double f = 0.25 + 0.75 * sh;
                            double w = al * (1 - a);
                            cr += w * c0 * f; cg += w * c1 * f; cb += w * c2 * f;
                            a += w;
                        }
                        r = cr + (1 - a) * 26; gg = cg + (1 - a) * 26; b = cb + (1 - a) * 26;
                    }
                    int o = (py * size + px) * 4;
                    buf[o] = (byte)Math.Min(255, b); buf[o + 1] = (byte)Math.Min(255, gg); buf[o + 2] = (byte)Math.Min(255, r); buf[o + 3] = 255;
                }
            });
            return buf;
        }

        /// <summary>Luz desde la cámara: producto de la normal (gradiente) con la dirección hacia el observador.</summary>
        static double Shade(VolumeGrid g, int i, int j, int k, double[] dir)
        {
            double gx = (g.At(i + 1, j, k) - g.At(i - 1, j, k)) / g.Sx;
            double gy = (g.At(i, j + 1, k) - g.At(i, j - 1, k)) / g.Sy;
            double gz = (g.At(i, j, k + 1) - g.At(i, j, k - 1)) / g.Sz;
            double len = Math.Sqrt(gx * gx + gy * gy + gz * gz);
            if (len < 1e-6) return 0.5;
            // los valores crecen hacia el interior: la normal exterior es -grad
            double d = (-gx * -dir[0] + -gy * -dir[1] + -gz * -dir[2]) / len;
            return d < 0 ? 0 : (d > 1 ? 1 : d);
        }
    }
}
