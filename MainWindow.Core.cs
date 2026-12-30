using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ImplantPlan
{
    /// <summary>Selector de módulos (Implantes, Ortodoncia, IBT...) y panel de registro de errores.</summary>
    public partial class MainWindow
    {
        ModuleInfo currentModule = Modules.All[0];
        readonly Dictionary<string, RadioButton> moduleButtons = new Dictionary<string, RadioButton>();
        readonly List<MenuItem> moduleMenuItems = new List<MenuItem>();
        bool settingModule;
        ErrorLogPanel errorPanel;

        void InitCore()
        {
            foreach (var m in Modules.All)
            {
                var rb = new RadioButton
                {
                    Content = m.Name, GroupName = "modulo", Tag = m.Id,
                    Style = (Style)FindResource("ModuleTab"),
                    ToolTip = m.Available ? m.Summary : m.Summary + " (próximamente)"
                };
                rb.Checked += (s, e) => { if (!settingModule) SetModule((string)((RadioButton)s).Tag); };
                moduleButtons[m.Id] = rb;
                ModuleBar.Children.Add(rb);

                var mi = new MenuItem { Header = m.Name + (m.Available ? "" : "  (próximamente)"), Tag = m.Id };
                mi.Click += ModuleMenu_Click;
                moduleMenuItems.Add(mi);
                MenuModulo.Items.Insert(moduleMenuItems.Count - 1, mi);
            }

            errorPanel = new ErrorLogPanel { OnClose = () => SetErrorPanelVisible(false) };
            ErrorLogHost.Child = errorPanel;
            ErrorLog.Added += e => Dispatcher.BeginInvoke(new Action(() =>
            {
                UpdateErrorBadge();
                SetStatus("Se produjo un error: " + e.Message + " (ver el registro de errores)");
            }));
            ErrorLog.Cleared += () => Dispatcher.BeginInvoke(new Action(UpdateErrorBadge));
            UpdateErrorBadge();

            InitPlanning();
            InitGuides2();
            ApplyModule(currentModule);
        }

        // =====================================================================
        //  Módulos
        // =====================================================================
        void ModuleMenu_Click(object sender, RoutedEventArgs e)
        {
            var mi = sender as MenuItem;
            if (mi != null && mi.Tag is string) SetModule((string)mi.Tag);
        }

        void SetModule(string id)
        {
            var m = Modules.Get(id);
            ApplyModule(m);
            SetStatus(m.Available ? "Módulo: " + m.Name : "Módulo " + m.Name + ": próximamente.");
        }

        void ApplyModule(ModuleInfo m)
        {
            currentModule = m;
            settingModule = true;
            try
            {
                RadioButton rb;
                if (moduleButtons.TryGetValue(m.Id, out rb) && rb.IsChecked != true) rb.IsChecked = true;
            }
            finally { settingModule = false; }
            foreach (var mi in moduleMenuItems) mi.IsChecked = (string)mi.Tag == m.Id;

            // los comandos que vienen después del separador del menú Módulo son de Implantes
            int sep = MenuModulo.Items.IndexOf(MenuModuloSep);
            for (int i = sep + 1; i < MenuModulo.Items.Count; i++)
            {
                var it = MenuModulo.Items[i] as MenuItem;
                if (it != null) it.IsEnabled = m.Id == Modules.Implantes;
            }
            ApplyModuleChrome();
        }

        /// <summary>Muestra u oculta barras, pestañas y menús según el módulo activo y el modo (básico / avanzado).</summary>
        void ApplyModuleChrome()
        {
            if (currentModule == null || ModeCombo == null || ToolbarRow == null || WizardRow == null || ComingSoonHost == null ||
                MenuImplantes == null || MenuDientes == null || TabAsistente == null || TabOpciones == null || RightTabs == null) return;
            bool impl = currentModule.Id == Modules.Implantes;
            ToolbarRow.Visibility = impl && ModeCombo.SelectedIndex != 1 ? Visibility.Visible : Visibility.Collapsed;
            WizardRow.Visibility = impl ? Visibility.Visible : Visibility.Collapsed;
            MenuImplantes.Visibility = impl ? Visibility.Visible : Visibility.Collapsed;
            MenuDientes.Visibility = impl ? Visibility.Visible : Visibility.Collapsed;
            TabAsistente.Visibility = impl ? Visibility.Visible : Visibility.Collapsed;
            TabOpciones.Visibility = impl ? Visibility.Visible : Visibility.Collapsed;
            if (!impl && (RightTabs.SelectedItem == TabAsistente || RightTabs.SelectedItem == TabOpciones)) RightTabs.SelectedItem = TabProyecto;
            ComingSoonHost.Visibility = impl ? Visibility.Collapsed : Visibility.Visible;
            if (!impl)
            {
                if (currentModule.Available) BuildToolsPage(currentModule);
                else BuildComingSoon(currentModule);
            }
        }

        /// <summary>Página de un módulo ya disponible que no usa las vistas de implantes (hoy: Herramientas).</summary>
        void BuildToolsPage(ModuleInfo m)
        {
            ComingSoonHost.Children.Clear();
            var accent = TryFindResource("Accent") as Brush ?? Brushes.DodgerBlue;
            var dim = new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3));
            var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 600, Margin = new Thickness(24) };
            panel.Children.Add(new TextBlock { Text = m.Name, FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            panel.Children.Add(new TextBlock { Text = m.Summary, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 14) });
            bool splintPage = m.Id == Modules.Ferulas, orthoPage = m.Id == Modules.Ortodoncia;
            var open = new Button { Content = splintPage ? "Diseñar férula..." : orthoPage ? "Abrir el análisis ortodóncico..." : m.Id == Modules.Ibt ? "Abrir cementado indirecto..." : m.Id == Modules.Protesis ? "Diseñar prótesis..." : m.Id == Modules.Coronas ? "Diseñar coronas y puentes..." : "Editar malla...", Padding = new Thickness(18, 6, 18, 6), HorizontalAlignment = HorizontalAlignment.Left, FontSize = 14 };
            var st = TryFindResource("AccentBtn") as Style;
            if (st != null) open.Style = st;
            open.Click += (s, e) => { if (m.Id == Modules.Ferulas) OpenSplintWindow(); else if (m.Id == Modules.Ortodoncia) OpenOrtho(); else if (m.Id == Modules.Ibt) Ibt_Click(s, e); else if (m.Id == Modules.Protesis) Denture_Click(s, e); else if (m.Id == Modules.Coronas) Cad_Click(s, e); else OpenMeshEditor(null); };
            panel.Children.Add(open);
            panel.Children.Add(new TextBlock { Text = "Incluye", FontWeight = FontWeights.SemiBold, Foreground = accent, Margin = new Thickness(0, 16, 0, 4) });
            if (m.Planned != null)
                foreach (var item in m.Planned)
                    panel.Children.Add(new TextBlock { Text = "•  " + item, TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(0, 1, 0, 1) });
            if (m.Coming != null && m.Coming.Length > 0)
            {
                panel.Children.Add(new TextBlock { Text = "Todavía no disponible", FontWeight = FontWeights.SemiBold, Foreground = accent, Margin = new Thickness(0, 14, 0, 4) });
                foreach (var item in m.Coming)
                    panel.Children.Add(new TextBlock { Text = "•  " + item, TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(0, 1, 0, 1) });
            }
            panel.Children.Add(new TextBlock
            {
                Text = m.Id == Modules.Ibt ? "Se abre en una ventana aparte y usa las arcadas ya segmentadas en Ortodoncia."
                    : m.Id == Modules.Protesis || m.Id == Modules.Coronas ? "Se abre en una ventana aparte; el trabajo se guarda dentro del .bsproj."
                    : orthoPage
                    ? "El análisis se abre en una ventana aparte: cargá las dos arcadas (en oclusión), segmentá y numerá los dientes y calculá. El caso se guarda dentro del .bsproj."
                    : splintPage
                    ? "El diseñador se abre en una ventana aparte. Abrí la arcada (STL), dibujá el límite, elegí la dirección de inserción y generá la férula; después exportá el STL o agregala al proyecto (se guarda en el .bsproj)."
                    : "La ventana de edición se abre aparte. Elegí el escaneo o un modelo del proyecto (o abrí un archivo) y, al terminar, exportá el STL o agregalo al proyecto: se ve en el módulo Implantes y se guarda en el .bsproj.",
                TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(0, 14, 0, 10)
            });
            var back = new Button { Content = "Volver a Implantes", Padding = new Thickness(14, 4, 14, 4), HorizontalAlignment = HorizontalAlignment.Left };
            back.Click += (s, e) => SetModule(Modules.Implantes);
            panel.Children.Add(back);
            ComingSoonHost.Children.Add(panel);
        }

        void BuildComingSoon(ModuleInfo m)
        {
            ComingSoonHost.Children.Clear();
            var accent = TryFindResource("Accent") as Brush ?? Brushes.DodgerBlue;
            var dim = new SolidColorBrush(Color.FromRgb(0x9F, 0xB6, 0xD3));
            var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 560, Margin = new Thickness(24) };
            panel.Children.Add(new TextBlock { Text = m.Name, FontSize = 30, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
            panel.Children.Add(new Border
            {
                Background = accent, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 3, 10, 3),
                HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 12),
                Child = new TextBlock { Text = "PRÓXIMAMENTE", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White }
            });
            panel.Children.Add(new TextBlock { Text = m.Summary, FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
            if (m.Planned != null && m.Planned.Length > 0)
            {
                panel.Children.Add(new TextBlock { Text = "Qué va a incluir", FontWeight = FontWeights.SemiBold, Foreground = accent, Margin = new Thickness(0, 4, 0, 4) });
                foreach (var item in m.Planned)
                    panel.Children.Add(new TextBlock { Text = "•  " + item, TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(0, 1, 0, 1) });
            }
            panel.Children.Add(new TextBlock
            {
                Text = "Mientras tanto podés seguir con el módulo de Implantes y guardar tu trabajo en un proyecto (.bsproj).",
                TextWrapping = TextWrapping.Wrap, Foreground = dim, Margin = new Thickness(0, 14, 0, 10)
            });
            var back = new Button { Content = "Volver a Implantes", Padding = new Thickness(14, 4, 14, 4), HorizontalAlignment = HorizontalAlignment.Left };
            back.Click += (s, e) => SetModule(Modules.Implantes);
            panel.Children.Add(back);
            ComingSoonHost.Children.Add(panel);
        }

        // =====================================================================
        //  Registro de errores
        // =====================================================================
        void UpdateErrorBadge()
        {
            int n = ErrorLog.Count;
            ErrorBadge.Text = n > 0 ? "⚠ " + n + (n == 1 ? " error" : " errores") + " — ver registro" : "";
            ErrorBadge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void SetErrorPanelVisible(bool visible)
        {
            ErrorLogHost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible && errorPanel != null) errorPanel.Reload();
        }

        void ErrorBadge_Click(object sender, MouseButtonEventArgs e) { SetErrorPanelVisible(true); }

        void ShowErrorLog_Click(object sender, RoutedEventArgs e)
        {
            SetErrorPanelVisible(ErrorLogHost.Visibility != Visibility.Visible);
        }
    }
}
