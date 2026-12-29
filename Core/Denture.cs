using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Diente de prótesis. Coordenadas del modelo: X mesial, Y vestibular, Z oclusal, origen en el cuello.</summary>
    public sealed class DentureTooth
    {
        public int Fdi;
        public double Width;
        public float Dx, Dy, Dz, Rot;      // ajuste manual (mm y grados)
        public Vector3 Pos, X, Y, Z;
        public TriMesh Model;

        public TriMesh Posed()
        {
            var turn = Quaternion.CreateFromAxisAngle(Z, Rot * (float)(Math.PI / 180));
            var origin = Pos + X * Dx + Y * Dy + Z * Dz;
            var r = new TriMesh();
            r.V.AddRange(Model.V.Select(v => origin + Vector3.Transform(X * v.X + Y * v.Y + Z * v.Z, turn)));
            r.T.AddRange(Model.T);
            if (Vector3.Dot(Vector3.Cross(X, Y), Z) < 0)
                for (int i = 0; i + 2 < r.T.Count; i += 3) { int k = r.T[i + 1]; r.T[i + 1] = r.T[i + 2]; r.T[i + 2] = k; }
            return r;
        }
    }

    public static class Denture
    {
        static readonly double[] Upper = { 8.5, 6.5, 7.6, 7, 6.8, 10, 9 }, Lower = { 5.3, 5.9, 6.9, 7, 7.2, 11, 10.5 };

        /// <summary>Forma genérica: tronco redondeado; más fina en el borde en los anteriores.</summary>
        public static TriMesh Generic(int fdi, double width)
        {
            int n = fdi % 10;
            float w = (float)width / 2, h = n <= 3 ? 9.5f : 7f, depth = n <= 2 ? 3f : n <= 5 ? 4f : 5f;
            const int S = 16;
            float[] zs = { 0, h * 0.35f, h * 0.75f, h }, sx = { 0.7f, 0.97f, 1f, 0.88f }, sy = { 0.75f, 1f, n <= 3 ? 0.6f : 0.95f, n <= 3 ? 0.2f : 0.8f };
            var m = new TriMesh();
            for (int k = 0; k < 4; k++)
                for (int i = 0; i < S; i++)
                {
                    double a = 2 * Math.PI * i / S, c = Math.Cos(a), s = Math.Sin(a);
                    m.V.Add(new Vector3((float)(Math.Sign(c) * Math.Sqrt(Math.Abs(c))) * w * sx[k], (float)(Math.Sign(s) * Math.Sqrt(Math.Abs(s))) * depth * sy[k], zs[k]));
                }
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < S; i++)
                {
                    int a = k * S + i, b = k * S + (i + 1) % S;
                    m.T.AddRange(new[] { a, b, b + S, a, b + S, a + S });
                }
            for (int i = 1; i < S - 1; i++) m.T.AddRange(new[] { 0, i + 1, i, 3 * S, 3 * S + i, 3 * S + i + 1 });
            return m;
        }

        static List<Vector3> Spline(IList<Vector3> p)
        {
            var r = new List<Vector3>();
            for (int i = 0; i < p.Count - 1; i++)
            {
                Vector3 a = p[Math.Max(0, i - 1)], b = p[i], c = p[i + 1], d = p[Math.Min(p.Count - 1, i + 2)];
                for (int s = 0; s < 40; s++)
                {
                    float t = s / 40f;
                    r.Add(0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t));
                }
            }
            r.Add(p[p.Count - 1]);
            return r;
        }

        /// <summary>
        /// Enfilado de 14 dientes sobre la curva (puntos de derecha a izquierda del paciente). La línea media es la mitad de la curva.
        /// up apunta del reborde hacia la cara oclusal; spee en mm (en el molar), wilson en grados.
        /// </summary>
        public static List<DentureTooth> Setup(IList<Vector3> arch, Vector3 planePoint, Vector3 up, bool upper, double scale, double spee, double wilson)
        {
            up = Vector3.Normalize(up);
            var line = Spline(arch.Select(p => p - up * Vector3.Dot(p - planePoint, up)).ToList());
            var len = new float[line.Count];
            for (int i = 1; i < line.Count; i++) len[i] = len[i - 1] + Vector3.Distance(line[i - 1], line[i]);
            float mid = len[line.Count - 1] / 2;
            var center = line.Aggregate(Vector3.Zero, (s, p) => s + p) / line.Count;
            var widths = upper ? Upper : Lower;
            float half = (float)(widths.Sum() * scale);
            var result = new List<DentureTooth>();
            for (int side = 0; side < 2; side++)
            {
                float used = 0;
                for (int n = 1; n <= 7; n++)
                {
                    float w = (float)(widths[n - 1] * scale), s = used + w / 2;
                    used += w;
                    float at = side == 0 ? mid - s : mid + s;
                    if (at < 0 || at > len[line.Count - 1]) continue;      // la curva es corta: no entra
                    int j = 1;
                    while (j < line.Count - 1 && len[j] < at) j++;
                    var tangent = Vector3.Normalize(line[j] - line[j - 1]);
                    var y = Vector3.Normalize(Vector3.Cross(tangent, up));
                    if (Vector3.Dot(y, line[j] - center) < 0) y = -y;
                    var x = side == 0 ? tangent : -tangent;
                    var z = up;
                    if (n >= 4) z = Vector3.Normalize(up + y * (float)((upper ? 1 : -1) * Math.Tan(wilson * Math.PI / 180)));
                    y = Vector3.Normalize(y - z * Vector3.Dot(y, z));
                    float curve = (float)(spee * Math.Pow(s / half, 2)) * (upper ? -1 : 1);
                    var model = Generic(n, w);
                    float height = model.V.Max(v => v.Z);
                    result.Add(new DentureTooth { Fdi = (upper ? (side == 0 ? 1 : 2) : (side == 0 ? 4 : 3)) * 10 + n, Width = w, X = x, Y = y, Z = z,
                        Pos = line[j] + up * (curve - height), Model = model });
                }
            }
            return result;
        }

        static bool Inside(float x, float y, IList<Vector2> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].Y > y) != (poly[j].Y > y) && x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) inside = !inside;
            return inside;
        }

        /// <summary>Base: parte del reborde dentro del límite periférico, engrosada hacia up y cerrada.</summary>
        public static TriMesh Base(TriMesh ridge, IList<Vector3> border, Vector3 up, double thickness)
        {
            up = Vector3.Normalize(up);
            var u = Vector3.Normalize(Vector3.Cross(up, Math.Abs(up.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY));
            var v = Vector3.Cross(up, u);
            var poly = border.Select(p => new Vector2(Vector3.Dot(p, u), Vector3.Dot(p, v))).ToList();
            var map = new Dictionary<int, int>(); var pts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i + 2 < ridge.T.Count; i += 3)
            {
                var c = (ridge.V[ridge.T[i]] + ridge.V[ridge.T[i + 1]] + ridge.V[ridge.T[i + 2]]) / 3;
                if (!Inside(Vector3.Dot(c, u), Vector3.Dot(c, v), poly)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int old = ridge.T[i + k], id;
                    if (!map.TryGetValue(old, out id)) { id = map[old] = pts.Count; pts.Add(ridge.V[old]); }
                    tris.Add(id);
                }
            }
            if (tris.Count == 0) throw new InvalidOperationException("El límite no encierra parte del reborde.");
            var normals = new Vector3[pts.Count];
            for (int i = 0; i < tris.Count; i += 3)
            {
                var n = Vector3.Cross(pts[tris[i + 1]] - pts[tris[i]], pts[tris[i + 2]] - pts[tris[i]]);
                for (int k = 0; k < 3; k++) normals[tris[i + k]] += n;
            }
            if (Vector3.Dot(normals.Aggregate(Vector3.Zero, (s, n) => s + n), up) < 0) throw new InvalidOperationException("Las normales del reborde apuntan al revés del plano oclusal; repará la malla o revisá los puntos.");
            int count = pts.Count;
            var m = new TriMesh();
            m.V.AddRange(pts);
            for (int i = 0; i < count; i++) m.V.Add(pts[i] + Vector3.Normalize(normals[i] + up * 1e-3f) * (float)thickness);
            var edges = new HashSet<long>();
            for (int i = 0; i < tris.Count; i += 3)
                for (int k = 0; k < 3; k++) edges.Add((long)tris[i + k] * count + tris[i + (k + 1) % 3]);
            for (int i = 0; i < tris.Count; i += 3)
            {
                m.T.AddRange(new[] { tris[i], tris[i + 2], tris[i + 1], count + tris[i], count + tris[i + 1], count + tris[i + 2] });
                for (int k = 0; k < 3; k++)
                {
                    int a = tris[i + k], b = tris[i + (k + 1) % 3];
                    if (!edges.Contains((long)b * count + a)) m.T.AddRange(new[] { a, b, count + b, a, count + b, count + a });
                }
            }
            return m;
        }

        /// <summary>Une base, cera (columnas del reborde al cuello) y dientes. Con dos piezas, la base lleva los alveolos.</summary>
        public static void Build(TriMesh denBase, IList<DentureTooth> teeth, bool monolithic, out TriMesh basePart, out TriMesh teethPart, double voxel = 0.3)
        {
            var posed = teeth.Select(t => t.Posed()).ToList();
            var add = new List<TriMesh> { denBase };
            var up = Vector3.Normalize(teeth.Aggregate(Vector3.Zero, (s, t) => s + t.Z));
            foreach (var t in teeth)
            {
                var neck = t.Pos + t.X * t.Dx + t.Y * t.Dy + t.Z * t.Dz;
                float drop = denBase.V.Where(p => (p - neck - up * Vector3.Dot(p - neck, up)).Length() < 3f).Select(p => Vector3.Dot(neck - p, up)).Where(d => d > 0).DefaultIfEmpty(0).Min();
                float w = (float)t.Width * 0.5f;
                var wax = Ibt.Box(new Vector3(-w, -2.5f, -drop - 0.5f), new Vector3(w, 2.5f, 2f));
                add.Add(new DentureTooth { Pos = neck, X = t.X, Y = t.Y, Z = t.Z, Model = wax }.Posed());
            }
            if (monolithic)
            {
                add.AddRange(posed);
                basePart = MeshOps.BooleanMany(add, new List<TriMesh>(), voxel);
                teethPart = null;
            }
            else
            {
                basePart = MeshOps.BooleanMany(add, posed, voxel);
                teethPart = MeshOps.Merge(posed);
            }
        }
    }
}
