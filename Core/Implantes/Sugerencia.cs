using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public static class Sugerencia
    {
        /// <summary>
        /// Medidas del catálogo que, en la posición y el eje dados, no generan avisos de nervio, implantes ni hueso
        /// y respetan 1 mm a cada lado dentro del ancho del diente. Ordenadas de mayor a menor (diámetro x largo).
        /// </summary>
        public static List<(double Diametro, double Largo)> Medidas(Func<Vector3, float> densidad, Vector3 cabeza, Vector3 haciaApice,
            IEnumerable<double> diametros, IEnumerable<double> largos, IList<(Vector3 Cabeza, Vector3 Apice, double Diametro)> otros,
            IList<Vector3> nervio, double anchoDiente)
        {
            var dir = Vector3.Normalize(haciaApice);
            var result = new List<(double Diametro, double Largo)>();
            foreach (double d in diametros.Where(d => d <= anchoDiente - 2))
                foreach (double l in largos)
                {
                    var one = (cabeza, cabeza + dir * (float)l, d);
                    var all = new List<(Vector3, Vector3, double)> { one };
                    all.AddRange(otros);
                    // solo cuentan los avisos del implante nuevo (el número 1)
                    bool warned = Seguridad.Revisar(all, nervio).Any(a => a.StartsWith("Implante 1:") || a.StartsWith("Implantes 1 y "));
                    if (!warned && Hueso.Revisar(densidad, new[] { one }).Count == 0) result.Add((d, l));
                }
            return result.OrderByDescending(r => r.Diametro * r.Largo).ThenByDescending(r => r.Diametro).ToList();
        }
    }
}
