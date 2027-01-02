using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace ImplantPlan
{
    /// <summary>Recorrido de implantes, avisos de seguridad y guardado automático.</summary>
    public partial class MainWindow
    {
        Window guiaWin;
        bool autoGuardando;
        // un archivo por proceso: dos ventanas del programa no se pisan ni se "recuperan" entre sí
        static string AutoGuardado { get { return Path.Combine(AppPaths.DataDir, "autoguardado-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".bsproj"); } }

        /// <summary>El autoguardado más reciente de un programa que ya no está abierto, o null.</summary>
        static string AutoGuardadoHuerfano()
        {
            if (!Directory.Exists(AppPaths.DataDir)) return null;
            var mine = System.Diagnostics.Process.GetCurrentProcess();
            var running = System.Diagnostics.Process.GetProcessesByName(mine.ProcessName).Where(p => p.Id != mine.Id).Select(p => p.Id).ToList();
            return Directory.GetFiles(AppPaths.DataDir, "autoguardado*.bsproj")
                .Where(f => !f.EndsWith(".anterior.bsproj"))
                .Where(f => { int id; return !int.TryParse(Path.GetFileNameWithoutExtension(f).Replace("autoguardado-", ""), out id) || !running.Contains(id); })
                .OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
        }

        void IniciarFlujo()
        {
            CasoActual.Mallas = MallasDelCaso;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            timer.Tick += async (s, e) =>
            {
                if (autoGuardando || !IsEnabled || (vol == null && implants.Count == 0 && !HayTrabajos())) return;
                autoGuardando = true;
                try
                {
                    Directory.CreateDirectory(AppPaths.DataDir);
                    Dictionary<string, TriMesh> meshes;
                    var proj = BuildBsProject(out meshes);
                    var temp = AutoGuardado + ".tmp";
                    await Task.Run(() => BsProjectFile.Save(temp, proj, meshes));
                    File.Copy(temp, AutoGuardado, true); File.Delete(temp);
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Guardado automático"); }
                autoGuardando = false;
            };
            Loaded += async (s, e) =>
            {
                try
                {
                    // si quedó el archivo, la vez anterior el programa no se cerró normalmente
                    var orphan = AutoGuardadoHuerfano();
                    if (orphan != null)
                    {
                        var previous = Path.Combine(AppPaths.DataDir, "autoguardado.anterior.bsproj");
                        File.Copy(orphan, previous, true); File.Delete(orphan);
                        var fecha = File.GetLastWriteTime(previous).ToString("dd/MM HH:mm");
                        if (MessageBox.Show(this, "Hay un trabajo sin cerrar del " + fecha + ". ¿Recuperarlo?", "Recuperación", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                            await OpenBsProjFile(previous);
                    }
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Recuperación"); }
                AplicarPreferencias();
                timer.Start();
            };
            Closed += (s, e) => { timer.Stop(); try { File.Delete(AutoGuardado); } catch (Exception ex) { ErrorLog.Add(ex, "Guardado automático"); } };
        }

        List<string> AvisosSeguridad()
        {
            Func<Point3D, System.Numerics.Vector3> v = p => new System.Numerics.Vector3((float)p.X, (float)p.Y, (float)p.Z);
            var list = implants.Where(i => !EsEndo(i)).Select(i => (v(i.Head), v(i.Apex), i.Dia)).ToList();
            var r = Seguridad.Revisar(list, nerve.Select(v).ToList());
            if (vol != null) r.AddRange(Hueso.Revisar(p => vol.Sample(p.X, p.Y, p.Z), list));
            // accesos endodónticos: solo se controla el nervio
            if (nerve.Count > 1)
                foreach (var a in implants.Where(EsEndo))
                    for (int k = 0; k + 1 < nerve.Count; k++)
                        if (Seguridad.Distancia(v(a.Head), v(a.Apex), v(nerve[k]), v(nerve[k + 1])) < 2)
                        { r.Add("Acceso endodóntico: a menos de 2 mm del nervio."); break; }
            return r;
        }

        /// <summary>False si hay avisos y el profesional decide no seguir.</summary>
        bool ConfirmarSeguridad()
        {
            var avisos = AvisosSeguridad();
            return avisos.Count == 0 || MessageBox.Show(this, string.Join("\n", avisos) + "\n\n¿Exportar igual?", "Avisos de seguridad",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        void Guia_Click(object sender, RoutedEventArgs e)
        {
            if (guiaWin != null) { guiaWin.Activate(); return; }
            var panel = new StackPanel { Margin = new Thickness(10) };
            var pasos = new (string Nombre, Func<bool> Hecho, string Boton, Action Accion)[]
            {
                ("1. Abrir el CBCT", () => vol != null, "Abrir", () => OpenDicom_Click(this, new RoutedEventArgs())),
                ("2. Marcar el arco en la vista axial (3 puntos o más)", () => arch.Count >= 3, null, null),
                ("3. Trazar el nervio (solo mandíbula)", () => nerve.Count > 1, "Trazar solo", () => AutoNerve_Click(this, new RoutedEventArgs())),
                ("4. Importar el escaneo", () => scanOrig != null, "Importar", () => ImportScan_Click(this, new RoutedEventArgs())),
                ("5. Alinear el escaneo con el CBCT", () => scanAligned, "Alinear", () => AlignScan_Click(this, new RoutedEventArgs())),
                ("6. Ubicar los implantes", () => implants.Count > 0, "Agregar", () => AddImplant_Click(this, new RoutedEventArgs())),
                ("7. Generar la guía", () => guideMesh != null && !GuiaDesactualizada(), "Generar", () => GenGuide_Click(this, new RoutedEventArgs())),
                ("8. Exportar la guía", () => false, "Exportar", () => ExportGuide_Click(this, new RoutedEventArgs())),
                ("9. Informe", () => false, "Crear", () => ExportReport_Click(this, new RoutedEventArgs()))
            };
            var marks = new List<TextBlock>();
            foreach (var paso in pasos)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                if (paso.Boton != null)
                {
                    var b = new Button { Content = paso.Boton, Width = 90 };
                    b.Click += (s, a) => paso.Accion();
                    DockPanel.SetDock(b, Dock.Right); row.Children.Add(b);
                }
                var text = new TextBlock { TextWrapping = TextWrapping.Wrap };
                marks.Add(text); row.Children.Add(text); panel.Children.Add(row);
            }
            var warnings = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick, Margin = new Thickness(0, 10, 0, 0) };
            panel.Children.Add(warnings);
            Action refresh = () =>
            {
                for (int i = 0; i < pasos.Length; i++) marks[i].Text = (pasos[i].Hecho() ? "✔ " : "○ ") + pasos[i].Nombre;
                warnings.Text = string.Join("\n", AvisosSeguridad());
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (s, a) => refresh();
            guiaWin = new Window { Title = "Implantes paso a paso", Width = 430, SizeToContent = SizeToContent.Height, Owner = this, Content = panel };
            guiaWin.Closed += (s, a) => { timer.Stop(); guiaWin = null; };
            refresh(); timer.Start(); guiaWin.Show();
        }
    }
}
