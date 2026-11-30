using System;
using System.Collections.Generic;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Prévia da viga pré-moldada (D26): modelo no núcleo → validação → resultado. A prévia e o resultado saem do mesmo modelo.
/// </summary>
public sealed class PreviaVigaPreMoldada
{
    public VigaPreMoldadaModelo Modelo { get; }
    public List<string> Avisos { get; } = new List<string>();
    public ResultadoTemplate Resultado { get; }

    public PreviaVigaPreMoldada(ValoresTemplate v, ConfiguracaoArmadura cfg)
    {
        Modelo = VigaPreMoldadaModelo.De(v);
        Avisos.AddRange(Modelo.Validar());

        var t = new TemplateVigaPreMoldada();
        Resultado = t.Gerar(v, cfg);
        foreach (var a in Resultado.Avisos)
            if (!Avisos.Contains(a)) Avisos.Add(a);
    }

    public bool Valido => Modelo.Validar().Count == 0;
}
