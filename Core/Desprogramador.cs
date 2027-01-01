using System;
using System.Collections.Generic;
using System.Numerics;

namespace ImplantPlan
{
    public static class Desprogramador
    {
        /// <summary>
        /// Une a la férula una plataforma anterior. 'punto' está sobre la férula en la zona incisiva, 'oclusal' apunta al
        /// antagonista y 'anterior' hacia adelante. La plataforma se extiende hacia atrás y puede inclinarse.
        /// </summary>
        public static TriMesh Agregar(TriMesh ferula, Vector3 punto, Vector3 oclusal, Vector3 anterior, double ancho, double fondo, double alto, double angulo, double voxel = 0.2)
        {
            var z = Vector3.Normalize(oclusal);
            var y = Vector3.Normalize(anterior - z * Vector3.Dot(anterior, z));
            var x = Vector3.Cross(y, z);
            float w = (float)ancho / 2, depth = (float)fondo, h = (float)alto;
            float back = Math.Max(0.5f, h + depth * (float)Math.Tan(angulo * Math.PI / 180));
            var m = new TriMesh();
            for (int i = 0; i < 8; i++)
            {
                bool right = (i & 1) != 0, front = (i & 2) != 0, top = (i & 4) != 0;
                float up = !top ? -1.5f : front ? h : back;
                m.V.Add(punto + x * (right ? w : -w) + y * (front ? 1f : 1f - depth) + z * up);
            }
            m.T.AddRange(new[] { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 });
            return MeshOps.BooleanMany(new[] { ferula, m }, new List<TriMesh>(), voxel);
        }
    }
}
