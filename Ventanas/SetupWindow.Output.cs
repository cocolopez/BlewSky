using static ImplantPlan.Vista;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace ImplantPlan
{
    public sealed partial class SetupWindow
    {
        // =====================================================================
        //  Pestaña Etapas
        // =====================================================================
        UIElement BuildStagesTab()
        {
            var s = Data.Staging; var sp = new StackPanel();
            strategy = Combo("Lineal (todos los dientes a la vez)", "Por tipo (rotaciones → traslaciones → tip y torque → intrusión / extrusión)", "Alternado (cada grupo de dientes se mueve en etapas alternas)", "Ola (empiezan primero los posteriores)");
            strategy.SelectedIndex = (int)s.Strategy;
            limitBoxes[0] = Box(F(s.MaxTranslation), 50); limitBoxes[1] = Box(F(s.MaxExtrusion), 50); limitBoxes[2] = Box(F(s.MaxIntrusion), 50);
            limitBoxes[3] = Box(F(s.MaxRotation), 50); limitBoxes[4] = Box(F(s.MaxTip), 50); limitBoxes[5] = Box(F(s.MaxTorque), 50);
            overlapBox = Box(F(s.PhaseOverlap), 50); waveBox = Box(s.WaveDelay.ToString(), 50); holdBox = Box(s.HoldStages.ToString(), 50);
            sp.Children.Add(Lbl("Cuánto se puede mover cada diente entre un alineador y el siguiente. El plan reparte el movimiento respetando estos límites."));
            sp.Children.Add(Row(Tag("Traslación mm:"), limitBoxes[0], Tag("extrusión:"), limitBoxes[1], Tag("intrusión:"), limitBoxes[2]));
            sp.Children.Add(Row(Tag("Rotación °:"), limitBoxes[3], Tag("tip:"), limitBoxes[4], Tag("torque:"), limitBoxes[5]));
            sp.Children.Add(Lbl("Estrategia:")); sp.Children.Add(strategy);
            sp.Children.Add(Row(Tag("Solapamiento de fases (0–0,9):"), overlapBox));
            sp.Children.Add(Row(Tag("Espera entre dientes (ola):"), waveBox, Tag("etapas finales de espera:"), holdBox));
            sp.Children.Add(Btn("Calcular las etapas", CalcPlan, true));
            stageSlider.ValueChanged += (a, b) => { if (plan == null) return; viewStage = (int)stageSlider.Value; stageLabel.Text = "Etapa " + viewStage + " de " + plan.Stages + (viewStage == 0 ? " (posición inicial)" : viewStage == plan.Stages ? " (posición final)" : ""); ApplyPoses(); if (!playTimer.IsEnabled && deformChk != null && deformChk.IsChecked == true) RefreshGum(); };
            stageLabel.Text = "Calculá las etapas para ver el movimiento.";
            sp.Children.Add(stageLabel); sp.Children.Add(stageSlider);
            playTimer.Tick += (a, b) => { if (plan == null || stageSlider.Value >= plan.Stages) StopPlay(); else stageSlider.Value += 1; };
            sp.Children.Add(Row(Btn("▶ Reproducir", Play), Btn("■ Parar", StopPlay)));
            sp.Children.Add(Lbl("Posiciones intermedias: fijan a mano dónde está un diente en una etapa; el plan pasa por ellas y avisa si rompen los límites."));
            sp.Children.Add(Row(Btn("Posición intermedia del diente elegido...", AddKeyframe), Btn("Quitar las del diente", RemoveKeyframes)));
            stageText.Height = 170; sp.Children.Add(stageText);
            sp.Children.Add(Btn("Exportar las tablas de etapas (CSV)...", ExportTables));
            return sp;
        }

        void ReadStaging()
        {
            var s = Data.Staging;
            s.MaxTranslation = Math.Max(0.01, Num(limitBoxes[0], 0.25)); s.MaxExtrusion = Math.Max(0.01, Num(limitBoxes[1], 0.2)); s.MaxIntrusion = Math.Max(0.01, Num(limitBoxes[2], 0.15));
            s.MaxRotation = Math.Max(0.1, Num(limitBoxes[3], 2)); s.MaxTip = Math.Max(0.1, Num(limitBoxes[4], 1.5)); s.MaxTorque = Math.Max(0.1, Num(limitBoxes[5], 1.5));
            s.Strategy = (StageStrategy)Math.Max(0, strategy.SelectedIndex); s.PhaseOverlap = Math.Max(0, Math.Min(0.9, Num(overlapBox, 0)));
            s.WaveDelay = (int)Math.Max(0, Num(waveBox, 1)); s.HoldStages = (int)Math.Max(0, Num(holdBox, 0));
        }

        void CalcPlan()
        {
            if (vis.Count == 0) { Say("Cargá los dientes primero."); return; }
            ReadStaging(); StopPlay();
            var finals = vis.Keys.ToDictionary(f => f, f => Data.GetMove(f));
            var order = new List<int>(); if (upEng != null) order.AddRange(upEng.ArchOrder()); if (loEng != null) order.AddRange(loEng.ArchOrder());
            plan = StagePlanner.Build(finals, order, Data.Staging, Data.Keyframes);
            stageSlider.Maximum = Math.Max(0, plan.Stages); stageSlider.Value = plan.Stages; viewStage = plan.Stages;
            stageText.Text = plan.ToText(); stageLabel.Text = plan.Stages == 0 ? "Sin movimientos." : "Etapa " + plan.Stages + " de " + plan.Stages + " (posición final)";
            ApplyPoses(); RefreshList(); MarkChanged();
            Say(plan.Stages + " etapas." + (plan.Warnings.Count > 0 ? " Hay " + plan.Warnings.Count + " aviso(s): mirá el texto de abajo." : " Todas respetan los límites."));
        }

        void Play()
        {
            if (plan == null || plan.Stages == 0) { Say("Calculá las etapas primero."); return; }
            if (stageSlider.Value >= plan.Stages) stageSlider.Value = 0;
            playTimer.Start();
        }

        void StopPlay() { playTimer.Stop(); }

        void AddKeyframe()
        {
            int f = FirstSelected(); if (f == 0) { Say("Elegí un diente en la lista."); return; }
            if (plan == null || plan.Stages < 2) { Say("Calculá primero las etapas (hacen falta al menos 2)."); return; }
            int st = Math.Max(1, Math.Min(plan.Stages - 1, (int)stageSlider.Value)); var cur = plan.Pose(f, st);
            var fields = new List<FormField> { new FormField { Label = "Etapa (1 a " + (plan.Stages - 1) + ")", Text = st.ToString() } };
            for (int i = 0; i < 6; i++) fields.Add(new FormField { Label = CompNames[i], Text = F(Get(cur, i)) });
            string[] v;
            if (FormDialog.Ask(this, "Posición intermedia del diente " + f, "Pose ACUMULADA del diente en esa etapa. El plan va derecho entre las posiciones fijadas.", fields, out v, "Fijar") != 1) return;
            int stage = (int)Math.Max(1, Math.Min(plan.Stages - 1, FormDialog.Num(v[0], st)));
            var pose = new ToothMove(); for (int i = 0; i < 6; i++) Set(pose, i, FormDialog.Num(v[i + 1], 0));
            PushUndo("Posición intermedia");
            Data.Keyframes.RemoveAll(k => k.Fdi == f && k.Stage == stage); Data.Keyframes.Add(new Keyframe { Fdi = f, Stage = stage, Pose = pose });
            CalcPlan();
        }

        void RemoveKeyframes()
        {
            var sel = Selected(); if (sel.Count == 0) return;
            PushUndo("Quitar posiciones intermedias"); Data.Keyframes.RemoveAll(k => sel.Contains(k.Fdi)); CalcPlan();
        }

        void ExportTables()
        {
            if (plan == null) { Say("Calculá las etapas primero."); return; }
            var dlg = new OpenFolderDialog { Title = "Carpeta donde guardar las tablas" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var enc = new UTF8Encoding(true);
                File.WriteAllText(Path.Combine(dlg.FolderName, "etapas-movimiento-por-etapa.csv"), plan.StepsCsv(), enc);
                File.WriteAllText(Path.Combine(dlg.FolderName, "etapas-posicion-acumulada.csv"), plan.CumulativeCsv(), enc);
                File.WriteAllText(Path.Combine(dlg.FolderName, "plan-de-etapas.txt"), plan.ToText().Replace("\n", "\r\n"), enc);
                Say("Tablas guardadas en " + dlg.FolderName + ".");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: tablas"); Say("No se pudieron guardar las tablas: " + ex.Message); }
        }

        // =====================================================================
        //  Pestaña Salida
        // =====================================================================
        UIElement BuildOutputTab()
        {
            var o = Data.Output; var sp = new StackPanel();
            patientBox = Box(o.PatientLabel, 140);
            labelChk = Chk("Etiqueta con paciente, arcada y número de etapa", o.Label);
            labelMode = Combo("Bajorrelieve en la parte de abajo de la base", "Relieve en la cara posterior de la base"); labelMode.SelectedIndex = (int)o.LabelMode;
            flatChk = Chk("Base plana (cierra el fondo abierto del escaneo)", o.FlatBase); baseBox = Box(F(o.BaseThicknessMm), 45);
            trimChk = Chk("Marcar la línea de recorte (surco) para el alineador", o.TrimLine); trimBox = Box(F(o.TrimOffsetMm), 45);
            attChk = Chk("Incluir los attachments", o.IncludeAttachments); deformOutChk = Chk("Deformar la encía siguiendo a los dientes", o.DeformGum);
            hollowChk = Chk("Modelo hueco (ahorra resina)", o.Hollow); wallBox = Box(F(o.WallMm), 45);
            uniteChk = Chk("Unir todo en un solo sólido (necesario para la etiqueta, el recorte y el hueco; más lento)", o.Unite); voxelBox = Box(F(o.VoxelMm), 45);
            sp.Children.Add(Lbl("Modelos por etapa (para termoformar los alineadores). Son orientativos: probalos y verificá el ajuste antes de usarlos."));
            sp.Children.Add(Row(Tag("Paciente (en la etiqueta):"), patientBox));
            sp.Children.Add(labelChk); sp.Children.Add(labelMode);
            sp.Children.Add(flatChk); sp.Children.Add(Row(Tag("Espesor de la base (mm):"), baseBox));
            sp.Children.Add(trimChk); sp.Children.Add(Row(Tag("Distancia del recorte al margen (mm):"), trimBox));
            sp.Children.Add(attChk); sp.Children.Add(deformOutChk);
            sp.Children.Add(hollowChk); sp.Children.Add(Row(Tag("Pared (mm):"), wallBox));
            sp.Children.Add(uniteChk); sp.Children.Add(Row(Tag("Tamaño de vóxel (mm; menor = más fino y más lento):"), voxelBox));
            sp.Children.Add(Row(Btn("Ver el modelo de la etapa actual", PreviewStage, true), Btn("Volver a la vista de dientes", EndPreview)));
            sp.Children.Add(Btn("Exportar los modelos de TODAS las etapas (STL)...", ExportStages, true));
            sp.Children.Add(Btn("Diseñar y exportar ALINEADORES de todas las etapas...", ExportAligners));
            sp.Children.Add(Btn("Comparar antes / después", CompareBeforeAfter));
            sp.Children.Add(Btn("Cancelar la exportación", () => { if (cancel != null) cancel.Cancel(); }));
            sp.Children.Add(Lbl("Retenedores (con los dientes en su posición final):"));
            archPick = Combo("Arcada superior", "Arcada inferior");
            retThick = Box("1.0", 45); wireDia = Box("0.9", 45); padRadius = Box("1.6", 45);
            sp.Children.Add(archPick);
            sp.Children.Add(Row(Tag("Cáscara removible, espesor (mm):"), retThick));
            sp.Children.Add(Btn("Retenedor removible (cáscara fina)...", RemovableRetainer));
            sp.Children.Add(Row(Tag("Alambre Ø mm:"), wireDia, Tag("parche radio mm:"), padRadius));
            sp.Children.Add(Btn("Retenedor fijo (alambre lingual canino a canino)...", FixedRetainer));
            sp.Children.Add(Lbl("El alambre y los parches son una referencia de forma y posición: no reemplazan el doblado clínico."));
            return sp;
        }

        OutputSettings ReadOutput()
        {
            var o = Data.Output;
            o.PatientLabel = patientBox.Text ?? ""; o.Label = labelChk.IsChecked == true; o.LabelMode = (LabelMode)Math.Max(0, labelMode.SelectedIndex);
            o.FlatBase = flatChk.IsChecked == true; o.BaseThicknessMm = Math.Max(0.5, Num(baseBox, 3)); o.TrimLine = trimChk.IsChecked == true; o.TrimOffsetMm = Math.Max(0, Num(trimBox, 1));
            o.IncludeAttachments = attChk.IsChecked == true; o.DeformGum = deformOutChk.IsChecked == true; o.Hollow = hollowChk.IsChecked == true; o.WallMm = Math.Max(1, Num(wallBox, 2));
            o.Unite = uniteChk.IsChecked == true; o.VoxelMm = Math.Max(0.1, Num(voxelBox, 0.2));
            return o;
        }

        Dictionary<int, ToothMove> PosesAt(int stage) { return vis.Keys.ToDictionary(f => f, f => plan != null ? plan.Pose(f, stage) : Data.GetMove(f)); }

        async void PreviewStage()
        {
            if (vis.Count == 0) { Say("Cargá los dientes primero."); return; }
            if (plan == null) CalcPlan();
            if (plan == null) return;
            int stage = Math.Max(0, Math.Min(plan.Stages, (int)stageSlider.Value));
            var o = ReadOutput(); var poses = PosesAt(stage); var data = Data; int total = plan.Stages; var engs = Engines().ToList();
            try
            {
                busy = true; Mouse.OverrideCursor = Cursors.Wait; Say("Armando el modelo de la etapa " + stage + " (puede tardar)...");
                var res = await Task.Run(() => engs.Select(e => StageBuilder.Build(e, data, stage, total, poses, o)).ToList());
                var group = new Model3DGroup(); var warns = new List<string>();
                foreach (var r in res) { group.Children.Add(Solid(r.Mesh, Color.FromRgb(225, 220, 205))); warns.AddRange(r.Warnings); }
                previewVisual.Content = group; teethVisual.Content = null; gumVisual.Content = null; axesVisual.Children.Clear();
                Say("Modelo de la etapa " + stage + ": " + string.Join(" · ", res.Select((r, i) => (engs[i].Upper ? "superior " : "inferior ") + r.Stats)) + (warns.Count > 0 ? ". Avisos: " + string.Join(" ", warns) : "."));
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: vista previa"); Say("No se pudo armar el modelo: " + ex.Message); }
            finally { busy = false; Mouse.OverrideCursor = null; }
        }

        void EndPreview()
        {
            previewVisual.Content = null; teethVisual.Content = teethGroup; gumVisual.Content = gumGroup; ApplyPoses();
        }

        async void ExportStages()
        {
            if (vis.Count == 0) { Say("Cargá los dientes primero."); return; }
            if (plan == null) CalcPlan();
            if (plan == null || plan.Stages == 0) { Say("No hay etapas para exportar."); return; }
            var dlg = new OpenFolderDialog { Title = "Carpeta donde guardar los modelos de cada etapa" };
            if (dlg.ShowDialog(this) != true) return;
            var o = ReadOutput(); var data = Data; var pl = plan; string dir = dlg.FolderName; var engs = Engines().ToList();
            cancel = new CancellationTokenSource(); var token = cancel.Token; var warns = new List<string>(); int written = 0;
            try
            {
                busy = true; MarkChanged();
                await Task.Run(() =>
                {
                    for (int st = 0; st <= pl.Stages; st++)
                        foreach (var e in engs)
                        {
                            token.ThrowIfCancellationRequested();
                            string arch = e.Upper ? "superior" : "inferior";
                            Dispatcher.BeginInvoke(new Action(() => Say("Exportando etapa " + st + " de " + pl.Stages + ", arcada " + arch + "...")));
                            var poses = e.Teeth.ToDictionary(t => t.Fdi, t => pl.Pose(t.Fdi, st));
                            var r = StageBuilder.Build(e, data, st, pl.Stages, poses, o);
                            string name = arch + "-etapa-" + st.ToString("00");
                            MeshTools.WriteStl(Path.Combine(dir, name + ".stl"), r.Mesh, name); written++;
                            foreach (var w in r.Warnings) warns.Add(name + ": " + w);
                        }
                    File.WriteAllText(Path.Combine(dir, "plan-de-etapas.txt"), pl.ToText().Replace("\n", "\r\n"), new UTF8Encoding(true));
                    File.WriteAllText(Path.Combine(dir, "etapas-movimiento-por-etapa.csv"), pl.StepsCsv(), new UTF8Encoding(true));
                });
                Say(written + " modelo(s) exportados en " + dir + ", más el plan y las tablas." + (warns.Count > 0 ? " Avisos: " + warns.Count + "." : ""));
                if (warns.Count > 0) MessageBox.Show(this, string.Join("\n", warns.Take(15)), "Exportar etapas: avisos", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (OperationCanceledException) { Say("Exportación cancelada (" + written + " modelo(s) ya guardados)."); }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: exportar etapas"); Say("No se pudo exportar: " + ex.Message); }
            finally { busy = false; cancel = null; }
        }

        SetupEngine PickedEngine()
        {
            var e = archPick.SelectedIndex == 0 ? upEng : loEng;
            if (e == null) Say("Esa arcada no está cargada.");
            return e;
        }

        async void RemovableRetainer()
        {
            var eng = PickedEngine(); if (eng == null) return;
            var dlg = new SaveFileDialog { Filter = "STL binario (*.stl)|*.stl", FileName = "retenedor-removible-" + (eng.Upper ? "superior" : "inferior") + ".stl" };
            if (dlg.ShowDialog(this) != true) return;
            var o = ReadOutput(); var data = Data; var finals = vis.Keys.ToDictionary(f => f, f => data.GetMove(f)); double th = Math.Max(0.5, Num(retThick, 1.0));
            try
            {
                busy = true; Mouse.OverrideCursor = Cursors.Wait; Say("Generando el retenedor removible (puede tardar)...");
                string path = dlg.FileName;
                var r = await Task.Run(() => { var res = Retainers.RemovableShell(eng, data, finals, o, th, 0.1, 0.15); MeshTools.WriteStl(path, res.Mesh, "retenedor"); return res; });
                Say("Retenedor guardado: " + path + ". " + r.FitSummary + (r.Warnings.Count > 0 ? " Avisos: " + string.Join(" ", r.Warnings) : "") + " Probalo sobre un modelo impreso.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: retenedor removible"); Say("No se pudo generar el retenedor: " + ex.Message); }
            finally { busy = false; Mouse.OverrideCursor = null; }
        }

        void FixedRetainer()
        {
            var eng = PickedEngine(); if (eng == null) return;
            var dlg = new SaveFileDialog { Filter = "STL binario (*.stl)|*.stl", FileName = "retenedor-fijo-" + (eng.Upper ? "superior" : "inferior") + ".stl" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var finals = vis.Keys.ToDictionary(f => f, f => Data.GetMove(f));
                var r = Retainers.FixedWire(eng, finals, eng.Upper ? 13 : 33, eng.Upper ? 23 : 43, Math.Max(0.3, Num(wireDia, 0.9)), Math.Max(0.5, Num(padRadius, 1.6)));
                if (r.Wire == null) { Say(string.Join(" ", r.Notes)); return; }
                string wire = dlg.FileName, pads = Path.Combine(Path.GetDirectoryName(wire), Path.GetFileNameWithoutExtension(wire) + "-parches.stl");
                MeshTools.WriteStl(wire, r.Wire, "alambre"); MeshTools.WriteStl(pads, r.Pads, "parches");
                Say("Guardados el alambre (" + wire + ") y los parches (" + pads + "). Es una referencia de forma y posición.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: retenedor fijo"); Say("No se pudo generar el retenedor: " + ex.Message); }
        }
    }
}
