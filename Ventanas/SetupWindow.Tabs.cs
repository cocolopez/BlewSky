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
using System.Windows.Threading;
using Microsoft.Win32;
using NVec = System.Numerics.Vector3;

namespace ImplantPlan
{
    public sealed partial class SetupWindow
    {
        // controles que se usan desde varios lugares
        readonly TextBlock analysisText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        readonly StackPanel iprPanel = new StackPanel();
        readonly ListBox attList = new ListBox { Height = 110 };
        readonly Slider stageSlider = new Slider { Minimum = 0, Maximum = 0, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 4, 0, 4) };
        readonly TextBlock stageLabel = new TextBlock { Margin = new Thickness(0, 2, 0, 2) };
        readonly TextBox stageText = new TextBox { IsReadOnly = true, Height = 160, FontFamily = new FontFamily("Consolas"), FontSize = 11, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap };
        readonly DispatcherTimer playTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        TextBox maxIpr, attHeight, attOffset, cutOffset, cutWidth, cutDepth;
        ComboBox attKind, strategy, archPick;
        TextBox[] limitBoxes = new TextBox[6];
        TextBox overlapBox, waveBox, holdBox, patientBox, baseBox, trimBox, wallBox, voxelBox, wireDia, padRadius, retThick;
        CheckBox labelChk, flatChk, trimChk, attChk, hollowChk, uniteChk, deformOutChk;
        ComboBox labelMode;
        CancellationTokenSource cancel;

        static double Get(ToothMove m, int i) { return i == 0 ? m.Mesial : i == 1 ? m.Vestibular : i == 2 ? m.Extrusion : i == 3 ? m.Tip : i == 4 ? m.Torque : m.Rotation; }
        static void Set(ToothMove m, int i, double v) { if (i == 0) m.Mesial = v; else if (i == 1) m.Vestibular = v; else if (i == 2) m.Extrusion = v; else if (i == 3) m.Tip = v; else if (i == 4) m.Torque = v; else m.Rotation = v; }

        // =====================================================================
        //  Pestaña Dientes
        // =====================================================================
        UIElement BuildTeethTab()
        {
            var sp = new StackPanel();
            sp.Children.Add(Lbl("Elegí uno o varios dientes (Ctrl / Mayús) y movelos con los campos o con − / +. En el 3D se ven los ejes locales del primero: rojo = mesial, verde = vestibular, azul = largo. Los giros son alrededor del centro de la corona."));
            toothList.Height = 210; toothList.SelectionMode = SelectionMode.Extended;
            toothList.SelectionChanged += (s, e) => { if (updatingFields) return; RefreshTeethFields(); ApplyPoses(); };
            sp.Children.Add(toothList);
            mirrorChk = Chk("Simetría: el diente del otro lado recibe el mismo movimiento (la rotación, espejada)", true);
            deformChk = Chk("Deformar la encía en la vista (más lento)", false);
            deformChk.Checked += (s, e) => RefreshGum(); deformChk.Unchecked += (s, e) => ResetGum();
            boneChk = Chk("Mostrar el hueso del CBCT de referencia", bone != null); boneChk.IsEnabled = bone != null;
            boneChk.Checked += (s, e) => { if (bone != null) boneVisual.Content = Solid(bone, Color.FromArgb(90, 235, 225, 200)); };
            boneChk.Unchecked += (s, e) => boneVisual.Content = null;
            sp.Children.Add(mirrorChk); sp.Children.Add(deformChk); sp.Children.Add(boneChk);
            for (int i = 0; i < 6; i++)
            {
                int idx = i;
                sp.Children.Add(Lbl(CompNames[i]));
                var box = Box("0", 70); moveBoxes[i] = box;
                box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { double v; if (double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) SetComp(idx, v, false); } };
                box.LostKeyboardFocus += (s, e) => { double v; if (!updatingFields && double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { var first = Selected().FirstOrDefault(f => vis.ContainsKey(f)); if (first != 0 && Math.Abs(Get(Data.GetMove(first), idx) - v) > 1e-9) SetComp(idx, v, false); } };
                sp.Children.Add(Row(box, Btn("−", () => SetComp(idx, -CompStep[idx], true), false), Btn("+", () => SetComp(idx, CompStep[idx], true), false)));
            }
            sp.Children.Add(Row(Btn("Poner a cero", ZeroSelected), Btn("Copiar al simétrico", CopyToMirror)));
            sp.Children.Add(Lbl("Centro de resistencia: mm bajo el centro de la corona (0 = girar sobre la corona; Enter para aplicar)"));
            var depth = Box(Data.RootDepth.ToString(CultureInfo.InvariantCulture), 70);
            depth.KeyDown += (s, e) =>
            {
                double v;
                if (e.Key != Key.Enter || !double.TryParse(depth.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return;
                PushUndo("Centro de resistencia"); Data.RootDepth = Math.Max(0, Math.Min(20, v));
                InvalidatePlan(); RefreshAll(false); MarkChanged();
            };
            sp.Children.Add(depth);
            sp.Children.Add(Lbl("Sin raíces en el escaneo: los giros se hacen sobre la corona, así que un tip o un torque grande también desplaza la raíz. Controlá siempre el efecto clínico."));
            return sp;
        }

        void RefreshList()
        {
            var keep = Selected(); updatingFields = true;
            toothList.Items.Clear();
            foreach (var v in vis.Values.OrderBy(x => x.Upper ? 0 : 1).ThenBy(x => x.Tooth.Fdi))
            {
                var mv = Data.GetMove(v.Tooth.Fdi); var parts = new List<string>();
                if (Math.Abs(mv.Mesial) > 1e-9) parts.Add("mes " + F(mv.Mesial)); if (Math.Abs(mv.Vestibular) > 1e-9) parts.Add("vest " + F(mv.Vestibular)); if (Math.Abs(mv.Extrusion) > 1e-9) parts.Add("ext " + F(mv.Extrusion));
                if (Math.Abs(mv.Tip) > 1e-9) parts.Add("tip " + F(mv.Tip) + "°"); if (Math.Abs(mv.Torque) > 1e-9) parts.Add("torque " + F(mv.Torque) + "°"); if (Math.Abs(mv.Rotation) > 1e-9) parts.Add("rot " + F(mv.Rotation) + "°");
                var it = new ListBoxItem { Content = (v.Upper ? "Sup " : "Inf ") + v.Tooth.Fdi + (parts.Count > 0 ? "   " + string.Join(" · ", parts) : ""), Tag = v.Tooth.Fdi };
                toothList.Items.Add(it);
                if (keep.Contains(v.Tooth.Fdi)) toothList.SelectedItems.Add(it);
            }
            updatingFields = false;
        }

        void RefreshTeethFields()
        {
            updatingFields = true;
            var first = Selected().FirstOrDefault(f => vis.ContainsKey(f));
            var mv = first != 0 ? Data.GetMove(first) : new ToothMove();
            for (int i = 0; i < 6; i++) moveBoxes[i].Text = F(Get(mv, i));
            updatingFields = false;
        }

        void InvalidatePlan() { plan = null; stageSlider.Maximum = 0; stageSlider.Value = 0; viewStage = -1; stageLabel.Text = "Calculá las etapas para ver el movimiento."; }

        void SetComp(int i, double value, bool delta)
        {
            var sel = Selected().Where(f => vis.ContainsKey(f)).ToList();
            if (sel.Count == 0) { Say("Elegí un diente en la lista."); return; }
            PushUndo("Mover");
            foreach (int f in sel)
            {
                var mv = Data.GetMove(f).Clone(); Set(mv, i, delta ? Get(mv, i) + value : value); Data.SetMove(f, mv);
                if (mirrorChk.IsChecked == true) { int p = ToothMotion.MirrorFdi(f); if (vis.ContainsKey(p) && !sel.Contains(p)) Data.SetMove(p, mv.Mirrored()); }
            }
            InvalidatePlan(); RefreshAll(false); MarkChanged();
            if (deformChk.IsChecked == true) RefreshGum();
        }

        void ZeroSelected()
        {
            var sel = Selected().Where(f => vis.ContainsKey(f)).ToList(); if (sel.Count == 0) return;
            PushUndo("Poner a cero");
            foreach (int f in sel) { Data.SetMove(f, new ToothMove()); int p = ToothMotion.MirrorFdi(f); if (mirrorChk.IsChecked == true && vis.ContainsKey(p)) Data.SetMove(p, new ToothMove()); }
            InvalidatePlan(); RefreshAll(false); MarkChanged();
        }

        void CopyToMirror()
        {
            var sel = Selected().Where(f => vis.ContainsKey(f)).ToList(); if (sel.Count == 0) return;
            PushUndo("Copiar al simétrico");
            foreach (int f in sel) { int p = ToothMotion.MirrorFdi(f); if (vis.ContainsKey(p)) Data.SetMove(p, Data.GetMove(f).Mirrored()); }
            InvalidatePlan(); RefreshAll(false); MarkChanged();
        }

        // =====================================================================
        //  Pestaña IPR y espacio
        // =====================================================================
        UIElement BuildSpaceTab()
        {
            var sp = new StackPanel();
            maxIpr = Box("0.5", 50); maxIpr.LostFocus += (s, e) => { Data.MaxIprPerContact = Math.Max(0.05, Num(maxIpr, 0.5)); ScheduleAnalysis(); };
            sp.Children.Add(Lbl("Desgaste interproximal (IPR): cuánto se desgasta en cada contacto (la mitad de cada diente). Los dientes que se superponen en el setup se ponen en rojo."));
            sp.Children.Add(Row(Tag("Máximo por contacto (mm):"), maxIpr));
            sp.Children.Add(Row(Btn("Sugerir IPR para las superposiciones", SuggestIpr, true), Btn("Borrar todo el IPR", () => { PushUndo("Borrar IPR"); Data.Ipr.Clear(); RefreshAll(false); MarkChanged(); })));
            sp.Children.Add(iprPanel);
            sp.Children.Add(analysisText);
            return sp;
        }

        void RebuildLists()
        {
            iprPanel.Children.Clear();
            foreach (var eng in Engines())
            {
                iprPanel.Children.Add(new TextBlock { Text = eng.Upper ? "Arcada superior" : "Arcada inferior", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 2) });
                foreach (var c in eng.Contacts())
                {
                    var key = c.Key; double cur; Data.Ipr.TryGetValue(key, out cur);
                    var box = Box(cur > 0 ? F(cur) : "0", 50);
                    box.LostFocus += (s, e) =>
                    {
                        double v = Math.Max(0, Num(box, 0)); double old; Data.Ipr.TryGetValue(key, out old);
                        if (Math.Abs(v - old) < 1e-9) return;
                        PushUndo("IPR"); if (v <= 0) Data.Ipr.Remove(key); else Data.Ipr[key] = v;
                        MarkChanged(); ScheduleAnalysis();
                    };
                    iprPanel.Children.Add(Row(Tag("Contacto " + key.Replace("-", " – ") + " (mm):"), box));
                }
            }
            attList.Items.Clear();
            foreach (var a in Data.Attachments) attList.Items.Add(new ListBoxItem { Content = a.Fdi + " · " + a.Kind + " · altura " + (a.HeightFraction * 100).ToString("0") + " % · " + (a.Vestibular ? "vestibular" : "lingual"), Tag = a });
            foreach (var c in Data.ElasticCuts) attList.Items.Add(new ListBoxItem { Content = c.Fdi + " · corte para elásticos (" + F(c.WidthMm) + " × " + F(c.DepthMm) + " mm)", Tag = c });
        }

        void SuggestIpr()
        {
            if (vis.Count == 0) { Say("Cargá los dientes primero."); return; }
            double max = Math.Max(0.05, Num(maxIpr, Data.MaxIprPerContact)); Data.MaxIprPerContact = max;
            PushUndo("Sugerir IPR");
            var moves = vis.Keys.ToDictionary(f => f, f => Data.GetMove(f)); int n = 0;
            foreach (var eng in Engines())
                foreach (var o in eng.Overlaps(moves, null))
                    if (o.Depth > 0.05) { Data.Ipr[o.Key] = Math.Min(max, Math.Ceiling(o.Depth * 20) / 20.0); n++; }
            RefreshAll(false); MarkChanged();
            Say(n + " contacto(s) con IPR sugerido (redondeado y limitado al máximo). Es una sugerencia: si falta más espacio hace falta otra solución (expansión, extracciones).");
        }

        void ScheduleAnalysis() { analysisTimer.Stop(); analysisTimer.Start(); }

        async void RunAnalysis()
        {
            if (analysisRunning || vis.Count == 0) { if (vis.Count == 0) analysisText.Text = ""; return; }
            analysisRunning = true; analysisText.Text = "Calculando superposiciones y espacio...";
            var moves = vis.Keys.ToDictionary(f => f, f => Data.GetMove(f)); var ipr = new Dictionary<string, double>(Data.Ipr); double max = Data.MaxIprPerContact;
            var engs = Engines().ToList();
            try
            {
                var res = await Task.Run(() => engs.Select(e => new { E = e, Ov = e.Overlaps(moves, ipr), Sp = e.SpaceBar(moves, ipr), W = e.ValidateIpr(ipr, max) }).ToList());
                var sb = new StringBuilder(); var keys = new HashSet<string>();
                foreach (var r in res)
                {
                    sb.AppendLine(r.E.Upper ? "ARCADA SUPERIOR" : "ARCADA INFERIOR");
                    var over = r.Ov.Where(o => o.Depth > 0.15).OrderByDescending(o => o.Depth).ToList();
                    if (over.Count == 0) sb.AppendLine("  Sin superposiciones entre dientes vecinos."); else foreach (var o in over) { sb.AppendLine("  ⚠ Superposición " + o.Key.Replace("-", " – ") + ": " + o.Depth.ToString("0.00") + " mm (hace falta IPR o mover menos)"); keys.Add(o.Key); }
                    if (r.Sp.Computed) sb.AppendLine("  Espacio: disponible " + r.Sp.Available.ToString("0.0") + " mm, requerido " + r.Sp.Required.ToString("0.0") + " mm → " + (r.Sp.Discrepancy >= 0 ? "+" : "") + r.Sp.Discrepancy.ToString("0.0") + " mm (" + r.Sp.Category + ")");
                    else sb.AppendLine("  Espacio: " + string.Join(" ", r.Sp.Notes));
                    foreach (var w in r.W) sb.AppendLine("  ⚠ " + w);
                    sb.AppendLine();
                }
                overlapKeys = keys; analysisText.Text = sb.ToString(); ApplyPoses();
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Setup: análisis"); analysisText.Text = "No se pudo calcular: " + ex.Message; }
            finally { analysisRunning = false; }
        }

        // =====================================================================
        //  Pestaña Attachments
        // =====================================================================
        UIElement BuildAttachmentsTab()
        {
            var sp = new StackPanel();
            attKind = Combo("Rectangular", "Biselado", "Optimizado", "Botón (para elásticos)");
            attHeight = Box("0.5", 50); attOffset = Box("0", 50);
            sp.Children.Add(Lbl("Attachments y botones: se pegan a la cara vestibular del diente elegido y se mueven con él. Sobresalen en los modelos desde la etapa 1."));
            sp.Children.Add(attKind);
            sp.Children.Add(Row(Tag("Altura sobre la corona (0 = cuello, 1 = punta):"), attHeight));
            sp.Children.Add(Row(Tag("Desplazamiento mesial (+) / distal (−), mm:"), attOffset));
            sp.Children.Add(Row(Btn("Agregar al diente elegido", AddAttachment, true), Btn("Quitar los del diente elegido", RemoveAttachments)));
            cutOffset = Box("0", 50); cutWidth = Box("4", 50); cutDepth = Box("1.6", 50);
            sp.Children.Add(Lbl("Corte para elásticos: un escote en la línea de recorte del alineador junto al botón."));
            sp.Children.Add(Row(Tag("Desplazamiento:"), cutOffset, Tag("ancho:"), cutWidth, Tag("hondo:"), cutDepth));
            sp.Children.Add(Row(Btn("Agregar corte al diente elegido", AddCut), Btn("Quitar los cortes del diente", RemoveCuts)));
            sp.Children.Add(Lbl("En el proyecto:")); sp.Children.Add(attList);
            return sp;
        }

        int FirstSelected() { return Selected().FirstOrDefault(f => vis.ContainsKey(f)); }

        void AddAttachment()
        {
            int f = FirstSelected(); if (f == 0) { Say("Elegí un diente en la lista."); return; }
            var spec = new AttachmentSpec { Fdi = f, Kind = (AttachmentKind)Math.Max(0, attKind.SelectedIndex), HeightFraction = Math.Max(0.05, Math.Min(0.95, Num(attHeight, 0.5))), MesialOffset = Num(attOffset, 0) };
            var m = AttachmentLibrary.Place(vis[f].Tooth, spec);
            if (m == null) { Say("No se pudo ubicar el attachment en ese diente (probá otra altura)."); return; }
            PushUndo("Agregar attachment"); Data.Attachments.Add(spec); AddAttachmentModel(spec);
            RefreshAll(false); MarkChanged(); Say("Attachment agregado al diente " + f + ".");
        }

        void RemoveAttachments()
        {
            var sel = Selected(); if (sel.Count == 0) return;
            PushUndo("Quitar attachments");
            Data.Attachments.RemoveAll(a => sel.Contains(a.Fdi));
            foreach (int f in sel) if (vis.ContainsKey(f)) { foreach (var a in vis[f].Atts) teethGroup.Children.Remove(a); vis[f].Atts.Clear(); }
            RefreshAll(false); MarkChanged();
        }

        void AddCut()
        {
            int f = FirstSelected(); if (f == 0) { Say("Elegí un diente en la lista."); return; }
            PushUndo("Agregar corte"); Data.ElasticCuts.Add(new ElasticCutSpec { Fdi = f, OffsetMm = Num(cutOffset, 0), WidthMm = Math.Max(1, Num(cutWidth, 4)), DepthMm = Math.Max(0.5, Num(cutDepth, 1.6)) });
            RefreshAll(false); MarkChanged(); Say("Corte para elásticos agregado: se ve en la línea de recorte de los modelos.");
        }

        void RemoveCuts()
        {
            var sel = Selected(); if (sel.Count == 0) return;
            PushUndo("Quitar cortes"); Data.ElasticCuts.RemoveAll(c => sel.Contains(c.Fdi)); RefreshAll(false); MarkChanged();
        }
    }
}
