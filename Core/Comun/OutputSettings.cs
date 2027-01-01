using System;

namespace ImplantPlan
{
    public enum LabelMode { Bajorrelieve, Relieve }

    /// <summary>Opciones de los modelos que se exportan por etapa.</summary>
    public sealed class OutputSettings
    {
        public string PatientLabel { get; set; } = "";
        public bool Label { get; set; } = true;
        public LabelMode LabelMode { get; set; } = LabelMode.Bajorrelieve;
        public bool FlatBase { get; set; } = true;
        public double BaseThicknessMm { get; set; } = 3.0;
        public bool Hollow { get; set; } = false;
        public double WallMm { get; set; } = 2.0;
        public bool TrimLine { get; set; } = true;
        public double TrimOffsetMm { get; set; } = 1.0;
        public bool IncludeAttachments { get; set; } = true;
        public bool DeformGum { get; set; } = true;
        public double VoxelMm { get; set; } = 0.2;
        /// <summary>true = une todo en un solo sólido por vóxeles (lento, necesario para vaciar y restar la etiqueta); false = junta las piezas sin unir (rápido, para mirar).</summary>
        public bool Unite { get; set; } = true;
    }
}
