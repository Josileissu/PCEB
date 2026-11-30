using System;
using System.Collections.Generic;
using DEB.Core.Geometria.Secao;

namespace DEB.Core.Elementos.Fundacao.Sapata;

/// <summary>
/// Modelo canônico da sapata (funda��ǜo superficial) com ou sem colarinho (nicho para pilar prǸ-moldado). A geometria
/// Ǹ a fonte da verdade; o desenho Ǹ apenas uma representa��ǜo.
/// </summary>
public sealed class SapataModelo
{
    /// <summary>Largura da sapata (cm).</summary>
    public double B { get; set; } = 100;
    /// <summary>Comprimento da sapata (cm).</summary>
    public double L { get; set; } = 100;
    /// <summary>Altura da sapata (cm).</summary>
    public double H { get; set; } = 30;
    /// <summary>Colarinho (nicho): largura (cm); 0 = sem colarinho.</summary>
    public double ColarinhoB { get; set; }
    /// <summary>Colarinho (nicho): comprimento (cm).</summary>
    public double ColarinhoL { get; set; }
    /// <summary>Colarinho (nicho): altura (cm).</summary>
    public double ColarinhoH { get; set; }
    /// <summary>Cobrimento (cm).</summary>
    public double Cobrimento { get; set; } = 3;

    public bool TemColarinho => ColarinhoB > 0 && ColarinhoL > 0 && ColarinhoH > 0;

    /// <summary>Seção transversal (retangular, na abstração genérica).</summary>
    public SecaoTransversal Secao => SecaoTransversal.Retangular(B, L);

    /// <summary>Volume de concreto (m³): sapata menos o colarinho (nicho).</summary>
    public double Volume()
    {
        double v = B * L * H;
        if (TemColarinho) v -= ColarinhoB * ColarinhoL * ColarinhoH;
        return v / 1e6;
    }

    /// <summary>Validação do modelo (avisos, não bloqueia).</summary>
    public List<string> Validar()
    {
        var avisos = new List<string>();
        if (B <= 0) avisos.Add("Largura da sapata deve ser positiva.");
        if (L <= 0) avisos.Add("Comprimento da sapata deve ser positivo.");
        if (H <= 0) avisos.Add("Altura da sapata deve ser positiva.");
        if (TemColarinho)
        {
            if (ColarinhoB >= B) avisos.Add("Colarinho: largura maior ou igual à sapata.");
            if (ColarinhoL >= L) avisos.Add("Colarinho: comprimento maior ou igual à sapata.");
            if (ColarinhoH >= H) avisos.Add("Colarinho: altura maior ou igual à sapata.");
            if (ColarinhoB <= 0 || ColarinhoL <= 0 || ColarinhoH <= 0)
                avisos.Add("Colarinho: dimensões inválidas.");
        }
        if (Cobrimento < 1) avisos.Add("Cobrimento abaixo do mínimo (1 cm).");
        return avisos;
    }

    public static SapataModelo Padrao() => new SapataModelo
    {
        B = 100, L = 100, H = 30, Cobrimento = 3,
        ColarinhoB = 50, ColarinhoL = 50, ColarinhoH = 15,
    };
}
