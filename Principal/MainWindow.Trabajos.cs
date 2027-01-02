using System.Windows;

namespace ImplantPlan
{
    /// <summary>Trabajos de cada módulo, que no deben pasar de un paciente a otro.</summary>
    public partial class MainWindow
    {
        bool HayTrabajos()
        {
            return segWin != null || splintWin != null || dentureWork != null || cadWork != null || craneoWork != null || dentureWin != null || cadWin != null || craneoWin != null
                || orthoCase.UpperMesh != null || orthoCase.LowerMesh != null;
        }

        /// <summary>Cierra las ventanas de trabajo y descarta lo que guardaban.</summary>
        void CerrarTrabajos()
        {
            if (splintWin != null) splintWin.Close();     // conserva el antagonista del caso
            if (segWin != null) segWin.Close();
            if (orthoWin != null) orthoWin.Close();
            if (ibtWin != null) ibtWin.Close();
            if (dentureWin != null) dentureWin.Close();
            if (cadWin != null) cadWin.Close();
            if (craneoWin != null) craneoWin.Close();
            dentureWork = null; cadWork = null; craneoWork = null;
            orthoCase = new OrthoCase();
        }

        /// <summary>Al abrir otra tomografía con trabajos en curso, pregunta si son del mismo paciente.</summary>
        void RevisarTrabajosAlCambiarVolumen()
        {
            if (vol == null || !HayTrabajos()) return;
            if (MessageBox.Show(this, "Hay trabajos de ortodoncia, prótesis, coronas o cráneo abiertos.\n¿La nueva tomografía es del MISMO paciente?\n\nCon \"No\" se descartan.",
                "Cambio de tomografía", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) CerrarTrabajos();
            else if (craneoWin != null) craneoWin.Close();     // estaba mostrando la tomografía anterior
        }
    }
}
