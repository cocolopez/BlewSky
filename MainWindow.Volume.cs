using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        // =====================================================================
        //  Renderizado de volumen 3D (pestaña "Volumen 3D")
        // =====================================================================
        VolumeGrid volGrid;
        double vYaw = 20, vPitch = 15, vZoom = 1;
        int renderToken;
        bool volDragging; Point volLast;

        async void RenderVolume(bool fast)
        {
            if (vol == null || VolImage == null) return;
            int token = ++renderToken;
            int size = fast ? 256 : 512;
            int mode = Math.Max(0, VolMode.SelectedIndex);
            double thr = VolThr.Value, yaw = vYaw, pit = vPitch, zoom = vZoom;
            try
            {
                if (volGrid == null)
                {
                    var v = vol;
                    SetStatus("Preparando el volumen para el render 3D...");
                    var gr = await Task.Run(() => VolumeGrid.From(v));
                    if (!ReferenceEquals(v, vol)) return;
                    volGrid = gr;
                }
                var grid = volGrid;
                var buf = await Task.Run(() => VolumeRender.Render(grid, yaw, pit, zoom, mode, thr, size));
                if (token != renderToken) return;   // llegó un pedido más nuevo
                var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, buf, size * 4);
                bmp.Freeze();
                VolImage.Source = bmp;
                if (!fast) UpdateStatusInfo();
            }
            catch (Exception ex) { SetStatus("No se pudo renderizar el volumen: " + ex.Message); }
        }

        void Tabs_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready || e.Source != Tabs) return;
            if (Tabs.SelectedItem == VolTab) RenderVolume(false);
        }

        void VolParam_Changed(object sender, RoutedEventArgs e)
        {
            if (!ready) return;
            RenderVolume(false);
        }

        void VolMode_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!ready) return;
            RenderVolume(false);
        }

        void VolHost_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is Image || e.OriginalSource == VolHost)
            {
                volDragging = true; volLast = e.GetPosition(VolHost);
                VolHost.CaptureMouse();
            }
        }

        void VolHost_MouseMove(object sender, MouseEventArgs e)
        {
            if (!volDragging) return;
            var p = e.GetPosition(VolHost);
            vYaw += (p.X - volLast.X) * 0.5;
            vPitch = Math.Max(-89, Math.Min(89, vPitch + (p.Y - volLast.Y) * 0.5));
            volLast = p;
            RenderVolume(true);
        }

        void VolHost_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!volDragging) return;
            volDragging = false; VolHost.ReleaseMouseCapture();
            RenderVolume(false);
        }

        void VolHost_Wheel(object sender, MouseWheelEventArgs e)
        {
            vZoom = Math.Max(0.4, Math.Min(4, vZoom * (e.Delta > 0 ? 1.12 : 1 / 1.12)));
            RenderVolume(false);
        }
    }
}
