using System;
using System.Windows;

namespace ImplantPlan
{
    public partial class RequestModelsWindow : Window
    {
        public RequestModelsWindow(PatientInfo p)
        {
            InitializeComponent();
            string who = string.IsNullOrWhiteSpace(p == null ? "" : p.Professional) ? "[Tu nombre]" : p.Professional;
            string lic = (p == null || string.IsNullOrWhiteSpace(p.License)) ? "" : " (Mat. " + p.License + ")";
            string clinic = (p == null || string.IsNullOrWhiteSpace(p.Clinic)) ? "[Tu consultorio]" : p.Clinic;
            Body.Text =
"Asunto: Solicitud de archivos CAD/STL de implantes para planificación digital\r\n\r\n" +
"Buenos días,\r\n\r\n" +
"Soy " + who + lic + ", odontólogo/a en " + clinic + ". Utilizo un software de planificación implantológica propio (Blewsky) para diseñar cirugías guiadas, y quisiera trabajar con las medidas y la geometría oficiales de sus implantes.\r\n\r\n" +
"¿Podrían enviarme, para uso en planificación digital?\r\n" +
"  1. Archivos STL/CAD (o formatos compatibles) de cada implante, indicando diámetro, longitud y conexión.\r\n" +
"  2. La tabla de medidas vigente (diámetro de plataforma, diámetro apical, longitud) por modelo.\r\n" +
"  3. Los datos del kit de cirugía guiada y de los manguitos/tubos compatibles (diámetros interno y externo, altura).\r\n" +
"  4. Las condiciones de uso de esos archivos (licencia, restricciones).\r\n\r\n" +
"Quedo atento/a a su respuesta y a cualquier requisito que necesiten de mi parte.\r\n\r\n" +
"Saludos cordiales,\r\n" + who + lic + "\r\n" + clinic + "\r\n";
        }

        void Copy_Click(object sender, RoutedEventArgs e)
        {
            try { Clipboard.SetText(Body.Text); } catch (Exception) { }
        }
    }
}
