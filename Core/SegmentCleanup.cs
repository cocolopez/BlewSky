using System.Collections.Generic;
using System.Linq;

namespace ImplantPlan
{
    public static class SegmentCleanup
    {
        /// <summary>
        /// Suaviza los bordes por voto de la mayoría de vecinos y deja, para cada diente, solo su parte más grande.
        /// Devuelve las etiquetas nuevas (no modifica las recibidas).
        /// </summary>
        public static int[] Clean(TriMesh m, int[] labels, int iterations = 3)
        {
            int[] start, nb;
            MeshOps.Adjacency(m, out start, out nb);
            var r = (int[])labels.Clone();
            for (int it = 0; it < iterations; it++)
            {
                var next = (int[])r.Clone();
                for (int v = 0; v < r.Length; v++)
                {
                    int n = start[v + 1] - start[v];
                    var count = new Dictionary<int, int>();
                    for (int k = start[v]; k < start[v + 1]; k++) { int c; count.TryGetValue(r[nb[k]], out c); count[r[nb[k]]] = c + 1; }
                    foreach (var p in count) if (p.Value * 3 >= n * 2 && p.Key != r[v]) next[v] = p.Key;
                }
                r = next;
            }
            // islas: las partes sueltas de un diente pasan a encía
            var seen = new bool[r.Length];
            var best = new Dictionary<int, List<int>>(); var drop = new List<int>();
            for (int s = 0; s < r.Length; s++)
            {
                if (seen[s] || r[s] == 0) continue;
                var part = new List<int> { s }; seen[s] = true;
                for (int i = 0; i < part.Count; i++)
                    for (int k = start[part[i]]; k < start[part[i] + 1]; k++)
                    {
                        int u = nb[k];
                        if (!seen[u] && r[u] == r[s]) { seen[u] = true; part.Add(u); }
                    }
                List<int> old;
                if (!best.TryGetValue(r[s], out old)) best[r[s]] = part;
                else if (part.Count > old.Count) { drop.AddRange(old); best[r[s]] = part; }
                else drop.AddRange(part);
            }
            foreach (int v in drop) r[v] = 0;
            return r;
        }
    }
}
