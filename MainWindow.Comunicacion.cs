using System;
using System.Collections.Generic;
using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        ComunicacionWindow comWin;

        void Comunicacion_Click(object sender, RoutedEventArgs e)
        {
            if (comWin != null) { comWin.Activate(); return; }
            comWin = new ComunicacionWindow(() => new Dictionary<string, string>
            {
                { "paciente", patient?.Name ?? "" }, { "documento", patient?.Document ?? "" }, { "profesional", patient?.Professional ?? "" },
                { "consultorio", patient?.Clinic ?? "" }, { "fecha", DateTime.Today.ToString("dd/MM/yyyy") },
                { "cefalometria", craneoWin == null ? "" : craneoWin.Report() }
            }, patient?.LogoPath) { Owner = this };
            comWin.Closed += (s, a) => comWin = null;
            comWin.Show();
        }
    }
}
