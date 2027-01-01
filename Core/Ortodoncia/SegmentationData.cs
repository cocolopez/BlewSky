using System;
using System.Collections.Generic;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Un diente segmentado: etiqueta interna y número FDI (0 = sin numerar).</summary>
    public sealed class ToothInfo
    {
        public int Label { get; set; }
        public int Fdi { get; set; }
    }

    /// <summary>Segmentación de un escaneo en memoria (etiquetas por vértice).</summary>
    public sealed class SegmentationData
    {
        public string MeshId = "scan";
        public int[] VertexLabels;
        public List<ToothInfo> Teeth = new List<ToothInfo>();
        public bool Upper = true;
        public Vector3 Occlusal = Vector3.UnitZ, Anterior = Vector3.UnitY;
    }

    /// <summary>Segmentación tal como se guarda en el .bsproj (etiquetas por triángulo, comprimidas: el orden de los triángulos se conserva al guardar).</summary>
    public sealed class BsSegmentation
    {
        public string MeshId { get; set; } = "scan";
        public string TriangleLabels { get; set; } = "";
        public int Triangles { get; set; }
        public List<ToothInfo> Teeth { get; set; } = new List<ToothInfo>();
        public bool Upper { get; set; } = true;
        public double[] Occlusal { get; set; } = new double[] { 0, 0, 1 };
        public double[] Anterior { get; set; } = new double[] { 0, 1, 0 };

        public static BsSegmentation From(SegmentationData d, TriMesh m)
        {
            var tl = ToothSegmentation.ToTriangleLabels(m, d.VertexLabels);
            return new BsSegmentation
            {
                MeshId = d.MeshId, Triangles = tl.Length, TriangleLabels = ToothSegmentation.EncodeLabels(tl), Teeth = d.Teeth, Upper = d.Upper,
                Occlusal = new double[] { d.Occlusal.X, d.Occlusal.Y, d.Occlusal.Z }, Anterior = new double[] { d.Anterior.X, d.Anterior.Y, d.Anterior.Z }
            };
        }

        public SegmentationData ToData(TriMesh m)
        {
            if (m.T.Count / 3 != Triangles) throw new InvalidOperationException("La segmentación guardada no corresponde a esta malla.");
            var tl = ToothSegmentation.DecodeLabels(TriangleLabels, Triangles);
            return new SegmentationData
            {
                MeshId = MeshId, VertexLabels = ToothSegmentation.ToVertexLabels(m, tl), Teeth = Teeth ?? new List<ToothInfo>(), Upper = Upper,
                Occlusal = new Vector3((float)Occlusal[0], (float)Occlusal[1], (float)Occlusal[2]), Anterior = new Vector3((float)Anterior[0], (float)Anterior[1], (float)Anterior[2])
            };
        }
    }
}
