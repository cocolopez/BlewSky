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
            var basePoint = point + n * (float)p.Type.Offset;
            var r = new TriMesh();
            foreach (var v in model.V)
                r.V.Add(basePoint + Vector3.Transform(Vector3.Transform(x * v.X + n * v.Y + z * v.Z, torque), turn));
            r.T.AddRange(model.T);
            // x,n,z puede ser un marco espejado: se invierten las caras para que las normales miren afuera
            if (Vector3.Dot(Vector3.Cross(x, n), z) < 0)
                for (int i = 0; i + 2 < r.T.Count; i += 3) { int k = r.T[i + 1]; r.T[i + 1] = r.T[i + 2]; r.T[i + 2] = k; }
            return r;
        }

        static TriMesh Oriented(Vector3 c, Vector3 x, Vector3 y, Vector3 z, float hx, float hy, float hz)
        {
            var b = Box(new Vector3(-hx, -hy, -hz), new Vector3(hx, hy, hz));
            for (int i = 0; i < b.V.Count; i++) { var v = b.V[i]; b.V[i] = c + x * v.X + y * v.Y + z * v.Z; }
            if (Vector3.Dot(Vector3.Cross(x, y), z) < 0)
                for (int i = 0; i + 2 < b.T.Count; i += 3) { int k = b.T[i + 1]; b.T[i + 1] = b.T[i + 2]; b.T[i + 2] = k; }
            return b;
        }

        /// <summary>Cubeta de transferencia: cáscara sobre dientes y brackets, con alivio gingival y cortes en secciones.</summary>
        public static TriMesh Tray(IList<SetupTooth> teeth, IList<TriMesh> brackets, double gap, double thickness, double gumRelief, IList<int> cutsAfter, Vector3 removal, double voxel = 0.3)
        {
            var add = new List<TriMesh>(); var sub = new List<TriMesh>();
            foreach (var m in teeth.Select(t => t.Solid).Concat(brackets))
            {
                add.Add(MeshOps.Offset(m, gap + thickness, voxel));
                sub.Add(MeshOps.Offset(m, brackets.Contains(m) ? Math.Max(gap, 0.35) : gap, voxel));   // cierra las ranuras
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
