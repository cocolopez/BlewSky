using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using Microsoft.Win32;

namespace ImplantPlan
{
    public partial class ImportModelWindow : Window
    {
        public ImplantModel Result { get; private set; }

        public ImportModelWindow() { InitializeComponent(); }

        static double[] Parse(string s)
        {
            var r = new List<double>();
            foreach (var part in (s ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                double d;
                if (!double.TryParse(part.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d <= 0) return null;
                r.Add(d);
            }
            return r.Count == 0 ? null : r.Distinct().OrderBy(x => x).ToArray();
        }

        static string Safe(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s) sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
            return sb.ToString();
        }

        void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "STL (*.stl)|*.stl", Title = "STL del implante" };
            if (dlg.ShowDialog(this) != true) return;
            FileBox.Text = dlg.FileName;
            if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
        }

        void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (!File.Exists(FileBox.Text)) { MessageBox.Show(this, "Elegí el archivo STL."); return; }
            if (string.IsNullOrWhiteSpace(BrandBox.Text) || string.IsNullOrWhiteSpace(NameBox.Text)) { MessageBox.Show(this, "Completá la marca y el nombre del modelo."); return; }
            var dia = Parse(DiaBox.Text); var len = Parse(LenBox.Text);
            if (dia == null || len == null) { MessageBox.Show(this, "Revisá los diámetros y las longitudes (números positivos separados por coma)."); return; }
            double apex, sleeve;
            if (!double.TryParse(ApexBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out apex) || apex <= 0.2 || apex > 1) apex = 0.75;
            if (!double.TryParse(SleeveBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out sleeve) || sleeve < 0) sleeve = 0;
            try
            {
                // el archivo se copia a la carpeta de modelos para que el plan no dependa de dónde estaba
                var folder = ImplantMesh.Folder;
                Directory.CreateDirectory(folder);
                string name = Safe(BrandBox.Text.Trim()) + "_" + Safe(NameBox.Text.Trim()) + ".stl";
                File.Copy(FileBox.Text, Path.Combine(folder, name), true);
                Result = new ImplantModel
                {
                    Brand = BrandBox.Text.Trim(),
                    Name = NameBox.Text.Trim(),
                    Diameters = dia,
                    Lengths = len,
                    Tapered = TaperBox.IsChecked == true,
                    ApexRatio = apex,
                    SleeveDia = sleeve,
                    MeshFile = name,
                    Note = NoteBox.Text.Trim()
                };
                DialogResult = true;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo importar el modelo"); }
        }
    }
}
