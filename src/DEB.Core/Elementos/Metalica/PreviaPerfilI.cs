using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Metalica;

/// <summary>
/// Prévia da barra de perfil I/H (D26, D48): modelo no núcleo → validação → resultado. A prévia e o resultado saem do mesmo
/// <see cref="PerfilIModelo"/>; a interface (Revit/CAD) apenas mostra e aplica. Avisos de validação não bloqueiam.
/// </summary>
public sealed class PreviaPerfilI
{
    public PerfilIModelo Modelo { get; }
    public ResultadoPerfilI Resultado { get; }
    public List<string> Avisos { get; } = new List<string>();

    public PreviaPerfilI(PerfilIModelo modelo)
    {
        Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));

        foreach (var a in Modelo.Validar())
            if (!Avisos.Contains(a)) Avisos.Add(a);

        if (Modelo.PodeCalcular)
        {
            var verificacoes = Modelo.Verificar(out var resistencias);
            Resultado = new ResultadoPerfilI(Modelo, resistencias, verificacoes);
            foreach (var a in verificacoes.Avisos())
                if (!Avisos.Contains(a)) Avisos.Add(a);
        }
    }

    /// <summary>Modelo pelo nome do perfil e do aço (nomes não reconhecidos viram aviso; a prévia continua).</summary>
    public PreviaPerfilI(string perfil, string aco, ComprimentosBarra comprimentos,
                         IEnumerable<EsforcosAco> casos = null, string grupo = "")
        : this(PerfilIModelo.De(perfil, aco, comprimentos, casos, grupo))
    {
    }

    /// <summary>True quando o modelo e o resultado foram gerados (avisos de validação não bloqueiam).</summary>
    public bool Valido => Resultado != null;

    /// <summary>Avisos de validação do modelo (perfil, aço, comprimentos e casos).</summary>
    public IReadOnlyList<string> Validar() => Modelo.Validar();

    public SituacaoVerificacao Situacao => Resultado?.Situacao ?? SituacaoVerificacao.Conferir;
    public ResistenciasAco Resistencias => Resultado?.Resistencias;
    public ListaVerificacoes Verificacoes => Resultado?.Verificacoes;
    public PassoMemoria Memoria => Resultado?.Memoria;

    /// <summary>Linhas curtas do resultado para a prévia: perfil, aço, comprimentos e massa.</summary>
    public IReadOnlyList<string> Resumo()
    {
        var linhas = new List<string>();
        linhas.Add(Modelo.Perfil == null ? "Perfil: não informado" : $"Perfil: {Modelo.Perfil.Nome}");
        linhas.Add(Modelo.Aco == null ? "Aço: não informado" : $"Aço: {Modelo.Aco.Nome} (fy = {Modelo.Aco.Fy:0.#} MPa)");
        if (Modelo.Comprimentos != null)
            linhas.Add($"Lx = {Modelo.Comprimentos.Lx:0.#} cm; Ly = {Modelo.Comprimentos.Ly:0.#} cm; Lb = {Modelo.Comprimentos.Lb:0.#} cm");
        if (Modelo.Perfil != null)
            linhas.Add($"Comprimento = {Modelo.ComprimentoGeometria:0.#} cm; massa = {Modelo.Massa():0.#} kg");
        if (Resultado != null)
            linhas.Add($"Verificações: {Resultado.Verificacoes.Count} ({DEB.Core.Documentacao.RelatorioHtml.Selo(Resultado.Situacao)}); avisos: {Avisos.Count}");
        return linhas;
    }
}
