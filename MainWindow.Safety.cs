using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace ImplantPlan
{
    /// <summary>
    /// Etapa 2: avisos de planificación en tiempo real (implante–implante, nervio, pared ósea, seno / fosa nasal),
    /// trazado asistido de seno y fosa nasal, y plano de reducción ósea.
    /// </summary>
    public partial class MainWindow
    {
        PlanningSettings planning = PlanningSettings.Load();
        SafetyReport lastSafety = new SafetyReport();
        string shownSafetySig = "";
        DispatcherTimer safetyTimer;
        ListBox safetyList; TextBlock safetyTitle;

        sealed class CavityItem { public CavityMask Mask; public GeometryModel3D Model, FloorModel; }
        readonly List<CavityItem> cavities = new List<CavityItem>();
        string cavityName; readonly List<System.Numerics.Vector3> cavitySeeds = new List<System.Numerics.Vector3>();

        ReductionPlane? reduction;
        GeometryModel3D reductionBoneModel, reductionPlaneModel;

        static System.Numerics.Vector3 V3(Point3D p) { return new System.Numerics.Vector3((float)p.X, (float)p.Y, (float)p.Z); }

        void InitPlanning()
        {
            var host = SafetyHost;
            safetyTitle = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            safetyList = new ListBox { Margin = new Thickness(8, 0, 8, 8), BorderThickness = new Thickness(0) };
            var bar = new DockPanel { Margin = new Thickness(8, 4, 8, 4) };
            DockPanel.SetDock(bar, Dock.Top);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(btns, Dock.Right);
            var b1 = new Button { Content = "Distancias de aviso...", Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, 0, 6, 0) };
            b1.Click += (s, e) => SafetySettings_Click(s, e);
            var b2 = new Button { Content = "Cerrar", Padding = new Thickness(10, 2, 10, 2) };
            b2.Click += (s, e) => { SafetyHost.Visibility = Visibility.Collapsed; };
            btns.Children.Add(b1); btns.Children.Add(b2);
            bar.Children.Add(btns); bar.Children.Add(safetyTitle);
            var dock = new DockPanel();
            dock.Children.Add(bar); dock.Children.Add(safetyList);
            host.Child = dock;
            UpdateSafetyUi();
        }

        // =====================================================================
        //  Avisos en tiempo real
        // =====================================================================
        void ScheduleSafetyCheck()
        {
            if (safetyTimer == null)
            {
                safetyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                safetyTimer.Tick += (s, e) => { safetyTimer.Stop(); RunSafetyCheck(); };
            }
            safetyTimer.Stop(); safetyTimer.Start();
        }

        void RunSafetyCheck()
        {
            try
            {
                var imps = new List<PlanImplant>();
                for (int i = 0; i < implants.Count; i++)
                {
                    var im = implants[i]; var d = im.Dir;
                    imps.Add(new PlanImplant { Name = "#" + (i + 1), Head = V3(im.Head), Dir = new System.Numerics.Vector3((float)d.X, (float)d.Y, (float)d.Z), Dia = (float)im.Dia, Len = (float)im.Len });
                }
                var nv = nerve.Select(V3).ToList();
                Func<System.Numerics.Vector3, float> hu = null;
                var v = vol;
                if (v != null) hu = p => (float)v.Sample(p.X, p.Y, p.Z);
                System.Numerics.Vector3? ac = null;
                if (curve != null && curve.X != null && curve.X.Length > 0) ac = new System.Numerics.Vector3((float)curve.X.Average(), (float)curve.Y.Average(), 0);
                lastSafety = SafetyChecker.Check(imps, nv, Num(NerveBox, 2.0), planning.Safety, hu, cavities.Select(c => c.Mask).ToList(), ac, reduction);
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Avisos de planificación");
                lastSafety = new SafetyReport();
            }
            UpdateSafetyUi();
            string sig = lastSafety.ColorSignature;
            if (sig != shownSafetySig) { shownSafetySig = sig; Rebuild3D(); }
        }

        void UpdateSafetyUi()
        {
            if (safetyList == null) return;
            var w = lastSafety.Warnings;
            int red = w.Count(x => x.Severity == Severity.Red);
            SafetyBadge.Text = w.Count == 0 ? "" : (red > 0 ? "● " : "● ") + w.Count + (w.Count == 1 ? " aviso" : " avisos") + " de planificación";
            SafetyBadge.Foreground = new SolidColorBrush(red > 0 ? Color.FromRgb(0xFF, 0x6B, 0x6B) : Color.FromRgb(0xFF, 0xD2, 0x7A));
            SafetyBadge.Visibility = w.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            safetyTitle.Text = "Avisos de planificación (" + w.Count + ")";
            safetyList.Items.Clear();
            foreach (var x in w.OrderByDescending(a => a.Severity))
                safetyList.Items.Add(new ListBoxItem
                {
                    Content = "● " + x.Message,
                    Foreground = new SolidColorBrush(x.Severity == Severity.Red ? Color.FromRgb(0xFF, 0x6B, 0x6B) : Color.FromRgb(0xFF, 0xD2, 0x7A)),
                    ToolTip = "Rojo: no recomendable / invade. Amarillo: zona de precaución. Las distancias se cambian en Implantes → Avisos de planificación."
                });
            if (w.Count == 0)
                safetyList.Items.Add(new ListBoxItem { Content = implants.Count == 0 ? "Colocá implantes para ver los avisos." : "Sin avisos con las distancias actuales.", Foreground = new SolidColorBrush(Color.FromRgb(0x7B, 0xE0, 0x9A)) });
        }

        Color ImplantColor(ImplantItem im, bool selected)
        {
            int i = implants.IndexOf(im);
            var sev = (i >= 0 && i < lastSafety.PerImplant.Length) ? lastSafety.PerImplant[i] : Severity.Ok;
            if (sev == Severity.Red) return Color.FromRgb(230, 30, 50);
            if (sev == Severity.Yellow) return Color.FromRgb(255, 200, 0);
            return selected ? Colors.OrangeRed : Colors.DodgerBlue;
        }

        void SafetyBadge_Click(object sender, MouseButtonEventArgs e) { ToggleSafetyPanel(); }
        void ToggleSafety_Click(object sender, RoutedEventArgs e) { ToggleSafetyPanel(); }
        void ToggleSafetyPanel()
        {
            SafetyHost.Visibility = SafetyHost.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (SafetyHost.Visibility == Visibility.Visible) RunSafetyCheck();
        }

        void SafetySettings_Click(object sender, RoutedEventArgs e)
        {
            var s = planning.Safety;
            Func<double, string> f = d => d.ToString("0.0#", CultureInfo.InvariantCulture);
            var fields = new List<FormField>
            {
                new FormField { Label = "Nervio: rojo si el borde del implante queda a menos de (mm)", Text = f(s.NerveRedMm) },
                new FormField { Label = "Nervio: amarillo si queda a menos de (mm)", Text = f(s.NerveYellowMm) },
                new FormField { Label = "Entre implantes: rojo a menos de (mm)", Text = f(s.ImplantRedMm) },
                new FormField { Label = "Entre implantes: amarillo a menos de (mm)", Text = f(s.ImplantYellowMm) },
                new FormField { Label = "Pared ósea alrededor del implante: rojo a menos de (mm)", Text = f(s.BoneRedMm) },
                new FormField { Label = "Pared ósea: amarillo a menos de (mm)", Text = f(s.BoneYellowMm) },
                new FormField { Label = "Seno / fosa nasal: amarillo a menos de (mm); rojo si lo invade", Text = f(s.CavityYellowMm) },
                new FormField { Label = "Valor del volumen por debajo del cual ya no se considera hueso (HU)", Text = f(s.BoneThresholdHu), Hint = "La escala de los CBCT varía entre equipos: ajustalo si aparecen avisos de pared ósea que no corresponden." },
                new FormField { Label = "Controlar la pared ósea (cortical)", Text = s.CheckBone ? "1" : "0", IsCheck = true },
                new FormField { Label = "Controlar la distancia a seno y fosa nasal", Text = s.CheckCavities ? "1" : "0", IsCheck = true }
            };
            string[] v;
            int r = FormDialog.Ask(this, "Avisos de planificación", "Distancias entre los bordes. Son una ayuda: el profesional verifica siempre.", fields, out v, "Guardar", "Valores por defecto");
            if (r == 0) return;
            if (r == 2) planning.Safety = new SafetySettings();
            else
            {
                s.NerveRedMm = FormDialog.Num(v[0], s.NerveRedMm); s.NerveYellowMm = FormDialog.Num(v[1], s.NerveYellowMm);
                s.ImplantRedMm = FormDialog.Num(v[2], s.ImplantRedMm); s.ImplantYellowMm = FormDialog.Num(v[3], s.ImplantYellowMm);
                s.BoneRedMm = FormDialog.Num(v[4], s.BoneRedMm); s.BoneYellowMm = FormDialog.Num(v[5], s.BoneYellowMm);
                s.CavityYellowMm = FormDialog.Num(v[6], s.CavityYellowMm); s.BoneThresholdHu = FormDialog.Num(v[7], s.BoneThresholdHu);
                s.CheckBone = v[8] == "1"; s.CheckCavities = v[9] == "1";
            }
            planning.Save();
            RunSafetyCheck();
        }

        // =====================================================================
        //  Seno maxilar y fosa nasal (trazado asistido)
        // =====================================================================
        void TraceSinus_Click(object sender, RoutedEventArgs e) { StartCavity("Seno maxilar"); }
        void TraceNasal_Click(object sender, RoutedEventArgs e) { StartCavity("Fosa nasal"); }

        void StartCavity(string name)
        {
            if (vol == null) { MessageBox.Show(this, "Primero cargá un volumen."); return; }
            if (cavities.Any(c => c.Mask.Name == name) &&
                MessageBox.Show(this, "Ya hay un trazado de \"" + name + "\". ¿Hacer uno nuevo y reemplazarlo?", "Trazar cavidad", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            cavityName = name; cavitySeeds.Clear(); tool = Tool.Cavity;
            SetStatus(name + ": marcá 3 puntos ADENTRO de la cavidad (aire), en cortes distintos. Punto 1 de 3.");
        }

        void CavityPick(Point3D p)
        {
            if (vol == null || cavityName == null) return;
            float hu = (float)vol.Sample(p.X, p.Y, p.Z);
            if (hu > -300) { SetStatus("Ese punto no es aire (valor " + hu.ToString("0") + "): marcá adentro de " + cavityName + "."); return; }
            cavitySeeds.Add(V3(p));
            if (cavitySeeds.Count < 3) { SetStatus(cavityName + ": punto " + cavitySeeds.Count + " de 3. Marcá otro en otro corte."); return; }
            var seeds = cavitySeeds.ToList(); string name = cavityName;
            cavityName = null; cavitySeeds.Clear(); tool = Tool.Nav;
            TraceCavityAsync(name, seeds, -400f);
        }

        async Task TraceCavityAsync(string name, List<System.Numerics.Vector3> seeds, float airHu)
        {
            var v = vol;
            try
            {
                IsEnabled = false;
                SetStatus("Trazando " + name + "...");
                var res = await Task.Run(() =>
                {
                    var mask = CavityTracer.Grow(v, seeds, name, airHu, 40, 1.5);
                    return Tuple.Create(mask, mask.ToMesh(), mask.FloorMesh(2));
                });
                AddCavity(res.Item1, res.Item2, res.Item3);
                Rebuild3D();
                SetStatus(res.Item1.Message + (name.StartsWith("Seno") ? " Se muestra también el piso del seno (verde)." : ""));
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Trazar " + name);
                SetStatus("No se pudo trazar " + name + ": " + ex.Message);
                MessageBox.Show(this, ex.Message, "Trazar " + name, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { IsEnabled = true; }
        }

        void AddCavity(CavityMask mask, TriMesh mesh, TriMesh floor)
        {
            cavities.RemoveAll(c => c.Mask.Name == mask.Name);
            var it = new CavityItem { Mask = mask };
            bool sinus = mask.Name.StartsWith("Seno");
            if (mesh != null && mesh.T.Count > 0) it.Model = MakeModel(ToGeometry(mesh), sinus ? Color.FromArgb(110, 80, 200, 255) : Color.FromArgb(110, 120, 230, 160));
            if (floor != null && floor.T.Count > 0 && sinus) it.FloorModel = MakeModel(ToGeometry(floor), Color.FromArgb(180, 60, 220, 90));
            cavities.Add(it);
        }

        void ClearCavities_Click(object sender, RoutedEventArgs e)
        {
            cavities.Clear(); cavityName = null; cavitySeeds.Clear();
            Rebuild3D();
            SetStatus("Se quitaron los trazados de seno y fosa nasal.");
        }

        void AddPlanningModels()
        {
            foreach (var c in cavities)
            {
                if (c.Model != null) View3D.Children.Add(new ModelVisual3D { Content = c.Model });
                if (c.FloorModel != null) View3D.Children.Add(new ModelVisual3D { Content = c.FloorModel });
            }
            if (reductionPlaneModel != null && reduction.HasValue) View3D.Children.Add(new ModelVisual3D { Content = reductionPlaneModel });
        }

        // =====================================================================
        //  Plano de reducción ósea
        // =====================================================================
        void Reduction_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { MessageBox.Show(this, "Primero cargá un volumen."); return; }
            bool inf = ArcadaCombo.SelectedIndex == 0;
            double z0 = cross.Z; double tx = 0, ty = 0;
            if (reduction.HasValue)
            {
                var n = reduction.Value.Normal;
                z0 = reduction.Value.Point.Z; inf = n.Z < 0;
                tx = Math.Atan(n.Y / n.Z) * 180 / Math.PI; ty = Math.Atan(n.X / n.Z) * 180 / Math.PI;
            }
            var fields = new List<FormField>
            {
                new FormField { Label = "Altura del plano (Z, mm). El punto del cursor es " + cross.Z.ToString("0.0", CultureInfo.InvariantCulture), Text = z0.ToString("0.0", CultureInfo.InvariantCulture), Hint = "Mirá las alturas en los cortes coronal y sagital; el hueso por encima (mandíbula) o por debajo (maxilar) se considera removido." },
                new FormField { Label = "Inclinación sagital (grados)", Text = tx.ToString("0.#", CultureInfo.InvariantCulture) },
                new FormField { Label = "Inclinación coronal (grados)", Text = ty.ToString("0.#", CultureInfo.InvariantCulture) },
                new FormField { Label = "Hueso que se conserva", Options = new[] { "Lo de abajo (mandíbula)", "Lo de arriba (maxilar)" }, Text = inf ? "Lo de abajo (mandíbula)" : "Lo de arriba (maxilar)" }
            };
            string[] v;
            int r = FormDialog.Ask(this, "Plano de reducción ósea", "El hueso del lado reducido se saca del hueso 3D, no cuenta para los avisos de pared ósea y no se usa como superficie al generar la guía.", fields, out v, "Aplicar", reduction.HasValue ? "Quitar la reducción" : null);
            if (r == 0) return;
            if (r == 2) { reduction = null; reductionBoneModel = null; reductionPlaneModel = null; Rebuild3D(); SetStatus("Se quitó el plano de reducción."); return; }
            double z = FormDialog.Num(v[0], z0);
            var point = new System.Numerics.Vector3((float)cross.X, (float)cross.Y, (float)z);
            reduction = ReductionPlane.FromHeight(point, FormDialog.Num(v[1], 0), FormDialog.Num(v[2], 0), v[3] == "0");
            ApplyReductionModels();
            Rebuild3D();
            string extra = boneMesh != null ? " Se reduce hasta " + BoneReduction.MaxReductionAt(boneMesh.V, reduction.Value).ToString("0.0") + " mm de hueso." : "";
            SetStatus("Plano de reducción aplicado." + extra + " La próxima guía se apoya sobre el hueso ya reducido.");
        }

        void ApplyReductionModels()
        {
            if (!reduction.HasValue) { reductionBoneModel = null; reductionPlaneModel = null; return; }
            var pl = reduction.Value;
            try
            {
                reductionBoneModel = null;
                if (boneMesh != null && boneMesh.T.Count > 0)
                {
                    var rm = BoneReduction.ReduceMesh(boneMesh, pl);
                    if (rm.T.Count > 0) reductionBoneModel = MakeModel(ToGeometry(rm), Color.FromRgb(232, 222, 200));
                }
                // cuadrado translúcido que muestra el plano, centrado en los implantes
                var c = System.Numerics.Vector3.Zero;
                if (implants.Count > 0) { foreach (var im in implants) c += V3(im.Head); c /= implants.Count; } else c = V3(cross);
                c -= pl.Normal * pl.SignedDistance(c);
                var n = pl.Normal;
                var u = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(n, Math.Abs(n.X) < 0.9f ? System.Numerics.Vector3.UnitX : System.Numerics.Vector3.UnitY));
                var w = System.Numerics.Vector3.Cross(n, u);
                var q = new TriMesh();
                foreach (var corner in new[] { c - u * 25 - w * 25, c + u * 25 - w * 25, c + u * 25 + w * 25, c - u * 25 + w * 25 }) q.V.Add(corner);
                q.T.AddRange(new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 });
                reductionPlaneModel = MakeModel(ToGeometry(q), Color.FromArgb(90, 255, 220, 60));
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Plano de reducción"); }
        }

        // =====================================================================
        //  Guardar y restaurar en el plan
        // =====================================================================
        void FillPlanningState(PlanDto plan)
        {
            plan.Cavities = cavities.Select(c => new CavityDto { Name = c.Mask.Name, Threshold = c.Mask.Threshold, Seeds = c.Mask.Seeds.Select(s => s.Select(x => (double)x).ToArray()).ToList() }).ToList();
            if (reduction.HasValue)
            {
                var r = reduction.Value;
                plan.Reduction = new double[] { r.Point.X, r.Point.Y, r.Point.Z, r.Normal.X, r.Normal.Y, r.Normal.Z };
            }
            plan.GuideType = guideParams != null ? guideParams.Type.ToString() : null;
        }

        async Task RestorePlanningState(PlanDto plan)
        {
            cavities.Clear();
            reduction = null; reductionBoneModel = null; reductionPlaneModel = null;
            if (plan.Reduction != null && plan.Reduction.Length == 6)
            {
                reduction = new ReductionPlane(new System.Numerics.Vector3((float)plan.Reduction[0], (float)plan.Reduction[1], (float)plan.Reduction[2]),
                                               new System.Numerics.Vector3((float)plan.Reduction[3], (float)plan.Reduction[4], (float)plan.Reduction[5]));
                ApplyReductionModels();
            }
            GuideType gt;
            if (!string.IsNullOrEmpty(plan.GuideType) && Enum.TryParse(plan.GuideType, out gt)) { guideParams = GuideParams.For(gt); UpdateGuideTypeChecks(); }
            if (plan.Cavities != null && vol != null)
                foreach (var c in plan.Cavities)
                {
                    try
                    {
                        var seeds = c.Seeds.Where(s => s != null && s.Length == 3).Select(s => new System.Numerics.Vector3((float)s[0], (float)s[1], (float)s[2])).ToList();
                        if (seeds.Count == 0) continue;
                        var v = vol; string nm = c.Name; float thr = (float)c.Threshold;
                        var res = await Task.Run(() => { var m = CavityTracer.Grow(v, seeds, nm, thr, 40, 1.5); return Tuple.Create(m, m.ToMesh(), m.FloorMesh(2)); });
                        AddCavity(res.Item1, res.Item2, res.Item3);
                    }
                    catch (Exception ex) { ErrorLog.Add(ex, "Restaurar " + c.Name); }
                }
            shownSafetySig = "";
        }
    }
}
