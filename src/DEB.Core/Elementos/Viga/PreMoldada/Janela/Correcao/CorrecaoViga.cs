using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using DEB.Core.Configuracao;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>Uma estratégia que corrige a verificação pedida: o que muda na viga, a viga já alterada e o efeito no conjunto.</summary>
public sealed class PropostaCorrecao
{
    public string Id { get; set; } = "";
    public string Titulo { get; set; } = "";
    /// <summary>O que muda, com os valores ("h: 80 → 90 cm").</summary>
    public string Mudanca { get; set; } = "";
    public DadosVigaJanela Viga { get; set; }
    public int NaoAntes { get; set; }
    public int NaoDepois { get; set; }
    public int ConferirAntes { get; set; }
    public int ConferirDepois { get; set; }

    /// <summary>Efeito no conjunto das verificações ("NÃO ATENDE 5 → 3 · CONFERIR 2 → 2").</summary>
    public string Efeito => $"NÃO ATENDE {NaoAntes} → {NaoDepois} · CONFERIR {ConferirAntes} → {ConferirDepois}";
}

/// <summary>Resposta do botão "Corrigir": as estratégias que resolvem a verificação (pode ser nenhuma) e a mensagem para a página.</summary>
public sealed class ResultadoCorrecao
{
    public List<PropostaCorrecao> Propostas { get; } = new List<PropostaCorrecao>();
    public string Mensagem { get; set; } = "";
    /// <summary>Dica da própria verificação (o que fazer à mão quando não há estratégia automática).</summary>
    public string Dica { get; set; } = "";
    public int Calculos { get; set; }
    public long Milissegundos { get; set; }
}

/// <summary>
/// Botão "Corrigir" das verificações (D63, item 1): para uma verificação em CONFERIR ou NÃO ATENDE, experimenta as estratégias do
/// catálogo (<see cref="EstrategiasCorrecaoViga"/>) recalculando a viga inteira e devolve só as que deixam aquela verificação OK, cada
/// uma no menor passo que resolve. Uma estratégia só é aceita se o número de NÃO ATENDE da viga não piora. Com uma única estratégia
/// a página aplica direto; com várias, o engenheiro escolhe.
/// </summary>
public static class CorrecaoViga
{
    /// <summary>Tempo máximo da busca (ms): depois dele, as estratégias ainda não testadas ficam de fora.</summary>
    public const int LimiteMs = 9000;

    public static ResultadoCorrecao Propor(DadosVigaJanela dados, string codigo, string descricao, ConfiguracaoArmadura cfg,
        CalculoJanelaViga atual = null, int limiteMs = LimiteMs)
    {
        var t0 = Stopwatch.StartNew();
        var res = new ResultadoCorrecao();
        atual ??= CalculoJanelaViga.Rodar(dados, cfg);
        var antes = RespostaJanelaViga.Verificacoes(atual);
        var alvo = Alvo(antes, codigo, descricao);
        if (alvo.Count == 0) { res.Mensagem = $"A verificação {codigo} não está mais na lista: recalcule a viga."; return res; }
        if (alvo.All(v => v.Situacao == SituacaoVerificacao.Ok)) { res.Mensagem = $"A verificação {codigo} já atende."; return res; }
        res.Dica = alvo.Select(v => v.Dica).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d)) ?? "";
        bool alvoNao = alvo.Any(v => v.Situacao == SituacaoVerificacao.NaoAtende);
        int naoAntes = Conta(antes, SituacaoVerificacao.NaoAtende), confAntes = Conta(antes, SituacaoVerificacao.Conferir);
        string desc = alvo[0].Descricao, grupo = alvo[0].Grupo;
        bool estourou = false;

        foreach (var e in EstrategiasCorrecaoViga.Para(codigo, grupo))
        {
            if (t0.ElapsedMilliseconds > limiteMs) { estourou = true; break; }
            if (!e.Vale(atual.Dados)) continue;
            var achado = MenorPasso(e, dados, codigo, desc, cfg, res);
            if (achado == null) continue;
            var (viga, mudanca, depois) = achado.Value;
            int naoDepois = Conta(depois, SituacaoVerificacao.NaoAtende);
            // "de fato, tem que corrigir": quem conserta uma e quebra outra não entra
            if (alvoNao ? naoDepois >= naoAntes : naoDepois > naoAntes) continue;
            res.Propostas.Add(new PropostaCorrecao
            {
                Id = e.Id, Titulo = e.Titulo, Mudanca = mudanca, Viga = viga, NaoAntes = naoAntes, NaoDepois = naoDepois,
                ConferirAntes = confAntes, ConferirDepois = Conta(depois, SituacaoVerificacao.Conferir),
            });
        }
        var ordem = res.Propostas.OrderBy(p => p.NaoDepois).ThenBy(p => p.ConferirDepois).ToList();
        res.Propostas.Clear(); res.Propostas.AddRange(ordem);
        res.Milissegundos = t0.ElapsedMilliseconds;
        res.Mensagem = res.Propostas.Count > 0 ? ""
            : "Nenhuma correção automática resolve esta verificação" + (estourou ? " (a busca foi interrompida pelo tempo)" : "") +
              (res.Dica.Length > 0 ? ": " + res.Dica : ".");
        return res;
    }

    /// <summary>
    /// O menor passo da estratégia que deixa a verificação OK. Nas estratégias monótonas, testa o passo máximo (se nem ele resolve, a
    /// estratégia sai) e procura o menor por bisseção; nas demais (<see cref="EstrategiaCorrecao.Varredura"/>), passo a passo.
    /// </summary>
    private static (DadosVigaJanela Viga, string Mudanca, List<ResultadoVerificacao> Depois)? MenorPasso(EstrategiaCorrecao e,
        DadosVigaJanela dados, string codigo, string desc, ConfiguracaoArmadura cfg, ResultadoCorrecao res)
    {
        var feitos = new Dictionary<int, (DadosVigaJanela, string, List<ResultadoVerificacao>)?>();
        (DadosVigaJanela Viga, string Mudanca, List<ResultadoVerificacao> Depois)? Testa(int k)
        {
            if (feitos.TryGetValue(k, out var f)) return f;
            var d = dados.Copia();
            string mudanca = e.Aplicar(d, k);
            (DadosVigaJanela, string, List<ResultadoVerificacao>)? r = null;
            if (mudanca != null)
            {
                try
                {
                    res.Calculos++;
                    var ver = RespostaJanelaViga.Verificacoes(CalculoJanelaViga.Rodar(d, cfg));
                    var alvo = Alvo(ver, codigo, desc);
                    if (alvo.Count > 0 && alvo.All(v => v.Situacao == SituacaoVerificacao.Ok)) r = (d, mudanca, ver);
                }
                catch (ArgumentException) { }   // a mudança deixou a viga inválida: o passo não serve
            }
            feitos[k] = r;
            return r;
        }
        // último passo que existe (a estratégia devolve null quando o passo passa do limite dela)
        int n = 0;
        while (n < e.Passos && e.Aplicar(dados.Copia(), n + 1) != null) n++;
        if (n == 0) return null;
        if (e.Varredura)
        {
            for (int k = 1; k <= n; k++) { var r = Testa(k); if (r != null) return r; }
            return null;
        }
        if (Testa(n) == null) return null;
        int lo = 1, hi = n;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (Testa(mid) != null) hi = mid; else lo = mid + 1;
        }
        return Testa(lo);
    }

    private static int Conta(IEnumerable<ResultadoVerificacao> l, SituacaoVerificacao s) => l.Count(v => v.Situacao == s);

    /// <summary>
    /// As linhas da verificação pedida: mesmo código e mesma descrição; se a descrição mudou com a viga (fck, dente, fase entre
    /// parênteses), mesmo código e mesma descrição sem os números e os parênteses.
    /// </summary>
    internal static List<ResultadoVerificacao> Alvo(IEnumerable<ResultadoVerificacao> lista, string codigo, string descricao)
    {
        var doCodigo = lista.Where(v => v.Codigo == codigo).ToList();
        var exatas = doCodigo.Where(v => v.Descricao == descricao).ToList();
        if (exatas.Count > 0 || string.IsNullOrEmpty(descricao)) return exatas.Count > 0 ? exatas : doCodigo;
        string chave = Chave(descricao);
        return doCodigo.Where(v => Chave(v.Descricao) == chave).ToList();
    }

    /// <summary>Descrição sem o que muda de um cálculo para o outro: números e o que está entre parênteses.</summary>
    internal static string Chave(string descricao)
    {
        var sb = new StringBuilder();
        int nivel = 0;
        foreach (char ch in descricao ?? "")
        {
            if (ch == '(') { nivel++; continue; }
            if (ch == ')') { if (nivel > 0) nivel--; continue; }
            if (nivel > 0 || char.IsDigit(ch) || ch == ',' || ch == '.' || char.IsWhiteSpace(ch)) continue;
            sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
    }
}
