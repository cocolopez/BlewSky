using System;
using System.Windows;
using FellowOakDicom;
using FellowOakDicom.Imaging.NativeCodec;
using Microsoft.Extensions.DependencyInjection;

namespace ImplantPlan
{
    public partial class App : Application
    {
        bool avisando;
        protected override void OnStartup(StartupEventArgs e)
        {
            // barra de título con los colores del programa en todas las ventanas
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
                new RoutedEventHandler((s, a) => { var w = s as Window; if (w != null) DwmHelper.Apply(w); }));
            // Registro de errores: las excepciones no controladas se anotan y el programa sigue abierto
            ErrorLog.InstallGlobalHandlers();
            DispatcherUnhandledException += (s, a) =>
            {
                ErrorLog.Add(a.Exception, "Interfaz");
                a.Handled = true;
                if (avisando) return;     // evita una cascada de mensajes
                avisando = true;
                MessageBox.Show(Mensajes.Explicar(a.Exception), "Blewsky", MessageBoxButton.OK, MessageBoxImage.Warning);
                avisando = false;
            };
            try
            {
                // Códecs nativos: JPEG, JPEG-LS, JPEG 2000, RLE (series DICOM comprimidas)
                new DicomSetupBuilder()
                    .RegisterServices(s => s.AddFellowOakDicom().AddTranscoderManager<NativeTranscoderManager>())
                    .Build();
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Códecs DICOM");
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
