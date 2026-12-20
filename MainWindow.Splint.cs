using System;
using System.Windows;

namespace ImplantPlan
{
    /// <summary>Conexión del módulo Férulas con la ventana principal.</summary>
    public partial class MainWindow
    {
        SplintWindow splintWin;

        void Splint_Click(object sender, RoutedEventArgs e) { OpenSplintWindow(); }

        void OpenSplintWindow()
        {
            try
            {
                if (splintWin != null) { splintWin.Activate(); return; }
                splintWin = new SplintWindow(AddEditedModel) { Owner = this };
                splintWin.Closed += (s, a) => splintWin = null;
                splintWin.Show();
            }
            catch (Exception ex)
            {
                splintWin = null;
                ErrorLog.Add(ex, "Abrir módulo de férulas");
                MessageBox.Show(this, ex.Message, "No se pudo abrir el módulo de férulas", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
