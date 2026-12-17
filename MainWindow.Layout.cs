using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>
    /// Disposición de las vistas al estilo Blue Sky Plan: serie de cortes transversales, axial, coronal/sagital,
    /// 3D con la cabeza de orientación y panorámica; más los comandos de la barra superior.
    /// </summary>
    public partial class MainWindow
    {
        // =====================================================================
        //  Serie de cortes transversales (6 paneles; el del medio, con borde amarillo, es el principal)
        // =====================================================================
        SliceView[] crossViews;
        static readonly int[] crossOffsets = { -2, -1, 0, 1, 2, 3 };   // en múltiplos de la separación elegida
        double stripStepMm = 2.0;
        string stripKey = "";
        int lutVer;

        bool IsStripNeighbor(SliceView v)
        {
            return crossViews != null && !ReferenceEquals(v, CrossView) && Array.IndexOf(crossViews, v) >= 0;
        }

        int StripSamples { get { return Math.Max(1, (int)Math.Round(stripStepMm / ArchCurve.Step)); } }

        /// <summary>Posición en el arco del panel vecino (o -1 si cae fuera del arco).</summary>
        int StripIndex(int off)
        {
            if (curve == null || !hasFrame) return -1;
            int idx = fIdx + off * StripSamples;
            return (idx >= 0 && idx < curve.Count) ? idx : -1;
        }

        void InitLayout()
        {
            crossViews = new[] { CrossN2, CrossN1, CrossView, CrossP1, CrossP2, CrossP3 };
            for (int k = 0; k < crossViews.Length; k++)
            {
                int off = crossOffsets[k];
                var sv = crossViews[k];
                sv.Message = "Disponible cuando hay arco dentario";
                if (off == 0) continue;
                sv.Proj = p =>
                {
                    int idx = StripIndex(off);
                    if (idx < 0) return (0.0, 0.0, 999.0);
                    double rx = p.X - curve.X[idx], ry = p.Y - curve.Y[idx];
                    return (rx * curve.NX[idx] + ry * curve.NY[idx] + CrossHalf, vol.ZTop - p.Z, rx * curve.TX[idx] + ry * curve.TY[idx]);
                };
                sv.Unproj = (u, vv) =>
                {
                    int idx = StripIndex(off);
                    if (idx < 0) return null;
                    double o = u - CrossHalf;
                    return new Point3D(curve.X[idx] + curve.NX[idx] * o, curve.Y[idx] + curve.NY[idx] * o, vol.ZTop - vv);
                };
                sv.Picked += View_Picked;
                sv.PickEnd += View_PickEnd;
                sv.Scrolled += View_Scrolled;
                sv.LayoutChanged += DrawOverlay;
            }
            for (int k = 0; k < crossViews.Length; k++) crossViews[k].Title = StripTitle(crossOffsets[k] * stripStepMm);
            UpdateCaseInfo();
        }

        static string StripTitle(double mm)
        {
            return (mm > 0 ? "+" : "") + mm.ToString("0.0", CultureInfo.InvariantCulture) + " mm";
        }

        byte[] RenderCrossBuf(int idx, int nu, int nv, double stp)
        {
            var buf = new byte[nu * nv];
            double cx = curve.X[idx], cy = curve.Y[idx], tx = curve.TX[idx], ty = curve.TY[idx], nx = curve.NX[idx], ny = curve.NY[idx];
            var vl = vol;
            Parallel.For(0, nu, c =>
            {
                double o = -CrossHalf + c * stp;
                double bx = cx + nx * o, by = cy + ny * o;
                for (int r = 0; r < nv; r++)
                {
                    double z = vl.ZTop - r * vl.Sz, s = 0;
                    for (int a = -1; a <= 1; a++) s += vl.Sample(bx + tx * a, by + ty * a, z);
                    buf[r * nu + c] = Lut(s / 3);
                }
            });
            return buf;
        }

        /// <summary>Redibuja los cortes transversales vecinos del principal. Las imágenes solo se vuelven a calcular si cambió la posición, la ventana o el arco.</summary>
        void UpdateCrossStrip()
        {
            if (crossViews == null) return;
            for (int k = 0; k < crossViews.Length; k++) crossViews[k].Title = StripTitle(crossOffsets[k] * stripStepMm);
            if (vol == null) return;

            if (curve == null || !hasFrame)
            {
                stripKey = "";
                foreach (var sv in crossViews)
                {
                    if (ReferenceEquals(sv, CrossView)) continue;
                    sv.SetImage(null, 0, 0, 1, 1);
                    sv.Message = "Disponible cuando hay arco dentario";
                    sv.Clear();
                }
                return;
            }

            string key = fIdx + "|" + lutVer + "|" + stripStepMm.ToString(CultureInfo.InvariantCulture) + "|" +
                         System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(curve) + "|" +
                         System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(vol);
            bool changed = key != stripKey;
            stripKey = key;

            double stp = ArchCurve.Step * 2;                       // los vecinos se calculan a media resolución
            int nu = (int)(CrossHalf * 2 / stp) + 1, nv = vol.D;
            for (int k = 0; k < crossViews.Length; k++)
            {
                int off = crossOffsets[k];
                if (off == 0) continue;
                var sv = crossViews[k];
                int idx = StripIndex(off);
                if (idx < 0)
                {
                    sv.SetImage(null, 0, 0, 1, 1);
                    sv.Message = "Fuera del arco";
                    sv.Clear();
                    continue;
                }
                if (changed || sv.NU == 0)
                {
                    sv.SetImage(RenderCrossBuf(idx, nu, nv, stp), nu, nv, stp, vol.Sz);
                    sv.Info = "";
                }
                DrawOverlay(sv);
            }
        }

        void StripStep_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!ready) return;
            stripStepMm = Math.Max(0.5, StripStepSlider.Value);
            if (vol != null) RefreshAll(true);
        }

        // =====================================================================
        //  Información del caso (título de la ventana y texto sobre el 3D)
        // =====================================================================
        void UpdateCaseInfo()
        {
            string name = (patient != null && !string.IsNullOrWhiteSpace(patient.Name)) ? patient.Name.Trim() : "";
            string where = vol == null ? "" : (volumeFolder == "DEMO" ? "Caso de demostración" : volumeFolder);
            Title = "Blewsky - planificación 3D de implantes" + (name.Length > 0 ? " - " + name : "") + (where.Length > 0 ? " - " + where : "");
            if (vol == null) { CaseInfoText.Text = ""; return; }
            CaseInfoText.Text = "TC" + (name.Length > 0 ? ": " + name : "") + "\n" +
                                vol.W + " × " + vol.H + " × " + vol.D + " vóxeles\n" +
                                "Vóxel " + vol.Sx.ToString("0.###") + " × " + vol.Sy.ToString("0.###") + " × " + vol.Sz.ToString("0.###") + " mm";
        }

        // =====================================================================
        //  Vista 3D: cabeza con flechas (vistas estándar)
        // =====================================================================
        void Orient_Click(object sender, RoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            string tag = fe == null ? null : fe.Tag as string;
            var cam = View3D.Camera as ProjectionCamera;
            if (tag == null || cam == null) return;
            Point3D c = vol != null ? new Point3D(vol.ExtX / 2, vol.ExtY / 2, vol.ZTop / 2) : new Point3D(0, 0, 0);
            double d = vol != null ? Math.Max(vol.ExtX, Math.Max(vol.ExtY, vol.ZTop)) * 1.6 : 200;
            // sistema del paciente: x hacia su izquierda, y hacia atrás, z hacia arriba
            Vector3D look, up = new Vector3D(0, 0, 1);
            switch (tag)
            {
                case "right": look = new Vector3D(1, 0, 0); break;
                case "left": look = new Vector3D(-1, 0, 0); break;
                case "top": look = new Vector3D(0, 0, -1); up = new Vector3D(0, -1, 0); break;
                case "bottom": look = new Vector3D(0, 0, 1); up = new Vector3D(0, -1, 0); break;
                default: look = new Vector3D(0, 1, 0); break;
            }
            cam.Position = new Point3D(c.X - look.X * d, c.Y - look.Y * d, c.Z - look.Z * d);
            cam.LookDirection = look;
            cam.UpDirection = up;
            try { View3D.ZoomExtents(); } catch (Exception) { }
        }

        // =====================================================================
        //  Zoom de las vistas
        // =====================================================================
        void ViewReset_Click(object sender, RoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            string tag = fe == null ? null : fe.Tag as string;
            if (tag == "cross") { foreach (var sv in crossViews) sv.ResetView(); }
            else if (tag == "axial") AxialView.ResetView();
            else if (tag == "side") { CoronalView.ResetView(); SagittalView.ResetView(); }
            else if (tag == "pano") PanoView.ResetView();
        }

        void ViewResetAll_Click(object sender, RoutedEventArgs e)
        {
            foreach (var sv in crossViews) sv.ResetView();
            AxialView.ResetView(); CoronalView.ResetView(); SagittalView.ResetView(); PanoView.ResetView();
        }

        // =====================================================================
        //  Menús y barra superior
        // =====================================================================
        void ToggleOpt_Click(object sender, RoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            string tag = fe == null ? null : fe.Tag as string;
            CheckBox cb = null;
            if (tag == "ShowBone") cb = ShowBone;
            else if (tag == "ShowGuide") cb = ShowGuide;
            else if (tag == "ShowScan") cb = ShowScan;
            else if (tag == "ScanContour") cb = ScanContourCheck;
            else if (tag == "Crown") cb = CrownShow;
            if (cb != null) cb.IsChecked = cb.IsChecked != true;
        }

        void PanelTab_Click(object sender, RoutedEventArgs e)
        {
            var fe = sender as FrameworkElement;
            int i;
            if (fe != null && int.TryParse(fe.Tag as string, out i))
            {
                RightPanel.Visibility = Visibility.Visible;
                RightTabs.SelectedIndex = i;
            }
        }

        void TogglePanel_Click(object sender, RoutedEventArgs e)
        {
            RightPanel.Visibility = RightPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        void Mode_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (ToolbarRow == null || ModeCombo == null) return;
            ToolbarRow.Visibility = ModeCombo.SelectedIndex == 1 ? Visibility.Collapsed : Visibility.Visible;
        }

        bool isFull; WindowStyle prevStyle; WindowState prevState; ResizeMode prevResize;

        void FullScreen_Click(object sender, RoutedEventArgs e)
        {
            if (!isFull)
            {
                prevStyle = WindowStyle; prevState = WindowState; prevResize = ResizeMode;
                WindowState = WindowState.Normal;
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                WindowState = WindowState.Maximized;
                isFull = true;
                ApplyChromeState();
            }
            else
            {
                WindowStyle = prevStyle;
                ResizeMode = prevResize;
                WindowState = prevState;
                isFull = false;
                ApplyChromeState();
            }
        }

        // =====================================================================
        //  Calibrar el tamaño del vóxel (si el DICOM no trae el dato o lo trae mal)
        // =====================================================================
        string AskText(string title, string prompt, string initial)
        {
            var win = new Window
            {
                Title = title, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false
            };
            var tb = new TextBox { Text = initial ?? "", Margin = new Thickness(0, 10, 0, 10), Padding = new Thickness(3) };
            var ok = new Button { Content = "Aceptar", Width = 90, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
            var cancel = new Button { Content = "Cancelar", Width = 90, IsCancel = true };
            ok.Click += (s, ev) => { win.DialogResult = true; };
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.Add(ok); row.Children.Add(cancel);
            var sp = new StackPanel { Margin = new Thickness(16), Width = 430 };
            sp.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(tb); sp.Children.Add(row);
            win.Content = sp;
            win.Loaded += (s, ev) => { tb.Focus(); tb.SelectAll(); };
            return win.ShowDialog() == true ? tb.Text : null;
        }

        void CalibrateVoxel_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { SetStatus("Primero abrí una carpeta DICOM o cargá el caso de demostración."); return; }
            string cur = vol.Sx.ToString("0.###") + " " + vol.Sy.ToString("0.###") + " " + vol.Sz.ToString("0.###");
            string txt = AskText("Calibrar el tamaño del vóxel",
                "Tamaño actual del vóxel en mm (X Y Z): " + cur + "\n\n" +
                "Escribí el tamaño correcto. Con un solo número se usa el mismo en los tres ejes (en un CBCT dental suele estar entre 0,1 y 0,4 mm y figura en el informe del tomógrafo). " +
                "También podés escribir tres números: X Y Z.", cur);
            if (txt == null) return;
            var parts = txt.Replace(';', ' ').Replace('\t', ' ').Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var vals = new List<double>();
            foreach (var part in parts)
            {
                double dv;
                if (!double.TryParse(part.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out dv) || dv < 0.001 || dv > 20)
                {
                    MessageBox.Show(this, "No entendí \"" + part + "\". Escribí números en milímetros, por ejemplo 0,15.", "Calibrar el tamaño del vóxel");
                    return;
                }
                vals.Add(dv);
            }
            if (vals.Count != 1 && vals.Count != 3)
            {
                MessageBox.Show(this, "Escribí un número (igual en los tres ejes) o tres números: X Y Z.", "Calibrar el tamaño del vóxel");
                return;
            }
            if (implants.Count > 0 || arch.Count > 0 || nerve.Count > 0)
            {
                var r = MessageBox.Show(this, "Cambiar el tamaño del vóxel cambia todas las coordenadas: se borrarán el arco, el nervio y los implantes ya marcados. ¿Continuar?",
                    "Calibrar el tamaño del vóxel", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (r != MessageBoxResult.Yes) return;
            }
            vol.Sx = vals[0];
            vol.Sy = vals.Count == 3 ? vals[1] : vals[0];
            vol.Sz = vals.Count == 3 ? vals[2] : vals[0];
            SetVolume(vol);
        }
    }
}
