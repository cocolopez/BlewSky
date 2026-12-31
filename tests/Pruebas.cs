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

        Console.WriteLine((total - fallas) + " de " + total + " pruebas correctas.");
        return fallas == 0 ? 0 : 1;
    }
}
