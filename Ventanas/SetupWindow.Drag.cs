using static ImplantPlan.Vista;
using System;
using System.Collections.Generic;
using System.Windows.Media;
using NVec = System.Numerics.Vector3;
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

        // gizmo: 0..2 flechas (mesial, vestibular, extrusión); 3..5 anillos (tip, torque, rotación), con el índice de SetComp
        readonly List<Tuple<int, NVec, NVec, List<NVec>>> handles = new List<Tuple<int, NVec, NVec, List<NVec>>>();   // comp, centro, eje, puntos
        Tuple<int, NVec, NVec, List<NVec>> grabbed; float grabSign = 1;

        void DrawAxes()
        {
            axesVisual.Children.Clear(); handles.Clear();
            var first = Selected().FirstOrDefault(f => vis.ContainsKey(f));
            if (first == 0 || !vis.ContainsKey(first)) return;
            var fr = ToothMotion.Moved(vis[first].Tooth.Frame, PoseOf(first));
            var axes = new[] { fr.Mesial, fr.Vestibular, fr.Long };
            var colors = new[] { Colors.Red, Colors.LimeGreen, Colors.DodgerBlue };
            for (int i = 0; i < 3; i++)
            {
                var pts = new List<NVec>(); var lines = new Point3DCollection();
                for (int k = 4; k <= 16; k++) pts.Add(fr.Center + axes[i] * (k * 0.5f));
                lines.Add(P(fr.Center)); lines.Add(P(pts[pts.Count - 1]));
                axesVisual.Children.Add(new LinesVisual3D { Points = lines, Color = colors[i], Thickness = 5 });
                handles.Add(Tuple.Create(i, fr.Center, axes[i], pts));
            }
            // anillos: tip gira sobre vestibular, torque sobre mesial, rotación sobre el eje largo
            var about = new[] { fr.Vestibular, fr.Mesial, fr.Long };
            var other = new[] { fr.Mesial, fr.Vestibular, fr.Mesial };
            var tint = new[] { Colors.LimeGreen, Colors.Red, Colors.DodgerBlue };
            for (int i = 0; i < 3; i++)
            {
                var u = other[i]; var w = NVec.Cross(about[i], u);
                var pts = new List<NVec>(); var lines = new Point3DCollection();
                for (int k = 0; k <= 48; k++)
                {
                    double a = 2 * Math.PI * k / 48;
                    pts.Add(fr.Center + (u * (float)Math.Cos(a) + w * (float)Math.Sin(a)) * (6f + i * 0.7f));
                    if (k > 0) { lines.Add(P(pts[k - 1])); lines.Add(P(pts[k])); }
                }
                axesVisual.Children.Add(new LinesVisual3D { Points = lines, Color = tint[i], Thickness = 2 });
                handles.Add(Tuple.Create(3 + i, fr.Center, about[i], pts));
            }
        }

        static Point3D P(NVec v) { return new Point3D(v.X, v.Y, v.Z); }
        Point Screen(NVec v) { return Viewport3DHelper.Point3DtoPoint2D(view.Viewport, P(v)); }

        bool Grab(Point at)
        {
            grabbed = null; double best = 9;
            foreach (var h in handles)
                foreach (var p in h.Item4)
                {
                    double d = (Screen(p) - at).Length;
                    if (d < best) { best = d; grabbed = h; }
                }
            if (grabbed == null) return false;
            if (grabbed.Item1 >= 3)
            {
                // mismo convenio de signos que ToothMotion.Matrix
                var f = ToothMotion.Moved(vis[FirstSelected()].Tooth.Frame, PoseOf(FirstSelected()));
                if (grabbed.Item1 == 3) grabSign = NVec.Dot(NVec.Cross(f.Vestibular, f.Long), f.Mesial) < 0 ? -1 : 1;
                else if (grabbed.Item1 == 4) grabSign = NVec.Dot(NVec.Cross(f.Mesial, f.Long), f.Vestibular) < 0 ? -1 : 1;
                else grabSign = 1;
                var look = view.Camera.LookDirection;
                if (grabbed.Item3.X * look.X + grabbed.Item3.Y * look.Y + grabbed.Item3.Z * look.Z > 0) grabSign = -grabSign;
            }
            return true;
        }

        void Release(Point to)
        {
            var h = grabbed; grabbed = null;
            double value;
            if (h.Item1 < 3) value = Math.Round(Along(h.Item2, h.Item3, to - dragStart), 2);
            else
            {
                var c = Screen(h.Item2); var a = dragStart - c; var b = to - c;
                double turn = Math.Atan2(-b.Y, b.X) - Math.Atan2(-a.Y, a.X);
                turn = Math.Atan2(Math.Sin(turn), Math.Cos(turn));
                value = Math.Round(turn * 180 / Math.PI * grabSign, 1);
            }
            if (Math.Abs(value) > 0.005) SetComp(h.Item1, value, true);
        }

        void InitDrag()
        {
            view.PreviewMouseMove += (s, e) => { if (grabbed != null) PreviewDrag(e.GetPosition(view)); };
            view.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (!busy && Keyboard.Modifiers == ModifierKeys.None && Grab(e.GetPosition(view))) { dragStart = e.GetPosition(view); view.CaptureMouse(); e.Handled = true; return; }
                if (busy || (Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) == 0 || !Selected().Any(f => vis.ContainsKey(f))) return;
                dragStart = e.GetPosition(view); dragging = true; view.CaptureMouse(); e.Handled = true;
            };
            view.PreviewMouseLeftButtonUp += (s, e) =>
            {
                if (grabbed != null) { view.ReleaseMouseCapture(); e.Handled = true; Release(e.GetPosition(view)); return; }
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

namespace ImplantPlan
{
    public sealed partial class SetupWindow
    {
        /// <summary>Muestra la etapa que corresponde a un avance de 0 a 1 (para la animación).</summary>
        internal void ShowProgress(double t) { if (plan != null) stageSlider.Value = Math.Round(Math.Max(0, Math.Min(1, t)) * plan.Stages); }
    }
}
