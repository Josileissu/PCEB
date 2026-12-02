using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Contas de alojamento das barras: quantas são precisas, quantas cabem numa camada e os arredondamentos de obra.</summary>
public static class Alojamento
{
    /// <summary>Número de barras (ou de estribos) para a área pedida, nunca menos que o mínimo.</summary>
    public static int Barras(double asNec, double areaDaBarra, int minimo = 2) => Math.Max(minimo, (int)Math.Ceiling(asNec / areaDaBarra - 1e-9));

    /// <summary>Barras de diâmetro ø (cm) que cabem na largura útil (cm), com o espaçamento livre ≥ ah e ≥ ø (NBR 6118, 18.3.2.2).</summary>
    public static int CabemNaCamada(double larguraUtil, double phiCm, double ah)
    {
        double ahP = Math.Max(ah, phiCm);
        return (int)Math.Floor((larguraUtil + ahP) / (phiCm + ahP) + 1e-9);
    }

    /// <summary>Espaçamento arredondado para baixo, de 2,5 em 2,5 cm.</summary>
    public static double ArredondarEspacamento(double s) => Math.Floor(s / 2.5 + 1e-9) * 2.5;

    /// <summary>Comprimento arredondado para cima, de 5 em 5 cm.</summary>
    public static double ArredondarComprimento(double c) => Math.Ceiling(c / 5 - 1e-9) * 5;
}
