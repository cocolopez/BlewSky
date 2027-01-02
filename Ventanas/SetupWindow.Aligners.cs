using static ImplantPlan.Vista;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace ImplantPlan
{
    public sealed partial class SetupWindow
    {
        /// <summary>Alineadores diseñados directamente: una cáscara por etapa y arcada.</summary>
        async void ExportAligners()
        {
            if (busy) return;
            if (plan == null) CalcPlan();
            if (plan == null || plan.Stages == 0) { Say("No hay etapas para exportar."); return; }
            var dlg = new OpenFolderDialog { Title = "Carpeta para los alineadores de cada etapa" };
            if (dlg.ShowDialog(this) != true) return;
            var o = ReadOutput(); var data = Data; var pl = plan; var engs = Engines().ToList();
            var failed = new List<string>(); int written = 0;
            busy = true;
            var content = (System.Windows.UIElement)Content; content.IsEnabled = false;
            try
            {
                await Task.Run(() =>
                {
                    for (int st = 1; st <= pl.Stages; st++)
                        foreach (var e in engs)
                        {
                            string name = "alineador-" + (e.Upper ? "superior" : "inferior") + "-" + st.ToString("00");
                            Dispatcher.BeginInvoke(new Action(() => Say("Diseñando " + name + "...")));
                            try
                            {
                                var poses = e.Teeth.ToDictionary(t => t.Fdi, t => pl.Pose(t.Fdi, st));
                                var r = Retainers.RemovableShell(e, data, poses, o, 0.7, 0.05, 0.2);
                                MeshTools.WriteStl(Path.Combine(dlg.FolderName, name + ".stl"), r.Mesh, name); written++;
                            }
                            catch (OperationCanceledException) { throw; }
                            catch (Exception ex) { failed.Add(name + ": " + ex.Message); }
                        }
                });
                Say(written + " alineadores exportados (0,7 mm de espesor)." + (failed.Count > 0 ? " Fallaron: " + string.Join("; ", failed) : "") + " Revisá cada uno antes de imprimir.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Alineadores"); Say(ex.Message); }
            finally { busy = false; content.IsEnabled = true; }
        }

        void CompareBeforeAfter()
        {
            if (plan == null) CalcPlan();
            if (plan == null) return;
            stageSlider.Value = stageSlider.Value > 0 ? 0 : plan.Stages;
        }

        /// <summary>Vista previa mientras se arrastra el gizmo; el cambio real se aplica al soltar.</summary>
        void PreviewDrag(System.Windows.Point to)
        {
            if (grabbed == null) return;
            int fdi = FirstSelected();
            if (!vis.ContainsKey(fdi)) return;
            var M = ToM3(ToothMotion.Matrix(vis[fdi].Tooth.Frame, PoseOf(fdi)));
            var axis = new Vector3D(grabbed.Item3.X, grabbed.Item3.Y, grabbed.Item3.Z);
            if (grabbed.Item1 < 3)
            {
                double mm = Along(grabbed.Item2, grabbed.Item3, to - dragStart);
                M.Translate(axis * mm);
                Say(mm.ToString("0.00") + " mm");
            }
            else
            {
                var c = Screen(grabbed.Item2); var a = dragStart - c; var b = to - c;
                double turn = Math.Atan2(-b.Y, b.X) - Math.Atan2(-a.Y, a.X);
                turn = Math.Atan2(Math.Sin(turn), Math.Cos(turn)) * 180 / Math.PI;
                if (Vector3D.DotProduct(axis, view.Camera.LookDirection) > 0) turn = -turn;
                M.RotateAt(new Quaternion(axis, turn), P(grabbed.Item2));
                Say(Math.Abs(turn).ToString("0.0") + "°");
            }
            var t = new MatrixTransform3D(M);
            vis[fdi].Model.Transform = t;
            foreach (var att in vis[fdi].Atts) att.Transform = t;
        }
    }
}
