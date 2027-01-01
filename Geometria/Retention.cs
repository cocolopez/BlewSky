using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>
    /// Análisis de socavados del escaneo en la zona de los implantes. Una guía que copia el escaneo solo se puede asentar y
    /// retirar a lo largo de una dirección si las superficies no quedan "debajo" de un reborde respecto de esa dirección.
    /// Se cuenta como socavado toda cara cuya normal (hacia afuera) mira contra la dirección de retiro.
    /// </summary>
    public static class Retention
    {
        public sealed class Result
        {
            public double Total, Under, Pct;
            public TriMesh Red = new TriMesh();
        }

        public static Result Analyze(TriMesh scan, List<ImplantItem> imps, Vector3 dir, double radius, double slack, bool buildMesh)
        {
            var heads = imps.Select(i => new Vector3((float)i.Head.X, (float)i.Head.Y, (float)i.Head.Z)).ToList();
            dir = Vector3.Normalize(dir);
            float r2 = (float)(radius * radius);
            var res = new Result();
            for (int t = 0; t < scan.T.Count; t += 3)
            {
                Vector3 a = scan.V[scan.T[t]], b = scan.V[scan.T[t + 1]], c = scan.V[scan.T[t + 2]];
                Vector3 cen = (a + b + c) / 3f;
                bool near = false;
                foreach (var h in heads) if (Vector3.DistanceSquared(cen, h) <= r2) { near = true; break; }
                if (!near) continue;
                Vector3 cr = Vector3.Cross(b - a, c - a);
                float len = cr.Length();
                if (len < 1e-9f) continue;
                double area = 0.5 * len;
                res.Total += area;
                if (Vector3.Dot(cr / len, dir) < -slack)
                {
                    res.Under += area;
                    if (buildMesh)
                    {
                        int k = res.Red.V.Count;
                        res.Red.V.Add(a); res.Red.V.Add(b); res.Red.V.Add(c);
                        res.Red.T.Add(k); res.Red.T.Add(k + 1); res.Red.T.Add(k + 2);
                    }
                }
            }
            res.Pct = res.Total > 0 ? 100.0 * res.Under / res.Total : 0;
            return res;
        }

        /// <summary>Prueba direcciones inclinadas hasta 30° respecto de 'axis' y devuelve la de menor socavado.</summary>
        public static Vector3 BestDirection(TriMesh scan, List<ImplantItem> imps, Vector3 axis, double radius, double slack, out double pct)
        {
            axis = Vector3.Normalize(axis);
            Vector3 helper = Math.Abs(axis.X) < 0.9f ? new Vector3(1, 0, 0) : new Vector3(0, 1, 0);
            Vector3 e1 = Vector3.Normalize(Vector3.Cross(axis, helper));
            Vector3 e2 = Vector3.Cross(axis, e1);
            Vector3 best = axis;
            pct = Analyze(scan, imps, axis, radius, slack, false).Pct;
            foreach (double polar in new[] { 10.0, 20.0, 30.0 })
                for (int k = 0; k < 8; k++)
                {
                    double az = k * Math.PI / 4;
                    double sp = Math.Sin(polar * Math.PI / 180), cp = Math.Cos(polar * Math.PI / 180);
                    Vector3 d = axis * (float)cp + (e1 * (float)Math.Cos(az) + e2 * (float)Math.Sin(az)) * (float)sp;
                    double p = Analyze(scan, imps, d, radius, slack, false).Pct;
                    if (p < pct) { pct = p; best = Vector3.Normalize(d); }
                }
            return best;
        }
    }
}
