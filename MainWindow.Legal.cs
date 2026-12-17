using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ImplantPlan
{
    /// <summary>Aviso médico del primer inicio y accesos de la ayuda a licencias, datos y bibliotecas.</summary>
    public partial class MainWindow
    {
        /// <summary>Muestra el aviso si todavía no se aceptó. Devuelve false si el usuario eligió salir.</summary>
        bool ShowLegalNoticeIfNeeded()
        {
            if (Legal.NoticeAccepted()) return true;
            var w = new NoticeWindow { Owner = this };
            if (w.ShowDialog() == true) { Legal.MarkAccepted(); return true; }
            return false;
        }

        void ShowLicenses_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string any = null;
                foreach (var name in new[] { "LICENSE", "THIRD-PARTY-NOTICES.md" })
                {
                    string p = Path.Combine(AppContext.BaseDirectory, name);
                    if (!File.Exists(p)) continue;
                    any = p;
                    Process.Start(new ProcessStartInfo("notepad.exe", "\"" + p + "\"") { UseShellExecute = true });
                }
                if (any == null) MessageBox.Show(this, "No se encontraron los archivos LICENSE y THIRD-PARTY-NOTICES.md junto al programa.", "Licencias", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Abrir licencias"); SetStatus("No se pudieron abrir las licencias: " + ex.Message); }
        }

        void OpenDataFolder_Click(object sender, RoutedEventArgs e) { OpenFolderInExplorer(AppPaths.DataDir); }

        void OpenLibrariesFolder_Click(object sender, RoutedEventArgs e)
        {
            string p = Path.Combine(AppContext.BaseDirectory, "Libraries");
            if (!Directory.Exists(p)) { SetStatus("No se encontró la carpeta Libraries junto al programa."); return; }
            OpenFolderInExplorer(p);
        }

        void OpenFolderInExplorer(string path)
        {
            try { Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true }); }
            catch (Exception ex) { ErrorLog.Add(ex, "Abrir carpeta"); SetStatus("No se pudo abrir la carpeta: " + ex.Message); }
        }
    }
}
