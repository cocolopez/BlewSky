using System;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ImplantPlan
{
    /// <summary>Ventana (solo código) para cargar los datos del paciente y del profesional que salen en el informe.</summary>
    public sealed class PatientWindow : Window
    {
        readonly PatientInfo p;
        readonly TextBox name = new TextBox(), doc = new TextBox(), prof = new TextBox(), lic = new TextBox(), clinic = new TextBox(), logo = new TextBox(), notes = new TextBox();

        public PatientWindow(PatientInfo info)
        {
            p = info;
            Title = "Datos del paciente y profesional";
            Width = 460; Height = 520; WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var sp = new StackPanel { Margin = new Thickness(12) };
            Add(sp, "Paciente", name, p.Name);
            Add(sp, "Documento", doc, p.Document);
            Add(sp, "Profesional", prof, p.Professional);
            Add(sp, "Matrícula", lic, p.License);
            Add(sp, "Consultorio", clinic, p.Clinic);
            sp.Children.Add(new TextBlock { Text = "Logo propio para el informe (PNG/JPG, opcional; si queda vacío se usa el de Blewsky)", Margin = new Thickness(0, 6, 0, 0) });
            var lr = new DockPanel();
            var br = new Button { Content = "Elegir...", Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(6, 0, 0, 0) };
            br.Click += (s, e) =>
            {
                var d = new OpenFileDialog { Filter = "Imágenes (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
                if (d.ShowDialog(this) == true) logo.Text = d.FileName;
            };
            DockPanel.SetDock(br, Dock.Right);
            logo.Text = p.LogoPath ?? "";
            lr.Children.Add(br); lr.Children.Add(logo);
            sp.Children.Add(lr);
            sp.Children.Add(new TextBlock { Text = "Observaciones (salen en la última página)", Margin = new Thickness(0, 6, 0, 0) });
            notes.Text = p.Notes ?? ""; notes.AcceptsReturn = true; notes.TextWrapping = TextWrapping.Wrap;
            notes.Height = 110; notes.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sp.Children.Add(notes);
            var ok = new Button { Content = "Aceptar", Width = 90, IsDefault = true, Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
            ok.Click += (s, e) =>
            {
                p.Name = name.Text.Trim(); p.Document = doc.Text.Trim(); p.Professional = prof.Text.Trim();
                p.License = lic.Text.Trim(); p.Clinic = clinic.Text.Trim(); p.LogoPath = logo.Text.Trim(); p.Notes = notes.Text;
                DialogResult = true;
            };
            sp.Children.Add(ok);
            Content = sp;
        }

        static void Add(StackPanel sp, string label, TextBox tb, string value)
        {
            sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 6, 0, 0) });
            tb.Text = value ?? "";
            sp.Children.Add(tb);
        }
    }
}
