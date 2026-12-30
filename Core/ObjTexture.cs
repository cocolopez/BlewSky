using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>OBJ con coordenadas de textura (un vértice por cada par posición/UV).</summary>
    public sealed class TexturedMesh
    {
        public TriMesh Mesh = new TriMesh();
        public List<Vector2> Uv = new List<Vector2>();
        public string Texture;      // ruta de la imagen, o null

        public static TexturedMesh Load(string path)
        {
            var r = new TexturedMesh();
            var v = new List<Vector3>(); var uv = new List<Vector2>();
            var map = new Dictionary<(int, int), int>();
            var dir = Path.GetDirectoryName(path) ?? "";
            Func<string, float> f = s => float.Parse(s, CultureInfo.InvariantCulture);
            foreach (var line in File.ReadLines(path))
            {
                var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 2) continue;
                if (p[0] == "v") v.Add(new Vector3(f(p[1]), f(p[2]), f(p[3])));
                else if (p[0] == "vt") uv.Add(new Vector2(f(p[1]), p.Length > 2 ? f(p[2]) : 0));
                else if (p[0] == "mtllib") r.Texture = r.Texture ?? FindTexture(Path.Combine(dir, line.Substring(line.IndexOf(' ') + 1).Trim()));
                else if (p[0] == "f")
                {
                    var ids = p.Skip(1).Select(token =>
                    {
                        var parts = token.Split('/');
                        int a = int.Parse(parts[0]); a = a < 0 ? v.Count + a : a - 1;
                        int b = -1;
                        if (parts.Length > 1 && parts[1].Length > 0) { b = int.Parse(parts[1]); b = b < 0 ? uv.Count + b : b - 1; }
                        int id;
                        if (!map.TryGetValue((a, b), out id))
                        {
                            id = map[(a, b)] = r.Mesh.V.Count;
                            r.Mesh.V.Add(v[a]); r.Uv.Add(b >= 0 ? uv[b] : Vector2.Zero);
                        }
                        return id;
                    }).ToList();
                    for (int i = 1; i + 1 < ids.Count; i++) r.Mesh.T.AddRange(new[] { ids[0], ids[i], ids[i + 1] });
                }
            }
            return r;
        }

        static string FindTexture(string mtl)
        {
            if (!File.Exists(mtl)) return null;
            foreach (var line in File.ReadLines(mtl))
            {
                var t = line.Trim();
                if (!t.StartsWith("map_Kd ")) continue;
                var file = Path.Combine(Path.GetDirectoryName(mtl) ?? "", t.Substring(7).Trim());
                return File.Exists(file) ? file : null;
            }
            return null;
        }
    }
}
