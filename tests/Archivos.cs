using System;
using System.IO;
using System.Linq;
using System.Text;
using ImplantPlan;

static class Archivos
{
    /// <summary>Un archivo dañado puede dar error, pero nunca una malla con índices inválidos o números no finitos.</summary>
    public static bool Seguro(string nombre, byte[] datos, Func<string, TriMesh> leer)
    {
        var ruta = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + nombre);
        File.WriteAllBytes(ruta, datos);
        try
        {
            var m = leer(ruta);
            bool ok = m == null || (m.T.Count % 3 == 0 && m.T.All(i => i >= 0 && i < m.V.Count)
                && m.V.All(v => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z)));
            if (!ok) Console.WriteLine("  malla inválida con " + nombre);
            return ok;
        }
        catch (OutOfMemoryException) { Console.WriteLine("  sin memoria con " + nombre); return false; }
        catch (Exception) { return true; }
        finally { File.Delete(ruta); }
    }

    public static byte[] Texto(string s) { return Encoding.ASCII.GetBytes(s); }

    /// <summary>STL binario que declara 'declarados' triángulos y trae 'reales'.</summary>
    public static byte[] Stl(uint declarados, int reales, float valor = 1)
    {
        var s = new MemoryStream(); var w = new BinaryWriter(s);
        w.Write(new byte[80]); w.Write(declarados);
        for (int t = 0; t < reales; t++) { for (int k = 0; k < 12; k++) w.Write(k == 5 ? valor : k * 0.5f); w.Write((ushort)0); }
        return s.ToArray();
    }
}
