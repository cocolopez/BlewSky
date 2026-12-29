using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        CraneoWindow craneoWin;
        System.Text.Json.Nodes.JsonNode craneoWork;

        void Craneo_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { SetStatus("Abrí primero un CBCT."); return; }
            if (craneoWin != null) { craneoWin.Activate(); return; }
            craneoWin = new CraneoWindow(vol) { Owner = this };
            if (craneoWork != null) craneoWin.Restore(craneoWork);
            craneoWin.Closing += (s, a) => craneoWork = craneoWin.Capture();
            craneoWin.Closed += (s, a) => craneoWin = null;
            craneoWin.Show();
        }
    }
}
