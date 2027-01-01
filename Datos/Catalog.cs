using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ImplantPlan
{
    /// <summary>Modelo de implante del catálogo (editable por el usuario).</summary>
    public class ImplantModel
    {
        public string Brand { get; set; } = "Genérico";
        public string Name { get; set; } = "Modelo";
        public double[] Diameters { get; set; } = new double[] { 3.5, 4.0, 4.5 };
        public double[] Lengths { get; set; } = new double[] { 8, 10, 12 };
        /// <summary>true = cuerpo cónico (el ápice es más fino que la plataforma).</summary>
        public bool Tapered { get; set; }
        /// <summary>Relación diámetro del ápice / diámetro de la plataforma (solo si es cónico).</summary>
        public double ApexRatio { get; set; } = 0.75;
        /// <summary>Diámetro interno del manguito de la guía (mm). 0 = automático (diámetro + 0,6).</summary>
        public double SleeveDia { get; set; }
        /// <summary>STL con la forma real del implante (opcional). Ruta absoluta o nombre de archivo dentro de %AppData%\ImplantPlan\modelos. Se escala solo al diámetro y longitud elegidos.</summary>
        public string MeshFile { get; set; } = "";
        /// <summary>Origen de las medidas.</summary>
        public string Note { get; set; } = "";

        [JsonIgnore]
        public string Display { get { return string.IsNullOrEmpty(Brand) ? Name : Brand + " – " + Name; } }
        public override string ToString() { return Display; }
    }

    public static class Catalog
    {
        public static string FilePath
        {
            get
            {
                return Path.Combine(AppPaths.DataDir, "implantes.json");
            }
        }

        const string OK = "Verificado con catálogo del fabricante";
        const string NV = "Sin verificar: confirmar con el catálogo vigente";

        static ImplantModel M(string brand, string name, double[] dia, double[] len, bool tapered, double apex = 0.8, string note = NV)
        {
            return new ImplantModel { Brand = brand, Name = name, Diameters = dia, Lengths = len, Tapered = tapered, ApexRatio = apex, Note = note };
        }

        /// <summary>Medidas orientativas tomadas de los catálogos públicos de cada marca: confirmar siempre con el catálogo vigente del fabricante antes de usarlas.</summary>
        public static List<ImplantModel> Defaults()
        {
            var l = new List<ImplantModel>();
            l.Add(M("Genérico", "Cilíndrico", new[] { 3.0, 3.3, 3.5, 3.75, 4.0, 4.1, 4.3, 4.5, 4.8, 5.0, 5.5, 6.0 }, new double[] { 6, 7, 8, 8.5, 10, 11.5, 13, 15, 16, 18 }, false));
            l.Add(M("Genérico", "Cónico", new[] { 3.3, 3.75, 4.1, 4.8, 5.0, 6.0 }, new double[] { 8, 10, 11.5, 13, 15 }, true, 0.75));

            l.Add(M("Straumann", "BLT (Bone Level Tapered)", new[] { 3.3, 4.1, 4.8 }, new double[] { 8, 10, 12, 14, 16 }, true, 0.8));
            l.Add(M("Straumann", "BLX", new[] { 3.5, 3.75, 4.0, 4.5, 5.0, 5.5, 6.5 }, new double[] { 6, 8, 10, 12, 14, 16, 18 }, true, 0.85, OK));
            l.Add(M("Straumann", "Tissue Level Standard Plus", new[] { 3.3, 4.1, 4.8 }, new double[] { 6, 8, 10, 12, 14 }, false));
            l.Add(M("Nobel Biocare", "NobelActive", new[] { 3.0, 3.5, 4.3, 5.0, 5.5 }, new[] { 7, 8.5, 10, 11.5, 13, 15 }, true, 0.7, "Medidas del catálogo CC de Nobel Biocare; la asignación de tablas por modelo es parcialmente inferida: confirmar"));
            l.Add(M("Nobel Biocare", "NobelReplace CC", new[] { 3.5, 4.3, 5.0, 5.5 }, new[] { 7, 8.5, 10, 11.5, 13, 15, 18 }, true, 0.8, "Medidas del catálogo CC de Nobel Biocare; la asignación de tablas por modelo es parcialmente inferida: confirmar"));
            l.Add(M("Nobel Biocare", "NobelParallel CC", new[] { 3.5, 4.3, 5.0 }, new[] { 8, 10, 11.5, 13, 16 }, false, 0.8, "Medidas del catálogo CC de Nobel Biocare (la longitud real es 0,6 mm mayor que la nominal)"));
            l.Add(M("Neodent", "Helix GM", new[] { 3.5, 3.75, 4.0, 4.3, 5.0 }, new double[] { 8, 10, 11.5, 13, 16, 18 }, true, 0.8, "Diámetros y longitudes del catálogo Neodent (sin la tabla diámetro-longitud): confirmar combinaciones"));
            l.Add(M("Neodent", "Drive GM", new[] { 3.5, 3.75, 4.3, 5.0 }, new[] { 8, 10, 11.5, 13, 15 }, true, 0.7));
            l.Add(M("Osstem", "TS III SA", new[] { 3.5, 4.0, 4.5, 5.0, 6.0, 7.0 }, new[] { 7, 8.5, 10, 11.5, 13 }, true, 0.85));
            l.Add(M("Hiossen", "ET III", new[] { 3.2, 3.5, 4.0, 4.5, 5.0, 5.5, 6.0, 7.0 }, new[] { 6, 7, 8.5, 10, 11.5, 13, 15 }, true, 0.85, "Catálogo Hiossen 2022; 6 mm solo en diámetros anchos y 15 mm solo en los angostos: confirmar combinaciones"));
            l.Add(M("Megagen", "AnyRidge", new[] { 3.5, 4.0, 4.5, 5.0, 5.5, 6.0, 7.0, 8.0 }, new[] { 7, 8.5, 10, 11.5, 13, 15 }, true, 0.7, "Diámetros del catálogo Megagen; longitudes sin verificar (la longitud real es 0,6–0,8 mm menor que la nominal)"));
            l.Add(M("Megagen", "AnyOne", new[] { 3.5, 4.0, 4.5, 5.0, 6.0 }, new[] { 7, 8.5, 10, 11.5, 13 }, true, 0.9));
            l.Add(M("Zimmer Biomet", "Tapered Screw-Vent", new[] { 3.7, 4.1, 4.7, 6.0 }, new double[] { 8, 10, 11.5, 13, 16 }, true, 0.8));
            l.Add(M("Biomet 3i", "Certain / Osseotite", new[] { 3.25, 4.0, 5.0, 6.0 }, new[] { 8.5, 10, 11.5, 13, 15 }, false));
            l.Add(M("Biomet 3i", "T3", new[] { 3.25, 4.0, 5.0, 6.0 }, new[] { 8.5, 10, 11.5, 13, 15 }, true, 0.85));
            l.Add(M("Dentsply Sirona", "Astra Tech EV", new[] { 3.0, 3.6, 4.2, 4.8, 5.4 }, new double[] { 6, 8, 9, 11, 13, 15, 17 }, true, 0.85, "Ficha técnica Dentsply Sirona (Ø3.0 8–15; Ø5.4 6–15; el resto 6–17): confirmar combinaciones"));
            l.Add(M("Dentsply Sirona", "Ankylos C/X", new[] { 3.5, 4.5, 5.5, 7.0 }, new[] { 8, 9.5, 11, 14 }, true, 0.9));
            l.Add(M("Dentsply Sirona", "Xive", new[] { 3.0, 3.4, 3.8, 4.5, 5.5 }, new[] { 8, 9.5, 11, 13, 15 }, false));
            l.Add(M("MIS", "C1", new[] { 3.3, 3.75, 4.2, 5.0 }, new double[] { 8, 10, 11.5, 13, 16 }, true, 0.8, "Catálogo MIS Conical Connection (Ø3.3 solo 10–16)"));
            l.Add(M("MIS", "Seven", new[] { 3.3, 3.75, 4.2, 5.0 }, new double[] { 8, 10, 11.5, 13, 16 }, true, 0.85));
            l.Add(M("BioHorizons", "Tapered Internal", new[] { 3.0, 3.8, 4.6, 5.8 }, new[] { 8, 9, 10.5, 12, 15 }, true, 0.85));
            l.Add(M("Alpha-Bio", "SPI", new[] { 3.3, 3.75, 4.2, 5.0, 6.0 }, new double[] { 8, 10, 11.5, 13, 16 }, true, 0.8));
            l.Add(M("Camlog", "Screw-Line", new[] { 3.3, 3.8, 4.3, 5.0, 6.0 }, new double[] { 7, 9, 11, 13, 16 }, false));

            l.Add(M("MiMarca", "Plantilla (editar con medidas reales del fabricante)", new[] { 3.5, 4.0, 4.5 }, new double[] { 8, 10, 12 }, true, 0.7));
            return l;
        }

        static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { WriteIndented = true };

        /// <summary>Guarda el catálogo completo en implantes.json.</summary>
        public static void Save(List<ImplantModel> list)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonSerializer.Serialize(list, Opts));
        }

        /// <summary>Carga el catálogo; si no existe lo crea con los modelos genéricos.</summary>
        public static List<ImplantModel> Load(out string warning)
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
                var list = JsonSerializer.Deserialize<List<ImplantModel>>(File.ReadAllText(p));
                // catálogo original de 3 modelos sin editar: se reemplaza por el ampliado
                if (list != null && list.Count == 3 && list[2].Brand == "MiMarca" && list[0].Name == "Cilíndrico")
                {
                    list = Defaults();
                    File.WriteAllText(p, JsonSerializer.Serialize(list, Opts));
                }
                if (list == null || list.Count == 0) throw new Exception("El catálogo está vacío.");
                foreach (var m in list)
                {
                    if (m.Diameters == null || m.Diameters.Length == 0) throw new Exception("Falta la lista de diámetros en \"" + m.Display + "\".");
                    if (m.Lengths == null || m.Lengths.Length == 0) throw new Exception("Falta la lista de longitudes en \"" + m.Display + "\".");
                    if (m.ApexRatio <= 0.2 || m.ApexRatio > 1) m.ApexRatio = 0.75;
                }
                return list;
            }
            catch (Exception ex)
            {
                warning = "No se pudo leer el catálogo (" + ex.Message + "). Se usan los modelos genéricos.";
                return Defaults();
            }
        }
    }
}
