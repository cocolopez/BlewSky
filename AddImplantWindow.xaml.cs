using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace ImplantPlan
{
    public partial class AddImplantWindow : Window
    {
        public sealed class SizeRow
        {
            public string Label { get; set; }
            public double Dia, Len, Apical;
            public string ApicalText { get { return Apical.ToString("0.00", CultureInfo.InvariantCulture) + " mm"; } }
            public string OcclusalText { get { return Dia.ToString("0.00", CultureInfo.InvariantCulture) + " mm"; } }
            public string LengthText { get { return Len.ToString("0.#", CultureInfo.InvariantCulture) + " mm"; } }
        }

        readonly List<ImplantModel> catalog;
        readonly List<SleeveModel> sleeves;
        bool busy;

        public ImplantModel Model { get; private set; }
        public double Dia { get; private set; }
        public double Len { get; private set; }
        public bool Inferior { get; private set; }
        public SleeveModel Sleeve { get; private set; }

        public AddImplantWindow(List<ImplantModel> catalog, List<SleeveModel> sleeves, ImplantModel current, double dia, double len, bool inferior, SleeveModel curSleeve)
        {
            InitializeComponent();
            this.catalog = catalog; this.sleeves = sleeves;
            busy = true;
            RbMand.IsChecked = inferior; RbMax.IsChecked = !inferior;
            BrandCombo.ItemsSource = catalog.Select(m => m.Brand).Distinct().ToList();
            BrandCombo.SelectedItem = current != null ? current.Brand : catalog[0].Brand;
            SleeveBox.ItemsSource = sleeves;
            SleeveBox.SelectedItem = curSleeve != null && sleeves.Contains(curSleeve) ? curSleeve : sleeves.FirstOrDefault();
            busy = false;
            FillTypes(current);
            SelectSize(dia, len);
            UpdateSleeveInfo();
        }

        void FillTypes(ImplantModel prefer)
        {
            string brand = BrandCombo.SelectedItem as string;
            var list = catalog.Where(m => m.Brand == brand).ToList();
            busy = true;
            TypeCombo.ItemsSource = list;
            TypeCombo.SelectedItem = prefer != null && list.Contains(prefer) ? prefer : list.FirstOrDefault();
            busy = false;
            FillSizes();
        }

        void FillSizes()
        {
            var m = TypeCombo.SelectedItem as ImplantModel;
            Model = m;
            if (m == null) { SizeList.ItemsSource = null; return; }
            var rows = new List<SizeRow>();
            foreach (var d in m.Diameters)
                foreach (var l in m.Lengths)
                    rows.Add(new SizeRow
                    {
                        Label = "Ø" + d.ToString("0.##", CultureInfo.InvariantCulture) + " x " + l.ToString("0.#", CultureInfo.InvariantCulture),
                        Dia = d, Len = l, Apical = m.Tapered ? Math.Round(d * m.ApexRatio, 2) : d
                    });
            busy = true;
            SizeList.ItemsSource = rows;
            busy = false;
            DescText.Text = m.Display + "\n\n" + (m.Tapered ? "Cuerpo cónico (ápice ≈ " + (m.ApexRatio * 100).ToString("0") + " % de la plataforma)." : "Cuerpo cilíndrico.")
                + "\n\n" + (string.IsNullOrEmpty(m.Note) ? "" : "Origen de las medidas: " + m.Note);
        }

        void SelectSize(double dia, double len)
        {
            var rows = SizeList.ItemsSource as List<SizeRow>;
            if (rows == null || rows.Count == 0) return;
            var best = rows.OrderBy(r => Math.Abs(r.Dia - dia) * 10 + Math.Abs(r.Len - len)).First();
            SizeList.SelectedItem = best;
            SizeList.ScrollIntoView(best);
        }

        void Brand_Changed(object sender, SelectionChangedEventArgs e) { if (!busy) FillTypes(null); }
        void Type_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (busy) return;
            double d = Dia > 0 ? Dia : 4.1, l = Len > 0 ? Len : 10;
            FillSizes(); SelectSize(d, l);
        }

        void Size_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (busy) return;
            var r = SizeList.SelectedItem as SizeRow;
            if (r == null || Model == null) return;
            Dia = r.Dia; Len = r.Len;
            UpdatePreview();
        }

        void Sleeve_Changed(object sender, SelectionChangedEventArgs e) { if (!busy) UpdateSleeveInfo(); }

        void UpdateSleeveInfo()
        {
            var s = SleeveBox.SelectedItem as SleeveModel;
            if (s == null) { SleeveInfo.Text = ""; return; }
            SleeveInfo.Text = s.Inner > 0
                ? "Diámetro interno " + s.Inner.ToString("0.##", CultureInfo.InvariantCulture) + " mm · externo " + (s.Outer > 0 ? s.Outer.ToString("0.##", CultureInfo.InvariantCulture) : "automático") + " mm · altura " + (s.Height > 0 ? s.Height.ToString("0.##", CultureInfo.InvariantCulture) : "6") + " mm"
                : "Se calcula con el diámetro del implante + 0,6 mm.";
        }

        void UpdatePreview()
        {
            Preview.Children.Clear();
            Preview.Children.Add(new DefaultLights());
            var m = Model;
            if (m == null || Dia <= 0) return;
            MeshGeometry3D mesh = null;
            if (!string.IsNullOrWhiteSpace(m.MeshFile))
            {
                try
                {
                    var im = new ImplantItem { Dia = Dia, Len = Len, Inferior = true, Head = new Point3D(0, 0, 0) };
                    mesh = ImplantMesh.Build(im, m.MeshFile);
                }
                catch { mesh = null; }
            }
            if (mesh == null) mesh = Revolve(Dia, Len, m.Tapered, m.ApexRatio);
            var mat = new MaterialGroup();
            mat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xC8, 0xD3, 0xDE))));
            mat.Children.Add(new SpecularMaterial(Brushes.White, 60));
            Preview.Children.Add(new ModelVisual3D { Content = new GeometryModel3D(mesh, mat) { BackMaterial = mat } });
            Preview.ZoomExtents();
        }

        /// <summary>Implante genérico por revolución: collar, cuerpo con roscas y ápice, plataforma arriba (Z=0), ápice hacia abajo.</summary>
        static MeshGeometry3D Revolve(double dia, double len, bool tapered, double apexRatio)
        {
            var prof = new List<Point>();   // (radio, z)
            double r0 = dia / 2, collar = Math.Min(1.0, len * 0.12);
            Func<double, double> rAt = z => tapered ? r0 * (1 - (1 - apexRatio) * Math.Min(1, Math.Max(0, (-z - collar) / Math.Max(0.1, len - collar)))) : r0;
            prof.Add(new Point(0, 0));
            prof.Add(new Point(r0, 0));
            prof.Add(new Point(r0, -collar));
            double pitch = 0.8; int n = Math.Max(2, (int)((len - collar) / (pitch / 2)));
            for (int i = 1; i <= n; i++)
            {
                double z = -collar - (len - collar) * i / n;
                double r = rAt(z) * (i % 2 == 1 ? 0.88 : 1.0);
                if (i >= n - 1) r = rAt(z) * 0.55 * (i == n ? 0.4 : 1);   // ápice redondeado
                prof.Add(new Point(r, z));
            }
            prof.Add(new Point(0, -len));
            int seg = 40;
            var pos = new Point3DCollection(); var idx = new Int32Collection();
            for (int i = 0; i < prof.Count; i++)
                for (int j = 0; j <= seg; j++)
                {
                    double a = 2 * Math.PI * j / seg;
                    pos.Add(new Point3D(prof[i].X * Math.Cos(a), prof[i].X * Math.Sin(a), prof[i].Y));
                }
            for (int i = 0; i < prof.Count - 1; i++)
                for (int j = 0; j < seg; j++)
                {
                    int a = i * (seg + 1) + j, b = a + 1, c = a + seg + 1, d = c + 1;
                    idx.Add(a); idx.Add(c); idx.Add(b);
                    idx.Add(b); idx.Add(c); idx.Add(d);
                }
            var g = new MeshGeometry3D { Positions = pos, TriangleIndices = idx };
            g.Normals = null;
            return g;
        }

        void Ok_Click(object sender, RoutedEventArgs e)
        {
            if (Model == null || Dia <= 0) { MessageBox.Show(this, "Elegí un modelo y una medida de la tabla."); return; }
            Inferior = RbMand.IsChecked == true;
            Sleeve = SleeveBox.SelectedItem as SleeveModel;
            DialogResult = true;
        }
    }
}
