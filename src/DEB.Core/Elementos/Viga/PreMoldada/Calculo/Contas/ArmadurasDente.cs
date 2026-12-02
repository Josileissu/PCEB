using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Armaduras secundárias do dente Gerber (NBR 9062, 7.3.6, 7.3.7 e 7.4.5); o tirante e a suspensão são os do <see cref="ConsoloCurto"/>
/// e o concreto, o do modelo de <see cref="BielasTirantesDente"/>.
/// </summary>
public static class ArmadurasDente
{
    /// <summary>
    /// Costura: (As/s) ≥ k·As,tir/d, com k = 0,5 (a/d ≤ 0,5) ou 0,4, numa faixa de 2/3·d junto do tirante; mínimo 0,15 %·b por
    /// centímetro de faixa (7.3.6). Devolve k, a faixa (cm) e a área (cm²).
    /// </summary>
    public static (double K, double Faixa, double As) Costura(double ad, double asTirante, double d, double b)
    {
        double k = ad <= 0.5 ? 0.5 : 0.4, z = 2.0 / 3.0 * d;
        return (k, z, Math.Max(k * asTirante / d * z, 0.0015 * b * z));
    }

    /// <summary>Níveis de costura na faixa: espaçamento vertical ≤ 10 cm e ≤ a (7.4.5.1).</summary>
    public static int NiveisCostura(double faixa, double a) => Math.Max(1, (int)Math.Ceiling(faixa / Math.Min(10, Math.Max(a, 1)) - 1e-9));

    /// <summary>Estribos verticais pelo tirante: Asv = 0,25·As,tir (decisão do usuário, 30/11/2026).</summary>
    public static double EstribosVerticais(double asTirante) => 0.25 * asTirante;

    /// <summary>Estribos verticais mínimos: 0,15 %·b·h (7.3.7.2).</summary>
    public static double EstribosVerticaisMinimos(double b, double h) => 0.0015 * b * h;
}
