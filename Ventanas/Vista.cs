using System.Collections.Generic;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    /// <summary>Ayudantes comunes de las ventanas de trabajo.</summary>
    static class Vista
    {
        public static GeometryModel3D Model(TriMesh m, Color c) { return Model(m, m.T, c); }

        public static GeometryModel3D Model(TriMesh m, IEnumerable<int> tris, Color c)
        {
            var g = new MeshGeometry3D();
            foreach (var v in m.V) g.Positions.Add(new Point3D(v.X, v.Y, v.Z));
            foreach (int i in tris) g.TriangleIndices.Add(i);
            var mat = new DiffuseMaterial(new SolidColorBrush(c));
            return new GeometryModel3D(g, mat) { BackMaterial = mat };
        }

        /// <summary>Número de un campo de texto, con coma o punto; 0 si no se entiende.</summary>
        public static double Num(TextBox b)
        {
            double v;
            return double.TryParse(b.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        public static double Num(TextBox t, double def)
        {
            double v;
            return double.TryParse((t.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        public static StackPanel Row(params UIElement[] els) { var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) }; foreach (var e in els) p.Children.Add(e); return p; }

        public static ComboBox Combo(params string[] items) { var c = new ComboBox { Margin = new Thickness(0, 2, 8, 2), MinWidth = 150 }; foreach (var i in items) c.Items.Add(i); c.SelectedIndex = 0; return c; }

        public static MeshGeometry3D Geom(TriMesh m)
        {
            var g = new MeshGeometry3D();
            var pts = new Point3DCollection(m.V.Count);
            foreach (var v in m.V) pts.Add(new Point3D(v.X, v.Y, v.Z));
            g.Positions = pts; g.TriangleIndices = new Int32Collection(m.T);
            return g;
        }

        public static GeometryModel3D Solid(TriMesh m, Color c) { var mat = new DiffuseMaterial(new SolidColorBrush(c)); return new GeometryModel3D(Geom(m), mat) { BackMaterial = mat }; }
    }
}
