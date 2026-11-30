using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao.Projeto;
using DEB.Core.Elementos.Contencao;
using DEB.Core.Geometria.Secao;
using DEB.Core.Pecas;

namespace DEB.Core.Elementos.Contencao;

/// <summary>
/// Modelo canônico do muro de arrimo em balanço (D26, D28): os dados, a seção (poligonal, em cm) e o volume moram aqui.
/// O cálculo (<see cref="CalculoMuro"/>) e a janela leem este modelo; o desenho é apenas uma representação.
/// </summary>
public sealed class MuroArrimoModelo
{
    public DadosMuro Dados { get; set; } = new DadosMuro();

    /// <summary>Seção transversal, na abstração genérica por polígono medido (m → cm).</summary>
    public SecaoTransversal Secao => SecaoTransversal.DaMedida(new SecaoPoligonal
    {
        Contorno = Dados.Secao().Select(p => (p.X * 100, p.Y * 100)).ToList(),
    });

    /// <summary>Volume de concreto (m³): área da seção (m²) × comprimento (m).</summary>
    public double Volume() => Secao.Area / 1e4 * Dados.Comprimento;

    /// <summary>Erros de dados que impedem o cálculo (vazio = ok).</summary>
    public List<string> Validar() => Dados.Erros();

    public static MuroArrimoModelo De(DadosMuro dados) => new MuroArrimoModelo { Dados = dados ?? new DadosMuro() };

    public static MuroArrimoModelo DaConfiguracao(ConfiguracaoProjeto cfg) => De(DadosMuro.DaConfiguracao(cfg));
}
