using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        DentureWindow dentureWin;
        System.Text.Json.Nodes.JsonNode dentureWork;

        void Denture_Click(object sender, RoutedEventArgs e)
        {
            if (dentureWin != null) { dentureWin.Activate(); return; }
            dentureWin = new DentureWindow { Owner = this };
            if (dentureWork != null) dentureWin.Restore(dentureWork);
            dentureWin.Closing += (s, a) => dentureWork = dentureWin.Capture() ?? dentureWork;
            dentureWin.Closed += (s, a) => dentureWin = null;
            dentureWin.Show();
        }
    }
}
