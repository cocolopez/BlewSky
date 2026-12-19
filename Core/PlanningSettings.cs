using System;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ImplantPlan
{
    /// <summary>Preferencias de planificación que se recuerdan entre sesiones (planificacion.json en la carpeta de datos).</summary>
    public sealed class PlanningSettings
    {
        public SafetySettings Safety { get; set; } = new SafetySettings();
        public string KitName { get; set; } = "";
        public BoneDensity Bone { get; set; } = BoneDensity.Medio;

        static readonly JsonSerializerOptions Opts = new JsonSerializerOptions
        {
            WriteIndented = true, IncludeFields = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter() }
        };

        public static string FilePath { get { return Path.Combine(AppPaths.DataDir, "planificacion.json"); } }

        public static PlanningSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<PlanningSettings>(File.ReadAllText(FilePath), Opts);
                    if (s != null) { if (s.Safety == null) s.Safety = new SafetySettings(); return s; }
                }
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Leer planificacion.json"); }
            return new PlanningSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opts));
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Guardar planificacion.json"); }
        }
    }
}
