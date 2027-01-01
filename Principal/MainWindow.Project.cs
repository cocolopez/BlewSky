using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        sealed class ProjModel
        {
            public ProjectMesh Info;
            public TriMesh Mesh;
            public GeometryModel3D Model;
            public bool Visible = true;
        }

        readonly List<ProjModel> projModels = new List<ProjModel>();
        ProjectContent projContent;
        ImageViewerWindow imageViewer;

        static Color ProjColor(MeshKind k)
        {
            switch (k)
            {
                case MeshKind.Guia: return Color.FromRgb(90, 200, 250);
                case MeshKind.Corona: return Color.FromRgb(245, 240, 225);
                case MeshKind.Escaneo: return Color.FromRgb(240, 200, 170);
                default: return Color.FromRgb(180, 200, 230);
            }
        }

        void SetScanFromMesh(TriMesh m, string path)
        {
            scanOrig = m; scanPath = path; segData = null;
            scanWorld = null; scanModel = null; scanAligned = false; landmarks.Clear();
            scanXf = null; scanIndex = null; scanDisplay = null; scanErrModel = null; retModel = null;
            LandmarkToggle.IsChecked = false;
            ScanStatus.Text = "Escaneo cargado desde el proyecto (" + (m.T.Count / 3) + " triángulos), todavía sin alinear. Seguí con los pasos 1 y 2.";
        }

        /// <summary>«Abrir carpeta»: explora toda la raíz del proyecto y carga todo lo utilizable.</summary>
        async Task OpenProjectAsync(string root)
        {
            ProjectContent pc;
            try
            {
                IsEnabled = false;
                SetStatus("Explorando el proyecto...");
                pc = await Task.Run(() => ProjectScanner.Scan(root, s => Dispatcher.BeginInvoke(new Action(() => SetStatus(s)))));
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Explorar carpeta del proyecto");
                MessageBox.Show(this, ex.Message, "No se pudo explorar la carpeta", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            finally { IsEnabled = true; }

            bool nothingElse = pc.Meshes.Count == 0 && pc.Images.Count == 0 && pc.Plans.Count == 0;
            if (!pc.HasVolume && nothingElse)
            {
                // carpeta sin nada reconocible: que el cargador DICOM muestre su mensaje habitual
                await LoadDicomAsync(root);
                return;
            }

            projModels.Clear();
            projContent = pc;
            string volMsg = "sin volumen CBCT";
            if (pc.HasVolume)
            {
                await LoadDicomAsync(root);
                if (vol != null && volumeFolder == root) volMsg = "CBCT cargado (" + pc.VolumeFrames + " cortes)";
                else volMsg = "no se pudo cargar el CBCT";
            }

            // modelos 3D
            int okMesh = 0, badMesh = 0; bool scanSet = false;
            if (pc.Meshes.Count > 0)
            {
                try
                {
                    IsEnabled = false;
                    int i = 0;
                    foreach (var pm in pc.Meshes)
                    {
                        SetStatus("Leyendo modelos 3D " + (++i) + "/" + pc.Meshes.Count + ": " + pm.Name);
                        TriMesh mesh = null;
                        try { var path = pm.Path; mesh = await Task.Run(() => ScanReader.Read(path)); }
                        catch (Exception exm) { ErrorLog.Add(exm, "Leer modelo 3D: " + pm.Name); badMesh++; continue; }
                        if (mesh == null || mesh.T.Count == 0) { badMesh++; continue; }
                        okMesh++;
                        bool asScan = !scanSet && (pm.Kind == MeshKind.Escaneo ||
                                      (pc.Meshes.Count == 1 && pm.Kind == MeshKind.Otro));
                        if (asScan) { SetScanFromMesh(mesh, pm.Path); scanSet = true; continue; }
                        var disp = await Task.Run(() => ForDisplay(mesh));
                        AddProjModel(pm, disp);
                    }
                }
                finally { IsEnabled = true; }
            }

            ProjRootText.Text = root;
            ProjSummaryText.Text = volMsg + " · " + pc.Images.Count + " imagen(es) 2D · " + okMesh + " modelo(s) 3D" +
                (badMesh > 0 ? " (" + badMesh + " no se pudieron leer)" : "") + " · " + pc.Plans.Count + " plan(es)";
            BuildProjectPanels();
            Rebuild3D();
            RightPanel.Visibility = Visibility.Visible;
            RightTabs.SelectedItem = TabProyecto;
            SetStatus("Proyecto cargado: " + ProjSummaryText.Text);

            if (pc.Images.Count > 0)
                OpenProjectImage(pc.Images.FirstOrDefault(x => x.Kind == ImageKind.Panoramica) ?? pc.Images[0]);
        }

        void AddProjModel(ProjectMesh pm, TriMesh disp)
        {
            // si el modelo está lejos del volumen (otro sistema de coordenadas), traerlo al centro para poder verlo
            if (vol != null && disp.V.Count > 0)
            {
                var mn = new System.Numerics.Vector3(float.MaxValue); var mx = new System.Numerics.Vector3(float.MinValue);
                foreach (var v in disp.V) { mn = System.Numerics.Vector3.Min(mn, v); mx = System.Numerics.Vector3.Max(mx, v); }
                var c = (mn + mx) * 0.5f;
                bool inside = c.X >= -10 && c.X <= vol.ExtX + 10 && c.Y >= -10 && c.Y <= vol.ExtY + 10 && c.Z >= -10 && c.Z <= vol.ZTop + 10;
                if (!inside)
                {
                    var t = new System.Numerics.Vector3((float)(vol.ExtX / 2), (float)(vol.ExtY / 2), (float)(vol.ZTop / 2)) - c;
                    var moved = new TriMesh();
                    foreach (var v in disp.V) moved.V.Add(v + t);
                    moved.T.AddRange(disp.T);
                    disp = moved;
                }
            }
            projModels.Add(new ProjModel { Info = pm, Mesh = disp, Model = MakeModel(ToGeometry(disp), ProjColor(pm.Kind)) });
        }

        void AddProjectModels()
        {
            foreach (var pmod in projModels)
                if (pmod.Visible) View3D.Children.Add(new ModelVisual3D { Content = pmod.Model });
        }

        void BuildProjectPanels()
        {
            ProjImagesPanel.Children.Clear();
            ProjMeshPanel.Children.Clear();
            ProjPlansPanel.Children.Clear();
            var pc = projContent;
            if (pc == null) return;

            if (pc.Images.Count == 0) ProjImagesPanel.Children.Add(Note("No se encontraron imágenes 2D."));
            foreach (var im in pc.Images)
            {
                var b = new Button { Content = im.KindText + " — " + im.Name, Margin = new Thickness(0, 1, 0, 1), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 3, 6, 3), Tag = im };
                b.Click += (s, e) => OpenProjectImage((ProjectImage)((Button)s).Tag);
                ProjImagesPanel.Children.Add(b);
            }

            if (scanOrig != null && !string.IsNullOrEmpty(scanPath) && pc.Meshes.Any(m => m.Path == scanPath))
                ProjMeshPanel.Children.Add(Note("Escaneo para alinear: " + Path.GetFileName(scanPath)));
            if (projModels.Count == 0 && ProjMeshPanel.Children.Count == 0) ProjMeshPanel.Children.Add(Note("No se encontraron modelos 3D."));
            foreach (var pmod in projModels)
            {
                var row = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
                var cb = new CheckBox { Content = pmod.Info.Name + "  (" + pmod.Info.KindText + ")", IsChecked = pmod.Visible, Foreground = Brushes.White, Tag = pmod };
                cb.Click += (s, e) => { var pm2 = (ProjModel)((CheckBox)s).Tag; pm2.Visible = ((CheckBox)s).IsChecked == true; Rebuild3D(); };
                var ub = new Button { Content = "Usar como escaneo (alinear)", Margin = new Thickness(18, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 2, 6, 2), Tag = pmod };
                ub.Click += UseAsScan_Click;
                var eb = new Button { Content = "Editar malla...", Margin = new Thickness(18, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = ub.Padding, Tag = pmod };
                eb.Click += (s, e) => OpenMeshEditor((ProjModel)((Button)s).Tag);
                row.Children.Add(cb); row.Children.Add(ub); row.Children.Add(eb);
                ProjMeshPanel.Children.Add(row);
            }

            if (pc.Plans.Count == 0) ProjPlansPanel.Children.Add(Note("No se encontraron planes (.iplan) ni proyectos (.bsproj)."));
            foreach (var pl in pc.Plans)
            {
                var b = new Button { Content = Path.GetFileName(pl), ToolTip = pl, Margin = new Thickness(0, 1, 0, 1), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 3, 6, 3), Tag = pl };
                b.Click += async (s, e) =>
                {
                    string f = (string)((Button)s).Tag;
                    if (f.EndsWith(BsProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) await OpenBsProjFile(f);
                    else await OpenPlanFile(f);
                };
                ProjPlansPanel.Children.Add(b);
            }
        }

        static TextBlock Note(string t) { return new TextBlock { Text = t, Foreground = new SolidColorBrush(Color.FromRgb(140, 160, 185)), TextWrapping = TextWrapping.Wrap }; }

        void UseAsScan_Click(object sender, RoutedEventArgs e)
        {
            var pmod = (sender as FrameworkElement)?.Tag as ProjModel;
            if (pmod == null) return;
            // se vuelve a leer el original (el de pantalla puede estar reducido o desplazado)
            try
            {
                var m = string.IsNullOrEmpty(pmod.Info.Path) ? pmod.Mesh : ScanReader.Read(pmod.Info.Path);
                projModels.Remove(pmod);
                SetScanFromMesh(m, pmod.Info.Path);
                BuildProjectPanels();
                Rebuild3D();
                RightTabs.SelectedIndex = 0;
                SetStatus("Escaneo cargado: " + pmod.Info.Name + ". Seguí con los pasos de alineación.");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Leer modelo 3D"); MessageBox.Show(this, ex.Message, "No se pudo leer el modelo", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        void OpenProjectImage(ProjectImage im)
        {
            if (imageViewer == null)
            {
                imageViewer = new ImageViewerWindow(projContent != null ? projContent.Images : new List<ProjectImage> { im }, im) { Owner = this };
                imageViewer.Closed += (s, e) => imageViewer = null;
                imageViewer.Show();
            }
            else { imageViewer.Select(im); imageViewer.Activate(); }
        }
    }
}
