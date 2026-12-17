using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace ImplantPlan
{
    /// <summary>
    /// Corte rotativo: un plano vertical que pasa por el punto de la cruz y que se puede girar de 0° a 360° alrededor del eje vertical.
    /// 0° = plano de derecha a izquierda del paciente (como el coronal); 90° = de adelante hacia atrás (como el sagital);
    /// 180° y 270° muestran los mismos planos vistos desde el lado opuesto.
    /// </summary>
    public partial class MainWindow
    {
        double rotAngle;                 // grados, 0..360
        double rotCx, rotCy;             // centro del plano cuando se dibujó
        const double RotHalf = 50.0;     // mm hacia cada lado del centro
        bool rotSync;

        void SetupRot()
        {
            RotView.Title = "CORTE ROTATIVO";
            RotView.Message = "Abrí una carpeta DICOM o cargá el caso de demostración";
            RotView.Proj = p =>
            {
                double a = rotAngle * Math.PI / 180, dx = Math.Cos(a), dy = Math.Sin(a);
                double rx = p.X - rotCx, ry = p.Y - rotCy;
                return (rx * dx + ry * dy + RotHalf, vol.ZTop - p.Z, -rx * dy + ry * dx);
            };
            RotView.Unproj = (u, v) =>
            {
                double a = rotAngle * Math.PI / 180, dx = Math.Cos(a), dy = Math.Sin(a);
                double o = u - RotHalf;
                return new Point3D(rotCx + dx * o, rotCy + dy * o, vol.ZTop - v);
            };
            RotView.Picked += View_Picked;
            RotView.PickEnd += View_PickEnd;
            RotView.LayoutChanged += DrawOverlay;
            RotView.Scrolled += (v, dir) => SetRotAngle(rotAngle + dir * 5);
        }

        bool RotVisible { get { return SideTabs != null && RotTab != null && SideTabs.SelectedItem == RotTab; } }

        void SetRotAngle(double deg)
        {
            deg = deg % 360; if (deg < 0) deg += 360;
            rotAngle = deg;
            rotSync = true;
            try { RotSlider.Value = deg; RotLabel.Text = deg.ToString("0") + "°"; }
            finally { rotSync = false; }
            if (vol == null) return;
            RenderRot();
            DrawOverlay(RotView);
            DrawOverlay(AxialView);
        }

        void RotSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (rotSync || !ready) return;
            SetRotAngle(RotSlider.Value);
        }

        void RotStep_Click(object sender, RoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            double d;
            if (fe == null || !double.TryParse(fe.Tag as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return;
            SetRotAngle(rotAngle + d);
        }

        void RotMenu_Click(object sender, RoutedEventArgs e)
        {
            SideTabs.SelectedItem = RotTab;
        }

        void SideTabs_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || vol == null || !ReferenceEquals(e.OriginalSource, SideTabs)) return;
            RefreshAll(true);
        }

        void RenderRot()
        {
            if (vol == null || !RotVisible) return;
            rotCx = cross.X; rotCy = cross.Y;
            double a = rotAngle * Math.PI / 180, dx = Math.Cos(a), dy = Math.Sin(a);
            double nx = -dy, ny = dx;
            double cx = rotCx, cy = rotCy;
            int nu = (int)(RotHalf * 2 / ArchCurve.Step) + 1, nv = vol.D;
            var buf = new byte[nu * nv];
            var vl = vol;
            Parallel.For(0, nu, c =>
            {
                double o = -RotHalf + c * ArchCurve.Step;
                double bx = cx + dx * o, by = cy + dy * o;
                for (int r = 0; r < nv; r++)
                {
                    double z = vl.ZTop - r * vl.Sz, s = 0;
                    for (int k = -1; k <= 1; k++) s += vl.Sample(bx + nx * k, by + ny * k, z);
                    buf[r * nu + c] = Lut(s / 3);
                }
            });
            RotView.SetImage(buf, nu, nv, ArchCurve.Step, vol.Sz);
            RotView.Info = "Ángulo " + rotAngle.ToString("0") + "°";
        }

        /// <summary>Traza del plano rotativo sobre la vista axial (se ve de qué lado se mira).</summary>
        void DrawRotTrace(SliceView v)
        {
            if (v != AxialView || !RotVisible) return;
            double a = rotAngle * Math.PI / 180, dx = Math.Cos(a), dy = Math.Sin(a);
            v.Line(cross.X - dx * RotHalf, cross.Y - dy * RotHalf, cross.X + dx * RotHalf, cross.Y + dy * RotHalf, Brushes.Aqua, 1.5, 0.9);
            v.Dot(cross.X + dx * RotHalf, cross.Y + dy * RotHalf, 4.5, Brushes.Aqua, Brushes.Black);
        }
    }
}
