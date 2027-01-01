using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        void ImportCsv_Click(object sender, RoutedEventArgs e)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "CSV (*.csv)|*.csv", Title = "marca;modelo;diámetros;largos;cónico;fuente" };
            if (d.ShowDialog(this) != true) return;
            try
            {
                var errors = new List<string>();
                var added = CatalogCsv.Parse(File.ReadAllLines(d.FileName), errors);
                if (added.Count > 0)
                {
                    string warn; var list = Catalog.Load(out warn);
                    if (warn != null) { MessageBox.Show(this, warn, "Importar"); return; }
                    list.RemoveAll(m => added.Any(a => a.Display == m.Display));
                    list.AddRange(added);
                    Catalog.Save(list); LoadCatalog();
                }
                MessageBox.Show(this, added.Count + " modelos importados.\n" + string.Join("\n", errors.Take(8)), "Importar implantes");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Importar implantes"); MessageBox.Show(this, ex.Message, "Importar"); }
        }

        static double? Ask(Window owner, string question, string initial)
        {
            var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 6) };
            var ok = new Button { Content = "Aceptar", IsDefault = true };
            var panel = new StackPanel { Margin = new Thickness(12) };
            panel.Children.Add(new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(box); panel.Children.Add(ok);
            var w = new Window { Title = "Blewsky", Content = panel, Width = 360, SizeToContent = SizeToContent.Height, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            ok.Click += (s, e) => w.DialogResult = true;
            double v;
            if (w.ShowDialog() != true || !double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v <= 0) return null;
            return v;
        }

        void FitTest_Click(object sender, RoutedEventArgs e)
        {
            var outer = Ask(this, "Diámetro externo del manguito (mm, de 3 a 12)", "6");
            if (outer == null || outer < 3 || outer > 12) return;
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = "prueba_ajuste.stl" };
            if (d.ShowDialog(this) != true) return;
            try
            {
                MeshTools.WriteStl(d.FileName, FitTest.Plate(outer.Value), "prueba");
                MessageBox.Show(this, "Imprimila y probá el manguito. La muesca marca la holgura 0; siguen 0,05, 0,10, 0,15 y 0,20 mm (en diámetro).", "Prueba de ajuste");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Prueba de ajuste"); MessageBox.Show(this, ex.Message, "Prueba de ajuste"); }
        }

        void VerifyMeasure_Click(object sender, RoutedEventArgs e)
        {
            var real = Ask(this, "Medida real del objeto de referencia (mm)", "10");
            if (real == null) return;
            var measured = Ask(this, "Medida que da Blewsky sobre el CBCT (mm)", "10");
            if (measured == null) return;
            double error = measured.Value - real.Value;
            var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ";" + real + ";" + measured + ";" + error.ToString("0.00");
            try { Directory.CreateDirectory(AppPaths.DataDir); File.AppendAllText(Path.Combine(AppPaths.DataDir, "verificaciones.csv"), line + Environment.NewLine); }
            catch (Exception ex) { ErrorLog.Add(ex, "Verificación"); }
            MessageBox.Show(this, "Diferencia: " + error.ToString("0.00") + " mm (" + (100 * error / real.Value).ToString("0.0") + " %). Quedó en verificaciones.csv.", "Verificación de medida");
        }
    }
}
