using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Ancoragem das barras (NBR 6118, 9.4.2.5).</summary>
public static class AncoragemBarra
{
    /// <summary>
    /// Comprimento de ancoragem necessário (cm): lb,nec = lb·As,nec/As,ef, nunca menos que 0,3·lb, 10ø e 10 cm (ø em mm; 10ø em cm tem
    /// o mesmo número).
    /// </summary>
    public static double LbNecessario(double lb, double asNec, double asEf, double phiMm) =>
        Math.Max(lb * asNec / asEf, Math.Max(0.3 * lb, Math.Max(phiMm, 10)));
}
