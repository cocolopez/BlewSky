using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        sealed class Step
        {
            public string Name, Tip;
            public Func<bool> Done;
            public Action Run;          // acción del paso (puede abrir diálogos)
            public bool Counted = true; // cuenta para el progreso
        }

        // 0 = guía sobre escaneo, 1 = guía sobre tomografía, 2 = solo planificación
        int caseKind = 0;
        List<Step> steps = new List<Step>();
        DispatcherTimer wizTimer;
        string wizSig = "";
        int viewStep = -1;     // paso que se está mirando (-1 = el actual)
        bool syncing;

        static string WelcomeFlag { get { return Path.Combine(AppPaths.DataDir, "sin-bienvenida.flag"); } }

        void BuildSteps()
        {
            steps = new List<Step>();
            steps.Add(new Step { Name = "Abrir carpeta DICOM", Done = () => vol != null, Run = () => OpenDicom_Click(null, null),
                Tip = "Abrí la carpeta con los cortes DICOM de la tomografía (Archivo > Abrir carpeta DICOM) o cargá el caso de demostración." });
            steps.Add(new Step { Name = "Marcar arco dentario", Done = () => arch.Count >= 3, Run = () => { if (vol != null) SelectTool(Tool.Arch); },
                Tip = "Con la herramienta Arco, hacé clic en la vista axial siguiendo el centro de la cresta (3 o más puntos). Se generan la panorámica y los cortes transversales." });
            steps.Add(new Step { Name = "Trazar nervio dentario", Done = () => nerve.Count >= 2, Run = () => { if (vol != null) SelectTool(Tool.Nerve); },
                Tip = "Con la herramienta Nervio, marcá el conducto en el transversal o la panorámica. En Opciones podés usar el trazado semiautomático. Revisalo siempre." });
            steps.Add(new Step { Name = "Colocar implantes", Done = () => implants.Count > 0, Run = () => { if (vol != null) AddImplant_Click(null, null); },
                Tip = "Elegí marca, modelo y medida en el diálogo Agregar implante y hacé clic en cualquier vista para colocar la plataforma. Arrastrá para ajustar." });
            steps.Add(new Step { Name = "Marcar agujero mentoniano", Done = () => mentals.Count > 0, Run = () => { if (vol != null) SelectTool(Tool.Mental); },
                Tip = "Con la herramienta Mentoniano, hacé clic cerca del agujero en un corte o en la panorámica: el programa lo ajusta a la cavidad más cercana. Después podés usarlo como inicio del nervio (Opciones > Nervio y arco)." });
            if (caseKind == 0)
                steps.Add(new Step { Name = "Importar y alinear escaneo", Done = () => scanAligned, Run = () => { if (vol != null) ImportScan_Click(null, null); },
                    Tip = "Importá el escaneo intraoral (STL, PLY u OBJ) y alinealo con puntos de referencia, o importá la TC del modelo con marcadores (Opciones > Escaneo). Con escaneo, la guía se diseña sobre el modelo." });
            if (caseKind != 2)
                steps.Add(new Step { Name = "Dibujar curva de la guía", Done = () => guidePolyClosed, Run = () => { if (vol != null) CurveDraw_Click(null, null); },
                    Tip = "Con la herramienta Curva guía, marcá en la vista axial el contorno de la guía (clic en el primer punto para cerrarla). Arrastrá puntos para editarla o usá Automática." });
            if (caseKind != 2)
                steps.Add(new Step { Name = "Generar guía quirúrgica", Done = () => guideMesh != null, Run = () => { if (vol != null) GenGuide_Click(null, null); },
                    Tip = "En Opciones > 3D y guía ajustá espesor y ventanas y generá la guía. Después podés analizar la retención." });
            steps.Add(new Step
            {
                Name = caseKind != 2 ? "Guardar caso, guía e informe" : "Guardar caso e informe",
                Counted = false,
                Done = () => false,
                Run = () => { if (vol != null) FinishCase_Click(null, null); },
                Tip = "Guarda en una carpeta el plan, la guía (STL), los dientes virtuales, el informe PDF y el pedido de piezas."
            });
        }

        void InitWizard()
        {
            SetupRot();
            InitMaximize();
            BuildSteps();
            wizTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            wizTimer.Tick += (s, e) => { SyncSliders(); UpdateWizard(); };
            wizTimer.Start();
            UpdateWizard();
            Loaded += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!ShowLegalNoticeIfNeeded()) { Close(); return; }
                ShowWelcome(false);
            }), DispatcherPriority.ApplicationIdle);
        }

        // ---------- bienvenida ----------
        void ShowWelcome(bool force)
        {
            if (!force)
            {
                try { if (File.Exists(WelcomeFlag)) return; } catch { }
            }
            var w = new WelcomeWindow(caseKind) { Owner = this };
            if (w.ShowDialog() != true) return;
            caseKind = w.KindIndex;
            BuildSteps(); viewStep = -1; wizSig = ""; UpdateWizard();
            if (w.DontShowAgain)
            {
                try { Directory.CreateDirectory(AppPaths.DataDir); File.WriteAllText(WelcomeFlag, "1"); } catch { }
            }
            switch (w.ImportIndex)
            {
                case 0: OpenDicom_Click(null, null); break;
                case 1: Demo_Click(null, null); break;
                case 2: OpenPlan_Click(null, null); break;
            }
        }

        void Wizard_Open(object sender, RoutedEventArgs e) { RightTabs.SelectedIndex = 0; ShowWelcome(true); }
        void Welcome_Click(object sender, RoutedEventArgs e) { ShowWelcome(true); }

        // ---------- agregar implante ----------
        void AddImplant_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { SetStatus("Primero abrí una carpeta DICOM o cargá el caso de demostración."); return; }
            double d = DiaCombo.SelectedItem is double ? (double)DiaCombo.SelectedItem : 4.1;
            double l = LenCombo.SelectedItem is double ? (double)LenCombo.SelectedItem : 10;
            var w = new AddImplantWindow(catalog, sleeves, ModelCombo.SelectedItem as ImplantModel, d, l, ArcadaCombo.SelectedIndex == 0, SleeveCombo.SelectedItem as SleeveModel) { Owner = this };
            if (w.ShowDialog() != true) return;
            bool was = updating;
            updating = true;
            ModelCombo.SelectedItem = w.Model;
            ArcadaCombo.SelectedIndex = w.Inferior ? 0 : 1;
            if (w.Sleeve != null) SleeveCombo.SelectedItem = w.Sleeve;
            updating = was;
            ApplyModelToCombos(w.Model, w.Dia, w.Len);
            SelectTool(Tool.Implant);
            SetStatus("Listo: " + w.Model.Display + " Ø" + w.Dia.ToString("0.##") + " x " + w.Len.ToString("0.#") + ". Hacé clic en una vista para colocarlo.");
        }

        // ---------- barra de pasos ----------
        int WizardCurrent()
        {
            for (int i = 0; i < steps.Count; i++) if (steps[i].Counted && !steps[i].Done()) return i;
            return steps.Count - 1;
        }

        void StepPrev_Click(object sender, RoutedEventArgs e)
        {
            int c = viewStep < 0 ? WizardCurrent() : viewStep;
            viewStep = Math.Max(0, c - 1); wizSig = ""; UpdateWizard();
        }

        void StepNext_Click(object sender, RoutedEventArgs e)
        {
            int c = viewStep < 0 ? WizardCurrent() : viewStep;
            viewStep = Math.Min(steps.Count - 1, c + 1); wizSig = ""; UpdateWizard();
        }

        void StepDo_Click(object sender, RoutedEventArgs e)
        {
            int c = viewStep < 0 ? WizardCurrent() : viewStep;
            RunStep(c);
        }

        void StepRow_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var b = sender as Border;
            if (b == null) return;
            viewStep = (int)b.Tag; wizSig = ""; UpdateWizard();
        }

        void RunStep(int i)
        {
            if (i < 0 || i >= steps.Count) return;
            steps[i].Run();
            wizSig = ""; UpdateWizard();
        }

        void UpdateWizard()
        {
            if (StepsPanel == null || steps.Count == 0) return;
            var done = new bool[steps.Count];
            for (int i = 0; i < steps.Count; i++) done[i] = steps[i].Done();
            int cur = WizardCurrent();
            string sig = string.Join(",", done) + "|" + cur + "|" + tool + "|" + viewStep + "|" + caseKind;
            if (sig == wizSig) return;
            // si avanzó el estado, volver a seguir el paso actual
            string prog = string.Join(",", done);
            if (prog != lastProg) { lastProg = prog; viewStep = -1; sig = prog + "|" + cur + "|" + tool + "|" + viewStep + "|" + caseKind; }
            wizSig = sig;
            int shown = viewStep < 0 ? cur : viewStep;

            TbNav.IsChecked = tool == Tool.Nav;
            TbImplant.IsChecked = tool == Tool.Implant;
            TbNerve.IsChecked = tool == Tool.Nerve;
            TbArch.IsChecked = tool == Tool.Arch;
            TbRuler.IsChecked = tool == Tool.Ruler;
            TbMental.IsChecked = tool == Tool.Mental;
            TbCurve.IsChecked = tool == Tool.GuideCurve;

            int nDone = 0, nCount = 0;
            for (int i = 0; i < steps.Count; i++) if (steps[i].Counted) { nCount++; if (done[i]) nDone++; }
            double pct = nCount > 0 ? (double)nDone / nCount : 0;
            ProgText.Text = ((int)Math.Round(pct * 100)) + "%";
            DrawProgress(pct);

            TipText.Text = steps[shown].Tip;
            StepBarText.Text = "Paso " + (shown + 1) + " de " + steps.Count + ": " + steps[shown].Name;
            BtnPrev.IsEnabled = shown > 0;
            BtnNext.IsEnabled = shown < steps.Count - 1;
            NextLabel.Text = shown < steps.Count - 1 ? "Continuar: " + steps[shown + 1].Name : "Último paso";

            var blue = new SolidColorBrush(Color.FromRgb(0x2E, 0x8F, 0xF0));
            var panel = new SolidColorBrush(Color.FromRgb(0x13, 0x23, 0x3A));
            var dim = new SolidColorBrush(Color.FromRgb(0x5F, 0x7B, 0x9E));
            var txt = new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA));
            var ok = new SolidColorBrush(Color.FromRgb(0x5D, 0xE0, 0x8A));
            StepsPanel.Children.Clear();
            for (int i = 0; i < steps.Count; i++)
            {
                bool isDone = done[i], isShown = i == shown;
                var row = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 0, 0, 3),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Background = isShown ? blue : panel,
                    Tag = i
                };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock
                {
                    Text = isDone ? "\u2713" : (i + 1).ToString(),
                    Width = 22,
                    FontWeight = FontWeights.Bold,
                    Foreground = isDone ? ok : (isShown ? Brushes.White : dim)
                });
                sp.Children.Add(new TextBlock
                {
                    Text = steps[i].Name,
                    FontWeight = isShown ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isShown ? Brushes.White : (isDone ? txt : dim)
                });
                row.Child = sp;
                row.MouseLeftButtonUp += StepRow_Click;
                StepsPanel.Children.Add(row);
            }
        }
        string lastProg = "";

        void DrawProgress(double pct)
        {
            if (pct <= 0) { ProgArc.Data = null; return; }
            if (pct > 0.999) pct = 0.999;
            const double cx = 28, cy = 28, r = 25;
            double a = pct * 2 * Math.PI;
            var start = new Point(cx, cy - r);
            var end = new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
            var fig = new PathFigure { StartPoint = start };
            fig.Segments.Add(new ArcSegment(end, new Size(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true));
            ProgArc.Data = new PathGeometry(new[] { fig });
        }

        // ---------- barras de corte y densidad ----------
        void SyncSliders()
        {
            if (vol == null) return;
            syncing = true;
            try
            {
                if (Math.Abs(SliceSlider.Maximum - vol.ZTop) > 0.01) SliceSlider.Maximum = Math.Max(1, vol.ZTop);
                if (Math.Abs(SliceSlider.Value - cross.Z) > 0.05) SliceSlider.Value = Math.Max(0, Math.Min(SliceSlider.Maximum, cross.Z));
                SliceLabel.Text = cross.Z.ToString("0") + " mm";
                if (Math.Abs(DensitySlider.Value - VolThr.Value) > 0.5) DensitySlider.Value = VolThr.Value;
                DensityLabel.Text = DensitySlider.Value.ToString("0");
            }
            finally { syncing = false; }
        }

        void SliceSlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (syncing || !ready || vol == null) return;
            SetCross(new Point3D(cross.X, cross.Y, SliceSlider.Value), false);
        }

        void DensitySlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (syncing || !ready) return;
            VolThr.Value = DensitySlider.Value;
        }

        // ---------- herramientas ----------
        void SelectTool(Tool t)
        {
            switch (t)
            {
                case Tool.Nav: ToolNav.IsChecked = true; break;
                case Tool.Implant: ToolImplant.IsChecked = true; break;
                case Tool.Nerve: ToolNerve.IsChecked = true; break;
                case Tool.Arch: ToolArch.IsChecked = true; break;
                case Tool.Ruler: ToolRuler.IsChecked = true; break;
                case Tool.Mental: ToolMental.IsChecked = true; break;
                case Tool.GuideCurve: ToolCurve.IsChecked = true; break;
            }
            wizSig = "";
            UpdateWizard();
        }

        void TbTool_Click(object sender, RoutedEventArgs e)
        {
            string tag = null;
            var fe = sender as FrameworkElement;
            if (fe != null) tag = fe.Tag as string;
            if (tag == null) return;
            SelectTool((Tool)Enum.Parse(typeof(Tool), tag));
        }
    }
}
