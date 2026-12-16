using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>
    /// Forma 3D de un implante a partir de un STL del fabricante. El STL se normaliza solo:
    /// eje = dimensión más larga, plataforma = extremo más ancho; luego se escala al diámetro y longitud elegidos.
    /// </summary>
    public static class ImplantMesh
    {
        public static string Folder
        {
            get { return Path.Combine(AppPaths.DataDir, "modelos"); }
        }

        // X = posición sobre el eje (0 plataforma … 1 ápice), Y/Z = radial en unidades de diámetro
        static readonly Dictionary<string, TriMesh> cache = new Dictionary<string, TriMesh>();

        static string Resolve(string f)
        {
            return Path.IsPathRooted(f) ? f : Path.Combine(Folder, f);
        }

        static TriMesh Normalized(string file)
        {
            TriMesh n;
            lock (cache)
            {
                if (cache.TryGetValue(file, out n)) return n;
            }
            n = null;
            try
            {
                string p = Resolve(file);
                if (File.Exists(p)) n = Normalize(StlReader.Read(p));
            }
            catch (Exception) { n = null; }
            lock (cache) { cache[file] = n; }
            return n;
        }

        static float G(Vector3 v, int i) { return i == 0 ? v.X : (i == 1 ? v.Y : v.Z); }

        static TriMesh Normalize(TriMesh m)
        {
            if (m == null || m.V.Count < 4 || m.T.Count < 3) return null;
            var mn = new float[] { float.MaxValue, float.MaxValue, float.MaxValue };
            var mx = new float[] { float.MinValue, float.MinValue, float.MinValue };
            foreach (var v in m.V)
                for (int i = 0; i < 3; i++) { mn[i] = Math.Min(mn[i], G(v, i)); mx[i] = Math.Max(mx[i], G(v, i)); }
            int ax = 0;
            for (int i = 1; i < 3; i++) if (mx[i] - mn[i] > mx[ax] - mn[ax]) ax = i;
            int o1 = (ax + 1) % 3, o2 = (ax + 2) % 3;
            float len = mx[ax] - mn[ax];
            float c1 = (mn[o1] + mx[o1]) / 2, c2 = (mn[o2] + mx[o2]) / 2;
            float R = Math.Max(mx[o1] - mn[o1], mx[o2] - mn[o2]);
            if (len < 1e-6f || R < 1e-6f) return null;

            // extremo más ancho = plataforma
            double rLow = 0, rHigh = 0;
            foreach (var v in m.V)
            {
                float t = (G(v, ax) - mn[ax]) / len;
                double r = Math.Max(Math.Abs(G(v, o1) - c1), Math.Abs(G(v, o2) - c2));
                if (t < 0.15f) rLow = Math.Max(rLow, r);
                else if (t > 0.85f) rHigh = Math.Max(rHigh, r);
            }
            bool headAtLow = rLow >= rHigh;

            var res = new TriMesh();
            foreach (var v in m.V)
            {
                float t = (G(v, ax) - mn[ax]) / len;
                if (!headAtLow) t = 1 - t;
                res.V.Add(new Vector3(t, (G(v, o1) - c1) / R, (G(v, o2) - c2) / R));
            }
            res.T.AddRange(m.T);
            if (!headAtLow) // el espejo en el eje invierte el sentido de los triángulos
                for (int i = 0; i + 2 < res.T.Count; i += 3) { int a = res.T[i + 1]; res.T[i + 1] = res.T[i + 2]; res.T[i + 2] = a; }
            return res;
        }

        /// <summary>Malla del implante en coordenadas del volumen, o null si el modelo no tiene STL o no se pudo leer.</summary>
        public static MeshGeometry3D Build(ImplantItem im, string file)
        {
            if (string.IsNullOrWhiteSpace(file)) return null;
            var n = Normalized(file);
            if (n == null) return null;
            Vector3D d = im.Dir;
            Vector3D h = Math.Abs(d.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            Vector3D u = Vector3D.CrossProduct(d, h); u.Normalize();
            Vector3D v = Vector3D.CrossProduct(d, u); v.Normalize();
            var pts = new Point3DCollection(n.V.Count);
            foreach (var p in n.V)
            {
                Point3D w = im.Head + d * (p.X * im.Len) + u * (p.Y * im.Dia) + v * (p.Z * im.Dia);
                pts.Add(w);
            }
            var g = new MeshGeometry3D { Positions = pts, TriangleIndices = new Int32Collection(n.T) };
            g.Freeze();
            return g;
        }
    }
}
