using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Consolo curto e muito curto da NBR 9062, 7.3 — vale para a aba de laje (consolo corrido), o consolo lateral e o dente Gerber (7.4.2).
/// Forças em kN (ou kN/m, e então a armadura sai por metro), comprimentos em cm, tensões em kN/cm².
/// </summary>
public static class ConsoloCurto
{
    /// <summary>Força horizontal mínima sobre a vertical: 0,16 com elastômero, 0,5 com argamassa (7.3.9).</summary>
    public static double FatorHorizontal(bool elastomero) => elastomero ? 0.16 : 0.5;

    /// <summary>Relação a/d (99 quando não há altura útil).</summary>
    public static double RelacaoAd(double a, double d) => d > 0 ? a / d : 99;

    /// <summary>
    /// Tirante (7.3.5): a/d ≤ 0,5, atrito-cisalhamento com μ = 1,4 — As = 0,8·Fd/(fyd·μ); acima, As = (0,1 + a/d)·Fd/fyd (a/d limitado
    /// a 1); mais Hd/fyd.
    /// </summary>
    public static double Tirante(double fd, double hd, double ad, double fyd) =>
        (ad <= 0.5 ? 0.8 * fd / (fyd * 1.4) : (0.1 + Math.Min(ad, 1)) * fd / fyd) + hd / fyd;

    /// <summary>Tirante mínimo: taxa mecânica ω = As·fyk/(b·d·fck) ≥ 0,04 (7.3.5.2).</summary>
    public static double TiranteMinimo(double b, double d, double fck, double fyk) => 0.04 * b * d * fck / fyk;

    /// <summary>Suspensão de toda a carga em estribos, com a tensão limitada a 435 MPa (7.3.8 e 7.4.6): As = Fd/fywd.</summary>
    public static double Suspensao(double fd, double fywd) => fd / Math.Min(fywd, 43.5);
}
