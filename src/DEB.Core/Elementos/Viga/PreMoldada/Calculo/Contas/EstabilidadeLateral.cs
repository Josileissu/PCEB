namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Estabilidade lateral de viga pré-moldada (NBR 9062, 6.1.6): com a zona comprimida de largura bf sem travamento ao longo de L,
/// dispensa-se a análise rigorosa quando L/bf ≤ 50 e L·h/bf² ≤ 500.
/// </summary>
public static class EstabilidadeLateral
{
    public const double EsbeltezMaxima = 50, IndiceMaximo = 500;

    /// <summary>L/bf (mesma unidade nos dois).</summary>
    public static double Esbeltez(double l, double bf) => l / bf;

    /// <summary>L·h/bf² (mesma unidade nos três).</summary>
    public static double Indice(double l, double h, double bf) => l * h / (bf * bf);

    public static bool Atende(double l, double h, double bf) => ToleranciaVerificacao.Atende(Esbeltez(l, bf), EsbeltezMaxima, true) && ToleranciaVerificacao.Atende(Indice(l, h, bf), IndiceMaximo, true);   // D73
}
