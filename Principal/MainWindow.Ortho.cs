using System;
using System.Windows;

namespace ImplantPlan
{
    /// <summary>Conexión del módulo Ortodoncia (etapa 5a: análisis) con la ventana principal.</summary>
    public partial class MainWindow
    {
        OrthoCase orthoCase = new OrthoCase();
        OrthoWindow orthoWin;

        void Ortho_Click(object sender, RoutedEventArgs e) { OpenOrtho(); }

        void OpenOrtho()
        {
            try
            {
                if (orthoWin != null) { orthoWin.Activate(); return; }
                orthoWin = new OrthoWindow(orthoCase, () => SetStatus("Ortodoncia: caso actualizado (se guarda con el .bsproj)."), scanAligned ? boneMesh : null, projContent == null ? null : projContent.Images) { Owner = this };
                orthoWin.Closed += (s, a) => orthoWin = null;
                orthoWin.Show();
            }
            catch (Exception ex)
            {
                orthoWin = null;
                ErrorLog.Add(ex, "Abrir ortodoncia");
                MessageBox.Show(this, ex.Message, "No se pudo abrir el módulo de ortodoncia", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
