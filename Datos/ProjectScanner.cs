using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;

namespace ImplantPlan
{
    public enum ImageKind { Panoramica, LateralCraneo, Otra }
    public enum MeshKind { Escaneo, Guia, Corona, Otro }

    public sealed class ProjectImage
    {
        public string Path = "";
        public string Name = "";
        public ImageKind Kind;
        public bool IsDicom;
        public string KindText
        {
            get { return Kind == ImageKind.Panoramica ? "Panorámica" : Kind == ImageKind.LateralCraneo ? "Lateral de cráneo" : "Imagen"; }
        }
        public override string ToString() { return KindText + " — " + Name; }
    }

    public sealed class ProjectMesh
    {
        public string Path = "";
        public string Name = "";
        public MeshKind Kind;
        public long Size;
        public string KindText
        {
            get { return Kind == MeshKind.Escaneo ? "escaneo" : Kind == MeshKind.Guia ? "guía" : Kind == MeshKind.Corona ? "corona/encerado" : "modelo"; }
        }
    }

    public sealed class ProjectContent
    {
        public string Root = "";
        public bool HasVolume;
        public int VolumeFrames;
        public List<ProjectImage> Images = new List<ProjectImage>();
        public List<ProjectMesh> Meshes = new List<ProjectMesh>();
        public List<string> Plans = new List<string>();
    }

    /// <summary>Explora la carpeta raíz de un proyecto y clasifica todo lo que el programa puede usar.</summary>
    public static class ProjectScanner
    {
        static readonly HashSet<string> MeshExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".stl", ".ply", ".obj" };
        static readonly HashSet<string> ImgExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff" };
        static readonly HashSet<string> SkipExt = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".zip", ".rar", ".7z", ".exe", ".dll", ".pdf", ".txt", ".xml", ".json", ".html", ".htm", ".ini", ".db", ".log", ".dat",
            ".doc", ".docx", ".xls", ".xlsx", ".mp4", ".avi", ".mov", ".lnk", ".inf", ".bin", ".js", ".css", ".dcmdir", ".iplan"
        };

        static bool Has(string s, params string[] keys)
        {
            foreach (var k in keys) if (s.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static ImageKind ClassifyImage(string text)
        {
            if (Has(text, "pano", "ortopantomo", "opg", "orthopantomo")) return ImageKind.Panoramica;
            if (Has(text, "ceph", "cefa", "lateral", "latero", "teleradio", "lat_", "_lat", "skull", "cráneo", "craneo")) return ImageKind.LateralCraneo;
            return ImageKind.Otra;
        }

        public static MeshKind ClassifyMesh(string text)
        {
            if (Has(text, "guia", "guía", "guide", "surgical")) return MeshKind.Guia;
            if (Has(text, "corona", "crown", "diente", "tooth", "teeth", "encerado", "wax", "protesis", "prótesis", "provisional")) return MeshKind.Corona;
            if (Has(text, "scan", "escan", "arcada", "maxilar", "mandib", "superior", "inferior", "upper", "lower", "intraoral", "impresion", "impresión")) return MeshKind.Escaneo;
            return MeshKind.Otro;
        }

        public static ProjectContent Scan(string root, Action<string> progress)
        {
            var pc = new ProjectContent { Root = root };
            var files = new List<string>();
            try
            {
                var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
                files.AddRange(Directory.EnumerateFiles(root, "*", opt));
            }
            catch (Exception) { }

            // series DICOM: clave = SeriesInstanceUID (o carpeta) + tamaño
            var groups = new Dictionary<string, List<string>>();
            var groupInfo = new Dictionary<string, string[]>(); // desc, modality, rows, cols
            int n = 0;
            foreach (var f in files)
            {
                if (++n % 50 == 0) progress("Explorando carpeta... " + n + "/" + files.Count);
                string ext = Path.GetExtension(f);
                string name = Path.GetFileName(f);
                if (MeshExt.Contains(ext))
                {
                    pc.Meshes.Add(new ProjectMesh { Path = f, Name = name, Size = new FileInfo(f).Length, Kind = ClassifyMesh(RelText(root, f)) });
                    continue;
                }
                if (string.Equals(ext, ".iplan", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, BsProjectFile.Extension, StringComparison.OrdinalIgnoreCase)) { pc.Plans.Add(f); continue; }
                if (ImgExt.Contains(ext))
                {
                    long len = 0; try { len = new FileInfo(f).Length; } catch (Exception) { }
                    if (len < 20000) continue; // íconos/miniaturas
                    pc.Images.Add(new ProjectImage { Path = f, Name = name, IsDicom = false, Kind = ClassifyImage(RelText(root, f)) });
                    continue;
                }
                if (SkipExt.Contains(ext) || name.StartsWith(".")) continue;
                try
                {
                    var df = DicomFile.Open(f, FileReadOption.SkipLargeTags);
                    var ds = df.Dataset;
                    if (!ds.Contains(DicomTag.Rows)) continue;
                    string uid = ds.GetSingleValueOrDefault<string>(DicomTag.SeriesInstanceUID, Path.GetDirectoryName(f) ?? "");
                    int rows = ds.GetSingleValueOrDefault<int>(DicomTag.Rows, 0);
                    int cols = ds.GetSingleValueOrDefault<int>(DicomTag.Columns, 0);
                    string key = uid + "|" + rows + "x" + cols;
                    List<string> l;
                    if (!groups.TryGetValue(key, out l)) { l = new List<string>(); groups[key] = l; }
                    l.Add(f);
                    int frames = ds.GetSingleValueOrDefault<int>(DicomTag.NumberOfFrames, 1);
                    if (frames > 1) { for (int k = 0; k < Math.Min(frames, 40); k++) l.Add(f); }
                    if (!groupInfo.ContainsKey(key))
                        groupInfo[key] = new[]
                        {
                            ds.GetSingleValueOrDefault<string>(DicomTag.SeriesDescription, ""),
                            ds.GetSingleValueOrDefault<string>(DicomTag.Modality, ""),
                            ds.GetSingleValueOrDefault<string>(DicomTag.ImageType, "")
                        };
                }
                catch (Exception) { }
            }

            // volumen: la serie con más cortes (>= 20); el resto son imágenes 2D
            string best = null; int bestN = 0;
            foreach (var kv in groups) if (kv.Value.Count > bestN) { bestN = kv.Value.Count; best = kv.Key; }
            if (best != null && bestN >= 20) { pc.HasVolume = true; pc.VolumeFrames = bestN; }
            foreach (var kv in groups)
            {
                if (pc.HasVolume && kv.Key == best) continue;
                if (kv.Value.Count > 12) continue; // serie rara: no es una imagen única
                string first = kv.Value[0];
                var gi = groupInfo[kv.Key];
                string txt = RelText(root, first) + " " + gi[0] + " " + gi[2];
                var kind = ClassifyImage(txt);
                if (kind == ImageKind.Otra && Has(gi[1], "PX")) kind = ImageKind.Panoramica;
                pc.Images.Add(new ProjectImage { Path = first, Name = Path.GetFileName(first) + (gi[0].Length > 0 ? " (" + gi[0] + ")" : ""), IsDicom = true, Kind = kind });
            }
            pc.Images = pc.Images.OrderBy(i => i.Kind).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
            pc.Plans.Sort(StringComparer.OrdinalIgnoreCase);
            // el escaneo principal primero
            pc.Meshes = pc.Meshes.OrderBy(m => m.Kind).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
            return pc;
        }

        static string RelText(string root, string f)
        {
            try { return Path.GetRelativePath(root, f); } catch (Exception) { return f; }
        }
    }
}
