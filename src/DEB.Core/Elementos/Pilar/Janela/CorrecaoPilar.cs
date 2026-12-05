using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DEB.Core.Elementos.Pilar.PreMoldado;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Uma correção proposta para uma verificação do pilar: o pilar já alterado e o efeito no conjunto.</summary>
public sealed class PropostaCorrecaoPilar
{
    public string Id { get; set; } = "";
    public string Titulo { get; set; } = "";
    public string Mudanca { get; set; } = "";
    public DadosPilarJanela Dados { get; set; }
    public CalculoJanelaPilar Calculo { get; set; }
    public int NaoAntes { get; set; }
    public int NaoDepois { get; set; }
    public int ConfAntes { get; set; }
    public int ConfDepois { get; set; }
    public string Efeito => $"NÃO ATENDE {NaoAntes} → {NaoDepois} · CONFERIR {ConfAntes} → {ConfDepois}";
}

public sealed class ResultadoCorrecaoPilar
{
    public List<PropostaCorrecaoPilar> Propostas { get; } = new List<PropostaCorrecaoPilar>();
    public string Mensagem { get; set; } = "";
    public int Calculos { get; set; }
    public long Milissegundos { get; set; }
}

/// <summary>Uma estratégia: muda um dado do pilar no passo k (1 = a menor mudança); devolve o resumo ou null fora do limite.</summary>
public sealed class EstrategiaCorrecaoPilar
{
    public string Id { get; set; } = "";
    public string Titulo { get; set; } = "";
    /// <summary>Grupos de verificação em que a estratégia é tentada; vazio = em qualquer grupo.</summary>
    public string[] Grupos { get; set; } = new string[0];
    /// <summary>Só nos itens que contêm um destes textos (vazio = todos os itens do grupo).</summary>
    public string[] Itens { get; set; } = new string[0];
    public int Passos { get; set; } = 1;
    public Func<DadosPilarJanela, string, int, string> Aplicar { get; set; }
}

/// <summary>
/// Botão "Corrigir" das verificações da janela do pilar (pedido do engenheiro, 05/12/2026; o mesmo da viga, D66): para a verificação em
/// NÃO ATENDE ou CONFERIR, tenta as estratégias do grupo dela recalculando o pilar inteiro e devolve só as que deixam aquela verificação
/// OK sem aumentar o número de NÃO ATENDE, cada uma no menor passo que resolve. Uma → a janela aplica direto; várias → o engenheiro
/// escolhe. A armadura sugerida (SugestaoArmaduraPilar) entra como uma das estratégias da armadura.
/// </summary>
public static class CorrecaoPilar
{
    public const string G2aOrdem = "2ª ordem (método geral)", GFlexo = "Flexo-compressão oblíqua", GLong = "Armadura longitudinal",
        GEstribos = "Estribos", GDim = "Dimensões", GCis = "Cisalhamento (modelo I)", GFases = "Fases transitórias", GEls = "ELS",
        GFogo = "Incêndio", GPonte = "Ponte rolante", GEmenda = "Emenda";

    /// <summary>Tempo máximo da busca (ms): cada passo é um cálculo completo do pilar.</summary>
    public static long LimiteMs { get; set; } = 25000;

    private static string T(double x, string f = "0.##") => Fmt.Virgula(x, f);

    // ------------------------------------------------------------------ estribos: o trecho do item ("— corrente", "— base"…)

    /// <summary>Os trechos de estribo que o item cita (pelo nome depois do travessão); sem nome, todos (corrente + zonas).</summary>
    private static List<(string Nome, Func<double> Phi, Action<double> DefPhi, Func<double> S, Action<double> DefS, Func<TipoSuplementar> Sup, Action<TipoSuplementar> DefSup)>
        Trechos(DadosPilarJanela d, string item)
    {
        var l = new List<(string, Func<double>, Action<double>, Func<double>, Action<double>, Func<TipoSuplementar>, Action<TipoSuplementar>)>
        {
            ("corrente", () => d.PhiT, x => d.PhiT = x, () => d.St, x => d.St = x, () => d.SupCorrente, x => d.SupCorrente = x),
        };
        foreach (var z in d.Zonas)
            l.Add((string.IsNullOrWhiteSpace(z.Nome) ? "zona" : z.Nome, () => z.PhiT, x => z.PhiT = x, () => z.S, x => z.S = x, () => z.Suplementar, x => z.Suplementar = x));
        int i = (item ?? "").LastIndexOf('—');
        string nome = i >= 0 ? item.Substring(i + 1).Trim() : "";
        var deste = l.Where(t => nome != "" && string.Equals(t.Item1, nome, StringComparison.OrdinalIgnoreCase)).ToList();
        return deste.Count > 0 ? deste : l;
    }

    private static string PhiTAcima(DadosPilarJanela d, string item, int k)
    {
        var ts = Trechos(d, item);
        var partes = new List<string>();
        foreach (var t in ts)
        {
            var acima = SugestaoArmaduraPilar.BitolasEst.Where(b => b > t.Phi() + 1e-6).ToList();
            if (k > acima.Count) return null;
            partes.Add($"{t.Nome}: φ{T(t.Phi(), "0.#")} → φ{T(acima[k - 1], "0.#")}");
            t.DefPhi(acima[k - 1]);
        }
        return "Estribos " + string.Join("; ", partes);
    }

    /// <summary>Espaçamentos usuais dos estribos (cm), do maior ao menor.</summary>
    public static readonly double[] EspacamentosEst = { 25, 20, 17.5, 15, 12.5, 10, 7.5, 5 };

    private static string SMenor(DadosPilarJanela d, string item, int k)
    {
        var ts = Trechos(d, item);
        var partes = new List<string>();
        foreach (var t in ts)
        {
            double s0 = t.S();
            var abaixo = EspacamentosEst.Where(x => x < s0 - 1e-6).ToList();
            if (k > abaixo.Count) return null;
            double s1 = abaixo[k - 1];
            partes.Add($"{t.Nome}: c/{T(s0)} → c/{T(s1)}");
            t.DefS(s1);
        }
        return "Estribos " + string.Join("; ", partes);
    }

    private static readonly TipoSuplementar[] Suplementares = { TipoSuplementar.Grampos, TipoSuplementar.EstriboInterno, TipoSuplementar.Losango, TipoSuplementar.GrampoS };

    private static string Suplementar(DadosPilarJanela d, string item, int k)
    {
        var tipo = Suplementares[k - 1];
        var ts = Trechos(d, item);
        if (ts.All(t => t.Sup() == tipo)) return null;
        string antes = string.Join("; ", ts.Select(t => $"{t.Nome}: {SuplementaresPilar.Texto(t.Sup()).ToLowerInvariant()}"));
        foreach (var t in ts) t.DefSup(tipo);
        return $"Suplementar dos estribos: {antes} → {SuplementaresPilar.Texto(tipo).ToLowerInvariant()}";
    }

    // ------------------------------------------------------------------ catálogo

    public static readonly IReadOnlyList<EstrategiaCorrecaoPilar> Estrategias = Montar();

    private static List<EstrategiaCorrecaoPilar> Montar()
    {
        EstrategiaCorrecaoPilar E(string id, string titulo, int passos, Func<DadosPilarJanela, string, int, string> aplicar, string[] grupos, params string[] itens) =>
            new EstrategiaCorrecaoPilar { Id = id, Titulo = titulo, Passos = passos, Aplicar = aplicar, Grupos = grupos, Itens = itens };
        string[] G(params string[] g) => g;
        var resistencia = G(G2aOrdem, GFlexo, GFases, GEmenda);
        return new List<EstrategiaCorrecaoPilar>
        {
            // armadura longitudinal
            E("phiL+", "Bitola maior nas longitudinais", 4, (d, it, k) =>
            {
                var acima = SugestaoArmaduraPilar.BitolasLong.Where(b => b > d.PhiL + 1e-6).ToList();
                if (k > acima.Count) return null;
                string r = $"Longitudinais: φ{T(d.PhiL, "0.#")} → φ{T(acima[k - 1], "0.#")}"; d.PhiL = acima[k - 1]; return r;
            }, resistencia.Concat(G(GLong)).ToArray(), "Equilíbrio", "Md/MRd", "As,mín", "φℓ ≥", "MRd", "flexo", "Aproveitamento", "junta"),
            E("phiL-", "Bitola menor nas longitudinais", 4, (d, it, k) =>
            {
                var abaixo = SugestaoArmaduraPilar.BitolasLong.Where(b => b < d.PhiL - 1e-6).OrderByDescending(b => b).ToList();
                if (k > abaixo.Count) return null;
                string r = $"Longitudinais: φ{T(d.PhiL, "0.#")} → φ{T(abaixo[k - 1], "0.#")}"; d.PhiL = abaixo[k - 1]; return r;
            }, G(GLong), "φℓ ≥", "As,máx", "Espaçamento livre"),
            E("barras+", "Mais barras por face", 4, (d, it, k) =>
            {
                string r = $"Barras por face: {d.Nx} × {d.Ny} → {d.Nx + k} × {d.Ny + k}"; d.Nx += k; d.Ny += k; return r;
            }, resistencia.Concat(G(GLong)).ToArray(), "Equilíbrio", "Md/MRd", "As,mín", "Espaçamento máximo", "MRd", "Aproveitamento", "junta"),
            E("barras-", "Menos barras por face", 4, (d, it, k) =>
            {
                if (d.Nx - k < 2 || d.Ny - k < 2) return null;
                string r = $"Barras por face: {d.Nx} × {d.Ny} → {d.Nx - k} × {d.Ny - k}"; d.Nx -= k; d.Ny -= k; return r;
            }, G(GLong), "As,máx", "Espaçamento livre"),
            // estribos
            E("phiT+", "Bitola maior nos estribos", 3, PhiTAcima, G(GEstribos, GCis), "φt", "VRd", "Vsd", "biela", "estribo", "Asw"),
            E("s-", "Estribos mais próximos", 8, SMenor, G(GEstribos, GCis), "s ≤", "VRd", "Vsd", "Asw", "estribo"),
            E("sup", "Suplementar nas barras sem proteção", 4, Suplementar, G(GEstribos), "flambagem"),
            // seção e materiais
            E("secao+", "Seção maior", 4, (d, it, k) =>
            {
                string r = $"Seção: {T(d.B)} × {T(d.H)} → {T(d.B + 5 * k)} × {T(d.H + 5 * k)} cm"; d.B += 5 * k; d.H += 5 * k; return r;
            }, G(G2aOrdem, GFlexo, GDim, GCis, GFases, GEls, GFogo, GPonte, GLong), "Equilíbrio", "Esbeltez", "Md/MRd", "Menor dimensão", "VRd", "biela",
               "σ", "MRd", "Desloc", "desloc", "As,máx", "Aproveitamento", "fogo", "incêndio", "Incêndio", "TRRF", "dimensão"),
            E("fck+", "fck maior", 4, (d, it, k) =>
            {
                double f1 = d.Fck + 5 * k; if (f1 > 90 + 1e-9) return null;
                string r = $"fck: {T(d.Fck, "0")} → {T(f1, "0")} MPa"; d.Fck = f1; return r;
            }, G(G2aOrdem, GFlexo, GCis, GEls, GPonte, GFases), "Equilíbrio", "Md/MRd", "VRd", "biela", "Desloc", "desloc", "Aproveitamento", "MRd"),
            E("fcj+", "fcj maior no saque e na montagem", 6, (d, it, k) =>
            {
                double s1 = d.FcjSaque + 5 * k, m1 = d.FcjMontagem + 5 * k;
                if (s1 > d.Fck + 1e-9 || m1 > d.Fck + 1e-9) return null;
                string r = $"fcj: saque {T(d.FcjSaque, "0")} → {T(s1, "0")} MPa, montagem {T(d.FcjMontagem, "0")} → {T(m1, "0")} MPa";
                d.FcjSaque = s1; d.FcjMontagem = m1; return r;
            }, G(GFases)),
            E("fluencia", "Considerar a fluência (φ = 2)", 1, (d, it, k) =>
            {
                if (d.Fi > 0) return null;
                d.Fi = 2.0; return "Fluência: φ = 0 → 2";
            }, G(G2aOrdem), "Fluência"),
            E("cob+", "Cobrimento maior", 4, (d, it, k) =>
            {
                double c1 = d.Cobrimento + 0.5 * k;
                string r = $"Cobrimento: {T(d.Cobrimento)} → {T(c1)} cm"; d.Cobrimento = c1; return r;
            }, G(GFogo)),
        };
    }

    /// <summary>As estratégias a tentar no item do grupo.</summary>
    public static IEnumerable<EstrategiaCorrecaoPilar> Para(string grupo, string item) =>
        Estrategias.Where(e => e.Grupos.Length == 0 || e.Grupos.Contains(grupo))
                   .Where(e => e.Itens.Length == 0 || e.Itens.Any(t => (item ?? "").IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0));

    /// <summary>Há alguma estratégia (ou a armadura sugerida) para o item: a janela só mostra o botão "Corrigir" nesses.</summary>
    public static bool TemCorrecao(string grupo, string item) => Para(grupo, item).Any() || DaArmadura(grupo, item);

    private static bool Resistencia(string grupo, string item) =>
        grupo == GFlexo || grupo == GLong || grupo == G2aOrdem && !(item ?? "").Contains("Esbeltez") && !(item ?? "").Contains("Fluência");

    private static bool DaArmadura(string grupo, string item) => Resistencia(grupo, item) || grupo == GEstribos || grupo == GCis;

    private static bool Resolvida(CalculoJanelaPilar c, string grupo, string item)
    {
        var mesmas = c.Verificacoes.Where(v => v.Grupo == grupo && v.Item == item).ToList();
        return mesmas.All(v => v.Situacao == "ok");
    }

    private static int Conf(CalculoJanelaPilar c) => c.Verificacoes.Count(v => v.Situacao == "conf");

    /// <summary>
    /// Propõe as correções da verificação (grupo + item) do pilar calculado em <paramref name="antes"/>. Os dados de
    /// <paramref name="dados"/> não mudam: cada proposta leva a sua cópia.
    /// </summary>
    public static ResultadoCorrecaoPilar Propor(DadosPilarJanela dados, string grupo, string item, CalculoJanelaPilar antes = null)
    {
        var sw = Stopwatch.StartNew();
        var res = new ResultadoCorrecaoPilar();
        antes ??= CalculoJanelaPilar.Rodar(dados);
        if (Resolvida(antes, grupo, item)) { res.Mensagem = "A verificação já atende."; return res; }
        int nao0 = antes.NaoAtendidas, conf0 = Conf(antes);
        void Aceitar(string id, string titulo, string mudanca, DadosPilarJanela d1, CalculoJanelaPilar c1)
        {
            if (!Resolvida(c1, grupo, item) || c1.NaoAtendidas > nao0) return;
            res.Propostas.Add(new PropostaCorrecaoPilar
            {
                Id = id, Titulo = titulo, Mudanca = mudanca, Dados = d1, Calculo = c1,
                NaoAntes = nao0, NaoDepois = c1.NaoAtendidas, ConfAntes = conf0, ConfDepois = Conf(c1),
            });
        }
        foreach (var e in Para(grupo, item))
        {
            for (int k = 1; k <= e.Passos; k++)
            {
                if (sw.ElapsedMilliseconds > LimiteMs) break;
                var d1 = dados.Copia();
                string mud;
                try { mud = e.Aplicar(d1, item, k); } catch (Exception) { break; }
                if (mud == null) break;
                CalculoJanelaPilar c1;
                // busca com o cálculo rápido (sem as fases transitórias, se a verificação não é delas; sem equilíbrio desiste cedo);
                // o passo que resolve é confirmado pelo cálculo completo, que é o que conta para o "não piorar"
                try { c1 = CalculoJanelaPilar.Rodar(d1, true, grupo != GFases); res.Calculos++; }
                catch (ArgumentException) { break; }   // dados inválidos (ex.: espaçamento) — passo maior não ajuda
                if (Resolvida(c1, grupo, item))
                {
                    try { c1 = CalculoJanelaPilar.Rodar(d1); res.Calculos++; } catch (ArgumentException) { break; }
                    Aceitar(e.Id, e.Titulo, mud, d1, c1);
                    break;
                }
            }
        }
        // a armadura sugerida pelo cálculo resolve de uma vez o que é de armadura (pode ser mais lenta: entra se ainda há tempo)
        // (a resistência e a armadura longitudinal: sempre; estribos e cortante: só se nada mais resolveu)
        bool daArmadura = Resistencia(grupo, item) || DaArmadura(grupo, item) && res.Propostas.Count == 0;
        if (daArmadura && sw.ElapsedMilliseconds < LimiteMs)
        {
            try
            {
                var s = SugestaoArmaduraPilar.Sugerir(dados.Copia(), antes);
                res.Calculos += s.CalculosCompletos;
                if (s.Dados != null && s.Calculo != null)
                {
                    string mud = $"Armadura sugerida: φ{T(dados.PhiL, "0.#")} {dados.Nx} × {dados.Ny} por face, estribos φ{T(dados.PhiT, "0.#")} c/{T(dados.St)} → " +
                                 $"φ{T(s.Dados.PhiL, "0.#")} {s.Dados.Nx} × {s.Dados.Ny}, φ{T(s.Dados.PhiT, "0.#")} c/{T(s.Dados.St)}";
                    Aceitar("sugerida", "Armadura sugerida pelo cálculo", mud, s.Dados, s.Calculo);
                }
            }
            catch (ArgumentException) { }
        }
        // a melhor primeiro: menos NÃO ATENDE, depois menos CONFERIR
        var ordem = res.Propostas.OrderBy(p => p.NaoDepois).ThenBy(p => p.ConfDepois).ToList();
        res.Propostas.Clear(); res.Propostas.AddRange(ordem);
        if (res.Propostas.Count == 0)
            res.Mensagem = TemCorrecao(grupo, item)
                ? "Nenhuma correção automática resolve esta verificação sem piorar o pilar — ajuste os dados à mão."
                : "Esta verificação não tem correção automática (consolos, ligações, emenda e protensão pedem o detalhe).";
        res.Milissegundos = sw.ElapsedMilliseconds;
        return res;
    }
}
