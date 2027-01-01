using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;

namespace ImplantPlan
{
    public static class StlReader
    {
        /// <summary>Lee un STL (binario o ASCII) y suelda vértices repetidos (precisión 1 µm).</summary>
        public static TriMesh Read(string path)
        {
            return Read(File.ReadAllBytes(path));
        }

        /// <summary>Igual que Read(path) pero desde los bytes del archivo (por ejemplo, desde dentro de un .bsproj).</summary>
        public static TriMesh Read(byte[] bytes)
        {
            bool binary = false;
            if (bytes.Length >= 84)
            {
                uint nt = BitConverter.ToUInt32(bytes, 80);
                if (84L + 50L * nt == bytes.Length) binary = true;
            }
            var mesh = new TriMesh();
            var map = new Dictionary<(int, int, int), int>();
            Func<float, float, float, int> add = (x, y, z) =>
            {
                var key = ((int)Math.Round(x * 1000.0), (int)Math.Round(y * 1000.0), (int)Math.Round(z * 1000.0));
                int idx;
                if (!map.TryGetValue(key, out idx)) { idx = mesh.V.Count; mesh.V.Add(new Vector3(x, y, z)); map[key] = idx; }
                return idx;
            };

            if (binary)
            {
                uint n = BitConverter.ToUInt32(bytes, 80);
                int off = 84;
                for (uint t = 0; t < n; t++)
                {
                    off += 12; // normal
                    int a = add(BitConverter.ToSingle(bytes, off), BitConverter.ToSingle(bytes, off + 4), BitConverter.ToSingle(bytes, off + 8));
                    int b = add(BitConverter.ToSingle(bytes, off + 12), BitConverter.ToSingle(bytes, off + 16), BitConverter.ToSingle(bytes, off + 20));
                    int c = add(BitConverter.ToSingle(bytes, off + 24), BitConverter.ToSingle(bytes, off + 28), BitConverter.ToSingle(bytes, off + 32));
                    off += 36 + 2;
                    if (a != b && b != c && a != c) { mesh.T.Add(a); mesh.T.Add(b); mesh.T.Add(c); }
                }
            }
            else
            {
                var text = System.Text.Encoding.ASCII.GetString(bytes);
                var tri = new List<int>();
                foreach (var line in text.Split('\n'))
                {
                    var s = line.Trim();
                    if (!s.StartsWith("vertex", StringComparison.OrdinalIgnoreCase)) continue;
                    var p = s.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length < 4) continue;
                    float x = float.Parse(p[1], CultureInfo.InvariantCulture);
                    float y = float.Parse(p[2], CultureInfo.InvariantCulture);
                    float z = float.Parse(p[3], CultureInfo.InvariantCulture);
                    tri.Add(add(x, y, z));
                    if (tri.Count == 3)
                    {
                        if (tri[0] != tri[1] && tri[1] != tri[2] && tri[0] != tri[2]) { mesh.T.AddRange(tri); }
                        tri.Clear();
                    }
                }
            }
            if (mesh.T.Count == 0) throw new Exception("El archivo STL no contiene triángulos válidos.");
            return mesh;
        }
    }

    public static partial class MeshOps
    {
        /// <summary>Simplifica por agrupación de vértices en celdas de 'cell' mm.</summary>
        public static TriMesh Cluster(TriMesh m, double cell)
        {
            var map = new Dictionary<long, int>();
            var acc = new List<Vector3>(); var cnt = new List<int>();
            var remap = new int[m.V.Count];
            for (int i = 0; i < m.V.Count; i++)
            {
                var v = m.V[i];
                long kx = (long)Math.Floor(v.X / cell) + 1048576, ky = (long)Math.Floor(v.Y / cell) + 1048576, kz = (long)Math.Floor(v.Z / cell) + 1048576;
                long key = (kx << 42) | (ky << 21) | kz;
                int id;
                if (!map.TryGetValue(key, out id)) { id = acc.Count; map[key] = id; acc.Add(Vector3.Zero); cnt.Add(0); }
                acc[id] += v; cnt[id]++; remap[i] = id;
            }
            var r = new TriMesh();
            for (int i = 0; i < acc.Count; i++) r.V.Add(acc[i] / cnt[i]);
            for (int t = 0; t < m.T.Count; t += 3)
            {
                int a = remap[m.T[t]], b = remap[m.T[t + 1]], c = remap[m.T[t + 2]];
                if (a == b || b == c || a == c) continue;
                r.T.Add(a); r.T.Add(b); r.T.Add(c);
            }
            return r;
        }
    }
}
