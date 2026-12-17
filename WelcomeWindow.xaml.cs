using System.Windows;

namespace ImplantPlan
{
    public partial class WelcomeWindow : Window
    {
        public int ImportIndex { get; private set; }
        public int KindIndex { get; private set; }
        public bool DontShowAgain { get; private set; }

        public WelcomeWindow(int kind)
        {
            InitializeComponent();
            KindCombo.SelectedIndex = kind;
        }

        void Ok_Click(object sender, RoutedEventArgs e)
        {
            ImportIndex = ImportCombo.SelectedIndex;
            KindIndex = KindCombo.SelectedIndex;
            DontShowAgain = DontShow.IsChecked == true;
            DialogResult = true;
        }
    }
}
