using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ImplantPlan
{
    public enum StageStrategy { Lineal, PorTipo, Alternado, Ola }

    /// <summary>Límites por etapa (cuánto puede moverse un diente entre un alineador y el siguiente) y forma de repartir el movimiento.</summary>
    public sealed class StagePlanSettings
    {
        public double MaxTranslation { get; set; } = 0.25;     // mm por etapa (mesial / vestibular)
        public double MaxExtrusion { get; set; } = 0.20;
        public double MaxIntrusion { get; set; } = 0.15;
        public double MaxRotation { get; set; } = 2.0;         // grados por etapa
        public double MaxTip { get; set; } = 1.5;
        public double MaxTorque { get; set; } = 1.5;
        public StageStrategy Strategy { get; set; } = StageStrategy.Lineal;
        /// <summary>Con "por tipo": cuánto se solapa cada fase con la anterior (0 = una después de la otra, 0,5 = la mitad).</summary>
        public double PhaseOverlap { get; set; } = 0.0;
        /// <summary>Con "ola": etapas de espera entre un diente y el siguiente (los posteriores empiezan primero).</summary>
        public int WaveDelay { get; set; } = 1;
        /// <summary>Etapas finales sin movimiento (para sobrecorrección o retención).</summary>
        public int HoldStages { get; set; } = 0;
    }

    /// <summary>Posición intermedia fijada a mano: pose ACUMULADA del diente en una etapa.</summary>
    public sealed class Keyframe
    {
        public int Fdi { get; set; }
        public int Stage { get; set; }
        public ToothMove Pose { get; set; } = new ToothMove();
    }

    public sealed class StagePlan
    {
        /// <summary>Cantidad de etapas de movimiento (la 0 es la posición inicial y la última, la final).</summary>
        public int Stages;
        public Dictionary<int, ToothMove[]> Poses = new Dictionary<int, ToothMove[]>();
        public List<string> Warnings = new List<string>();
        public StagePlanSettings Settings;

        public ToothMove Pose(int fdi, int stage)
        {
            ToothMove[] arr; if (!Poses.TryGetValue(fdi, out arr)) return new ToothMove();
            return arr[Math.Max(0, Math.Min(arr.Length - 1, stage))];
        }

        public ToothMove Step(int fdi, int stage) { return stage <= 0 ? new ToothMove() : Pose(fdi, stage).Minus(Pose(fdi, stage - 1)); }

        static string F(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        /// <summary>Movimiento de cada etapa respecto de la anterior (lo que cambia entre dos alineadores).</summary>
        public string StepsCsv()
        {
            var sb = new StringBuilder("fdi;etapa;mesial_mm;vestibular_mm;extrusion_mm;tip_grados;torque_grados;rotacion_grados\n");
            foreach (int fdi in Poses.Keys.OrderBy(x => x))
                for (int s = 1; s <= Stages; s++) { var d = Step(fdi, s); sb.AppendLine(fdi + ";" + s + ";" + F(d.Mesial) + ";" + F(d.Vestibular) + ";" + F(d.Extrusion) + ";" + F(d.Tip) + ";" + F(d.Torque) + ";" + F(d.Rotation)); }
            return sb.ToString();
        }

        /// <summary>Posición acumulada de cada diente en cada etapa.</summary>
        public string CumulativeCsv()
        {
            var sb = new StringBuilder("fdi;etapa;mesial_mm;vestibular_mm;extrusion_mm;tip_grados;torque_grados;rotacion_grados\n");
            foreach (int fdi in Poses.Keys.OrderBy(x => x))
                for (int s = 0; s <= Stages; s++) { var d = Pose(fdi, s); sb.AppendLine(fdi + ";" + s + ";" + F(d.Mesial) + ";" + F(d.Vestibular) + ";" + F(d.Extrusion) + ";" + F(d.Tip) + ";" + F(d.Torque) + ";" + F(d.Rotation)); }
            return sb.ToString();
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("PLAN DE ETAPAS: " + Stages + " etapa(s) de movimiento (alineadores " + (Stages + 1) + ", contando la posición inicial como la 0)");
            sb.AppendLine("Estrategia: " + Settings.Strategy + ". Límites por etapa: traslación " + F(Settings.MaxTranslation) + " mm, extrusión " + F(Settings.MaxExtrusion) + " mm, intrusión " + F(Settings.MaxIntrusion) +
                          " mm, rotación " + F(Settings.MaxRotation) + "°, tip " + F(Settings.MaxTip) + "°, torque " + F(Settings.MaxTorque) + "°.");
            sb.AppendLine();
            sb.AppendLine("Movimiento total por diente (mesial mm / vestibular mm / extrusión mm / tip ° / torque ° / rotación °):");
            foreach (int fdi in Poses.Keys.OrderBy(x => x)) { var f = Pose(fdi, Stages); sb.AppendLine("  " + fdi + ":  " + F(f.Mesial) + " / " + F(f.Vestibular) + " / " + F(f.Extrusion) + " / " + F(f.Tip) + " / " + F(f.Torque) + " / " + F(f.Rotation)); }
            if (Warnings.Count > 0) { sb.AppendLine(); sb.AppendLine("Avisos:"); foreach (var w in Warnings) sb.AppendLine("  · " + w); }
            return sb.ToString();
        }
    }

    public static class StagePlanner
    {
        static readonly string[] Names = { "mesial", "vestibular", "extrusión/intrusión", "tip", "torque", "rotación" };

        static double[] Comp(ToothMove m) { return new[] { m.Mesial, m.Vestibular, m.Extrusion, m.Tip, m.Torque, m.Rotation }; }
        static ToothMove FromComp(double[] c) { return new ToothMove { Mesial = c[0], Vestibular = c[1], Extrusion = c[2], Tip = c[3], Torque = c[4], Rotation = c[5] }; }

        static double Limit(StagePlanSettings s, int comp, double delta)
        {
            switch (comp)
            {
                case 0: case 1: return Math.Max(1e-6, s.MaxTranslation);
                case 2: return Math.Max(1e-6, delta < 0 ? s.MaxIntrusion : s.MaxExtrusion);
                case 3: return Math.Max(1e-6, s.MaxTip);
                case 4: return Math.Max(1e-6, s.MaxTorque);
                default: return Math.Max(1e-6, s.MaxRotation);
            }
        }

        static int Duration(StagePlanSettings s, int comp, double delta) { return Math.Abs(delta) < 1e-9 ? 0 : (int)Math.Ceiling(Math.Abs(delta) / Limit(s, comp, delta) - 1e-9); }

        /// <param name="archOrder">Dientes numerados ordenados por la arcada (de la derecha a la izquierda del paciente): sirve para "alternado".</param>
        public static StagePlan Build(IDictionary<int, ToothMove> finals, IList<int> archOrder, StagePlanSettings s, IList<Keyframe> keys)
        {
            var plan = new StagePlan { Settings = s };
            var fdis = finals.Where(kv => !kv.Value.IsZero).Select(kv => kv.Key).OrderBy(x => archOrder.IndexOf(x)).ToList();
            var keyed = (keys ?? new List<Keyframe>()).GroupBy(k => k.Fdi).ToDictionary(g => g.Key, g => g.Where(k => k.Stage > 0).OrderBy(k => k.Stage).ToList());
            if (fdis.Count == 0) { plan.Warnings.Add("No hay movimientos: mové algún diente primero."); return plan; }

            // duración mínima de cada diente (con las velocidades máximas)
            var dur = new Dictionary<int, int[]>();
            foreach (int f in fdis) { var c = Comp(finals[f]); dur[f] = Enumerable.Range(0, 6).Select(i => Duration(s, i, c[i])).ToArray(); }
            int maxD = fdis.Max(f => dur[f].Max());
            var progress = new Dictionary<int, Func<int, int, double>>();    // (componente, etapa) -> fracción cumplida [0,1]
            int N;
            switch (s.Strategy)
            {
                case StageStrategy.PorTipo:
                {
                    int[][] phases = { new[] { 5 }, new[] { 0, 1 }, new[] { 3, 4 }, new[] { 2 } };
                    int[] start = new int[4], len = new int[4]; int cursor = 0, end = 0;
                    for (int p = 0; p < 4; p++)
                    {
                        len[p] = fdis.Max(f => phases[p].Max(i => dur[f][i]));
                        start[p] = cursor; end = Math.Max(end, start[p] + len[p]);
                        cursor = start[p] + (int)Math.Round(len[p] * (1 - Math.Max(0, Math.Min(0.9, s.PhaseOverlap))));
                    }
                    N = end;
                    var phaseOf = new int[6]; for (int p = 0; p < 4; p++) foreach (int i in phases[p]) phaseOf[i] = p;
                    foreach (int f in fdis) progress[f] = (comp, st) => { int p = phaseOf[comp]; return len[p] <= 0 ? 1.0 : Math.Max(0, Math.Min(1, (st - start[p]) / (double)len[p])); };
                    break;
                }
                case StageStrategy.Alternado:
                {
                    N = 2 * maxD;
                    foreach (int f in fdis)
                    {
                        int group = archOrder.IndexOf(f) % 2;      // un grupo avanza en las etapas impares y el otro en las pares
                        progress[f] = (comp, st) => maxD == 0 ? 1.0 : Math.Min(1.0, (group == 0 ? (st + 1) / 2 : st / 2) / (double)maxD);
                    }
                    break;
                }
                case StageStrategy.Ola:
                {
                    var startOf = new Dictionary<int, int>(); var durOf = new Dictionary<int, int>(); N = 0;
                    foreach (int f in fdis)
                    {
                        int tooth = f % 10; startOf[f] = Math.Max(0, 8 - tooth) * Math.Max(0, s.WaveDelay); durOf[f] = Math.Max(1, dur[f].Max());
                        N = Math.Max(N, startOf[f] + durOf[f]);
                        int sf = startOf[f], df = durOf[f];
                        progress[f] = (comp, st) => Math.Max(0, Math.Min(1, (st - sf) / (double)df));
                    }
                    break;
                }
                default:
                    N = maxD;
                    foreach (int f in fdis) progress[f] = (comp, st) => N == 0 ? 1.0 : Math.Min(1.0, st / (double)N);
                    break;
            }
            int lastKey = keyed.Values.SelectMany(x => x).Select(k => k.Stage).DefaultIfEmpty(0).Max();
            if (lastKey > N) N = lastKey;
            plan.Stages = N + Math.Max(0, s.HoldStages);

            foreach (int f in fdis)
            {
                var fin = Comp(finals[f]); var arr = new ToothMove[plan.Stages + 1];
                List<Keyframe> ks; keyed.TryGetValue(f, out ks);
                for (int st = 0; st <= plan.Stages; st++)
                {
                    int sst = Math.Min(st, N);
                    double[] c = new double[6];
                    if (ks != null && ks.Count > 0)
                    {
                        // piecewise lineal por la posición inicial, las posiciones fijadas y la final
                        var pts = new List<Tuple<int, double[]>> { Tuple.Create(0, new double[6]) };
                        foreach (var k in ks.Where(k => k.Stage < N)) pts.Add(Tuple.Create(k.Stage, Comp(k.Pose)));
                        pts.Add(Tuple.Create(N, fin));
                        for (int i = 0; i + 1 < pts.Count; i++)
                            if (sst >= pts[i].Item1 && sst <= pts[i + 1].Item1)
                            {
                                double span = pts[i + 1].Item1 - pts[i].Item1, t = span <= 0 ? 1 : (sst - pts[i].Item1) / span;
                                for (int q = 0; q < 6; q++) c[q] = pts[i].Item2[q] + (pts[i + 1].Item2[q] - pts[i].Item2[q]) * t;
                                break;
                            }
                    }
                    else for (int q = 0; q < 6; q++) c[q] = fin[q] * progress[f](q, sst);
                    arr[st] = FromComp(c);
                }
                arr[plan.Stages] = finals[f].Clone();
                plan.Poses[f] = arr;
            }

            // validación contra los límites
            foreach (int f in fdis)
                for (int st = 1; st <= plan.Stages; st++)
                {
                    var d = Comp(plan.Step(f, st));
                    for (int i = 0; i < 6; i++)
                        if (Math.Abs(d[i]) > Limit(s, i, d[i]) * 1.0001)
                            plan.Warnings.Add("Diente " + f + ", etapa " + st + ": " + Names[i] + " " + d[i].ToString("0.00", CultureInfo.InvariantCulture) + (i < 3 ? " mm" : "°") + " supera el límite por etapa (" + Limit(s, i, d[i]).ToString("0.00", CultureInfo.InvariantCulture) + ").");
                }
            if (plan.Stages > 60) plan.Warnings.Add("El plan tiene " + plan.Stages + " etapas: es mucho. Revisá la estrategia o los movimientos.");
            return plan;
        }
    }
}
