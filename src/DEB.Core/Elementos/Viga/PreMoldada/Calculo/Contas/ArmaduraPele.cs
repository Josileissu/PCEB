using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Armadura de pele das vigas com mais de 60 cm de altura (NBR 6118, 17.3.5.2.3).</summary>
public static class ArmaduraPele
{
    /// <summary>Altura (cm) acima da qual a pele é obrigatória.</summary>
    public const double AlturaMinima = 60;

    /// <summary>Área por face: 0,10 % da área da alma (cm²).</summary>
    public static double AreaPorFace(double bAlma, double h) => 0.001 * bAlma * h;

    /// <summary>Espaçamento máximo entre as barras: d/3 e 20 cm.</summary>
    public static double EspacamentoMaximo(double d) => Math.Min(20, d / 3);

    /// <summary>Barras por face só para cumprir o espaçamento na altura livre entre as armaduras de cima e de baixo.</summary>
    public static int BarrasPeloEspacamento(double alturaLivre, double d) => (int)Math.Ceiling(alturaLivre / EspacamentoMaximo(d) - 1e-9) - 1;
}
