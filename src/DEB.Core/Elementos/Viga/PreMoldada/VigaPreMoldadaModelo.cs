using System;
using System.Collections.Generic;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Motor;
using DEB.Core.Geometria.Secao;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Modelo canônico da viga pré-moldada (D26, D28): geometria, extremidades (dentes), aba e ressalto moram aqui. O template
/// do CAD e o futuro modelo 3D do Revit leem este modelo; o desenho é apenas uma representação.
/// </summary>
public sealed class VigaPreMoldadaModelo
{
    public double B { get; set; }
    public double H { get; set; }
    public double L { get; set; }

    public SecaoTransversal Secao => SecaoTransversal.Retangular(B, H);

    public ExtremidadeViga ExtE { get; set; } = new ExtremidadeViga();
    public ExtremidadeViga ExtD { get; set; } = new ExtremidadeViga();
    public AbaViga Aba { get; set; } = new AbaViga();
    public RessaltoViga Ressalto { get; set; } = new RessaltoViga();

    /// <summary>Volume de concreto (m³): seção cheia menos os recortes dos dentes, mais aba e ressalto.</summary>
    public double Volume() =>
        (B * H * L - B * ExtE.Recorte(H) * ExtE.CompDente - B * ExtD.Recorte(H) * ExtD.CompDente) / 1e6
        + (Aba?.VolumeCm3 ?? 0) / 1e6
        + (Ressalto?.VolumeCm3(L) ?? 0) / 1e6;

    /// <summary>Posição do CG ao longo da viga (cm da ponta esquerda), com os recortes dos dentes e a aba.</summary>
    public double CentroDeGravidade() => TemplateVigaPreMoldada.CentroDeGravidade(B, H, L, ExtE, ExtD, Aba);

    /// <summary>Validação do modelo (avisos, não bloqueia).</summary>
    public List<string> Validar()
    {
        var avisos = new List<string>();
        if (B < 10) avisos.Add($"Seção: b = {B:0.#} cm abaixo do mínimo (10 cm).");
        if (H < 10) avisos.Add($"Seção: h = {H:0.#} cm abaixo do mínimo (10 cm).");
        if (L < 50) avisos.Add($"Comprimento: L = {L:0.#} cm abaixo do mínimo (50 cm).");
        return avisos;
    }

    public static VigaPreMoldadaModelo De(ValoresTemplate v) =>
        new VigaPreMoldadaModelo
        {
            B = v.Numero("B"),
            H = v.Numero("H"),
            L = v.Numero("L"),
            ExtE = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new List<string>()),
            ExtD = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new List<string>()),
            Aba = TemplateVigaPreMoldada.LerAba(v, v.Numero("H"), v.Numero("L"),
                TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new List<string>()),
                TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new List<string>()), new List<string>()),
            Ressalto = TemplateVigaPreMoldada.LerRessalto(v, v.Numero("B"), v.Numero("H"), new List<string>()),
        };
}
