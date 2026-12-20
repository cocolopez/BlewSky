using System;
using System.Collections.Generic;
using System.Numerics;

namespace ImplantPlan
{
    public enum Excursion { Protrusiva, LateralDerecha, LateralIzquierda, Apertura }

    /// <summary>Valores del articulador (por defecto, promedios de la literatura; NO son los de un paciente).</summary>
    public sealed class ArticulatorParams
    {
        public double CondylarAngleDeg = 35;     // inclinación de la trayectoria condílea en el plano sagital
        public double BennettDeg = 12;           // ángulo de Bennett (desvío medial del cóndilo que no trabaja)
        public double IntercondylarMm = 100;     // distancia entre los cóndilos
    }

    /// <summary>Marco anatómico: hacia dónde está el maxilar ('Up'), hacia dónde es adelante ('Anterior') y el centro del eje de bisagra.</summary>
    public struct OcclusalFrame
    {
        public Vector3 Up, Anterior, Center;
        public Vector3 Right { get { return Vector3.Normalize(Vector3.Cross(Anterior, Up)); } }   // derecha del paciente (mirando hacia 'Anterior')
    }

    /// <summary>
    /// Articulador paramétrico simple: mueve la mandíbula (cuerpo rígido) con valores promedio de guía condílea. Sirve para ver contactos
    /// y para que las indentaciones de la férula barran las excursiones. NO reemplaza un registro del paciente ni un articulador real.
    /// </summary>
    public static class Articulator
    {
        /// <summary>Movimiento rígido de la mandíbula para una excursión. 'amount': mm de recorrido del cóndilo (protrusiva y lateralidades) o grados (apertura).</summary>
        public static Matrix4x4 MandibleMotion(OcclusalFrame f, ArticulatorParams p, Excursion e, double amount)
        {
            var up = Vector3.Normalize(f.Up);
            var ant = Vector3.Normalize(f.Anterior - up * Vector3.Dot(f.Anterior, up));
            var right = Vector3.Normalize(Vector3.Cross(ant, up));
            float a = (float)(p.CondylarAngleDeg * Math.PI / 180), b = (float)(p.BennettDeg * Math.PI / 180);
            var cr = f.Center + right * (float)(p.IntercondylarMm / 2); var cl = f.Center - right * (float)(p.IntercondylarMm / 2);
            switch (e)
            {
                case Excursion.Apertura:
                    return Matrix4x4.CreateTranslation(-f.Center) * Matrix4x4.CreateFromAxisAngle(right, (float)(-amount * Math.PI / 180)) * Matrix4x4.CreateTranslation(f.Center);
                case Excursion.Protrusiva:
                    return Matrix4x4.CreateTranslation((ant * (float)Math.Cos(a) - up * (float)Math.Sin(a)) * (float)amount);
                default:
                {
                    bool toRight = e == Excursion.LateralDerecha;
                    var work = toRight ? cr : cl;            // el cóndilo del lado hacia el que se mueve gira y casi no se desplaza
                    var nonWork = toRight ? cl : cr;
                    var medial = Vector3.Normalize(work - nonWork);
                    // trayectoria del cóndilo que no trabaja: adelante, abajo (guía condílea) y hacia adentro (ángulo de Bennett)
                    float fwd = (float)(amount * Math.Cos(a) * Math.Cos(b)), dwn = (float)(amount * Math.Sin(a)), med = (float)(amount * Math.Cos(a) * Math.Sin(b));
                    // la parte "adentro" es un desplazamiento lateral de toda la mandíbula (Bennett); el resto es un giro alrededor del cóndilo que trabaja
                    var v0 = nonWork - work; var v1 = v0 + ant * fwd - up * dwn;
                    var q = ShortestArc(Vector3.Normalize(v0), Vector3.Normalize(v1));
                    return Matrix4x4.CreateTranslation(-work) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(work) * Matrix4x4.CreateTranslation(medial * med);
                }
            }
        }

        static Quaternion ShortestArc(Vector3 a, Vector3 b)
        {
            float dot = Vector3.Dot(a, b);
            if (dot > 0.999999f) return Quaternion.Identity;
            if (dot < -0.999999f) return Quaternion.CreateFromAxisAngle(Math.Abs(a.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY, (float)Math.PI);
            var axis = Vector3.Normalize(Vector3.Cross(a, b));
            return Quaternion.CreateFromAxisAngle(axis, (float)Math.Acos(Math.Max(-1f, Math.Min(1f, dot))));
        }

        /// <summary>
        /// Posiciones de la arcada opuesta para barrer: reposo + protrusiva + lateralidades (mm de recorrido en pasos).
        /// 'splintOnMandible': si la férula va en la arcada inferior, la que se mueve es ella y el antagonista (superior) recibe el movimiento inverso.
        /// </summary>
        public static List<TriMesh> SweepAntagonist(TriMesh rest, OcclusalFrame f, ArticulatorParams p, bool splintOnMandible, double maxMm, int stepsPerExcursion, bool protrusion = true, bool laterals = true)
        {
            var list = new List<TriMesh> { rest };
            var kinds = new List<Excursion>();
            if (protrusion) kinds.Add(Excursion.Protrusiva);
            if (laterals) { kinds.Add(Excursion.LateralDerecha); kinds.Add(Excursion.LateralIzquierda); }
            foreach (var k in kinds)
                for (int s = 1; s <= stepsPerExcursion; s++)
                {
                    var m = MandibleMotion(f, p, k, maxMm * s / stepsPerExcursion);
                    Matrix4x4 inv;
                    if (splintOnMandible) { if (!Matrix4x4.Invert(m, out inv)) continue; list.Add(MeshOps.Transform(rest, inv)); }
                    else list.Add(MeshOps.Transform(rest, m));
                }
            return list;
        }
    }
}
