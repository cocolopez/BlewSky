using System;
using System.IO;
using System.Text.Json;

namespace ImplantPlan
{
    /// <summary>Errores explicados para quien usa el programa; el detalle técnico queda en el registro.</summary>
    public static class Mensajes
    {
        public static string Explicar(Exception ex)
        {
            if (ex is OperationCanceledException) return "Cancelado.";
            if (ex is FileNotFoundException || ex is DirectoryNotFoundException) return "No se encontró el archivo. Puede que lo hayan movido o borrado: volvé a elegirlo.";
            if (ex is UnauthorizedAccessException) return "Windows no dejó usar ese archivo o carpeta. Probá guardar en Documentos.";
            if (ex is InvalidDataException || ex is JsonException || ex is FormatException) return "El archivo está dañado o no es del tipo esperado. Volvé a exportarlo o elegí otro.";
            if (ex is OutOfMemoryException) return "No alcanzó la memoria. Cerrá otras ventanas o usá un archivo más liviano.";
            if (ex is IOException) return "No se pudo leer o escribir el archivo. Cerralo en otros programas y revisá que haya espacio en disco.";
            // los mensajes propios del programa ya están en castellano
            if (ex is InvalidOperationException) return ex.Message;
            return "Algo falló. Probá de nuevo; si se repite, mandá el registro de errores. Detalle: " + ex.Message;
        }
    }
}
