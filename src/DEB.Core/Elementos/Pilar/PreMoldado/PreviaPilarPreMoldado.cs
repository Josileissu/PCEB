using System;
using System.Collections.Generic;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Pilar.PreMoldado;

/// <summary>
/// Prévia do pilar pré-moldado (D26): modelo no núcleo → validação → resultado. A prévia e o resultado saem do mesmo modelo;
/// a interface (Revit/CAD) apenas mostra e aplica. Avisos não bloqueiam.
/// </summary>
public sealed class PreviaPilarPreMoldado
{
    public PilarPreMoldadoModelo Modelo { get; }
    public List<string> Avisos { get; } = new List<string>();
    public ResultadoTemplate Resultado { get; }

    public PreviaPilarPreMoldado(ValoresTemplate v, ConfiguracaoArmadura cfg)
    {
        Modelo = PilarPreMoldadoModelo.De(v);
        Avisos.AddRange(Modelo.Validar());

        var t = new TemplatePilarPreMoldado();
        Resultado = t.Gerar(v, cfg);
        foreach (var a in Resultado.Avisos)
            if (!Avisos.Contains(a)) Avisos.Add(a);
    }

    /// <summary>True se não há avisos de validação (avisos do template não contam como bloqueio).</summary>
    public bool Valido => Modelo.Validar().Count == 0;
}
