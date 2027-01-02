using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace ImplantPlan
{
    /// <summary>Lista de pacientes y valores por defecto.</summary>
    public partial class MainWindow
    {
        static string ArchivoCasos { get { return Path.Combine(AppPaths.DataDir, "casos.json"); } }
        internal static string ArchivoPreferencias { get { return Path.Combine(AppPaths.DataDir, "preferencias.json"); } }

        bool ConfirmarReemplazo()
        {
            if (vol == null && implants.Count == 0) return true;
            return MessageBox.Show(this, "Se va a reemplazar el caso abierto. Los cambios sin guardar se pierden. ¿Continuar?", "Abrir otro caso",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }

        void RegistrarCaso(string path)
        {
            try
            {
                var list = Casos.Leer<List<Caso>>(ArchivoCasos);
                Casos.Registrar(list, new Caso { Ruta = path, Paciente = patient?.Name ?? "", Fecha = DateTime.Now });
                Casos.Escribir(ArchivoCasos, list);
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Lista de pacientes"); }
        }

        void AplicarPreferencias()
        {
            try
            {
                var p = Casos.Leer<Preferencias>(ArchivoPreferencias);
                bool was = updating; updating = true;
                var model = catalog.FirstOrDefault(m => m.Display == p.Implante);
                if (model != null) ModelCombo.SelectedItem = model;
                var sleeve = SleeveCombo.Items.OfType<SleeveModel>().FirstOrDefault(s => s.Name == p.Manguito);
                if (sleeve != null) SleeveCombo.SelectedItem = sleeve;
                updating = was;
                if (model != null) ApplyModelToCombos(model, p.Diametro, p.Largo);
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Preferencias"); }
        }

        void GuardarPreferencias_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var p = Casos.Leer<Preferencias>(ArchivoPreferencias);
                p.Implante = (ModelCombo.SelectedItem as ImplantModel)?.Display ?? p.Implante;
                if (DiaCombo.SelectedItem is double dia) p.Diametro = dia;
                if (LenCombo.SelectedItem is double len) p.Largo = len;
                p.Manguito = (SleeveCombo.SelectedItem as SleeveModel)?.Name ?? p.Manguito;
                Casos.Escribir(ArchivoPreferencias, p);
                SetStatus("Guardado como predeterminado: " + p.Implante + " " + p.Diametro + " x " + p.Largo + " mm, " + p.Manguito + ".");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Preferencias"); MessageBox.Show(this, ex.Message); }
        }

        void Pacientes_Click(object sender, RoutedEventArgs e)
        {
            var all = new List<Caso>();
            try { all = Casos.Leer<List<Caso>>(ArchivoCasos); }
            catch (Exception ex) { ErrorLog.Add(ex, "Lista de pacientes"); }
            var search = new TextBox { Margin = new Thickness(8) };
            var list = new ListBox { Margin = new Thickness(8, 0, 8, 8) };
            Action fill = () =>
            {
                list.Items.Clear();
                foreach (var c in Casos.Buscar(all, search.Text))
                    list.Items.Add(new ListBoxItem { Tag = c.Ruta, Content = (c.Paciente.Length > 0 ? c.Paciente : "(sin nombre)") + "  ·  " + c.Fecha.ToString("dd/MM/yyyy") + "  ·  " + Path.GetFileName(c.Ruta) });
            };
            var panel = new DockPanel(); DockPanel.SetDock(search, Dock.Top); panel.Children.Add(search); panel.Children.Add(list);
            var w = new Window { Title = "Pacientes (buscar y doble clic para abrir)", Width = 560, Height = 460, Owner = this, Content = panel };
            search.TextChanged += (s, a) => fill();
            list.MouseDoubleClick += async (s, a) =>
            {
                var item = list.SelectedItem as ListBoxItem;
                if (item == null) return;
                var path = (string)item.Tag;
                if (!File.Exists(path)) { MessageBox.Show(w, "El archivo ya no está en " + path); return; }
                w.Close();
                if (!ConfirmarReemplazo()) return;
                await OpenBsProjFile(path);
                RegistrarCaso(path);
            };
            fill(); w.Show();
        }
    }
}
