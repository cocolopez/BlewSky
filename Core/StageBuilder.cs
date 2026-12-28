using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public sealed class StageModelResult
    {
        public TriMesh Mesh;
        public MeshStats Stats;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>Línea de recorte aproximada del alineador: sigue el margen gingival por vestibular y por lingual, un poco más abajo, con escotes para los elásticos.</summary>
    public static class TrimLine
    {
        public static List<Vector3> Build(SetupEngine eng, IDictionary<int, ToothMove> poses, double offsetMm, IList<ElasticCutSpec> cuts)
        {
            var occ = eng.Occlusal;
            var up = Vector3.Normalize(eng.Frame.Up); var ant = Vector3.Normalize(eng.Frame.Anterior - up * Vector3.Dot(eng.Frame.Anterior, up)); var right = Vector3.Normalize(Vector3.Cross(ant, up));
            var vest = new List<Tuple<double, Vector3>>(); var ling = new List<Tuple<double, Vector3>>();
            var cs = eng.Teeth.Select(t => t.Frame.Center).ToList(); if (cs.Count == 0) return new List<Vector3>();
            var c0 = Vector3.Zero; foreach (var c in cs) c0 += c; c0 /= cs.Count;
            foreach (var t in eng.Teeth)
            {
                if (t.Margin.Length == 0) continue;
                ToothMove mv; if (!poses.TryGetValue(t.Fdi, out mv)) mv = new ToothMove();
                var M = ToothMotion.Matrix(t.Frame, mv);
                var cen = Vector3.Transform(t.Frame.Center, M); var vn = Vector3.Normalize(Vector3.TransformNormal(t.Frame.Vestibular, M)); var mes = Vector3.Normalize(Vector3.TransformNormal(t.Frame.Mesial, M));
                foreach (var q0 in t.Margin)
                {
                    var p = Vector3.Transform(q0, M) - occ * (float)offsetMm;
                    bool isVest = Vector3.Dot(p - cen, vn) >= 0;
                    var dd = p - c0; double key = Math.Atan2(Vector3.Dot(dd, right), Vector3.Dot(dd, ant));
                    (isVest ? vest : ling).Add(Tuple.Create(key, p));
                }
            }
            Func<List<Tuple<double, Vector3>>, List<Vector3>> line = l =>
            {
                var ord = l.OrderByDescending(x => x.Item1).Select(x => x.Item2).ToList();
                var thin = new List<Vector3>(); foreach (var p in ord) if (thin.Count == 0 || Vector3.Distance(thin[thin.Count - 1], p) > 0.6f) thin.Add(p);
                return Sweep.Smooth(thin, false, 3, 2);
            };
            var v = line(vest); var lg = line(ling);
            lg.Reverse();
            var res = new List<Vector3>(v); res.AddRange(lg);
            if (res.Count < 6) return new List<Vector3>();
            res = Sweep.Smooth(res, true, 2, 1);
            // escotes para elásticos (después de suavizar, para que se conserve la profundidad): baja la línea del lado vestibular junto al diente
            if (cuts != null)
                foreach (var spec in cuts)
                {
                    var t = eng.Teeth.FirstOrDefault(x => x.Fdi == spec.Fdi); if (t == null) continue;
                    ToothMove mv; if (!poses.TryGetValue(t.Fdi, out mv)) mv = new ToothMove();
                    var M = ToothMotion.Matrix(t.Frame, mv);
                    var cen = Vector3.Transform(t.Frame.Center, M); var vn = Vector3.Normalize(Vector3.TransformNormal(t.Frame.Vestibular, M)); var mes = Vector3.Normalize(Vector3.TransformNormal(t.Frame.Mesial, M));
                    for (int i = 0; i < res.Count; i++)
                    {
                        var p = res[i]; var rel = p - cen;
                        if (Vector3.Dot(rel, vn) < 0 || rel.Length() > t.VlWidth + t.MdWidth) continue;
                        double d = Math.Abs(Vector3.Dot(rel, mes) - spec.OffsetMm);
                        if (d < spec.WidthMm / 2) res[i] = p - occ * (float)(spec.DepthMm * 0.5 * (1 + Math.Cos(Math.PI * d / (spec.WidthMm / 2))));
                    }
                }
            return res;
        }
    }

    /// <summary>Arma el modelo de una etapa: dientes en su posición, attachments, encía deformada, base plana, etiqueta, línea de recorte y (opcional) hueco.</summary>
    public static class StageBuilder
    {
        public static string LabelText(OutputSettings o, bool upper, int stage, int total)
        {
            string who = string.IsNullOrWhiteSpace(o.PatientLabel) ? "" : o.PatientLabel.Trim() + " ";
            return who + (upper ? "SUP " : "INF ") + stage.ToString("00") + "/" + total.ToString("00");
        }

        public static StageModelResult Build(SetupEngine eng, SetupData data, int stage, int totalStages, IDictionary<int, ToothMove> poses, OutputSettings o)
        {
            var res = new StageModelResult();
            var occ = eng.Occlusal; var down = -occ;
            var up = Vector3.Normalize(eng.Frame.Up); var ant = Vector3.Normalize(eng.Frame.Anterior - up * Vector3.Dot(eng.Frame.Anterior, up));
            var adds = new List<TriMesh>(); var subs = new List<TriMesh>();
            foreach (var t in eng.Teeth)
            {
                ToothMove mv; if (!poses.TryGetValue(t.Fdi, out mv)) mv = new ToothMove();
                adds.Add(eng.Posed(t, mv, stage >= data.IprStage ? data.Ipr : null));
            }
            if (o.IncludeAttachments && stage >= data.AttachmentsFromStage)
                foreach (var spec in data.Attachments)
                {
                    var t = eng.Tooth(spec.Fdi); if (t == null) continue;
                    var a = AttachmentLibrary.Place(t, spec);
                    if (a == null) { res.Warnings.Add("No se pudo colocar el attachment del diente " + spec.Fdi + "."); continue; }
                    ToothMove mv; if (!poses.TryGetValue(t.Fdi, out mv)) mv = new ToothMove();
                    adds.Add(mv.IsZero ? a : MeshOps.Transform(a, ToothMotion.Matrix(t.Frame, mv)));
                }
            var gum = o.DeformGum ? GumDeformer.Deform(eng.Gum, eng.Teeth, poses) : eng.Gum;
            double extra = o.FlatBase ? Math.Max(0.5, o.BaseThicknessMm) : 0.3;
            var closed = MeshOps.CloseBase(gum, down, extra);
            closed = MeshOps.FillHoles(closed, 0, false, 0);          // los huecos de los dientes (quedan tapados por los sólidos de los dientes)
            adds.Insert(0, closed);

            // nivel del plano de la base y centro de la arcada, para colocar la etiqueta
            float dmax = float.MinValue; foreach (var v in gum.V) dmax = Math.Max(dmax, Vector3.Dot(v, down));
            float level = dmax + (float)extra;
            Vector3 mn, mx; MeshOps.Bounds(gum, out mn, out mx);
            var center = (mn + mx) / 2; center -= down * (Vector3.Dot(center, down) - level);
            var rightAx = Vector3.Normalize(Vector3.Cross(ant, up));
            double extentX = Math.Abs(Vector3.Dot(mx - mn, rightAx)) * 0.85;                // ancho disponible para el texto: el ancho de la base
            if (o.Label)
            {
                string text = LabelText(o, eng.Upper, stage, totalStages);
                double fit = extentX / Math.Max(8, LabelMaker.Normalize(text).Length * 6);
                double pixel = Math.Min(0.5, Math.Max(0.25, fit));
                double minPixel = 1.8 * Math.Max(0.1, o.VoxelMm);                    // los trazos tienen que medir al menos ~3 vóxeles
                if (o.Unite && pixel < minPixel) { if (fit >= minPixel) pixel = minPixel; else res.Warnings.Add("La etiqueta es demasiado chica para un vóxel de " + o.VoxelMm.ToString("0.00") + " mm: puede salir con defectos. Usá un texto más corto o un vóxel más fino."); }
                if (o.LabelMode == LabelMode.Bajorrelieve)
                    subs.Add(LabelMaker.Place(text, pixel, 0.3, center, ant, down, 0.8));
                else
                {
                    double hPix = Math.Min(pixel, 0.8 * extra / 7.0);
                    var post = center + (-ant) * (float)(Math.Abs(Vector3.Dot(mx - mn, ant)) / 2) - down * (float)(extra / 2);
                    adds.Add(LabelMaker.Place(text, hPix, 0.8, post, up, -ant, 1.5));
                    res.Warnings.Add("Etiqueta en relieve sobre la cara posterior: puede quedar parcialmente enterrada si el borde de la base es curvo. Revisala.");
                }
            }
            if (o.TrimLine)
            {
                var line = TrimLine.Build(eng, poses, o.TrimOffsetMm, data.ElasticCuts);
                if (line.Count > 5) subs.Add(Sweep.Ribbon(line, true, Math.Max(0.6, 3 * o.VoxelMm), 0.8, occ));
                else res.Warnings.Add("No se pudo trazar la línea de recorte (faltan los márgenes de los dientes).");
            }
            TriMesh mesh;
            if (o.Unite)
            {
                mesh = MeshOps.BooleanMany(adds, subs, Math.Max(0.1, o.VoxelMm), 30000000, 1);
                mesh = MeshOps.RepairNonManifold(mesh);
            }
            else
            {
                mesh = MeshOps.Merge(adds);
                if (subs.Count > 0) res.Warnings.Add("Sin unir las piezas no se pueden restar la etiqueta ni la línea de recorte: activá \"unir en un solo sólido\".");
            }
            if (o.Hollow)
            {
                if (!MeshOps.Analyze(mesh).Watertight) res.Warnings.Add("El modelo no quedó hermético: no se pudo vaciar.");
                else
                {
                    try { mesh = MeshOps.Hollow(mesh, Math.Max(1.0, o.WallMm), Math.Max(0.2, o.VoxelMm)); }
                    catch (Exception ex) { res.Warnings.Add("No se pudo vaciar el modelo: " + ex.Message); }
                }
            }
            res.Mesh = mesh; res.Stats = MeshOps.Analyze(mesh);
            if (o.Unite && !res.Stats.Watertight) res.Warnings.Add("El modelo de la etapa " + stage + " no quedó perfectamente cerrado (" + res.Stats.NonManifoldEdges + " aristas problemáticas): revisalo antes de imprimir.");
            return res;
        }
    }

    /// <summary>Retenedores: removible (cáscara fina sobre la posición final) y fijo (alambre lingual con parches de resina).</summary>
    public static class Retainers
    {
        /// <summary>Cáscara fina que cubre los dientes en su posición final, recortada en la línea de recorte.</summary>
        public static SplintResult RemovableShell(SetupEngine eng, SetupData data, IDictionary<int, ToothMove> finalPoses, OutputSettings o, double thickness, double gap, double voxel)
        {
            var gum = o.DeformGum ? GumDeformer.Deform(eng.Gum, eng.Teeth, finalPoses) : eng.Gum;
            var parts = new List<TriMesh> { gum };
            foreach (var t in eng.Teeth) { ToothMove mv; if (!finalPoses.TryGetValue(t.Fdi, out mv)) mv = new ToothMove(); parts.Add(eng.Posed(t, mv, data.Ipr)); }
            var arch = MeshOps.Merge(parts);
            var line = TrimLine.Build(eng, finalPoses, o.TrimOffsetMm, null);
            if (line.Count < 6) throw new InvalidOperationException("No se pudo trazar el borde del retenedor (faltan los márgenes de los dientes).");
            var sp = new SplintParams { Removal = eng.Occlusal, Thickness = thickness, Gap = gap, Voxel = voxel, Cell = Math.Min(voxel, 0.12), Border = SplintBorder.Festoneado, Coverage = SplintCoverage.Herradura, Occlusal = SplintOcclusal.SeguirAnatomia };
            return MeshOps.BuildSplint(arch, line, (TriMesh)null, sp);
        }

        public sealed class FixedRetainer { public TriMesh Wire, Pads; public List<Vector3> Path = new List<Vector3>(); public List<string> Notes = new List<string>(); }

        /// <summary>
        /// Alambre lingual entre dos dientes (por ejemplo canino a canino) con un parche de resina en cada diente. Es una REFERENCIA de forma y posición:
        /// no es un dispositivo de fabricación ni reemplaza el doblado clínico del alambre.
        /// </summary>
        public static FixedRetainer FixedWire(SetupEngine eng, IDictionary<int, ToothMove> finalPoses, int fdiFrom, int fdiTo, double wireDia, double padRadius)
        {
            var res = new FixedRetainer();
            var c0 = Vector3.Zero; foreach (var t in eng.Teeth) c0 += t.Frame.Center; if (eng.Teeth.Count > 0) c0 /= eng.Teeth.Count;
            var up = Vector3.Normalize(eng.Frame.Up); var ant = Vector3.Normalize(eng.Frame.Anterior - up * Vector3.Dot(eng.Frame.Anterior, up)); var right = Vector3.Normalize(Vector3.Cross(ant, up));
            var sel = eng.Teeth.Where(t => Between(t.Fdi, fdiFrom, fdiTo)).OrderByDescending(t => { var d = t.Frame.Center - c0; return Math.Atan2(Vector3.Dot(d, right), Vector3.Dot(d, ant)); }).ToList();
            if (sel.Count < 2) { res.Notes.Add("Hacen falta al menos 2 dientes entre el " + fdiFrom + " y el " + fdiTo + "."); return res; }
            var pads = new List<TriMesh>();
            foreach (var t in sel)
            {
                ToothMove mv; if (!finalPoses.TryGetValue(t.Fdi, out mv)) mv = new ToothMove();
                var M = ToothMotion.Matrix(t.Frame, mv);
                var cen = Vector3.Transform(t.Frame.Center, M); var vn = Vector3.Normalize(Vector3.TransformNormal(t.Frame.Vestibular, M)); var ln = Vector3.Normalize(Vector3.TransformNormal(t.Frame.Long, M));
                var p = cen - vn * (float)(t.VlWidth * 0.5 * 0.85) - ln * (float)(t.Height * 0.12);     // cara lingual, cerca del cíngulo
                res.Path.Add(p);
                pads.Add(MeshPrims.Sphere(p, (float)padRadius, 20, 10));
            }
            var path = Sweep.Smooth(res.Path, false, 1, 1);
            res.Wire = Sweep.Tube(path, false, wireDia / 2, eng.Occlusal);
            res.Pads = MeshOps.Merge(pads);
            return res;
        }

        static bool Between(int fdi, int a, int b)
        {
            if (fdi / 10 == a / 10 && fdi / 10 == b / 10) return fdi >= Math.Min(a, b) && fdi <= Math.Max(a, b);
            // de un cuadrante al otro (por ejemplo 13 → 23): se incluyen los dientes 1..n de cada cuadrante, hasta el número indicado
            int qa = a / 10, qb = b / 10, q = fdi / 10, n = fdi % 10;
            if (q == qa) return n <= a % 10; if (q == qb) return n <= b % 10; return false;
        }
    }
}
