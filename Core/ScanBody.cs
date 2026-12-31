using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public static class ScanBody
    {
        /// <summary>
        /// Ajusta el scan body de biblioteca al escaneo: primero con los pares de puntos y después refinando por cercanía.
        /// 'error' es la distancia media final (mm) entre la biblioteca y el escaneo.
        /// </summary>
        public static RigidTransform Registrar(TriMesh biblioteca, TriMesh escaneo, IList<Vector3> enBiblioteca, IList<Vector3> enEscaneo, out double error)
        {
            var t = RigidTransform.Fit(enBiblioteca.ToList(), enEscaneo.ToList());
            int step = Math.Max(1, biblioteca.V.Count / 500);
            var sample = biblioteca.V.Where((v, i) => i % step == 0).ToList();
            var center = enEscaneo.Aggregate(Vector3.Zero, (s, p) => s + p) / enEscaneo.Count;
            var near = escaneo.V.Where(v => Vector3.DistanceSquared(v, center) < 100).ToList();
            error = double.MaxValue;
            if (near.Count == 0) return t;
            for (int it = 0; it < 30; it++)
            {
                var from = new List<Vector3>(); var to = new List<Vector3>(); double sum = 0;
                foreach (var p in sample)
                {
                    var q = t.Apply(p);
                    var best = near[0]; float d = float.MaxValue;
                    foreach (var v in near) { float x = Vector3.DistanceSquared(v, q); if (x < d) { d = x; best = v; } }
                    // las partes del scan body que el escáner no ve quedan lejos y no cuentan
                    if (d < 0.36f) { from.Add(p); to.Add(best); sum += Math.Sqrt(d); }
                }
                if (from.Count < 10) break;
                error = sum / from.Count;
                t = RigidTransform.Fit(from, to);
            }
            return t;
        }

        /// <summary>Inclinaciones del implante a partir del eje hacia el ápice.</summary>
        public static void Inclinacion(Vector3 haciaApice, out double tiltX, out double tiltY, out bool inferior)
        {
            var d = Vector3.Normalize(haciaApice);
            inferior = d.Z < 0;
            double z = Math.Max(0.05, Math.Abs(d.Z));
            tiltX = Math.Atan(d.Y / z) * 180 / Math.PI;
            tiltY = Math.Atan(d.X / z) * 180 / Math.PI;
        }
    }
}
