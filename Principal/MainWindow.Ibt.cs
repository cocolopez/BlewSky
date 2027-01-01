using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        IbtWindow ibtWin;

        void Ibt_Click(object sender, RoutedEventArgs e)
        {
            if (ibtWin != null) { ibtWin.Activate(); return; }
            ibtWin = new IbtWindow(orthoCase, () => SetStatus("IBT: caso actualizado (se guarda con el .bsproj).")) { Owner = this };
            ibtWin.Closed += (s, a) => ibtWin = null;
            ibtWin.Show();
        }
    }
}
