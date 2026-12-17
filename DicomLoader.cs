using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;

namespace ImplantPlan
{
    /// <summary>Carga una carpeta DICOM como volumen 3D orientado en LPS (compatible con series comprimidas y orientaciones oblicuas).</summary>
    public static class DicomLoader
    {
        sealed class Info
        {
            public string Path, Series;
            public double[] Ipp;
            public int Inst, Frames, Rows, Cols;
            public double Sx = 1, Sy = 1, St = 0;
            public double[] Iop;
            public double[] IppLast;   // posición del último frame (DICOM multiframe "mejorado")
            public bool HasPs;         // el archivo trae tamaño de píxel
            public double Key;
        }

        /// <summary>Aviso de la última carga (por ejemplo, tamaño de píxel ausente). Null si no hubo nada raro.</summary>
        public static string LastWarning;

        static bool TryDouble(string s, out double v)
        {
            return double.TryParse((s ?? "").Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
        }

        /// <summary>Lee 'min' o más números de una etiqueta. Acepta también valores mal escritos con coma decimal ("0,15").</summary>
        static bool TryDoubles(DicomDataset ds, DicomTag tag, int min, out double[] vals)
        {
            vals = null;
            if (ds == null || !ds.Contains(tag)) return false;
            try
            {
                double[] a;
                if (ds.TryGetValues<double>(tag, out a) && a != null && a.Length >= min) { vals = a; return true; }
            }
            catch { }
            try
            {
                var ss = ds.GetValues<string>(tag);
                if (ss == null || ss.Length < min) return false;
                var r = new double[ss.Length];
                for (int i = 0; i < ss.Length; i++) if (!TryDouble(ss[i], out r[i])) return false;
                vals = r;
                return true;
            }
            catch { return false; }
        }

        static bool TryOne(DicomDataset ds, DicomTag tag, out double v)
        {
            v = 0;
            double[] a;
            if (!TryDoubles(ds, tag, 1, out a)) return false;
            v = a[0];
            return true;
        }

        static DicomDataset FirstItem(DicomDataset ds, DicomTag seq)
        {
            DicomSequence s;
            if (ds != null && ds.TryGetSequence(seq, out s) && s != null && s.Items.Count > 0) return s.Items[0];
            return null;
        }

        /// <summary>DICOM multiframe mejorado: los datos geométricos están dentro de los grupos funcionales.</summary>
        static void ReadFunctionalGroups(DicomDataset ds, Info inf)
        {
            var groups = new List<DicomDataset>();
            var sh = FirstItem(ds, DicomTag.SharedFunctionalGroupsSequence);
            var pf = FirstItem(ds, DicomTag.PerFrameFunctionalGroupsSequence);
            if (sh != null) groups.Add(sh);
            if (pf != null) groups.Add(pf);
            foreach (var g in groups)
            {
                double[] a; double d;
                var pm = FirstItem(g, DicomTag.PixelMeasuresSequence);
                if (pm != null)
                {
                    if (!inf.HasPs && TryDoubles(pm, DicomTag.PixelSpacing, 2, out a) && a[0] > 0 && a[1] > 0) { inf.Sy = a[0]; inf.Sx = a[1]; inf.HasPs = true; }
                    if (inf.St <= 0 && TryOne(pm, DicomTag.SliceThickness, out d) && d > 0) inf.St = d;
                }
                var po = FirstItem(g, DicomTag.PlaneOrientationSequence);
                if (po != null && inf.Iop == null && TryDoubles(po, DicomTag.ImageOrientationPatient, 6, out a)) inf.Iop = a;
                var pp = FirstItem(g, DicomTag.PlanePositionSequence);
                if (pp != null && inf.Ipp == null && TryDoubles(pp, DicomTag.ImagePositionPatient, 3, out a)) inf.Ipp = a;
            }
            DicomSequence all;
            if (inf.Frames > 1 && ds.TryGetSequence(DicomTag.PerFrameFunctionalGroupsSequence, out all) && all != null && all.Items.Count == inf.Frames)
            {
                var ppl = FirstItem(all.Items[all.Items.Count - 1], DicomTag.PlanePositionSequence);
                double[] b;
                if (ppl != null && TryDoubles(ppl, DicomTag.ImagePositionPatient, 3, out b)) inf.IppLast = b;
            }
        }

        static double[] Cross(double[] a, double[] b)
        {
            return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
        static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
        static double[] Norm(double[] a)
        {
            double l = Math.Sqrt(Dot(a, a));
            return l < 1e-12 ? a : new[] { a[0] / l, a[1] / l, a[2] / l };
        }

        public static Volume Load(string folder, Action<string> progress)
        {
            var files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
            var infos = new List<Info>();
            int n = 0;
            foreach (var p in files)
            {
                n++;
                if (n % 25 == 0) progress("Leyendo encabezados " + n + "/" + files.Length);
                try
                {
                    var f = DicomFile.Open(p, FileReadOption.SkipLargeTags);
                    var ds = f.Dataset;
                    if (!ds.Contains(DicomTag.Rows) || !ds.Contains(DicomTag.Columns)) continue;
                    var inf = new Info();
                    inf.Path = p;
                    inf.Rows = ds.GetSingleValue<int>(DicomTag.Rows);
                    inf.Cols = ds.GetSingleValue<int>(DicomTag.Columns);
                    inf.Frames = ds.GetSingleValueOrDefault<int>(DicomTag.NumberOfFrames, 1);
                    if (inf.Frames < 1) inf.Frames = 1;
                    inf.Series = ds.GetSingleValueOrDefault<string>(DicomTag.SeriesInstanceUID, "");
                    inf.Inst = ds.GetSingleValueOrDefault<int>(DicomTag.InstanceNumber, 0);
                    // tamaño de píxel: PixelSpacing; si no está, ImagerPixelSpacing; si no, los grupos funcionales (multiframe mejorado)
                    double[] ps;
                    if (TryDoubles(ds, DicomTag.PixelSpacing, 2, out ps) && ps[0] > 0 && ps[1] > 0) { inf.Sy = ps[0]; inf.Sx = ps[1]; inf.HasPs = true; }
                    else if (TryDoubles(ds, DicomTag.ImagerPixelSpacing, 2, out ps) && ps[0] > 0 && ps[1] > 0) { inf.Sy = ps[0]; inf.Sx = ps[1]; inf.HasPs = true; }
                    double st;
                    if (TryOne(ds, DicomTag.SliceThickness, out st) && st > 0) inf.St = st;
                    if (inf.St <= 0 && TryOne(ds, DicomTag.SpacingBetweenSlices, out st) && st > 0) inf.St = st;
                    double[] ipp;
                    if (TryDoubles(ds, DicomTag.ImagePositionPatient, 3, out ipp)) inf.Ipp = ipp;
                    double[] iop;
                    if (TryDoubles(ds, DicomTag.ImageOrientationPatient, 6, out iop)) inf.Iop = iop;
                    ReadFunctionalGroups(ds, inf);
                    infos.Add(inf);
                }
                catch { /* archivo no DICOM */ }
            }
            if (infos.Count == 0) throw new Exception("No se encontraron imágenes DICOM en la carpeta.");

            var best = infos.GroupBy(i => i.Series + "|" + i.Rows + "x" + i.Cols)
                            .OrderByDescending(g => g.Sum(i => i.Frames)).First().ToList();

            // orientación de la serie
            double[] r = { 1, 0, 0 }, c = { 0, 1, 0 };
            var withIop = best.FirstOrDefault(i => i.Iop != null);
            if (withIop != null)
            {
                r = Norm(new[] { withIop.Iop[0], withIop.Iop[1], withIop.Iop[2] });
                c = Norm(new[] { withIop.Iop[3], withIop.Iop[4], withIop.Iop[5] });
            }
            double[] nrm = Norm(Cross(r, c));

            bool allIpp = best.All(i => i.Ipp != null);
            List<Info> ordered;
            if (allIpp)
            {
                foreach (var i in best) i.Key = Dot(i.Ipp, nrm);
                ordered = best.OrderBy(i => i.Key).ToList();
            }
            else ordered = best.OrderBy(i => i.Inst).ToList();

            int W = best[0].Cols, H = best[0].Rows;
            var psInfo = best.FirstOrDefault(i => i.HasPs) ?? best[0];
            double sx = psInfo.Sx, sy = psInfo.Sy;
            int totalSlices = ordered.Sum(i => i.Frames);

            // paso entre cortes (vector)
            double stepLen;
            if (ordered.Count > 1 && allIpp)
            {
                var diffs = new List<double>();
                for (int i = 1; i < ordered.Count; i++)
                {
                    double d = Math.Abs(ordered[i].Key - ordered[i - 1].Key);
                    if (d > 1e-6) diffs.Add(d);
                }
                diffs.Sort();
                stepLen = diffs.Count > 0 ? diffs[diffs.Count / 2] : (ordered[0].St > 0 ? ordered[0].St : sx);
            }
            else stepLen = ordered[0].St > 0 ? ordered[0].St : sx;

            double[] dvec;
            var first = ordered[0];
            if (ordered.Count == 1 && first.Frames > 1 && first.Ipp != null && first.IppLast != null)
            {
                // un solo archivo multiframe con la posición de cada frame: el paso sale de la posición del primero y del último
                int cnt = first.Frames - 1;
                dvec = new[] { (first.IppLast[0] - first.Ipp[0]) / cnt, (first.IppLast[1] - first.Ipp[1]) / cnt, (first.IppLast[2] - first.Ipp[2]) / cnt };
                double dl = Math.Sqrt(Dot(dvec, dvec));
                if (dl > 1e-6) stepLen = dl; else dvec = new[] { nrm[0] * stepLen, nrm[1] * stepLen, nrm[2] * stepLen };
            }
            else if (ordered.Count > 1 && allIpp && ordered.All(i => i.Frames == 1))
            {
                int cnt = ordered.Count - 1;
                dvec = new[]
                {
                    (ordered[cnt].Ipp[0] - ordered[0].Ipp[0]) / cnt,
                    (ordered[cnt].Ipp[1] - ordered[0].Ipp[1]) / cnt,
                    (ordered[cnt].Ipp[2] - ordered[0].Ipp[2]) / cnt
                };
                if (Math.Sqrt(Dot(dvec, dvec)) < 1e-6) dvec = new[] { nrm[0] * stepLen, nrm[1] * stepLen, nrm[2] * stepLen };
            }
            else dvec = new[] { nrm[0] * stepLen, nrm[1] * stepLen, nrm[2] * stepLen };

            // Sin tamaño de píxel en el archivo: los CBCT dentales son isotrópicos, así que se usa el paso entre cortes
            // (si no, el volumen queda aplastado: vóxeles de 1 mm en el plano y de décimas de mm entre cortes).
            LastWarning = null;
            if (!best.Any(i => i.HasPs))
            {
                sx = sy = stepLen;
                LastWarning = "El DICOM no trae el tamaño de píxel. Se asumió un vóxel isotrópico de " + stepLen.ToString("0.###") + " mm (igual al paso entre cortes), lo normal en un CBCT.\n\n" +
                              "Si las medidas no coinciden, corregilo en Herramientas → Calibrar tamaño del vóxel.";
            }

            var vol = new Volume(W, H, totalSlices, sx, sy, stepLen);
            int slice = 0;
            foreach (var info in ordered)
            {
                if (slice % 10 == 0) progress("Cargando cortes " + slice + "/" + totalSlices);
                var file = DicomFile.Open(info.Path);
                var ds = file.Dataset;
                if (ds.InternalTransferSyntax.IsEncapsulated)
                {
                    try
                    {
                        var tc = new DicomTranscoder(ds.InternalTransferSyntax, DicomTransferSyntax.ExplicitVRLittleEndian);
                        ds = tc.Transcode(ds);
                    }
                    catch (Exception ex)
                    {
                        throw new Exception("No se pudo descomprimir el DICOM (" + ds.InternalTransferSyntax.UID.Name + "): " + ex.Message);
                    }
                }
                double slope = ds.GetSingleValueOrDefault<double>(DicomTag.RescaleSlope, 1.0);
                double inter = ds.GetSingleValueOrDefault<double>(DicomTag.RescaleIntercept, 0.0);
                var pd = DicomPixelData.Create(ds);
                bool signed = pd.PixelRepresentation == PixelRepresentation.Signed;
                int bits = pd.BitsAllocated;
                for (int fr = 0; fr < info.Frames; fr++)
                {
                    var bytes = pd.GetFrame(fr).Data;
                    int baseIdx = W * H * slice;
                    int count = W * H;
                    if (bits == 16)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            int raw = signed ? (short)(bytes[2 * i] | (bytes[2 * i + 1] << 8))
                                             : (ushort)(bytes[2 * i] | (bytes[2 * i + 1] << 8));
                            double v = raw * slope + inter;
                            if (v > 32767) v = 32767;
                            if (v < -32768) v = -32768;
                            vol.Data[baseIdx + i] = (short)v;
                        }
                    }
                    else if (bits == 8)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            double v = bytes[i] * slope + inter;
                            if (v > 32767) v = 32767;
                            if (v < -32768) v = -32768;
                            vol.Data[baseIdx + i] = (short)v;
                        }
                    }
                    else throw new Exception("Profundidad de bits no soportada: " + bits);
                    slice++;
                }
            }

            progress("Orientando el volumen...");
            var result = Reorient.Apply(vol, r, c, dvec, progress);
            progress("Volumen " + result.W + "×" + result.H + "×" + result.D + "  (" +
                     result.Sx.ToString("0.###") + " × " + result.Sy.ToString("0.###") + " × " + result.Sz.ToString("0.###") + " mm)");
            return result;
        }
    }
}
