using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ImplantPlan
{
    /// <summary>Ejes locales de un diente: mesial (hacia la línea media por la arcada), vestibular (hacia afuera de la arcada) y largo (del cuello hacia la punta).</summary>
    public sealed class ToothFrame
    {
        public Vector3 Center, Mesial, Vestibular, Long;
        /// <summary>Distancia (mm) del centro de la corona hacia la raíz donde está el centro de los giros.</summary>
        public float PivotDepth;

        public ToothFrame Clone() { return new ToothFrame { Center = Center, Mesial = Mesial, Vestibular = Vestibular, Long = Long, PivotDepth = PivotDepth }; }

        /// <summary>Marco a partir de las medidas del diente. El lado mesial se decide por el cuadrante FDI y la derecha del paciente.</summary>
        public static ToothFrame From(ToothMetrics m, int fdi, Vector3 rightOfPatient)
        {
            var l = Vector3.Normalize(m.LongAxis);
            var v = m.Vestibulolingual - l * Vector3.Dot(m.Vestibulolingual, l);
            v = v.Length() < 1e-4f ? Vector3.Cross(l, Math.Abs(l.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY) : v;
            v = Vector3.Normalize(v);
            var t = Vector3.Normalize(Vector3.Cross(l, v));          // tangente a la arcada (sin sentido definido)
            int quadrant = fdi / 10;
            bool right = quadrant == 1 || quadrant == 4;             // el lado derecho del paciente tiene la línea media hacia −Derecha
            float d = Vector3.Dot(t, rightOfPatient);
            var mes = right ? (d < 0 ? t : -t) : (d > 0 ? t : -t);
            return new ToothFrame { Center = m.Center, Mesial = mes, Vestibular = v, Long = l };
        }
    }

    /// <summary>
    /// Movimiento de un diente respecto de su posición inicial, en sus ejes locales.
    /// Traslaciones en mm: Mesial (+ mesial / − distal), Vestibular (+ vestibular / − lingual), Extrusion (+ extrusión / − intrusión).
    /// Giros en grados alrededor del centro de la corona: Tip (+ la corona va hacia mesial), Torque (+ la corona va hacia vestibular),
    /// Rotation (alrededor del eje largo, regla de la mano derecha mirando del cuello hacia la punta).
    /// </summary>
    public sealed class ToothMove
    {
        public double Mesial { get; set; }
        public double Vestibular { get; set; }
        public double Extrusion { get; set; }
        public double Tip { get; set; }
        public double Torque { get; set; }
        public double Rotation { get; set; }

        public bool IsZero { get { return Math.Abs(Mesial) + Math.Abs(Vestibular) + Math.Abs(Extrusion) + Math.Abs(Tip) + Math.Abs(Torque) + Math.Abs(Rotation) < 1e-9; } }
        public ToothMove Clone() { return new ToothMove { Mesial = Mesial, Vestibular = Vestibular, Extrusion = Extrusion, Tip = Tip, Torque = Torque, Rotation = Rotation }; }

        public ToothMove Scaled(double f) { return new ToothMove { Mesial = Mesial * f, Vestibular = Vestibular * f, Extrusion = Extrusion * f, Tip = Tip * f, Torque = Torque * f, Rotation = Rotation * f }; }
        public ToothMove Plus(ToothMove o) { return new ToothMove { Mesial = Mesial + o.Mesial, Vestibular = Vestibular + o.Vestibular, Extrusion = Extrusion + o.Extrusion, Tip = Tip + o.Tip, Torque = Torque + o.Torque, Rotation = Rotation + o.Rotation }; }
        public ToothMove Minus(ToothMove o) { return Plus(o.Scaled(-1)); }

        /// <summary>El movimiento del diente simétrico (del otro lado de la línea media): iguales mesial, vestibular, extrusión, tip y torque; la rotación cambia de sentido.</summary>
        public ToothMove Mirrored() { var m = Clone(); m.Rotation = -Rotation; return m; }

        /// <summary>Mayor movimiento relativo a los límites por etapa (para saber cuántas etapas hacen falta).</summary>
        public double Max(double mm, double deg) { return Math.Max(Math.Max(Math.Abs(Mesial), Math.Abs(Vestibular)), Math.Abs(Extrusion)) / mm + 0 * deg; }
    }

    public static class ToothMotion
    {
        static float Sign(float x) { return x < 0 ? -1f : 1f; }

        /// <summary>Matriz (convención de System.Numerics, vector fila) que lleva un punto del diente de su posición inicial a la movida.</summary>
        public static Matrix4x4 Matrix(ToothFrame f, ToothMove mv)
        {
            var m = f.Mesial; var v = f.Vestibular; var l = f.Long;
            float sTip = Sign(Vector3.Dot(Vector3.Cross(v, l), m));      // para que +Tip lleve la punta de la corona hacia mesial
            float sTq = Sign(Vector3.Dot(Vector3.Cross(m, l), v));       // para que +Torque lleve la punta de la corona hacia vestibular
            float rad = (float)(Math.PI / 180.0);
            var R = Matrix4x4.CreateFromAxisAngle(m, (float)mv.Torque * sTq * rad)
                  * Matrix4x4.CreateFromAxisAngle(v, (float)mv.Tip * sTip * rad)
                  * Matrix4x4.CreateFromAxisAngle(l, (float)mv.Rotation * rad);
            var t = m * (float)mv.Mesial + v * (float)mv.Vestibular + l * (float)mv.Extrusion;
            var pivot = f.Center - l * f.PivotDepth;
            return Matrix4x4.CreateTranslation(-pivot) * R * Matrix4x4.CreateTranslation(pivot) * Matrix4x4.CreateTranslation(t);
        }

        /// <summary>Marco del diente ya movido (para seguir moviéndolo en sus ejes nuevos).</summary>
        public static ToothFrame Moved(ToothFrame f, ToothMove mv)
        {
            var M = Matrix(f, mv);
            Func<Vector3, Vector3> dir = d => Vector3.Normalize(Vector3.TransformNormal(d, M));
            return new ToothFrame { Center = Vector3.Transform(f.Center, M), Mesial = dir(f.Mesial), Vestibular = dir(f.Vestibular), Long = dir(f.Long), PivotDepth = f.PivotDepth };
        }

        /// <summary>Número FDI del diente simétrico (11 ↔ 21, 12 ↔ 22, ... 31 ↔ 41), o 0 si no hay.</summary>
        public static int MirrorFdi(int fdi)
        {
            int q = fdi / 10, n = fdi % 10;
            if (q < 1 || q > 4 || n < 1 || n > 8) return 0;
            int mq = q == 1 ? 2 : q == 2 ? 1 : q == 3 ? 4 : 3;
            return mq * 10 + n;
        }
    }
}
