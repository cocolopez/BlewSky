using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using HelixToolkit.Wpf;

namespace ImplantPlan
{
    /// <summary>Arrastre con el mouse: Shift = mesial/vestibular, Ctrl = rotación (sobre los dientes elegidos en la lista).</summary>
    public sealed partial class SetupWindow
    {
        Point dragStart; bool dragging;

        void InitDrag()
        {
            view.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if ((Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) == 0 || !Selected().Any(f => vis.ContainsKey(f))) return;
                dragStart = e.GetPosition(view); dragging = true; view.CaptureMouse(); e.Handled = true;
            };
            view.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (!dragging) return;
                dragging = false; view.ReleaseMouseCapture(); e.Handled = true;
                var d = e.GetPosition(view) - dragStart;
                if (d.Length < 3) return;
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { SetComp(5, Math.Round(d.X * 0.2, 1), true); return; }
                int fdi = Selected().First(f => vis.ContainsKey(f));
                var fr = ToothMotion.Moved(vis[fdi].Tooth.Frame, Data.GetMove(fdi));
                double mes = Along(fr.Center, fr.Mesial, d), vest = Along(fr.Center, fr.Vestibular, d);
                if (Math.Abs(mes) > 0.005) SetComp(0, Math.Round(mes, 2), true);
                if (Math.Abs(vest) > 0.005) SetComp(1, Math.Round(vest, 2), true);
            };
        }

        /// <summary>Milímetros a lo largo de un eje que corresponden a un desplazamiento en pantalla.</summary>
        double Along(System.Numerics.Vector3 c, System.Numerics.Vector3 axis, Vector d)
        {
            var a = Viewport3DHelper.Point3DtoPoint2D(view.Viewport, new Point3D(c.X, c.Y, c.Z));
            var b = Viewport3DHelper.Point3DtoPoint2D(view.Viewport, new Point3D(c.X + axis.X, c.Y + axis.Y, c.Z + axis.Z));
            var u = b - a;
            return u.LengthSquared < 1 ? 0 : (d.X * u.X + d.Y * u.Y) / u.LengthSquared;
        }
    }
}
