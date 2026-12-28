using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    /// <summary>Barridos: una sección que recorre una trayectoria (para la línea de recorte y el alambre del retenedor).</summary>
    public static class Sweep
    {
        static List<Vector3> Tangents(IList<Vector3> p, bool closed)
        {
            var t = new List<Vector3>(); int n = p.Count;
            for (int i = 0; i < n; i++)
            {
                var a = closed ? p[(i + n - 1) % n] : p[Math.Max(0, i - 1)]; var b = closed ? p[(i + 1) % n] : p[Math.Min(n - 1, i + 1)];
                var d = b - a; t.Add(d.Length() < 1e-9f ? Vector3.UnitX : Vector3.Normalize(d));
            }
            return t;
        }

        /// <summary>Sección poligonal (lado, arriba) a lo largo de la trayectoria. 'upHint' orienta la sección.</summary>
        public static TriMesh Section(IList<Vector3> pts, bool closed, IList<Vector2> section, Vector3 upHint)
        {
            int n = pts.Count, k = section.Count;
            var m = new TriMesh(); if (n < 2) return m;
            var tan = Tangents(pts, closed);
            for (int i = 0; i < n; i++)
            {
                var up = upHint - tan[i] * Vector3.Dot(upHint, tan[i]);
                if (up.Length() < 1e-4f) up = Vector3.Cross(tan[i], Vector3.UnitX);
                up = Vector3.Normalize(up); var side = Vector3.Normalize(Vector3.Cross(up, tan[i]));
                foreach (var s in section) m.V.Add(pts[i] + side * s.X + up * s.Y);
            }
            int segs = closed ? n : n - 1;
            for (int i = 0; i < segs; i++)
            {
                int j = (i + 1) % n;
                for (int q = 0; q < k; q++)
                {
                    int q2 = (q + 1) % k;
                    m.T.AddRange(new[] { i * k + q, j * k + q, j * k + q2, i * k + q, j * k + q2, i * k + q2 });
                }
            }
            if (!closed)
            {
                for (int q = 1; q + 1 < k; q++) { m.T.AddRange(new[] { 0, q + 1, q }); m.T.AddRange(new[] { (n - 1) * k, (n - 1) * k + q, (n - 1) * k + q + 1 }); }
            }
            int fl; return MeshOps.OrientConsistently(m, out fl);
        }

        public static TriMesh Ribbon(IList<Vector3> pts, bool closed, double width, double height, Vector3 upHint)
        {
            float w = (float)width / 2, h = (float)height / 2;
            return Section(pts, closed, new[] { new Vector2(-w, -h), new Vector2(w, -h), new Vector2(w, h), new Vector2(-w, h) }, upHint);
        }

        public static TriMesh Tube(IList<Vector3> pts, bool closed, double radius, Vector3 upHint, int seg = 12)
        {
            var sec = new List<Vector2>();
            for (int i = 0; i < seg; i++) { double a = 2 * Math.PI * i / seg; sec.Add(new Vector2((float)(radius * Math.Cos(a)), (float)(radius * Math.Sin(a)))); }
            return Section(pts, closed, sec, upHint);
        }

        /// <summary>Suaviza una poligonal con promedios móviles (conserva los extremos si no es cerrada).</summary>
        public static List<Vector3> Smooth(IList<Vector3> p, bool closed, int window, int passes = 1)
        {
            var cur = p.ToList(); int n = cur.Count;
            for (int ps = 0; ps < passes; ps++)
            {
                var nx = new List<Vector3>();
                for (int i = 0; i < n; i++)
                {
                    if (!closed && (i < window || i >= n - window)) { nx.Add(cur[i]); continue; }
                    var s = Vector3.Zero; int c = 0;
                    for (int d = -window; d <= window; d++) { int j = closed ? ((i + d) % n + n) % n : i + d; if (j < 0 || j >= n) continue; s += cur[j]; c++; }
                    nx.Add(s / c);
                }
                cur = nx;
            }
            return cur;
        }
    }

    /// <summary>Texto en relieve a partir de una tipografía de puntos de 5×7 (mayúsculas, números y signos comunes; los acentos se pasan a la letra común).</summary>
    public static class LabelMaker
    {
        static readonly Dictionary<char, string[]> Font = new Dictionary<char, string[]>
        {
            { '0', new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." } }, { '1', new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." } },
            { '2', new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" } }, { '3', new[] { ".###.", "#...#", "....#", "..##.", "....#", "#...#", ".###." } },
            { '4', new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." } }, { '5', new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." } },
            { '6', new[] { "..##.", ".#...", "#....", "####.", "#...#", "#...#", ".###." } }, { '7', new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." } },
            { '8', new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." } }, { '9', new[] { ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.." } },
            { 'A', new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" } }, { 'B', new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." } },
            { 'C', new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." } }, { 'D', new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." } },
            { 'E', new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" } }, { 'F', new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." } },
            { 'G', new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" } }, { 'H', new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" } },
            { 'I', new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." } }, { 'J', new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." } },
            { 'K', new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" } }, { 'L', new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" } },
            { 'M', new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" } }, { 'N', new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" } },
            { 'O', new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." } }, { 'P', new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." } },
            { 'Q', new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" } }, { 'R', new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" } },
            { 'S', new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." } }, { 'T', new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." } },
            { 'U', new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." } }, { 'V', new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." } },
            { 'W', new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#" } }, { 'X', new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" } },
            { 'Y', new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." } }, { 'Z', new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" } },
            { '-', new[] { ".....", ".....", ".....", "#####", ".....", ".....", "....." } }, { '_', new[] { ".....", ".....", ".....", ".....", ".....", ".....", "#####" } },
            { '.', new[] { ".....", ".....", ".....", ".....", ".....", ".##..", ".##.." } }, { ':', new[] { ".....", ".##..", ".##..", ".....", ".##..", ".##..", "....." } },
            { '/', new[] { "....#", "....#", "...#.", "..#..", ".#...", "#....", "#...." } }, { '#', new[] { ".#.#.", ".#.#.", "#####", ".#.#.", "#####", ".#.#.", ".#.#." } },
            { ' ', new[] { ".....", ".....", ".....", ".....", ".....", ".....", "....." } }
        };

        public static string Normalize(string text)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c0 in (text ?? "").ToUpperInvariant())
            {
                char c = c0;
                switch (c0) { case 'Á': case 'À': case 'Ä': c = 'A'; break; case 'É': case 'È': case 'Ë': c = 'E'; break; case 'Í': case 'Ì': case 'Ï': c = 'I'; break; case 'Ó': case 'Ò': case 'Ö': c = 'O'; break; case 'Ú': case 'Ù': case 'Ü': c = 'U'; break; case 'Ñ': c = 'N'; break; }
                sb.Append(Font.ContainsKey(c) ? c : ' ');
            }
            return sb.ToString();
        }

        /// <summary>Ancho (mm) del texto para un tamaño de punto dado.</summary>
        public static double Width(string text, double pixelMm) { return Math.Max(0, Normalize(text).Length * 6 - 1) * pixelMm; }

        /// <summary>Texto en el plano XY (x derecha, y arriba), con z entre 0 y heightMm. El origen es la esquina inferior izquierda.</summary>
        public static TriMesh Make(string text, double pixelMm, double heightMm)
        {
            string t = Normalize(text).TrimEnd();
            if (t.Length == 0) return new TriMesh();
            const int sub = 3;
            int cols = (t.Length * 6 - 1) * sub + 2, rows = 7 * sub + 2;
            var mask = new bool[cols * rows];
            for (int ci = 0; ci < t.Length; ci++)
            {
                var g = Font[t[ci]];
                for (int r = 0; r < 7; r++) for (int c = 0; c < 5; c++)
                    if (g[r][c] == '#')
                        for (int dy = 0; dy < sub; dy++) for (int dx = 0; dx < sub; dx++)
                        {
                            int x = 1 + (ci * 6 + c) * sub + dx, y = 1 + (6 - r) * sub + dy;   // la fila 0 del glifo es la de arriba
                            mask[x + cols * y] = true;
                        }
            }
            // se engrosa 1 celda para que los trazos en diagonal queden unidos
            mask = MeshOps.DilateMaskPublic(mask, cols, rows, 1);
            float cell = (float)(pixelMm / sub);
            var hm = new HeightMap { NU = cols, NV = rows, U0 = 0, V0 = 0, Cell = cell, U = Vector3.UnitX, V = Vector3.UnitY, W = Vector3.UnitZ, H = new float[cols * rows], Has = mask };
            for (int i = 0; i < hm.H.Length; i++) hm.H[i] = (float)heightMm;
            return MeshOps.TerrainSolidPublic(hm, mask, 0f);
        }

        /// <summary>Texto colocado en el espacio: lo lee alguien que mira hacia 'normal' desde afuera, con 'up' hacia arriba de la página. 'embed' lo hunde en la superficie.</summary>
        public static TriMesh Place(string text, double pixelMm, double heightMm, Vector3 origin, Vector3 up, Vector3 normal, double embed)
        {
            var flat = Make(text, pixelMm, heightMm + embed);
            if (flat.T.Count == 0) return flat;
            normal = Vector3.Normalize(normal);
            var upv = Vector3.Normalize(up - normal * Vector3.Dot(up, normal));
            var right = Vector3.Normalize(Vector3.Cross(upv, normal));
            var res = new TriMesh();
            double w = Width(text, pixelMm), h = 7 * pixelMm;
            foreach (var v in flat.V) res.V.Add(origin + right * (float)(v.X - w / 2) + upv * (float)(v.Y - h / 2) + normal * (float)(v.Z - embed));
            res.T.AddRange(flat.T);
            int fl; return MeshOps.OrientConsistently(res, out fl);
        }
    }

    public static partial class MeshOps
    {
        public static bool[] DilateMaskPublic(bool[] m, int nu, int nv, int r) { return DilateMask(m, nu, nv, r); }
        public static TriMesh TerrainSolidPublic(HeightMap hm, bool[] mask, float wFar) { return TerrainSolid(hm, mask, wFar); }
    }

    /// <summary>Deformación simple de la encía: cada punto sigue el movimiento de los dientes cercanos (peso gaussiano según la distancia a su margen).</summary>
    public static class GumDeformer
    {
        public static TriMesh Deform(TriMesh gum, IList<SetupTooth> teeth, IDictionary<int, ToothMove> poses, double sigma = 3.0)
        {
            var moving = teeth.Where(t => t.Margin.Length > 0 && poses.ContainsKey(t.Fdi) && !poses[t.Fdi].IsZero).ToList();
            var res = new TriMesh(); res.T.AddRange(gum.T);
            if (moving.Count == 0) { res.V.AddRange(gum.V); return res; }
            var mats = moving.Select(t => ToothMotion.Matrix(t.Frame, poses[t.Fdi])).ToList();
            var disp = moving.Select((t, k) => t.Margin.Select(q => Vector3.Transform(q, mats[k]) - q).ToArray()).ToList();
            var outV = new Vector3[gum.V.Count];
            float inv2 = (float)(1.0 / (sigma * sigma)), cutoff = (float)(9 * sigma * sigma);
            Parallel.For(0, gum.V.Count, vi =>
            {
                var v = gum.V[vi]; var acc = Vector3.Zero; float wsum = 0;
                for (int k = 0; k < moving.Count; k++)
                {
                    var mg = moving[k].Margin; float best = float.MaxValue; int bi = -1;
                    for (int q = 0; q < mg.Length; q++) { float d2 = Vector3.DistanceSquared(v, mg[q]); if (d2 < best) { best = d2; bi = q; } }
                    if (bi < 0 || best > cutoff) continue;
                    float w = (float)Math.Exp(-best * inv2);
                    acc += disp[k][bi] * w; wsum += w;
                }
                outV[vi] = wsum <= 1e-6f ? v : v + acc / Math.Max(1f, wsum);
            });
            res.V.AddRange(outV);
            return res;
        }
    }
}
