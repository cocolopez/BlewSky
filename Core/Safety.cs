using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    public enum Severity { Ok = 0, Yellow = 1, Red = 2 }
    public enum WarnKind { ImplanteImplante, ImplanteNervio, ImplanteHueso, ImplanteCavidad }

    /// <summary>Implante simplificado para los cálculos de seguridad (eje cabeza → ápice).</summary>
    public struct PlanImplant
    {
        public string Name;
        public Vector3 Head, Dir;     // Dir unitaria, de la plataforma hacia el ápice
        public float Dia, Len;
        public Vector3 Apex { get { return Head + Dir * Len; } }
    }

    public sealed class SafetyWarning
    {
        public WarnKind Kind;
        public Severity Severity;
        public int Implant = -1, Other = -1;
        public double Value;
        public string Message = "";
        public override string ToString() { return (Severity == Severity.Red ? "🔴 " : "🟡 ") + Message; }
    }

    /// <summary>Distancias de aviso (mm). Rojo = no recomendable / invade; amarillo = zona de precaución. Todas configurables.</summary>
    public sealed class SafetySettings
    {
        public double NerveRedMm = 2.0, NerveYellowMm = 3.0;          // distancia entre bordes implante–conducto
        public double ImplantRedMm = 1.5, ImplantYellowMm = 3.0;      // distancia entre bordes implante–implante
        public double BoneRedMm = 0.5, BoneYellowMm = 1.5;            // espesor de pared ósea (cortical) alrededor del implante
        public double CavityRedMm = 0.0, CavityYellowMm = 1.0;        // distancia al seno / fosa nasal
        public double BoneThresholdHu = 200;                          // por debajo de este valor se considera que ya no hay hueso
        public bool CheckBone = true, CheckCavities = true;
    }

    public sealed class SafetyReport
    {
        public List<SafetyWarning> Warnings = new List<SafetyWarning>();
        public Severity[] PerImplant = new Severity[0];
        public Severity Worst { get { return Warnings.Count == 0 ? Severity.Ok : Warnings.Max(w => w.Severity); } }
        /// <summary>Firma para saber si cambió algo que haya que volver a dibujar.</summary>
        public string ColorSignature { get { return string.Join("", PerImplant.Select(s => ((int)s).ToString())); } }
    }

    /// <summary>
    /// Controla en cada cambio del plan: implante–implante, implante–nervio, implante–límite óseo (espesor de la pared ósea medida en el volumen)
    /// e implante–seno / fosa nasal. Es una ayuda: el profesional verifica siempre.
    /// </summary>
    public static class SafetyChecker
    {
        static float SegSeg(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            var d1 = q1 - p1; var d2 = q2 - p2; var r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            const float eps = 1e-9f;
            if (a <= eps && e <= eps) { s = 0; t = 0; }
            else if (a <= eps) { s = 0; t = Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= eps) { t = 0; s = Clamp01(-c / a); }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > eps ? Clamp01((b * f - c * e) / denom) : 0;
                    t = (b * s + f) / e;
                    if (t < 0) { t = 0; s = Clamp01(-c / a); }
                    else if (t > 1) { t = 1; s = Clamp01((b - c) / a); }
                }
            }
            return Vector3.Distance(p1 + d1 * s, p2 + d2 * t);
        }
        static float Clamp01(float v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }

        static Severity Grade(double value, double red, double yellow)
        {
            return value < red ? Severity.Red : (value < yellow ? Severity.Yellow : Severity.Ok);
        }

        /// <param name="hu">Muestreo del volumen en mm (devuelve HU). Puede ser null.</param>
        /// <param name="archCenter">Centro del arco (para decir vestibular / lingual). Puede ser null.</param>
        public static SafetyReport Check(IList<PlanImplant> imps, IList<Vector3> nerve, double nerveDia, SafetySettings s,
                                         Func<Vector3, float> hu, IList<CavityMask> cavities, Vector3? archCenter, ReductionPlane? reduction = null)
        {
            var rep = new SafetyReport { PerImplant = new Severity[imps.Count] };
            Action<SafetyWarning> add = w =>
            {
                rep.Warnings.Add(w);
                if (w.Implant >= 0 && w.Implant < rep.PerImplant.Length && w.Severity > rep.PerImplant[w.Implant]) rep.PerImplant[w.Implant] = w.Severity;
                if (w.Other >= 0 && w.Other < rep.PerImplant.Length && w.Severity > rep.PerImplant[w.Other]) rep.PerImplant[w.Other] = w.Severity;
            };
            string N(int i) { return "#" + (i + 1); }

            // ---- implante–implante ----
            for (int i = 0; i < imps.Count; i++)
                for (int j = i + 1; j < imps.Count; j++)
                {
                    double d = SegSeg(imps[i].Head, imps[i].Apex, imps[j].Head, imps[j].Apex) - (imps[i].Dia + imps[j].Dia) / 2.0;
                    var sev = Grade(d, s.ImplantRedMm, s.ImplantYellowMm);
                    if (sev != Severity.Ok)
                        add(new SafetyWarning
                        {
                            Kind = WarnKind.ImplanteImplante, Severity = sev, Implant = i, Other = j, Value = d,
                            Message = "Implantes " + N(i) + " y " + N(j) + ": " + (d <= 0 ? "se tocan o se superponen" : d.ToString("0.0") + " mm entre bordes") +
                                      " (mínimo recomendado " + s.ImplantYellowMm.ToString("0.#") + " mm)."
                        });
                }

            // ---- implante–nervio ----
            if (nerve != null && nerve.Count > 0)
                for (int i = 0; i < imps.Count; i++)
                {
                    double best = double.MaxValue;
                    if (nerve.Count == 1) best = SegSeg(imps[i].Head, imps[i].Apex, nerve[0], nerve[0]);
                    for (int k = 0; k + 1 < nerve.Count; k++) best = Math.Min(best, SegSeg(imps[i].Head, imps[i].Apex, nerve[k], nerve[k + 1]));
                    double d = best - imps[i].Dia / 2.0 - nerveDia / 2.0;
                    var sev = Grade(d, s.NerveRedMm, s.NerveYellowMm);
                    if (sev != Severity.Ok)
                        add(new SafetyWarning
                        {
                            Kind = WarnKind.ImplanteNervio, Severity = sev, Implant = i, Value = d,
                            Message = "Implante " + N(i) + " al conducto del nervio: " + (d <= 0 ? "lo invade" : d.ToString("0.0") + " mm") +
                                      " (seguridad " + s.NerveRedMm.ToString("0.#") + " mm)."
                        });
                }

            // ---- implante–seno / fosa nasal ----
            if (s.CheckCavities && cavities != null)
                for (int i = 0; i < imps.Count; i++)
                    foreach (var cv in cavities)
                    {
                        if (cv == null) continue;
                        double d = cv.ClearanceTo(imps[i]);
                        var sev = Grade(d, s.CavityRedMm + 1e-9, s.CavityYellowMm);
                        if (sev != Severity.Ok)
                            add(new SafetyWarning
                            {
                                Kind = WarnKind.ImplanteCavidad, Severity = sev, Implant = i, Value = d,
                                Message = "Implante " + N(i) + " y " + cv.Name + ": " + (d <= 0 ? "invade la cavidad" : d.ToString("0.0") + " mm de distancia") + "."
                            });
                    }

            // ---- implante–límite óseo (pared ósea) ----
            if (s.CheckBone && hu != null)
                for (int i = 0; i < imps.Count; i++)
                {
                    Vector3 buccal = Vector3.Zero;
                    if (archCenter.HasValue)
                    {
                        var v = imps[i].Head - archCenter.Value; v.Z = 0;
                        if (v.Length() > 1e-3f) buccal = Vector3.Normalize(v);
                    }
                    double thick; string side; int slices;
                    MeasureBoneWall(imps[i], hu, s.BoneThresholdHu, buccal, reduction, out thick, out side, out slices);
                    if (slices == 0) continue;   // el eje nunca está en hueso: no hay pared que medir
                    var sev = Grade(thick, s.BoneRedMm, s.BoneYellowMm);
                    if (sev != Severity.Ok)
                        add(new SafetyWarning
                        {
                            Kind = WarnKind.ImplanteHueso, Severity = sev, Implant = i, Value = thick,
                            Message = "Implante " + N(i) + ": pared ósea " + side + " " + (thick <= 0 ? "perforada" : "de " + thick.ToString("0.0") + " mm") +
                                      " (mínimo " + s.BoneYellowMm.ToString("0.#") + " mm)."
                        });
                }
            return rep;
        }

        /// <summary>
        /// Mide el espesor mínimo de hueso entre la superficie del implante y el borde del hueso (valor del volumen por debajo del umbral),
        /// en cortes perpendiculares al eje, solo donde el eje del implante está dentro de hueso. Con plano de reducción, lo que queda
        /// del lado reducido cuenta como aire.
        /// </summary>
        public static void MeasureBoneWall(PlanImplant im, Func<Vector3, float> hu, double thr, Vector3 buccal, ReductionPlane? red,
                                           out double minThickness, out string side, out int slices)
        {
            var d = im.Dir;
            var u = Vector3.Normalize(Vector3.Cross(d, Math.Abs(d.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY));
            var v = Vector3.Cross(d, u);
            float radius = im.Dia / 2f;
            const int dirs = 24; const float stepR = 0.25f, maxS = 9f;
            Func<Vector3, float> sample = p => (red.HasValue && red.Value.IsRemoved(p)) ? -1000f : hu(p);
            minThickness = double.MaxValue; side = "";
            slices = 0;
            int n = Math.Max(2, (int)Math.Ceiling(im.Len / 1.0f));
            for (int k = 0; k <= n; k++)
            {
                float t = im.Len * k / n;
                var c = im.Head + d * t;
                if (sample(c) < thr) continue;
                slices++;
                for (int a = 0; a < dirs; a++)
                {
                    double ang = 2 * Math.PI * a / dirs;
                    var r = u * (float)Math.Cos(ang) + v * (float)Math.Sin(ang);
                    double edge = maxS;
                    for (float sd = stepR; sd <= maxS; sd += stepR)
                        if (sample(c + r * sd) < thr) { edge = sd; break; }
                    double wall = edge - radius;
                    if (wall < minThickness)
                    {
                        minThickness = wall;
                        float bd = buccal == Vector3.Zero ? 0 : Vector3.Dot(r, buccal);
                        side = buccal == Vector3.Zero ? "(lado " + a + ")" : (bd > 0.5f ? "vestibular" : (bd < -0.5f ? "lingual" : "mesial / distal"));
                    }
                }
            }
            if (slices == 0) minThickness = double.MaxValue;
        }
    }
}
