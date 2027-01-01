using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace ImplantPlan
{
    /// <summary>Referencia al volumen CBCT del caso. El DICOM NO se copia dentro del proyecto: solo se guarda dónde está.</summary>
    public sealed class BsVolumeRef
    {
        public string Folder { get; set; } = "";
        public bool IsDemo { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int Depth { get; set; }
        public double VoxelX { get; set; }
        public double VoxelY { get; set; }
        public double VoxelZ { get; set; }
    }

    /// <summary>Una malla guardada dentro del proyecto (en meshes/*.stl).</summary>
    public sealed class BsMesh
    {
        public string Id { get; set; } = "";
        /// <summary>"scan" (escaneo intraoral), "guide" (guía quirúrgica) o "model" (modelo del proyecto).</summary>
        public string Role { get; set; } = "model";
        public string Name { get; set; } = "";
        /// <summary>Tipo de modelo (escaneo, guía, corona, otro); solo informativo.</summary>
        public string Kind { get; set; } = "";
        /// <summary>Ruta original del archivo (informativa).</summary>
        public string SourcePath { get; set; } = "";
        public bool Visible { get; set; } = true;
        /// <summary>Ruta dentro del zip (se completa al guardar).</summary>
        public string File { get; set; } = "";
        public int Triangles { get; set; }
        /// <summary>Transformación rígida aplicada a la malla (matriz de rotación 3×3 por filas y traslación), si está alineada.</summary>
        public double[] Rotation { get; set; }
        public double[] Translation { get; set; }
    }

    /// <summary>Contenido de plan.json de un archivo .bsproj.</summary>
    public sealed class BsProject
    {
        public int FormatVersion { get; set; } = BsProjectFile.CurrentVersion;
        public string App { get; set; } = "Blewsky";
        public string AppVersion { get; set; } = "";
        /// <summary>Módulo en el que se guardó el proyecto (implantes, ortodoncia, ibt, ferulas, protesis, coronas, herramientas).</summary>
        public string Module { get; set; } = "implantes";
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
        public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;
        public BsVolumeRef Volume { get; set; } = new BsVolumeRef();
        /// <summary>Plan del módulo (para Implantes, el mismo contenido que un .iplan: implantes, nervio, arco, paciente, ventanas, curva de la guía, transformación del escaneo).</summary>
        public JsonNode Plan { get; set; }
        public List<BsMesh> Meshes { get; set; } = new List<BsMesh>();
        /// <summary>Segmentaciones de dientes de los escaneos (etapa 4). Los proyectos anteriores no lo traen.</summary>
        public List<BsSegmentation> Segmentations { get; set; } = new List<BsSegmentation>();
        /// <summary>Setup de ortodoncia (movimientos, IPR, attachments, etapas, salida). Los proyectos anteriores no lo traen.</summary>
        public JsonNode Setup { get; set; }
        /// <summary>Trabajo de prótesis removible, con sus mallas. Los proyectos anteriores no lo traen.</summary>
        public JsonNode Denture { get; set; }
        /// <summary>Trabajo de coronas y puentes, con sus mallas.</summary>
        public JsonNode Cad { get; set; }
        public JsonNode Craneo { get; set; }
        public string Notes { get; set; } = "";
    }

    public sealed class BsLoadResult
    {
        public BsProject Project;
        /// <summary>Mallas leídas, por Id.</summary>
        public Dictionary<string, TriMesh> Meshes = new Dictionary<string, TriMesh>();
        /// <summary>Cosas que no se pudieron leer (el resto del proyecto se abre igual).</summary>
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Formato de proyecto de Blewsky (.bsproj): un zip con plan.json (módulo, referencia al DICOM, plan, transformaciones)
    /// y una carpeta meshes/ con cada malla en STL binario. Se puede abrir con cualquier programa de zip.
    /// </summary>
    public static class BsProjectFile
    {
        public const string Extension = ".bsproj";
        public const int CurrentVersion = 1;
        const string PlanEntry = "plan.json";

        static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        static string SafeName(string id)
        {
            var sb = new StringBuilder();
            foreach (char c in id ?? "")
                sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.Length == 0 ? "malla" : sb.ToString();
        }

        /// <summary>Guarda el proyecto. 'meshes' tiene una malla por cada BsMesh.Id. Escribe en un archivo temporal y lo reemplaza al final.</summary>
        public static void Save(string path, BsProject project, IDictionary<string, TriMesh> meshes)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Falta la ruta del archivo.");
            project.FormatVersion = CurrentVersion;
            project.ModifiedUtc = DateTime.UtcNow;

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var bm in project.Meshes)
            {
                TriMesh m;
                if (string.IsNullOrEmpty(bm.Id) || !meshes.TryGetValue(bm.Id, out m) || m == null)
                    throw new InvalidOperationException("Falta la malla \"" + bm.Id + "\" para guardar el proyecto.");
                string name = SafeName(bm.Id), unique = name; int n = 2;
                while (!used.Add(unique)) unique = name + "_" + (n++);
                bm.File = "meshes/" + unique + ".stl";
                bm.Triangles = m.T.Count / 3;
            }

            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    var pe = zip.CreateEntry(PlanEntry, CompressionLevel.Optimal);
                    using (var s = pe.Open())
                    {
                        var bytes = JsonSerializer.SerializeToUtf8Bytes(project, Json);
                        s.Write(bytes, 0, bytes.Length);
                    }
                    var re = zip.CreateEntry("LEEME.txt", CompressionLevel.Optimal);
                    using (var w = new StreamWriter(re.Open(), new UTF8Encoding(false)))
                        w.Write("Proyecto de Blewsky (.bsproj).\r\nEs un archivo zip: plan.json guarda el módulo, la referencia al DICOM, el plan y las transformaciones;\r\n" +
                                "la carpeta meshes contiene cada malla en STL binario (se pueden abrir con cualquier programa 3D).\r\n" +
                                "No es un dispositivo médico certificado. Uso bajo responsabilidad del profesional.\r\n");
                    foreach (var bm in project.Meshes)
                    {
                        var e = zip.CreateEntry(bm.File, CompressionLevel.Optimal);
                        using (var s = e.Open()) MeshTools.WriteStl(s, meshes[bm.Id], bm.Name);
                    }
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                throw;
            }
        }

        /// <summary>Lee un proyecto. Lanza excepción si el archivo no es un .bsproj válido o es de una versión más nueva.</summary>
        public static BsLoadResult Load(string path)
        {
            var res = new BsLoadResult();
            using (var zip = ZipFile.OpenRead(path))
            {
                var pe = zip.GetEntry(PlanEntry);
                if (pe == null) throw new InvalidDataException("El archivo no es un proyecto de Blewsky (falta plan.json).");
                BsProject p;
                using (var s = pe.Open()) p = JsonSerializer.Deserialize<BsProject>(s, Json);
                if (p == null) throw new InvalidDataException("El plan del proyecto está vacío.");
                if (p.FormatVersion > CurrentVersion)
                    throw new InvalidDataException("El proyecto fue creado con una versión más nueva de Blewsky (formato " + p.FormatVersion + "). Actualizá el programa.");
                res.Project = p;
                foreach (var bm in p.Meshes)
                {
                    if (bm == null || string.IsNullOrEmpty(bm.Id)) continue;
                    var e = string.IsNullOrEmpty(bm.File) || !bm.File.StartsWith("meshes/", StringComparison.Ordinal) ? null : zip.GetEntry(bm.File);
                    if (e == null) { res.Warnings.Add("Falta la malla \"" + bm.Name + "\" dentro del proyecto."); continue; }
                    try
                    {
                        byte[] data;
                        using (var s = e.Open())
                        using (var ms = new MemoryStream((int)Math.Min(e.Length, int.MaxValue)))
                        {
                            s.CopyTo(ms);
                            data = ms.ToArray();
                        }
                        res.Meshes[bm.Id] = StlReader.Read(data);
                    }
                    catch (Exception ex) { res.Warnings.Add("No se pudo leer la malla \"" + bm.Name + "\": " + ex.Message); }
                }
            }
            return res;
        }
    }
}
