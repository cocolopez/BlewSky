using System;
using System.Collections.Generic;
using System.Numerics;

namespace ImplantPlan
{
    public static class Hueso
    {
        /// <summary>
        /// Revisa el CBCT a 1 mm alrededor de cada implante y 2 mm más allá del ápice. Los umbrales son orientativos
        /// porque las densidades del CBCT no están calibradas; no detecta dientes vecinos.
        /// </summary>
        public static List<string> Revisar(Func<Vector3, float> densidad, IList<(Vector3 Cabeza, Vector3 Apice, double Diametro)> implantes)
        {
            var avisos = new List<string>();
            for (int i = 0; i < implantes.Count; i++)
            {
                var a = implantes[i];
                var axis = a.Apice - a.Cabeza;
                if (axis.LengthSquared() < 1e-6f) continue;
                var z = Vector3.Normalize(axis);
                var x = Vector3.Normalize(Vector3.Cross(z, Math.Abs(z.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY)); var y = Vector3.Cross(z, x);
                int total = 0, air = 0, soft = 0; bool below = false;
                for (int k = 0; k < 24; k++)
                {
                    double g = 2 * Math.PI * k / 24;
                    var dir = x * (float)Math.Cos(g) + y * (float)Math.Sin(g);
                    // se omite el cuello (primer 15 %), que suele quedar a ras de la cresta
                    for (float t = 0.15f; t <= 1.001f; t += 0.085f)
                    {
                        float v = densidad(a.Cabeza + axis * t + dir * (float)(a.Diametro / 2 + 1));
                        total++;
                        if (v < -400) air++; else if (v < 150) soft++;
                    }
                    if (densidad(a.Apice + z * 2 + dir * (float)(a.Diametro / 4)) < -400) below = true;
                }
                string name = "Implante " + (i + 1) + ": ";
                if (below) avisos.Add(name + "hay aire a menos de 2 mm del ápice (¿seno o fosa nasal?).");
                if (air > total * 0.03) avisos.Add(name + "hay aire a 1 mm del cuerpo (¿seno, o fuera del hueso?).");
                if (air + soft > total * 0.25) avisos.Add(name + (100 * (air + soft) / total) + " % del contorno sin hueso denso a 1 mm: revisar tablas corticales.");
            }
            return avisos;
        }
    }
}
