using System;
using System.Collections.Generic;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Índice para obtener rápido el contorno (intersección) de una malla con un plano axial, coronal o sagital.</summary>
    public sealed class SliceIndex
    {
        readonly TriMesh m;
        readonly float[][] mn = new float[3][];
        readonly float[][] mx = new float[3][];

        static float Get(Vector3 v, int axis) { return axis == 0 ? v.X : (axis == 1 ? v.Y : v.Z); }

        public SliceIndex(TriMesh mesh)
        {
            m = mesh;
            int nt = m.T.Count / 3;
            for (int ax = 0; ax < 3; ax++)
            {
                mn[ax] = new float[nt]; mx[ax] = new float[nt];
                for (int t = 0; t < nt; t++)
                {
                    float a = Get(m.V[m.T[3 * t]], ax), b = Get(m.V[m.T[3 * t + 1]], ax), c = Get(m.V[m.T[3 * t + 2]], ax);
                    mn[ax][t] = Math.Min(a, Math.Min(b, c));
                    mx[ax][t] = Math.Max(a, Math.Max(b, c));
                }
            }
        }

        /// <summary>Segmentos [x1,y1,z1,x2,y2,z2] donde el plano (eje = valor) corta la malla.</summary>
        public List<float[]> Slice(int axis, float value)
        {
            var res = new List<float[]>();
            int nt = m.T.Count / 3;
            var pts = new List<Vector3>(3);
            for (int t = 0; t < nt; t++)
            {
                if (mn[axis][t] > value || mx[axis][t] < value) continue;
                Vector3 a = m.V[m.T[3 * t]], b = m.V[m.T[3 * t + 1]], c = m.V[m.T[3 * t + 2]];
                pts.Clear();
                Edge(a, b, axis, value, pts); Edge(b, c, axis, value, pts); Edge(c, a, axis, value, pts);
                if (pts.Count == 2)
                    res.Add(new[] { pts[0].X, pts[0].Y, pts[0].Z, pts[1].X, pts[1].Y, pts[1].Z });
            }
            return res;
        }

        static void Edge(Vector3 a, Vector3 b, int axis, float value, List<Vector3> pts)
        {
            float da = Get(a, axis) - value, db = Get(b, axis) - value;
            if ((da < 0) == (db < 0)) return;
            float t = da / (da - db);
            pts.Add(a + (b - a) * t);
        }
    }
}
