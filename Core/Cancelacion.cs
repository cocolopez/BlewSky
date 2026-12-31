using System;

namespace ImplantPlan
{
    /// <summary>Pedido de cancelar el cálculo largo en curso; los bucles pesados lo consultan.</summary>
    public static class Cancelacion
    {
        public static volatile bool Pedida;
        public static void Revisar() { if (Pedida) throw new OperationCanceledException("Cancelado por el usuario."); }
    }
}
