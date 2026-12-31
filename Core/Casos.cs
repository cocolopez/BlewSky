using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ImplantPlan
{
    public sealed class Caso
    {
        public string Ruta { get; set; } = "";
        public string Paciente { get; set; } = "";
        public DateTime Fecha { get; set; }
    }

    /// <summary>Valores por defecto del profesional.</summary>
    public sealed class Preferencias
    {
        public string Implante { get; set; } = "";
        public double Diametro { get; set; } = 4.1;
        public double Largo { get; set; } = 10;
        public string Manguito { get; set; } = "";
        public string Impresora { get; set; } = "";
    }

    public static class Casos
    {
        public static T Leer<T>(string ruta) where T : new()
        {
            return File.Exists(ruta) ? JsonSerializer.Deserialize<T>(File.ReadAllText(ruta)) ?? new T() : new T();
        }

        public static void Escribir<T>(string ruta, T valor)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ruta));
            File.WriteAllText(ruta + ".tmp", JsonSerializer.Serialize(valor));
            File.Copy(ruta + ".tmp", ruta, true); File.Delete(ruta + ".tmp");
        }

        /// <summary>Pone el caso primero; un mismo archivo figura una sola vez.</summary>
        public static void Registrar(List<Caso> lista, Caso caso)
        {
            lista.RemoveAll(c => string.Equals(c.Ruta, caso.Ruta, StringComparison.OrdinalIgnoreCase));
            lista.Insert(0, caso);
        }

        public static List<Caso> Buscar(IEnumerable<Caso> lista, string texto)
        {
            var t = (texto ?? "").Trim();
            return lista.Where(c => c.Paciente.IndexOf(t, StringComparison.CurrentCultureIgnoreCase) >= 0
                || Path.GetFileName(c.Ruta).IndexOf(t, StringComparison.CurrentCultureIgnoreCase) >= 0).OrderByDescending(c => c.Fecha).ToList();
        }
    }
}
