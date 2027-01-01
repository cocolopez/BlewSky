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
            var tope = Solidos.Cilindro(punto - d * (float)alto, d, (float)(orificio + 3) / 2, (float)(orificio + 3) / 2, (float)alto + 1);
            var hueco = Solidos.Cilindro(punto - d * (float)(alto + 1), d, (float)orificio / 2, (float)orificio / 2, (float)alto + 8);
            return MeshOps.BooleanMany(new[] { guia, tope }, new[] { hueco }, voxel);
        }

    }
}
