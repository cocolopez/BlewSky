using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Perfil de impresión genérico (sin integración con marcas).</summary>
    public sealed class PrintProfile
    {
        public string Name { get; set; } = "Resina 50 µm";
        public double Layer { get; set; } = 0.05;
        public double TiltX { get; set; }
        public double TiltY { get; set; }
        public bool Supports { get; set; }
        public double Spacing { get; set; } = 4;
        public double SupportDiameter { get; set; } = 0.8;
        public double Lift { get; set; } = 5;
    }

    public static class PrintPrep
    {
        /// <summary>Orienta la pieza, la apoya en Z=0 y, si se pide, la eleva y agrega columnas bajo los puntos más bajos.</summary>
        public static TriMesh Prepare(TriMesh m, PrintProfile p)
        {
            const float rad = (float)(Math.PI / 180);
            var turn = Matrix4x4.CreateRotationX((float)p.TiltX * rad) * Matrix4x4.CreateRotationY((float)p.TiltY * rad);
            var v = m.V.Select(q => Vector3.Transform(q, turn)).ToList();
            float low = v.Min(q => q.Z), lift = p.Supports ? (float)p.Lift : 0;
            var r = new TriMesh();
            r.V.AddRange(v.Select(q => q - new Vector3(0, 0, low - lift))); r.T.AddRange(m.T);
            if (!p.Supports) return r;
            float cell = (float)Math.Max(1, p.Spacing);
            var lowest = new Dictionary<(int, int), Vector3>();
            foreach (var q in r.V)
            {
                var key = ((int)Math.Floor(q.X / cell), (int)Math.Floor(q.Y / cell));
                Vector3 old;
                if (!lowest.TryGetValue(key, out old) || q.Z < old.Z) lowest[key] = q;
            }
            float d = (float)p.SupportDiameter / 2;
            var parts = new List<TriMesh> { r };
            foreach (var top in lowest.Values)
                parts.Add(Ibt.Box(new Vector3(top.X - d, top.Y - d, 0), new Vector3(top.X + d, top.Y + d, top.Z + 0.2f)));
            return MeshOps.Merge(parts.ToArray());
        }
    }
}
