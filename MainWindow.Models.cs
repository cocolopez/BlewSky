using System;
using System.Linq;
using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        void ImportModel_Click(object sender, RoutedEventArgs e)
        {
            var w = new ImportModelWindow { Owner = this };
            if (w.ShowDialog() != true) return;
            try
            {
                var m = w.Result;
                // si ya había uno con la misma marca y nombre, se reemplaza
                var list = catalog.Where(x => !(x.Brand == m.Brand && x.Name == m.Name)).ToList();
                list.Add(m);
                Catalog.Save(list);
                LoadCatalog();
                UpdateSelectionControls();
                var again = catalog.FirstOrDefault(x => x.Brand == m.Brand && x.Name == m.Name);
                if (again != null)
                {
                    bool was = updating; updating = true; ModelCombo.SelectedItem = again; updating = was;
                    ApplyModelToCombos(again, again.Diameters[0], again.Lengths[0]);
                }
                SetStatus("Modelo importado: " + m.Display + ". Ya está en el catálogo y en el diálogo Agregar implante.");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo guardar el catálogo"); }
        }

        void RequestModels_Click(object sender, RoutedEventArgs e)
        {
            new RequestModelsWindow(patient) { Owner = this }.ShowDialog();
        }
    }
}
