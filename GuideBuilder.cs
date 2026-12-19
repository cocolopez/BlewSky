using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>
    /// Genera una guía quirúrgica de soporte dentario/óseo: una cáscara de espesor constante que copia la
    /// superficie (umbral HU) alrededor de los implantes, con un manguito cilíndrico y una perforación
    /// coaxial a cada implante. Trabaja en voxels (0,4 mm) y exporta malla triangular.
    /// </summary>
    public static class GuideBuilder
    {
        /// <summary>Contorno (curva) de la guía en el plano XY, en mm. null = sin contorno.</summary>
        public static List<double[]> Outline;

        /// <summary>Saca de la guía todo lo que queda fuera del contorno (el campo f usa +dentro / -fuera).</summary>
        internal static void ClipOutline(float[] f, int nx, int ny, int nz, double ox, double oy, double g)
        {
            var poly = Outline;
            if (poly == null || poly.Count < 3) return;
            var inside = new bool[nx * ny];
            int n = poly.Count;
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    double px = ox + x * g, py = oy + y * g;
                    bool ins = false;
                    for (int i = 0, j = n - 1; i < n; j = i++)
                        if (((poly[i][1] > py) != (poly[j][1] > py)) && (px < (poly[j][0] - poly[i][0]) * (py - poly[i][1]) / (poly[j][1] - poly[i][1]) + poly[i][0])) ins = !ins;
                    inside[x + nx * y] = ins;
                }
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                        if (!inside[x + nx * y]) f[x + nx * (y + ny * z)] = -1f;
        }

        public static TriMesh Build(Volume vol, List<ImplantItem> imps, bool inferior, double thr, double thick, Action<string> log, List<GuideWindow> wins = null, GuideText txt = null, GuideParams gp = null)
        {
            if (imps.Count == 0) throw new InvalidOperationException("Colocá al menos un implante antes de generar la guía.");
            const double g = 0.4;
            double R = gp != null ? gp.Coverage : 11.0, margin = R + 2.0;     // cobertura según el tipo de guía (sin parámetros: como antes)
            double surfOff = gp != null ? gp.Offset : 0.3;                    // holgura entre la superficie y la guía
            ReductionPlane? red = gp != null ? gp.Reduction : null;           // plano de reducción ósea: lo que queda del lado reducido no cuenta como superficie

            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var im in imps)
                foreach (var p in new[] { im.Head, im.Apex })
                {
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }
            minX = Math.Max(0, minX - margin); maxX = Math.Min(vol.ExtX, maxX + margin);
            minY = Math.Max(0, minY - margin); maxY = Math.Min(vol.ExtY, maxY + margin);

            double headMax = imps.Max(i => i.Head.Z), headMin = imps.Min(i => i.Head.Z);
            double zSearchLo, zSearchHi;
            if (inferior) { zSearchHi = headMax + 8; zSearchLo = headMin - 22; }
            else { zSearchLo = headMin - 8; zSearchHi = headMax + 22; }
            zSearchLo = Math.Max(0, zSearchLo); zSearchHi = Math.Min(vol.ZTop, zSearchHi);

            double gz0 = inferior ? zSearchLo : zSearchLo - thick - 14;
            double gz1 = inferior ? zSearchHi + thick + 14 : zSearchHi;

            int nx = (int)Math.Ceiling((maxX - minX) / g) + 3;
            int ny = (int)Math.Ceiling((maxY - minY) / g) + 3;
            int nz = (int)Math.Ceiling((gz1 - gz0) / g) + 3;
            if ((long)nx * ny * nz > 45000000L) throw new InvalidOperationException("La zona de la guía es demasiado grande. Acercá los implantes.");
            double ox = minX - g, oy = minY - g, oz = gz0 - g;

            log("Construyendo superficie de apoyo...");
            var f = new float[nx * ny * nz];
            for (int i = 0; i < f.Length; i++) f[i] = -1f;

            int k0 = Math.Max(0, (int)Math.Floor(zSearchLo / vol.Sz));
            int k1 = Math.Min(vol.D - 1, (int)Math.Ceiling(zSearchHi / vol.Sz));
            int filled = 0;
            Parallel.For(1, ny - 1, gy =>
            {
                double y = oy + gy * g;
                int local = 0;
                for (int gx = 1; gx < nx - 1; gx++)
                {
                    double x = ox + gx * g;
                    bool near = false;
                    foreach (var im in imps)
                    {
                        double dx = x - im.Head.X, dy = y - im.Head.Y;
                        if (dx * dx + dy * dy < R * R) { near = true; break; }
                    }
                    if (!near) continue;
                    int vx = (int)Math.Round(x / vol.Sx), vy = (int)Math.Round(y / vol.Sy);
                    if (vx < 0 || vy < 0 || vx >= vol.W || vy >= vol.H) continue;
                    double surf = double.NaN;
                    if (inferior)
                    {
                        for (int k = k1; k >= k0; k--)
                            if (vol.Data[vx + vol.W * (vy + vol.H * k)] > thr && !(red.HasValue && red.Value.IsRemoved(new System.Numerics.Vector3((float)(vx * vol.Sx), (float)(vy * vol.Sy), (float)(k * vol.Sz))))) { surf = k * vol.Sz; break; }
                    }
                    else
                    {
                        for (int k = k0; k <= k1; k++)
                            if (vol.Data[vx + vol.W * (vy + vol.H * k)] > thr && !(red.HasValue && red.Value.IsRemoved(new System.Numerics.Vector3((float)(vx * vol.Sx), (float)(vy * vol.Sy), (float)(k * vol.Sz))))) { surf = k * vol.Sz; break; }
                    }
                    if (double.IsNaN(surf)) continue;
                    double zA = inferior ? surf + surfOff : surf - thick;
                    double zB = inferior ? surf + thick : surf - surfOff;
                    int ga = (int)Math.Ceiling((zA - oz) / g), gb = (int)Math.Floor((zB - oz) / g);
                    for (int gz = Math.Max(1, ga); gz <= Math.Min(nz - 2, gb); gz++)
                    { f[gx + nx * (gy + ny * gz)] = 1f; local++; }
                }
                System.Threading.Interlocked.Add(ref filled, local);
            });
            if (filled == 0) throw new InvalidOperationException("No se encontró superficie ósea/dentaria por encima del umbral en la zona de los implantes. Revisá el umbral y la arcada (inferior/superior).");

            log("Agregando manguitos y perforaciones...");
            ClipOutline(f, nx, ny, nz, ox, oy, g);
            foreach (var im in imps)
            {
                var up = -im.Dir;
                double rIn = im.RIn, rOut = im.ROut;
                Cyl(f, nx, ny, nz, ox, oy, oz, g, im.Head - up * 1.0, im.Head + up * (thick + im.SleeveH + 2), rOut, 1f);
            }
            foreach (var im in imps)
            {
                var up = -im.Dir;
                double rIn = im.RIn;
                Cyl(f, nx, ny, nz, ox, oy, oz, g, im.Head - up * 3.0, im.Head + up * (thick + 30), rIn, -1f);
            }

            CarveExtras(f, nx, ny, nz, ox, oy, oz, g, thick, wins, txt);
            log("Suavizando y generando malla...");
            Blur(f, nx, ny, nz);
            var mesh = MeshTools.SurfaceNets(f, nx, ny, nz);
            for (int i = 0; i < mesh.V.Count; i++)
            {
                var p = mesh.V[i];
                mesh.V[i] = new Vector3((float)(ox + p.X * g), (float)(oy + p.Y * g), (float)(oz + p.Z * g));
            }
            if (mesh.T.Count == 0) throw new InvalidOperationException("La guía quedó vacía.");
            return mesh;
        }

        /// <summary>Ventanas de inspección y texto grabado: se restan del campo de la guía.</summary>
        internal static void CarveExtras(float[] f, int nx, int ny, int nz, double ox, double oy, double oz, double g, double thick,
                                         List<GuideWindow> wins, GuideText txt)
        {
            if (wins != null)
                foreach (var w in wins)
                {
                    var wn = w.N; wn.Normalize();
                    Cyl(f, nx, ny, nz, ox, oy, oz, g, w.P - wn * (thick + 3.0), w.P + wn * (thick + 3.0), w.R, -1f);
                }
            if (txt == null || txt.Mask == null) return;
            var N = txt.N; N.Normalize();
            Vector3D rf = Math.Abs(N.Z) > 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 0, 1);
            Vector3D V = rf - Vector3D.DotProduct(rf, N) * N; V.Normalize();
            Vector3D U = Vector3D.CrossProduct(V, N);
            int mw = txt.Mask.GetLength(0), mh = txt.Mask.GetLength(1);
            double halfW = mw * txt.PxMm / 2, halfH = mh * txt.PxMm / 2;
            double rad = Math.Sqrt(halfW * halfW + halfH * halfH) + 1.5;
            int x0 = Math.Max(1, (int)Math.Floor((txt.P.X - rad - ox) / g)), x1 = Math.Min(nx - 2, (int)Math.Ceiling((txt.P.X + rad - ox) / g));
            int y0 = Math.Max(1, (int)Math.Floor((txt.P.Y - rad - oy) / g)), y1 = Math.Min(ny - 2, (int)Math.Ceiling((txt.P.Y + rad - oy) / g));
            int z0 = Math.Max(1, (int)Math.Floor((txt.P.Z - rad - oz) / g)), z1 = Math.Min(nz - 2, (int)Math.Ceiling((txt.P.Z + rad - oz) / g));
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var q = new Vector3D(ox + x * g - txt.P.X, oy + y * g - txt.P.Y, oz + z * g - txt.P.Z);
                        double dn = Vector3D.DotProduct(q, N);
                        if (dn < -1.0 || dn > 1.0) continue;
                        double uu = Vector3D.DotProduct(q, U), vv = Vector3D.DotProduct(q, V);
                        int ci = (int)Math.Floor((uu + halfW) / txt.PxMm), cj = (int)Math.Floor((halfH - vv) / txt.PxMm);
                        if (ci < 0 || cj < 0 || ci >= mw || cj >= mh) continue;
                        if (txt.Mask[ci, cj]) f[x + nx * (y + ny * z)] = -1f;
                    }
        }

        internal static void Cyl(float[] f, int nx, int ny, int nz, double ox, double oy, double oz, double g,
                        Point3D a, Point3D b, double r, float val)
        {
            double minx = Math.Min(a.X, b.X) - r, maxx = Math.Max(a.X, b.X) + r;
            double miny = Math.Min(a.Y, b.Y) - r, maxy = Math.Max(a.Y, b.Y) + r;
            double minz = Math.Min(a.Z, b.Z) - r, maxz = Math.Max(a.Z, b.Z) + r;
            int x0 = Math.Max(1, (int)Math.Floor((minx - ox) / g)), x1 = Math.Min(nx - 2, (int)Math.Ceiling((maxx - ox) / g));
            int y0 = Math.Max(1, (int)Math.Floor((miny - oy) / g)), y1 = Math.Min(ny - 2, (int)Math.Ceiling((maxy - oy) / g));
            int z0 = Math.Max(1, (int)Math.Floor((minz - oz) / g)), z1 = Math.Min(nz - 2, (int)Math.Ceiling((maxz - oz) / g));
            double abx = b.X - a.X, aby = b.Y - a.Y, abz = b.Z - a.Z;
            double l2 = abx * abx + aby * aby + abz * abz;
            double r2 = r * r;
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        double px = ox + x * g - a.X, py = oy + y * g - a.Y, pz = oz + z * g - a.Z;
                        double t = (px * abx + py * aby + pz * abz) / l2;
                        if (t < 0) t = 0; else if (t > 1) t = 1;
                        double dx = px - abx * t, dy = py - aby * t, dz = pz - abz * t;
                        if (dx * dx + dy * dy + dz * dz <= r2) f[x + nx * (y + ny * z)] = val;
                    }
        }

        internal static void Blur(float[] f, int nx, int ny, int nz)
        {
            var t = new float[f.Length];
            Parallel.For(0, nz, z =>
            {
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        int i = x + nx * (y + ny * z);
                        float s = f[i]; int c = 1;
                        if (x > 0) { s += f[i - 1]; c++; }
                        if (x < nx - 1) { s += f[i + 1]; c++; }
                        t[i] = s / c;
                    }
            });
            Parallel.For(0, nz, z =>
            {
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        int i = x + nx * (y + ny * z);
                        float s = t[i]; int c = 1;
                        if (y > 0) { s += t[i - nx]; c++; }
                        if (y < ny - 1) { s += t[i + nx]; c++; }
                        f[i] = s / c;
                    }
            });
            int sz = nx * ny;
            Parallel.For(0, nz, z =>
            {
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        int i = x + nx * (y + ny * z);
                        float s = f[i]; int c = 1;
                        if (z > 0) { s += f[i - sz]; c++; }
                        if (z < nz - 1) { s += f[i + sz]; c++; }
                        t[i] = s / c;
                    }
            });
            Array.Copy(t, f, f.Length);
        }
    }
}
