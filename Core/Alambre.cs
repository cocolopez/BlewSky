using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public static class Alambre
    {
        /// <summary>Centro de la ranura de un bracket ya ubicado (1 mm por fuera de su base), o null.</summary>
        static Vector3? Ranura(SetupTooth t, BracketPlacement p)
        {
            var probe = new TriMesh(); probe.V.Add(new Vector3(0, 1, 0));
            var m = Ibt.Place(t, p, probe);
            return m == null ? (Vector3?)null : m.V[0];
        }

        /// <summary>
        /// Pone las ranuras en un mismo plano y sobre una curva suave: cambia la altura y la separación de la base
        /// (la resina rellena el hueco). Devuelve los puntos del alambre; 'maxSeparacion' es la mayor separación usada.
        /// </summary>
        public static List<Vector3> Alinear(IList<SetupTooth> dientes, IList<BracketPlacement> brackets, Vector3 oclusal, Vector3 anterior, out double maxSeparacion)
        {
            var up = Vector3.Normalize(oclusal);
            var front = Vector3.Normalize(anterior - up * Vector3.Dot(anterior, up));
            var side = Vector3.Cross(up, front);
            var pairs = brackets.Select(p => (P: p, T: dientes.FirstOrDefault(t => t.Fdi == p.Fdi))).Where(x => x.T != null).ToList();
            foreach (var x in pairs) x.P.Separacion = 0;
            pairs = pairs.Where(x => Ranura(x.T, x.P) != null).ToList();
            if (pairs.Count < 6) throw new InvalidOperationException("Hacen falta al menos 6 brackets ubicados para definir el arco.");

            // 1) mismo plano: la mediana de las alturas actuales
            var heights = pairs.Select(x => Vector3.Dot(Ranura(x.T, x.P).Value, up)).OrderBy(h => h).ToList();
            float level = heights[heights.Count / 2];
            foreach (var x in pairs)
                for (int it = 0; it < 3; it++)
                {
                    var slot = Ranura(x.T, x.P);
                    float slope = Vector3.Dot(x.T.Frame.Long, up);
                    if (slot == null || Math.Abs(slope) < 0.5f) break;
                    x.P.Height += Math.Max(-2, Math.Min(2, (level - Vector3.Dot(slot.Value, up)) / slope));
                }

            // 2) curva de cuarto grado (adelante en función del costado) por mínimos cuadrados
            var pts = pairs.Select(x => Ranura(x.T, x.P) ?? x.T.Frame.Center).ToList();
            var mean = pts.Aggregate(Vector3.Zero, (s, p) => s + p) / pts.Count;
            var c = Fit(pts.Select(p => (double)Vector3.Dot(p - mean, side) / 20).ToList(), pts.Select(p => (double)Vector3.Dot(p - mean, front)).ToList());
            Func<double, double> curve = u => { double q = u / 20; return c[0] + q * (c[1] + q * (c[2] + q * (c[3] + q * c[4]))); };

            // cuánto habría que mover cada ranura hacia afuera para caer sobre la curva
            var move = new List<double>();
            for (int i = 0; i < pairs.Count; i++)
            {
                var f = pairs[i].T.Frame;
                var outward = pairs[i].P.Lingual ? -f.Vestibular : f.Vestibular;
                var n = Vector3.Normalize(outward - up * Vector3.Dot(outward, up));
                double u0 = Vector3.Dot(pts[i] - mean, side), v0 = Vector3.Dot(pts[i] - mean, front), nu = Vector3.Dot(n, side), nv = Vector3.Dot(n, front);
                double best = 0, error = double.MaxValue;
                for (double t = -3; t <= 3; t += 0.02)
                {
                    double e = Math.Abs(v0 + t * nv - curve(u0 + t * nu));
                    if (e < error) { error = e; best = t; }
                }
                move.Add(best);
            }
            // la base no puede meterse en el diente: la curva se corre hasta que el más saliente quede en cero
            double min = move.Min();
            maxSeparacion = 0;
            for (int i = 0; i < pairs.Count; i++)
            {
                pairs[i].P.Separacion = Math.Min(1.8, move[i] - min);
                maxSeparacion = Math.Max(maxSeparacion, move[i] - min);
            }
            return pairs.Select(x => Ranura(x.T, x.P) ?? x.T.Frame.Center).OrderBy(p => Math.Atan2(Vector3.Dot(p - mean, side), Vector3.Dot(p - mean, front) + 15)).ToList();
        }

        static double[] Fit(IList<double> x, IList<double> y)
        {
            const int N = 5;
            var a = new double[N, N + 1];
            for (int k = 0; k < x.Count; k++)
                for (int i = 0; i < N; i++)
                {
                    for (int j = 0; j < N; j++) a[i, j] += Math.Pow(x[k], i + j);
                    a[i, N] += y[k] * Math.Pow(x[k], i);
                }
            for (int i = 0; i < N; i++)
            {
                a[i, i] += 1e-9;
                for (int r = i + 1; r < N; r++)
                {
                    double f = a[r, i] / a[i, i];
                    for (int j = i; j <= N; j++) a[r, j] -= f * a[i, j];
                }
            }
            var c = new double[N];
            for (int i = N - 1; i >= 0; i--)
            {
                double s = a[i, N];
                for (int j = i + 1; j < N; j++) s -= a[i, j] * c[j];
                c[i] = s / a[i, i];
            }
            return c;
        }
    }
}
