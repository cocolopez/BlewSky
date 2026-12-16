using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ImplantPlan
{
    /// <summary>Manguito (casquillo guía) de la biblioteca. Medidas en mm.</summary>
    public class SleeveModel
    {
        public string Name { get; set; } = "Manguito";
        /// <summary>Diámetro interno (por donde pasa la fresa/implante). 0 = automático.</summary>
        public double Inner { get; set; }
        /// <summary>Diámetro externo. 0 = interno + 2,6.</summary>
        public double Outer { get; set; }
        /// <summary>Altura del manguito por encima de la superficie de la guía. 0 = 6 mm.</summary>
        public double Height { get; set; }
        public override string ToString() { return Name; }
    }

    public static class SleeveCatalog
    {
        public static string FilePath
        {
            get
            {
                return Path.Combine(AppPaths.DataDir, "manguitos.json");
            }
        }

        public static List<SleeveModel> Defaults()
        {
            var l = new List<SleeveModel> { new SleeveModel { Name = "Automático (diámetro del implante + 0,6)" } };
            foreach (double inner in new[] { 3.5, 4.0, 4.5, 5.0, 5.5, 6.0 })
                l.Add(new SleeveModel { Name = "Genérico Ø" + inner.ToString("0.0") + " (ext. " + (inner + 2).ToString("0.0") + ", alto 5)", Inner = inner, Outer = inner + 2, Height = 5 });
            l.Add(new SleeveModel { Name = "Dentsply Sirona SIMPLANT SAFE – estrecho (Ø int. 4,6, alto 4; Ø ext. no publicado)", Inner = 4.6, Outer = 6.6, Height = 4 });
            l.Add(new SleeveModel { Name = "Dentsply Sirona SIMPLANT SAFE – ancho (Ø int. 5,2, alto 4; Ø ext. no publicado)", Inner = 5.2, Outer = 7.2, Height = 4 });
            l.Add(new SleeveModel { Name = "Plantilla (editar con medidas reales)", Inner = 5.0, Outer = 7.0, Height = 5 });
            return l;
        }

        static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { WriteIndented = true };

        public static List<SleeveModel> Load(out string warning)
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
                var list = JsonSerializer.Deserialize<List<SleeveModel>>(File.ReadAllText(p));
                // biblioteca original sin editar (8 entradas): se reemplaza por la ampliada
                if (list != null && list.Count == 8 && list[7].Name.StartsWith("Plantilla"))
                {
                    list = Defaults();
                    File.WriteAllText(p, JsonSerializer.Serialize(list, Opts));
                }
                if (list == null || list.Count == 0) throw new Exception("La biblioteca de manguitos está vacía.");
                return list;
            }
            catch (Exception ex)
            {
                warning = "No se pudo leer la biblioteca de manguitos (" + ex.Message + "). Se usan los genéricos.";
                return Defaults();
            }
        }
    }
}
