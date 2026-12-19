using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ImplantPlan
{
    /// <summary>Etapa 2: kit de fresas, secuencia de fresado (también en el informe PDF) e importación de bibliotecas desde una carpeta.</summary>
    public partial class MainWindow
    {
        List<DrillKit> kits;

        void EnsureKits()
        {
            if (kits != null) return;
            string w;
            kits = DrillKitCatalog.Load(out w);
            if (w != null) { SetStatus(w); ErrorLog.AddMessage(w, "Kits de fresas"); }
        }

        DrillKit ActiveKit()
        {
            EnsureKits();
            return kits.FirstOrDefault(k => k.Name == planning.KitName) ?? kits[0];
        }

        DrillSequence SequenceFor(ImplantItem im, int index, DrillKit kit)
        {
            double thick = Math.Max(1.5, Num(ThickBox, 3.0));
            return DrillPlanner.Build(kit, "#" + (index + 1), im.Dia, im.Len, thick + im.SleeveH + 2, planning.Bone);
        }

        static string Mm(double v) { return v.ToString("0.0#", CultureInfo.GetCultureInfo("es-AR")); }

        string SequenceText(DrillSequence s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Implante " + s.ImplantLabel + "  Ø " + Mm(s.ImplantDia) + " × " + Mm(s.ImplantLen) + " mm   (hueso " + s.Bone.ToString().ToLower() + ", última fresa Ø " + Mm(s.FinalDrill) + ")");
            foreach (var st in s.Steps)
                sb.AppendLine("  • " + st.Name + ": Ø " + Mm(st.Diameter) + "  |  " + Mm(st.DepthFromPlatform) + " mm desde la plataforma  |  " + Mm(st.DepthFromSleeveTop) + " mm desde el borde del manguito" +
                              (st.DrillLength > 0 ? "  |  fresa de " + Mm(st.DrillLength) + " mm" : "") + (st.Warning != "" ? "  ⚠ " + st.Warning : ""));
            foreach (var w in s.Warnings.Where(w => !s.Steps.Any(x => x.Warning != "" && w.EndsWith(x.Warning))))
                sb.AppendLine("  ⚠ " + w);
            return sb.ToString();
        }

        void DrillKit_Click(object sender, RoutedEventArgs e)
        {
            EnsureKits();
            var fields = new List<FormField>
            {
                new FormField { Label = "Kit de fresas", Options = kits.Select(k => k.Name).ToArray(), Text = ActiveKit().Name,
                                Hint = "Los kits se editan en kits.json (Ayuda → Abrir carpeta de datos del usuario) o se importan con Herramientas → Importar biblioteca." },
                new FormField { Label = "Densidad del hueso (decide cuánto más finita que el implante termina la última fresa)", Options = new[] { "Blando", "Medio", "Duro" }, Text = planning.Bone.ToString() }
            };
            string[] v;
            if (FormDialog.Ask(this, "Kit de fresas y secuencia de fresado", "El kit genérico que viene con el programa es solo un ejemplo y no es de ningún fabricante: cargá las medidas de tu kit. La secuencia que indique el fabricante del implante siempre manda.", fields, out v, "Guardar") != 1) return;
            int ki; planning.KitName = int.TryParse(v[0], out ki) && ki >= 0 && ki < kits.Count ? kits[ki].Name : planning.KitName;
            int bi; planning.Bone = int.TryParse(v[1], out bi) ? (BoneDensity)bi : planning.Bone;
            planning.Save();
            var kit = ActiveKit();
            var list = implants.Select((im, i) => SequenceFor(im, i, kit)).ToList();
            string txt = list.Count == 0 ? "Todavía no hay implantes. La secuencia se arma en cuanto coloques uno y aparece en el informe PDF." : string.Join("\n", list.Select(SequenceText));
            MessageBox.Show(this, "Kit: " + kit.Name + (kit.Note != "" ? "\n(" + kit.Note + ")" : "") + "\n\n" + txt, "Secuencia de fresado", MessageBoxButton.OK, MessageBoxImage.Information);
            SetStatus("Kit activo: " + kit.Name + ", hueso " + planning.Bone.ToString().ToLower() + ". La secuencia de fresado va en el informe PDF.");
        }

        /// <summary>Páginas del informe con la secuencia de fresado de cada implante.</summary>
        void AddDrillingPages(PdfDocument doc)
        {
            if (implants.Count == 0) return;
            const double W = 595, H = 842, M = 40;
            var kit = ActiveKit();
            var fT = new XFont("Arial", 14, XFontStyleEx.Bold);
            var fH = new XFont("Arial", 11, XFontStyleEx.Bold);
            var fB = new XFont("Arial", 9, XFontStyleEx.Regular);
            var fS = new XFont("Arial", 8, XFontStyleEx.Regular);
            var fBold = new XFont("Arial", 9, XFontStyleEx.Bold);
            PdfPage page = null; XGraphics g = null; double y = 0;
            Action<string, XFont, XBrush, double, double> T = (s, f, b, x, yy) => g.DrawString(s, f, b, new XPoint(x, yy));
            Action<bool> newPage = first =>
            {
                if (g != null)
                {
                    T(Legal.MedicalNotice, fS, XBrushes.Gray, M, H - 32); T(Legal.DevNotice, fS, XBrushes.Gray, M, H - 21);
                    g.Dispose();
                }
                page = doc.AddPage(); page.Size = PageSize.A4;
                g = XGraphics.FromPdfPage(page);
                y = M + 14;
                T(first ? "Secuencia de fresado" : "Secuencia de fresado (continuación)", fT, XBrushes.Black, M, y); y += 8;
                g.DrawLine(XPens.Black, M, y, W - M, y); y += 16;
                if (first)
                {
                    T("Kit: " + kit.Name + "    Hueso: " + planning.Bone.ToString().ToLower() + "    Altura de llave: " + Mm(kit.KeyHeight) + " mm", fB, XBrushes.Black, M, y); y += 13;
                    T("Las profundidades \"con guía\" se miden desde el borde superior del manguito; las otras, desde la plataforma del implante.", fS, XBrushes.Gray, M, y); y += 11;
                    T("Los valores salen del kit cargado en el programa. La secuencia que indique el fabricante del implante siempre manda.", fS, XBrushes.Gray, M, y); y += 11;
                    if (kit.Note != "") { T(kit.Note.Length > 120 ? kit.Note.Substring(0, 120) + "…" : kit.Note, fS, XBrushes.DarkRed, M, y); y += 11; }
                    y += 8;
                }
            };
            newPage(true);
            for (int i = 0; i < implants.Count; i++)
            {
                var im = implants[i];
                var seq = SequenceFor(im, i, kit);
                double need = 20 + 14 * (seq.Steps.Count + 1) + 11 * seq.Warnings.Count + 14;
                if (y + need > H - 60) newPage(false);
                T("Implante #" + (i + 1) + "  —  " + im.Model, fH, XBrushes.Black, M, y); y += 13;
                T("Ø " + Mm(im.Dia) + " × " + Mm(im.Len) + " mm    manguito Ø int. " + Mm(im.RIn * 2) + " mm    última fresa Ø " + Mm(seq.FinalDrill), fB, XBrushes.Black, M, y); y += 14;
                double[] col = { M, M + 160, M + 215, M + 320, M + 430 };
                T("Fresa", fBold, XBrushes.Black, col[0], y); T("Ø (mm)", fBold, XBrushes.Black, col[1], y);
                T("Prof. plataforma", fBold, XBrushes.Black, col[2], y); T("Prof. con guía", fBold, XBrushes.Black, col[3], y); T("Longitud de fresa", fBold, XBrushes.Black, col[4], y);
                y += 4; g.DrawLine(XPens.Gray, M, y, W - M, y); y += 11;
                foreach (var st in seq.Steps)
                {
                    T(st.Name, fB, XBrushes.Black, col[0], y); T(Mm(st.Diameter), fB, XBrushes.Black, col[1], y);
                    T(Mm(st.DepthFromPlatform) + " mm", fB, XBrushes.Black, col[2], y); T(Mm(st.DepthFromSleeveTop) + " mm", fB, XBrushes.Black, col[3], y);
                    T(st.DrillLength > 0 ? Mm(st.DrillLength) + " mm" : "—", fB, st.Warning != "" ? XBrushes.DarkRed : XBrushes.Black, col[4], y);
                    y += 13;
                }
                foreach (var w in seq.Warnings) { T("⚠ " + (w.Length > 130 ? w.Substring(0, 130) + "…" : w), fS, XBrushes.DarkRed, M, y); y += 11; }
                y += 14;
            }
            T(Legal.MedicalNotice, fS, XBrushes.Gray, M, H - 32); T(Legal.DevNotice, fS, XBrushes.Gray, M, H - 21);
            g.Dispose();
        }

        // =====================================================================
        //  Importar biblioteca desde una carpeta
        // =====================================================================
        void ImportLibrary_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFolderDialog { Title = "Carpeta con la biblioteca (catálogos JSON y STL)" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var rep = LibraryImporter.Import(dlg.FolderName, AppPaths.DataDir);
                kits = null;
                ReloadCatalog_Click(this, new RoutedEventArgs());
                string msg = rep.ToString() + (rep.Messages.Count > 0 ? "\n\n" + string.Join("\n", rep.Messages.Take(15)) : "");
                MessageBox.Show(this, msg, "Importar biblioteca", MessageBoxButton.OK, rep.Messages.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
                SetStatus("Biblioteca importada: " + rep);
            }
            catch (Exception ex)
            {
                ErrorLog.Add(ex, "Importar biblioteca");
                MessageBox.Show(this, ex.Message, "No se pudo importar la biblioteca", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
