using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        DentureWindow dentureWin;

        void Denture_Click(object sender, RoutedEventArgs e)
        {
            if (dentureWin != null) { dentureWin.Activate(); return; }
            dentureWin = new DentureWindow { Owner = this };
            dentureWin.Closed += (s, a) => dentureWin = null;
            dentureWin.Show();
        }
    }
}
