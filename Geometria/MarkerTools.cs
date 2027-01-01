using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Detección de marcadores radiopacos (gutapercha, esferas) y alineación de dos tomografías por esos marcadores.</summary>
    public static class MarkerTools
    {
        /// <summary>Centroides (mm) de los objetos muy densos pequeños (entre minMm3 y maxMm3 de volumen). Devuelve como mucho 'maxN', los más grandes primero.</summary>
        public static List<Vector3> Find(Volume v, double thr, double minMm3 = 1.0, double maxMm3 = 80.0, int maxN = 16)
        {
            int W = v.W, H = v.H, D = v.D;
            var seen = new BitArray(W * H * D);
            double vox = v.Sx * v.Sy * v.Sz;
            var found = new List<Tuple<int, Vector3>>();
            var stack = new Stack<int>();
            int maxVox = (int)Math.Ceiling(maxMm3 / vox) + 1;
            for (int idx = 0; idx < v.Data.Length; idx++)
            {
                if (seen[idx] || v.Data[idx] <= thr) continue;
                seen[idx] = true;
                stack.Push(idx);
                int n = 0; double sx = 0, sy = 0, sz = 0;
                while (stack.Count > 0)
                {
                    int c = stack.Pop();
                    int x = c % W, y = (c / W) % H, z = c / (W * H);
                    n++; sx += x; sy += y; sz += z;
                    if (x > 0) Push(v, seen, stack, c - 1, thr);
                    if (x < W - 1) Push(v, seen, stack, c + 1, thr);
                    if (y > 0) Push(v, seen, stack, c - W, thr);
                    if (y < H - 1) Push(v, seen, stack, c + W, thr);
                    if (z > 0) Push(v, seen, stack, c - W * H, thr);
                    if (z < D - 1) Push(v, seen, stack, c + W * H, thr);
                }
                double mm3 = n * vox;
                if (mm3 < minMm3 || n > maxVox * 20) continue;
                if (mm3 > maxMm3) continue;
                found.Add(Tuple.Create(n, new Vector3((float)(sx / n * v.Sx), (float)(sy / n * v.Sy), (float)(sz / n * v.Sz))));
            }
            return found.OrderByDescending(t => t.Item1).Take(maxN).Select(t => t.Item2).ToList();
        }

        static void Push(Volume v, BitArray seen, Stack<int> st, int i, double thr)
        {
            if (seen[i] || v.Data[i] <= thr) return;
            seen[i] = true; st.Push(i);
        }

        /// <summary>Busca la transformación rígida que lleva los marcadores Q (TC del modelo) sobre los P (TC del paciente).
        /// Prueba tríos de marcadores con las mismas distancias y se queda con el que más marcadores hace coincidir.</summary>
        public static RigidTransform Match(IList<Vector3> Q, IList<Vector3> P, out int inliers, out double rms, double tol = 1.0, double inlierDist = 1.5)
        {
            inliers = 0; rms = 0;
            int nq = Q.Count, np = P.Count;
            if (nq < 3 || np < 3) return null;
            RigidTransform best = null; int bestIn = 0; double bestRms = double.MaxValue;
            for (int i = 0; i < nq; i++)
                for (int j = i + 1; j < nq; j++)
                    for (int k = j + 1; k < nq; k++)
                    {
                        float dij = Vector3.Distance(Q[i], Q[j]), dik = Vector3.Distance(Q[i], Q[k]), djk = Vector3.Distance(Q[j], Q[k]);
                        if (Vector3.Cross(Q[j] - Q[i], Q[k] - Q[i]).Length() * 0.5f < 2f) continue;
                        for (int a = 0; a < np; a++)
                            for (int b = 0; b < np; b++)
                            {
                                if (b == a || Math.Abs(Vector3.Distance(P[a], P[b]) - dij) > tol) continue;
                                for (int c = 0; c < np; c++)
                                {
                                    if (c == a || c == b) continue;
                                    if (Math.Abs(Vector3.Distance(P[a], P[c]) - dik) > tol || Math.Abs(Vector3.Distance(P[b], P[c]) - djk) > tol) continue;
                                    RigidTransform xf;
                                    try { xf = RigidTransform.Fit(new[] { Q[i], Q[j], Q[k] }, new[] { P[a], P[b], P[c] }); }
                                    catch (Exception) { continue; }
                                    var qs = new List<Vector3>(); var ps = new List<Vector3>();
                                    var used = new HashSet<int>();
                                    for (int m = 0; m < nq; m++)
                                    {
                                        var t = xf.Apply(Q[m]);
                                        int bi = -1; float bd = (float)inlierDist;
                                        for (int n = 0; n < np; n++)
                                        {
                                            if (used.Contains(n)) continue;
                                            float d = Vector3.Distance(t, P[n]);
                                            if (d < bd) { bd = d; bi = n; }
                                        }
                                        if (bi >= 0) { used.Add(bi); qs.Add(Q[m]); ps.Add(P[bi]); }
                                    }
                                    if (qs.Count < 3 || qs.Count < bestIn) continue;
                                    RigidTransform xf2;
                                    try { xf2 = RigidTransform.Fit(qs, ps); } catch (Exception) { continue; }
                                    double s = 0;
                                    for (int m = 0; m < qs.Count; m++) { var d = Vector3.Distance(xf2.Apply(qs[m]), ps[m]); s += d * d; }
                                    double r = Math.Sqrt(s / qs.Count);
                                    if (qs.Count > bestIn || r < bestRms) { best = xf2; bestIn = qs.Count; bestRms = r; }
                                }
                            }
                    }
            inliers = bestIn; rms = bestIn > 0 ? bestRms : 0;
            return best;
        }
    }
}
