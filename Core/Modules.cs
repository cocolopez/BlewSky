using System;
using System.Collections.Generic;
using System.Linq;

namespace ImplantPlan
{
    /// <summary>Un módulo del programa: cambia las pestañas, paneles y herramientas visibles.</summary>
    public sealed class ModuleInfo
    {
        public string Id;
        public string Name;
        /// <summary>false = todavía no está hecho: se muestra "Próximamente".</summary>
        public bool Available;
        public string Summary;
        public string[] Planned;
    }

    public static class Modules
    {
        public const string Implantes = "implantes";
        public const string Ortodoncia = "ortodoncia";
        public const string Ibt = "ibt";
        public const string Ferulas = "ferulas";
        public const string Protesis = "protesis";
        public const string Coronas = "coronas";
        public const string Herramientas = "herramientas";

        public static readonly IReadOnlyList<ModuleInfo> All = new List<ModuleInfo>
        {
            new ModuleInfo { Id = Implantes, Name = "Implantes", Available = true,
                Summary = "Planificación de implantes, nervio, ventanas y guía quirúrgica sobre CBCT." },
            new ModuleInfo { Id = Ortodoncia, Name = "Ortodoncia",
                Summary = "Setup de ortodoncia y alineadores sobre escaneos intraorales.",
                Planned = new[] { "Análisis: Bolton, espacio disponible y requerido, overjet y overbite", "Setup con movimiento de cada diente y desgaste interproximal (IPR)", "Attachments y etapas con velocidad máxima por alineador", "Modelos STL por etapa y retenedores" } },
            new ModuleInfo { Id = Ibt, Name = "IBT",
                Summary = "Cementado indirecto de brackets con cubeta de transferencia.",
                Planned = new[] { "Biblioteca de brackets propia (STL + prescripción)", "Colocación sobre cada diente con altura, angulación y rotación", "Cubeta de transferencia lista para imprimir" } },
            new ModuleInfo { Id = Ferulas, Name = "Férulas", Available = true,
                Summary = "Férulas oclusales y placas a partir de escaneos de las arcadas (solo mallas, no necesita CBCT).",
                Planned = new[] { "Importar la arcada superior o inferior (STL) y la opuesta", "Límite de la férula dibujado con una curva sobre la malla; borde recto o festoneado", "Dirección de inserción con mapa de socavados en colores y blockout automático", "Cáscara con espesor mínimo y holgura ajustables", "Superficie oclusal plana, con rampas caninas simples o con indentaciones del antagonista", "Dimensión vertical (apertura y giro sobre una bisagra aproximada) y mapa de contactos", "Exportar STL y vista previa 3D" } },
            new ModuleInfo { Id = Protesis, Name = "Prótesis removible",
                Summary = "Enfilado de dientes y base de prótesis removible.",
                Planned = new[] { "Plano oclusal y curva de arco", "Enfilado automático sobre la curva con ajuste por diente", "Base con límite periférico y espesor", "Copia de prótesis" } },
            new ModuleInfo { Id = Coronas, Name = "Coronas",
                Summary = "Diseño de coronas y puentes sobre muñones y pilares.",
                Planned = new[] { "Línea de terminación editable y eje de inserción", "Corona desde biblioteca de dientes con cemento y contactos", "Puentes con conectores", "Coronas sobre implantes con scan body" } },
            new ModuleInfo { Id = Herramientas, Name = "Herramientas", Available = true,
                Summary = "Edición de mallas STL: sirve para cualquier modelo o escaneo cargado.",
                Planned = new[] { "Reparar escaneo en un paso (agujeros, islas, normales coherentes, suavizado)", "Recortar con un plano o con una curva dibujada sobre la malla y cerrar la base", "Quitar brackets y attachments de un escaneo y rellenar la superficie", "Reducir triángulos", "Vaciar con pared, drenajes y relleno interno (panal, triángulos o retícula)", "Unir mallas (simple o booleana) y exportar STL", "Segmentar dientes del escaneo (semillas, curvatura, pincel, margen gingival, medidas y numeración FDI)", "Deshacer y rehacer, con conteo de triángulos y estado hermético" } }
        };

        public static ModuleInfo Get(string id)
        {
            return All.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
        }
    }
}
