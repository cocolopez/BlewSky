using System;
using System.IO;
using System.Windows;

namespace ImplantPlan
{
    /// <summary>Conexión de la segmentación de dientes con la ventana principal.</summary>
    public partial class MainWindow
    {
        SegmentationWindow segWin;
        SegmentationData segData;

        void Segment_Click(object sender, RoutedEventArgs e) { OpenSegmentation(); }

        void OpenSegmentation()
        {
            try
            {
                if (segWin != null) { segWin.Activate(); return; }
                TriMesh m = null, exp = null, bone = null; string name = "escaneo";
                if (scanOrig != null)
                {
                    exp = scanOrig;
                    m = scanAligned && scanWorld != null && scanWorld.V.Count == scanOrig.V.Count ? scanWorld : scanOrig;
                    bone = scanAligned ? boneMesh : null;
                    name = string.IsNullOrEmpty(scanPath) ? "escaneo del proyecto" : Path.GetFileName(scanPath);
                }
                var init = segData != null && m != null && segData.VertexLabels != null && segData.VertexLabels.Length == m.V.Count ? segData : null;
                segWin = new SegmentationWindow(m, exp, bone, name, init, scanOrig != null, d =>
                {
                    segData = d;
                    SetStatus("Segmentación de dientes guardada en el proyecto: " + d.Teeth.Count + " diente(s). Se incluye al guardar el .bsproj.");
                }) { Owner = this };
                segWin.Closed += (s, a) => segWin = null;
                segWin.Show();
            }
            catch (Exception ex)
            {
                segWin = null;
                ErrorLog.Add(ex, "Abrir segmentación de dientes");
                MessageBox.Show(this, ex.Message, "No se pudo abrir la segmentación", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
