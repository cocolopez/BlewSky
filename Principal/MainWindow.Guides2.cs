using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ImplantPlan
{
    /// <summary>Etapa 2: tipos de guía (dento / muco / osteosoportada), guía apilable con niveles y pines, y plantilla de verificación de reducción.</summary>
    public partial class MainWindow
    {
        GuideParams guideParams;   // null = comportamiento de siempre

        void InitGuides2()
        {
            foreach (var t in new[] { GuideType.Dentosoportada, GuideType.Mucosoportada, GuideType.Osteosoportada })
            {
                var mi = new MenuItem { Header = t.ToString(), Tag = t.ToString() };
                mi.Click += GuideType_Click;
                MenuGuideType.Items.Add(mi);
            }
            UpdateGuideTypeChecks();
        }

        void UpdateGuideTypeChecks()
        {
            if (MenuGuideType == null) return;
            foreach (var o in MenuGuideType.Items)
            {
                var mi = o as MenuItem;
                if (mi != null) mi.IsChecked = guideParams != null && (string)mi.Tag == guideParams.Type.ToString();
            }
        }

        void GuideType_Click(object sender, RoutedEventArgs e)
        {
            var mi = sender as MenuItem;
            if (mi == null) return;
            var t = (GuideType)Enum.Parse(typeof(GuideType), (string)mi.Tag);
            guideParams = GuideParams.For(t);
            var inv = CultureInfo.InvariantCulture;
            ThrBox.Text = guideParams.Threshold.ToString("0", inv);
            ThickBox.Text = guideParams.Thickness.ToString("0.0#", inv);
            ClearBox.Text = guideParams.Offset.ToString("0.0#", inv);
            UpdateGuideTypeChecks();
            string note = "";
            if (t == GuideType.Osteosoportada && scanAligned) note = " (se apoya en el hueso del volumen, no en el escaneo)";
            if (t != GuideType.Osteosoportada && !scanAligned) note = " (sin escaneo alineado se toma la superficie del volumen con el umbral cargado)";
            SetStatus("Guía " + t.ToString().ToLower() + ": " + guideParams.Description + note + " Espesor, holgura y umbral quedaron cargados y se pueden cambiar.");
        }

        /// <summary>Parámetros que se pasan al generador de guías. null = como antes de la etapa 2.</summary>
        GuideParams CurrentGuideParams(double thr, double thick, double clear)
        {
            if (guideParams == null && !reduction.HasValue) return null;
            var gp = guideParams ?? new GuideParams { Coverage = 11, Offset = 0.3, UseScan = true };
            gp.Thickness = thick; gp.Threshold = thr;
            if (guideParams != null) gp.Offset = clear;
            gp.Reduction = reduction;
            return gp;
        }

        // =====================================================================
        //  Guía apilable
        // =====================================================================
        async void Stacked_Click(object sender, RoutedEventArgs e)
        {
            if (implants.Count == 0) { MessageBox.Show(this, "Colocá al menos un implante."); return; }
            double thick = Math.Max(1.5, Num(ThickBox, 3.0));
            var fields = new List<FormField>
            {
                new FormField { Label = "Diámetro del orificio de cada nivel (mm), separados por coma. Un nivel por número (1 a 5)", Text = SuggestedBores(thick),
                                Hint = "Sugerido a partir del kit de fresas activo (fresa + 0,1 mm de juego). Del nivel más fino al más ancho." },
                new FormField { Label = "Altura de cada nivel (mm)", Text = "6" },
                new FormField { Label = "Pared de las torres (mm)", Text = "1.6" },
                new FormField { Label = "Diámetro de los pines (mm)", Text = "1.8" },
                new FormField { Label = "Juego del encastre pin / orificio (mm)", Text = "0.15" },
                new FormField { Label = "Tamaño de vóxel (mm; menor = más detalle y más lento)", Text = "0.15" },
                new FormField { Label = "Unir la guía actual con la base (unión simple)", Text = guideMesh != null ? "1" : "0", IsCheck = true }
            };
            string[] v;
            if (FormDialog.Ask(this, "Guía apilable", "Se genera una base (collares y pines sobre cada manguito) y varios niveles que se encastran uno sobre otro con pines asimétricos (entran de una sola manera). Cada nivel guía una fresa.", fields, out v, "Generar") != 1) return;
            var bores = v[0].Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => FormDialog.Num(x, 0)).Where(x => x > 0).ToArray();
            if (bores.Length < 1 || bores.Length > 5) { MessageBox.Show(this, "Escribí entre 1 y 5 diámetros (por ejemplo 2.1, 3.0, 4.2).", "Guía apilable"); return; }
            var prm = new StackParams
            {
                LevelBoreDia = bores, LevelHeight = Math.Max(3, FormDialog.Num(v[1], 6)), TowerWall = Math.Max(1.0, FormDialog.Num(v[2], 1.6)),
                PinDia = Math.Max(1.0, FormDialog.Num(v[3], 1.8)), PinClearance = Math.Max(0.05, FormDialog.Num(v[4], 0.15)), VoxelMm = Math.Max(0.08, FormDialog.Num(v[5], 0.15))
            };
            var imps = implants.Select(im =>
            {
                var d = im.Dir;
                return new StackImplant { Head = V3(im.Head), Dir = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3((float)d.X, (float)d.Y, (float)d.Z)), SleeveInnerR = im.RIn, SleeveOuterR = im.ROut, SleeveTopAbove = thick + im.SleeveH + 2 };
            }).ToList();
            var baseGuide = v[6] == "1" ? guideMesh : null;
            try
            {
                IsEnabled = false;
                SetStatus("Generando guía apilable (puede tardar un poco)...");
                List<string> warns = null;
                var parts = await Task.Run(() => { List<string> w; var r = StackedGuide.Build(imps, prm, baseGuide, out w); warns = w; return r; });
                foreach (var p in parts) AddEditedModel(p.Name, p.Mesh);
                SetStatus("Guía apilable lista: " + parts.Count + " pieza(s) agregadas al proyecto (visibles en el 3D y guardadas en el .bsproj)." + (warns.Count > 0 ? " Avisos: " + string.Join(" ", warns) : ""));
                if (warns.Count > 0) MessageBox.Show(this, string.Join("\n", warns), "Guía apilable: avisos", MessageBoxButton.OK, MessageBoxImage.Warning);
                if (MessageBox.Show(this, "¿Exportar las piezas como archivos STL ahora?", "Guía apilable", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    ExportParts(parts);
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Guía apilable");
                SetStatus("No se pudo generar la guía apilable: " + ex.Message);
                MessageBox.Show(this, ex.Message, "Guía apilable", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { IsEnabled = true; }
        }

        void ExportParts(List<NamedMesh> parts)
        {
            var dlg = new OpenFolderDialog { Title = "Carpeta donde guardar los STL" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                foreach (var p in parts)
                {
                    string n = p.Name;
                    foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
                    MeshTools.WriteStl(Path.Combine(dlg.FolderName, n + ".stl"), p.Mesh, n);
                }
                SetStatus(parts.Count + " STL guardados en " + dlg.FolderName + ".");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Exportar piezas"); SetStatus("No se pudieron guardar los STL: " + ex.Message); }
        }

        string SuggestedBores(double thick)
        {
            try
            {
                var im = sel ?? implants.FirstOrDefault();
                if (im == null) return "2.1, 3.0, 4.2";
                var seq = DrillPlanner.Build(ActiveKit(), "#1", im.Dia, im.Len, thick + im.SleeveH + 2, planning.Bone);
                var d = seq.Steps.Select(s => Math.Round(s.Diameter + 0.1, 1)).ToList();
                if (d.Count == 0) return "2.1, 3.0, 4.2";
                var pick = d.Count <= 3 ? d : new List<double> { d[0], d[d.Count / 2], d[d.Count - 1] };
                return string.Join(", ", pick.Select(x => x.ToString("0.0#", CultureInfo.InvariantCulture)));
            }
            catch (Exception) { return "2.1, 3.0, 4.2"; }
        }

        // =====================================================================
        //  Plantilla de verificación de la reducción
        // =====================================================================
        void ReductionTemplate_Click(object sender, RoutedEventArgs e)
        {
            if (!reduction.HasValue) { MessageBox.Show(this, "Primero definí el plano de reducción (Implantes → Plano de reducción ósea).", "Plantilla de reducción"); return; }
            if (implants.Count == 0) { MessageBox.Show(this, "Colocá al menos un implante: la plantilla cubre la zona de los implantes.", "Plantilla de reducción"); return; }
            var fields = new List<FormField>
            {
                new FormField { Label = "Ancho de la placa (mm)", Text = "10" },
                new FormField { Label = "Grosor de la placa (mm)", Text = "2" }
            };
            string[] v;
            if (FormDialog.Ask(this, "Plantilla de verificación de la reducción", "Placa en forma de arco cuya cara inferior queda justo sobre el plano de reducción. Se apoya sobre el hueso ya reducido para comprobar que quedó al nivel planificado.", fields, out v, "Generar") != 1) return;
            try
            {
                var pl = reduction.Value;
                var heads = implants.Select(im => V3(im.Head)).ToList();
                var arch = new List<System.Numerics.Vector3>();
                if (curve != null && curve.X != null && curve.X.Length > 1)
                    for (int i = 0; i < curve.X.Length; i++)
                    {
                        var q = new System.Numerics.Vector3((float)curve.X[i], (float)curve.Y[i], 0);
                        if (heads.Any(h => System.Numerics.Vector2.Distance(new System.Numerics.Vector2(h.X, h.Y), new System.Numerics.Vector2(q.X, q.Y)) < 22))
                        {
                            // se lleva el punto al plano siguiendo la vertical
                            float z = pl.Point.Z - ((q.X - pl.Point.X) * pl.Normal.X + (q.Y - pl.Point.Y) * pl.Normal.Y) / (Math.Abs(pl.Normal.Z) < 1e-4f ? 1e-4f : pl.Normal.Z);
                            arch.Add(new System.Numerics.Vector3(q.X, q.Y, z));
                        }
                    }
                if (arch.Count > 2) arch = arch.Where((p, i) => i % 3 == 0 || i == arch.Count - 1).ToList();
                if (arch.Count < 2) arch = heads.OrderBy(h => h.X).Select(h => h - pl.Normal * pl.SignedDistance(h)).ToList();
                if (arch.Count < 2) { MessageBox.Show(this, "Hacen falta al menos 2 implantes o un arco dibujado.", "Plantilla de reducción"); return; }
                var m = BoneReduction.BuildTemplate(arch, pl, Math.Max(4, FormDialog.Num(v[0], 10)), Math.Max(1, FormDialog.Num(v[1], 2)));
                AddEditedModel("Plantilla de verificación de reducción", m);
                SetStatus("Plantilla de reducción agregada al proyecto (exportala desde Herramientas → Editar malla → Exportar STL).");
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Plantilla de reducción"); SetStatus("No se pudo generar la plantilla: " + ex.Message); }
        }
    }
}
