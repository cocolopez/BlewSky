using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;

namespace ImplantPlan
{
    /// <summary>Lee escaneos intraorales en STL, PLY (ASCII o binario little-endian) y OBJ. Se asume que las unidades son milímetros.</summary>
    public static class ScanReader
    {
        public static TriMesh Read(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            var m = ext == ".ply" ? ReadPly(path) : ext == ".obj" ? ReadObj(path) : StlReader.Read(path);
            // un archivo dañado puede traer coordenadas imposibles que después rompen los cálculos
            foreach (var v in m.V)
                if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z))
                    throw new InvalidDataException("El archivo tiene coordenadas no válidas.");
            return m;
        }

        sealed class Welder
        {
            public readonly TriMesh Mesh = new TriMesh();
            readonly Dictionary<(int, int, int), int> map = new Dictionary<(int, int, int), int>();
            public int Add(double x, double y, double z)
            {
                var key = ((int)Math.Round(x * 1000.0), (int)Math.Round(y * 1000.0), (int)Math.Round(z * 1000.0));
                int idx;
                if (!map.TryGetValue(key, out idx)) { idx = Mesh.V.Count; Mesh.V.Add(new Vector3((float)x, (float)y, (float)z)); map[key] = idx; }
                return idx;
            }
            public void Tri(int a, int b, int c)
            {
                if (a != b && b != c && a != c) { Mesh.T.Add(a); Mesh.T.Add(b); Mesh.T.Add(c); }
            }
        }

        static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }

        // ---------------- OBJ ----------------
        static TriMesh ReadObj(string path)
        {
            var raw = new List<double[]>();
            var tris = new List<int[]>();
            foreach (var line in File.ReadLines(path))
            {
                var s = line.Trim();
                if (s.StartsWith("v "))
                {
                    var p = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 4) raw.Add(new[] { D(p[1]), D(p[2]), D(p[3]) });
                }
                else if (s.StartsWith("f "))
                {
                    var p = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    var ids = new List<int>();
                    for (int i = 1; i < p.Length; i++)
                    {
                        int k = int.Parse(p[i].Split('/')[0], CultureInfo.InvariantCulture);
                        ids.Add(k > 0 ? k - 1 : raw.Count + k);
                    }
                    for (int i = 1; i + 1 < ids.Count; i++) tris.Add(new[] { ids[0], ids[i], ids[i + 1] });
                }
            }
            var w = new Welder();
            var map = new int[raw.Count];
            for (int i = 0; i < raw.Count; i++) map[i] = w.Add(raw[i][0], raw[i][1], raw[i][2]);
            foreach (var t in tris)
                if (t[0] >= 0 && t[1] >= 0 && t[2] >= 0 && t[0] < raw.Count && t[1] < raw.Count && t[2] < raw.Count) w.Tri(map[t[0]], map[t[1]], map[t[2]]);
            if (w.Mesh.T.Count == 0) throw new Exception("El archivo OBJ no contiene triángulos válidos.");
            return w.Mesh;
        }

        // ---------------- PLY ----------------
        sealed class Prop { public string Name, Type, CountType; public bool IsList; }
        sealed class Elem { public string Name; public int Count; public List<Prop> Props = new List<Prop>(); }

        static int Size(string t)
        {
            switch (t)
            {
                case "char": case "uchar": case "int8": case "uint8": return 1;
                case "short": case "ushort": case "int16": case "uint16": return 2;
                case "int": case "uint": case "float": case "int32": case "uint32": case "float32": return 4;
                case "double": case "float64": return 8;
            }
            throw new Exception("Tipo de dato PLY no soportado: " + t);
        }

        static double ReadBin(byte[] b, ref int off, string t)
        {
            double v;
            switch (t)
            {
                case "char": case "int8": v = (sbyte)b[off]; break;
                case "uchar": case "uint8": v = b[off]; break;
                case "short": case "int16": v = BitConverter.ToInt16(b, off); break;
                case "ushort": case "uint16": v = BitConverter.ToUInt16(b, off); break;
                case "int": case "int32": v = BitConverter.ToInt32(b, off); break;
                case "uint": case "uint32": v = BitConverter.ToUInt32(b, off); break;
                case "float": case "float32": v = BitConverter.ToSingle(b, off); break;
                default: v = BitConverter.ToDouble(b, off); break;
            }
            off += Size(t);
            return v;
        }

        static TriMesh ReadPly(string path)
        {
            var bytes = File.ReadAllBytes(path);
            // encabezado
            int pos = 0; var header = new List<string>();
            while (true)
            {
                int e = Array.IndexOf(bytes, (byte)'\n', pos);
                if (e < 0) throw new Exception("PLY inválido: no se encontró end_header.");
                string line = Encoding.ASCII.GetString(bytes, pos, e - pos).Trim();
                pos = e + 1;
                header.Add(line);
                if (line == "end_header") break;
                if (header.Count > 200) throw new Exception("PLY inválido.");
            }
            string format = "ascii";
            var elems = new List<Elem>();
            foreach (var h in header)
            {
                var p = h.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0) continue;
                if (p[0] == "format") format = p[1];
                else if (p[0] == "element") elems.Add(new Elem { Name = p[1], Count = int.Parse(p[2], CultureInfo.InvariantCulture) });
                else if (p[0] == "property" && elems.Count > 0)
                {
                    var el = elems[elems.Count - 1];
                    if (p[1] == "list") el.Props.Add(new Prop { IsList = true, CountType = p[2], Type = p[3], Name = p[4] });
                    else el.Props.Add(new Prop { Type = p[1], Name = p[2] });
                }
            }
            if (format == "binary_big_endian") throw new Exception("PLY binario big-endian no soportado: exportalo como ASCII o little-endian.");
            bool bin = format == "binary_little_endian";

            var w = new Welder();
            var map = new List<int>();
            var text = bin ? null : Encoding.ASCII.GetString(bytes, pos, bytes.Length - pos).Split(new[] { '\n' }, StringSplitOptions.None);
            int ln = 0;
            foreach (var el in elems)
            {
                bool isV = el.Name == "vertex", isF = el.Name == "face";
                int ix = el.Props.FindIndex(q => q.Name == "x"), iy = el.Props.FindIndex(q => q.Name == "y"), iz = el.Props.FindIndex(q => q.Name == "z");
                for (int n = 0; n < el.Count; n++)
                {
                    var vals = new List<double>(); var list = new List<int>();
                    if (bin)
                    {
                        foreach (var pr in el.Props)
                        {
                            if (pr.IsList)
                            {
                                int c = (int)ReadBin(bytes, ref pos, pr.CountType);
                                for (int k = 0; k < c; k++) { double v = ReadBin(bytes, ref pos, pr.Type); if (isF && list.Count < 1000) list.Add((int)v); }
                                vals.Add(0);
                            }
                            else vals.Add(ReadBin(bytes, ref pos, pr.Type));
                        }
                    }
                    else
                    {
                        var tk = text[ln++].Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                        int ti = 0;
                        foreach (var pr in el.Props)
                        {
                            if (pr.IsList)
                            {
                                int c = (int)D(tk[ti++]);
                                for (int k = 0; k < c; k++) { double v = D(tk[ti++]); if (isF) list.Add((int)v); }
                                vals.Add(0);
                            }
                            else vals.Add(D(tk[ti++]));
                        }
                    }
                    if (isV && ix >= 0 && iy >= 0 && iz >= 0) map.Add(w.Add(vals[ix], vals[iy], vals[iz]));
                    else if (isF)
                        for (int i = 1; i + 1 < list.Count; i++)
                        {
                            int a = list[0], b = list[i], c = list[i + 1];
                            if (a >= 0 && b >= 0 && c >= 0 && a < map.Count && b < map.Count && c < map.Count) w.Tri(map[a], map[b], map[c]);
                        }
                }
                if (isF) break;
            }
            if (w.Mesh.T.Count == 0) throw new Exception("El archivo PLY no contiene triángulos válidos.");
            return w.Mesh;
        }
    }
}
