using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public enum UnitKind { Munon, Pontico, Implante }

    public sealed class CrownUnit
    {
        public UnitKind Kind;
        public List<Vector3> Points = new List<Vector3>();   // margen (empezando en mesial) o un punto para póntico/implante
        public Vector3 Axis = Vector3.UnitZ;
        public TriMesh Library, Die, Abutment, Outer;
        public float Sx = 1, Sy = 1, Sz = 1, Height = 7;
    }

    public sealed class CrownParams
    {
        public double Gap = 0.06, Margin = 0.8, MinThickness = 0.8, Connector = 9, Voxel = 0.1;
        public double AbBase = 4.5, AbTop = 3.5, AbHeight = 5, Screw = 2.3;
    }

    public static class CrownCad
    {
        static Vector3 Mean(IList<Vector3> p) { return p.Aggregate(Vector3.Zero, (s, v) => s + v) / p.Count; }

        /// <summary>Lleva el punto al vértice de mayor curvatura en 0,8 mm.</summary>
        public static Vector3 Snap(TriMesh m, Vector3 p)
        {
            var normals = new Dictionary<int, Vector3>(); var faces = new Dictionary<int, List<Vector3>>();
            for (int i = 0; i + 2 < m.T.Count; i += 3)
            {
                if (Vector3.DistanceSquared(m.V[m.T[i]], p) > 1.5f) continue;
                var n = Vector3.Normalize(Vector3.Cross(m.V[m.T[i + 1]] - m.V[m.T[i]], m.V[m.T[i + 2]] - m.V[m.T[i]]));
                for (int k = 0; k < 3; k++)
                {
                    List<Vector3> l;
                    if (!faces.TryGetValue(m.T[i + k], out l)) faces[m.T[i + k]] = l = new List<Vector3>();
                    l.Add(n);
                }
            }
            var best = p; float score = 0.05f;
            foreach (var f in faces)
            {
                if (Vector3.DistanceSquared(m.V[f.Key], p) > 0.64f) continue;
                var mean = Vector3.Normalize(Mean(f.Value));
                float c = f.Value.Max(n => 1 - Vector3.Dot(n, mean));
                if (c > score) { score = c; best = m.V[f.Key]; }
            }
            return best;
        }

        /// <summary>
        /// Margen propuesto a partir de un punto sobre el muñón: en cada dirección, la concavidad más marcada debajo del punto.
        /// Es una propuesta para revisar. Devuelve null si no encuentra la línea en la mayoría de las direcciones.
        /// </summary>
        public static List<Vector3> AutoMargin(TriMesh m, Vector3 top, Vector3 axis, int count = 24, float radius = 7)
        {
            var z = Vector3.Normalize(axis);
            var x = Vector3.Normalize(Vector3.Cross(z, Math.Abs(z.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)); var y = Vector3.Cross(z, x);
            int[] start, nb;
            MeshOps.Adjacency(m, out start, out nb);
            var normals = Surface(m);
            var best = new Vector3[count]; var score = new float[count];
            for (int v = 0; v < m.V.Count; v++)
            {
                var d = m.V[v] - top;
                float h = Vector3.Dot(d, z), rx = Vector3.Dot(d, x), ry = Vector3.Dot(d, y), r = (float)Math.Sqrt(rx * rx + ry * ry);
                if (h > 1 || h < -12 || r < 1.5f || r > radius || start[v + 1] == start[v]) continue;
                var mean = Vector3.Zero; float len = 0;
                for (int k = start[v]; k < start[v + 1]; k++) { mean += m.V[nb[k]]; len += Vector3.Distance(m.V[nb[k]], m.V[v]); }
                int n = start[v + 1] - start[v];
                // positivo = cóncavo (los vecinos quedan por encima de la superficie)
                float c = Vector3.Dot(mean / n - m.V[v], normals[v].N) / Math.Max(1e-4f, len / n);
                int bin = (int)((Math.Atan2(ry, rx) + Math.PI) / (2 * Math.PI) * count) % count;
                float value = c - r * 0.005f;        // entre iguales, el más cercano al muñón
                if (c > 0.04f && value > score[bin]) { score[bin] = value; best[bin] = m.V[v]; }
            }
            var found = Enumerable.Range(0, count).Where(i => score[i] > 0).ToList();
            if (found.Count < count * 3 / 4) return null;
            // descarta los puntos que se alejan del radio típico
            Func<Vector3, float> rad = p => { var d = p - top; return (d - z * Vector3.Dot(d, z)).Length(); };
            float median = found.Select(i => rad(best[i])).OrderBy(r => r).ElementAt(found.Count / 2);
            return found.Where(i => Math.Abs(rad(best[i]) - median) < 1.5f).Select(i => best[i]).ToList();
        }

        /// <summary>Suaviza la superficie alrededor de un punto.</summary>
        public static void Smooth(TriMesh m, Vector3 at, float radius, int iterations = 5)
        {
            int[] start, nb;
            MeshOps.Adjacency(m, out start, out nb);
            var near = Enumerable.Range(0, m.V.Count).Where(i => Vector3.Distance(m.V[i], at) < radius && start[i + 1] > start[i]).ToList();
            for (int it = 0; it < iterations; it++)
            {
                var moved = near.Select(i =>
                {
                    var mean = Vector3.Zero;
                    for (int k = start[i]; k < start[i + 1]; k++) mean += m.V[nb[k]];
                    float w = 0.5f * (1 - Vector3.Distance(m.V[i], at) / radius);
                    return Vector3.Lerp(m.V[i], mean / (start[i + 1] - start[i]), Math.Max(0, w));
                }).ToList();
                for (int k = 0; k < near.Count; k++) m.V[near[k]] = moved[k];
            }
        }

        static void Frame(CrownUnit u, out Vector3 c, out Vector3 x, out Vector3 y, out Vector3 z)
        {
            z = Vector3.Normalize(u.Axis); c = Mean(u.Points);
            var d = u.Points.Count > 2 ? u.Points[0] - c : Vector3.UnitX;
            x = Vector3.Normalize(d - z * Vector3.Dot(d, z)); y = Vector3.Cross(z, x);
        }

        /// <summary>Cierra una superficie abierta copiándola desplazada y cosiendo el borde.</summary>
        static TriMesh Extrude(List<Vector3> v, List<int> t, Vector3 offset)
        {
            int n = v.Count; var m = new TriMesh();
            m.V.AddRange(v); m.V.AddRange(v.Select(p => p + offset));
            var edges = new HashSet<long>();
            for (int i = 0; i < t.Count; i += 3) for (int k = 0; k < 3; k++) edges.Add((long)t[i + k] * n + t[i + (k + 1) % 3]);
            for (int i = 0; i < t.Count; i += 3)
            {
                m.T.AddRange(new[] { t[i], t[i + 1], t[i + 2], n + t[i], n + t[i + 2], n + t[i + 1] });
                for (int k = 0; k < 3; k++)
                {
                    int a = t[i + k], b = t[i + (k + 1) % 3];
                    if (!edges.Contains((long)b * n + a)) m.T.AddRange(new[] { b, a, n + a, b, n + a, n + b });
                }
            }
            return m;
        }

        /// <summary>Muñón sólido: la parte del escaneo encerrada por el margen, prolongada hacia abajo.</summary>
        public static TriMesh Die(TriMesh scan, CrownUnit u)
        {
            Vector3 c, x, y, z; Frame(u, out c, out x, out y, out z);
            var poly = u.Points.Select(p => new Vector2(Vector3.Dot(p - c, x), Vector3.Dot(p - c, y))).ToList();
            var map = new Dictionary<int, int>(); var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i + 2 < scan.T.Count; i += 3)
            {
                var q = (scan.V[scan.T[i]] + scan.V[scan.T[i + 1]] + scan.V[scan.T[i + 2]]) / 3 - c;
                if (Vector3.Dot(q, z) < -2 || !Inside(Vector3.Dot(q, x), Vector3.Dot(q, y), poly)) continue;
                for (int k = 0; k < 3; k++)
                {
                    int old = scan.T[i + k], id;
                    if (!map.TryGetValue(old, out id)) { id = map[old] = v.Count; v.Add(scan.V[old]); }
                    t.Add(id);
                }
            }
            if (t.Count == 0) throw new InvalidOperationException("El margen no encierra parte del escaneo.");
            return Extrude(v, t, -z * 4);
        }

        static bool Inside(float x, float y, List<Vector2> p)
        {
            bool r = false;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
                if ((p[i].Y > y) != (p[j].Y > y) && x < (p[j].X - p[i].X) * (y - p[i].Y) / (p[j].Y - p[i].Y) + p[i].X) r = !r;
            return r;
        }

        /// <summary>Volumen que queda por debajo de la línea de terminación (para recortar).</summary>
        static TriMesh Skirt(CrownUnit u, float raise)
        {
            Vector3 c, x, y, z; Frame(u, out c, out x, out y, out z);
            var ring = u.Points.OrderBy(p => Math.Atan2(Vector3.Dot(p - c, y), Vector3.Dot(p - c, x))).ToList();
            int n = ring.Count;
            var v = new List<Vector3> { c + z * raise }; var t = new List<int>();
            v.AddRange(ring.Select(p => p + z * raise));
            v.AddRange(ring.Select(p => c + (p - c) * 2.5f + z * raise));
            for (int i = 0; i < n; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % n;
                t.AddRange(new[] { 0, a, b, a, a + n, b + n, a, b + n, b });
            }
            return Extrude(v, t, -z * 10);
        }

        /// <summary>Anatomía externa: el diente de biblioteca ajustado al espacio.</summary>
        public static TriMesh Outer(CrownUnit u, int tooth)
        {
            Vector3 c, x, y, z; Frame(u, out c, out x, out y, out z);
            var lib = u.Library ?? Denture.Generic(tooth, 8);
            Vector3 min = lib.V.Aggregate(Vector3.Min), max = lib.V.Aggregate(Vector3.Max), size = max - min;
            float w = 8, d = 8;
            if (u.Points.Count > 2)
            {
                w = 2 * u.Points.Max(p => Math.Abs(Vector3.Dot(p - c, x))) * 1.05f;
                d = 2 * u.Points.Max(p => Math.Abs(Vector3.Dot(p - c, y))) * 1.05f;
            }
            var r = new TriMesh();
            r.V.AddRange(lib.V.Select(p => c + x * ((p.X - (min.X + max.X) / 2) * w / size.X * u.Sx) + y * ((p.Y - (min.Y + max.Y) / 2) * d / size.Y * u.Sy)
                + z * ((p.Z - min.Z) * u.Height / size.Z * u.Sz - (u.Points.Count > 2 ? 0.5f : 0))));
            r.T.AddRange(lib.T);
            return r;
        }

        static TriMesh Revolve(Vector3 from, Vector3 axis, float r0, float r1, float length)
        {
            var z = Vector3.Normalize(axis);
            var x = Vector3.Normalize(Vector3.Cross(z, Math.Abs(z.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)); var y = Vector3.Cross(z, x);
            const int S = 32; var m = new TriMesh();
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < S; i++)
                {
                    double a = 2 * Math.PI * i / S;
                    m.V.Add(from + z * (k * length) + (x * (float)Math.Cos(a) + y * (float)Math.Sin(a)) * (k == 0 ? r0 : r1));
                }
            m.V.Add(from); m.V.Add(from + z * length);
            for (int i = 0; i < S; i++)
            {
                int j = (i + 1) % S;
                m.T.AddRange(new[] { i, j, S + j, i, S + j, S + i, 2 * S, j, i, 2 * S + 1, S + i, S + j });
            }
            return m;
        }

        /// <summary>Empuja (+) o tira (−) la superficie cerca de un punto, a lo largo de la normal.</summary>
        public static void Push(TriMesh m, Vector3 at, float amount, float radius)
        {
            var n = new Vector3[m.V.Count];
            for (int i = 0; i + 2 < m.T.Count; i += 3)
            {
                var f = Vector3.Cross(m.V[m.T[i + 1]] - m.V[m.T[i]], m.V[m.T[i + 2]] - m.V[m.T[i]]);
                for (int k = 0; k < 3; k++) n[m.T[i + k]] += f;
            }
            for (int i = 0; i < m.V.Count; i++)
            {
                float d = Vector3.Distance(m.V[i], at) / radius;
                if (d < 1 && n[i] != Vector3.Zero) m.V[i] += Vector3.Normalize(n[i]) * (amount * (1 - d * d) * (1 - d * d));
            }
        }

        /// <summary>Hunde la corona donde penetra a un vecino o antagonista, dejando 'clearance' mm. Devuelve los vértices movidos.</summary>
        public static int Relieve(TriMesh crown, IList<(Vector3 P, Vector3 N)> others, float clearance = 0)
        {
            var d = Distances(crown, others);
            var normals = Surface(crown);
            int moved = 0;
            for (int i = 0; i < crown.V.Count; i++)
                if (d[i] < clearance && d[i] > -1.5f) { crown.V[i] -= normals[i].N * (clearance - d[i]); moved++; }
            return moved;
        }

        /// <summary>Puntos de una malla con su normal, para medir contactos.</summary>
        public static List<(Vector3 P, Vector3 N)> Surface(TriMesh m)
        {
            var n = new Vector3[m.V.Count];
            for (int i = 0; i + 2 < m.T.Count; i += 3)
            {
                var f = Vector3.Cross(m.V[m.T[i + 1]] - m.V[m.T[i]], m.V[m.T[i + 2]] - m.V[m.T[i]]);
                for (int k = 0; k < 3; k++) n[m.T[i + k]] += f;
            }
            return m.V.Select((p, i) => (p, n[i] == Vector3.Zero ? Vector3.UnitZ : Vector3.Normalize(n[i]))).ToList();
        }

        /// <summary>Mapa de distancia con signo (mm): negativo = la corona penetra al vecino o antagonista. Lejos = 4.</summary>
        public static float[] Distances(TriMesh crown, IEnumerable<(Vector3 P, Vector3 N)> others)
        {
            var grid = new Dictionary<(int, int, int), List<(Vector3 P, Vector3 N)>>();
            foreach (var o in others)
            {
                var k = ((int)Math.Floor(o.P.X / 2), (int)Math.Floor(o.P.Y / 2), (int)Math.Floor(o.P.Z / 2));
                List<(Vector3 P, Vector3 N)> l;
                if (!grid.TryGetValue(k, out l)) grid[k] = l = new List<(Vector3 P, Vector3 N)>();
                l.Add(o);
            }
            return crown.V.Select(v =>
            {
                float best = 16, side = 1;
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) for (int k = -1; k <= 1; k++)
                {
                    List<(Vector3 P, Vector3 N)> l;
                    if (grid.TryGetValue(((int)Math.Floor(v.X / 2) + i, (int)Math.Floor(v.Y / 2) + j, (int)Math.Floor(v.Z / 2) + k), out l))
                        foreach (var o in l)
                        {
                            float d = Vector3.DistanceSquared(v, o.P);
                            if (d < best) { best = d; side = Vector3.Dot(v - o.P, o.N) < 0 ? -1 : 1; }
                        }
                }
                float r = (float)Math.Sqrt(best);
                return r > 1.5f ? r : r * side;
            }).ToArray();
        }

        /// <summary>Restauración final: unidades, conectores, cavidad con cemento y chimeneas.</summary>
        public static TriMesh Build(TriMesh scan, IList<CrownUnit> units, CrownParams p, int tooth)
        {
            var add = new List<TriMesh>(); var sub = new List<TriMesh>();
            foreach (var u in units)
            {
                if (u.Outer == null) u.Outer = Outer(u, tooth);
                add.Add(u.Outer);
                var z = Vector3.Normalize(u.Axis);
                if (u.Kind == UnitKind.Pontico) continue;
                if (u.Kind == UnitKind.Implante)
                {
                    var top = u.Points[0];
                    u.Abutment = MeshOps.BooleanMany(new[] { Revolve(top, z, (float)p.AbBase / 2, (float)p.AbTop / 2, (float)p.AbHeight) },
                        new[] { Revolve(top - z, z, (float)p.Screw / 2, (float)p.Screw / 2, (float)p.AbHeight + 2) }, p.Voxel);
                    float g = (float)p.Gap;
                    sub.Add(Revolve(top - z * 0.5f, z, (float)p.AbBase / 2 + g, (float)p.AbTop / 2 + g, (float)p.AbHeight + 0.5f + g));
                    sub.Add(Revolve(top, z, (float)p.Screw / 2, (float)p.Screw / 2, 25));   // chimenea de acceso
                    continue;
                }
                u.Die = Die(scan, u);
                add.Add(MeshOps.Offset(u.Die, p.Gap + p.MinThickness, p.Voxel));
                var spaced = MeshOps.BooleanMany(new[] { MeshOps.Offset(u.Die, p.Gap, p.Voxel) }, new[] { Skirt(u, (float)p.Margin) }, p.Voxel);
                foreach (var cavity in new[] { u.Die, spaced })
                    for (int s = 0; s <= 8; s++)            // barrido por el eje de inserción: sin retenciones
                    {
                        var copy = new TriMesh();
                        copy.V.AddRange(cavity.V.Select(q => q - z * (s * 0.5f))); copy.T.AddRange(cavity.T);
                        sub.Add(copy);
                    }
                sub.Add(Skirt(u, 0));
            }
            for (int i = 0; i + 1 < units.Count; i++)
            {
                Vector3 a = Mid(units[i]), b = Mid(units[i + 1]);
                float r = (float)Math.Sqrt(p.Connector / Math.PI);
                var link = Revolve(a, b - a, r, r, Vector3.Distance(a, b));
                // sección ovalada, más alta que ancha, con la misma área
                var dir = Vector3.Normalize(b - a); var high = Vector3.Normalize(units[i].Axis - dir * Vector3.Dot(units[i].Axis, dir));
                var wide = Vector3.Cross(dir, high);
                for (int k = 0; k < link.V.Count; k++)
                {
                    var rel = link.V[k] - a;
                    link.V[k] = a + dir * Vector3.Dot(rel, dir) + high * (Vector3.Dot(rel, high) * 1.25f) + wide * (Vector3.Dot(rel, wide) / 1.25f);
                }
                add.Add(link);
            }
            return MeshOps.BooleanMany(add, sub, p.Voxel);
        }

        static Vector3 Mid(CrownUnit u) { return u.Outer.V.Aggregate(Vector3.Zero, (s, v) => s + v) / u.Outer.V.Count; }
    }
}
