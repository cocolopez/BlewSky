using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;

namespace ImplantPlan
{
    /// <summary>Conexión entre el programa y la ventana "Editar malla".</summary>
    public partial class MainWindow
    {
        MeshEditWindow meshEditor;

        void EditMesh_Click(object sender, RoutedEventArgs e) { OpenMeshEditor(null); }

        /// <summary>Abre la ventana de edición (o la trae al frente). 'select' = modelo del proyecto que debe quedar elegido.</summary>
        void OpenMeshEditor(ProjModel select)
        {
            try
            {
                if (meshEditor != null)
                {
                    meshEditor.Activate();
                    return;
                }
                var src = new List<MeshEditSource>();
                int selIndex = 0;
                if (scanOrig != null)
                    src.Add(new MeshEditSource { Name = "Escaneo" + (string.IsNullOrEmpty(scanPath) ? "" : " (" + Path.GetFileName(scanPath) + ")"), Mesh = scanOrig });
                if (guideMesh != null)
                    src.Add(new MeshEditSource
                    {
                        Name = "Guía quirúrgica",
                        Mesh = guideMesh,
                        Replace = m => { guideMesh = m; guideModel = MakeModel(ToGeometry(m), Color.FromArgb(255, 90, 200, 230)); Rebuild3D(); SetStatus("Guía reemplazada por la versión editada."); }
                    });
                foreach (var pm in projModels)
                {
                    var pmod = pm;
                    if (ReferenceEquals(pm, select)) selIndex = src.Count;
                    src.Add(new MeshEditSource
                    {
                        Name = pm.Info.Name + " (" + pm.Info.KindText + ")",
                        Mesh = pm.Mesh,
                        Replace = m =>
                        {
                            pmod.Mesh = m;
                            pmod.Model = MakeModel(ToGeometry(m), ProjColor(pmod.Info.Kind));
                            BuildProjectPanels(); Rebuild3D();
                            SetStatus("Modelo reemplazado por la versión editada: " + pmod.Info.Name);
                        }
                    });
                }
                meshEditor = new MeshEditWindow(src, AddEditedModel, selIndex) { Owner = this };
                meshEditor.Closed += (s, a) => meshEditor = null;
                meshEditor.Show();
            }
            catch (Exception ex)
            {
                meshEditor = null;
                ErrorLog.Add(ex, "Abrir editor de mallas");
                MessageBox.Show(this, ex.Message, "No se pudo abrir el editor de mallas", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        void AddEditedModel(string name, TriMesh mesh)
        {
            if (projContent == null) projContent = new ProjectContent { Root = "(modelos agregados en esta sesión)" };
            AddProjModel(new ProjectMesh { Path = "", Name = name, Kind = MeshKind.Otro }, mesh);
            BuildProjectPanels();
            Rebuild3D();
            SetStatus("Modelo agregado al proyecto: " + name + ".");
        }
    }
}
