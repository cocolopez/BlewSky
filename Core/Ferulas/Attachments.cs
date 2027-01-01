using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public enum AttachmentKind { Rectangular, Biselado, Optimizado, Boton }

    /// <summary>Un attachment (o botón) pegado a un diente. Se mueve con el diente. Las medidas en 0 usan las de la biblioteca.</summary>
    public sealed class AttachmentSpec
    {
        public int Fdi { get; set; }
        public AttachmentKind Kind { get; set; } = AttachmentKind.Rectangular;
        /// <summary>Altura sobre la corona: 0 = margen gingival, 1 = punta.</summary>
        public double HeightFraction { get; set; } = 0.5;
        /// <summary>Desplazamiento mesial (+) / distal (−) respecto del centro del diente (mm).</summary>
        public double MesialOffset { get; set; }
        public double Length { get; set; }       // mesiodistal
        public double Height { get; set; }       // cervico-oclusal
        public double Thickness { get; set; }    // cuánto sobresale
        public bool Vestibular { get; set; } = true;
    }

    /// <summary>Corte para elásticos: un escote en la línea de recorte del alineador, a la altura del diente (junto a un botón o gancho).</summary>
    public sealed class ElasticCutSpec
    {
        public int Fdi { get; set; }
        public double OffsetMm { get; set; }     // desplazamiento mesial (+) / distal (−)
        public double WidthMm { get; set; } = 4.0;
        public double DepthMm { get; set; } = 1.6;
    }

    public static class AttachmentLibrary
    {
        public static void Defaults(AttachmentKind k, out double length, out double height, out double thickness)
        {
            switch (k)
            {
                case AttachmentKind.Biselado: length = 4.0; height = 2.0; thickness = 1.0; break;
                case AttachmentKind.Optimizado: length = 3.5; height = 3.0; thickness = 1.0; break;
                case AttachmentKind.Boton: length = 2.4; height = 2.4; thickness = 1.0; break;
                default: length = 3.0; height = 2.0; thickness = 1.0; break;
            }
        }

        const float Embed = 0.2f;     // la base se hunde un poco en el diente para que quede unida

        static TriMesh Prism(float L, float H, float[][] profileYZ)
        {
            // perfil en (y,z) extruido a lo largo de x entre −L/2 y +L/2
            var m = new TriMesh(); int n = profileYZ.Length;
            foreach (float x in new[] { -L / 2, L / 2 }) foreach (var p in profileYZ) m.V.Add(new Vector3(x, p[0], p[1]));
            for (int i = 1; i + 1 < n; i++) { m.T.AddRange(new[] { 0, i, i + 1 }); m.T.AddRange(new[] { n, n + i + 1, n + i }); }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                m.T.AddRange(new[] { i, j, n + j }); m.T.AddRange(new[] { i, n + j, n + i });
            }
            int fl; return MeshOps.OrientConsistently(m, out fl);
        }

        /// <summary>Forma del attachment en coordenadas locales: x mesiodistal, y cervico-oclusal, z hacia afuera del diente (z = 0 es la superficie).</summary>
        public static TriMesh Make(AttachmentKind kind, double length, double height, double thickness)
        {
            float L = (float)length, H = (float)height, T = (float)thickness;
            switch (kind)
            {
                case AttachmentKind.Biselado:
                    return Prism(L, H, new[] { new[] { -H / 2, -Embed }, new[] { H / 2, -Embed }, new[] { H / 2, 0.2f * T }, new[] { -H / 2, T } });
                case AttachmentKind.Optimizado:
                {
                    var s = MeshPrims.Sphere(Vector3.Zero, 1f, 24, 12);
                    var m = new TriMesh();
                    foreach (var v in s.V) m.V.Add(new Vector3(v.X * L / 2, v.Y * H / 2, v.Z * (T + Embed) / 2 + (T - Embed) / 2));
                    m.T.AddRange(s.T);
                    return m;
                }
                case AttachmentKind.Boton:
                    return MeshPrims.Cylinder(new Vector3(0, 0, -Embed), new Vector3(0, 0, T), L / 2, 28);
                default:
                    return Prism(L, H, new[] { new[] { -H / 2, -Embed }, new[] { H / 2, -Embed }, new[] { H / 2, T }, new[] { -H / 2, T } });
            }
        }

        static bool RayTri(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0; var e1 = b - a; var e2 = c - a; var pv = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, pv);
            if (Math.Abs(det) < 1e-12f) return false; float inv = 1 / det; var tv = o - a;
            float u = Vector3.Dot(tv, pv) * inv; if (u < 0 || u > 1) return false;
            var qv = Vector3.Cross(tv, e1); float v = Vector3.Dot(d, qv) * inv; if (v < 0 || u + v > 1) return false;
            t = Vector3.Dot(e2, qv) * inv; return t > 0;
        }

        /// <summary>Punto de la superficie del diente y su normal, lanzando un rayo desde el eje hacia afuera (el punto más lejano que toca).</summary>
        public static bool SurfacePoint(TriMesh solid, Vector3 axisPoint, Vector3 dir, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.Zero; normal = dir; float best = -1;
            for (int t = 0; t + 2 < solid.T.Count; t += 3)
            {
                var a = solid.V[solid.T[t]]; var b = solid.V[solid.T[t + 1]]; var c = solid.V[solid.T[t + 2]]; float h;
                if (RayTri(axisPoint, dir, a, b, c, out h) && h > best)
                {
                    best = h; point = axisPoint + dir * h;
                    var n = Vector3.Cross(b - a, c - a); normal = n.Length() < 1e-12f ? dir : Vector3.Normalize(n);
                    if (Vector3.Dot(normal, dir) < 0) normal = -normal;
                }
            }
            return best > 0;
        }

        /// <summary>Attachment ya colocado sobre el diente en su posición INICIAL (sigue al diente cuando se mueve). null si no se pudo ubicar.</summary>
        public static TriMesh Place(SetupTooth tooth, AttachmentSpec spec)
        {
            double L = spec.Length, H = spec.Height, T = spec.Thickness, dl, dh, dt;
            Defaults(spec.Kind, out dl, out dh, out dt);
            if (L <= 0) L = dl; if (H <= 0) H = dh; if (T <= 0) T = dt;
            var l = tooth.Frame.Long;
            float aLo = float.MaxValue, aHi = float.MinValue;
            foreach (var v in tooth.Solid.V) { float a = Vector3.Dot(v, l); aLo = Math.Min(aLo, a); aHi = Math.Max(aHi, a); }
            float axial = aLo + (float)Math.Max(0.05, Math.Min(0.95, spec.HeightFraction)) * (aHi - aLo);
            var c = tooth.Frame.Center;
            var axisPoint = c + l * (axial - Vector3.Dot(c, l)) + tooth.Frame.Mesial * (float)spec.MesialOffset;
            var dir = spec.Vestibular ? tooth.Frame.Vestibular : -tooth.Frame.Vestibular;
            Vector3 hit, nrm;
            if (!SurfacePoint(tooth.Solid, axisPoint, dir, out hit, out nrm)) return null;
            var y = l - nrm * Vector3.Dot(l, nrm);
            if (y.Length() < 1e-4f) y = Vector3.Cross(nrm, Vector3.UnitX);
            y = Vector3.Normalize(y); var x = Vector3.Normalize(Vector3.Cross(y, nrm));
            var local = Make(spec.Kind, L, H, T);
            var res = new TriMesh();
            foreach (var v in local.V) res.V.Add(hit + x * v.X + y * v.Y + nrm * v.Z);
            res.T.AddRange(local.T);
            int fl; return MeshOps.OrientConsistently(res, out fl);
        }
    }
}
