using System;
using System.Numerics;

namespace ImplantPlan
{
    public static class Solidos
    {
        /// <summary>Cilindro o tronco de cono cerrado, desde 'desde' a lo largo de 'eje'.</summary>
        public static TriMesh Cilindro(Vector3 desde, Vector3 eje, float radio0, float radio1, float largo, int lados = 48)
        {
            var z = Vector3.Normalize(eje);
            var x = Vector3.Normalize(Vector3.Cross(z, Math.Abs(z.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)); var y = Vector3.Cross(z, x);
            var m = new TriMesh();
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < lados; i++)
                {
                    double a = 2 * Math.PI * i / lados;
                    m.V.Add(desde + z * (k * largo) + (x * (float)Math.Cos(a) + y * (float)Math.Sin(a)) * (k == 0 ? radio0 : radio1));
                }
            m.V.Add(desde); m.V.Add(desde + z * largo);
            for (int i = 0; i < lados; i++)
            {
                int j = (i + 1) % lados;
                m.T.AddRange(new[] { i, j, lados + j, i, lados + j, lados + i, 2 * lados, j, i, 2 * lados + 1, lados + i, lados + j });
            }
            return m;
        }
    }
}
