using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Metalica.Ligacoes;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Metalica;

/// <summary>
/// Prévia da ligação por chapa de alma (D26, D48): modelo no núcleo → validação → resultado. A prévia (geometria em caixas)
/// e o resultado saem do mesmo <see cref="ChapaAlmaModelo"/>; a interface (Revit/CAD) apenas mostra e aplica. Avisos de
/// validação não bloqueiam.
/// </summary>
public sealed class PreviaChapaAlma
{
    public ChapaAlmaModelo Modelo { get; }
    public ResultadoChapaAlma Resultado { get; }
    public List<string> Avisos { get; } = new List<string>();

    public PreviaChapaAlma(ChapaAlmaModelo modelo)
    {
        Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));

        foreach (var a in Modelo.Validar())
            if (!Avisos.Contains(a)) Avisos.Add(a);

        if (Modelo.PodeCalcular)
        {
            var verificacoes = Modelo.Verificar(out var memoria);
            Resultado = new ResultadoChapaAlma(Modelo, verificacoes, memoria);
            foreach (var a in verificacoes.Avisos())
                if (!Avisos.Contains(a)) Avisos.Add(a);
        }
    }

    /// <summary>Prévia a partir dos dados já montados (pilar opcional, só para a geometria do conjunto).</summary>
    public PreviaChapaAlma(DadosChapaAlma dados, IEnumerable<(string Nome, double Vd, double Nd)> casos = null,
                           PerfilI pilar = null, string grupo = "")
        : this(ChapaAlmaModelo.De(dados, casos, pilar, grupo))
    {
    }

    /// <summary>True quando o modelo e o resultado foram gerados (avisos de validação não bloqueiam).</summary>
    public bool Valido => Resultado != null;

    /// <summary>Avisos de validação do modelo (viga, aços, parafusos, chapa, solda e casos).</summary>
    public IReadOnlyList<string> Validar() => Modelo.Validar();

    public SituacaoVerificacao Situacao => Resultado?.Situacao ?? SituacaoVerificacao.Conferir;
    public ListaVerificacoes Verificacoes => Resultado?.Verificacoes;
    public PassoMemoria Memoria => Resultado?.Memoria;
    public List<Caixa> Geometria => Resultado?.Geometria;
    public double MassaChapa => Modelo.MassaChapa();

    /// <summary>Linhas curtas do resultado para a prévia: ligação, chapa, parafusos e verificações.</summary>
    public IReadOnlyList<string> Resumo()
    {
        var linhas = new List<string>();
        var d = Modelo.Dados;
        linhas.Add(d.Viga == null ? "Viga: não informada" : $"Viga: {d.Viga.Nome} (tw = {d.Viga.Tw:0.#} mm)");
        linhas.Add($"Chapa: {d.Tp:0.#} × {Modelo.LarguraChapa:0} × {d.AlturaChapa:0} mm" +
                   (d.AcoChapa == null ? "" : $" ({d.AcoChapa.Nome})") + $"; massa = {Modelo.MassaChapa():0.0} kg");
        linhas.Add(d.Parafuso == null
            ? $"Parafusos: {d.N} ø{d.Db:0.#} mm"
            : $"Parafusos: {d.N} ø{d.Db:0.#} mm {d.Parafuso.Nome}, passo {d.S:0} mm");
        if (Modelo.Pilar != null) linhas.Add($"Pilar de apoio: {Modelo.Pilar.Nome}");
        if (Resultado != null)
            linhas.Add($"Verificações: {Resultado.Verificacoes.Count} ({DEB.Core.Documentacao.RelatorioHtml.Selo(Resultado.Situacao)}); avisos: {Avisos.Count}");
        return linhas;
    }
}
