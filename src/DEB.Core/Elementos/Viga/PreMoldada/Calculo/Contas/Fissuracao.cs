using System;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Abertura de fissuras (NBR 6118, 17.3.3.2), barras nervuradas (η1 = 2,25).</summary>
public static class Fissuracao
{
    /// <summary>Tensão na armadura no estádio II: σs = αe·M·(d − x)/III, em MPa (M em kN·cm, comprimentos em cm).</summary>
    public static double TensaoAco(double alfaE, double m, double d, double x, double i2) => alfaE * m * (d - x) / i2 * 10;

    /// <summary>
    /// Área de concreto de envolvimento de uma barra, Acr (cm²): 15ø de largura (ou a que cabe a cada barra) por 7,5ø acima do eixo
    /// mais o que há abaixo dele (ou meia altura da viga).
    /// </summary>
    public static double AreaCritica(double larguraPorBarra, double phiCm, double faceAteABarra, double h) =>
        Math.Min(larguraPorBarra, 15 * phiCm) * Math.Min(faceAteABarra + phiCm / 2 + 7.5 * phiCm, h / 2);

    /// <summary>wk pela fissuração assistemática: φ/(12,5·η1)·σs/Es·3·σs/fctm (mm; φ em mm, tensões em MPa).</summary>
    public static double Wk1(double phi, double sigma, double es, double fctm) => phi / (12.5 * 2.25) * sigma / es * 3 * sigma / fctm;

    /// <summary>wk pela fissuração sistemática: φ/(12,5·η1)·σs/Es·(4/ρr + 45) (mm).</summary>
    public static double Wk2(double phi, double sigma, double es, double rhoR) => phi / (12.5 * 2.25) * sigma / es * (4 / rhoR + 45);

    /// <summary>Abertura limite (mm) do concreto armado pela classe de agressividade (Tabela 13.4).</summary>
    public static double Limite(ClasseAgressividade classe) =>
        classe switch { ClasseAgressividade.I => 0.4, ClasseAgressividade.IV => 0.2, _ => 0.3 };
}
