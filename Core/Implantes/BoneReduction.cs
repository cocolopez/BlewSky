using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Reducción ósea: el hueso que queda del lado reducido del plano se considera ya removido.</summary>
    public static class BoneReduction
    {
        /// <summary>Malla del hueso ya reducido (recortada por el plano y tapada).</summary>
        public static TriMesh ReduceMesh(TriMesh bone, ReductionPlane plane)
        {
            return MeshOps.ClipPlane(bone, plane.Point, plane.Normal, true);
        }

        /// <summary>Muestreo del volumen que trata lo reducido como aire.</summary>
        public static Func<Vector3, float> ReducedSampler(Func<Vector3, float> hu, ReductionPlane plane)
        {
            return p => plane.IsRemoved(p) ? -1000f : hu(p);
        }

        /// <summary>Cuánto hueso se saca en cada punto (mm de espesor medido sobre la normal), sirve para informar la reducción máxima.</summary>
        public static double MaxReductionAt(IEnumerable<Vector3> boneSurfacePoints, ReductionPlane plane)
        {
            double m = 0;
            foreach (var p in boneSurfacePoints) m = Math.Max(m, -plane.SignedDistance(p));
            return m;
        }

        /// <summary>
        /// Plantilla de verificación del nivel de reducción: una placa en forma de arco, de grosor 'thickness', cuya cara inferior queda
        /// justo sobre el plano. Se apoya sobre el hueso ya reducido para comprobar que quedó al nivel planificado.
        /// El arco se da como puntos (mm); 'width' es el ancho de la placa.
        /// </summary>
        public static TriMesh BuildTemplate(IList<Vector3> arch, ReductionPlane plane, double width, double thickness)
        {
            if (arch == null || arch.Count < 2) throw new ArgumentException("Hace falta un arco de al menos 2 puntos.");
            var n = plane.Normal;
            // los puntos pasan al plano y se suavizan
            var pts = arch.Select(q => q - n * plane.SignedDistance(q)).ToList();
            for (int it = 0; it < 2; it++)
            {
                var s = new List<Vector3> { pts[0] };
                for (int i = 0; i + 1 < pts.Count; i++) { s.Add(pts[i] * 0.75f + pts[i + 1] * 0.25f); s.Add(pts[i] * 0.25f + pts[i + 1] * 0.75f); }
                s.Add(pts[pts.Count - 1]);
                pts = s;
            }
            var left = new List<Vector3>(); var right = new List<Vector3>();
            float hw = (float)(width / 2);
            for (int i = 0; i < pts.Count; i++)
            {
                var t = pts[Math.Min(pts.Count - 1, i + 1)] - pts[Math.Max(0, i - 1)];
                if (t.Length() < 1e-6f) t = Vector3.UnitX;
                t = Vector3.Normalize(t);
                var side = Vector3.Normalize(Vector3.Cross(n, t));
                left.Add(pts[i] + side * hw); right.Add(pts[i] - side * hw);
            }
            // contorno: izquierda de ida, derecha de vuelta
            var ring = new List<Vector3>(left);
            for (int i = right.Count - 1; i >= 0; i--) ring.Add(right[i]);
            int m = ring.Count;
            var mesh = new TriMesh();
            // la placa queda del lado REDUCIDO del plano (−normal): cara de abajo (la del plano) y de arriba
            var dz = -n * (float)thickness;
            foreach (var q in ring) mesh.V.Add(q);                 // cara en el plano: 0..m-1
            foreach (var q in ring) mesh.V.Add(q + dz);            // cara de afuera: m..2m-1
            var loop = Enumerable.Range(0, m).ToArray();
            foreach (var t in TriangulateRing(mesh.V, loop)) { mesh.T.Add(t[0]); mesh.T.Add(t[1]); mesh.T.Add(t[2]); }
            var loop2 = Enumerable.Range(m, m).ToArray();
            foreach (var t in TriangulateRing(mesh.V, loop2)) { mesh.T.Add(t[0]); mesh.T.Add(t[2]); mesh.T.Add(t[1]); }
            for (int i = 0; i < m; i++)
            {
                int j = (i + 1) % m;
                mesh.T.Add(i); mesh.T.Add(j); mesh.T.Add(m + j);
                mesh.T.Add(i); mesh.T.Add(m + j); mesh.T.Add(m + i);
            }
            int flipped;
            return MeshOps.OrientConsistently(mesh, out flipped);
        }

        static List<int[]> TriangulateRing(List<Vector3> V, int[] loop)
        {
            // usa el triangulador de MeshOps a través de una malla auxiliar
            var tmp = new TriMesh();
            tmp.V.AddRange(V);
            return MeshOps.TriangulatePolygon(tmp, loop);
        }
    }

    public static partial class MeshOps
    {
        /// <summary>Triangula un polígono plano o casi plano dado por índices de vértices (recorte de orejas).</summary>
        public static List<int[]> TriangulatePolygon(TriMesh m, int[] loop)
        {
            return TriangulateEar(m.V, loop);
        }
    }
}
