using System;
using System.IO;

namespace ImplantPlan
{
    /// <summary>
    /// Carpeta de datos del usuario (catálogo de implantes, manguitos, modelos STL).
    /// Instalado: %AppData%\ImplantPlan. Portable: carpeta "datos" junto al ejecutable
    /// (se activa con el archivo "portable.flag" al lado de Blewsky.exe).
    /// </summary>
    public static class AppPaths
    {
        public static bool Portable
        {
            get { return File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag")); }
        }

        public static string DataDir
        {
            get
            {
                string d = Portable
                    ? Path.Combine(AppContext.BaseDirectory, "datos")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ImplantPlan");
                try { Directory.CreateDirectory(d); } catch (Exception) { }
                return d;
            }
        }
    }
}
