using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>
    /// Guía quirúrgica diseñada sobre el escaneo intraoral (ya alineado al CBCT): una cáscara de espesor constante
    /// que copia la superficie del escaneo (dientes y mucosa, incluidas las caras laterales) con una holgura de ajuste,
    /// más manguitos y perforaciones coaxiales a cada implante. Trabaja con un campo de distancias por voxels (0,25 mm).
    /// </summary>
    public static class GuideFromScan
    {
        sealed class Tri
        {
            public Vector3 A, B, C, N;
            public int X0, X1, Y0, Y1, Z0, Z1;
        }

        public static TriMesh Build(TriMesh scan, List<ImplantItem> imps, bool inferior, double thick, double clear, Action<string> log, List<GuideWindow> wins = null, GuideText txt = null, Vector3? removal = null, double coverage = 0)
        {
            if (imps.Count == 0) throw new InvalidOperationException("Colocá al menos un implante antes de generar la guía.");
            const double g = 0.25;
            double margin = coverage > 0 ? coverage : 12.0;   // cobertura según el tipo de guía

            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (var im in imps)
                foreach (var p in new[] { im.Head, im.Apex })
                {
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }
            minX -= margin; maxX += margin; minY -= margin; maxY += margin;
            double headMax = imps.Max(i => i.Head.Z), headMin = imps.Min(i => i.Head.Z);
            double z0 = inferior ? headMin - 10 : headMin - 30;
            double z1 = inferior ? headMax + 30 : headMax + 10;

            int nx = (int)Math.Ceiling((maxX - minX) / g) + 3;
            int ny = (int)Math.Ceiling((maxY - minY) / g) + 3;
            int nz = (int)Math.Ceiling((z1 - z0) / g) + 3;
            if ((long)nx * ny * nz > 45000000L) throw new InvalidOperationException("La zona de la guía es demasiado grande. Acercá los implantes.");
            double ox = minX - g, oy = minY - g, oz = z0 - g;

            log("Preparando la superficie del escaneo...");
            var cl = MeshOps.Cluster(scan, 0.2);
            double ex = thick + clear + 2 * g;
            var tris = new List<Tri>();
            for (int t = 0; t < cl.T.Count; t += 3)
            {
                Vector3 a = cl.V[cl.T[t]], b = cl.V[cl.T[t + 1]], c = cl.V[cl.T[t + 2]];
                float lx = Math.Min(a.X, Math.Min(b.X, c.X)), hx = Math.Max(a.X, Math.Max(b.X, c.X));
                float ly = Math.Min(a.Y, Math.Min(b.Y, c.Y)), hy = Math.Max(a.Y, Math.Max(b.Y, c.Y));
                float lz = Math.Min(a.Z, Math.Min(b.Z, c.Z)), hz = Math.Max(a.Z, Math.Max(b.Z, c.Z));
                if (hx < ox - ex || lx > ox + nx * g + ex || hy < oy - ex || ly > oy + ny * g + ex || hz < oz - ex || lz > oz + nz * g + ex) continue;
                var nrm = Vector3.Cross(b - a, c - a);
                float nl = nrm.Length();
                if (nl < 1e-9f) continue;
                var tr = new Tri { A = a, B = b, C = c, N = nrm / nl };
                tr.X0 = Math.Max(1, (int)Math.Floor((lx - ex - ox) / g)); tr.X1 = Math.Min(nx - 2, (int)Math.Ceiling((hx + ex - ox) / g));
                tr.Y0 = Math.Max(1, (int)Math.Floor((ly - ex - oy) / g)); tr.Y1 = Math.Min(ny - 2, (int)Math.Ceiling((hy + ex - oy) / g));
                tr.Z0 = Math.Max(1, (int)Math.Floor((lz - ex - oz) / g)); tr.Z1 = Math.Min(nz - 2, (int)Math.Ceiling((hz + ex - oz) / g));
                if (tr.X0 > tr.X1 || tr.Y0 > tr.Y1 || tr.Z0 > tr.Z1) continue;
                tris.Add(tr);
            }
            if (tris.Count == 0) throw new InvalidOperationException("El escaneo no queda cerca de los implantes. Revisá la alineación del escaneo con el CBCT.");

            log("Calculando distancias al escaneo (" + tris.Count + " triángulos)...");
            int total = nx * ny * nz;
            var best = new float[total];
            for (int i = 0; i < total; i++) best[i] = float.MaxValue;
            var pos = new bool[total];
            var arr = tris.ToArray();
            const int slab = 8;
            int nSlabs = (nz + slab - 1) / slab;
            Parallel.For(0, nSlabs, s =>
            {
                int zs = s * slab, ze = Math.Min(nz - 1, zs + slab - 1);
                foreach (var t in arr)
                {
                    if (t.Z1 < zs || t.Z0 > ze) continue;
                    int za = Math.Max(zs, t.Z0), zb = Math.Min(ze, t.Z1);
                    for (int z = za; z <= zb; z++)
                        for (int y = t.Y0; y <= t.Y1; y++)
                            for (int x = t.X0; x <= t.X1; x++)
                            {
                                var p = new Vector3((float)(ox + x * g), (float)(oy + y * g), (float)(oz + z * g));
                                var q = Closest(p, t.A, t.B, t.C);
                                var d = p - q;
                                float d2 = d.LengthSquared();
                                int idx = x + nx * (y + ny * z);
                                if (d2 < best[idx]) { best[idx] = d2; pos[idx] = Vector3.Dot(d, t.N) >= 0; }
                            }
                }
            });

            var f = new float[total];
            float th = (float)thick, cr = (float)clear;
            Parallel.For(0, nz, z =>
            {
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        int i = x + nx * (y + ny * z);
                        if (best[i] == float.MaxValue) { f[i] = -1f; continue; }
                        float dist = (float)Math.Sqrt(best[i]);
                        f[i] = pos[i] ? Math.Min(dist - cr, th - dist) : -(dist + cr);
                    }
            });

            if (removal.HasValue && removal.Value.LengthSquared() > 1e-6f)
            {
                // bloqueo de socavados: se saca de la guía todo el material que quedaría bajo un saliente del escaneo
                // según la dirección de inserción, para que la guía pueda retirarse sin trabarse
                log("Bloqueando socavados...");
                var rd = Vector3.Normalize(removal.Value);
                const double maxUp = 10.0, stepMm = 0.4;
                Parallel.For(0, nz, z =>
                {
                    for (int y = 0; y < ny; y++)
                        for (int x = 0; x < nx; x++)
                        {
                            int i = x + nx * (y + ny * z);
                            if (f[i] <= 0 || !pos[i] || best[i] == float.MaxValue) continue;
                            for (double s = stepMm; s <= maxUp; s += stepMm)
                            {
                                int xi = (int)Math.Round(x + rd.X * s / g), yi = (int)Math.Round(y + rd.Y * s / g), zi = (int)Math.Round(z + rd.Z * s / g);
                                if (xi < 0 || yi < 0 || zi < 0 || xi >= nx || yi >= ny || zi >= nz) break;
                                int j = xi + nx * (yi + ny * zi);
                                if (best[j] != float.MaxValue && !pos[j]) { f[i] = -1f; break; }
                            }
                        }
                });
            }

            GuideBuilder.ClipOutline(f, nx, ny, nz, ox, oy, g);
            log("Agregando manguitos y perforaciones...");
            var tops = new double[imps.Count];
            for (int k = 0; k < imps.Count; k++)
            {
                var im = imps[k];
                var up = -im.Dir;
                double t0 = RayHit(cl, new Vector3((float)im.Head.X, (float)im.Head.Y, (float)im.Head.Z),
                                       new Vector3((float)up.X, (float)up.Y, (float)up.Z));
                tops[k] = double.IsNaN(t0) ? 2.5 : t0;
            }
            for (int k = 0; k < imps.Count; k++)
            {
                var im = imps[k]; var up = -im.Dir;
                double rIn = im.RIn, rOut = im.ROut;
                double t0 = tops[k];
                GuideBuilder.Cyl(f, nx, ny, nz, ox, oy, oz, g, im.Head + up * Math.Max(0, t0 - 1.5), im.Head + up * (t0 + thick + im.SleeveH), rOut, 1f);
            }
            for (int k = 0; k < imps.Count; k++)
            {
                var im = imps[k]; var up = -im.Dir;
                double rIn = im.RIn;
                GuideBuilder.Cyl(f, nx, ny, nz, ox, oy, oz, g, im.Head, im.Head + up * (tops[k] + thick + 40), rIn, -1f);
            }

            GuideBuilder.CarveExtras(f, nx, ny, nz, ox, oy, oz, g, thick, wins, txt);
            log("Generando malla...");
            GuideBuilder.Blur(f, nx, ny, nz);
            var mesh = MeshTools.SurfaceNets(f, nx, ny, nz);
            for (int i = 0; i < mesh.V.Count; i++)
            {
                var p = mesh.V[i];
                mesh.V[i] = new Vector3((float)(ox + p.X * g), (float)(oy + p.Y * g), (float)(oz + p.Z * g));
            }
            if (mesh.T.Count == 0) throw new InvalidOperationException("La guía quedó vacía. Revisá la alineación del escaneo y la posición de los implantes.");
            return mesh;
        }

        static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) { float v = d1 / (d1 - d3); return a + v * ab; }
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) { float w = d2 / (d2 - d6); return a + w * ac; }
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0)
            {
                float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                return b + w * (c - b);
            }
            float denom = 1f / (va + vb + vc);
            float v2 = vb * denom, w2 = vc * denom;
            return a + ab * v2 + ac * w2;
        }

        /// <summary>Primera intersección (t &gt; 0) de un rayo con la malla; NaN si no hay.</summary>
        static double RayHit(TriMesh m, Vector3 o, Vector3 d)
        {
            double best = double.NaN;
            for (int t = 0; t < m.T.Count; t += 3)
            {
                Vector3 a = m.V[m.T[t]], b = m.V[m.T[t + 1]], c = m.V[m.T[t + 2]];
                Vector3 e1 = b - a, e2 = c - a;
                Vector3 h = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, h);
                if (Math.Abs(det) < 1e-9f) continue;
                float inv = 1f / det;
                Vector3 s = o - a;
                float u = inv * Vector3.Dot(s, h);
                if (u < 0 || u > 1) continue;
                Vector3 q = Vector3.Cross(s, e1);
                float v = inv * Vector3.Dot(d, q);
                if (v < 0 || u + v > 1) continue;
                float tt = inv * Vector3.Dot(e2, q);
                if (tt > 0.05f && (double.IsNaN(best) || tt < best)) best = tt;
            }
            return best;
        }
    }
}
