using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;

namespace ImplantPlan
{
    public static partial class MeshOps
    {
        /// <summary>Punto más cercano de un triángulo a p (Ericson).</summary>
        static Vector3 ClosestPointOnTri(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            var ab = b - a; var ac = c - a; var ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0 && d2 <= 0) return a;
            var bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0 && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0 && d1 >= 0 && d3 <= 0) return a + ab * (d1 / (d1 - d3));
            var cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0 && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0 && d2 >= 0 && d6 <= 0) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float denom = 1f / (va + vb + vc);
            return a + ab * (vb * denom) + ac * (vc * denom);
        }

        /// <summary>
        /// Cuánto se meten los vértices de A dentro del sólido cerrado B (mm). Devuelve la mayor profundidad; 'inside' = cantidad de vértices adentro.
        /// B debe ser cerrado y con las normales hacia afuera.
        /// </summary>
        public static double PenetrationDepth(TriMesh a, TriMesh b, out int inside, out Vector3 deepestPoint)
        {
            inside = 0; deepestPoint = Vector3.Zero;
            Vector3 bmn, bmx; if (!Bounds(b, out bmn, out bmx) || a.V.Count == 0) return 0;
            float cs = 1.5f;
            var cells = new Dictionary<long, List<int>>(LongKeyComparer.I);
            Func<int, int, int, long> key = (x, y, z) => ((long)(x + 4096) * 8209L + (y + 4096)) * 8219L + (z + 4096);
            for (int t = 0; t + 2 < b.T.Count; t += 3)
            {
                var lo = Vector3.Min(b.V[b.T[t]], Vector3.Min(b.V[b.T[t + 1]], b.V[b.T[t + 2]]));
                var hi = Vector3.Max(b.V[b.T[t]], Vector3.Max(b.V[b.T[t + 1]], b.V[b.T[t + 2]]));
                for (int z = (int)Math.Floor((lo.Z - bmn.Z) / cs); z <= (int)Math.Floor((hi.Z - bmn.Z) / cs); z++)
                    for (int y = (int)Math.Floor((lo.Y - bmn.Y) / cs); y <= (int)Math.Floor((hi.Y - bmn.Y) / cs); y++)
                        for (int x = (int)Math.Floor((lo.X - bmn.X) / cs); x <= (int)Math.Floor((hi.X - bmn.X) / cs); x++)
                        {
                            List<int> l; long k = key(x, y, z);
                            if (!cells.TryGetValue(k, out l)) { l = new List<int>(); cells[k] = l; }
                            l.Add(t);
                        }
            }
            double best = 0; Vector3 bp = Vector3.Zero; int cnt = 0; object gate = new object();
            Parallel.For(0, a.V.Count, vi =>
            {
                var p = a.V[vi];
                if (p.X < bmn.X - 0.01f || p.Y < bmn.Y - 0.01f || p.Z < bmn.Z - 0.01f || p.X > bmx.X + 0.01f || p.Y > bmx.Y + 0.01f || p.Z > bmx.Z + 0.01f) return;
                int cx = (int)Math.Floor((p.X - bmn.X) / cs), cy = (int)Math.Floor((p.Y - bmn.Y) / cs), cz = (int)Math.Floor((p.Z - bmn.Z) / cs);
                float bd = float.MaxValue; Vector3 bcp = Vector3.Zero, bn = Vector3.Zero;
                for (int r = 1; r <= 2; r++)
                {
                    for (int dz = -r; dz <= r; dz++) for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++)
                    {
                        List<int> l;
                        if (!cells.TryGetValue(key(cx + dx, cy + dy, cz + dz), out l)) continue;
                        foreach (int t in l)
                        {
                            var A = b.V[b.T[t]]; var B = b.V[b.T[t + 1]]; var C = b.V[b.T[t + 2]];
                            var cp = ClosestPointOnTri(p, A, B, C); float d2 = Vector3.DistanceSquared(p, cp);
                            if (d2 < bd) { bd = d2; bcp = cp; bn = Vector3.Cross(B - A, C - A); }
                        }
                    }
                    if (bd < float.MaxValue) break;
                }
                if (bd == float.MaxValue) return;
                if (Vector3.Dot(p - bcp, bn) < 0)
                {
                    double depth = Math.Sqrt(bd);
                    lock (gate) { cnt++; if (depth > best) { best = depth; bp = p; } }
                }
            });
            inside = cnt; deepestPoint = bp;
            return best;
        }
    }

    /// <summary>Un diente del setup: sólido cerrado en la posición inicial, sus ejes locales, medidas y puntos del margen gingival.</summary>
    public sealed class SetupTooth
    {
        public int Fdi, Label;
        public TriMesh Solid;
        /// <summary>Versión con menos triángulos para controlar colisiones rápido mientras se mueven los dientes.</summary>
        public TriMesh Coarse;
        public ToothFrame Frame;
        public double MdWidth, VlWidth, Height;
        public Vector3 Tip, MarginCenter;
        public Vector3[] Margin = new Vector3[0];
    }

    public sealed class ContactInfo
    {
        public SetupTooth A, B;
        public string Key { get { return Math.Min(A.Fdi, B.Fdi) + "-" + Math.Max(A.Fdi, B.Fdi); } }
        public double Gap;                     // distancia entre centros menos la suma de semianchos (en la posición inicial)
    }

    /// <summary>Datos del setup que se guardan en el proyecto (los dientes salen de la segmentación).</summary>
    public sealed class SetupData
    {
        public Dictionary<int, ToothMove> Moves { get; set; } = new Dictionary<int, ToothMove>();
        public Dictionary<string, double> Ipr { get; set; } = new Dictionary<string, double>();
        public double RootDepth { get; set; }
        public double MaxIprPerContact { get; set; } = 0.5;
        /// <summary>Desde qué etapa los modelos llevan el desgaste interproximal.</summary>
        public int IprStage { get; set; } = 1;
        /// <summary>Desde qué etapa los modelos llevan los attachments (la 0 es la posición inicial).</summary>
        public int AttachmentsFromStage { get; set; } = 1;
        public List<AttachmentSpec> Attachments { get; set; } = new List<AttachmentSpec>();
        public List<ElasticCutSpec> ElasticCuts { get; set; } = new List<ElasticCutSpec>();
        /// <summary>Posiciones intermedias fijadas a mano para el plan de etapas.</summary>
        public List<Keyframe> Keyframes { get; set; } = new List<Keyframe>();
        public StagePlanSettings Staging { get; set; } = new StagePlanSettings();
        public OutputSettings Output { get; set; } = new OutputSettings();
        public List<BracketPlacement> Brackets { get; set; } = new List<BracketPlacement>();
        public ToothMove GetMove(int fdi) { ToothMove m; return Moves.TryGetValue(fdi, out m) ? m : new ToothMove(); }
        public void SetMove(int fdi, ToothMove m) { Moves[fdi] = m; }
    }

    /// <summary>Motor del setup: dientes de una arcada, vecinos, colisiones, IPR y espacio.</summary>
    public sealed class SetupEngine
    {
        public readonly List<SetupTooth> Teeth;
        public readonly TriMesh Gum;
        public readonly bool Upper;
        public readonly OcclusalFrame Frame;

        public SetupEngine(List<SetupTooth> teeth, TriMesh gum, bool upper, OcclusalFrame frame)
        {
            Teeth = teeth; Gum = gum; Upper = upper; Frame = frame;
        }

        public SetupTooth Tooth(int fdi) { return Teeth.FirstOrDefault(t => t.Fdi == fdi); }

        /// <summary>Hacia dónde mira la cara de masticación de esta arcada (de la raíz hacia la corona).</summary>
        public Vector3 Occlusal { get { var up = Vector3.Normalize(Frame.Up); return Upper ? -up : up; } }

        /// <summary>Arma el motor desde una arcada segmentada y numerada: cada diente numerado pasa a sólido cerrado y la encía queda aparte.</summary>
        public static SetupEngine FromSegmentation(TriMesh mesh, SegmentationData seg, OcclusalFrame frame)
        {
            var g = new MeshGraph(mesh);
            var info = seg.Teeth.Where(t => t.Fdi > 0).ToList();
            var right = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(frame.Anterior), Vector3.Normalize(frame.Up)));
            var c = Vector3.Zero; int n = 0;
            foreach (var t in info)
            {
                var sum = Vector3.Zero; int k = 0;
                for (int i = 0; i < seg.VertexLabels.Length; i++) if (seg.VertexLabels[i] == t.Label) { sum += mesh.V[i]; k++; }
                if (k > 0) { c += sum / k; n++; }
            }
            if (n > 0) c /= n;
            var teeth = new List<SetupTooth>();
            foreach (var t in info)
            {
                var m = ToothSegmentation.Measure(g, seg.VertexLabels, t.Label, seg.Occlusal, c);
                if (m.Vertices < 20) continue;
                var solid = ToothSegmentation.ToothMesh(mesh, seg.VertexLabels, t.Label, true, seg.Occlusal);
                if (solid.T.Count == 0) continue;
                int fl; solid = MeshOps.OrientConsistently(solid, out fl);
                var coarse = solid.T.Count > 6000 ? MeshOps.Decimate(solid, 2500) : solid;
                var margin = new List<Vector3>();
                for (int v = 0; v < seg.VertexLabels.Length; v++)
                {
                    if (seg.VertexLabels[v] != t.Label) continue;
                    for (int i = g.Start[v]; i < g.Start[v + 1]; i++) if (seg.VertexLabels[g.Nb[i]] == 0) { margin.Add(mesh.V[v]); break; }     // solo el límite con la encía, no los contactos con los dientes vecinos
                }
                teeth.Add(new SetupTooth
                {
                    Fdi = t.Fdi, Label = t.Label, Solid = solid, Coarse = coarse, Frame = ToothFrame.From(m, t.Fdi, right), MdWidth = m.MdWidth, VlWidth = m.VlWidth, Height = m.Height,
                    Tip = m.Tip, MarginCenter = m.MarginCenter, Margin = margin.ToArray()
                });
            }
            var gumMesh = ToothSegmentation.ToothMesh(mesh, seg.VertexLabels, 0, false, seg.Occlusal);
            return new SetupEngine(teeth, gumMesh, seg.Upper, frame);
        }

        // =====================================================================
        //  Posición de los dientes
        // =====================================================================
        public TriMesh Posed(SetupTooth t, ToothMove mv, IDictionary<string, double> ipr = null, bool coarse = false)
        {
            var solid = ipr == null ? (coarse ? t.Coarse ?? t.Solid : t.Solid) : WithIpr(t, ipr, coarse);
            return mv == null || mv.IsZero ? solid : MeshOps.Transform(solid, ToothMotion.Matrix(t.Frame, mv));
        }

        public OrthoTooth PosedMeasure(SetupTooth t, ToothMove mv, double iprShare)
        {
            var M = ToothMotion.Matrix(t.Frame, mv ?? new ToothMove());
            return new OrthoTooth { Fdi = t.Fdi, Label = t.Label, Center = Vector3.Transform(t.Frame.Center, M), Tip = Vector3.Transform(t.Tip, M), MdWidth = Math.Max(0.1, t.MdWidth - iprShare), VlWidth = t.VlWidth, Height = t.Height };
        }

        // =====================================================================
        //  Vecinos, IPR y colisiones
        // =====================================================================
        /// <summary>Contactos entre dientes vecinos de la arcada (por orden en la arcada; no se unen dientes con un hueco grande).</summary>
        public List<ContactInfo> Contacts()
        {
            var res = new List<ContactInfo>();
            if (Teeth.Count < 2) return res;
            var c0 = Vector3.Zero; foreach (var t in Teeth) c0 += t.Frame.Center; c0 /= Teeth.Count;
            var up = Vector3.Normalize(Frame.Up); var ant = Vector3.Normalize(Frame.Anterior - up * Vector3.Dot(Frame.Anterior, up)); var right = Vector3.Normalize(Vector3.Cross(ant, up));
            var ordered = Teeth.OrderByDescending(t => { var d = t.Frame.Center - c0; return Math.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, ant)); }).ToList();
            for (int i = 0; i + 1 < ordered.Count; i++)
            {
                var a = ordered[i]; var b = ordered[i + 1];
                var d = b.Frame.Center - a.Frame.Center; d -= up * Vector3.Dot(d, up);
                double gap = d.Length() - (a.MdWidth + b.MdWidth) / 2;
                if (gap > 0.6 * (a.MdWidth + b.MdWidth) / 2) continue;       // hay un hueco grande (ausencia): no son vecinos
                res.Add(new ContactInfo { A = a, B = b, Gap = gap });
            }
            return res;
        }

        /// <summary>Números FDI ordenados por la arcada (de la derecha a la izquierda del paciente).</summary>
        public List<int> ArchOrder()
        {
            if (Teeth.Count == 0) return new List<int>();
            var c0 = Vector3.Zero; foreach (var t in Teeth) c0 += t.Frame.Center; c0 /= Teeth.Count;
            var up = Vector3.Normalize(Frame.Up); var ant = Vector3.Normalize(Frame.Anterior - up * Vector3.Dot(Frame.Anterior, up)); var right = Vector3.Normalize(Vector3.Cross(ant, up));
            return Teeth.OrderByDescending(t => { var d = t.Frame.Center - c0; return Math.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, ant)); }).Select(t => t.Fdi).ToList();
        }

        /// <summary>Dirección (en el plano oclusal) desde 'from' hacia 'to'.</summary>
        Vector3 TowardDir(SetupTooth from, SetupTooth to)
        {
            var up = Vector3.Normalize(Frame.Up);
            var d = to.Frame.Center - from.Frame.Center; d -= up * Vector3.Dot(d, up);
            return d.Length() < 1e-6f ? from.Frame.Mesial : Vector3.Normalize(d);
        }

        /// <summary>Reducción interproximal: en cada contacto se saca ipr/2 de cada diente con un corte plano en la cara de contacto.</summary>
        public TriMesh WithIpr(SetupTooth t, IDictionary<string, double> ipr, bool coarse = false)
        {
            var cur = coarse ? t.Coarse ?? t.Solid : t.Solid;
            foreach (var c in Contacts())
            {
                if (c.A != t && c.B != t) continue;
                double amount; if (!ipr.TryGetValue(c.Key, out amount) || amount <= 1e-6) continue;
                var other = c.A == t ? c.B : c.A;
                var d = TowardDir(t, other);
                float ext = float.MinValue; foreach (var v in cur.V) ext = Math.Max(ext, Vector3.Dot(v, d));
                cur = MeshOps.ClipPlane(cur, d * (ext - (float)(amount / 2)), -d, true);
            }
            return cur;
        }

        /// <summary>Avisos de IPR: más del máximo por contacto o en contactos que no existen.</summary>
        public List<string> ValidateIpr(IDictionary<string, double> ipr, double maxPerContact)
        {
            var w = new List<string>(); var keys = new HashSet<string>(Contacts().Select(c => c.Key));
            foreach (var kv in ipr)
            {
                if (kv.Value <= 1e-6) continue;
                if (!keys.Contains(kv.Key)) w.Add("IPR en " + kv.Key + ": esos dientes no son vecinos.");
                else if (kv.Value > maxPerContact + 1e-9) w.Add("IPR en " + kv.Key + ": " + kv.Value.ToString("0.00") + " mm supera el máximo por contacto (" + maxPerContact.ToString("0.00") + " mm).");
            }
            return w;
        }

        public sealed class Overlap { public string Key; public double Depth; public int Vertices; public Vector3 Point; }

        /// <summary>Superposición entre dientes vecinos en las posiciones dadas (mm): es lo que haría falta desgastar o dejar de mover.</summary>
        public List<Overlap> Overlaps(IDictionary<int, ToothMove> moves, IDictionary<string, double> ipr = null)
        {
            var res = new List<Overlap>();
            foreach (var c in Contacts())
            {
                ToothMove ma, mb; if (moves == null || !moves.TryGetValue(c.A.Fdi, out ma)) ma = new ToothMove(); if (moves == null || !moves.TryGetValue(c.B.Fdi, out mb)) mb = new ToothMove();
                var A = Posed(c.A, ma, ipr, true); var B = Posed(c.B, mb, ipr, true);
                int n1, n2; Vector3 p1, p2;
                double d1 = MeshOps.PenetrationDepth(A, B, out n1, out p1), d2 = MeshOps.PenetrationDepth(B, A, out n2, out p2);
                res.Add(new Overlap { Key = c.Key, Depth = Math.Max(d1, d2), Vertices = n1 + n2, Point = d1 >= d2 ? p1 : p2 });
            }
            return res;
        }

        // =====================================================================
        //  Barra de espacio
        // =====================================================================
        /// <summary>Espacio disponible, requerido y discrepancia con el setup actual (los desgastes reducen el ancho de cada diente).</summary>
        public SpaceAnalysis SpaceBar(IDictionary<int, ToothMove> moves, IDictionary<string, double> ipr)
        {
            var share = new Dictionary<int, double>();
            if (ipr != null)
                foreach (var c in Contacts())
                {
                    double a; if (!ipr.TryGetValue(c.Key, out a) || a <= 0) continue;
                    double x; share.TryGetValue(c.A.Fdi, out x); share[c.A.Fdi] = x + a / 2;
                    share.TryGetValue(c.B.Fdi, out x); share[c.B.Fdi] = x + a / 2;
                }
            var list = Teeth.Select(t => { ToothMove mv; if (moves == null || !moves.TryGetValue(t.Fdi, out mv)) mv = null; double s; share.TryGetValue(t.Fdi, out s); return PosedMeasure(t, mv, s); }).ToList();
            return OrthoAnalyzer.SpaceBar(list, Upper, Frame);
        }
    }
}
