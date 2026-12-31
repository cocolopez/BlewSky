using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace ImplantPlan
{
    public partial class MainWindow
    {
        ComunicacionWindow comWin;

        static string Table(string title, string header, IEnumerable<string> rows)
        {
            var list = rows.ToList();
            return list.Count == 0 ? "" : "# " + title + "\n" + header + "\n" + string.Join("\n", list) + "\n";
        }

        static string N(double v) { return v.ToString("0.##"); }

        string ImplantTable()
        {
            var plan = BuildPlan();
            return Table("Implantes", "N.º | Modelo | Diámetro x largo (mm) | Manguito", plan.Implants.Where(i => i.Model != ModeloEndo).Select((i, n) =>
                (n + 1) + " | " + i.Model + " | " + N(i.Dia) + " x " + N(i.Len) + " | " + i.SleeveName));
        }

        string OrthoTable()
        {
            var moves = orthoCase?.Setup?.Moves;
            if (moves == null) return "";
            return Table("Ortodoncia: movimientos", "Pieza | Valores distintos de cero", moves.OrderBy(m => m.Key).Select(m =>
            {
                var values = JsonSerializer.SerializeToNode(m.Value).AsObject()
                    .Where(p => p.Value is JsonValue j && j.TryGetValue(out double d) && Math.Abs(d) > 0.001)
                    .Select(p => p.Key + " " + N(p.Value.GetValue<double>()));
                return m.Key + " | " + string.Join(", ", values);
            }).Where(row => !row.EndsWith("| ")));
        }

        string IbtTable()
        {
            var brackets = orthoCase?.Setup?.Brackets;
            if (brackets == null) return "";
            return Table("Cementado indirecto", "Pieza | Bracket | Altura | Angulación | Cara", brackets.OrderBy(b => b.Fdi).Select(b =>
                b.Fdi + " | " + b.Type.Nombre + " | " + N(b.Height) + " | " + N(b.Angulation) + " | " + (b.Lingual ? "lingual" : "vestibular")));
        }

        string DentureTable()
        {
            var work = dentureWin != null ? dentureWin.Capture() : dentureWork;
            var adjust = work?["Adjust"]?.AsObject();
            if (adjust == null) return "";
            return Table("Prótesis removible", "Pieza | Mesial | Vestibular | Oclusal | Rotación", adjust.Select(a =>
                a.Key + " | " + string.Join(" | ", a.Value.AsArray().Select(v => N(v.GetValue<double>())))));
        }

        string CadTable()
        {
            var work = cadWin != null ? cadWin.Capture() : cadWork;
            var units = work?["Units"]?.AsArray();
            if (units == null) return "";
            var kinds = new[] { "Muñón", "Póntico", "Implante" };
            return Table("Coronas y puentes", "Unidad | Tipo | Altura (mm)", units.Select((u, i) =>
                (i + 1) + " | " + kinds[u["Kind"].GetValue<int>()] + " | " + N(u["Values"][6].GetValue<double>())));
        }

        /// <summary>Medidas cefalométricas: de la ventana abierta o, si no, del trabajo guardado.</summary>
        string CefaloTexto()
        {
            if (craneoWin != null) return craneoWin.Report();
            if (vol == null || craneoWork == null) return "";
            try
            {
                var hidden = new CraneoWindow(vol);
                hidden.Restore(craneoWork);
                var text = hidden.Report();
                hidden.Close();
                return text;
            }
            catch (Exception ex) { ErrorLog.Add(ex, "Cefalometría en el informe"); return ""; }
        }

        Dictionary<string, string> CamposInforme()
        {
            return new Dictionary<string, string>
            {
                { "paciente", patient?.Name ?? "" }, { "documento", patient?.Document ?? "" }, { "profesional", patient?.Professional ?? "" },
                { "consultorio", patient?.Clinic ?? "" }, { "fecha", DateTime.Today.ToString("dd/MM/yyyy") },
                { "implantes", ImplantTable() }, { "ortodoncia", OrthoTable() }, { "ibt", IbtTable() },
                { "protesis", DentureTable() }, { "coronas", CadTable() },
                { "cefalometria", CefaloTexto() }
            };
        }

        void Comunicacion_Click(object sender, RoutedEventArgs e)
        {
            if (comWin != null) { comWin.Activate(); return; }
            comWin = new ComunicacionWindow(CamposInforme, patient?.LogoPath) { Owner = this };
            comWin.Closed += (s, a) => comWin = null;
            comWin.Show();
        }
    }
}
