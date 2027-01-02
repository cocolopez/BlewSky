using System.Linq;
using System.Windows;

namespace ImplantPlan
{
    /// <summary>Una guía solo vale para los implantes con los que se generó.</summary>
    public partial class MainWindow
    {
        string firmaGuia;

        string FirmaImplantes()
        {
            return string.Join("|", implants.Select(i => string.Join(";", new object[]
                { i.Head.X, i.Head.Y, i.Head.Z, i.TiltX, i.TiltY, i.Inferior, i.Len, i.Dia, i.SleeveName, i.SleeveDia, i.SleeveInner, i.SleeveOuter, i.SleeveHeight })));
        }

        void FijarFirmaGuia() { firmaGuia = guideMesh == null ? null : FirmaImplantes(); }

        bool GuiaDesactualizada() { return guideMesh != null && firmaGuia != FirmaImplantes(); }

        /// <summary>False, con aviso, si los implantes cambiaron después de generar la guía.</summary>
        bool ExigirGuiaVigente()
        {
            if (!GuiaDesactualizada()) return true;
            MessageBox.Show(this, "Los implantes cambiaron después de generar la guía. Volvé a generarla antes de usarla.", "Guía desactualizada",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }
}
