using System;

namespace ImplantPlan
{
    /// <summary>Volumen CBCT/TC. Coordenadas en mm: x (derecha-izquierda), y (anterior-posterior), z (arriba).</summary>
    public sealed class Volume
    {
        public int W, H, D;
        public double Sx = 1, Sy = 1, Sz = 1;
        public short[] Data;
        public const float Air = -1000f;

        public Volume(int w, int h, int d, double sx, double sy, double sz)
        {
            W = w; H = h; D = d; Sx = sx; Sy = sy; Sz = sz;
            Data = new short[w * h * d];
        }

        public double ExtX { get { return (W - 1) * Sx; } }
        public double ExtY { get { return (H - 1) * Sy; } }
        public double ZTop { get { return (D - 1) * Sz; } }

        public float Sample(double xm, double ym, double zm)
        {
            double fx = xm / Sx, fy = ym / Sy, fz = zm / Sz;
            if (fx < 0 || fy < 0 || fz < 0 || fx >= W - 1 || fy >= H - 1 || fz >= D - 1) return Air;
            int x0 = (int)fx, y0 = (int)fy, z0 = (int)fz;
            double tx = fx - x0, ty = fy - y0, tz = fz - z0;
            int i = x0 + W * (y0 + H * z0);
            int dy = W, dz = W * H;
            double c00 = Data[i] * (1 - tx) + Data[i + 1] * tx;
            double c10 = Data[i + dy] * (1 - tx) + Data[i + dy + 1] * tx;
            double c01 = Data[i + dz] * (1 - tx) + Data[i + dz + 1] * tx;
            double c11 = Data[i + dy + dz] * (1 - tx) + Data[i + dy + dz + 1] * tx;
            double c0 = c00 * (1 - ty) + c10 * ty;
            double c1 = c01 * (1 - ty) + c11 * ty;
            return (float)(c0 * (1 - tz) + c1 * tz);
        }

        public void AutoWindow(out double level, out double width)
        {
            var hist = new int[65536];
            long total = 0;
            for (int i = 0; i < Data.Length; i += 5) { hist[Data[i] + 32768]++; total++; }
            long lo = (long)(total * 0.005), hi = (long)(total * 0.997);
            long acc = 0;
            int pl = 0, ph = 65535;
            bool gotLo = false;
            for (int b = 0; b < 65536; b++)
            {
                acc += hist[b];
                if (!gotLo && acc >= lo) { pl = b; gotLo = true; }
                if (acc >= hi) { ph = b; break; }
            }
            double a = pl - 32768, c = ph - 32768;
            if (c - a < 50) { a = -500; c = 2500; }
            level = (a + c) / 2;
            width = Math.Max(50, c - a);
        }
    }
}
