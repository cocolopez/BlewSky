using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace ImplantPlan
{
    /// <summary>PLY (ASCII o binario little endian) con UV por vértice o por cara, o color por vértice.</summary>
    public static class PlyTexture
    {
        /// <summary>El color por vértice se convierte en una paleta de 64 x 64: cada triángulo apunta a un solo color.</summary>
        public static TexturedMesh Load(string path, out bool palette)
        {
            palette = false;
            using (var s = File.OpenRead(path))
            {
                string format = "", image = null;
                var elements = new List<(string Name, int Count, List<string[]> Props)>();
                while (true)
                {
                    var line = new StringBuilder(); int c;
                    while ((c = s.ReadByte()) >= 0 && c != '\n') line.Append((char)c);
                    var p = line.ToString().Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (c < 0 || (p.Length > 0 && p[0] == "end_header")) break;
                    if (p.Length < 2) continue;
                    if (p[0] == "format") format = p[1];
                    else if (p[0] == "comment" && p[1] == "TextureFile" && p.Length > 2) image = string.Join(" ", p.Skip(2));
                    else if (p[0] == "element") elements.Add((p[1], int.Parse(p[2]), new List<string[]>()));
                    else if (p[0] == "property" && elements.Count > 0) elements[elements.Count - 1].Props.Add(p);
                }
                if (format != "ascii" && format != "binary_little_endian") throw new InvalidDataException("Formato PLY no soportado: " + format);
                var bin = new BinaryReader(s);
                var tokens = format == "ascii" ? new StreamReader(s).ReadToEnd().Split((char[])null, StringSplitOptions.RemoveEmptyEntries) : null;
                int at = 0;
                Func<string, double> read = type =>
                {
                    if (tokens != null) return double.Parse(tokens[at++], CultureInfo.InvariantCulture);
                    switch (type)
                    {
                        case "char": case "int8": return bin.ReadSByte();
                        case "uchar": case "uint8": return bin.ReadByte();
                        case "short": case "int16": return bin.ReadInt16();
                        case "ushort": case "uint16": return bin.ReadUInt16();
                        case "int": case "int32": return bin.ReadInt32();
                        case "uint": case "uint32": return bin.ReadUInt32();
                        case "double": case "float64": return bin.ReadDouble();
                        default: return bin.ReadSingle();
                    }
                };
                var v = new List<Vector3>(); var uv = new List<Vector2>(); var color = new List<Vector3>();
                var faces = new List<(int[] V, double[] Uv)>();
                foreach (var el in elements)
                    for (int n = 0; n < el.Count; n++)
                    {
                        var values = new Dictionary<string, double>(); int[] ids = null; double[] tex = null;
                        foreach (var prop in el.Props)
                        {
                            if (prop[1] == "list")
                            {
                                var list = new double[(int)read(prop[2])];
                                for (int i = 0; i < list.Length; i++) list[i] = read(prop[3]);
                                if (prop[4].StartsWith("vertex_ind")) ids = list.Select(d => (int)d).ToArray();
                                else if (prop[4] == "texcoord") tex = list;
                            }
                            else values[prop[2]] = read(prop[1]);
                        }
                        if (el.Name == "vertex")
                        {
                            v.Add(new Vector3((float)values["x"], (float)values["y"], (float)values["z"]));
                            foreach (var pair in new[] { ("s", "t"), ("u", "v"), ("texture_u", "texture_v") })
                                if (values.ContainsKey(pair.Item1) && values.ContainsKey(pair.Item2)) { uv.Add(new Vector2((float)values[pair.Item1], (float)values[pair.Item2])); break; }
                            if (values.ContainsKey("red")) color.Add(new Vector3((float)values["red"], (float)values["green"], (float)values["blue"]));
                        }
                        else if (el.Name == "face" && ids != null) faces.Add((ids, tex));
                    }
                var r = new TexturedMesh();
                if (image != null)
                {
                    var file = Path.Combine(Path.GetDirectoryName(path) ?? "", image);
                    if (File.Exists(file)) r.Texture = file;
                }
                palette = color.Count == v.Count && uv.Count != v.Count && faces.All(f => f.Uv == null);
                foreach (var f in faces)
                    for (int i = 1; i + 1 < f.V.Length; i++)
                    {
                        var corner = new[] { 0, i, i + 1 };
                        var flat = Vector2.Zero;
                        if (palette)
                        {
                            var mean = (color[f.V[0]] + color[f.V[i]] + color[f.V[i + 1]]) / 3;
                            int index = ((int)mean.X / 16) * 256 + ((int)mean.Y / 16) * 16 + (int)mean.Z / 16;
                            flat = new Vector2((index % 64 + 0.5f) / 64, 1 - (index / 64 + 0.5f) / 64);
                        }
                        foreach (int k in corner)
                        {
                            r.Mesh.T.Add(r.Mesh.V.Count); r.Mesh.V.Add(v[f.V[k]]);
                            r.Uv.Add(palette ? flat : f.Uv != null ? new Vector2((float)f.Uv[2 * k], (float)f.Uv[2 * k + 1]) : uv.Count == v.Count ? uv[f.V[k]] : Vector2.Zero);
                        }
                    }
                return r;
            }
        }
    }
}
