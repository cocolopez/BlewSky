using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        CadWindow cadWin;
        System.Text.Json.Nodes.JsonNode cadWork;

        void Cad_Click(object sender, RoutedEventArgs e)
        {
            if (cadWin != null) { cadWin.Activate(); return; }
            cadWin = new CadWindow { Owner = this };
            if (cadWork != null) cadWin.Restore(cadWork);
            cadWin.Closing += (s, a) => cadWork = cadWin.Capture() ?? cadWork;
            cadWin.Closed += (s, a) => cadWin = null;
            cadWin.Show();
        }
    }
}
