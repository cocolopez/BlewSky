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
            public double Key;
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
                    double[] ps;
                    if (ds.TryGetValues<double>(DicomTag.PixelSpacing, out ps) && ps.Length >= 2)
                    {
                        inf.Sy = ps[0]; inf.Sx = ps[1];
                    }
                    double st;
                    if (ds.TryGetSingleValue<double>(DicomTag.SliceThickness, out st)) inf.St = st;
                    double[] ipp;
                    if (ds.TryGetValues<double>(DicomTag.ImagePositionPatient, out ipp) && ipp.Length >= 3) inf.Ipp = ipp;
                    double[] iop;
                    if (ds.TryGetValues<double>(DicomTag.ImageOrientationPatient, out iop) && iop.Length >= 6) inf.Iop = iop;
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
            double sx = best[0].Sx, sy = best[0].Sy;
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
            if (ordered.Count > 1 && allIpp && ordered.All(i => i.Frames == 1))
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
