using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace ImplantPlan
{
    /// <summary>Ventana para marcar sobre el escaneo los mismos puntos que se marcaron en el CBCT (mismo orden).</summary>
    public class ScanPickWindow : Window
    {
        public List<Point3D> Points = new List<Point3D>();
        readonly HelixViewport3D vp;
        readonly ModelVisual3D markers = new ModelVisual3D();
        readonly TextBlock info;
        readonly Button ok;
        readonly int required;

        public ScanPickWindow(TriMesh scan, int required)
        {
            this.required = required;
            Title = "Marcá en el escaneo los mismos " + required + " puntos, en el mismo orden";
            Width = 1000; Height = 720;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            vp = new HelixViewport3D
            {
                ModelUpDirection = new Vector3D(0, 0, 1),
                Background = new SolidColorBrush(Color.FromRgb(26, 26, 26)),
                ShowCoordinateSystem = true
            };
            vp.Children.Add(new DefaultLights());

            var src = scan.T.Count > 600000 ? MeshOps.Cluster(scan, 0.15) : scan;
            var geo = new MeshGeometry3D();
            var pts = new Point3DCollection(src.V.Count);
            foreach (var v in src.V) pts.Add(new Point3D(v.X, v.Y, v.Z));
            geo.Positions = pts;
            geo.TriangleIndices = new Int32Collection(src.T);
            var mat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(210, 225, 235)));
            vp.Children.Add(new ModelVisual3D { Content = new GeometryModel3D(geo, mat) { BackMaterial = mat } });
            vp.Children.Add(markers);
            vp.MouseLeftButtonDown += Vp_MouseLeftButtonDown;

            info = new TextBlock { Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Width = 520 };
            ok = new Button { Content = "Aceptar", Width = 90, Margin = new Thickness(4), IsEnabled = false };
            var undo = new Button { Content = "Deshacer último", Width = 120, Margin = new Thickness(4) };
            var cancel = new Button { Content = "Cancelar", Width = 90, Margin = new Thickness(4) };
            ok.Click += (s, e) => { DialogResult = true; };
            cancel.Click += (s, e) => { DialogResult = false; };
            undo.Click += (s, e) => { if (Points.Count > 0) { Points.RemoveAt(Points.Count - 1); Refresh(); } };

            var bar = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.WhiteSmoke };
            bar.Children.Add(info); bar.Children.Add(undo); bar.Children.Add(ok); bar.Children.Add(cancel);
            var dock = new DockPanel();
            DockPanel.SetDock(bar, Dock.Bottom);
            dock.Children.Add(bar);
            dock.Children.Add(vp);
            Content = dock;
            Loaded += (s, e) => { vp.ZoomExtents(); Refresh(); };
        }

        void Vp_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (Points.Count >= required) return;
            Point3D p; Vector3D n; DependencyObject o;
            if (vp.Viewport.FindNearest(e.GetPosition(vp), out p, out n, out o))
            {
                Points.Add(p);
                Refresh();
            }
        }

        void Refresh()
        {
            var mb = new MeshBuilder(false, false);
            foreach (var p in Points) mb.AddSphere(p, 0.6, 12, 8);
            var mat = new DiffuseMaterial(Brushes.Red);
            markers.Content = Points.Count > 0 ? new GeometryModel3D(mb.ToMesh(), mat) : null;
            ok.IsEnabled = Points.Count == required;
            info.Text = Points.Count < required
                ? "Clic sobre el punto " + (Points.Count + 1) + " de " + required + " (el mismo que marcaste en el CBCT, en el mismo orden). Botón derecho: girar; rueda: zoom."
                : "Listo: " + required + " puntos marcados. Tocá Aceptar para alinear.";
        }
    }
}
