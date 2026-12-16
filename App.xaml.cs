using System;
using System.Windows;
using FellowOakDicom;
using FellowOakDicom.Imaging.NativeCodec;
using Microsoft.Extensions.DependencyInjection;

namespace ImplantPlan
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            try
            {
                // Códecs nativos: JPEG, JPEG-LS, JPEG 2000, RLE (series DICOM comprimidas)
                new DicomSetupBuilder()
                    .RegisterServices(s => s.AddFellowOakDicom().AddTranscoderManager<NativeTranscoderManager>())
                    .Build();
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudieron cargar los códecs DICOM (las series comprimidas no se podrán abrir):\n" + ex.Message,
                    "ImplantPlan", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            try
            {
                var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
                new SplashWindow(ver.Major + "." + ver.Minor + "." + ver.Build, AppPaths.Portable).Show();
            }
            catch (Exception) { }
            base.OnStartup(e);
        }
    }
}
