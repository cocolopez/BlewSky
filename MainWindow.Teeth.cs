using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        List<ToothSeg> teeth = new List<ToothSeg>();
        readonly List<GeometryModel3D> toothModels = new List<GeometryModel3D>();

        static readonly Color[] ToothColors =
        {
            Color.FromRgb(250, 246, 232), Color.FromRgb(214, 232, 250), Color.FromRgb(250, 232, 214), Color.FromRgb(224, 244, 226),
            Color.FromRgb(240, 224, 244), Color.FromRgb(250, 244, 200), Color.FromRgb(206, 238, 240), Color.FromRgb(250, 218, 222)
        };

        void ResetTeeth()
        {
            teeth = new List<ToothSeg>(); toothModels.Clear();
        }

        void AddTeethModels()
        {
            if (ShowTeeth == null || ShowTeeth.IsChecked != true) return;
            foreach (var m in toothModels) View3D.Children.Add(new ModelVisual3D { Content = m });
        }

        async void SegmentTeeth_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { MessageBox.Show(this, "Primero cargá un volumen."); return; }
            if (curve == null)
            {
                var r = MessageBox.Show(this, "Todavía no marcaste el arco dentario. Sin arco se busca en todo el volumen: tarda más y puede mezclar otras estructuras densas.\n\n¿Continuar igual?", "Segmentar dientes", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (r != MessageBoxResult.Yes) return;
            }
            var v = vol; var cv = curve;
            double boneThr = Num(ThrBox, 300), band = Math.Max(4, Num(ToothBandBox, 14)), tt = Num(ToothThrBox, 0);
            try
            {
                IsEnabled = false;
                Action<string> lg = s => Dispatcher.BeginInvoke(new Action(() => SetStatus(s)));
                double used = 0;
                var list = await Task.Run(() =>
                {
                    double u;
                    var l = Segmenter.Teeth(v, boneThr, cv, band, tt, out u, lg);
                    used = u;
                    return l;
                });
                teeth = list;
                toothModels.Clear();
                for (int i = 0; i < teeth.Count; i++)
                    toothModels.Add(MakeModel(ToGeometry(teeth[i].Mesh), ToothColors[i % ToothColors.Length]));
                ShowTeeth.IsChecked = true;
                Rebuild3D();
                Tabs.SelectedIndex = 0;
                SetStatus(teeth.Count == 0
                    ? "No se encontraron piezas con el umbral " + used.ToString("0") + ". Probá bajar el umbral de dientes."
                    : teeth.Count + " pieza(s) densas detectadas (umbral " + used.ToString("0") + "). Revisalas en el 3D: es una ayuda aproximada. Podés medir la distancia a los implantes.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "No se pudieron segmentar los dientes", MessageBoxButton.OK, MessageBoxImage.Warning);
                SetStatus("Segmentación de dientes cancelada.");
            }
            finally { IsEnabled = true; }
        }

        void ClearTeeth_Click(object sender, RoutedEventArgs e)
        {
            ResetTeeth();
            Rebuild3D();
            SetStatus("Se quitaron los dientes segmentados.");
        }

        void ExportTeeth_Click(object sender, RoutedEventArgs e)
        {
            if (teeth.Count == 0) { MessageBox.Show(this, "Todavía no hay dientes segmentados."); return; }
            var dlg = new SaveFileDialog { Filter = "STL (*.stl)|*.stl", FileName = "dientes_segmentados.stl" };
            if (dlg.ShowDialog(this) != true) return;
            MeshTools.WriteStl(dlg.FileName, Segmenter.Merge(teeth.Select(t => t.Mesh)), "Dientes segmentados Blewsky");
            SetStatus("Exportado: " + dlg.FileName);
        }

        /// <summary>Distancia mínima entre cada implante (su cuerpo) y las piezas segmentadas.</summary>
        void ToothDistance_Click(object sender, RoutedEventArgs e)
        {
            if (teeth.Count == 0) { MessageBox.Show(this, "Primero segmentá los dientes."); return; }
            if (implants.Count == 0) { MessageBox.Show(this, "Colocá al menos un implante."); return; }
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            int k = 0;
            foreach (var im in implants)
            {
                k++;
                double best = double.MaxValue; int bestId = 0;
                double ax = im.Head.X, ay = im.Head.Y, az = im.Head.Z;
                double bx = im.Apex.X - ax, by = im.Apex.Y - ay, bz = im.Apex.Z - az;
                double l2 = Math.Max(1e-9, bx * bx + by * by + bz * bz);
                foreach (var t in teeth)
                    foreach (var p in t.Mesh.V)
                    {
                        double px = p.X - ax, py = p.Y - ay, pz = p.Z - az;
                        double u = (px * bx + py * by + pz * bz) / l2;
                        u = u < 0 ? 0 : (u > 1 ? 1 : u);
                        double dx = px - bx * u, dy = py - by * u, dz = pz - bz * u;
                        double d2 = dx * dx + dy * dy + dz * dz;
                        if (d2 < best) { best = d2; bestId = t.Id; }
                    }
                double gap = Math.Sqrt(best) - im.Dia / 2;
                sb.AppendLine("Implante " + k + ": " + gap.ToString("0.0", inv) + " mm hasta la pieza " + bestId + (gap < 1.5 ? "   <-- menos de 1,5 mm" : ""));
            }
            sb.AppendLine();
            sb.AppendLine("La distancia es entre la superficie del implante y la pieza segmentada más cercana. 1,5 mm es una referencia habitual de mínima distancia a un diente vecino; confirmalo con tu criterio y los cortes.");
            MessageBox.Show(this, sb.ToString(), "Distancia a los dientes", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
