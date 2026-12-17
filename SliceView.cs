using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace ImplantPlan
{
    /// <summary>Vista 2D de un corte con superposición vectorial. Las unidades de u,v son mm del plano de la vista.</summary>
    public class SliceView : Grid
    {
        readonly Canvas host = new Canvas { ClipToBounds = true, Background = Brushes.Black, Focusable = true };
        readonly Image img = new Image { Stretch = Stretch.Fill };
        readonly Canvas ov = new Canvas { IsHitTestVisible = false };
        readonly TextBlock title = new TextBlock { Foreground = Brushes.Gold, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 3, 0, 0), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        readonly TextBlock info = new TextBlock { Foreground = Brushes.LightGray, Margin = new Thickness(6, 0, 0, 3), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, FontSize = 11 };
        readonly TextBlock msg = new TextBlock { Foreground = Brushes.Silver, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20) };

        WriteableBitmap bmp;
        public int NU, NV;
        public double Du = 1, Dv = 1, Zoom = 1, PanX, PanY;
        double scale = 1, offX, offY;
        bool panning; Point panStart;

        public Func<Point3D, (double u, double v, double d)> Proj;
        public Func<double, double, Point3D?> Unproj;
        public event Action<SliceView, double, double, bool> Picked;   // vista, u, v, esPresionado
        public event Action<SliceView> PickEnd;
        public event Action<SliceView, int> Scrolled;
        public event Action<SliceView> LayoutChanged;

        public string Title { set { title.Text = value; } }
        public string Info { set { info.Text = value; } }
        public string Message { set { msg.Text = value; } }
        public double ExtU { get { return NU * Du; } }
        public double ExtV { get { return NV * Dv; } }
        public double Scale { get { return scale; } }

        public SliceView()
        {
            Children.Add(host);
            host.Children.Add(img);
            host.Children.Add(ov);
            Children.Add(title); Children.Add(info); Children.Add(msg);
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.Linear);
            host.SizeChanged += (s, e) => DoLayout(true);

            host.MouseLeftButtonDown += (s, e) =>
            {
                host.Focus(); host.CaptureMouse();
                var uv = ToUV(e.GetPosition(host));
                if (NU > 0 && Picked != null) Picked(this, uv.X, uv.Y, true);
            };
            host.MouseMove += (s, e) =>
            {
                if (panning)
                {
                    var p = e.GetPosition(host);
                    PanX += p.X - panStart.X; PanY += p.Y - panStart.Y; panStart = p;
                    DoLayout(true);
                }
                else if (e.LeftButton == MouseButtonState.Pressed && host.IsMouseCaptured && NU > 0)
                {
                    var uv = ToUV(e.GetPosition(host));
                    if (Picked != null) Picked(this, uv.X, uv.Y, false);
                }
            };
            host.MouseLeftButtonUp += (s, e) =>
            {
                host.ReleaseMouseCapture();
                if (PickEnd != null) PickEnd(this);
            };
            host.MouseRightButtonDown += (s, e) => { panning = true; panStart = e.GetPosition(host); host.CaptureMouse(); };
            host.MouseRightButtonUp += (s, e) => { panning = false; host.ReleaseMouseCapture(); };
            host.MouseWheel += (s, e) =>
            {
                if (Keyboard.Modifiers == ModifierKeys.Control)
                {
                    Zoom = Math.Max(0.5, Math.Min(8, Zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15)));
                    DoLayout(true);
                }
                else if (Scrolled != null) Scrolled(this, e.Delta > 0 ? 1 : -1);
            };
        }

        Point ToUV(Point p)
        {
            return new Point((p.X - offX) / scale - 0.5 * Du, (p.Y - offY) / scale - 0.5 * Dv);
        }

        public Point ToCanvas(double u, double v)
        {
            return new Point(offX + (u + 0.5 * Du) * scale, offY + (v + 0.5 * Dv) * scale);
        }

        public void SetImage(byte[] buf, int nu, int nv, double du, double dv)
        {
            if (buf == null || nu == 0)
            {
                NU = 0; NV = 0; img.Source = null; img.Visibility = Visibility.Collapsed; msg.Visibility = Visibility.Visible;
                return;
            }
            if (bmp == null || bmp.PixelWidth != nu || bmp.PixelHeight != nv)
            {
                bmp = new WriteableBitmap(nu, nv, 96, 96, PixelFormats.Gray8, null);
                img.Source = bmp;
            }
            bmp.WritePixels(new Int32Rect(0, 0, nu, nv), buf, nu, 0);
            NU = nu; NV = nv; Du = du; Dv = dv;
            img.Visibility = Visibility.Visible; msg.Visibility = Visibility.Collapsed;
            DoLayout(false);
        }

        /// <summary>Vuelve al zoom y la posición iniciales de la vista.</summary>
        public void ResetView()
        {
            Zoom = 1; PanX = 0; PanY = 0;
            DoLayout(true);
        }

        public void DoLayout(bool raise)
        {
            double W = host.ActualWidth, H = host.ActualHeight;
            if (NU == 0 || W < 2 || H < 2) return;
            double fit = Math.Min(W / (NU * Du), H / (NV * Dv));
            scale = fit * Zoom;
            double iw = NU * Du * scale, ih = NV * Dv * scale;
            offX = (W - iw) / 2 + PanX; offY = (H - ih) / 2 + PanY;
            img.Width = iw; img.Height = ih;
            Canvas.SetLeft(img, offX); Canvas.SetTop(img, offY);
            ov.Width = W; ov.Height = H;
            if (raise && LayoutChanged != null) LayoutChanged(this);
        }

        // ---- dibujo de superposición ----
        public void Clear() { ov.Children.Clear(); }

        public void Line(double u1, double v1, double u2, double v2, Brush b, double thickPx, double opacity = 1, bool dashed = false)
        {
            var a = ToCanvas(u1, v1); var c = ToCanvas(u2, v2);
            var l = new Line { X1 = a.X, Y1 = a.Y, X2 = c.X, Y2 = c.Y, Stroke = b, StrokeThickness = thickPx, Opacity = opacity, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            if (dashed) l.StrokeDashArray = new DoubleCollection(new[] { 4.0, 3.0 });
            ov.Children.Add(l);
        }

        /// <summary>Cuerpo cónico: trapecio de ancho w1 (mm) en el punto 1 y w2 (mm) en el punto 2.</summary>
        public void Taper(double u1, double v1, double u2, double v2, double w1mm, double w2mm, Brush b, double opacity)
        {
            var a = ToCanvas(u1, v1); var c = ToCanvas(u2, v2);
            double dx = c.X - a.X, dy = c.Y - a.Y;
            double l = Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-6) return;
            double nx = -dy / l, ny = dx / l;
            double h1 = Math.Max(1, w1mm * scale / 2), h2 = Math.Max(1, w2mm * scale / 2);
            var poly = new Polygon
            {
                Fill = b, Opacity = opacity,
                Points = new PointCollection(new[]
                {
                    new Point(a.X + nx * h1, a.Y + ny * h1), new Point(c.X + nx * h2, c.Y + ny * h2),
                    new Point(c.X - nx * h2, c.Y - ny * h2), new Point(a.X - nx * h1, a.Y - ny * h1)
                })
            };
            ov.Children.Add(poly);
        }

        /// <summary>Muchos segmentos sueltos (u1,v1,u2,v2) dibujados con una sola geometría (contornos).</summary>
        public void Segments(List<double[]> segs, Brush b, double thickPx)
        {
            if (segs.Count == 0) return;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                foreach (var s in segs)
                {
                    ctx.BeginFigure(ToCanvas(s[0], s[1]), false, false);
                    ctx.LineTo(ToCanvas(s[2], s[3]), true, false);
                }
            }
            geo.Freeze();
            ov.Children.Add(new Path { Data = geo, Stroke = b, StrokeThickness = thickPx, Opacity = 0.9 });
        }

        public void Dot(double u, double v, double rPx, Brush fill, Brush stroke)
        {
            var p = ToCanvas(u, v);
            var e = new Ellipse { Width = rPx * 2, Height = rPx * 2, Fill = fill, Stroke = stroke, StrokeThickness = 1 };
            Canvas.SetLeft(e, p.X - rPx); Canvas.SetTop(e, p.Y - rPx);
            ov.Children.Add(e);
        }

        public void Ring(double u, double v, double rPx, Brush stroke, double opacity)
        {
            var p = ToCanvas(u, v);
            var e = new Ellipse { Width = rPx * 2, Height = rPx * 2, Stroke = stroke, StrokeThickness = 1.2, Opacity = opacity, StrokeDashArray = new DoubleCollection(new[] { 3.0, 2.0 }) };
            Canvas.SetLeft(e, p.X - rPx); Canvas.SetTop(e, p.Y - rPx);
            ov.Children.Add(e);
        }

        public void Text(double u, double v, string s, Brush b)
        {
            var p = ToCanvas(u, v);
            var t = new TextBlock { Text = s, Foreground = b, FontSize = 11 };
            Canvas.SetLeft(t, p.X + 4); Canvas.SetTop(t, p.Y + 2);
            ov.Children.Add(t);
        }
    }
}
