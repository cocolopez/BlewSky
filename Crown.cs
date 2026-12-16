using System;
using System.Collections.Generic;
using System.Numerics;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>Diente virtual paramétrico (corona sobre el implante) para planificar con la prótesis en mente.</summary>
    public static class Crown
    {
        const int Rings = 14, Segs = 28;
        const double Pow = 2.6;   // exponente de la superelipse: >2 = sección cuadrada redondeada

        public static TriMesh Build(ImplantItem im, ArchCurve curve)
        {
            Vector3D up = -im.Dir; up.Normalize();
            Vector3D t = new Vector3D(1, 0, 0);
            if (curve != null && curve.Count > 1)
            {
                double d; int i = curve.Nearest(im.Head.X, im.Head.Y, out d);
                t = new Vector3D(curve.TX[i], curve.TY[i], 0);
            }
            Vector3D m = t - Vector3D.DotProduct(t, up) * up;
            if (m.LengthSquared < 1e-9) m = Math.Abs(up.X) < 0.9 ? new Vector3D(1, 0, 0) : new Vector3D(0, 1, 0);
            m.Normalize();
            Vector3D b = Vector3D.CrossProduct(up, m); b.Normalize();

            double md = Math.Max(3, im.CrownMD), vl = Math.Max(3, im.CrownVL), h = Math.Max(3, im.CrownH);
            double e0 = Math.Min(0.9, (im.Dia + 0.5) / Math.Max(md, vl));

            var mesh = new TriMesh();
            for (int k = 0; k < Rings; k++)
            {
                double tt = k / (double)(Rings - 1);
                double prof;
                if (tt < 0.3) { double s = tt / 0.3; s = s * s * (3 - 2 * s); prof = e0 + (1 - e0) * s; }
                else prof = 1 - 0.22 * ((tt - 0.3) / 0.7);
                double rx = md / 2 * prof, ry = vl / 2 * prof;
                for (int s = 0; s < Segs; s++)
                {
                    double a = 2 * Math.PI * s / Segs, c = Math.Cos(a), sn = Math.Sin(a);
                    double x = rx * Math.Sign(c) * Math.Pow(Math.Abs(c), 2.0 / Pow);
                    double y = ry * Math.Sign(sn) * Math.Pow(Math.Abs(sn), 2.0 / Pow);
                    Point3D p = im.Head + up * (tt * h) + m * x + b * y;
                    mesh.V.Add(new Vector3((float)p.X, (float)p.Y, (float)p.Z));
                }
            }
            for (int k = 0; k + 1 < Rings; k++)
                for (int s = 0; s < Segs; s++)
                {
                    int s1 = (s + 1) % Segs;
                    int a0 = k * Segs + s, a1 = k * Segs + s1, b0 = (k + 1) * Segs + s, b1 = (k + 1) * Segs + s1;
                    mesh.T.Add(a0); mesh.T.Add(a1); mesh.T.Add(b0);
                    mesh.T.Add(a1); mesh.T.Add(b1); mesh.T.Add(b0);
                }
            // tapas
            Point3D cb = im.Head, ct = im.Head + up * h;
            int cbi = mesh.V.Count; mesh.V.Add(new Vector3((float)cb.X, (float)cb.Y, (float)cb.Z));
            int cti = mesh.V.Count; mesh.V.Add(new Vector3((float)ct.X, (float)ct.Y, (float)ct.Z));
            for (int s = 0; s < Segs; s++)
            {
                int s1 = (s + 1) % Segs;
                int top = (Rings - 1) * Segs;
                mesh.T.Add(top + s); mesh.T.Add(top + s1); mesh.T.Add(cti);
                mesh.T.Add(cbi); mesh.T.Add(s1); mesh.T.Add(s);
            }
            return mesh;
        }

        public static TriMesh BuildAll(IEnumerable<ImplantItem> imps, ArchCurve curve)
        {
            var all = new TriMesh();
            foreach (var im in imps)
            {
                var m = Build(im, curve);
                int off = all.V.Count;
                all.V.AddRange(m.V);
                foreach (var i in m.T) all.T.Add(i + off);
            }
            return all;
        }
    }
}
