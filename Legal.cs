using System;
using System.IO;

namespace ImplantPlan
{
    /// <summary>Textos legales y de seguridad que se muestran en el primer inicio, en Acerca de y en los informes PDF.</summary>
    public static class Legal
    {
        /// <summary>Frase obligatoria: aparece en el primer inicio, en Ayuda → Acerca de y en el pie de cada página del informe.</summary>
        public const string MedicalNotice = "No es un dispositivo médico certificado. Uso bajo responsabilidad del profesional.";

        public const string DevNotice = "Software en desarrollo, no validado clínicamente. Verificar siempre de forma independiente.";

        /// <summary>Subir este número si cambia el texto del aviso: se vuelve a pedir la confirmación.</summary>
        public const int NoticeVersion = 1;

        public static readonly string[] Points = new[]
        {
            "Toda planificación, medida, trazado del nervio dentario y guía quirúrgica debe ser revisada y verificada por el profesional antes de usarse en un paciente.",
            "Las medidas de los implantes y manguitos del catálogo son orientativas: confirmalas siempre con el catálogo vigente del fabricante.",
            "Una guía impresa nunca se usa sin comprobar su ajuste sobre un modelo.",
            "El profesional es el único responsable de las decisiones clínicas.",
            "Blewsky es software libre (licencia MIT) y se ofrece sin garantía de ningún tipo."
        };

        static string AcceptFile { get { return Path.Combine(AppPaths.DataDir, "aviso-aceptado.txt"); } }

        public static bool NoticeAccepted()
        {
            try { return File.Exists(AcceptFile) && File.ReadAllText(AcceptFile).Trim() == NoticeVersion.ToString(); }
            catch (Exception) { return false; }
        }

        public static void MarkAccepted()
        {
            try { File.WriteAllText(AcceptFile, NoticeVersion.ToString()); }
            catch (Exception) { /* si no se puede escribir, el aviso se vuelve a mostrar la próxima vez */ }
        }
    }
}
