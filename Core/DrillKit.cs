using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ImplantPlan
{
    /// <summary>Una fresa del kit. Los valores los carga el usuario con los datos de SU kit: Blewsky no trae medidas de ningún fabricante.</summary>
    public class Drill
    {
        public string Name { get; set; } = "Fresa";
        /// <summary>Diámetro de trabajo (mm).</summary>
        public double Diameter { get; set; } = 2.0;
        /// <summary>Longitudes de trabajo disponibles (mm), de la punta al tope. Vacío = no se controla.</summary>
        public double[] Lengths { get; set; } = new double[0];
        /// <summary>"Piloto", "Escalonada" (o vacío), "Perfilador" (solo hueso duro) o "Macho" (no entra en la secuencia).</summary>
        public string Kind { get; set; } = "";
        public string Note { get; set; } = "";
    }

    public class DrillKit
    {
        public string Name { get; set; } = "Kit";
        public string Note { get; set; } = "";
        /// <summary>Distancia (mm) entre el tope de la fresa y el borde superior del manguito cuando la fresa llega a fondo ("altura de llave").</summary>
        public double KeyHeight { get; set; }
        /// <summary>Profundidad extra de fresado respecto de la longitud del implante (mm).</summary>
        public double ExtraDepth { get; set; }
        /// <summary>Cuánto más finita que el implante termina la última fresa según el hueso (mm). Si falta, se usan 0,7 / 0,4 / 0,2.</summary>
        public double UndersizeSoft { get; set; } = 0.7;
        public double UndersizeMedium { get; set; } = 0.4;
        public double UndersizeHard { get; set; } = 0.2;
        public List<Drill> Drills { get; set; } = new List<Drill>();
        public override string ToString() { return Name; }
    }

    public enum BoneDensity { Blando, Medio, Duro }

    public class DrillStep
    {
        public string Name = "";
        public double Diameter;
        /// <summary>Profundidad medida desde la plataforma del implante.</summary>
        public double DepthFromPlatform;
        /// <summary>Profundidad medida desde el borde superior del manguito (guiada): lo que marca el tope de la fresa.</summary>
        public double DepthFromSleeveTop;
        /// <summary>Longitud de fresa del kit que alcanza (0 = no se controla).</summary>
        public double DrillLength;
        public string Warning = "";
    }

    public class DrillSequence
    {
        public string KitName = "", ImplantLabel = "";
        public double ImplantDia, ImplantLen, FinalDrill;
        public BoneDensity Bone;
        public List<DrillStep> Steps = new List<DrillStep>();
        public List<string> Warnings = new List<string>();
    }

    public static class DrillPlanner
    {
        /// <summary>
        /// Arma la secuencia de fresado de un implante con el kit elegido. La última fresa es la mayor del kit que no supera
        /// (diámetro del implante − subpreparación según el hueso). Es una ayuda: la secuencia indicada por el fabricante manda.
        /// </summary>
        /// <param name="sleeveTopAbovePlatform">Altura (mm) del borde superior del manguito sobre la plataforma del implante.</param>
        public static DrillSequence Build(DrillKit kit, string implantLabel, double implantDia, double implantLen, double sleeveTopAbovePlatform, BoneDensity bone)
        {
            var seq = new DrillSequence { KitName = kit == null ? "" : kit.Name, ImplantLabel = implantLabel, ImplantDia = implantDia, ImplantLen = implantLen, Bone = bone };
            if (kit == null || kit.Drills == null || kit.Drills.Count == 0)
            {
                seq.Warnings.Add("No hay un kit de fresas cargado.");
                return seq;
            }
            double under = bone == BoneDensity.Blando ? kit.UndersizeSoft : bone == BoneDensity.Duro ? kit.UndersizeHard : kit.UndersizeMedium;
            double target = implantDia - under;
            var normal = kit.Drills.Where(d => d.Diameter > 0 && !IsKind(d, "macho") && !IsKind(d, "perfilador")).OrderBy(d => d.Diameter).ToList();
            if (normal.Count == 0) { seq.Warnings.Add("El kit no tiene fresas utilizables."); return seq; }
            var chosen = normal.Where(d => d.Diameter <= target + 1e-6).ToList();
            if (chosen.Count == 0)
            {
                chosen.Add(normal[0]);
                seq.Warnings.Add("La fresa más fina del kit (Ø " + normal[0].Diameter.ToString("0.0#") + ") ya es mayor que lo que pide este implante (Ø " + implantDia.ToString("0.0#") + "): revisar el kit.");
            }
            seq.FinalDrill = chosen.Last().Diameter;
            double depth = implantLen + kit.ExtraDepth;
            double fromTop = depth + sleeveTopAbovePlatform + kit.KeyHeight;
            foreach (var d in chosen) seq.Steps.Add(Step(d, depth, fromTop, seq));
            if (bone == BoneDensity.Duro)
            {
                var prof = kit.Drills.Where(d => IsKind(d, "perfilador")).OrderBy(d => Math.Abs(d.Diameter - implantDia)).FirstOrDefault();
                if (prof != null) seq.Steps.Add(Step(prof, depth, fromTop, seq));
            }
            return seq;
        }

        static bool IsKind(Drill d, string k) { return string.Equals((d.Kind ?? "").Trim(), k, StringComparison.OrdinalIgnoreCase); }

        static DrillStep Step(Drill d, double depth, double fromTop, DrillSequence seq)
        {
            var s = new DrillStep { Name = d.Name, Diameter = d.Diameter, DepthFromPlatform = depth, DepthFromSleeveTop = fromTop };
            if (d.Lengths != null && d.Lengths.Length > 0)
            {
                var ok = d.Lengths.Where(l => l >= fromTop - 1e-6).OrderBy(l => l).ToList();
                if (ok.Count > 0) s.DrillLength = ok[0];
                else
                {
                    s.Warning = "Ninguna longitud de esta fresa llega a " + fromTop.ToString("0.#") + " mm (máx. " + d.Lengths.Max().ToString("0.#") + ").";
                    seq.Warnings.Add(d.Name + ": " + s.Warning);
                }
            }
            return s;
        }
    }

    /// <summary>Kits de fresas del usuario (kits.json en la carpeta de datos).</summary>
    public static class DrillKitCatalog
    {
        public static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static string FilePath { get { return Path.Combine(AppPaths.DataDir, "kits.json"); } }

        /// <summary>Kit genérico de EJEMPLO: no corresponde a ningún fabricante. Cargá las medidas de tu kit.</summary>
        public static DrillKit GenericKit()
        {
            Func<string, double, string, Drill> D = (n, dia, kind) => new Drill { Name = n, Diameter = dia, Kind = kind, Lengths = new double[] { 10, 13, 16, 20 } };
            return new DrillKit
            {
                Name = "Kit genérico de ejemplo",
                Note = "Valores de ejemplo, NO son de ningún fabricante. Reemplazalos por los de tu kit (Ayuda → Abrir carpeta de datos → kits.json).",
                KeyHeight = 0, ExtraDepth = 0,
                Drills = new List<Drill>
                {
                    D("Fresa piloto Ø 2,0", 2.0, "Piloto"), D("Fresa Ø 2,8", 2.8, "Escalonada"), D("Fresa Ø 3,3", 3.3, "Escalonada"),
                    D("Fresa Ø 3,8", 3.8, "Escalonada"), D("Fresa Ø 4,3", 4.3, "Escalonada"), D("Fresa Ø 4,8", 4.8, "Escalonada"),
                    D("Fresa Ø 5,3", 5.3, "Escalonada"), D("Fresa Ø 6,0", 6.0, "Escalonada")
                }
            };
        }

        public static List<DrillKit> Defaults() { return new List<DrillKit> { GenericKit() }; }

        public static List<DrillKit> Load(out string warning)
        {
            warning = null;
            try
            {
                string p = FilePath;
                if (!File.Exists(p))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(p));
                    File.WriteAllText(p, JsonSerializer.Serialize(Defaults(), Opts));
                }
                var list = JsonSerializer.Deserialize<List<DrillKit>>(File.ReadAllText(p));
                if (list == null || list.Count == 0) throw new Exception("El archivo de kits está vacío.");
                foreach (var k in list)
                    if (k.Drills == null || k.Drills.Count == 0) throw new Exception("El kit \"" + k.Name + "\" no tiene fresas.");
                return list;
            }
            catch (Exception ex)
            {
                warning = "No se pudo leer kits.json (" + ex.Message + "). Se usa el kit genérico de ejemplo.";
                return Defaults();
            }
        }

        public static void Save(List<DrillKit> kits) { File.WriteAllText(FilePath, JsonSerializer.Serialize(kits, Opts)); }
    }
}
