using System.Windows;

namespace ImplantPlan
{
    /// <summary>Modo endodoncia: el acceso es un eje con manguito fino, que la guía trata como un implante.</summary>
    public partial class MainWindow
    {
        internal const string ModeloEndo = "Endo – acceso";

        static bool EsEndo(ImplantItem i) { return i.Model == ModeloEndo; }

        bool EndoBloqueado()
        {
            if (sel == null || !EsEndo(sel)) return false;
            SetStatus("El seleccionado es un acceso endodóntico: para cambiar fresa o profundidad usá Implantes → Convertir en acceso endodóntico.");
            return true;
        }

        void Endo_Click(object sender, RoutedEventArgs e)
        {
            if (sel == null)
            {
                MessageBox.Show(this, "Colocá un implante en el punto de entrada del diente, orientalo hacia el conducto, dejalo seleccionado y volvé a elegir esta opción.", "Endodoncia");
                return;
            }
            var item = sel;
            var dia = Ask(this, "Diámetro de la fresa de acceso (mm, de 0,5 a 2)", "1.0");
            if (dia == null || dia < 0.5 || dia > 2) return;
            var len = Ask(this, "Profundidad desde el punto de entrada (mm, de 3 a 30)", item.Len.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (len == null || len < 3 || len > 30) return;
            PushUndo();
            item.Model = ModeloEndo; item.Tapered = false; item.ApexRatio = 1;
            item.Dia = dia.Value; item.Len = len.Value;
            item.SleeveName = "Endodóncico"; item.SleeveDia = 0;
            item.SleeveInner = dia.Value + 0.15; item.SleeveOuter = dia.Value + 2.4; item.SleeveHeight = 6;
            RefreshImplantList(); Select(item); Rebuild3D();
            SetStatus("Acceso endodóntico creado. Ajustá el eje en los cortes y generá la guía.");
        }
    }
}
