using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ImplantPlan;

static class Pruebas
{
    static int fallas, total;

    static void Caso(string nombre, Func<bool> prueba)
    {
        total++;
        try { if (prueba()) return; Console.WriteLine("FALLA: " + nombre); }
        catch (Exception ex) { Console.WriteLine("FALLA: " + nombre + " -> " + ex.Message); }
        fallas++;
    }

    static bool Cerca(double a, double b, double tol) { return Math.Abs(a - b) <= tol; }

    /// <summary>Superficie con un muñón de 4 mm de alto y línea de terminación a radio 3,5.</summary>
    static TriMesh Munon()
    {
        var m = new TriMesh(); const int N = 80;
        for (int j = 0; j <= N; j++) for (int i = 0; i <= N; i++)
        {
            float x = i * 0.2f - 8, y = j * 0.2f - 8, d = (float)Math.Sqrt(x * x + y * y);
            m.V.Add(new Vector3(x, y, d < 2.5f ? 4 : d < 3.5f ? 4 * (3.5f - d) : 0));
        }
        for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) { int a = j * (N + 1) + i; m.T.AddRange(new[] { a, a + 1, a + N + 2, a, a + N + 2, a + N + 1 }); }
        return m;
    }

    static int Main()
    {
        Caso("cefalometría: SNA, SNB y ANB", () =>
        {
            var r = Craneo.Measure(new Dictionary<string, Vector2> { { "S", new(0, 0) }, { "N", new(70, 0) }, { "A", new(63, 50) }, { "B", new(58, 80) } });
            return Cerca(r["SNA"], 82.0, 0.1) && Cerca(r["SNB"], 81.5, 0.1) && Cerca(r["ANB"], 0.6, 0.1);
        });
        Caso("vía aérea: área mínima en el estrechamiento", () =>
        {
            var v = new Volume(60, 60, 60, 1, 1, 1);
            for (int k = 5; k < 55; k++) for (int j = 0; j < 60; j++) for (int i = 0; i < 60; i++)
            {
                double r = k > 25 && k < 32 ? 4 : 8;
                if ((i - 30) * (i - 30) + (j - 30) * (j - 30) < r * r) v.Data[i + 60 * (j + 60 * k)] = -1000;
            }
            var a = Craneo.Airway(Craneo.Grow(v, short.MinValue, -400, new[] { (30, 30, 10, 1) }, new List<(int, int, int)>(), 4, 0, 59));
            return Cerca(a.MinAreaMm2, 45, 5) && Cerca(a.VolumeCm3, 8.76, 0.3) && !a.Leaks;
        });
        Caso("contactos: penetración negativa y separación positiva", () =>
        {
            var probe = new TriMesh(); probe.V.Add(new(3.8f, 3.8f, 3.8f)); probe.V.Add(new(4.5f, 4.5f, 4.5f));
            var d = CrownCad.Distances(probe, CrownCad.Surface(Ibt.Box(Vector3.Zero, new(4, 4, 4))));
            return Cerca(d[0], -0.346, 0.01) && Cerca(d[1], 0.866, 0.01);
        });
        Caso("centro de resistencia: el pivote no se mueve", () =>
        {
            var f = new ToothFrame { Mesial = Vector3.UnitX, Vestibular = Vector3.UnitY, Long = Vector3.UnitZ, PivotDepth = 10 };
            var p = Vector3.Transform(new(0, 0, -10), ToothMotion.Matrix(f, new ToothMove { Tip = 20 }));
            return Vector3.Distance(p, new(0, 0, -10)) < 0.001f;
        });
        Caso("margen automático en un muñón", () =>
        {
            var l = CrownCad.AutoMargin(Munon(), new(0, 0, 4), Vector3.UnitZ);
            return l != null && l.Count >= 18 && Cerca(l.Average(p => Math.Sqrt(p.X * p.X + p.Y * p.Y)), 3.5, 0.3) && Cerca(l.Average(p => p.Z), 0, 0.3);
        });
        Caso("corona: apoya en el margen y deja lugar al muñón", () =>
        {
            var u = new CrownUnit { Kind = UnitKind.Munon };
            for (int i = 0; i < 12; i++) { double a = 2 * Math.PI * i / 12; u.Points.Add(new((float)(4 * Math.Cos(a)), (float)(4 * Math.Sin(a)), 0)); }
            var r = CrownCad.Build(Munon(), new[] { u }, new CrownParams { Voxel = 0.2 }, 16);
            return r.V.Min(v => v.Z) > -0.3f && r.V.Where(v => v.X * v.X + v.Y * v.Y < 1).Min(v => v.Z) > 3.9f;
        });
        Caso("catálogo CSV: exige la fuente", () =>
        {
            var errores = new List<string>();
            var l = CatalogCsv.Parse(new[] { "A;B;3,5 4;8 10;si;catálogo", "A;C;3.5;8;no;" }, errores);
            return l.Count == 1 && errores.Count == 1 && l[0].Diameters.Length == 2;
        });
        Caso("impresión: apoya en cero", () =>
            Cerca(PrintPrep.Prepare(Ibt.Box(new(0, 0, 10), new(8, 8, 14)), new PrintProfile { Supports = true }).V.Min(v => v.Z), 0, 0.001));
        Caso("limpieza de segmentación: borra islas", () =>
        {
            var g = Munon(); var l = new int[g.V.Count];
            for (int j = 0; j <= 80; j++) for (int i = 0; i <= 30; i++) l[j * 81 + i] = 1;
            l[40 * 81 + 60] = 1;
            return SegmentCleanup.Clean(g, l)[40 * 81 + 60] == 0;
        });

        Caso("cancelar interrumpe un cálculo largo", () =>
        {
            Cancelacion.Pedida = true;
            try { MeshOps.Offset(Ibt.Box(Vector3.Zero, Vector3.One), 0.5); return false; }
            catch (OperationCanceledException) { return true; }
            finally { Cancelacion.Pedida = false; }
        });

        Caso("seguridad: avisa cerca del nervio y no avisa lejos", () =>
        {
            var imp = new[] { (new Vector3(0, 0, 10), Vector3.Zero, 4.0) };
            return Seguridad.Revisar(imp, new[] { new Vector3(-5, 3, 0), new Vector3(5, 3, 0) }).Count == 1
                && Seguridad.Revisar(imp, new[] { new Vector3(-5, 8, 0), new Vector3(5, 8, 0) }).Count == 0;
        });

        Caso("pacientes: sin repetidos y búsqueda por nombre", () =>
        {
            var l = new List<ImplantPlan.Caso>();
            Casos.Registrar(l, new ImplantPlan.Caso { Ruta = "a.bsproj", Paciente = "Ana" });
            Casos.Registrar(l, new ImplantPlan.Caso { Ruta = "b.bsproj", Paciente = "Beto" });
            Casos.Registrar(l, new ImplantPlan.Caso { Ruta = "A.bsproj", Paciente = "Ana María" });
            return l.Count == 2 && Casos.Buscar(l, "ana").Count == 1;
        });

        Caso("hueso: avisa del seno y no avisa en hueso denso", () =>
        {
            var imp = new[] { (new Vector3(0, 0, 0), new Vector3(0, 0, 10), 4.0) };
            return Hueso.Revisar(p => 700f, imp).Count == 0 && Hueso.Revisar(p => p.Z > 10.5f ? -1000f : 700f, imp).Count == 1;
        });

        Caso("ángulo entre implantes: avisa con 40° y no con 10°", () =>
        {
            Func<double, List<string>> revisar = g => Seguridad.Revisar(new[] {
                (Vector3.Zero, new Vector3(0, 0, -10), 4.0),
                (new Vector3(10, 0, 0), new Vector3(10 + (float)(10 * Math.Sin(g * Math.PI / 180)), 0, -(float)(10 * Math.Cos(g * Math.PI / 180))), 4.0) }, new List<Vector3>());
            return revisar(40).Count == 1 && revisar(10).Count == 0;
        });
        Caso("pin de fijación: agrega el tope y deja libre el orificio", () =>
        {
            var g = PinFijacion.Agregar(Ibt.Box(new(-6, -6, 0), new(6, 6, 3)), new(0, 0, 3), -Vector3.UnitZ, 2, 4, 0.2);
            return g.V.Max(v => v.Z) > 6.5f && g.V.Min(v => (float)Math.Sqrt(v.X * v.X + v.Y * v.Y)) > 0.8f;
        });

        Caso("scan body: recupera la posición y el eje", () =>
        {
            var lib = new TriMesh();
            for (int k = 0; k <= 20; k++) for (int i = 0; i < 40; i++)
            {
                double g = 2 * Math.PI * i / 40, r = i < 8 ? 1.4 : 2;
                lib.V.Add(new((float)(r * Math.Cos(g)), (float)(r * Math.Sin(g)), k * 0.4f));
            }
            var scan = new TriMesh(); var move = new Vector3(10, 5, 3);
            scan.V.AddRange(lib.V.Select(v => v + move));
            var pts = new[] { lib.V[0], lib.V[410], lib.V[830] };
            double err;
            var t = ScanBody.Registrar(lib, scan, pts, pts.Select(p => p + move + new Vector3(0.1f, 0, 0)).ToList(), out err);
            double tx, ty; bool inf;
            ScanBody.Inclinacion(t.Apply(-Vector3.UnitZ) - t.Apply(Vector3.Zero), out tx, out ty, out inf);
            return Vector3.Distance(t.Apply(Vector3.Zero), move) < 0.15f && err < 0.15 && inf && Math.Abs(tx) < 2 && Math.Abs(ty) < 2;
        });

        Caso("sugerencia: respeta el nervio y el ancho del diente", () =>
        {
            var r = Sugerencia.Medidas(p => 700f, Vector3.Zero, -Vector3.UnitZ, new[] { 3.5, 4.0, 6.0 }, new[] { 8.0, 10.0, 13.0 },
                new List<(Vector3, Vector3, double)>(), new[] { new Vector3(-5, 0, -14), new Vector3(5, 0, -14) }, 7);
            return r.Count > 0 && r[0].Diametro == 4.0 && r[0].Largo == 10.0;
        });

        Caso("desprogramador: suma la plataforma hacia oclusal", () =>
        {
            var m = Desprogramador.Agregar(Ibt.Box(new(-15, -10, 0), new(15, 10, 2)), new(0, 8, 2), Vector3.UnitZ, Vector3.UnitY, 10, 6, 2, 0);
            return Cerca(m.V.Max(v => v.Z), 4, 0.3) && m.V.Where(v => v.Z > 3).All(v => Math.Abs(v.X) < 5.4f && v.Y > 2.5f);
        });

        Caso("alambre: nivela las ranuras y compensa un diente hundido", () =>
        {
            var teeth = new List<SetupTooth>(); var br = new List<BracketPlacement>();
            for (int i = 0; i < 8; i++)
            {
                float x = -24.5f + i * 7, y = 30 - x * x / 30;
                if (i == 3) y -= 1;
                var c = new Vector3(x, y, 5 + (i % 2) * 0.5f);
                var outward = Vector3.Normalize(new Vector3(x / 15, 1, 0));
                teeth.Add(new SetupTooth { Fdi = i + 1, MdWidth = 6, Tip = c + Vector3.UnitZ * 4, MarginCenter = c - Vector3.UnitZ * 4,
                    Solid = Ibt.Box(c - new Vector3(3, 3, 4), c + new Vector3(3, 3, 4)),
                    Frame = new ToothFrame { Center = c, Mesial = Vector3.Normalize(Vector3.Cross(outward, Vector3.UnitZ)), Vestibular = outward, Long = Vector3.UnitZ } });
                br.Add(new BracketPlacement { Fdi = i + 1 });
            }
            double max;
            var w = Alambre.Alinear(teeth, br, Vector3.UnitZ, Vector3.UnitY, out max);
            return w.Count == 8 && w.Max(p => p.Z) - w.Min(p => p.Z) < 0.1f && br[3].Separacion > br[2].Separacion + 0.3;
        });

        Caso("distancia entre segmentos: cruzados, paralelos y de largo cero", () =>
            Cerca(Seguridad.Distancia(new(-1, 0, 0), new(1, 0, 0), new(0, -1, 2), new(0, 1, 2)), 2, 0.001)
            && Cerca(Seguridad.Distancia(Vector3.Zero, new(10, 0, 0), new(12, 0, 0), new(20, 0, 0)), 2, 0.001)
            && Cerca(Seguridad.Distancia(Vector3.Zero, Vector3.Zero, new(3, 4, 0), new(3, 4, 0)), 5, 0.001));
        Caso("eje del implante: ida y vuelta en los dos maxilares", () =>
        {
            foreach (var eje in new[] { new Vector3(0.2f, -0.1f, 1), new Vector3(-0.3f, 0.25f, -1) })
            {
                double tx, ty; bool inferior;
                ScanBody.Inclinacion(eje, out tx, out ty, out inferior);
                // la misma fórmula que usa el implante para su eje
                var d = Vector3.Normalize(new((float)Math.Tan(ty * Math.PI / 180), (float)Math.Tan(tx * Math.PI / 180), inferior ? -1 : 1));
                if (Vector3.Distance(d, Vector3.Normalize(eje)) > 0.001f) return false;
            }
            return true;
        });
        Caso("seguridad: sin implantes o con el nervio de un solo punto no hay avisos ni errores", () =>
        {
            var ninguno = new List<(Vector3, Vector3, double)>();
            var uno = new List<(Vector3, Vector3, double)> { (Vector3.Zero, new(0, 0, 10), 4.0) };
            return Seguridad.Revisar(ninguno, new List<Vector3>()).Count == 0 && Seguridad.Revisar(uno, new[] { Vector3.Zero }).Count == 0;
        });
        Caso("catálogo CSV: líneas vacías, comentarios y medidas imposibles", () =>
        {
            var errores = new List<string>();
            var l = CatalogCsv.Parse(new[] { "", "# nota", "marca;modelo;diametros;largos;conico;fuente", "A", "A;B;99;8;no;x", "A;B;4;-1;no;x" }, errores);
            return l.Count == 0 && errores.Count == 3;
        });
        Caso("sugerencia: diente muy angosto no propone nada", () =>
            Sugerencia.Medidas(p => 700f, Vector3.Zero, -Vector3.UnitZ, new[] { 3.5 }, new[] { 8.0 },
                new List<(Vector3, Vector3, double)>(), new List<Vector3>(), 4).Count == 0);

        Caso("guardado: el caso se reabre con el plan, los trabajos y las mallas", () =>
        {
            var ruta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "prueba_" + Guid.NewGuid().ToString("N") + ".bsproj");
            var p = new BsProject();
            p.Plan = System.Text.Json.Nodes.JsonNode.Parse("{\"x\":1.5,\"nombre\":\"Muñoz\"}");
            p.Denture = System.Text.Json.Nodes.JsonNode.Parse("{\"a\":1}");
            p.Cad = System.Text.Json.Nodes.JsonNode.Parse("{\"b\":2}");
            p.Craneo = System.Text.Json.Nodes.JsonNode.Parse("{\"c\":3}");
            p.Meshes.Add(new BsMesh { Id = "guide", Role = "guide", Name = "Guía" });
            var malla = Ibt.Box(new(-1.5f, 0, 2), new(3, 4, 5));
            try
            {
                BsProjectFile.Save(ruta, p, new Dictionary<string, TriMesh> { { "guide", malla } });
                var r = BsProjectFile.Load(ruta);
                var m = r.Meshes["guide"];
                return r.Project.Plan.ToJsonString() == p.Plan.ToJsonString() && r.Project.Denture != null && r.Project.Cad != null && r.Project.Craneo != null
                    && m.T.Count == malla.T.Count && Cerca(m.V.Min(v => v.X), -1.5, 0.001) && Cerca(m.V.Max(v => v.Z), 5, 0.001);
            }
            finally { System.IO.File.Delete(ruta); }
        });
        Caso("mensajes: explica el archivo faltante y respeta los propios", () =>
            Mensajes.Explicar(new System.IO.FileNotFoundException()).StartsWith("No se encontró")
            && Mensajes.Explicar(new InvalidOperationException("Abrí el reborde.")) == "Abrí el reborde.");

        Caso("archivo dañado: STL vacío", () => Archivos.Seguro(".stl", new byte[0], ScanReader.Read));
        Caso("archivo dañado: STL cortado", () => Archivos.Seguro(".stl", Archivos.Stl(100, 3), ScanReader.Read));
        Caso("archivo dañado: STL que declara millones de triángulos", () => Archivos.Seguro(".stl", Archivos.Stl(uint.MaxValue, 1), ScanReader.Read));
        Caso("archivo dañado: STL con números no válidos", () => Archivos.Seguro(".stl", Archivos.Stl(2, 2, float.NaN), ScanReader.Read));
        Caso("archivo dañado: OBJ con índices fuera de rango", () => Archivos.Seguro(".obj", Archivos.Texto("v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 9\n"), ScanReader.Read));
        Caso("archivo dañado: PLY con índices fuera de rango", () => Archivos.Seguro(".ply", Archivos.Texto("ply\nformat ascii 1.0\nelement vertex 1\nproperty float x\nproperty float y\nproperty float z\nelement face 1\nproperty list uchar int vertex_indices\nend_header\n0 0 0\n3 0 5 7\n"), ScanReader.Read));
        Caso("archivo dañado: OBJ facial dañado", () => Archivos.Seguro(".obj", Archivos.Texto("v 0 0\nf 1 2 3\n"), r => TexturedMesh.Load(r).Mesh));
        Caso("archivo dañado: PLY facial sin cabecera", () => Archivos.Seguro(".ply", Archivos.Texto("cualquier cosa"), r => { bool p; return PlyTexture.Load(r, out p).Mesh; }));

        Console.WriteLine((total - fallas) + " de " + total + " pruebas correctas.");
        return fallas == 0 ? 0 : 1;
    }
}
