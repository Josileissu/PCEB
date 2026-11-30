using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Geometria.Secao;

namespace DEB.Core.Geometria;

/// <summary>
/// Feature local de um elemento linear (consolo, dente, abertura, reforço): uma variação ao longo do eixo, com seção
/// própria quando ela difere da seção do elemento. A geometria genérica (D28) trata a peça como eixo + seção + features.
/// </summary>
public sealed class FeatureLocal
{
    public string Nome { get; set; } = "";
    /// <summary>Posição ao longo do eixo (cm).</summary>
    public double Posicao { get; set; }
    /// <summary>Comprimento da feature ao longo do eixo (cm).</summary>
    public double Comprimento { get; set; }
    /// <summary>Seção da feature; null = nenhuma (a feature só marca a posição e não muda o volume).</summary>
    public SecaoTransversal Secao { get; set; }
    /// <summary>true = a seção da feature é retirada do elemento (dente, abertura); false = acrescentada (consolo, reforço).</summary>
    public bool Recorte { get; set; }
}

/// <summary>
/// Elemento linear genérico (pilar, viga, barra): seção transversal + comprimento + features locais. A seção é a fonte
/// da verdade; as features são variações ao longo do eixo, não geometrias separadas.
/// </summary>
public sealed class ElementoLinear
{
    public SecaoTransversal Secao { get; set; }
    public double Comprimento { get; set; }
    public List<FeatureLocal> Features { get; set; } = new List<FeatureLocal>();

    /// <summary>
    /// Volume de concreto (m³): seção base × comprimento, mais as features acrescentadas e menos as de recorte. Feature sem seção
    /// própria não muda o volume (antes somava a seção do elemento de novo).
    /// </summary>
    public double Volume()
    {
        if (Secao == null || Comprimento <= 0) return 0;
        double v = Secao.Area * Comprimento;
        foreach (var f in Features)
            if (f.Secao != null && f.Comprimento > 0) v += (f.Recorte ? -1 : 1) * f.Secao.Area * f.Comprimento;
        return Math.Max(0, v) / 1e6;
    }

    /// <summary>Posições das features ao longo do eixo, ordenadas.</summary>
    public List<FeatureLocal> FeaturesOrdenadas() => Features.OrderBy(f => f.Posicao).ToList();
}
