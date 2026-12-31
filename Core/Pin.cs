using System;
using System.Numerics;

namespace ImplantPlan
{
    public static class PinFijacion
    {
        /// <summary>
        /// Agrega a la guía un tope con orificio para un pin. 'punto' está sobre la cara externa y 'haciaHueso' es el eje del pin.
        /// La guía se vuelve a calcular en vóxeles de 'voxel' mm.
        /// </summary>
        public static TriMesh Agregar(TriMesh guia, Vector3 punto, Vector3 haciaHueso, double orificio, double alto, double voxel = 0.15)
        {
            var d = Vector3.Normalize(haciaHueso);
            var tope = Cilindro(punto - d * (float)alto, d, (float)(orificio + 3) / 2, (float)alto + 1);
            var hueco = Cilindro(punto - d * (float)(alto + 1), d, (float)orificio / 2, (float)alto + 8);
            return MeshOps.BooleanMany(new[] { guia, tope }, new[] { hueco }, voxel);
        }

        static TriMesh Cilindro(Vector3 desde, Vector3 z, float r, float largo)
        {
            var x = Vector3.Normalize(Vector3.Cross(z, Math.Abs(z.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)); var y = Vector3.Cross(z, x);
            const int S = 48; var m = new TriMesh();
            for (int k = 0; k < 2; k++)
                for (int i = 0; i < S; i++)
                {
                    double a = 2 * Math.PI * i / S;
                    m.V.Add(desde + z * (k * largo) + (x * (float)Math.Cos(a) + y * (float)Math.Sin(a)) * r);
                }
            m.V.Add(desde); m.V.Add(desde + z * largo);
            for (int i = 0; i < S; i++)
            {
                int j = (i + 1) % S;
                m.T.AddRange(new[] { i, j, S + j, i, S + j, S + i, 2 * S, j, i, 2 * S + 1, S + i, S + j });
            }
            return m;
        }
    }
}
