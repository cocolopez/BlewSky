using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ImplantPlan
{
    /// <summary>Panel único de impresión e informe del caso.</summary>
    public partial class MainWindow
    {
        List<(string Nombre, TriMesh Malla)> MallasDelCaso()
        {
            var r = new List<(string Nombre, TriMesh Malla)>();
            if (scanOrig != null) r.Add(("Escaneo", scanAligned && scanXf != null ? scanXf.Apply(scanOrig) : scanOrig));
            if (guideMesh != null && !GuiaDesactualizada()) r.Add(("Guia", guideMesh));
            if (orthoCase?.UpperMesh != null) r.Add(("Arcada superior", orthoCase.UpperMesh));
            if (orthoCase?.LowerMesh != null) r.Add(("Arcada inferior", orthoCase.LowerMesh));
            // resultados guardados de prótesis y coronas
            try
            {
                var denture = dentureWin != null ? dentureWin.Capture() : dentureWork;
                var basePart = denture?["BasePart"]; var teethPart = denture?["TeethPart"];
                if (basePart != null) r.Add(("Protesis base", DentureWindow.Decode(basePart.GetValue<string>())));
                if (teethPart != null) r.Add(("Protesis dientes", DentureWindow.Decode(teethPart.GetValue<string>())));
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Mallas del caso"); }
            try
            {
                var cad = (cadWin != null ? cadWin.Capture() : cadWork)?["Result"];
                if (cad != null) r.Add(("Restauracion", DentureWindow.Decode(cad.GetValue<string>())));
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Mallas del caso"); }
            return r;
        }

        void Imprimir_Click(object sender, RoutedEventArgs e)
        {
            var meshes = MallasDelCaso();
            if (meshes.Count == 0) { MessageBox.Show(this, "El caso todavía no tiene mallas para imprimir."); return; }
            var panel = new StackPanel { Margin = new Thickness(10) };
            var checks = meshes.Select(m => new CheckBox { Content = m.Nombre, IsChecked = m.Nombre == "Guia" }).ToList();
            foreach (var c in checks) panel.Children.Add(c);
            var profiles = new List<PrintProfile>();
            try { profiles = Casos.Leer<List<PrintProfile>>(Path.Combine(AppPaths.DataDir, "perfiles_impresora.json")); }
            catch (Exception ex) { ErrorLog.Add(ex, "Perfiles"); }
            if (profiles.Count == 0) profiles.Add(new PrintProfile());
            var profile = new ComboBox { ItemsSource = profiles, DisplayMemberPath = "Name", SelectedIndex = 0, Margin = new Thickness(0, 8, 0, 8) };
            var go = new Button { Content = "Exportar para imprimir..." };
            panel.Children.Add(profile); panel.Children.Add(go);
            var w = new Window { Title = "Imprimir", Width = 360, SizeToContent = SizeToContent.Height, Owner = this, Content = panel };
            go.Click += (s, a) =>
            {
                var chosen = meshes.Where((m, i) => checks[i].IsChecked == true).ToList();
                if (chosen.Count == 0) return;
                if (chosen.Any(m => m.Nombre == "Guia") && !ConfirmarSeguridad()) return;
                var d = new Microsoft.Win32.OpenFolderDialog { Title = "Carpeta de salida" };
                if (d.ShowDialog(w) != true) return;
                try
                {
                    var who = string.Concat((patient?.Name ?? "paciente").Split(Path.GetInvalidFileNameChars())).Trim().Replace(' ', '_');
                    if (who.Length == 0) who = "paciente";
                    var p = (PrintProfile)profile.SelectedItem;
                    foreach (var m in chosen)
                        MeshTools.WriteStl(Path.Combine(d.FolderName, who + "_" + m.Nombre.Replace(' ', '_') + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".stl"), PrintPrep.Prepare(m.Malla, p), m.Nombre);
                    MessageBox.Show(w, chosen.Count + " STL exportados con el perfil " + p.Name + ".");
                }
                catch (Exception ex) { ErrorLog.Add(ex, "Imprimir"); MessageBox.Show(w, Mensajes.Explicar(ex)); }
            };
            w.Show();
        }

        void InformeCaso_Click(object sender, RoutedEventArgs e)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = "informe_" + DateTime.Now.ToString("yyyyMMdd") + ".pdf" };
            if (d.ShowDialog(this) != true) return;
            try
            {
                // la misma ventana de informes, sin mostrarla: plantilla, tablas y una captura de la vista actual
                var report = new ComunicacionWindow(CamposInforme, patient?.LogoPath);
                report.InformeRapido(d.FileName, this);
                report.Close();
                SetStatus("Informe guardado: " + d.FileName);
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Informe"); MessageBox.Show(this, Mensajes.Explicar(ex), "Informe"); }
        }
    }
}
