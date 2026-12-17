using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        // Pasos del asistente (estilo "Wizard Panel"): el estado se deduce de lo que ya hay cargado.
        static readonly string[] StepNames =
        {
            "Abrir carpeta DICOM",
            "Marcar arco dentario",
            "Trazar nervio dentario",
            "Colocar implantes",
            "Importar y alinear escaneo",
            "Generar guía quirúrgica",
            "Exportar guía e informe"
        };

        static readonly string[] StepTips =
        {
            "Abrí la carpeta con los cortes DICOM de la tomografía (Archivo > Abrir carpeta DICOM) o cargá el caso de demostración.",
            "Con la herramienta Arco, hacé clic en la vista axial siguiendo el centro de la cresta (3 o más puntos). Se generan la panorámica y los cortes transversales.",
            "Con la herramienta Nervio, marcá el conducto dentario en el transversal o la panorámica. En el panel Opciones podés usar el trazado semiautomático. Revisalo siempre.",
            "Con la herramienta Implante, hacé clic en cualquier vista para colocar la plataforma. Elegí marca y modelo en Opciones > Implantes.",
            "Importá el escaneo intraoral (STL, PLY u OBJ) y alinealo con puntos de referencia. Es opcional, pero con escaneo la guía se diseña sobre el modelo.",
            "En Opciones > 3D y guía, ajustá espesor y ventanas, y generá la guía. Después podés analizar la retención.",
            "Exportá la guía a STL desde el menú Archivo y generá el informe PDF con los datos del paciente."
        };

        DispatcherTimer wizTimer;
        string wizSig = "";

        void InitWizard()
        {
            wizTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            wizTimer.Tick += (s, e) => UpdateWizard();
            wizTimer.Start();
            UpdateWizard();
        }

        bool[] WizardDone()
        {
            return new[]
            {
                vol != null,
                arch.Count >= 3,
                nerve.Count >= 2,
                implants.Count > 0,
                scanAligned,
                guideMesh != null
            };
        }

        int WizardCurrent(bool[] done)
        {
            for (int i = 0; i < done.Length; i++) if (!done[i]) return i;
            return done.Length;
        }

        void UpdateWizard()
        {
            if (StepsPanel == null) return;
            var done = WizardDone();
            int cur = WizardCurrent(done);
            string sig = string.Join(",", done) + "|" + cur + "|" + tool;
            if (sig == wizSig) return;
            wizSig = sig;

            // barra de iconos: herramienta activa
            TbNav.IsChecked = tool == Tool.Nav;
            TbImplant.IsChecked = tool == Tool.Implant;
            TbNerve.IsChecked = tool == Tool.Nerve;
            TbArch.IsChecked = tool == Tool.Arch;
            TbRuler.IsChecked = tool == Tool.Ruler;

            int nDone = 0;
            foreach (var d in done) if (d) nDone++;
            double pct = (double)nDone / done.Length;
            ProgText.Text = ((int)Math.Round(pct * 100)) + "%";
            DrawProgress(pct);

            TipText.Text = StepTips[Math.Min(cur, StepTips.Length - 1)];

            StepsPanel.Children.Clear();
            for (int i = 0; i < StepNames.Length; i++)
            {
                bool isDone = i < done.Length && done[i];
                bool isCur = i == cur;
                var row = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(8, 6, 8, 6),
                    Margin = new Thickness(0, 0, 0, 3),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Background = isCur ? new SolidColorBrush(Color.FromRgb(0x2E, 0x8F, 0xF0)) : new SolidColorBrush(Color.FromRgb(0x13, 0x23, 0x3A)),
                    Tag = i
                };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new TextBlock
                {
                    Text = isDone ? "\u2713" : (i + 1).ToString(),
                    Width = 22,
                    FontWeight = FontWeights.Bold,
                    Foreground = isDone ? new SolidColorBrush(Color.FromRgb(0x5D, 0xE0, 0x8A)) : (isCur ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x5F, 0x7B, 0x9E)))
                });
                sp.Children.Add(new TextBlock
                {
                    Text = StepNames[i],
                    FontWeight = isCur ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = isCur ? Brushes.White : (isDone ? new SolidColorBrush(Color.FromRgb(0xE3, 0xEE, 0xFA)) : new SolidColorBrush(Color.FromRgb(0x5F, 0x7B, 0x9E)))
                });
                row.Child = sp;
                row.MouseLeftButtonUp += StepRow_Click;
                StepsPanel.Children.Add(row);
            }
        }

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

        void StepRow_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var b = sender as Border;
            if (b == null) return;
            RunStep((int)b.Tag);
        }

        void RunStep(int i)
        {
            switch (i)
            {
                case 0: OpenDicom_Click(null, null); break;
                case 1: if (vol != null) SelectTool(Tool.Arch); break;
                case 2: if (vol != null) SelectTool(Tool.Nerve); break;
                case 3: if (vol != null) SelectTool(Tool.Implant); break;
                case 4: if (vol != null) ImportScan_Click(null, null); break;
                case 5: if (vol != null) GenGuide_Click(null, null); break;
                case 6: if (guideMesh != null) ExportGuide_Click(null, null); break;
            }
            wizSig = "";
            UpdateWizard();
        }

        void Wizard_Open(object sender, RoutedEventArgs e)
        {
            RightTabs.SelectedIndex = 0;
            RunStep(WizardCurrent(WizardDone()));
        }

        void SelectTool(Tool t)
        {
            switch (t)
            {
                case Tool.Nav: ToolNav.IsChecked = true; break;
                case Tool.Implant: ToolImplant.IsChecked = true; break;
                case Tool.Nerve: ToolNerve.IsChecked = true; break;
                case Tool.Arch: ToolArch.IsChecked = true; break;
                case Tool.Ruler: ToolRuler.IsChecked = true; break;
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
