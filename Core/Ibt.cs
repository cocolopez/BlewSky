using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Tipo de bracket. STL propio: X mesial, Y hacia afuera (base en Y=0), Z hacia incisal.</summary>
    public sealed class BracketType
    {
        public string Nombre { get; set; } = "Genérico";
        public string Stl { get; set; } = "";
        public double Torque { get; set; }
        public double Angulacion { get; set; }
        public double Offset { get; set; }
        /// <summary>Altura de la ranura desde el borde incisal (mm); 0 = centro de la corona (FACC).</summary>
        public double Altura { get; set; }
        public List<int> Fdi { get; set; } = new List<int>();
    }

    public sealed class BracketPlacement
    {
        public int Fdi { get; set; }
        public BracketType Type { get; set; } = new BracketType();
        public double Height { get; set; }      // + hacia incisal
        public double Mesial { get; set; }
        public double Angulation { get; set; }
        public double Rotation { get; set; }
        public bool Lingual { get; set; }
        /// <summary>Espacio extra entre base y diente (mm) para que la ranura siga el alambre.</summary>
        public double Separacion { get; set; }
    }

    public static class Ibt
    {
        public static TriMesh Box(Vector3 min, Vector3 max)
        {
            var m = new TriMesh();
            for (int i = 0; i < 8; i++) m.V.Add(new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z));
            m.T.AddRange(new[] { 0,2,1, 1,2,3, 4,5,6, 5,7,6, 0,1,4, 1,5,4, 2,6,3, 3,6,7, 0,4,2, 2,4,6, 1,3,5, 3,7,5 });
            return m;
        }

        /// <summary>Bracket genérico 3 x 3 mm con ranura de 0,56 mm.</summary>
        public static TriMesh Generic()
        {
            return MeshOps.Merge(new[] {
                Box(new Vector3(-1.5f, 0, -1.5f), new Vector3(1.5f, 1.0f, 1.5f)),
                Box(new Vector3(-1.3f, 0.9f, 0.28f), new Vector3(1.3f, 2.0f, 1.3f)),
                Box(new Vector3(-1.3f, 0.9f, -1.3f), new Vector3(1.3f, 2.0f, -0.28f)) });
        }

        /// <summary>Ubica un modelo (en coordenadas de bracket) sobre el diente. Devuelve null si no se encuentra la superficie.</summary>
        public static TriMesh Place(SetupTooth t, BracketPlacement p, TriMesh model)
        {
            var f = t.Frame;
            var outward = p.Lingual ? -f.Vestibular : f.Vestibular;
            float mid = Vector3.Dot((t.MarginCenter + t.Tip) * 0.5f - f.Center, f.Long);
            float h = p.Type.Altura > 0 ? Vector3.Dot(t.Tip - f.Center, f.Long) - (float)p.Type.Altura : mid;
            var axis = f.Center + f.Long * (h + (float)p.Height) + f.Mesial * (float)p.Mesial;
            Vector3 point, n;
            if (!AttachmentLibrary.SurfacePoint(t.Solid, axis, outward, out point, out n)) return null;
            if (Vector3.Dot(n, outward) < 0) n = -n;
            var z = Vector3.Normalize(f.Long - n * Vector3.Dot(f.Long, n));
            var x = Vector3.Normalize(Vector3.Cross(n, z));
            if (Vector3.Dot(x, f.Mesial) < 0) x = -x;
            const float rad = (float)(Math.PI / 180);
            var turn = Quaternion.CreateFromAxisAngle(n, (float)(p.Angulation + p.Type.Angulacion + p.Rotation) * rad);
            var torque = Quaternion.CreateFromAxisAngle(x, (float)p.Type.Torque * rad);
            var basePoint = point + n * (float)(p.Type.Offset + p.Separacion);
            var r = new TriMesh();
            foreach (var v in model.V)
                r.V.Add(basePoint + Vector3.Transform(Vector3.Transform(x * v.X + n * v.Y + z * v.Z, torque), turn));
            r.T.AddRange(model.T);
            // x,n,z puede ser un marco espejado: se invierten las caras para que las normales miren afuera
            if (Vector3.Dot(Vector3.Cross(x, n), z) < 0)
                for (int i = 0; i + 2 < r.T.Count; i += 3) { int k = r.T[i + 1]; r.T[i + 1] = r.T[i + 2]; r.T[i + 2] = k; }
            var pad = Pad(t.Solid, basePoint, x, z, n);
            return pad == null ? r : MeshOps.Merge(new[] { r, pad });
        }

        /// <summary>Relleno entre la base del bracket (3 x 3 mm) y la superficie del diente. Null si no hay superficie debajo.</summary>
        static TriMesh Pad(TriMesh tooth, Vector3 basePoint, Vector3 x, Vector3 z, Vector3 n)
        {
            const int S = 7; var m = new TriMesh();
            var top = new List<Vector3>();
            for (int j = 0; j < S; j++)
                for (int i = 0; i < S; i++)
                {
                    var at = basePoint + x * (3f * i / (S - 1) - 1.5f) + z * (3f * j / (S - 1) - 1.5f);
                    Vector3 hit, hn;
                    if (!AttachmentLibrary.SurfacePoint(tooth, at - n * 3, n, out hit, out hn) || Vector3.Distance(hit, at) > 2) return null;
                    float depth = Vector3.Dot(at - hit, n);
                    m.V.Add(at - n * Math.Max(0.05f, depth));
                    top.Add(at + n * 0.1f);
                }
            m.V.AddRange(top);
            const int N = S * S;
            for (int j = 0; j + 1 < S; j++)
                for (int i = 0; i + 1 < S; i++)
                {
                    int a = j * S + i, b = a + 1, c = a + S, d = c + 1;
                    m.T.AddRange(new[] { a, c, b, b, c, d, N + a, N + b, N + c, N + b, N + d, N + c });
                }
            var border = new List<int>();
            for (int i = 0; i < S - 1; i++) border.Add(i);
            for (int j = 0; j < S - 1; j++) border.Add(j * S + S - 1);
            for (int i = S - 1; i > 0; i--) border.Add((S - 1) * S + i);
            for (int j = S - 1; j > 0; j--) border.Add(j * S);
            for (int k = 0; k < border.Count; k++)
            {
                int a = border[k], b = border[(k + 1) % border.Count];
                m.T.AddRange(new[] { a, b, N + b, a, N + b, N + a });
            }
            if (Vector3.Dot(Vector3.Cross(x, z), n) < 0)
                for (int i = 0; i + 2 < m.T.Count; i += 3) { int k = m.T[i + 1]; m.T[i + 1] = m.T[i + 2]; m.T[i + 2] = k; }
            return m;
        }

        static TriMesh Oriented(Vector3 c, Vector3 x, Vector3 y, Vector3 z, float hx, float hy, float hz)
        {
            var b = Box(new Vector3(-hx, -hy, -hz), new Vector3(hx, hy, hz));
            for (int i = 0; i < b.V.Count; i++) { var v = b.V[i]; b.V[i] = c + x * v.X + y * v.Y + z * v.Z; }
            if (Vector3.Dot(Vector3.Cross(x, y), z) < 0)
                for (int i = 0; i + 2 < b.T.Count; i += 3) { int k = b.T[i + 1]; b.T[i + 1] = b.T[i + 2]; b.T[i + 2] = k; }
            return b;
        }

        /// <summary>Abre ventanas en la cubeta sobre la cara oclusal de los dientes pedidos.</summary>
        public static TriMesh OpenWindows(TriMesh tray, IList<SetupTooth> teeth, IList<int> fdis, Vector3 axis, double voxel = 0.3)
        {
            var sub = new List<TriMesh>();
            var z = Vector3.Normalize(axis);
            foreach (var t in teeth.Where(t => fdis.Contains(t.Fdi)))
            {
                var x = Vector3.Normalize(t.Frame.Mesial - z * Vector3.Dot(t.Frame.Mesial, z));
                float half = (float)t.MdWidth * 0.25f;
                sub.Add(Oriented(t.Tip + z * 3, x, Vector3.Cross(z, x), z, half, half, 5));
            }
            return sub.Count == 0 ? tray : MeshOps.BooleanMany(new[] { tray }, sub, voxel);
        }

        /// <summary>Cubeta de transferencia: cáscara sobre dientes y brackets, con alivio gingival y cortes en secciones.</summary>
        public static TriMesh Tray(IList<SetupTooth> teeth, IList<TriMesh> brackets, double gap, double thickness, double gumRelief, IList<int> cutsAfter, Vector3 removal, double voxel = 0.3, bool reinforce = false)
        {
            var add = new List<TriMesh>(); var sub = new List<TriMesh>();
            foreach (var m in teeth.Select(t => t.Solid).Concat(brackets))
            {
                add.Add(MeshOps.Offset(m, gap + thickness, voxel));
                sub.Add(MeshOps.Offset(m, brackets.Contains(m) ? Math.Max(gap, 0.35) : gap, voxel));   // cierra las ranuras
            }
            // refuerzo: un nervio oclusal que une cada diente con el siguiente
            if (reinforce)
                foreach (var a in teeth)
                {
                    var b = teeth.Where(t => t != a && Vector3.Distance(t.Tip, a.Tip) < a.MdWidth * 1.6 && t.Fdi > a.Fdi).OrderBy(t => Vector3.Distance(t.Tip, a.Tip)).FirstOrDefault();
                    if (b == null) continue;
                    var x = Vector3.Normalize(b.Tip - a.Tip);
                    var z = Vector3.Normalize(a.Frame.Long - x * Vector3.Dot(a.Frame.Long, x));
                    add.Add(Oriented((a.Tip + b.Tip) * 0.5f + z * (float)(gap + thickness * 0.5), x, Vector3.Cross(z, x), z, Vector3.Distance(a.Tip, b.Tip) * 0.5f, 1.5f, (float)thickness * 0.7f));
                }
            // bloqueo de retenciones: la cavidad se barre hacia gingival, al revés del eje de retiro
            if (removal.LengthSquared() > 0)
            {
                var dir = Vector3.Normalize(removal);
                foreach (var m in sub.ToArray())
                    for (float d = 0.5f; d <= 5f; d += 0.5f)
                    {
                        var c = new TriMesh();
                        c.V.AddRange(m.V.Select(v => v - dir * d)); c.T.AddRange(m.T);
                        sub.Add(c);
                    }
            }
            foreach (var t in teeth)
            {
                var f = t.Frame;
                float top = Vector3.Dot(t.MarginCenter - f.Center, f.Long) + (float)gumRelief;
                sub.Add(Oriented(f.Center + f.Long * (top - 6), f.Mesial, f.Vestibular, f.Long, (float)t.MdWidth * 0.75f, 9, 6));
            }
            foreach (int fdi in cutsAfter)
            {
                var a = teeth.FirstOrDefault(t => t.Fdi == fdi);
                if (a == null) continue;
                var b = teeth.Where(t => t != a).OrderBy(t => Vector3.Distance(t.Frame.Center, a.Frame.Center + a.Frame.Mesial * (float)a.MdWidth)).FirstOrDefault();
                if (b == null) continue;
                var x = Vector3.Normalize(b.Frame.Center - a.Frame.Center);
                var z = Vector3.Normalize(a.Frame.Long - x * Vector3.Dot(a.Frame.Long, x));
                sub.Add(Oriented((a.Frame.Center + b.Frame.Center) * 0.5f, x, Vector3.Cross(z, x), z, 0.3f, 9, 12));
            }
            return MeshOps.BooleanMany(add, sub, voxel);
        }
    }
}
