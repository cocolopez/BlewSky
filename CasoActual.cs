using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ImplantPlan
{
    /// <summary>Mallas del caso abierto, para no volver a cargar el mismo archivo en cada módulo.</summary>
    static class CasoActual
    {
        public static Func<List<(string Nombre, TriMesh Malla)>> Mallas;

        /// <summary>Ofrece las mallas del caso. Devuelve null si se cancela; "archivo" es true si se prefiere abrir un archivo.</summary>
        public static TriMesh Elegir(Window owner, out bool archivo)
        {
            var list = Mallas == null ? new List<(string Nombre, TriMesh Malla)>() : Mallas();
            archivo = list.Count == 0;
            if (archivo) return null;
            var box = new ListBox { Margin = new Thickness(8), Height = 220 };
            foreach (var m in list) box.Items.Add(m.Nombre);
            box.SelectedIndex = 0;
            var use = new Button { Content = "Usar la del caso", IsDefault = true, Margin = new Thickness(8, 0, 8, 4) };
            var other = new Button { Content = "Abrir otro archivo...", Margin = new Thickness(8, 0, 8, 8) };
            var panel = new StackPanel(); panel.Children.Add(box); panel.Children.Add(use); panel.Children.Add(other);
            var w = new Window { Title = "Mallas del caso", Width = 380, SizeToContent = SizeToContent.Height, Owner = owner, Content = panel, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            bool file = false;
            use.Click += (s, e) => w.DialogResult = true;
            other.Click += (s, e) => { file = true; w.DialogResult = true; };
            if (w.ShowDialog() != true) return null;
            archivo = file;
            return file || box.SelectedIndex < 0 ? null : list[box.SelectedIndex].Malla;
        }
    }
}
