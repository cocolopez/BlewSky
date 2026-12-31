using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public static class AutoSeeds
    {
        /// <summary>
        /// Propone un punto por diente: los vértices más salientes hacia oclusal, separados al menos 'spacing' mm
        /// en el plano. Es una propuesta: un molar puede recibir dos puntos y un diente corto ninguno.
        /// </summary>
        public static List<int> Find(TriMesh m, Vector3 occlusal, double spacing = 6.5, double depth = 6, int max = 16)
        {
            var up = Vector3.Normalize(occlusal);
            var height = m.V.Select(v => Vector3.Dot(v, up)).ToArray();
            // el percentil 99,8 evita que un pico de ruido fije la altura de referencia
            float top = height.OrderBy(h => h).ElementAt((int)((height.Length - 1) * 0.998));
            var chosen = new List<int>();
            foreach (int i in Enumerable.Range(0, height.Length).Where(i => height[i] > top - depth).OrderByDescending(i => height[i]))
            {
                bool far = chosen.All(c => { var d = m.V[i] - m.V[c]; return (d - up * Vector3.Dot(d, up)).Length() >= spacing; });
                if (far) chosen.Add(i);
                if (chosen.Count == max) break;
            }
            return chosen;
        }
    }
}
