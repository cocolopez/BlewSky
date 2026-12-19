using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ImplantPlan
{
    public sealed class LibraryImportReport
    {
        public int Implants, Sleeves, Kits, Models, Updated;
        public List<string> Messages = new List<string>();
        public override string ToString()
        {
            return Implants + " implante(s), " + Sleeves + " manguito(s), " + Kits + " kit(s) de fresas y " + Models + " modelo(s) STL importados" +
                   (Updated > 0 ? " (" + Updated + " ya existían y se actualizaron)" : "") + ".";
        }
    }

    /// <summary>
    /// Importa una biblioteca desde una carpeta: archivos JSON (catálogo de implantes, de manguitos o de kits de fresas; se detecta cuál es)
    /// más los STL que mencionen. Se suma al catálogo del usuario sin borrar nada: si ya existe un modelo con la misma marca y nombre, se actualiza.
    /// </summary>
    public static class LibraryImporter
    {
        public static LibraryImportReport Import(string folder, string dataDir)
        {
            var rep = new LibraryImportReport();
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("No existe la carpeta: " + folder);
            Directory.CreateDirectory(dataDir);
            string modelsDir = Path.Combine(dataDir, "modelos");
            var opts = DrillKitCatalog.Opts;

            var files = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories).Take(300).ToList();
            var allStl = Directory.GetFiles(folder, "*.stl", SearchOption.AllDirectories).ToList();
            var usedStl = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var newImplants = new List<ImplantModel>(); var newSleeves = new List<SleeveModel>(); var newKits = new List<DrillKit>();

            foreach (var f in files)
            {
                try
                {
                    string text = File.ReadAllText(f);
                    using (var doc = JsonDocument.Parse(text))
                    {
                        var root = doc.RootElement;
                        var first = root.ValueKind == JsonValueKind.Array ? (root.GetArrayLength() > 0 ? root[0] : default(JsonElement)) : root;
                        if (first.ValueKind != JsonValueKind.Object) continue;
                        bool Has(string n) { foreach (var p in first.EnumerateObject()) if (string.Equals(p.Name, n, StringComparison.OrdinalIgnoreCase)) return true; return false; }
                        if (Has("Diameters") && Has("Lengths"))
                        {
                            var list = JsonSerializer.Deserialize<List<ImplantModel>>(text) ?? new List<ImplantModel>();
                            foreach (var m in list)
                            {
                                if (m.Diameters == null || m.Diameters.Length == 0 || m.Lengths == null || m.Lengths.Length == 0)
                                { rep.Messages.Add("Se salteó \"" + m.Display + "\": faltan diámetros o longitudes."); continue; }
                                if (!string.IsNullOrWhiteSpace(m.MeshFile)) m.MeshFile = CopyModel(m.MeshFile, Path.GetDirectoryName(f), folder, modelsDir, allStl, usedStl, rep);
                                newImplants.Add(m);
                            }
                        }
                        else if (Has("Inner") && Has("Outer"))
                            newSleeves.AddRange(JsonSerializer.Deserialize<List<SleeveModel>>(root.ValueKind == JsonValueKind.Array ? text : "[" + text + "]") ?? new List<SleeveModel>());
                        else if (Has("Drills"))
                            newKits.AddRange(JsonSerializer.Deserialize<List<DrillKit>>(root.ValueKind == JsonValueKind.Array ? text : "[" + text + "]") ?? new List<DrillKit>());
                    }
                }
                catch (Exception ex) { rep.Messages.Add("No se pudo leer " + Path.GetFileName(f) + ": " + ex.Message); }
            }

            if (newImplants.Count > 0)
            {
                string p = Path.Combine(dataDir, "implantes.json");
                var cur = File.Exists(p) ? (JsonSerializer.Deserialize<List<ImplantModel>>(File.ReadAllText(p)) ?? new List<ImplantModel>()) : Catalog.Defaults();
                foreach (var m in newImplants) { if (Upsert(cur, m, x => x.Brand + "|" + x.Name)) rep.Updated++; rep.Implants++; }
                File.WriteAllText(p, JsonSerializer.Serialize(cur, opts));
            }
            if (newSleeves.Count > 0)
            {
                string p = Path.Combine(dataDir, "manguitos.json");
                var cur = File.Exists(p) ? (JsonSerializer.Deserialize<List<SleeveModel>>(File.ReadAllText(p)) ?? new List<SleeveModel>()) : SleeveCatalog.Defaults();
                foreach (var m in newSleeves) { if (Upsert(cur, m, x => x.Name)) rep.Updated++; rep.Sleeves++; }
                File.WriteAllText(p, JsonSerializer.Serialize(cur, opts));
            }
            if (newKits.Count > 0)
            {
                string p = Path.Combine(dataDir, "kits.json");
                var cur = File.Exists(p) ? (JsonSerializer.Deserialize<List<DrillKit>>(File.ReadAllText(p)) ?? new List<DrillKit>()) : DrillKitCatalog.Defaults();
                foreach (var m in newKits) { if (Upsert(cur, m, x => x.Name)) rep.Updated++; rep.Kits++; }
                File.WriteAllText(p, JsonSerializer.Serialize(cur, opts));
            }
            int loose = allStl.Count(s => !usedStl.Contains(s));
            if (loose > 0) rep.Messages.Add(loose + " STL de la carpeta no están mencionados en ningún catálogo y se ignoraron (agregá \"MeshFile\" en el JSON del implante).");
            if (newImplants.Count + newSleeves.Count + newKits.Count == 0) rep.Messages.Add("No se encontró ningún catálogo JSON reconocible (implantes, manguitos o kits de fresas) en la carpeta.");
            return rep;
        }

        static bool Upsert<T>(List<T> list, T item, Func<T, string> key)
        {
            string k = (key(item) ?? "").Trim().ToLowerInvariant();
            int i = list.FindIndex(x => (key(x) ?? "").Trim().ToLowerInvariant() == k);
            if (i >= 0) { list[i] = item; return true; }
            list.Add(item); return false;
        }

        static string CopyModel(string meshFile, string jsonDir, string root, string modelsDir, List<string> allStl, HashSet<string> used, LibraryImportReport rep)
        {
            string src = null;
            foreach (var c in new[] { Path.IsPathRooted(meshFile) ? meshFile : Path.Combine(jsonDir, meshFile), Path.Combine(root, meshFile) })
                if (File.Exists(c)) { src = c; break; }
            if (src == null) src = allStl.FirstOrDefault(s => string.Equals(Path.GetFileName(s), Path.GetFileName(meshFile), StringComparison.OrdinalIgnoreCase));
            if (src == null) { rep.Messages.Add("No se encontró el STL \"" + meshFile + "\": el implante se importó sin forma 3D (se dibuja como cilindro o cono)."); return ""; }
            Directory.CreateDirectory(modelsDir);
            string name = Path.GetFileName(src);
            string dst = Path.Combine(modelsDir, name);
            if (!File.Exists(dst) || new FileInfo(dst).Length != new FileInfo(src).Length || File.GetLastWriteTimeUtc(dst) < File.GetLastWriteTimeUtc(src)) File.Copy(src, dst, true);
            used.Add(src); rep.Models++;
            return name;
        }
    }
}
