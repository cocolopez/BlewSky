using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Recortes, cierre de base y borrado de zonas (se suma a MeshOps).</summary>
    public static partial class MeshOps
    {
        /// <summary>
        /// Recorta con un plano y se queda con el lado hacia el que apunta 'normal'. Con 'cap' tapa el corte con una cara plana.
        /// (Si el corte atraviesa un cuerpo hueco, la tapa también cubre la cavidad.)
        /// </summary>
        public static TriMesh ClipPlane(TriMesh m, Vector3 point, Vector3 normal, bool cap = true)
        {
            normal = Vector3.Normalize(normal);
            int nv = m.V.Count;
            var d = new float[nv];
            for (int i = 0; i < nv; i++)
            {
                d[i] = Vector3.Dot(m.V[i] - point, normal);
                if (Math.Abs(d[i]) < 1e-6f) d[i] = 1e-6f;   // los vértices justo sobre el plano cuentan como dentro
            }
            var r = new TriMesh();
            var keepMap = new Dictionary<int, int>();
            var cutMap = new Dictionary<long, int>(LongKeyComparer.I);
            var cutVerts = new HashSet<int>();
            Func<int, int> keep = i =>
            {
                int id; if (!keepMap.TryGetValue(i, out id)) { id = r.V.Count; r.V.Add(m.V[i]); keepMap[i] = id; }
                return id;
            };
            Func<int, int, int> cut = (a, b) =>
            {
                long k = EdgeKey(a, b);
                int id;
                if (cutMap.TryGetValue(k, out id)) return id;
                float t = d[a] / (d[a] - d[b]);
                id = r.V.Count; r.V.Add(m.V[a] + t * (m.V[b] - m.V[a]));
                cutMap[k] = id; cutVerts.Add(id);
                return id;
            };
            var poly = new List<int>(4);
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                poly.Clear();
                for (int e = 0; e < 3; e++)
                {
                    int a = m.T[t + e], b = m.T[t + (e + 1) % 3];
                    bool ai = d[a] >= 0, bi = d[b] >= 0;
                    if (ai) poly.Add(keep(a));
                    if (ai != bi) poly.Add(cut(a, b));
                }
                for (int k = 1; k + 1 < poly.Count; k++)
                {
                    if (poly[0] == poly[k] || poly[k] == poly[k + 1] || poly[0] == poly[k + 1]) continue;
                    r.T.Add(poly[0]); r.T.Add(poly[k]); r.T.Add(poly[k + 1]);
                }
            }
            if (cap && cutVerts.Count > 0)
            {
                int filled;
                r = FillHoles(r, 0, false, 0, loop => loop.All(v => cutVerts.Contains(v)), out filled);
            }
            return r;
        }

        /// <summary>
        /// Recorte con una curva cerrada dibujada sobre la malla. Los puntos se proyectan en la dirección de vista 'dir';
        /// se conservan los triángulos cuyo centro queda dentro (keepInside) o fuera de la curva. El borde queda con la resolución de la malla.
        /// </summary>
        public static TriMesh ClipPolygon(TriMesh m, IList<Vector3> curve, Vector3 dir, bool keepInside)
        {
            if (curve == null || curve.Count < 3) throw new ArgumentException("La curva necesita al menos 3 puntos.");
            dir = Vector3.Normalize(dir);
            var u = Vector3.Normalize(Vector3.Cross(dir, Math.Abs(dir.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY));
            var v = Vector3.Cross(dir, u);
            int n = curve.Count;
            var px = new double[n]; var py = new double[n];
            for (int i = 0; i < n; i++) { px[i] = Vector3.Dot(curve[i], u); py[i] = Vector3.Dot(curve[i], v); }
            Func<double, double, bool> inside = (x, y) =>
            {
                bool c = false;
                for (int i = 0, j = n - 1; i < n; j = i++)
                    if ((py[i] > y) != (py[j] > y) && x < (px[j] - px[i]) * (y - py[i]) / (py[j] - py[i]) + px[i]) c = !c;
                return c;
            };
            var r = new TriMesh();
            r.V.AddRange(m.V);
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                var c = (m.V[m.T[t]] + m.V[m.T[t + 1]] + m.V[m.T[t + 2]]) / 3f;
                bool ins = inside(Vector3.Dot(c, u), Vector3.Dot(c, v));
                if (ins == keepInside) { r.T.Add(m.T[t]); r.T.Add(m.T[t + 1]); r.T.Add(m.T[t + 2]); }
            }
            return Compact(r);
        }

        /// <summary>
        /// Cierra la base de un modelo. 'down' es la dirección hacia la base. 'extra' = distancia (mm) entre el punto más bajo y el plano de la base:
        /// positivo = la base queda por debajo del modelo (se extienden las paredes del borde abierto hasta el plano y se tapa);
        /// negativo = el plano corta el modelo (se recorta lo que queda debajo y se tapa).
        /// </summary>
        public static TriMesh CloseBase(TriMesh m, Vector3 down, double extra)
        {
            down = Vector3.Normalize(down);
            if (m.V.Count == 0) return Clone(m);
            float dmax = float.MinValue;
            foreach (var v in m.V) dmax = Math.Max(dmax, Vector3.Dot(v, down));
            float level = dmax + (float)extra;
            if (extra < 0)
                return ClipPlane(m, down * level, -down, true);

            // extender el borde abierto principal hasta el plano
            var loops = BoundaryLoops(m);
            if (loops.Count == 0) return Clone(m);
            double maxPer = loops.Max(l => LoopPerimeter(m, l));
            var r = Clone(m);
            foreach (var loop in loops)
            {
                if (LoopPerimeter(m, loop) < 0.4 * maxPer) continue;   // los agujeros chicos se cierran con FillHoles, no con base
                int n = loop.Length;
                var bottom = new int[n];
                for (int i = 0; i < n; i++)
                {
                    var p = m.V[loop[i]];
                    float dd = Vector3.Dot(p, down);
                    bottom[i] = r.V.Count;
                    r.V.Add(p + down * (level - dd));
                }
                for (int i = 0; i < n; i++)
                {
                    int b = loop[i], a = loop[(i + 1) % n], bb = bottom[i], aa = bottom[(i + 1) % n];
                    r.T.Add(b); r.T.Add(a); r.T.Add(aa);
                    r.T.Add(b); r.T.Add(aa); r.T.Add(bb);
                }
                foreach (var t in TriangulateEar(r.V, bottom)) { r.T.Add(t[0]); r.T.Add(t[1]); r.T.Add(t[2]); }
            }
            return r;
        }

        /// <summary>
        /// Borra una zona esférica (centro y radio en mm) y rellena el hueco siguiendo la superficie de alrededor.
        /// Sirve para quitar brackets, attachments o restos de un escaneo.
        /// </summary>
        public static TriMesh RemoveRegionAndFill(TriMesh m, Vector3 center, double radius, int smoothIterations = 25)
        {
            float r2 = (float)(radius * radius);
            var r = new TriMesh();
            r.V.AddRange(m.V);
            int removed = 0;
            for (int t = 0; t + 2 < m.T.Count; t += 3)
            {
                bool any = false;
                for (int e = 0; e < 3 && !any; e++) if (Vector3.DistanceSquared(m.V[m.T[t + e]], center) <= r2) any = true;
                if (any) { removed++; continue; }
                r.T.Add(m.T[t]); r.T.Add(m.T[t + 1]); r.T.Add(m.T[t + 2]);
            }
            if (removed == 0) return r;
            var src = Compact(r);
            // se rellenan los huecos que están cerca de la zona borrada (los contornos que ya existían quedan como estaban)
            float far2 = (float)((radius * 3) * (radius * 3));
            int filled;
            r = FillHoles(src, radius * 12, true, smoothIterations, loop =>
            {
                foreach (int vi in loop) if (Vector3.DistanceSquared(src.V[vi], center) <= far2) return true;
                return false;
            }, out filled);
            return r;
        }
    }
}
