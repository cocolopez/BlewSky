using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    public sealed class NamedMesh { public string Name = ""; public TriMesh Mesh; }

    /// <summary>Figuras básicas cerradas (con normales hacia afuera).</summary>
    public static class MeshPrims
    {
        /// <summary>Esfera cerrada con normales hacia afuera (nu meridianos × nv paralelos).</summary>
        public static TriMesh Sphere(Vector3 c, float r, int nu = 32, int nv = 16)
        {
            var m = new TriMesh();
            m.V.Add(c + new Vector3(0, 0, r));
            for (int j = 1; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    double th = Math.PI * j / nv, ph = 2 * Math.PI * i / nu;
                    m.V.Add(c + new Vector3((float)(r * Math.Sin(th) * Math.Cos(ph)), (float)(r * Math.Sin(th) * Math.Sin(ph)), (float)(r * Math.Cos(th))));
                }
            m.V.Add(c - new Vector3(0, 0, r)); int south = m.V.Count - 1;
            Func<int, int, int> idx = (j, i) => 1 + (j - 1) * nu + (i % nu);
            for (int i = 0; i < nu; i++) m.T.AddRange(new[] { 0, idx(1, i), idx(1, i + 1) });
            for (int j = 1; j < nv - 1; j++)
                for (int i = 0; i < nu; i++)
                {
                    int a = idx(j, i), b = idx(j, i + 1), cc = idx(j + 1, i + 1), d = idx(j + 1, i);
                    m.T.AddRange(new[] { a, d, cc, a, cc, b });
                }
            for (int i = 0; i < nu; i++) m.T.AddRange(new[] { south, idx(nv - 1, i + 1), idx(nv - 1, i) });
            return m;
        }

        public static TriMesh Cylinder(Vector3 a, Vector3 b, float r, int seg = 40)
        {
            var d = b - a;
            if (d.Length() < 1e-6f) d = Vector3.UnitZ; else d = Vector3.Normalize(d);
            var u = Vector3.Normalize(Vector3.Cross(d, Math.Abs(d.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY));
            var v = Vector3.Cross(d, u);
            var m = new TriMesh();
            for (int i = 0; i < seg; i++)
            {
                double t = 2 * Math.PI * i / seg;
                var off = u * (float)(r * Math.Cos(t)) + v * (float)(r * Math.Sin(t));
                m.V.Add(a + off);
            }
            for (int i = 0; i < seg; i++)
            {
                double t = 2 * Math.PI * i / seg;
                var off = u * (float)(r * Math.Cos(t)) + v * (float)(r * Math.Sin(t));
                m.V.Add(b + off);
            }
            int ca = m.V.Count; m.V.Add(a);
            int cb = m.V.Count; m.V.Add(b);
            for (int i = 0; i < seg; i++)
            {
                int j = (i + 1) % seg;
                m.T.Add(i); m.T.Add(j); m.T.Add(seg + j);
                m.T.Add(i); m.T.Add(seg + j); m.T.Add(seg + i);
                m.T.Add(ca); m.T.Add(j); m.T.Add(i);
                m.T.Add(cb); m.T.Add(seg + i); m.T.Add(seg + j);
            }
            return m;
        }
    }

    public static partial class MeshOps
    {
        /// <summary>
        /// Une varias mallas cerradas ('add') y resta otras ('sub') en un solo paso por vóxeles.
        /// Pierde detalle más fino que el vóxel; las mallas deben ser cerradas.
        /// </summary>
        public static TriMesh BooleanMany(IList<TriMesh> add, IList<TriMesh> sub, double voxelMm = 0.2, long maxVoxels = 30000000, int blurPasses = 0)
        {
            var parts = add.Where(m => m != null && m.V.Count > 0).ToList();
            if (parts.Count == 0) return new TriMesh();
            Vector3 mn = new Vector3(float.MaxValue), mx = new Vector3(float.MinValue);
            foreach (var m in parts) { Vector3 a, b; Bounds(m, out a, out b); mn = Vector3.Min(mn, a); mx = Vector3.Max(mx, b); }
            var g = MakeGrid(mn, mx, voxelMm, 4 * voxelMm, maxVoxels);
            float[] f = null;
            foreach (var m in parts)
            {
                var sd = SignedDistance(m, g);
                if (f == null) { f = sd; Parallel.For(0, f.Length, i => { f[i] = -f[i]; }); }
                else { var ff = f; Parallel.For(0, ff.Length, i => { float v = -sd[i]; if (v > ff[i]) ff[i] = v; }); }
            }
            if (sub != null)
                foreach (var m in sub)
                {
                    if (m == null || m.V.Count == 0) continue;
                    var sd = SignedDistance(m, g);
                    var ff = f; Parallel.For(0, ff.Length, i => { if (sd[i] < ff[i]) ff[i] = sd[i]; });
                }
            if (blurPasses > 0) BlurField(f, g.NX, g.NY, g.NZ, blurPasses);
            return Extract(f, g);
        }

        /// <summary>Suaviza el campo con un filtro [1 2 1]/4 por eje: elimina las configuraciones ambiguas de un solo vóxel (aristas no-manifold) a cambio de redondear detalles menores que el vóxel.</summary>
        static void BlurField(float[] f, int nx, int ny, int nz, int passes)
        {
            var t = new float[f.Length];
            for (int ps = 0; ps < passes; ps++)
                for (int axis = 0; axis < 3; axis++)
                {
                    long stride = axis == 0 ? 1 : (axis == 1 ? nx : (long)nx * ny);
                    int n = axis == 0 ? nx : (axis == 1 ? ny : nz);
                    Parallel.For(0, nz, k =>
                    {
                        for (int j = 0; j < ny; j++)
                            for (int i = 0; i < nx; i++)
                            {
                                long p = i + (long)nx * (j + (long)ny * k);
                                int c = axis == 0 ? i : (axis == 1 ? j : k);
                                float a = c > 0 ? f[p - stride] : f[p], b = f[p], d = c < n - 1 ? f[p + stride] : f[p];
                                t[p] = 0.25f * a + 0.5f * b + 0.25f * d;
                            }
                    });
                    Array.Copy(t, f, f.Length);
                }
        }
    }

    public sealed class StackImplant
    {
        public Vector3 Head, Dir;              // Dir: de la plataforma hacia el ápice (unitaria)
        public double SleeveInnerR, SleeveOuterR;
        /// <summary>Altura del borde superior del manguito de la base sobre la plataforma (mm).</summary>
        public double SleeveTopAbove;
    }

    public sealed class StackParams
    {
        /// <summary>Diámetro del orificio guía de cada nivel (mm): del más fino (fresa piloto) al más ancho.</summary>
        public double[] LevelBoreDia = new[] { 2.1, 3.0, 4.2 };
        public double LevelHeight = 6.0;
        public double TowerWall = 1.6;
        public double BarDia = 3.0;
        public int PinsPerTower = 2;
        public double PinDia = 1.8, PinHeight = 2.5, PinClearance = 0.15, CollarHeight = 1.0;
        public double VoxelMm = 0.15;
    }

    /// <summary>
    /// Guía apilable: una base (la guía normal, con un collar y pines sobre cada manguito) y N niveles que se encastran uno sobre otro con pines de
    /// ubicación asimétricos (solo entran de una manera). Cada nivel tiene el orificio guía de una fresa; los niveles se unen entre implantes con un puente.
    /// </summary>
    public static class StackedGuide
    {
        public static List<NamedMesh> Build(IList<StackImplant> imps, StackParams p, TriMesh baseGuide, out List<string> warnings)
        {
            warnings = new List<string>();
            var parts = new List<NamedMesh>();
            if (imps == null || imps.Count == 0) throw new ArgumentException("No hay implantes.");
            if (p.LevelBoreDia == null || p.LevelBoreDia.Length == 0) throw new ArgumentException("Faltan los diámetros de los niveles.");
            int L = p.LevelBoreDia.Length;
            double maxBore = p.LevelBoreDia.Max();
            double innerMax = Math.Max(imps.Max(i => i.SleeveInnerR), maxBore / 2);
            double Rt = Math.Max(imps.Max(i => i.SleeveOuterR), maxBore / 2 + p.TowerWall);
            Rt = Math.Max(Rt, innerMax + p.PinDia + 0.8);        // lugar para los pines
            double rp = (innerMax + Rt) / 2;                      // radio al que van los pines
            if (p.LevelBoreDia.Min() < 1.0) warnings.Add("Hay un orificio de menos de 1 mm: puede no imprimirse bien.");
            for (int a = 0; a < imps.Count; a++)
                for (int b = a + 1; b < imps.Count; b++)
                {
                    double dd = Vector3.Distance(imps[a].Head, imps[b].Head);
                    if (dd < 2 * Rt + 0.5) warnings.Add("Los implantes " + (a + 1) + " y " + (b + 1) + " están a " + dd.ToString("0.0") + " mm: sus torres (Ø " + (2 * Rt).ToString("0.0") + " mm) se superponen.");
                }

            Func<StackImplant, Vector3> up = i => -Vector3.Normalize(i.Dir);
            Func<StackImplant, double, Vector3> at = (i, h) => i.Head + up(i) * (float)h;
            double[] pinAng = new double[Math.Max(1, p.PinsPerTower)];
            for (int k = 0; k < pinAng.Length; k++) pinAng[k] = (k == 0 ? 0 : 135.0 + (k - 1) * 90.0) * Math.PI / 180.0;   // no opuestos: entra de una sola manera
            Func<StackImplant, double, Vector3[]> pinCenters = (i, h) =>
            {
                var d = up(i);
                var u = Vector3.Normalize(Vector3.Cross(d, Math.Abs(d.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY));
                var v = Vector3.Cross(d, u);
                return pinAng.Select(t => at(i, h) + (u * (float)Math.Cos(t) + v * (float)Math.Sin(t)) * (float)rp).ToArray();
            };
            float seg = 36;

            // ---- collares y pines sobre la base ----
            {
                var add = new List<TriMesh>(); var sub = new List<TriMesh>();
                foreach (var im in imps)
                {
                    double top = im.SleeveTopAbove;
                    add.Add(MeshPrims.Cylinder(at(im, top - p.CollarHeight), at(im, top), (float)Rt, (int)seg));
                    sub.Add(MeshPrims.Cylinder(at(im, top - p.CollarHeight - 0.5), at(im, top + 0.5), (float)im.SleeveInnerR, (int)seg));
                    foreach (var c in pinCenters(im, top)) add.Add(MeshPrims.Cylinder(c - up(im) * 0.3f, c + up(im) * (float)p.PinHeight, (float)(p.PinDia / 2), 24));
                }
                var collars = MeshOps.BooleanMany(add, sub, p.VoxelMm);
                parts.Add(new NamedMesh
                {
                    Name = baseGuide != null ? "Base con collares y pines" : "Collares y pines de la base",
                    Mesh = baseGuide != null ? MeshOps.Merge(baseGuide, collars) : collars
                });
            }

            // ---- niveles ----
            // el orden de las torres a lo largo del arco: vecino más cercano partiendo del primero
            var order = new List<int>(); var left = Enumerable.Range(0, imps.Count).ToList();
            int cur = left.OrderBy(i => imps[i].Head.X).First(); order.Add(cur); left.Remove(cur);
            while (left.Count > 0) { int prev = cur; cur = left.OrderBy(i => Vector3.Distance(imps[i].Head, imps[prev].Head)).First(); order.Add(cur); left.Remove(cur); }

            for (int lv = 0; lv < L; lv++)
            {
                var add = new List<TriMesh>(); var sub = new List<TriMesh>();
                foreach (var im in imps)
                {
                    double hb = im.SleeveTopAbove + lv * p.LevelHeight, ht = hb + p.LevelHeight;
                    add.Add(MeshPrims.Cylinder(at(im, hb), at(im, ht), (float)Rt, (int)seg));
                    sub.Add(MeshPrims.Cylinder(at(im, hb - 0.5), at(im, ht + 0.5), (float)(p.LevelBoreDia[lv] / 2), (int)seg));
                    foreach (var c in pinCenters(im, hb))   // encastres para los pines del nivel de abajo
                        sub.Add(MeshPrims.Cylinder(c - up(im) * 0.05f, c + up(im) * (float)(p.PinHeight + 0.3), (float)(p.PinDia / 2 + p.PinClearance), 24));
                    if (lv < L - 1)
                        foreach (var c in pinCenters(im, ht))
                            add.Add(MeshPrims.Cylinder(c - up(im) * 0.3f, c + up(im) * (float)p.PinHeight, (float)(p.PinDia / 2), 24));
                }
                for (int k = 0; k + 1 < order.Count; k++)
                {
                    var a = imps[order[k]]; var b = imps[order[k + 1]];
                    double hm = a.SleeveTopAbove + lv * p.LevelHeight + p.LevelHeight / 2;
                    double hm2 = b.SleeveTopAbove + lv * p.LevelHeight + p.LevelHeight / 2;
                    add.Add(MeshPrims.Cylinder(at(a, hm), at(b, hm2), (float)(p.BarDia / 2), 24));
                }
                parts.Add(new NamedMesh { Name = "Nivel " + (lv + 1) + " (orificio Ø " + p.LevelBoreDia[lv].ToString("0.0#") + ")", Mesh = MeshOps.BooleanMany(add, sub, p.VoxelMm) });
            }
            return parts;
        }
    }
}
