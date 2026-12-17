using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    public sealed class TriMesh
    {
        public List<Vector3> V = new List<Vector3>();
        public List<int> T = new List<int>();
    }

    public static class MeshTools
    {
        static readonly int[][] Edges = BuildEdges();

        static int[][] BuildEdges()
        {
            var l = new List<int[]>();
            for (int i = 0; i < 8; i++)
                for (int a = 0; a < 3; a++)
                    if (((i >> a) & 1) == 0) l.Add(new[] { i, i | (1 << a) });
            return l.ToArray();
        }

        /// <summary>Naive Surface Nets. Campo f: positivo = dentro. Devuelve malla en coordenadas de grilla.</summary>
        public static TriMesh SurfaceNets(float[] f, int nx, int ny, int nz)
        {
            int cx = nx - 1, cy = ny - 1, cz = nz - 1;
            var cell = new int[cx * cy * cz];
            for (int i = 0; i < cell.Length; i++) cell[i] = -1;
            var mesh = new TriMesh();
            var val = new float[8];

            for (int z = 0; z < cz; z++)
                for (int y = 0; y < cy; y++)
                    for (int x = 0; x < cx; x++)
                    {
                        int mask = 0;
                        for (int i = 0; i < 8; i++)
                        {
                            int xx = x + (i & 1), yy = y + ((i >> 1) & 1), zz = z + ((i >> 2) & 1);
                            float v = f[xx + nx * (yy + ny * zz)];
                            val[i] = v;
                            if (v > 0) mask |= 1 << i;
                        }
                        if (mask == 0 || mask == 255) continue;
                        float px = 0, py = 0, pz = 0; int cnt = 0;
                        foreach (var e in Edges)
                        {
                            float a = val[e[0]], b = val[e[1]];
                            if ((a > 0) == (b > 0)) continue;
                            float t = a / (a - b);
                            int i0 = e[0], i1 = e[1];
                            px += (i0 & 1) + t * ((i1 & 1) - (i0 & 1));
                            py += ((i0 >> 1) & 1) + t * (((i1 >> 1) & 1) - ((i0 >> 1) & 1));
                            pz += ((i0 >> 2) & 1) + t * (((i1 >> 2) & 1) - ((i0 >> 2) & 1));
                            cnt++;
                        }
                        mesh.V.Add(new Vector3(x + px / cnt, y + py / cnt, z + pz / cnt));
                        cell[x + cx * (y + cy * z)] = mesh.V.Count - 1;
                    }

            Func<int, int, int, int> C = (x, y, z) => cell[x + cx * (y + cy * z)];
            for (int z = 0; z < nz; z++)
                for (int y = 0; y < ny; y++)
                    for (int x = 0; x < nx; x++)
                    {
                        bool in0 = f[x + nx * (y + ny * z)] > 0;
                        // eje X
                        if (x < nx - 1 && y > 0 && z > 0 && y < ny - 1 && z < nz - 1)
                        {
                            bool in1 = f[(x + 1) + nx * (y + ny * z)] > 0;
                            if (in0 != in1)
                                Quad(mesh, C(x, y - 1, z - 1), C(x, y, z - 1), C(x, y, z), C(x, y - 1, z), in0);
                        }
                        // eje Y
                        if (y < ny - 1 && x > 0 && z > 0 && x < nx - 1 && z < nz - 1)
                        {
                            bool in1 = f[x + nx * ((y + 1) + ny * z)] > 0;
                            if (in0 != in1)
                                Quad(mesh, C(x - 1, y, z - 1), C(x, y, z - 1), C(x, y, z), C(x - 1, y, z), !in0);
                        }
                        // eje Z
                        if (z < nz - 1 && x > 0 && y > 0 && x < nx - 1 && y < ny - 1)
                        {
                            bool in1 = f[x + nx * (y + ny * (z + 1))] > 0;
                            if (in0 != in1)
                                Quad(mesh, C(x - 1, y - 1, z), C(x, y - 1, z), C(x, y, z), C(x - 1, y, z), in0);
                        }
                    }
            return mesh;
        }

        static void Quad(TriMesh m, int c0, int c1, int c2, int c3, bool forward)
        {
            if (c0 < 0 || c1 < 0 || c2 < 0 || c3 < 0) return;
            if (forward)
            {
                m.T.Add(c0); m.T.Add(c1); m.T.Add(c2);
                m.T.Add(c0); m.T.Add(c2); m.T.Add(c3);
            }
            else
            {
                m.T.Add(c0); m.T.Add(c3); m.T.Add(c2);
                m.T.Add(c0); m.T.Add(c2); m.T.Add(c1);
            }
        }

        /// <summary>Superficie ósea por umbral (HU), submuestreada según tamaño. Coordenadas en mm.</summary>
        public static TriMesh BoneMesh(Volume v, double thr)
        {
            int s = Math.Max(1, (int)Math.Ceiling(Math.Pow((double)v.W * v.H * v.D / 5e6, 1.0 / 3.0)));
            int nx = v.W / s + 2, ny = v.H / s + 2, nz = v.D / s + 2;
            var f = new float[nx * ny * nz];
            Parallel.For(0, nz, k =>
            {
                for (int j = 0; j < ny; j++)
                    for (int i = 0; i < nx; i++)
                    {
                        int sx = (i - 1) * s, sy = (j - 1) * s, sz = (k - 1) * s;
                        bool pad = i == 0 || j == 0 || k == 0 || sx >= v.W || sy >= v.H || sz >= v.D;
                        f[i + nx * (j + ny * k)] = pad ? -5000f : v.Data[sx + v.W * (sy + v.H * sz)] - (float)thr;
                    }
            });
            var m = SurfaceNets(f, nx, ny, nz);
            for (int i = 0; i < m.V.Count; i++)
            {
                var p = m.V[i];
                m.V[i] = new Vector3((float)((p.X - 1) * s * v.Sx), (float)((p.Y - 1) * s * v.Sy), (float)((p.Z - 1) * s * v.Sz));
            }
            return m;
        }

        public static void WriteStl(string path, TriMesh m, string name)
        {
            using (var fs = File.Create(path)) WriteStl(fs, m, name);
        }

        /// <summary>Escribe un STL binario en un stream (no lo cierra).</summary>
        public static void WriteStl(Stream stream, TriMesh m, string name)
        {
            using (var bw = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            {
                var header = new byte[80];
                var nb = System.Text.Encoding.ASCII.GetBytes(name ?? "ImplantPlan");
                Array.Copy(nb, header, Math.Min(nb.Length, 79));
                bw.Write(header);
                bw.Write((uint)(m.T.Count / 3));
                for (int i = 0; i < m.T.Count; i += 3)
                {
                    var a = m.V[m.T[i]]; var b = m.V[m.T[i + 1]]; var c = m.V[m.T[i + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    float l = n.Length();
                    if (l > 1e-12f) n /= l;
                    bw.Write(n.X); bw.Write(n.Y); bw.Write(n.Z);
                    bw.Write(a.X); bw.Write(a.Y); bw.Write(a.Z);
                    bw.Write(b.X); bw.Write(b.Y); bw.Write(b.Z);
                    bw.Write(c.X); bw.Write(c.Y); bw.Write(c.Z);
                    bw.Write((ushort)0);
                }
            }
        }
    }
}
