using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    public enum InfillKind { Ninguno, Panal, Triangulos, Reticula }

    /// <summary>Vaciado de modelos con relleno interno opcional y orificios de drenaje (se suma a MeshOps).</summary>
    public static partial class MeshOps
    {
        /// <summary>
        /// Vacía un modelo CERRADO dejando una pared de 'wall' mm. Opcionalmente agrega orificios de drenaje en la parte más baja
        /// (según 'down') y un relleno interno (panal, triángulos o retícula) para dar rigidez.
        /// Sin drenajes ni relleno se conserva el detalle de la superficie original; con ellos el resultado se vuelve a mallar por vóxeles (voxelMm).
        /// </summary>
        public static TriMesh Hollow(TriMesh m, double wall, double voxelMm = 0.3, int drainHoles = 0, double drainDiameter = 2.5,
                                     Vector3? down = null, InfillKind infill = InfillKind.Ninguno, double cell = 4.0, double strut = 0.8, long maxVoxels = 30000000)
        {
            if (wall <= 0) throw new ArgumentException("El espesor de pared debe ser mayor que 0.");
            if (drainHoles <= 0 && infill == InfillKind.Ninguno)
            {
                var inner = Offset(m, -wall, voxelMm, maxVoxels);
                if (inner.T.Count == 0) throw new InvalidOperationException("El espesor de pared es demasiado grande para este modelo.");
                return Merge(m, FlipNormals(inner));
            }
            Vector3 mn, mx;
            if (!Bounds(m, out mn, out mx)) return new TriMesh();
            var g = MakeGrid(mn, mx, voxelMm, 4 * voxelMm, maxVoxels);
            var f = SignedDistance(m, g);   // negativo dentro

            var D = Vector3.Normalize(down ?? -Vector3.UnitZ);
            var drains = new List<Vector3>();
            if (drainHoles > 0)
            {
                var order = Enumerable.Range(0, m.V.Count).OrderByDescending(i => Vector3.Dot(m.V[i], D)).ToList();
                float sep = (float)(drainDiameter * 3);
                foreach (int i in order)
                {
                    var p = m.V[i];
                    bool far = true;
                    foreach (var q in drains)
                    {
                        var dd = p - q; dd -= D * Vector3.Dot(dd, D);
                        if (dd.Length() < sep) { far = false; break; }
                    }
                    if (far) drains.Add(p);
                    if (drains.Count >= drainHoles) break;
                }
            }
            float up = (float)(2 * wall + 3);
            float rad = (float)(drainDiameter / 2);
            float overlap = (float)Math.Min(0.5, wall * 0.5);
            float w0 = (float)wall, cs = (float)cell, st = (float)strut;
            var org = g.Origin; float step = g.Step; int nx = g.NX, ny = g.NY;
            long n = g.Count;
            Parallel.For(0, (int)((n + 65535) / 65536), blk =>
            {
                long s0 = blk * 65536L, e0 = Math.Min(n, s0 + 65536);
                for (long idx = s0; idx < e0; idx++)
                {
                    float fo = -f[idx];                 // profundidad (positiva dentro)
                    float res = Math.Min(fo, w0 - fo);  // pared
                    if (infill != InfillKind.Ninguno || drains.Count > 0)
                    {
                        int i = (int)(idx % nx); long rest = idx / nx; int j = (int)(rest % ny); int k = (int)(rest / ny);
                        var p = org + new Vector3(i * step, j * step, k * step);
                        if (infill != InfillKind.Ninguno)
                        {
                            float pat = PatternField(infill, p, cs, st);
                            float inf = Math.Min(fo - w0 + overlap, pat);
                            if (inf > res) res = inf;
                        }
                        foreach (var P0 in drains)
                        {
                            var rel = p - P0;
                            float t = -Vector3.Dot(rel, D);               // hacia arriba (hacia adentro del modelo)
                            var radial = rel + D * t;                     // componente perpendicular al eje
                            float cv = Math.Min(rad - radial.Length(), Math.Min(t + 1f, up - t));
                            if (-cv < res) res = -cv;
                        }
                    }
                    f[idx] = res;
                }
            });
            return RepairNonManifold(Extract(f, g));
        }

        static float Near(float x, float c)
        {
            float r = x % c; if (r < 0) r += c;
            return Math.Min(r, c - r);
        }

        /// <summary>Campo del relleno: positivo dentro de las paredes / barras del patrón.</summary>
        static float PatternField(InfillKind kind, Vector3 p, float cell, float strut)
        {
            float half = strut * 0.5f;
            switch (kind)
            {
                case InfillKind.Reticula:
                {
                    float dx = Near(p.X, cell), dy = Near(p.Y, cell), dz = Near(p.Z, cell);
                    float d = Math.Min(Math.Min((float)Math.Sqrt(dx * dx + dy * dy), (float)Math.Sqrt(dy * dy + dz * dz)), (float)Math.Sqrt(dx * dx + dz * dz));
                    return half - d;
                }
                case InfillKind.Triangulos:
                {
                    float sp = cell * 0.8660254f;   // separación entre líneas paralelas
                    float d0 = Near(p.Y, sp);
                    float d1 = Near(0.8660254f * p.X + 0.5f * p.Y, sp);
                    float d2 = Near(-0.8660254f * p.X + 0.5f * p.Y, sp);
                    return half - Math.Min(d0, Math.Min(d1, d2));
                }
                default:   // panal
                {
                    float W = cell;                      // distancia entre paredes paralelas del hexágono
                    float R = W / 1.7320508f;            // radio circunscrito
                    float rowH = 3f * R;
                    // dos retículas rectangulares de centros (hexágonos con punta arriba)
                    float ax = (float)Math.Round(p.X / W) * W, ay = (float)Math.Round(p.Y / rowH) * rowH;
                    float bx = (float)Math.Round((p.X - W / 2) / W) * W + W / 2, by = (float)Math.Round((p.Y - 1.5f * R) / rowH) * rowH + 1.5f * R;
                    float da = (p.X - ax) * (p.X - ax) + (p.Y - ay) * (p.Y - ay);
                    float db = (p.X - bx) * (p.X - bx) + (p.Y - by) * (p.Y - by);
                    float qx = da <= db ? p.X - ax : p.X - bx, qy = da <= db ? p.Y - ay : p.Y - by;
                    float m0 = Math.Abs(qx);
                    float m1 = Math.Abs(0.5f * qx + 0.8660254f * qy);
                    float m2 = Math.Abs(-0.5f * qx + 0.8660254f * qy);
                    float edgeDist = W * 0.5f - Math.Max(m0, Math.Max(m1, m2));
                    return half - edgeDist;
                }
            }
        }
    }
}
