using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;

namespace ImplantPlan
{
    /// <summary>Visor de imágenes 2D del proyecto (panorámica, lateral de cráneo, fotos). Rueda = zoom, arrastrar = mover, doble clic = ajustar.</summary>
    public sealed class ImageViewerWindow : Window
    {
        readonly List<ProjectImage> images;
        readonly ComboBox combo = new ComboBox { MinWidth = 320, Margin = new Thickness(0, 0, 10, 0) };
        readonly Slider center = new Slider { Width = 140, Minimum = 0, Maximum = 65535, VerticalAlignment = VerticalAlignment.Center };
        readonly Slider width = new Slider { Width = 140, Minimum = 1, Maximum = 65535, VerticalAlignment = VerticalAlignment.Center };
        readonly CheckBox invert = new CheckBox { Content = "Invertir", Foreground = Brushes.White, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly StackPanel wlPanel = new StackPanel { Orientation = Orientation.Horizontal };
        readonly Image img = new Image { Stretch = Stretch.None, RenderTransformOrigin = new Point(0, 0) };
        readonly Canvas canvas = new Canvas { ClipToBounds = true, Background = Brushes.Black };
        readonly TranslateTransform tt = new TranslateTransform();
        readonly ScaleTransform st = new ScaleTransform(1, 1);
        double[] gray; int gw, gh; double gmin, gmax; bool mono1;
        BitmapSource plain;
        Point last; bool drag;

        public ImageViewerWindow(IEnumerable<ProjectImage> imgs, ProjectImage first)
        {
            images = imgs.ToList();
            Title = "Imágenes del proyecto";
            Width = 1000; Height = 700;
            Background = new SolidColorBrush(Color.FromRgb(14, 26, 43));
            var root = new DockPanel();
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8) };
            DockPanel.SetDock(bar, Dock.Top);
            combo.ItemsSource = images;
            bar.Children.Add(combo);
            wlPanel.Children.Add(new TextBlock { Text = "Nivel ", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            wlPanel.Children.Add(center);
            wlPanel.Children.Add(new TextBlock { Text = "  Ancho ", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
            wlPanel.Children.Add(width);
            bar.Children.Add(wlPanel);
            bar.Children.Add(invert);
            var fit = new Button { Content = "Ajustar", Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(10, 2, 10, 2) };
            fit.Click += (s, e) => Fit();
            bar.Children.Add(fit);
            root.Children.Add(bar);
            img.RenderTransform = new TransformGroup { Children = { st, tt } };
            canvas.Children.Add(img);
            root.Children.Add(canvas);
            Content = root;

            combo.SelectionChanged += (s, e) => LoadSelected();
            center.ValueChanged += (s, e) => Redraw();
            width.ValueChanged += (s, e) => Redraw();
            invert.Click += (s, e) => Redraw();
            canvas.MouseWheel += Canvas_Wheel;
            canvas.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount == 2) { Fit(); return; }
                drag = true; last = e.GetPosition(canvas); canvas.CaptureMouse();
            };
            canvas.MouseMove += (s, e) =>
            {
                if (!drag) return;
                var p = e.GetPosition(canvas);
                tt.X += p.X - last.X; tt.Y += p.Y - last.Y; last = p;
            };
            canvas.MouseLeftButtonUp += (s, e) => { drag = false; canvas.ReleaseMouseCapture(); };
            canvas.SizeChanged += (s, e) => { if (!userZoom) Fit(); };
            combo.SelectedItem = first ?? images.FirstOrDefault();
        }

        bool userZoom;

        public void Select(ProjectImage pi)
        {
            if (pi != null && images.Contains(pi)) combo.SelectedItem = pi;
        }

        void Fit()
        {
            userZoom = false;
            if (img.Source == null || canvas.ActualWidth < 2) return;
            double iw = ((BitmapSource)img.Source).PixelWidth, ih = ((BitmapSource)img.Source).PixelHeight;
            double s = Math.Min(canvas.ActualWidth / iw, canvas.ActualHeight / ih);
            st.ScaleX = st.ScaleY = s;
            tt.X = (canvas.ActualWidth - iw * s) / 2;
            tt.Y = (canvas.ActualHeight - ih * s) / 2;
        }

        void Canvas_Wheel(object sender, MouseWheelEventArgs e)
        {
            userZoom = true;
            var p = e.GetPosition(canvas);
            double f = e.Delta > 0 ? 1.15 : 1 / 1.15;
            double ns = Math.Max(0.02, Math.Min(40, st.ScaleX * f));
            f = ns / st.ScaleX;
            tt.X = p.X - (p.X - tt.X) * f;
            tt.Y = p.Y - (p.Y - tt.Y) * f;
            st.ScaleX = st.ScaleY = ns;
        }

        void LoadSelected()
        {
            var pi = combo.SelectedItem as ProjectImage;
            if (pi == null) return;
            Title = pi.KindText + " — " + pi.Name;
            gray = null; plain = null;
            try
            {
                if (pi.IsDicom) LoadDicom(pi.Path); else LoadPlain(pi.Path);
            }
            catch (Exception ex)
            {
                img.Source = null;
                MessageBox.Show(this, "No se pudo abrir la imagen: " + ex.Message);
            }
            Fit();
        }

        void LoadPlain(string path)
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.UriSource = new Uri(path);
            bi.EndInit();
            bi.Freeze();
            plain = bi;
            wlPanel.Visibility = Visibility.Collapsed;
            invert.Visibility = Visibility.Collapsed;
            img.Source = bi;
        }

        void LoadDicom(string path)
        {
            var ds = DicomFile.Open(path).Dataset;
            string photo = ds.GetSingleValueOrDefault<string>(DicomTag.PhotometricInterpretation, "MONOCHROME2");
            mono1 = photo == "MONOCHROME1";
            if (ds.InternalTransferSyntax.IsEncapsulated)
            {
                var tc = new DicomTranscoder(ds.InternalTransferSyntax, DicomTransferSyntax.ExplicitVRLittleEndian);
                ds = tc.Transcode(ds);
            }
            var pd = DicomPixelData.Create(ds);
            gw = pd.Width; gh = pd.Height;
            var bytes = pd.GetFrame(0).Data;
            int spp = pd.SamplesPerPixel;
            bool signed = pd.PixelRepresentation == PixelRepresentation.Signed;
            double slope = ds.GetSingleValueOrDefault<double>(DicomTag.RescaleSlope, 1.0);
            double inter = ds.GetSingleValueOrDefault<double>(DicomTag.RescaleIntercept, 0.0);
            gray = new double[gw * gh];
            for (int i = 0; i < gray.Length; i++)
            {
                double v;
                if (pd.BitsAllocated == 16)
                {
                    int o = i * 2 * spp;
                    if (o + 1 >= bytes.Length) break;
                    v = signed ? (short)(bytes[o] | (bytes[o + 1] << 8)) : (ushort)(bytes[o] | (bytes[o + 1] << 8));
                }
                else
                {
                    int o = i * spp;
                    if (o >= bytes.Length) break;
                    v = spp >= 3 ? (bytes[o] * 0.3 + bytes[o + 1] * 0.59 + bytes[o + 2] * 0.11) : bytes[o];
                }
                gray[i] = v * slope + inter;
            }
            gmin = double.MaxValue; gmax = double.MinValue;
            foreach (var v in gray) { if (v < gmin) gmin = v; if (v > gmax) gmax = v; }
            if (gmax <= gmin) gmax = gmin + 1;
            // ventana inicial por percentiles aproximados (muestreo)
            var sample = new List<double>();
            int stepS = Math.Max(1, gray.Length / 20000);
            for (int i = 0; i < gray.Length; i += stepS) sample.Add(gray[i]);
            sample.Sort();
            double lo = sample[(int)(sample.Count * 0.01)], hi = sample[Math.Min(sample.Count - 1, (int)(sample.Count * 0.995))];
            if (hi <= lo) { lo = gmin; hi = gmax; }
            wlPanel.Visibility = Visibility.Visible;
            invert.Visibility = Visibility.Visible;
            invert.IsChecked = false;
            center.Minimum = gmin; center.Maximum = gmax;
            width.Minimum = 1; width.Maximum = (gmax - gmin) * 1.2;
            center.Value = (lo + hi) / 2; width.Value = Math.Max(1, hi - lo);
            Redraw();
        }

        void Redraw()
        {
            if (gray == null) return;
            double c = center.Value, w = Math.Max(1, width.Value);
            double lo = c - w / 2;
            bool inv = (invert.IsChecked == true) ^ mono1;
            var px = new byte[gw * gh];
            for (int i = 0; i < px.Length; i++)
            {
                double t = (gray[i] - lo) / w;
                if (t < 0) t = 0; else if (t > 1) t = 1;
                byte b = (byte)(t * 255);
                px[i] = inv ? (byte)(255 - b) : b;
            }
            var bs = BitmapSource.Create(gw, gh, 96, 96, PixelFormats.Gray8, null, px, gw);
            bs.Freeze();
            bool first = img.Source == null;
            img.Source = bs;
            if (first) Fit();
        }
    }
}
