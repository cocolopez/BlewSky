using System;
using System.Numerics;

namespace ImplantPlan
{
    public enum GuideType { Dentosoportada, Mucosoportada, Osteosoportada }

    /// <summary>
    /// Parámetros de una guía quirúrgica según su tipo de apoyo. Son valores de partida razonables que el usuario puede cambiar
    /// (espesor y umbral siguen siendo editables en la pantalla). Ningún valor sale de un fabricante.
    /// </summary>
    public sealed class GuideParams
    {
        public GuideType Type = GuideType.Dentosoportada;
        /// <summary>Espesor de la cáscara (mm).</summary>
        public double Thickness = 3.0;
        /// <summary>Holgura entre la superficie de apoyo y la guía (mm).</summary>
        public double Offset = 0.2;
        /// <summary>Cobertura: cuánto se extiende la guía alrededor de los implantes (mm).</summary>
        public double Coverage = 12.0;
        /// <summary>Umbral (HU) de la superficie de apoyo cuando se calcula desde el volumen.</summary>
        public double Threshold = 300;
        /// <summary>true = si hay un escaneo alineado, la guía se apoya en él.</summary>
        public bool UseScan = true;
        /// <summary>Plano de reducción ósea (se ignora lo que queda del otro lado del plano al buscar la superficie de apoyo).</summary>
        public ReductionPlane? Reduction;

        public string Description
        {
            get
            {
                switch (Type)
                {
                    case GuideType.Mucosoportada: return "Se apoya en la mucosa (zonas sin dientes). Más cobertura y espesor; el apoyo viene del escaneo de la encía o de la superficie blanda del volumen.";
                    case GuideType.Osteosoportada: return "Se apoya directo sobre el hueso con colgajo. Cobertura chica y apoyo desde el volumen (hueso).";
                    default: return "Se apoya en los dientes. Usa el escaneo intraoral alineado; sin escaneo, toma los dientes del volumen.";
                }
            }
        }

        public static GuideParams For(GuideType t)
        {
            var p = new GuideParams { Type = t };
            switch (t)
            {
                case GuideType.Mucosoportada:
                    p.Thickness = 3.5; p.Offset = 0.25; p.Coverage = 15; p.Threshold = -300; p.UseScan = true; break;
                case GuideType.Osteosoportada:
                    p.Thickness = 3.0; p.Offset = 0.30; p.Coverage = 9; p.Threshold = 300; p.UseScan = false; break;
                default:
                    p.Thickness = 3.0; p.Offset = 0.15; p.Coverage = 14; p.Threshold = 1000; p.UseScan = true; break;
            }
            return p;
        }
    }

    /// <summary>Plano de reducción ósea. 'Normal' apunta hacia el hueso que se CONSERVA; lo que queda del otro lado se reduce.</summary>
    public struct ReductionPlane
    {
        public Vector3 Point, Normal;

        public ReductionPlane(Vector3 point, Vector3 normalTowardKept)
        {
            Point = point;
            Normal = Vector3.Normalize(normalTowardKept);
        }

        /// <summary>Distancia con signo (mm): positiva del lado que se conserva.</summary>
        public float SignedDistance(Vector3 p) { return Vector3.Dot(p - Point, Normal); }

        /// <summary>true si el punto está del lado que se reduce (se considera ya sin hueso).</summary>
        public bool IsRemoved(Vector3 p) { return SignedDistance(p) < 0; }

        /// <summary>Plano a la altura z, inclinado tiltXDeg (sagital) y tiltYDeg (coronal) respecto de la horizontal. keepBelow = se conserva lo de abajo (mandíbula).</summary>
        public static ReductionPlane FromHeight(Vector3 point, double tiltXDeg, double tiltYDeg, bool keepBelow)
        {
            var n = new Vector3((float)Math.Tan(tiltYDeg * Math.PI / 180.0), (float)Math.Tan(tiltXDeg * Math.PI / 180.0), 1f);
            n = Vector3.Normalize(n);
            if (keepBelow) n = -n;
            return new ReductionPlane(point, n);
        }
    }
}
