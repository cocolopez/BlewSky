using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Volumen reducido sobre el que se hace el crecimiento de regiones.</summary>
    public sealed class Grid3
    {
        public int Step, X, Y, Z; public double Sx, Sy, Sz;
        public byte[] Label;
    }

    public sealed class AirwayResult
    {
        public TriMesh Mesh; public double VolumeCm3, MinAreaMm2, MinZ; public bool Leaks;
        public List<(double Z, double Area)> Areas = new List<(double Z, double Area)>();
    }

    public static class Craneo
    {
        /// <summary>
        /// Crecimiento simultáneo desde varias semillas (etiqueta 1, 2, 3...) sobre los vóxeles en [lo, hi].
        /// Las esferas de corte (centro en vóxeles, radio en mm) no se atraviesan.
        /// </summary>
        public static Grid3 Grow(Volume v, double lo, double hi, IList<(int X, int Y, int Z, int Label)> seeds, IList<(int X, int Y, int Z)> cuts, double cutRadius, int zMin, int zMax)
        {
            int s = Math.Max(1, (int)Math.Ceiling(Math.Pow((double)v.W * v.H * v.D / 8e6, 1.0 / 3.0)));
            var g = new Grid3 { Step = s, X = (v.W - 1) / s + 1, Y = (v.H - 1) / s + 1, Z = (v.D - 1) / s + 1, Sx = v.Sx * s, Sy = v.Sy * s, Sz = v.Sz * s };
            g.Label = new byte[g.X * g.Y * g.Z];
            Func<int, int, int, bool> ok = (i, j, k) =>
            {
                if (k * s < zMin || k * s > zMax) return false;
                short value = v.Data[i * s + v.W * (j * s + v.H * k * s)];
                if (value < lo || value > hi) return false;
                foreach (var c in cuts)
                {
                    double dx = (i * s - c.X) * v.Sx, dy = (j * s - c.Y) * v.Sy, dz = (k * s - c.Z) * v.Sz;
                    if (dx * dx + dy * dy + dz * dz < cutRadius * cutRadius) return false;
                }
                return true;
            };
            var queue = new Queue<(int, int, int)>();
            foreach (var seed in seeds)
            {
                int i = seed.X / s, j = seed.Y / s, k = seed.Z / s;
                if (ok(i, j, k)) { g.Label[i + g.X * (j + g.Y * k)] = (byte)seed.Label; queue.Enqueue((i, j, k)); }
            }
            var steps = new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) };
            while (queue.Count > 0)
            {
                var (i, j, k) = queue.Dequeue();
                byte label = g.Label[i + g.X * (j + g.Y * k)];
                foreach (var (di, dj, dk) in steps)
                {
                    int a = i + di, b = j + dj, c = k + dk;
                    if (a < 0 || b < 0 || c < 0 || a >= g.X || b >= g.Y || c >= g.Z) continue;
                    int n = a + g.X * (b + g.Y * c);
                    if (g.Label[n] != 0 || !ok(a, b, c)) continue;
                    g.Label[n] = label; queue.Enqueue((a, b, c));
                }
            }
            return g;
        }

        /// <summary>Malla de una etiqueta, en las mismas coordenadas (mm) que MeshTools.BoneMesh.</summary>
        public static TriMesh Mesh(Grid3 g, int label)
        {
            int nx = g.X + 2, ny = g.Y + 2, nz = g.Z + 2;
            var f = new float[nx * ny * nz];
            for (int i = 0; i < f.Length; i++) f[i] = -1;
            for (int k = 0; k < g.Z; k++) for (int j = 0; j < g.Y; j++) for (int i = 0; i < g.X; i++)
                if (g.Label[i + g.X * (j + g.Y * k)] == label) f[i + 1 + nx * (j + 1 + ny * (k + 1))] = 1;
            var m = MeshTools.SurfaceNets(f, nx, ny, nz);
            for (int i = 0; i < m.V.Count; i++)
            {
                var p = m.V[i];
                m.V[i] = new Vector3((float)((p.X - 1) * g.Sx), (float)((p.Y - 1) * g.Sy), (float)((p.Z - 1) * g.Sz));
            }
            return m;
        }

        /// <summary>Vía aérea: volumen y menor área perpendicular a la línea media (área axial corregida por su inclinación).</summary>
        public static AirwayResult Airway(Grid3 g)
        {
            var r = new AirwayResult { Mesh = Mesh(g, 1) };
            var slices = new List<(int K, int N, double X, double Y)>();
            long total = 0;
            for (int k = 0; k < g.Z; k++)
            {
                int n = 0; double x = 0, y = 0;
                for (int j = 0; j < g.Y; j++) for (int i = 0; i < g.X; i++)
                    if (g.Label[i + g.X * (j + g.Y * k)] == 1)
                    {
                        n++; x += i * g.Sx; y += j * g.Sy;
                        if (i == 0 || j == 0 || i == g.X - 1 || j == g.Y - 1) r.Leaks = true;
                    }
                if (n > 0) { slices.Add((k, n, x / n, y / n)); total += n; }
            }
            if (slices.Count == 0) throw new InvalidOperationException("La semilla no cayó en aire.");
            r.VolumeCm3 = total * g.Sx * g.Sy * g.Sz / 1000;
            r.MinAreaMm2 = double.MaxValue;
            for (int s = 0; s < slices.Count; s++)
            {
                var a = slices[Math.Max(0, s - 3)]; var b = slices[Math.Min(slices.Count - 1, s + 3)];
                double dz = (b.K - a.K) * g.Sz, len = Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2) + dz * dz);
                double area = slices[s].N * g.Sx * g.Sy * (len > 0 ? Math.Max(0.5, dz / len) : 1), z = slices[s].K * g.Sz;
                r.Areas.Add((z, area));
                // se descartan las puntas, donde la región empieza o termina
                if (s >= 2 && s < slices.Count - 2 && area < r.MinAreaMm2) { r.MinAreaMm2 = area; r.MinZ = z; }
            }
            if (r.MinAreaMm2 == double.MaxValue) r.MinAreaMm2 = r.Areas.Min(a => a.Area);
            return r;
        }

        public static readonly string[] Points = { "S", "N", "A", "B", "Po", "Or", "Go", "Me" };
        public static readonly (string Name, double Norm, double Sd)[] Norms =
            { ("SNA", 82, 2), ("SNB", 80, 2), ("ANB", 2, 2), ("FMA", 25, 4), ("SN-GoMe", 32, 5), ("N-Me mm", 120, 7) };

        static double Angle(Vector2 a, Vector2 b)
        {
            return Math.Acos(Math.Max(-1, Math.Min(1, Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b))))) * 180 / Math.PI;
        }

        /// <summary>Medidas a partir de los puntos marcados (en mm). ANB es negativo si B queda por delante de A.</summary>
        public static Dictionary<string, double> Measure(IDictionary<string, Vector2> p)
        {
            var r = new Dictionary<string, double>();
            Func<string[], bool> has = n => n.All(p.ContainsKey);
            if (has(new[] { "S", "N", "A" })) r["SNA"] = Angle(p["S"] - p["N"], p["A"] - p["N"]);
            if (has(new[] { "S", "N", "B" })) r["SNB"] = Angle(p["S"] - p["N"], p["B"] - p["N"]);
            if (r.ContainsKey("SNA") && r.ContainsKey("SNB")) r["ANB"] = r["SNA"] - r["SNB"];
            if (has(new[] { "Po", "Or", "Go", "Me" })) r["FMA"] = Angle(p["Or"] - p["Po"], p["Me"] - p["Go"]);
            if (has(new[] { "S", "N", "Go", "Me" })) r["SN-GoMe"] = Angle(p["N"] - p["S"], p["Me"] - p["Go"]);
            if (has(new[] { "N", "Me" })) r["N-Me mm"] = Vector2.Distance(p["N"], p["Me"]);
            return r;
        }
    }
}
