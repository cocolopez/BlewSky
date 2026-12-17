using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace ImplantPlan
{
    public partial class ImpressionCtWindow : Window
    {
        public string Folder { get; private set; }
        public double MarkerHU { get; private set; }
        public double SurfaceHU { get; private set; }

        public ImpressionCtWindow(double markerHu)
        {
            InitializeComponent();
            MarkerBox.Text = markerHu.ToString("0", CultureInfo.InvariantCulture);
        }

        static bool Num(string s, out double d)
        {
            return double.TryParse((s ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out d);
        }

        void Browse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFolderDialog { Title = "Carpeta con los cortes DICOM de la TC del modelo" };
            if (dlg.ShowDialog(this) == true) FolderBox.Text = dlg.FolderName;
        }

        void Ok_Click(object sender, RoutedEventArgs e)
        {
            double m, s;
            if (string.IsNullOrWhiteSpace(FolderBox.Text) || !Directory.Exists(FolderBox.Text)) { MessageBox.Show(this, "Elegí la carpeta DICOM de la TC del modelo."); return; }
            if (!Num(MarkerBox.Text, out m) || !Num(SurfaceBox.Text, out s)) { MessageBox.Show(this, "Los umbrales tienen que ser números."); return; }
            Folder = FolderBox.Text; MarkerHU = m; SurfaceHU = s;
            DialogResult = true;
        }
    }
}
