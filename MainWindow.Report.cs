using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Microsoft.Win32;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        // =====================================================================
        //  Informe PDF
        // =====================================================================
        static byte[] PngBytes(BitmapSource bs)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bs));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        static XImage ToXImage(BitmapSource bs)
        {
            return XImage.FromStream(new MemoryStream(PngBytes(bs)));
        }

        /// <summary>Corte del volumen que contiene el eje del implante. which=0: plano que contiene el eje y la dirección Y; 1: el que contiene el eje y X.</summary>
        BitmapSource ImplantSection(ImplantItem im, int which, double nerveDia, double safety)
        {
            const int N = 400; const double mmpp = 0.1;
            var up = -im.Dir; up.Normalize();
            var helper = which == 0 ? new Vector3D(0, 1, 0) : new Vector3D(1, 0, 0);
            var e1 = Vector3D.CrossProduct(up, helper); e1.Normalize();
            var e2 = Vector3D.CrossProduct(e1, up); e2.Normalize();
            var c = im.Head + im.Dir * (im.Len / 2);
            var px = new byte[N * N * 4];
            var vl = vol;
            System.Threading.Tasks.Parallel.For(0, N, j =>
            {
                for (int i = 0; i < N; i++)
                {
                    var p = c + e1 * ((i - N / 2) * mmpp) + up * ((N / 2 - j) * mmpp);
                    byte g = Lut(vl.Sample(p.X, p.Y, p.Z));
                    int o = (j * N + i) * 4;
                    px[o] = g; px[o + 1] = g; px[o + 2] = g; px[o + 3] = 255;
                }
            });
            var bmp = BitmapSource.Create(N, N, 96, 96, PixelFormats.Bgra32, null, px, N * 4);

            Func<Point3D, Point> P2 = p =>
            {
                var d = p - c;
                return new Point(N / 2 + Vector3D.DotProduct(d, e1) / mmpp, N / 2 - Vector3D.DotProduct(d, up) / mmpp);
            };
            Func<Point3D, double> Depth = p => Vector3D.DotProduct(p - c, e2);

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawImage(bmp, new Rect(0, 0, N, N));

                // nervio
                var gold = new SolidColorBrush(Color.FromArgb(150, 255, 215, 0));
                var goldPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 255, 215, 0)), Math.Max(3, nerveDia / mmpp));
                for (int k = 0; k < nerve.Count; k++)
                {
                    double dk = Math.Abs(Depth(nerve[k]));
                    if (k + 1 < nerve.Count && (dk < 4 || Math.Abs(Depth(nerve[k + 1])) < 4))
                        dc.DrawLine(goldPen, P2(nerve[k]), P2(nerve[k + 1]));
                    if (dk < nerveDia / 2 + 2) dc.DrawEllipse(gold, null, P2(nerve[k]), nerveDia / 2 / mmpp, nerveDia / 2 / mmpp);
                }

                // implante
                double wa = im.Dia / 2 * (im.Tapered ? im.ApexRatio : 1.0);
                var poly = new PathGeometry();
                var fig = new PathFigure { StartPoint = P2(im.Head - e1 * (im.Dia / 2)), IsClosed = true };
                fig.Segments.Add(new LineSegment(P2(im.Head + e1 * (im.Dia / 2)), true));
                fig.Segments.Add(new LineSegment(P2(im.Apex + e1 * wa), true));
                fig.Segments.Add(new LineSegment(P2(im.Apex - e1 * wa), true));
                poly.Figures.Add(fig);
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(110, 30, 144, 255)), new Pen(Brushes.White, 1.5), poly);
                dc.DrawLine(new Pen(Brushes.White, 1) { DashStyle = DashStyles.Dash }, P2(im.Head + im.Dir * -8), P2(im.Apex));

                // zona de seguridad alrededor del ápice
                if (nerve.Count > 0)
                    dc.DrawEllipse(null, new Pen(Brushes.Red, 1.5), P2(im.Apex), (im.Dia / 2 + safety) / mmpp, (im.Dia / 2 + safety) / mmpp);

                // escala de 10 mm
                dc.DrawLine(new Pen(Brushes.Yellow, 3), new Point(15, N - 15), new Point(15 + 10 / mmpp, N - 15));
                var ft = new FormattedText("10 mm", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Arial"), 16, Brushes.Yellow, 1.0);
                dc.DrawText(ft, new Point(15, N - 38));
            }
            var rtb = new RenderTargetBitmap(N, N, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        void ExportReport_Click(object sender, RoutedEventArgs e)
        {
            if (vol == null) { MessageBox.Show(this, "Primero cargá un volumen."); return; }
            var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = "informe_plan.pdf" };
            if (dlg.ShowDialog(this) != true) return;
            ExportReportTo(dlg.FileName);
        }

        void ExportReportTo(string reportPath)
        {
            try
            {
                SetStatus("Generando informe PDF...");
                double safety = Num(SafetyBox, 2.0), nd = Num(NerveBox, 2.0);

                var doc = new PdfDocument();
                doc.Info.Title = "Informe de planificación de implantes";
                doc.Info.Creator = "ImplantPlan";
                const double W = 595, H = 842, M = 40;
                var fT = new XFont("Arial", 18, XFontStyleEx.Bold);
                var fH = new XFont("Arial", 12, XFontStyleEx.Bold);
                var fB = new XFont("Arial", 9.5, XFontStyleEx.Regular);
                var fS = new XFont("Arial", 8, XFontStyleEx.Regular);
                var fBold = new XFont("Arial", 9.5, XFontStyleEx.Bold);

                PdfPage page = doc.AddPage(); page.Size = PageSize.A4;
                XGraphics g = XGraphics.FromPdfPage(page);
                Action<string, XFont, XBrush, double, double> T = (s, f, b, x, y) => g.DrawString(s, f, b, new XPoint(x, y));

                // ---- cabecera ----
                T("Informe de planificación de implantes", fT, XBrushes.Black, M, M + 14);
                g.DrawLine(XPens.Black, M, M + 22, W - M, M + 22);
                try
                {
                    XImage lgImg;
                    if (!string.IsNullOrWhiteSpace(patient.LogoPath) && File.Exists(patient.LogoPath))
                        lgImg = XImage.FromStream(new MemoryStream(File.ReadAllBytes(patient.LogoPath)));
                    else
                    {
                        var rs = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/logo-horizontal@1x.png"));
                        var lms = new MemoryStream(); rs.Stream.CopyTo(lms); lms.Position = 0;
                        lgImg = XImage.FromStream(lms);
                    }
                    double lw = 105, lh = lw * lgImg.PixelHeight / lgImg.PixelWidth;
                    g.DrawImage(lgImg, W - M - lw, M - 6, lw, lh);
                }
                catch (Exception) { }
                double py = M + 36;
                Action<string, string> PL = (k, v) => { if (!string.IsNullOrWhiteSpace(v)) { T(k + ": " + v, fB, XBrushes.Black, M, py + 10); py += 13; } };
                PL("Paciente", patient.Name); PL("Documento", patient.Document);
                PL("Profesional", patient.Professional + (string.IsNullOrWhiteSpace(patient.License) ? "" : "  (Matrícula " + patient.License + ")"));
                PL("Consultorio", patient.Clinic);
                double sh = Math.Max(0, py - (M + 36)) + 4;
                string src = volumeFolder == "DEMO" ? "Caso de demostración (datos sintéticos)" : volumeFolder;
                T("Fecha: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"), fB, XBrushes.Black, M, M + 40 + sh);
                T("Volumen: " + (src.Length > 85 ? "…" + src.Substring(src.Length - 85) : src), fB, XBrushes.Black, M, M + 54 + sh);
                T("Dimensiones: " + vol.W + " × " + vol.H + " × " + vol.D + " vóxeles  (" + vol.Sx.ToString("0.###") + " × " + vol.Sy.ToString("0.###") + " × " + vol.Sz.ToString("0.###") + " mm)", fB, XBrushes.Black, M, M + 68 + sh);
                T("Distancia de seguridad al nervio: " + safety.ToString("0.0") + " mm    Diámetro del conducto: " + nd.ToString("0.0") + " mm    Puntos del nervio: " + nerve.Count, fB, XBrushes.Black, M, M + 82 + sh);

                // ---- tabla de implantes ----
                double y = M + 110 + sh;
                T("Implantes (" + implants.Count + ")", fH, XBrushes.Black, M, y);
                y += 8;
                double[] cx = { M, M + 22, M + 205, M + 275, M + 360, M + 420, M + 480 };
                string[] hd = { "#", "Modelo", "Ø × L (mm)", "Inclinación", "Al nervio", "Al vecino", "Estado" };
                g.DrawRectangle(new XSolidBrush(XColor.FromArgb(230, 230, 230)), M, y, W - 2 * M, 16);
                for (int k = 0; k < hd.Length; k++) T(hd[k], fBold, XBrushes.Black, cx[k] + 2, y + 11.5);
                y += 16;
                int nWarn = 0;
                for (int i = 0; i < implants.Count; i++)
                {
                    var im = implants[i];
                    string dn = "—"; bool warn = false;
                    if (nerve.Count > 0) { double d = Geo.ImplantToNerve(im, nerve, nd); dn = d.ToString("0.0") + " mm"; warn = d < safety; }
                    double dm = double.MaxValue; int jm = -1;
                    for (int j = 0; j < implants.Count; j++)
                        if (j != i) { double d = Geo.ImplantToImplant(im, implants[j]); if (d < dm) { dm = d; jm = j; } }
                    string dv = jm < 0 ? "—" : dm.ToString("0.0") + " (#" + (jm + 1) + ")";
                    if (jm >= 0 && dm < 3) warn = true;
                    if (warn) nWarn++;
                    string md = im.Model; if (md.Length > 32) md = md.Substring(0, 31) + "…";
                    var br = warn ? XBrushes.Red : XBrushes.Black;
                    T((i + 1).ToString(), fB, br, cx[0] + 2, y + 11);
                    T(md, fB, br, cx[1] + 2, y + 11);
                    T(im.Dia.ToString("0.0#") + " × " + im.Len.ToString("0.#"), fB, br, cx[2] + 2, y + 11);
                    T(im.TiltX.ToString("0") + "° / " + im.TiltY.ToString("0") + "°", fB, br, cx[3] + 2, y + 11);
                    T(dn, fB, br, cx[4] + 2, y + 11);
                    T(dv, fB, br, cx[5] + 2, y + 11);
                    T(warn ? "REVISAR" : "OK", warn ? fBold : fB, br, cx[6] + 2, y + 11);
                    y += 15;
                    g.DrawLine(XPens.LightGray, M, y, W - M, y);
                }
                if (implants.Count == 0) { T("Sin implantes colocados.", fB, XBrushes.Black, M + 2, y + 11); y += 15; }
                y += 8;
                T("Inclinación: sagital / coronal.  Distancias entre bordes (implante–conducto, implante–implante). Se marcan en rojo las menores a la distancia de seguridad (nervio) o a 3 mm (implantes).", fS, XBrushes.Gray, M, y + 8);
                y += 22;

                // ---- captura de las vistas ----
                if (ViewsGrid.ActualWidth > 10 && ViewsGrid.ActualHeight > 10)
                {
                    var rtb = new RenderTargetBitmap((int)ViewsGrid.ActualWidth, (int)ViewsGrid.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    rtb.Render(ViewsGrid);
                    double iw = W - 2 * M, ih = iw * rtb.PixelHeight / rtb.PixelWidth;
                    double maxH = H - M - y - 40;
                    if (ih > maxH) { ih = maxH; iw = ih * rtb.PixelWidth / rtb.PixelHeight; }
                    if (ih > 120) g.DrawImage(ToXImage(rtb), M, y, iw, ih);
                }
                T("Software en desarrollo: no validado clínicamente ni certificado como producto médico. Verificar siempre de forma independiente.", fS, XBrushes.Gray, M, H - 30);

                // ---- una sección por implante (2 por página) ----
                for (int i = 0; i < implants.Count; i++)
                {
                    if (i % 2 == 0)
                    {
                        g.Dispose();
                        page = doc.AddPage(); page.Size = PageSize.A4;
                        g = XGraphics.FromPdfPage(page);
                        T("Cortes por el eje de cada implante", fH, XBrushes.Black, M, M + 8);
                        T("Software en desarrollo: no validado clínicamente. Verificar siempre de forma independiente.", fS, XBrushes.Gray, M, H - 30);
                    }
                    var im = implants[i];
                    double by = M + 30 + (i % 2) * 380;
                    T("#" + (i + 1) + "  " + im + (im.Tapered ? "  (cónico)" : "") + "   manguito: " + im.SleeveName, fBold, XBrushes.Black, M, by + 8);
                    T("Plataforma en (" + im.Head.X.ToString("0.0") + ", " + im.Head.Y.ToString("0.0") + ", " + im.Head.Z.ToString("0.0") + ") mm   inclinación " + im.TiltX.ToString("0") + "° / " + im.TiltY.ToString("0") + "°", fB, XBrushes.Black, M, by + 21);
                    double sz = (W - 2 * M - 10) / 2;
                    g.DrawImage(ToXImage(ImplantSection(im, 0, nd, safety)), M, by + 30, sz, sz);
                    g.DrawImage(ToXImage(ImplantSection(im, 1, nd, safety)), M + sz + 10, by + 30, sz, sz);
                    T("Corte A (eje del implante + dirección anteroposterior)", fS, XBrushes.Gray, M, by + 30 + sz + 10);
                    T("Corte B (eje del implante + dirección lateral)", fS, XBrushes.Gray, M + sz + 10, by + 30 + sz + 10);
                    if (nerve.Count > 0)
                        T("Círculo rojo: distancia de seguridad alrededor del ápice. Amarillo: conducto dentario.", fS, XBrushes.Gray, M, by + 30 + sz + 21);
                }
                // ---- observaciones, parámetros de la guía y firma ----
                g.Dispose();
                page = doc.AddPage(); page.Size = PageSize.A4;
                g = XGraphics.FromPdfPage(page);
                double yy = M + 8;
                T("Observaciones y parámetros", fH, XBrushes.Black, M, yy); yy += 22;
                T("Guía quirúrgica", fBold, XBrushes.Black, M, yy); yy += 14;
                T("Espesor de la guía: " + Num(ThickBox, 3.0).ToString("0.0") + " mm    Holgura de ajuste: " + Num(ClearBox, 0.2).ToString("0.00") + " mm    Base: " + (scanAligned ? "escaneo intraoral alineado" : "superficie del CBCT"), fB, XBrushes.Black, M, yy); yy += 13;
                T("Ventanas de inspección: " + windows.Count + "    Texto grabado: " + (guideText != null ? guideText.Text : "no") + "    Guía generada: " + (guideMesh != null ? "sí" : "no"), fB, XBrushes.Black, M, yy); yy += 13;
                T("Dirección de inserción: " + InsertCombo.Text + (BlockoutCheck.IsChecked == true ? "    (socavados bloqueados)" : ""), fB, XBrushes.Black, M, yy); yy += 20;
                string rt = RetentionText.Text ?? "";
                if (rt.StartsWith("Socavado"))
                {
                    T("Análisis de retención", fBold, XBrushes.Black, M, yy); yy += 14;
                    foreach (var ln in rt.Split('\n'))
                    {
                        var rect = new XRect(M, yy, W - 2 * M, 40);
                        g.DrawString(ln, fB, XBrushes.Black, rect, XStringFormats.TopLeft); yy += 26;
                    }
                    yy += 6;
                }
                if (!string.IsNullOrWhiteSpace(patient.Notes))
                {
                    T("Observaciones", fBold, XBrushes.Black, M, yy); yy += 6;
                    foreach (var ln in patient.Notes.Replace("\r", "").Split('\n'))
                    {
                        string rest = ln;
                        while (rest.Length > 0 && yy < H - 160)
                        {
                            int take = Math.Min(rest.Length, 105);
                            int sp = take < rest.Length ? rest.LastIndexOf(' ', take - 1, take) : -1;
                            if (sp > 20) take = sp + 1;
                            yy += 12; T(rest.Substring(0, take).TrimEnd(), fB, XBrushes.Black, M, yy);
                            rest = rest.Substring(take);
                        }
                        yy += 4;
                    }
                }
                double sy = H - 110;
                g.DrawLine(XPens.Black, M, sy, M + 200, sy);
                T(string.IsNullOrWhiteSpace(patient.Professional) ? "Firma del profesional" : patient.Professional, fB, XBrushes.Black, M, sy + 12);
                if (!string.IsNullOrWhiteSpace(patient.License)) T("Matrícula " + patient.License, fS, XBrushes.Gray, M, sy + 24);
                T("Software en desarrollo: no validado clínicamente ni certificado como producto médico. Verificar siempre de forma independiente.", fS, XBrushes.Gray, M, H - 30);
                g.Dispose();
                doc.Save(reportPath);
                SetStatus("Informe guardado: " + reportPath + (nWarn > 0 ? "  (" + nWarn + " implante(s) para revisar)" : ""));
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "No se pudo generar el informe", MessageBoxButton.OK, MessageBoxImage.Error); }
        }
    }
}
