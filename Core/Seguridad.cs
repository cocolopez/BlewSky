using System;
using System.Collections.Generic;
using System.Numerics;

namespace ImplantPlan
{
    public static class Seguridad
    {
        /// <summary>Menor distancia entre los segmentos p1-p2 y q1-q2.</summary>
        public static float Distancia(Vector3 p1, Vector3 p2, Vector3 q1, Vector3 q2)
        {
            Vector3 d1 = p2 - p1, d2 = q2 - q1, r = p1 - q1;
            float a = d1.LengthSquared(), e = d2.LengthSquared(), f = Vector3.Dot(d2, r), s = 0, t = 0;
            if (a > 1e-9f)
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-9f) s = Math.Clamp(-c / a, 0, 1);
                else
                {
                    float b = Vector3.Dot(d1, d2), den = a * e - b * b;
                    s = den > 1e-9f ? Math.Clamp((b * f - c * e) / den, 0, 1) : 0;
                    t = (b * s + f) / e;
                    if (t < 0) { t = 0; s = Math.Clamp(-c / a, 0, 1); }
                    else if (t > 1) { t = 1; s = Math.Clamp((b - c) / a, 0, 1); }
                }
            }
            else if (e > 1e-9f) t = Math.Clamp(f / e, 0, 1);
            return Vector3.Distance(p1 + d1 * s, q1 + d2 * t);
        }

        /// <summary>
        /// Avisos de seguridad: menos de 2 mm al trazado del nervio o menos de 3 mm entre implantes (superficie a superficie).
        /// Son márgenes de referencia; no reemplazan el criterio clínico.
        /// </summary>
        public static List<string> Revisar(IList<(Vector3 Cabeza, Vector3 Apice, double Diametro)> implantes, IList<Vector3> nervio)
        {
            var avisos = new List<string>();
            for (int i = 0; i < implantes.Count; i++)
            {
                var a = implantes[i];
                float min = float.MaxValue;
                for (int k = 0; k + 1 < nervio.Count; k++) min = Math.Min(min, Distancia(a.Cabeza, a.Apice, nervio[k], nervio[k + 1]));
                double libre = min - a.Diametro / 2;
                if (nervio.Count > 1 && libre < 2) avisos.Add("Implante " + (i + 1) + ": a " + libre.ToString("0.0") + " mm del nervio (mínimo 2).");
                for (int j = i + 1; j < implantes.Count; j++)
                {
                    var b = implantes[j];
                    double gap = Distancia(a.Cabeza, a.Apice, b.Cabeza, b.Apice) - (a.Diametro + b.Diametro) / 2;
                    // ángulo entre los ejes, solo para implantes cercanos (menos de 15 mm entre cabezas)
                    var u = Vector3.Normalize(a.Apice - a.Cabeza); var w = Vector3.Normalize(b.Apice - b.Cabeza);
                    double angulo = Math.Acos(Math.Clamp(Vector3.Dot(u, w), -1, 1)) * 180 / Math.PI;
                    if (angulo > 25 && Vector3.Distance(a.Cabeza, b.Cabeza) < 15)
                        avisos.Add("Implantes " + (i + 1) + " y " + (j + 1) + ": " + angulo.ToString("0") + "° entre sus ejes (referencia: hasta 25°).");
                    if (gap < 3) avisos.Add("Implantes " + (i + 1) + " y " + (j + 1) + ": a " + gap.ToString("0.0") + " mm entre sí (mínimo 3).");
                }
            }
            return avisos;
        }
    }
}
