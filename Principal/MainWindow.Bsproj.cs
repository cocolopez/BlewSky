using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace ImplantPlan
{
    /// <summary>Guardar y abrir el proyecto completo (.bsproj): módulo, referencia al DICOM, plan y mallas.</summary>
    public partial class MainWindow
    {
        string ProjectFileName()
        {
            string n = patient != null && !string.IsNullOrWhiteSpace(patient.Name) ? patient.Name.Trim() : "proyecto";
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n + BsProjectFile.Extension;
        }

        void ClearScanState()
        {
            scanOrig = null; scanPath = null; scanWorld = null; scanModel = null; scanAligned = false; segData = null; landmarks.Clear();
            scanXf = null; scanIndex = null; scanDisplay = null; scanErrModel = null; retModel = null;
            LandmarkToggle.IsChecked = false;
            ScanStatus.Text = "Sin escaneo. Con un escaneo alineado, la guía se diseña sobre él.";
        }

        BsProject BuildBsProject(out Dictionary<string, TriMesh> meshes)
        {
            meshes = new Dictionary<string, TriMesh>();
            var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            var p = new BsProject { AppVersion = ver.Major + "." + ver.Minor + "." + ver.Build, Module = currentModule.Id };
            if (vol != null)
                p.Volume = new BsVolumeRef
                {
                    Folder = volumeFolder == "DEMO" ? "" : volumeFolder, IsDemo = volumeFolder == "DEMO",
                    Width = vol.W, Height = vol.H, Depth = vol.D, VoxelX = vol.Sx, VoxelY = vol.Sy, VoxelZ = vol.Sz
                };
            p.Plan = JsonSerializer.SerializeToNode(BuildPlan());
            if (dentureWin != null) dentureWork = dentureWin.Capture() ?? dentureWork;
            p.Denture = dentureWork == null ? null : dentureWork.DeepClone();
            if (cadWin != null) cadWork = cadWin.Capture() ?? cadWork;
            p.Cad = cadWork == null ? null : cadWork.DeepClone();
            if (craneoWin != null) craneoWork = craneoWin.Capture();
            p.Craneo = craneoWork == null ? null : craneoWork.DeepClone();

            if (scanOrig != null)
            {
                var e = new BsMesh { Id = "scan", Role = "scan", Name = string.IsNullOrEmpty(scanPath) ? "Escaneo" : Path.GetFileName(scanPath), SourcePath = scanPath ?? "" };
                if (scanAligned && scanXf != null)
                {
                    e.Rotation = new double[9];
                    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) e.Rotation[i * 3 + j] = scanXf.R[i, j];
                    e.Translation = (double[])scanXf.T.Clone();
                }
                p.Meshes.Add(e); meshes[e.Id] = scanOrig;
            }
            if (!GuiaDesactualizada() && guideMesh != null)
            {
                p.Meshes.Add(new BsMesh { Id = "guide", Role = "guide", Name = "Guía quirúrgica" });
                meshes["guide"] = guideMesh;
            }
            if (segData != null && scanOrig != null && segData.VertexLabels != null && segData.VertexLabels.Length == scanOrig.V.Count)
                p.Segmentations.Add(BsSegmentation.From(segData, scanOrig));
            if (orthoCase != null && !orthoCase.IsEmpty)
            {
                if (orthoCase.Setup != null) p.Setup = System.Text.Json.JsonSerializer.SerializeToNode(orthoCase.Setup);
                foreach (var up in new[] { true, false })
                {
                    var m = up ? orthoCase.UpperMesh : orthoCase.LowerMesh; var sg = up ? orthoCase.UpperSeg : orthoCase.LowerSeg;
                    if (m == null) continue;
                    string id = up ? "ortho-upper" : "ortho-lower";
                    p.Meshes.Add(new BsMesh { Id = id, Role = "ortho", Name = up ? orthoCase.UpperName : orthoCase.LowerName, Visible = false });
                    meshes[id] = m;
                    if (sg != null && sg.VertexLabels != null && sg.VertexLabels.Length == m.V.Count) { sg.MeshId = id; p.Segmentations.Add(BsSegmentation.From(sg, m)); }
                }
            }
            int n = 0;
            foreach (var pm in projModels)
            {
                string id = "model-" + (++n);
                p.Meshes.Add(new BsMesh { Id = id, Role = "model", Name = pm.Info.Name, Kind = pm.Info.Kind.ToString(), SourcePath = pm.Info.Path, Visible = pm.Visible });
                meshes[id] = pm.Mesh;
            }
            return p;
        }

        async void SaveBsProj_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog { Filter = "Proyecto Blewsky (*.bsproj)|*.bsproj", FileName = ProjectFileName() };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                Dictionary<string, TriMesh> meshes;
                var proj = BuildBsProject(out meshes);
                string path = dlg.FileName;
                SetStatus("Guardando el proyecto...");
                IsEnabled = false;
                await Task.Run(() => BsProjectFile.Save(path, proj, meshes));
                RegistrarCaso(path);
                SetStatus("Proyecto guardado: " + path + " (" + proj.Meshes.Count + " malla(s); el DICOM no se copia, solo se guarda su ubicación).");
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Guardar proyecto");
                MessageBox.Show(this, ex.Message, "No se pudo guardar el proyecto", MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus("El proyecto no se guardó.");
            }
            finally { IsEnabled = true; }
        }

        async void OpenBsProj_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Proyecto Blewsky (*.bsproj)|*.bsproj" };
            if (dlg.ShowDialog(this) != true || !ConfirmarReemplazo()) return;
            await OpenBsProjFile(dlg.FileName);
            RegistrarCaso(dlg.FileName);
        }

        async Task OpenBsProjFile(string path)
        {
            BsLoadResult lr;
            try
            {
                SetStatus("Leyendo el proyecto...");
                IsEnabled = false;
                CerrarTrabajos();     // los del proyecto que se abre se cargan más abajo
                lr = await Task.Run(() => BsProjectFile.Load(path));
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Abrir proyecto");
                MessageBox.Show(this, ex.Message, "No se pudo abrir el proyecto", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            finally { IsEnabled = true; }

            try
            {
                var proj = lr.Project;
                var plan = proj.Plan != null ? proj.Plan.Deserialize<PlanDto>() : null;
                if (plan == null) plan = new PlanDto();
                var vr = proj.Volume;
                if (vr != null && vr.IsDemo) plan.VolumeFolder = "DEMO";
                else if (vr != null && !string.IsNullOrEmpty(vr.Folder)) plan.VolumeFolder = vr.Folder;

                // si la carpeta DICOM cambió de lugar, ofrecer elegirla
                if (!string.IsNullOrEmpty(plan.VolumeFolder) && plan.VolumeFolder != "DEMO" && !Directory.Exists(plan.VolumeFolder) &&
                    (vol == null || volumeFolder != plan.VolumeFolder))
                {
                    var ask = MessageBox.Show(this, "No se encontró la carpeta del DICOM de este proyecto:\n" + plan.VolumeFolder + "\n\n¿Querés elegir dónde está ahora?",
                        "Abrir proyecto", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (ask == MessageBoxResult.Yes)
                    {
                        var fd = new OpenFolderDialog { Title = "Carpeta con los cortes DICOM de este proyecto" };
                        if (fd.ShowDialog(this) == true) plan.VolumeFolder = fd.FolderName;
                    }
                }

                // volumen primero, y el tamaño de vóxel tal como estaba calibrado al guardar
                if (plan.VolumeFolder == "DEMO") { if (vol == null || volumeFolder != "DEMO") await LoadDemoAsync(); }
                else if (!string.IsNullOrEmpty(plan.VolumeFolder) && Directory.Exists(plan.VolumeFolder) && (vol == null || volumeFolder != plan.VolumeFolder))
                    await LoadDicomAsync(plan.VolumeFolder);
                if (vol != null && vr != null && vr.VoxelX > 0 && vr.VoxelY > 0 && vr.VoxelZ > 0 && vr.Width == vol.W && vr.Height == vol.H && vr.Depth == vol.D &&
                    (Math.Abs(vol.Sx - vr.VoxelX) > 1e-6 || Math.Abs(vol.Sy - vr.VoxelY) > 1e-6 || Math.Abs(vol.Sz - vr.VoxelZ) > 1e-6))
                {
                    vol.Sx = vr.VoxelX; vol.Sy = vr.VoxelY; vol.Sz = vr.VoxelZ;
                    SetVolume(vol);
                }

                // escaneo guardado dentro del proyecto
                var scanEntry = proj.Meshes.FirstOrDefault(m => m.Role == "scan");
                TriMesh scanMesh = null;
                if (scanEntry != null) lr.Meshes.TryGetValue(scanEntry.Id, out scanMesh);
                ClearScanState();
                bool scanInPlan = scanMesh != null && plan.ScanR != null && plan.ScanR.Length == 9 && plan.ScanT != null && plan.ScanT.Length == 3;
                if (scanInPlan && string.IsNullOrEmpty(plan.ScanPath)) plan.ScanPath = string.IsNullOrEmpty(scanEntry.SourcePath) ? scanEntry.Name : scanEntry.SourcePath;
                if (!scanInPlan) { plan.ScanPath = null; plan.ScanR = null; plan.ScanT = null; }

                projModels.Clear();
                if (!await ApplyPlan(plan, path, scanInPlan ? scanMesh : null)) return;

                if (scanMesh != null && !scanInPlan) SetScanFromMesh(scanMesh, scanEntry.SourcePath);
                segData = null;
                if (scanOrig != null && proj.Segmentations != null)
                    foreach (var sg in proj.Segmentations.Where(x => x.MeshId == "scan"))
                    {
                        try { segData = sg.ToData(scanOrig); }
                        catch (Exception exs) { ErrorLog.Add(exs, "Abrir proyecto: segmentación"); lr.Warnings.Add("No se pudo restaurar la segmentación de dientes: " + exs.Message); }
                    }

                var ge = proj.Meshes.FirstOrDefault(m => m.Role == "guide");
                TriMesh gm = null;
                if (ge != null && lr.Meshes.TryGetValue(ge.Id, out gm))
                {
                    guideMesh = gm;
                    guideModel = MakeModel(ToGeometry(gm), Color.FromArgb(255, 90, 200, 230));
                }
                if (dentureWin != null) dentureWin.Close();
                dentureWork = proj.Denture == null ? null : proj.Denture.DeepClone();
                if (cadWin != null) cadWin.Close();
                cadWork = proj.Cad == null ? null : proj.Cad.DeepClone();
                if (craneoWin != null) craneoWin.Close();
                craneoWork = proj.Craneo == null ? null : proj.Craneo.DeepClone();
                orthoCase = new OrthoCase();
                foreach (var oe in proj.Meshes.Where(m => m.Role == "ortho"))
                {
                    TriMesh om; if (!lr.Meshes.TryGetValue(oe.Id, out om)) continue;
                    bool upO = oe.Id == "ortho-upper";
                    if (upO) { orthoCase.UpperMesh = om; orthoCase.UpperName = oe.Name; } else { orthoCase.LowerMesh = om; orthoCase.LowerName = oe.Name; }
                    var sgo = proj.Segmentations == null ? null : proj.Segmentations.FirstOrDefault(x => x.MeshId == oe.Id);
                    if (sgo != null)
                    {
                        try { var data = sgo.ToData(om); if (upO) orthoCase.UpperSeg = data; else orthoCase.LowerSeg = data; }
                        catch (Exception exo) { ErrorLog.Add(exo, "Abrir proyecto: ortodoncia"); lr.Warnings.Add("No se pudo restaurar la segmentación de ortodoncia: " + exo.Message); }
                    }
                }
                if (proj.Setup != null)
                {
                    try { orthoCase.Setup = System.Text.Json.JsonSerializer.Deserialize<SetupData>(proj.Setup) ?? new SetupData(); }
                    catch (Exception exs2) { ErrorLog.Add(exs2, "Abrir proyecto: setup"); lr.Warnings.Add("No se pudo restaurar el setup de ortodoncia: " + exs2.Message); }
                }
                int models = 0;
                foreach (var me in proj.Meshes.Where(m => m.Role == "model"))
                {
                    TriMesh mm;
                    if (!lr.Meshes.TryGetValue(me.Id, out mm)) continue;
                    MeshKind kind;
                    if (!Enum.TryParse<MeshKind>(me.Kind, out kind)) kind = MeshKind.Otro;
                    AddProjModel(new ProjectMesh { Path = me.SourcePath ?? "", Name = me.Name, Kind = kind }, mm);
                    projModels[projModels.Count - 1].Visible = me.Visible;
                    models++;
                }

                projContent = new ProjectContent { Root = path };
                ProjRootText.Text = path;
                ProjSummaryText.Text = "Proyecto .bsproj · " + models + " modelo(s) 3D" + (scanMesh != null ? " · escaneo" : "") + (guideMesh != null ? " · guía" : "");
                BuildProjectPanels();

                var target = Modules.Get(proj.Module);
                string moduleMsg = "";
                if (!target.Available) { target = Modules.Get(Modules.Implantes); moduleMsg = " Era un proyecto de otro módulo que todavía no está disponible; se abrió en Implantes."; }
                else if (target.Id != Modules.Implantes) target = Modules.Get(Modules.Implantes);
                ApplyModule(target);

                Rebuild3D();
                FijarFirmaGuia();
                if (guideMesh != null) View3D.ZoomExtents();
                string warn = lr.Warnings.Count > 0 ? " Avisos: " + string.Join(" ", lr.Warnings) : "";
                SetStatus("Proyecto abierto: " + path + "." + moduleMsg + warn);
                if (lr.Warnings.Count > 0) foreach (var w in lr.Warnings) ErrorLog.AddMessage(w, "Abrir proyecto");
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Abrir proyecto");
                MessageBox.Show(this, ex.Message, "No se pudo abrir el proyecto", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally { IsEnabled = true; }
        }
    }
}
