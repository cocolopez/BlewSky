using System;
using System.Windows.Media.Media3D;

namespace ImplantPlan
{
    public sealed class ImplantItem
    {
        public double Dia = 4.1, Len = 10;
        public double TiltX, TiltY;           // grados: inclinación en plano sagital (X) y coronal (Y)
        public bool Inferior = true;          // mandíbula: el ápice apunta hacia abajo
        public Point3D Head;                  // plataforma del implante (mm)
        public string Model = "Genérico – Cilíndrico";
        public bool Tapered;                  // cuerpo cónico
        public double ApexRatio = 0.75;       // diámetro ápice / plataforma
        public double SleeveDia;              // diámetro interno del manguito (0 = automático)
        public double CrownMD = 7, CrownVL = 8, CrownH = 10;   // diente virtual: mesiodistal, vestíbulo-lingual, altura desde la plataforma
        public string SleeveName = "Automático (diámetro del implante + 0,6)";
        public double SleeveInner, SleeveOuter, SleeveHeight;   // manguito elegido de la biblioteca (0 = automático)

        public double RIn { get { return SleeveInner > 0 ? SleeveInner / 2 : (SleeveDia > 0 ? SleeveDia / 2 : Dia / 2 + 0.3); } }
        public double ROut { get { return SleeveOuter > 0 ? SleeveOuter / 2 : RIn + 1.3; } }
        public double SleeveH { get { return SleeveHeight > 0 ? SleeveHeight : 6; } }

        public ImplantItem Clone() { return (ImplantItem)MemberwiseClone(); }

        /// <summary>Dirección cabeza → ápice (unitaria).</summary>
        public Vector3D Dir
        {
            get
            {
                double s = Inferior ? -1 : 1;
                var v = new Vector3D(Math.Tan(TiltY * Math.PI / 180.0), Math.Tan(TiltX * Math.PI / 180.0), s);
                v.Normalize();
                return v;
            }
        }

        public Point3D Apex { get { return Head + Dir * Len; } }

        public override string ToString()
        {
            return Model + " Ø" + Dia.ToString("0.0#") + " × " + Len.ToString("0.#") + " mm";
        }
    }

    /// <summary>Datos que salen en el informe PDF y se guardan en el plan.</summary>
    public sealed class PatientInfo
    {
        public string Name { get; set; } = "";
        public string Document { get; set; } = "";
        public string Professional { get; set; } = "";
        public string License { get; set; } = "";
        public string Clinic { get; set; } = "";
        public string LogoPath { get; set; } = "";
        public string Notes { get; set; } = "";
    }

    /// <summary>Ventana de inspección: abertura cilíndrica en la guía, según la normal de la superficie en el punto elegido.</summary>
    public sealed class GuideWindow
    {
        public Point3D P;
        public Vector3D N;
        public double R = 3;
    }

    /// <summary>Texto grabado en la guía (máscara rasterizada del texto).</summary>
    public sealed class GuideText
    {
        public string Text;
        public Point3D P;
        public Vector3D N;
        public bool[,] Mask;      // [columna, fila]
        public double PxMm;       // tamaño de cada píxel de la máscara en mm
    }

    public static class Geo
    {
        static double Dot(Vector3D a, Vector3D b) { return Vector3D.DotProduct(a, b); }
        static double Cl(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }

        /// <summary>Distancia mínima entre dos segmentos (Ericson).</summary>
        public static double SegSeg(Point3D P1, Point3D Q1, Point3D P2, Point3D Q2)
        {
            Vector3D p1 = new Vector3D(P1.X, P1.Y, P1.Z), q1 = new Vector3D(Q1.X, Q1.Y, Q1.Z);
            Vector3D p2 = new Vector3D(P2.X, P2.Y, P2.Z), q2 = new Vector3D(Q2.X, Q2.Y, Q2.Z);
            Vector3D d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            double a = Dot(d1, d1), e = Dot(d2, d2), f = Dot(d2, r);
            double s, t;
            const double eps = 1e-9;
            if (a <= eps && e <= eps) { s = 0; t = 0; }
            else if (a <= eps) { s = 0; t = Cl(f / e); }
            else
            {
                double c = Dot(d1, r);
                if (e <= eps) { t = 0; s = Cl(-c / a); }
                else
                {
                    double b = Dot(d1, d2);
                    double denom = a * e - b * b;
                    s = denom > eps ? Cl((b * f - c * e) / denom) : 0;
                    t = (b * s + f) / e;
                    if (t < 0) { t = 0; s = Cl(-c / a); }
                    else if (t > 1) { t = 1; s = Cl((b - c) / a); }
                }
            }
            Vector3D c1 = p1 + d1 * s, c2 = p2 + d2 * t;
            return (c1 - c2).Length;
        }

        /// <summary>Distancia entre el borde del implante y el borde del conducto (mm).</summary>
        public static double ImplantToNerve(ImplantItem im, System.Collections.Generic.List<Point3D> nerve, double nerveDia)
        {
            double best = double.MaxValue;
            if (nerve.Count == 1) best = SegSeg(im.Head, im.Apex, nerve[0], nerve[0]);
            for (int i = 0; i + 1 < nerve.Count; i++)
            {
                double d = SegSeg(im.Head, im.Apex, nerve[i], nerve[i + 1]);
                if (d < best) best = d;
            }
            return best - im.Dia / 2 - nerveDia / 2;
        }

        public static double ImplantToImplant(ImplantItem a, ImplantItem b)
        {
            return SegSeg(a.Head, a.Apex, b.Head, b.Apex) - (a.Dia + b.Dia) / 2;
        }

        public static double DistPointSeg2D(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay;
            double l2 = dx * dx + dy * dy;
            double t = l2 < 1e-12 ? 0 : Cl(((px - ax) * dx + (py - ay) * dy) / l2);
            double cx = ax + dx * t, cy = ay + dy * t;
            return Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
        }
    }
}
