using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ImplantPlan
{
    public sealed class ErrorEntry
    {
        public DateTime Time;
        public string Source = "";
        public string Message = "";
        public string Detail = "";
        /// <summary>Cuántas veces seguidas se repitió el mismo error (para no llenar el registro).</summary>
        public int Repeats = 1;

        public override string ToString()
        {
            return Time.ToString("HH:mm:ss") + "  [" + Source + "]  " + Message + (Repeats > 1 ? "  (×" + Repeats + ")" : "");
        }
    }

    /// <summary>
    /// Registro de errores compartido (sin interfaz). Guarda las excepciones en memoria y en la carpeta "registro" de los datos
    /// del usuario, para verlas sin cerrar el programa. Se puede llamar desde cualquier hilo.
    /// </summary>
    public static class ErrorLog
    {
        const int MaxEntries = 500;
        static readonly object gate = new object();
        static readonly List<ErrorEntry> entries = new List<ErrorEntry>();
        static bool cleaned;

        /// <summary>Se dispara (en el hilo que registró el error) cuando se agrega o se repite una entrada.</summary>
        public static event Action<ErrorEntry> Added;
        /// <summary>Se dispara cuando se vacía el registro.</summary>
        public static event Action Cleared;

        public static string LogDirectory
        {
            get { return Path.Combine(AppPaths.DataDir, "registro"); }
        }

        public static int Count { get { lock (gate) return entries.Count; } }

        public static List<ErrorEntry> Snapshot()
        {
            lock (gate) return new List<ErrorEntry>(entries);
        }

        public static ErrorEntry Add(Exception ex, string source = null)
        {
            if (ex == null) return null;
            var sb = new StringBuilder();
            sb.AppendLine(ex.GetType().FullName + ": " + ex.Message);
            if (!string.IsNullOrEmpty(ex.StackTrace)) sb.AppendLine(ex.StackTrace);
            for (var inner = ex.InnerException; inner != null; inner = inner.InnerException)
            {
                sb.AppendLine("--- causada por: " + inner.GetType().FullName + ": " + inner.Message);
                if (!string.IsNullOrEmpty(inner.StackTrace)) sb.AppendLine(inner.StackTrace);
            }
            return Add(source, ex.Message, sb.ToString().TrimEnd());
        }

        public static ErrorEntry AddMessage(string message, string source = null)
        {
            return Add(source, message, "");
        }

        static ErrorEntry Add(string source, string message, string detail)
        {
            ErrorEntry e;
            bool repeat = false;
            lock (gate)
            {
                var last = entries.Count > 0 ? entries[entries.Count - 1] : null;
                if (last != null && last.Source == (source ?? "") && last.Message == (message ?? "") && (DateTime.Now - last.Time).TotalSeconds < 5)
                {
                    last.Repeats++;
                    last.Time = DateTime.Now;
                    e = last; repeat = true;
                }
                else
                {
                    e = new ErrorEntry { Time = DateTime.Now, Source = source ?? "", Message = message ?? "", Detail = detail ?? "" };
                    entries.Add(e);
                    if (entries.Count > MaxEntries) entries.RemoveAt(0);
                }
            }
            if (!repeat) WriteToFile(e);
            try { var h = Added; if (h != null) h(e); } catch (Exception) { }
            return e;
        }

        public static void Clear()
        {
            lock (gate) entries.Clear();
            try { var h = Cleared; if (h != null) h(); } catch (Exception) { }
        }

        public static string FormatAll()
        {
            var sb = new StringBuilder();
            foreach (var e in Snapshot())
            {
                sb.AppendLine(e.Time.ToString("yyyy-MM-dd HH:mm:ss") + "  [" + e.Source + "]  " + e.Message + (e.Repeats > 1 ? "  (×" + e.Repeats + ")" : ""));
                if (!string.IsNullOrEmpty(e.Detail)) sb.AppendLine(e.Detail);
                sb.AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>Captura también las excepciones de otros hilos y de tareas que nadie esperó (las de la interfaz se enganchan en App).</summary>
        public static void InstallGlobalHandlers()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, a) =>
            {
                var ex = a.ExceptionObject as Exception;
                if (ex != null) Add(ex, a.IsTerminating ? "Error fatal" : "Hilo");
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, a) =>
            {
                Add(a.Exception, "Tarea");
                a.SetObserved();
            };
        }

        static void WriteToFile(ErrorEntry e)
        {
            try
            {
                string dir = LogDirectory;
                Directory.CreateDirectory(dir);
                if (!cleaned)
                {
                    cleaned = true;
                    foreach (var f in Directory.GetFiles(dir, "errores-*.log"))
                        if ((DateTime.Now - File.GetLastWriteTime(f)).TotalDays > 30) { try { File.Delete(f); } catch (Exception) { } }
                }
                string file = Path.Combine(dir, "errores-" + e.Time.ToString("yyyyMMdd") + ".log");
                lock (gate)
                    File.AppendAllText(file, e.Time.ToString("yyyy-MM-dd HH:mm:ss") + "  [" + e.Source + "]  " + e.Message + Environment.NewLine +
                        (string.IsNullOrEmpty(e.Detail) ? "" : e.Detail + Environment.NewLine) + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception) { /* el registro nunca debe romper el programa */ }
        }
    }
}
