using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public static class CatalogCsv
    {
        /// <summary>
        /// Columnas separadas por ";": marca; modelo; diámetros; largos; cónico (si/no); fuente del fabricante.
        /// Diámetros y largos separados por espacios. La fuente es obligatoria.
        /// </summary>
        public static List<ImplantModel> Parse(IEnumerable<string> lines, List<string> errors)
        {
            var result = new List<ImplantModel>(); int n = 0;
            foreach (var line in lines)
            {
                n++;
                var c = line.Split(';').Select(s => s.Trim()).ToArray();
                if (line.Trim().Length == 0 || line.StartsWith("#") || c[0].Equals("marca", StringComparison.OrdinalIgnoreCase)) continue;
                double[] dia = c.Length > 2 ? Numbers(c[2], 1.5, 10) : null, len = c.Length > 3 ? Numbers(c[3], 3, 60) : null;
                if (c.Length < 6 || c[0].Length == 0 || c[1].Length == 0 || c[5].Length == 0 || dia == null || len == null)
                { errors.Add("Línea " + n + ": faltan datos, la fuente o hay medidas fuera de rango."); continue; }
                result.Add(new ImplantModel { Brand = c[0], Name = c[1], Diameters = dia, Lengths = len,
                    Tapered = c[4].StartsWith("s", StringComparison.OrdinalIgnoreCase), Note = "Importado. Fuente: " + c[5] });
            }
            return result;
        }

        static double[] Numbers(string text, double min, double max)
        {
            var list = new List<double>();
            foreach (var t in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                double v;
                if (!double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < min || v > max) return null;
                list.Add(v);
            }
            return list.Count == 0 ? null : list.ToArray();
        }
    }

    public static class FitTest
    {
        public static readonly double[] Offsets = { 0, 0.05, 0.1, 0.15, 0.2 };

        /// <summary>
        /// Placa con un orificio por cada holgura (de izquierda a derecha) para un manguito de diámetro externo dado.
        /// La muesca marca el orificio de holgura 0.
        /// </summary>
        public static TriMesh Plate(double outer, double height = 5)
        {
            float pitch = (float)outer + 4, h = (float)height, half = pitch / 2;
            var plate = Ibt.Box(new Vector3(-half, -half, 0), new Vector3(pitch * (Offsets.Length - 1) + half, half, h));
            var holes = new List<TriMesh> { Ibt.Box(new Vector3(-half - 1, -1, -1), new Vector3(-half + 1, 1, h + 1)) };
            for (int k = 0; k < Offsets.Length; k++) holes.Add(Cylinder(new Vector3(k * pitch, 0, -1), (float)(outer + Offsets[k]) / 2, h + 2));
            return MeshOps.BooleanMany(new[] { plate }, holes, 0.1);
        }

        static TriMesh Cylinder(Vector3 from, float r, float length)
        {
            const int S = 64; var m = new TriMesh();
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < S; i++)
                {
                    double a = 2 * Math.PI * i / S;
                    m.V.Add(from + new Vector3(r * (float)Math.Cos(a), r * (float)Math.Sin(a), k * length));
                }
            m.V.Add(from); m.V.Add(from + new Vector3(0, 0, length));
            for (int i = 0; i < S; i++)
            {
                int j = (i + 1) % S;
                m.T.AddRange(new[] { i, j, S + j, i, S + j, S + i, 2 * S, j, i, 2 * S + 1, S + i, S + j });
            }
            return m;
        }
    }

    public static class ContactReport
    {
        /// <summary>Zonas de contacto (distancia menor que el límite) con su área, de mayor a menor.</summary>
        public static List<double> Areas(TriMesh m, float[] distance, float limit = 0.1f)
        {
            var parent = new Dictionary<int, int>();
            Func<int, int> find = null;
            find = i => { int p; if (!parent.TryGetValue(i, out p)) return parent[i] = i; return p == i ? i : parent[i] = find(p); };
            var tris = new List<(int V, double A)>();
            for (int i = 0; i + 2 < m.T.Count; i += 3)
            {
                int a = m.T[i], b = m.T[i + 1], c = m.T[i + 2];
                if (distance[a] >= limit || distance[b] >= limit || distance[c] >= limit) continue;
                parent[find(b)] = find(a); parent[find(c)] = find(a);
                tris.Add((a, Vector3.Cross(m.V[b] - m.V[a], m.V[c] - m.V[a]).Length() / 2));
            }
            return tris.GroupBy(t => find(t.V)).Select(g => g.Sum(t => t.A)).OrderByDescending(a => a).ToList();
        }

        public static string Text(TriMesh m, float[] distance)
        {
            var z = Areas(m, distance);
            if (z.Count == 0) return "Sin contactos (nada a menos de 0,1 mm).";
            double total = z.Sum();
            return z.Count + " zonas de contacto, " + total.ToString("0.0") + " mm² en total; la mayor concentra el " + (100 * z[0] / Math.Max(1e-9, total)).ToString("0") + " %.";
        }
    }
}
