using System;
using System.Collections.Generic;
using DEB.Core.Configuracao;
using DEB.Core.Configuracao.Projeto;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Contencao;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Contencao;

/// <summary>
/// Prévia do muro de arrimo (D26): modelo no núcleo → validação → resultado.
/// </summary>
public sealed class PreviaMuroArrimo
{
    public MuroArrimoModelo Modelo { get; }
    public List<string> Avisos { get; } = new List<string>();
    public ResultadoMuro Resultado { get; }

    public PreviaMuroArrimo(DadosMuro dados, ConfiguracaoProjeto cfg)
    {
        Modelo = MuroArrimoModelo.De(dados);
        Avisos.AddRange(Modelo.Validar());

        Resultado = CalculoMuro.Calcular(Modelo.Dados, cfg ?? new ConfiguracaoProjeto());
        foreach (var a in Resultado.Verificacoes.Avisos())
            if (!Avisos.Contains(a)) Avisos.Add(a);
    }

    public bool Valido => Modelo.Validar().Count == 0;
}
