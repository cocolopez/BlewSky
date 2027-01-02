using System;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        void Sugerir_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null || sel == null || EsEndo(sel)) { MessageBox.Show(this, "Abrí un CBCT, colocá el implante donde querés la corona y dejalo seleccionado."); return; }
            var item = sel;
            var model = catalog.FirstOrDefault(m => m.Display == item.Model) ?? ModelCombo.SelectedItem as ImplantModel;
            if (model == null) { MessageBox.Show(this, "Elegí un modelo de implante."); return; }
            Func<Point3D, NVec> v = p => new NVec((float)p.X, (float)p.Y, (float)p.Z);
            try
            {
                var others = implants.Where(i => i != item && !EsEndo(i)).Select(i => (v(i.Head), v(i.Apex), i.Dia)).ToList();
                var options = Sugerencia.Medidas(p => vol.Sample(p.X, p.Y, p.Z), v(item.Head), v(item.Apex) - v(item.Head),
                    model.Diameters, model.Lengths, others, nerve.Select(v).ToList(), item.CrownMD);
                if (options.Count == 0)
                {
                    MessageBox.Show(this, "Ninguna medida de " + model.Display + " entra sin avisos en esta posición. Probá mover o inclinar el implante, o revisá si hace falta injerto.", "Sugerencia");
                    return;
                }
                var best = options[0];
                var rest = string.Join(", ", options.Skip(1).Take(3).Select(o => o.Diametro + " x " + o.Largo));
                if (MessageBox.Show(this, "Sugerido: " + best.Diametro + " x " + best.Largo + " mm." + (rest.Length > 0 ? "\nTambién entran: " + rest + "." : "")
                    + "\n\nSe mantiene la posición y el eje. Verificá en los cortes. ¿Aplicar?", "Sugerencia", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                PushUndo();
                if (item.Model != model.Display) ApplyModelToImplant(item, model);
                item.Dia = best.Diametro; item.Len = best.Largo;
                RefreshImplantList(); Select(item); Rebuild3D();
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Sugerencia de implante"); MessageBox.Show(this, ex.Message); }
        }
    }
}
