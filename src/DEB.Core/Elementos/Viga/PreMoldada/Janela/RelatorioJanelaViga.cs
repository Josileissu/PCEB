using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DEB.Core.Analise.Objetos;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Persistencia;
using DEB.Core.RelacaoAco;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Relatório da janela de análise de viga (D56), todo escrito no núcleo (D26): as abas da faixa inferior — para a viga armada
/// Relatório, Memorial, Verificações (com a coluna Solicitação), Validações e Considerações do detalhamento; para a protendida o
/// cabeçalho-resumo e as abas da protensão (Verificações, Seção e traçado, Perdas, Tensões ELS, ELU flexão, ELU cisalhamento,
/// Fissuras e fretagem, Flechas, Reações, Complementares, Detalhamento, Por seção, Hipóteses e referências) — e o documento HTML
/// exportado (folha, seções, fretagem e todas as abas). A relação do aço sai no formato da tabela do CAD (serviço de RA do núcleo).
/// </summary>
public static class RelatorioJanelaViga
{
    private static string N(double x, string f = "0.##") => double.IsNaN(x) || double.IsInfinity(x) ? "—" : LinhaConta.Num(x, f);
    private static string H(string s) => DesenhoSvg.Esc(s);

    private sealed class Ctx
    {
        public CalculoJanelaViga C;
        public UnidadesAnalise U;
        public ConfiguracaoArmadura Cfg;
        public ResultadoRA Ra;
        public string F(double kN, string f = "0.##") => U.Texto("kN", kN, f);
        public string M(double kNm, string f = "0.##") => U.Texto("kN·m", kNm, f);
        public string T(string s) => U.ConverterTexto(s ?? "");
    }

    // ------------------------------------------------------------------ peças de HTML

    private static string Kpi(string t, string v, string sub = "", string cls = "") =>
        $"<div class=\"kpi {cls}\"><span>{H(t)}</span><b>{H(v)}</b><small>{H(sub)}</small></div>";

    private static string Tabela(IEnumerable<string> cab, IEnumerable<IEnumerable<string>> linhas, string cls = "tbv", IList<bool> numericas = null) =>
        TabelaC(cab, linhas.Select(l => l.Select(s => (Cel)s)), cls, numericas);

    /// <summary>
    /// Célula de tabela com a classe da cor (D71: as mesmas da aba Verificações — c-nao vermelho, c-conf laranja) e a dica (código, limite,
    /// uso). <see cref="Numerica"/> = alinhada à direita (null = a da coluna).
    /// </summary>
    private readonly struct Cel
    {
        public readonly string T, Cls, Tit;
        public readonly bool? Numerica;
        public Cel(string t, string cls = "", string tit = "", bool? numerica = null) { T = t ?? ""; Cls = cls ?? ""; Tit = tit ?? ""; Numerica = numerica; }
        public static implicit operator Cel(string s) => new Cel(s);
    }

    private static string TabelaC(IEnumerable<string> cab, IEnumerable<IEnumerable<Cel>> linhas, string cls = "tbv", IList<bool> numericas = null)
    {
        var cabs = cab.ToList();
        if (cls == "tbv" && cabs.Count <= 3) cls = "tbv curta";   // tabela de 2 ou 3 colunas: a largura do conteúdo (D71)
        var sb = new StringBuilder($"<table class=\"{cls}\"><thead><tr>");
        int i = 0;
        foreach (var c in cabs) { sb.Append(numericas != null && i < numericas.Count && numericas[i] ? "<th class=\"n\">" : "<th>").Append(H(c)).Append("</th>"); i++; }
        sb.Append("</tr></thead><tbody>");
        foreach (var l in linhas)
        {
            sb.Append("<tr>"); i = 0;
            foreach (var c in l)
            {
                bool num = c.Numerica ?? (numericas != null && i < numericas.Count && numericas[i]);
                string k = ((num ? "n " : "") + c.Cls).Trim();
                sb.Append("<td").Append(k.Length > 0 ? $" class=\"{k}\"" : "").Append(c.Tit.Length > 0 ? $" title=\"{H(c.Tit)}\"" : "").Append('>').Append(H(c.T)).Append("</td>");
                i++;
            }
            sb.Append("</tr>");
        }
        return sb.Append("</tbody></table>").ToString();
    }

    /// <summary>Legenda das cores (D71), igual em todas as abas com valor × limite.</summary>
    private static string Legenda() =>
        "<p class=\"legcor\"><span class=\"c-nao\">vermelho</span> não atende à verificação · <span class=\"c-conf\">laranja</span> atenção (atende, mas usa " +
        $"{N(CriterioLimite.LimiarAtencao * 100, "0")} % ou mais do limite) ou conferir · sem cor: atende com folga. O código entre parênteses é o da aba VERIFICAÇÕES " +
        "(passe o mouse na célula para ver o limite e o uso).</p>";

    /// <summary>
    /// Seção "Passo a passo" de uma aba (D71): blocos de contas recolhidos num &lt;details&gt; (abertos no relatório exportado). Contas em
    /// kN, cm e MPa (as do cálculo), qualquer que seja a unidade da janela.
    /// </summary>
    private static string PassoAPasso(string titulo, IEnumerable<BlocoConta> blocos)
    {
        var l = blocos.Where(b => b != null && (b.Linhas.Count > 0 || b.Tabela != null)).ToList();
        if (l.Count == 0) return "";
        var sb = new StringBuilder($"<details class=\"passos\"><summary>Passo a passo — {H(titulo)}</summary>");
        sb.Append("<p class=\"sub\">Cada linha: grandeza = fórmula = valores = resultado (item da norma). Contas em kN, cm e MPa; os termos estão embaixo de cada linha.</p>");
        foreach (var b in l) sb.Append(BlocoHtml(b));
        return sb.Append("</details>").ToString();
    }

    private static string BlocoHtml(BlocoConta b)
    {
        var sb = new StringBuilder("<section class=\"bconta\">");
        if (b.Titulo.Length > 0) sb.Append($"<h5>{H(b.Titulo)}</h5>");
        sb.Append("<ol class=\"contas\">");
        foreach (var l in b.Linhas) sb.Append(LinhaHtml(l));
        sb.Append("</ol>");
        if (b.Cabecalho != null && b.Tabela != null)
            sb.Append(Tabela(b.Cabecalho, b.Tabela, numericas: b.Cabecalho.Select((_, k) => k > 0).ToList()));
        return sb.Append("</section>").ToString();
    }

    private static string LinhaHtml(LinhaConta l)
    {
        if (l.EhTexto) return $"<li class=\"txt\">{H(l.Expressao)}</li>";
        string u = l.Unidade.Length > 0 ? " " + l.Unidade : "";
        var sb = new StringBuilder("<li>");
        sb.Append($"<span class=\"cf\">{H(l.Grandeza)} = {H(l.Formula)}</span>");
        if (l.Termos.Count > 0 && l.Substituicao != l.Formula) sb.Append($" = <span class=\"cv\">{H(l.Substituicao)}</span>");
        sb.Append($" = <b>{H(l.ResultadoTexto)}{H(u)}</b>");
        if (l.Norma.Length > 0) sb.Append($" <span class=\"nrm\">({H(l.Norma)})</span>");
        if (l.Nota.Length > 0) sb.Append($" <span class=\"nota\">— {H(l.Nota)}</span>");
        if (l.Termos.Count > 0) sb.Append($"<div class=\"sub\">{H(l.TermosTexto)}</div>");
        return sb.Append("</li>").ToString();
    }

    private static string Lista(IEnumerable<string> l, string cls = "") => $"<ul class=\"{cls}\">" + string.Concat(l.Select(s => $"<li>{H(s)}</li>")) + "</ul>";

    private static string ClasseSit(SituacaoVerificacao s) => s == SituacaoVerificacao.Ok ? "ok" : s == SituacaoVerificacao.NaoAtende ? "nao" : "conf";

    /// <summary>
    /// Tabela de verificações: código, verificação (com o grupo), solicitação, valor, limite, situação, norma e o botão "Corrigir" das que
    /// não estão OK (D66; a coluna some no relatório); cada linha com data-sit para o filtro.
    /// </summary>
    private static string TabelaVerificacoes(Ctx x, IEnumerable<ResultadoVerificacao> l)
    {
        var lista = l.ToList();
        bool comUso = lista.Any(v => !double.IsNaN(v.Uso));   // D71: uso das verificações numéricas (as KP)
        var sb = new StringBuilder("<table class=\"tbv verif\"><thead><tr><th>Código</th><th>Verificação</th><th>Solicitação</th><th class=\"n\">Valor</th><th class=\"n\">Limite</th>" +
                                   (comUso ? "<th class=\"n\" title=\"valor/limite; laranja a partir de 90 %\">Uso</th>" : "") + "<th>Situação</th><th>Norma</th>" +
                                   "<th class=\"ccorr\"></th></tr></thead><tbody>");
        foreach (var v in lista)
        {
            string s = ClasseSit(v.Situacao);
            var k = v.Situacao == SituacaoVerificacao.NaoAtende ? ClasseLimite.NaoAtende : v.Situacao == SituacaoVerificacao.Conferir ? ClasseLimite.Conferir : CriterioLimite.Classe(true, v.Uso);
            string uso = !comUso ? "" : double.IsNaN(v.Uso) ? "<td class=\"n\">—</td>"
                : $"<td class=\"{("n " + CriterioLimite.Css(k)).Trim()}\" title=\"{H(CriterioLimite.Rotulo(k))}\">{H(CriterioLimite.UsoTexto(v.Uso))}</td>";
            sb.Append($"<tr class=\"s-{s}\" data-sit=\"{s}\"><td class=\"mono\">{H(v.Codigo)}</td><td>{H(x.T(v.Descricao))}<div class=\"sub\">{H(v.Grupo)}</div>")
              .Append(string.IsNullOrWhiteSpace(v.Dica) || v.Situacao == SituacaoVerificacao.Ok ? "" : $"<div class=\"sub dica\">{H(x.T(v.Dica))}</div>")
              .Append($"</td><td>{H(string.IsNullOrWhiteSpace(v.Solicitacao) ? "—" : x.T(v.Solicitacao))}</td><td class=\"n\">{H(x.T(v.Valor))}</td><td class=\"n\">{H(x.T(v.Limite))}</td>")
              .Append(uso)
              .Append($"<td><span class=\"sit\">{H(v.Selo)}</span></td><td class=\"nrm\">{H(v.Referencia)}</td><td class=\"ccorr\">")
              .Append(v.Situacao == SituacaoVerificacao.Ok ? ""
                  : $"<button type=\"button\" data-corr=\"{H(v.Codigo)}\" data-desc=\"{H(v.Descricao)}\" title=\"Procurar uma correção\">Corrigir</button>")
              .Append("</td></tr>");
        }
        return sb.Append("</tbody></table>").ToString();
    }

    /// <summary>Legenda dos códigos das verificações (D71).</summary>
    private const string LegendaCodigos =
        "<p class=\"legcod\">Códigos: <b>K</b> cálculo da viga (flexão, cisalhamento, torção, dente, aba, içamento, flechas, interface) · <b>KP</b> protensão " +
        "(tensões, perdas, ELU, fissuras e flechas da viga protendida) · <b>V</b> detalhamento da viga (barras, espaçamentos, ancoragens) · <b>D</b> dente Gerber " +
        "(detalhamento) · <b>G</b> cobrimento e durabilidade · <b>C</b> consolo. Uso = valor/limite (laranja a partir de 90 %).</p>";

    private static string Filtros(IList<ResultadoVerificacao> l) =>
        $"<div class=\"filtros\"><button type=\"button\" data-f=\"todas\" class=\"on\">Todas ({l.Count})</button>" +
        $"<button type=\"button\" data-f=\"nao\">Não atende ({l.Count(v => v.Situacao == SituacaoVerificacao.NaoAtende)})</button>" +
        $"<button type=\"button\" data-f=\"conf\">Conferir ({l.Count(v => v.Situacao == SituacaoVerificacao.Conferir)})</button></div>";

    /// <summary>Relação do aço no formato da tabela do CAD (RELAÇÃO DO AÇO - UNITÁRIA, RESUMO DO AÇO, PESO TOTAL por aço), pelo <see cref="MontadorTabela"/>.</summary>
    public static string TabelaRa(ResultadoRA ra, ConfiguracaoArmadura cfg, string detalhamento)
    {
        if (ra == null || ra.Linhas.Count == 0) return "<p class=\"vazio\">Sem barras na relação do aço.</p>";
        var op = OpcoesTabelaRA.Padrao(cfg);
        if (!string.IsNullOrWhiteSpace(detalhamento)) { op.NomeNoTitulo = true; op.Blocos.Add(detalhamento); }
        var t = MontadorTabela.Montar(ra, op, cfg);
        var sb = new StringBuilder("<table class=\"tcad\"><tbody>");
        for (int li = 0; li < t.Linhas.Count; li++)
        {
            var l = t.Linhas[li];
            bool cab = l.All(c => string.IsNullOrEmpty(c) || !char.IsDigit(c.TrimStart('-').FirstOrDefault())) && li < t.Linhas.Count;
            var mesclas = t.Mesclas.Where(m => m.Linha == li).ToList();
            sb.Append("<tr>");
            for (int c = 0; c < t.Colunas; c++)
            {
                var m = mesclas.FirstOrDefault(q => c >= q.C1 && c <= q.C2);
                int span = m.C2 > m.C1 ? m.C2 - m.C1 + 1 : 1;
                string txt = c < l.Length ? DesenhoSvg.Esc(l[c]) : "";
                string tag = cab ? "th" : "td";
                string cls = span == t.Colunas ? " class=\"tit\"" : "";
                sb.Append($"<{tag}{cls}{(span > 1 ? $" colspan=\"{span}\"" : "")}>{txt}</{tag}>");
                c += span - 1;
            }
            sb.Append("</tr>");
        }
        return sb.Append("</tbody></table>").ToString();
    }

    private static string Posicoes(ResultadoRA ra, ConfiguracaoArmadura cfg) =>
        ra == null ? "" : "<ul class=\"pos\">" + string.Concat(ra.Linhas.Select(l =>
            $"<li><b>{H(cfg.PrefixoPosicao + l.Numero)}</b> {H(l.Aco)} ø{Fmt.N(l.Bitola, "0.0")} — {l.Quantidade} × {N(l.ComprimentoUnitario, "0")} cm</li>")) + "</ul>";

    // ------------------------------------------------------------------ abas

    /// <summary>Abas e cabeçalho do relatório para a página: {cabecalho, abas: [{id, titulo, html, marca}]}.</summary>
    public static ValorJson Abas(CalculoJanelaViga c, string unidades, ConfiguracaoArmadura cfg, ResultadoRA ra)
    {
        var x = new Ctx { C = c, U = UnidadesJanela.De(unidades), Cfg = cfg ?? new ConfiguracaoArmadura(), Ra = ra };
        var abas = ListaAbas(x);
        var o = ValorJson.NovoObjeto();
        o.Definir("cabecalho", Cabecalho(x));
        var l = ValorJson.NovaLista();
        foreach (var (id, tit, html, marca) in abas)
            l.Adicionar(ValorJson.NovoObjeto().Definir("id", id).Definir("titulo", tit).Definir("html", html).Definir("marca", marca ?? ""));
        o.Definir("abas", l);
        return o;
    }

    private static List<(string Id, string Titulo, string Html, string Marca)> ListaAbas(Ctx x)
    {
        var c = x.C; var rp = c.Calculo.Protensao;
        var ver = RespostaJanelaViga.Verificacoes(c);
        int nNao = ver.Count(v => v.Situacao == SituacaoVerificacao.NaoAtende);
        string marcaV = nNao > 0 ? nNao + " ✗" : "✓";
        if (rp == null || rp.Modelos.Count == 0)
            return new List<(string, string, string, string)>
            {
                ("relatorio", "RELATÓRIO", AbaRelatorio(x), null),
                ("memorial", "MEMORIAL", AbaMemorial(x), null),
                ("verif", "VERIFICAÇÕES", LegendaCodigos + Filtros(ver) + TabelaVerificacoes(x, ver), marcaV),
                ("valid", "VALIDAÇÕES", AbaValidacoes(x), null),
                ("campos", "CAMPOS DE TENSÕES", AbaCampos(x), null),
                ("consid", "CONSIDERAÇÕES DO DETALHAMENTO", AbaConsideracoes(x), null),
            };
        var compl = ver.Where(v => !v.Codigo.StartsWith("KP", StringComparison.Ordinal)).ToList();
        return new List<(string, string, string, string)>
        {
            ("verif", "VERIFICAÇÕES", LegendaCodigos + Filtros(ver) + TabelaVerificacoes(x, ver), marcaV),
            // D71: o memorial também na viga protendida (passos da análise, da viga e da protensão P1 a P11)
            ("memorial", "MEMORIAL", AbaMemorial(x), null),
            ("secao", "SEÇÃO E TRAÇADO", AbaSecao(x), null),
            ("perdas", "PERDAS", AbaPerdas(x), null),
            ("tensoes", "TENSÕES ELS", AbaTensoes(x), null),
            ("flexao", "ELU FLEXÃO", AbaFlexao(x), null),
            ("cisalhamento", "ELU CISALHAMENTO", AbaCisalhamento(x), null),
            ("fissuras", "FISSURAS E FRETAGEM", AbaFissuras(x), null),
            ("flechas", "FLECHAS", AbaFlechas(x), null),
            ("reacoes", "REAÇÕES", AbaReacoes(x), null),
            ("compl", "COMPLEMENTARES", compl.Count == 0 ? "<p class=\"vazio\">Sem verificações complementares.</p>" : LegendaCodigos + Filtros(compl) + TabelaVerificacoes(x, compl), null),
            ("detal", "DETALHAMENTO", AbaDetalhamento(x), null),
            ("porsecao", "POR SEÇÃO", AbaPorSecao(x), null),
            ("campos", "CAMPOS DE TENSÕES", AbaCampos(x), null),
            ("hipoteses", "HIPÓTESES E REFERÊNCIAS", AbaHipoteses(x), null),
        };
    }

    /// <summary>
    /// Campos de tensões do ELU (D74): a mesma aba na viga armada e na protendida — o campo descontínuo de equilíbrio montado com os números do
    /// cálculo (<see cref="CamposTensoesJanela"/>), nas unidades da janela.
    /// </summary>
    private static string AbaCampos(Ctx x) => Legenda() + CamposTensoesJanela.Html(x.C, (v, f) => x.F(v, f), (v, f) => x.M(v, f));

    /// <summary>Cabeçalho-resumo (protendida: não atendidas, P0 · P∞ no meio, perdas, MRd com Ap e Ap + As, MRd/MSd mín., VSd/VRd2 máx.).</summary>
    private static string Cabecalho(Ctx x)
    {
        var c = x.C; var rp = c.Calculo.Protensao; var calc = c.Calculo; var r = c.Analise;
        var ver = RespostaJanelaViga.Verificacoes(c);
        int nNao = ver.Count(v => v.Situacao == SituacaoVerificacao.NaoAtende), nConf = ver.Count(v => v.Situacao == SituacaoVerificacao.Conferir);
        var sb = new StringBuilder("<div class=\"kpis\">");
        sb.Append(Kpi("Não atendidas", nNao.ToString(CultureInfo.InvariantCulture), $"{nConf} a conferir · {ver.Count} verificações", nNao > 0 ? "nao" : "ok"));
        if (rp != null && rp.Modelos.Count > 0)
        {
            var m = rp.Modelos.OrderBy(q => q.MRdSobreMSdMin).First();
            int im = m.IMeio;
            sb.Append(Kpi("P0 · P∞ no meio", $"{x.F(m.P0[im], "0.#")} · {x.F(m.PInf[im], "0.#")}", m.Nome));
            sb.Append(Kpi("Perdas totais", N(rp.Modelos.Max(q => q.PerdaTotalPctMeio), "0.0") + " %", "Pi → P∞ no meio do vão"));
            sb.Append(Kpi("MRd no meio", $"{x.M(m.MRdMeioSoAp, "0.#")} · {x.M(m.MRdMeio, "0.#")}", "com Ap · com Ap + As"));
            double rm = rp.Modelos.Min(q => q.MRdSobreMSdMin); var qm = rp.Modelos.OrderBy(q => q.MRdSobreMSdMin).First();
            sb.Append(Kpi("MRd/MSd mín.", N(rm, "0.00"), $"x = {N(qm.XMRdSobreMSdMin, "0")} cm", rm < 1 ? "nao" : "ok"));
            double rv = rp.Modelos.Max(q => q.VSdSobreVRd2Max); var qv = rp.Modelos.OrderByDescending(q => q.VSdSobreVRd2Max).First();
            sb.Append(Kpi("VSd/VRd2 máx.", N(rv, "0.00"), $"x = {N(qv.XVSdSobreVRd2Max, "0")} cm", rv > 1 ? "nao" : "ok"));
            // a flecha da protendida é a do cálculo da protensão (a mesma do δ da folha e do 3D), não a elástica das cargas da análise
            if (rp.ModeloDaFlecha is { } mf)
                sb.Append(Kpi("Flecha no meio (ato · t∞)", $"{N(mf.FlechaAto[mf.IMeio] * 10, "0.0")} · {N(mf.FlechaInfinita[mf.IMeio] * 10, "0.0")} mm",
                    "cálculo da protensão (− = contraflecha)"));
        }
        else
        {
            sb.Append(Kpi("Md,máx", x.M(calc.MdMax, "0.0"), $"x = {N(calc.XMdMax, "0")} cm"));
            if (calc.MdMin < -0.01 * Math.Abs(calc.MdMax)) sb.Append(Kpi("Md,mín", x.M(calc.MdMin, "0.0"), "nas ligações"));
            sb.Append(Kpi("Vd,máx", x.F(r.VdMax, "0.0"), "envoltória"));
            sb.Append(Kpi("Flecha t∞", N(calc.FlechaTotal * 10, "0.0") + " mm", $"ℓ/250 = {N(r.Vao / 250 * 10, "0.0")} mm"));
            if (calc.Inferior != null) sb.Append(Kpi("As inferior", N(calc.Inferior.Area, "0.00") + " cm²", $"nec. {N(Math.Max(calc.AsNec, calc.AsMin), "0.00")} cm²"));
        }
        if (x.Ra != null)
            foreach (var kv in x.Ra.PesoPorAco.Where(q => q.Value > 0))
                sb.Append(Kpi($"Aço {kv.Key}", N(kv.Value, "0.0") + " kg", "relação do aço"));
        // volume da peça = peso próprio da análise × L / peso específico (com aba, ressalto e a seção poligonal)
        double gc = c.Dados.Valores.Numero("PesoEspecifico") > 0 ? c.Dados.Valores.Numero("PesoEspecifico") / 100 : 25;
        sb.Append(Kpi("Concreto", N(r.PPViga * r.L / 100 / gc, "0.000") + " m³", c.Dados.Poligonal ? "volume da peça (seção poligonal)" : "volume da peça"));
        return sb.Append("</div>").ToString();
    }

    private static string AbaRelatorio(Ctx x)
    {
        var c = x.C; var r = c.Analise; var calc = c.Calculo;
        var sb = new StringBuilder(Cabecalho(x));
        sb.Append("<div class=\"cols2\"><div><h4>Reações de apoio (características e de cálculo)</h4>");
        var lin = new List<string[]>();
        foreach (var m in r.Modelos)
            foreach (var (lado, sel) in new[] { ("esquerdo", (Func<(double E, double D), double>)(t => t.E)), ("direito", t => t.D) })
            {
                double g = sel(m.Reacoes[CasoViga.PP]) + sel(m.Reacoes[CasoViga.CP]), q = sel(m.Reacoes[CasoViga.SC]);
                lin.Add(new[] { m.Nome, lado, x.F(g), x.F(q), x.F(c.Dados.Coef.GamaG * g + c.Dados.Coef.GamaQ * q) });
            }
        sb.Append(Tabela(new[] { "Modelo", "Apoio", "G", "Q", "Rd = γg·G + γq·Q" }, lin, numericas: new[] { false, false, true, true, true }));
        sb.Append("<h4>Cargas</h4>");
        var e = c.Dados.Entrada; var u = x.U;
        var cg = new List<string[]>
        {
            new[] { r.PPPorTrecho ? "PP,viga (calculado, média dos trechos)" : "PP,viga (calculado)", u.Texto("kN/m", r.PPViga) },
            new[] { "Laje PP / CP / SC", $"{u.Texto("kN/m", e.LajePP.Linear)} / {u.Texto("kN/m", e.LajeCP.Linear)} / {u.Texto("kN/m", e.LajeSC.Linear)}" },
            new[] { "CP,viga / SC,viga", $"{u.Texto("kN/m", e.VigaCP)} / {u.Texto("kN/m", e.VigaSC)}" },
            new[] { "Totais PP / CP / SC", $"{u.Texto("kN/m", r.Linear[CasoViga.PP])} / {u.Texto("kN/m", r.Linear[CasoViga.CP])} / {u.Texto("kN/m", r.Linear[CasoViga.SC])}" },
        };
        // D59: peso próprio aplicado por trecho de seção (as letras das seções do modelo)
        if (r.PPPorTrecho)
            for (int i = 0; i < r.Trechos.Count && i < r.PPTrechos.Count; i++)
                cg.Insert(1 + i, new[] { $"PP,viga trecho {(char)('A' + i)} ({x.T(r.Trechos[i].Secao)}, x = {N(r.Trechos[i].X0, "0.#")} a {N(r.Trechos[i].X1, "0.#")} cm)", u.Texto("kN/m", r.PPTrechos[i]) });
        foreach (var p in e.Pontuais) cg.Add(new[] { $"Pontual em x = {N(p.X, "0")} cm", $"G {x.F(p.G)} · Q {x.F(p.Q)}" });
        sb.Append(Tabela(new[] { "Carga", "Valor" }, cg, numericas: new[] { false, true }));
        sb.Append("<h4>Armadura proposta</h4>").Append(Lista(calc.ResumoProposta().Select(x.T)));
        sb.Append("</div><div><h4>Relação do aço</h4>").Append(TabelaRa(x.Ra, x.Cfg, c.Folha.Detalhamento)).Append("<h4>Posições</h4>").Append(Posicoes(x.Ra, x.Cfg)).Append("</div></div>");
        var av = RespostaJanelaViga.Avisos(c);
        if (av.Count > 0) sb.Append("<h4>Avisos do cálculo e do detalhamento</h4>").Append(Lista(av.Select(x.T), "avisos"));
        sb.Append($"<p class=\"sub\">Solver: automático (núcleo C#, SolverBarras) · análise por barra/viga · modelos {H(string.Join(" + ", r.Modelos.Select(m => m.Nome)))}.</p>");
        return sb.ToString();
    }

    private static string Passos(Ctx x, IEnumerable<PassoMemoria> passos) =>
        string.Concat(passos.Select(p => $"<section class=\"mem\"><h4>{H(x.T(p.Titulo))}</h4><ol>{string.Concat(p.Linhas.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => $"<li>{H(x.T(l))}</li>"))}</ol></section>"));

    private static string AbaMemorial(Ctx x) =>
        Passos(x, MemoriaAnaliseViga.PassosAnalise(x.C.Analise, x.C.Dados.Entrada, x.C.Calculo.Protensao).Concat(x.C.Calculo.Memoria));

    /// <summary>
    /// Validações (conferências independentes do resultado, só estática): equilíbrio das reações com as cargas de cada caso e, no
    /// modelo rotulado com carga uniforme e seção constante, Md = p·ℓ²/8 e δ = 5·p·ℓ⁴/(384·E·I).
    /// </summary>
    private static string AbaValidacoes(Ctx x) => Tabela(new[] { "Conferência", "Resultado", "Diferença", "Situação" },
        Validacoes(x.C).Select(v => new[] { v.Nome, x.T(v.Detalhe), double.IsNaN(v.Dif) ? "—" : N(v.Dif * 100, "0.00") + " %", v.Ok == true ? "OK" : v.Ok == false ? "NÃO ATENDE" : "INFORMATIVO" }),
        numericas: new[] { false, false, true, false });

    public static List<(string Nome, string Detalhe, double Dif, bool? Ok)> Validacoes(CalculoJanelaViga c)
    {
        var r = c.Analise; var l = new List<(string, string, double, bool?)>();
        double Rel(double a, double b) => Math.Abs(b) < 1e-9 ? (Math.Abs(a) < 1e-9 ? 0 : 1) : Math.Abs(a - b) / Math.Abs(b);
        double L = r.L;
        foreach (var m in r.Modelos)
            foreach (CasoViga cs in Enum.GetValues(typeof(CasoViga)))
            {
                double carga = r.Linear[cs] * L / 100 + (cs == CasoViga.CP ? c.Dados.Entrada.Pontuais.Where(p => p.X >= 0 && p.X <= L).Sum(p => p.G)
                                                       : cs == CasoViga.SC ? c.Dados.Entrada.Pontuais.Where(p => p.X >= 0 && p.X <= L).Sum(p => p.Q) : 0);
                double reac = m.Reacoes[cs].E + m.Reacoes[cs].D, dif = Rel(reac, carga);
                l.Add(($"Equilíbrio vertical, caso {cs} — {m.Nome}", $"ΣR = {N(reac, "0.00")} kN; carga = {N(carga, "0.00")} kN", dif, dif < 1e-3));
            }
        var rot = r.Modelos.FirstOrDefault(m => m.AlfaRE <= 0 && m.AlfaRD <= 0);
        bool uniforme = c.Dados.Entrada.Pontuais.Count == 0 && r.Trechos.Select(t => Math.Round(t.I)).Distinct().Count() == 1;
        if (rot != null && uniforme && r.ApoioE <= 1e-6 && r.ApoioD <= 1e-6)
        {
            double p = c.Dados.Coef.GamaG * (r.Linear[CasoViga.PP] + r.Linear[CasoViga.CP]) + c.Dados.Coef.GamaQ * r.Linear[CasoViga.SC];
            double m8 = p * Math.Pow(r.Vao / 100, 2) / 8, mm = rot.Elu.Max(q => q.M), dif = Rel(mm, m8);
            l.Add(("Md,máx do rotulado = p·ℓ²/8", $"análise {N(mm, "0.00")} kN·m; fórmula {N(m8, "0.00")} kN·m", dif, dif < 0.01));
            double ps = r.Linear[CasoViga.PP] + r.Linear[CasoViga.CP] + c.Coef().Psi2 * r.Linear[CasoViga.SC];
            double d5 = 5 * ps / 100 * Math.Pow(r.Vao, 4) / (384 * r.Ecs * r.Ic), dm = rot.Els.Max(q => q.Flecha), dd = Rel(dm, d5);
            l.Add(("Flecha elástica do rotulado = 5·p·ℓ⁴/(384·Ecs·Ic)", $"análise {N(dm * 10, "0.00")} mm; fórmula {N(d5 * 10, "0.00")} mm", dd, dd < 0.02));
        }
        else l.Add(("Md e flecha pelas fórmulas da viga biapoiada", "não se aplica (cargas pontuais, seção variável ou apoio fora da ponta)", double.NaN, null));
        var semi = r.Modelos.FirstOrDefault(m => m.AlfaRE > 0 || m.AlfaRD > 0);
        if (semi != null && rot != null)
            l.Add(("Semirrígido entre o rotulado e o engastado", $"Md,máx {N(semi.Elu.Max(q => q.M), "0.0")} ≤ rotulado {N(rot.Elu.Max(q => q.M), "0.0")} kN·m",
                double.NaN, semi.Elu.Max(q => q.M) <= rot.Elu.Max(q => q.M) + 1e-6));
        return l;
    }

    private static CoeficientesViga Coef(this CalculoJanelaViga c) => c.Dados.Coef;

    private static string AbaConsideracoes(Ctx x)
    {
        var c = x.C; var l = new List<string>
        {
            "A armadura proposta parte do padrão do escritório (o mínimo dos estribos e das barras): o cálculo não afrouxa espaçamentos nem tira barras do padrão.",
            "Envoltória conservadora dos modelos rotulado e semirrígido (fator de restrição αR, NBR 9062 5.1.2.3) com a rigidez secante da NBR 6118 15.7.3.",
            "As negativas saem do modelo semirrígido e não se somam à armadura superior existente.",
            "Zonas de estribos com divisas exatas (sem estribos colados); a divisa pertence à zona seguinte.",
            "O desenho da folha é o detalhamento do template com a armadura proposta — o mesmo que \"Colocar no CAD\" leva ao desenho.",
        };
        if (c.Dados.Protendida) l.Add("Viga protendida: a passiva inferior é a que falta ao ELU com as cordoalhas e à tração no ato.");
        l.AddRange(c.Calculo.ResumoProposta());
        var sb = new StringBuilder("<ul class=\"consid\">" + string.Concat(l.Select(s => $"<li>{H(x.T(s))}</li>")) + "</ul>");
        var av = RespostaJanelaViga.Avisos(c);
        if (av.Count > 0) sb.Append("<h4>Avisos</h4>").Append(Lista(av.Select(x.T), "avisos"));
        return sb.ToString();
    }

    // ------------------------------------------------------------------ abas da protensão

    private static ProtensaoModelo Pior(ResultadoProtensao rp) => rp.Modelos.OrderBy(m => m.MRdSobreMSdMin).First();

    /// <summary>Célula classificada por um item de verificação do modelo (as cores da aba Verificações, D71).</summary>
    private static Cel PorItem(string texto, ItemVerificacao it, bool n = true)
    {
        if (it == null) return new Cel(texto, "", "", n);
        var k = CriterioLimite.Classe(it.Ok, it.Uso);
        string uso = double.IsNaN(it.Uso) ? "" : $"; uso {CriterioLimite.UsoTexto(it.Uso)}";
        return new Cel(texto, CriterioLimite.Css(k), $"{it.Codigo}: {CriterioLimite.Rotulo(k)}{uso}", n);
    }

    private static ItemVerificacao Item(ProtensaoModelo m, string cod, Func<ItemVerificacao, bool> f = null) =>
        m.Itens.FirstOrDefault(i => i.Codigo == cod && (f == null || f(i)));

    /// <summary>Classe de uma tensão diante dos limites que valem para a combinação e a fibra (o pior deles), com a dica dos códigos.</summary>
    private static Cel PorLimites(string texto, ProtensaoModelo m, CombinacaoProtensao cb, FibraTensao fib, double v, bool? tracao, int i = -1)
    {
        // D73: só os limites que se aplicam na estação (o ELS-D, onde há protensão transferida)
        var lims = m.LimitesTensao.Where(l => l.Vale(cb, fib) && (tracao == null || l.Tracao == tracao.Value) && l.AplicaEm(i)).ToList();
        if (lims.Count == 0 || double.IsNaN(v)) return new Cel(texto, "", "", true);
        var k = lims.Select(l => l.Classe(v)).Aggregate(ClasseLimite.Neutro, CriterioLimite.Pior);
        string tit = string.Join("; ", lims.Select(l => $"{l.Codigo} {(l.Tracao ? "≤" : "≥")} {N(l.Limite, "0.00")} (uso {CriterioLimite.UsoTexto(l.Uso(v))})"));
        return new Cel(texto, CriterioLimite.Css(k), tit + " — " + CriterioLimite.Rotulo(k), true);
    }

    private static string AbaSecao(Ctx x)
    {
        var rp = x.C.Calculo.Protensao; var S = rp.Secao;
        var sb = new StringBuilder("<div class=\"cols2\"><div><h4>Seção pré-moldada (vão)</h4>");
        sb.Append(Tabela(new[] { "Propriedade", "Valor" }, new[]
        {
            new[] { "Área A", N(S.A, "0") + " cm²" }, new[] { "Altura h", N(S.H, "0.#") + " cm" }, new[] { "CG a partir do fundo yc", N(S.Yc, "0.00") + " cm" },
            new[] { "Inércia I", N(S.I, "0") + " cm⁴" }, new[] { "Wi (base) / Ws (topo)", $"{N(S.Wi, "0")} / {N(S.Ws, "0")} cm³" },
            new[] { "Menor largura bw,mín", N(S.BwMin, "0.#") + " cm" }, new[] { "Perímetro u / espessura fictícia", $"{N(S.U, "0")} cm / {N(rp.EspessuraFicticia, "0.#")} cm" },
        }, numericas: new[] { false, true }));
        var m = Pior(rp); var C = m.SecaoFinal;
        if (rp.Capa > 0 && C != null)
        {
            sb.Append("<h4>Seção composta (capa homogeneizada)</h4>").Append(Tabela(new[] { "Propriedade", "Valor" }, new[]
            {
                C.Hn > 0
                    // nervura sob a mesa
                    ? new[] { "Nervura (b,2ºestágio × h,laje) / capa (e,laje × bf)", $"{N(C.Bn, "0.#")} × {N(C.Hn, "0.#")} cm / {N(C.Hc, "0.#")} × {N(C.Bc, "0.#")} cm" }
                    : new[] { "Capa: espessura / largura colaborante", $"{N(rp.Capa, "0.#")} cm / {N(C.Bc, "0.#")} cm" }, new[] { "Relação dos módulos nL", N(C.NL, "0.000") },
                new[] { "Área / altura", $"{N(C.A, "0")} cm² / {N(C.H, "0.#")} cm" }, new[] { "yc / I", $"{N(C.Yc, "0.00")} cm / {N(C.I, "0")} cm⁴" },
                new[] { "W na base / no topo da viga / no topo da capa", $"{N(C.WiB, "0")} / {N(C.WsB, "0")} / {N(C.WsL, "0")} cm³" },
            }, numericas: new[] { false, true }));
        }
        sb.Append("<h4>Materiais</h4>").Append(Tabela(new[] { "Material", "Valor" }, new[]
        {
            new[] { "fck / fckj (liberação)", $"{N(rp.Fck, "0.#")} / {N(rp.Fckj, "0.#")} MPa" }, new[] { "Eci / Eci,j / Ecs", $"{N(rp.Eci, "0")} / {N(rp.Ecij, "0")} / {N(rp.Ecs, "0")} MPa" },
            new[] { "Aço de protensão", $"CP-190 RB: fptk = {N(rp.Fptk, "0")} MPa, fpyd = {N(rp.Fpyd, "0")} MPa, Ep = {N(rp.Ep / 1000, "0")} GPa" },
            new[] { "Nível de protensão (Tabela 13.4)", rp.Nivel == 1 ? "1 — parcial" : rp.Nivel == 2 ? "2 — limitada" : "3 — completa" },
        }, numericas: new[] { false, true }));
        sb.Append("</div><div><h4>Grupos de cordoalhas (traçado reto, pré-tração)</h4>");
        sb.Append(Tabela(new[] { "Grupo", "Fiada", "y (cm)", "n × ø", "Ap (cm²)", "F (tf/cord.)", "σpi (MPa)", "Isol. E / D (cm)", "Trecho (cm)", "ℓbpt (cm)", "x na seção (cm)" },
            rp.Grupos.Select(g => new[]
            {
                g.Linha.ToString(CultureInfo.InvariantCulture), g.Fiada.ToString(CultureInfo.InvariantCulture), N(g.Y, "0.#"), $"{g.Quantidade} × {Fmt.N(g.Bitola, "0.0")}",
                N(g.Ap, "0.000"), N(g.ForcaTf, "0.0#"), N(g.SigmaPi, "0"), $"{N(g.IsolE, "0")} / {N(g.IsolD, "0")}", $"{N(g.Ini, "0")} a {N(g.Fim, "0")}", N(g.Lbpt, "0"),
                string.Join("; ", g.PosicoesX.Select(p => N(p, "0.#"))),
            }), numericas: new[] { false, true, true, false, true, true, true, true, false, true, false }));
        sb.Append($"<p class=\"sub\">Excentricidade da resultante no meio do vão (P∞): e = {N(m.Excentricidade[m.IMeio], "0.00")} cm abaixo do CG.</p></div></div>");
        return sb.ToString();
    }

    private static string AbaPerdas(Ctx x)
    {
        var rp = x.C.Calculo.Protensao; var m = Pior(rp); int i = m.IMeio;
        var lin = new List<Cel[]>(); var termos = new List<string[]>();
        for (int g = 0; g < rp.Grupos.Count; g++)
        {
            var gr = rp.Grupos[g]; var s = m.Grupos[g];
            double tot = gr.SigmaPi > 0 ? 100 * (1 - s.SigmaInf[i] / gr.SigmaPi) : 0;
            string nomeG = $"grupo {gr.Linha} (";
            var kp1 = Item(m, "KP1", q => q.Descricao.Contains(nomeG)); var kp2 = Item(m, "KP2", q => q.Descricao.Contains(nomeG));
            lin.Add(new[]
            {
                (Cel)gr.Linha.ToString(CultureInfo.InvariantCulture), PorItem(N(gr.SigmaPi, "0"), kp1), N(gr.PerdaAncoragem, "0.0"), N(gr.PerdaRelaxacaoInicial, "0.0"), N(gr.Sigma1, "0"),
                N(s.PerdaEncurtamento[i], "0.0"), N(s.Sigma0[i], "0"), PorItem(kp2 == null ? "—" : $"{N(kp2.Valor, "0")} (x = {N(kp2.X, "0")})", kp2),
                N(s.PerdaRetracao[i], "0.0"), N(s.PerdaFluencia[i], "0.0"), N(s.PerdaRelaxacao[i], "0.0"), N(s.SigmaInf[i], "0"), N(tot, "0.0"),
            });
            var cg = s.Contas; var cm = m.Contas;
            if (cg != null && cm != null)
                termos.Add(new[]
                {
                    gr.Linha.ToString(CultureInfo.InvariantCulture), N(cg.Ey, "0.00"), N(cg.SigmaCp0g[i], "0.00"), N(cm.AlfaPj, "0.000"), N(cg.Psi1000Inf[i] * 100, "0.00"),
                    N(cg.PsiInf[i] * 100, "0.00"), N(cg.Chi[i], "0.0000"), N(cm.Eta[i], "0.000"), N(cm.RhoP, "0.00000"), N(cm.AlfaP28, "0.000"), N(cg.Den[i], "0.0000"),
                });
        }
        var sb = new StringBuilder(Legenda());
        sb.Append($"<h4>Tensões e perdas por grupo no meio do vão (x = {N(m.X[i], "0")} cm, MPa) — {H(m.Nome)}</h4>");
        sb.Append(TabelaC(new[] { "Grupo", "σpi (KP1)", "Acomodação", "Relax. inicial", "σ1", "Encurt. elástico", "σp0", "σp0 máx. (KP2)", "Retração", "Fluência", "Relaxação", "σp∞", "Perda total %" }, lin,
            numericas: Enumerable.Repeat(true, 13).ToList()));
        if (termos.Count > 0)
            sb.Append("<h4>Termos das perdas no meio do vão</h4>").Append(Tabela(new[] { "Grupo", "eg (cm)", "σc,g = σc,p0g (MPa)", "αp,j", "ψ1000 (%)", "ψ∞ (%)", "χ", "η", "ρp", "αp", "denominador" },
                termos, numericas: Enumerable.Repeat(true, 11).ToList()));
        sb.Append("<h4>Forças no meio do vão</h4>").Append(Tabela(new[] { "Força", "Valor" }, new[]
        {
            new[] { "Pi (antes da liberação)", x.F(m.Pi[i], "0.0") }, new[] { "P0 (depois das perdas imediatas)", x.F(m.P0[i], "0.0") }, new[] { "P∞ (tempo infinito)", x.F(m.PInf[i], "0.0") },
            new[] { "Perda total Pi → P∞", N(m.PerdaTotalPctMeio, "0.0") + " %" },
        }, numericas: new[] { false, true }));
        sb.Append($"<p class=\"sub\">Perdas progressivas pelo processo simplificado (NBR 6118 9.6.3.4.2) com φ(t∞, t0) = {N(rp.Fluencia, "0.00")}, εcs = {N(rp.RetracaoPorMil, "0.000")} ‰ e espessura fictícia {N(rp.EspessuraFicticia, "0.#")} cm (Tabela 8.1); encurtamento elástico resolvido para todos os grupos juntos (9.6.3.3.2.1).</p>");
        if (m.Contas != null)
            sb.Append(PassoAPasso($"perdas de cada grupo no meio do vão ({m.Nome.ToLowerInvariant()})",
                Enumerable.Range(0, rp.Grupos.Count).Select(g => PassoAPassoProtensao.PerdasGrupo(rp, m, g, i))));
        return sb.ToString();
    }

    private static readonly (CombinacaoProtensao Cb, string Nome)[] NomesCombinacao =
    {
        (CombinacaoProtensao.Ato, "Ato da protensão (γp·P0)"), (CombinacaoProtensao.ConcretagemInicio, "Concretagem da capa (P0)"),
        (CombinacaoProtensao.ConcretagemInfinito, "Concretagem da capa (P∞)"), (CombinacaoProtensao.Permanente, "Permanente (P∞)"),
        (CombinacaoProtensao.Rara, "Rara"), (CombinacaoProtensao.Frequente, "Frequente"), (CombinacaoProtensao.QuasePermanente, "Quase permanente"),
    };

    private static string AbaTensoes(Ctx x)
    {
        var rp = x.C.Calculo.Protensao;
        var sb = new StringBuilder(Legenda());
        sb.Append($"<p class=\"sub\">Nível de protensão {rp.Nivel}: {(rp.Nivel == 3 ? "ELS-F na rara e ELS-D na frequente" : rp.Nivel == 2 ? "ELS-F na frequente e ELS-D na quase permanente" : "ELS-W (abertura de fissuras) na frequente — sem limite de tração nas tensões")}. " +
                  "Nas combinações de serviço a verificação inclui a permanente sozinha (sem a carga variável). Passe o mouse numa célula colorida para ver o código e o limite.</p>");
        foreach (var m in rp.Modelos)
        {
            sb.Append($"<h4>{H(m.Nome)} — tensões normais (MPa, tração +)</h4>");
            var lin = new List<Cel[]>();
            foreach (var (cb, nome) in NomesCombinacao)
            {
                if (!m.Tensoes.TryGetValue(cb, out var t)) continue;
                int iTmax = Arg(t.Topo, true), iBmax = Arg(t.Base, true), iTmin = Arg(t.Topo, false), iBmin = Arg(t.Base, false);
                Cel V(double[] a, int k, FibraTensao f, bool tracao) => PorLimites($"{N(a[k])} (x = {N(m.X[k], "0")})", m, cb, f, a[k], tracao, k);
                Cel capa = new Cel("—", "", "", true);
                if (t.TopoCapa != null && t.TopoCapa.Any(v => !double.IsNaN(v)))
                {
                    int iC = Arg(t.TopoCapa, false);
                    capa = PorLimites($"{N(t.TopoCapa[iC])} (x = {N(m.X[iC], "0")})", m, cb, FibraTensao.TopoCapa, t.TopoCapa[iC], false, iC);
                }
                lin.Add(new[] { (Cel)nome, V(t.Topo, iTmax, FibraTensao.Topo, true), V(t.Topo, iTmin, FibraTensao.Topo, false), V(t.Base, iBmax, FibraTensao.Base, true), V(t.Base, iBmin, FibraTensao.Base, false), capa });
            }
            sb.Append(TabelaC(new[] { "Combinação", "Topo: máx", "Topo: mín", "Base: máx", "Base: mín", "Topo da capa: mín" }, lin, numericas: new[] { false, true, true, true, true, true }));
            // os limites deste modelo com o valor que governa cada um
            var lims = new List<Cel[]>();
            foreach (var l in m.LimitesTensao)
            {
                var (cb, i, v) = PassoAPassoProtensao.Governante(m, l);
                if (i < 0) continue;
                var k = l.Classe(v, i);
                lims.Add(new[]
                {
                    (Cel)l.Codigo, l.Rotulo, PassoAPassoProtensao.NomeFibra(l.Fibra), string.Join(", ", l.Combinacoes.Select(PassoAPassoProtensao.NomeCombinacao)),
                    new Cel($"{(l.Tracao ? "≤" : "≥")} {N(l.Limite)}", "", "", true),
                    new Cel($"{N(v)} ({PassoAPassoProtensao.NomeCombinacao(cb)}, x = {N(m.X[i], "0")})", CriterioLimite.Css(k), CriterioLimite.Rotulo(k), true),
                    new Cel(CriterioLimite.UsoTexto(l.Uso(v)), CriterioLimite.Css(k), "", true), l.Referencia,
                });
            }
            if (lims.Count > 0)
                sb.Append($"<h4>Limites verificados — {H(m.Nome)}</h4>").Append(TabelaC(new[] { "Código", "Limite", "Fibra", "Combinações", "Limite (MPa)", "Valor que governa (MPa)", "Uso", "Referência" },
                    lims, numericas: new[] { false, false, false, false, true, true, true, false }));
            if (m.Contas != null && m.LimitesTensao.Count > 0)
                sb.Append(PassoAPasso($"decomposição da tensão que governa cada limite ({m.Nome.ToLowerInvariant()})",
                    m.LimitesTensao.Select(l => PassoAPassoProtensao.TensaoQueGoverna(rp, m, l))));
        }
        sb.Append("<h4>Valores de referência</h4>").Append(Tabela(new[] { "Limite", "Valor (MPa)", "Referência" }, new[]
        {
            new[] { "Tração no ato: 1,2·fctm,j", N(rp.LimiteTracaoAto), "NBR 6118, 17.2.4.3.2 b" }, new[] { "Compressão no ato: 0,7·fckj", N(rp.LimiteCompressaoAto), "NBR 6118, 17.2.4.3.2 a" },
            new[] { "ELS-F: α·fctk,inf", N(rp.Fctf), "NBR 6118, 13.4.2" }, new[] { "Compressão quase permanente: 0,45·fck", N(rp.LimiteCompressaoQP), "NBR 6118, 17.2.4.4.1" },
            new[] { "Compressão frequente/rara: 0,6·fck", N(rp.LimiteCompressaoFrequente), "NBR 6118, 17.2.4.4.1" },
        }, numericas: new[] { false, true, false }));
        return sb.ToString();
    }

    private static int Arg(double[] a, bool maior) { int b = 0; for (int i = 1; i < a.Length; i++) if (!double.IsNaN(a[i]) && (double.IsNaN(a[b]) || (maior ? a[i] > a[b] : a[i] < a[b]))) b = i; return b; }

    private static string AbaFlexao(Ctx x)
    {
        var rp = x.C.Calculo.Protensao; var k = x.C.Dados.Coef;
        var sb = new StringBuilder(Legenda());
        foreach (var m in rp.Modelos)
        {
            int i = m.IMeio;
            var kp20 = Item(m, "KP20"); var kp21 = Item(m, "KP21"); var kp25 = Item(m, "KP25");
            sb.Append($"<h4>{H(m.Nome)}</h4>").Append(TabelaC(new[] { "Grandeza", "Valor" }, new[]
            {
                new Cel[] { "MSd no meio do vão", new Cel(x.M(m.MSd[i], "0.0"), "", "", true) },
                new Cel[] { "MRd no meio (Ap + As) / só Ap", new Cel($"{x.M(m.MRdMeio, "0.0")} / {x.M(m.MRdMeioSoAp, "0.0")}", "", "", true) },
                new Cel[] { "MSd ≤ MRd na seção de menor MRd/MSd (KP20)", PorItem(kp20 == null ? "—" : $"{x.M(kp20.Valor, "0.0")} ≤ {x.M(kp20.Limite, "0.0")} (x = {N(kp20.X, "0")} cm)", kp20) },
                new Cel[] { "MRd/MSd mínimo", new Cel($"{N(m.MRdSobreMSdMin, "0.00")} em x = {N(m.XMRdSobreMSdMin, "0")} cm", "", "", true) },
                new Cel[] { "x/d máximo no vão (KP25)", PorItem($"{N(m.XdMax, "0.000")} ≤ {N(kp25?.Limite ?? double.NaN, "0.00")} (x = {N(m.XXdMax, "0")} cm; no meio {N(m.XdMeio, "0.000")})", kp25) },
                new Cel[] { "MRd ≥ Md,mín = 0,8·W0·fctk,sup em todo o vão (KP21)", PorItem($"{x.M(m.MRdNoMdMin, "0.0")} ≥ {x.M(m.MdMin, "0.0")} (x = {N(m.XMdMin, "0")} cm)", kp21) },
                new Cel[] { "σpd da camada mais baixa no meio", new Cel(N(m.SigmaPdMeio, "0") + " MPa", "", "", true) },
                new Cel[] { "σsd da passiva inferior no meio", new Cel(m.SigmaSdPassiva == null || double.IsNaN(m.SigmaSdPassiva[i]) ? "—" : N(m.SigmaSdPassiva[i], "0") + " MPa", "", "", true) },
            }, numericas: new[] { false, true }));
            if (m.SigmaPdCamadas != null)
                sb.Append("<h4>Tensão de cada grupo no ELU, meio do vão</h4>").Append(Tabela(new[] { "Grupo", "y (cm)", "σpd (MPa)" },
                    rp.Grupos.Select((g, q) => new[] { g.Linha.ToString(CultureInfo.InvariantCulture), N(g.Y, "0.#"), N(m.SigmaPdCamadas[q][i], "0") }), numericas: new[] { false, true, true }));
            if (m.MRdNeg != null)
            {
                var kp23 = Item(m, "KP23"); var kp32 = Item(m, "KP32");
                sb.Append(TabelaC(new[] { "Momento negativo", "Valor" }, new[]
                {
                    // D73: com capa não há KP23 (a negativa é a da capa, KP24)
                    kp23 != null ? new Cel[] { "|MSd| ≤ MRd− (KP23)", PorItem($"{x.M(kp23.Valor, "0.0")} ≤ {x.M(kp23.Limite, "0.0")} (x = {N(kp23.X, "0")} cm)", kp23) }
                        : new Cel[] { $"Negativa na capa (KP24, d = {N(m.DNegativaCapa, "0.0")} cm)", PorItem(m.AsNecNeg == null ? "—" : $"{N(m.AsNecNeg.Where(a => !double.IsNaN(a)).DefaultIfEmpty(0).Max(), "0.00")} cm²", Item(m, "KP24")) },
                    new Cel[] { "x/d no negativo (KP32)", PorItem(kp32 == null ? "—" : $"{N(kp32.Valor, "0.000")} ≤ {N(kp32.Limite, "0.00")}", kp32) },
                }, numericas: new[] { false, true }));
            }
            if (m.MRdConstrucao != null)
            {
                var kp13 = Item(m, "KP13");
                sb.Append(TabelaC(new[] { "Concretagem da capa (peça sozinha)", "Valor" }, new[]
                {
                    new Cel[] { "MSd ≤ MRd da peça (KP13)", PorItem(kp13 == null ? "—" : $"{x.M(kp13.Valor, "0.0")} ≤ {x.M(kp13.Limite, "0.0")} (x = {N(kp13.X, "0")} cm)", kp13) },
                }, numericas: new[] { false, true }));
            }
            if (m.Contas != null) sb.Append(PassoAPasso($"ELU de flexão na seção que governa ({m.Nome.ToLowerInvariant()})", new[] { PassoAPassoProtensao.FlexaoQueGoverna(rp, m, k.GamaG, k.GamaQ) }));
        }
        // a armadura passiva: a pior verificação entre os modelos (a mesma da aba Verificações)
        ItemVerificacao PiorItem(string cod) => rp.Modelos.SelectMany(q => q.Itens).Where(q => q.Codigo == cod).OrderByDescending(q => q.Ok == false ? 1 : 0).ThenByDescending(q => q.Utilizacao)
            .ThenByDescending(q => double.IsNaN(q.Limite) && !double.IsNaN(q.Valor) ? q.Valor : 0).FirstOrDefault();
        var k22 = PiorItem("KP22"); var k7 = PiorItem("KP7"); var k8 = PiorItem("KP8"); var k24 = PiorItem("KP24"); var k33 = PiorItem("KP33"); var k34 = PiorItem("KP34");
        sb.Append(TabelaC(new[] { "Armadura passiva necessária (envoltória)", "cm²" }, new[]
        {
            new Cel[] { "Inferior, ELU com as cordoalhas (com Md,mín e construção) — KP22", PorItem($"{N(rp.AsPassivaNec, "0.00")} (tem {N(rp.Passiva.As, "0.00")})", k22) },
            new Cel[] { "Inferior, tração no ato — KP8", PorItem($"{N(rp.AsAtoBase, "0.00")} (tem {N(rp.Passiva.As, "0.00")})", k8) },
            new Cel[] { "Superior, tração no ato — KP7", PorItem($"{N(rp.AsAtoTopo, "0.00")} (tem {N(rp.Passiva.AsSup, "0.00")})", k7) },
            new Cel[] { "Superior, compressão para o x/d do momento positivo — KP34", k34 == null ? new Cel("não precisa", "", "", true)
                : PorItem($"{(double.IsInfinity(rp.AsCompNec) ? "não resolve" : N(rp.AsCompNec, "0.00"))} (tem {N(rp.Passiva.AsSup, "0.00")})", k34) },
            new Cel[] { rp.Capa > 0 ? "Negativa da ligação, na capa (detalhar) — KP24" : "Superior, momento negativo — KP24",
                PorItem(rp.Capa > 0 ? N(rp.AsNegNec, "0.00") : $"{N(rp.AsNegNec, "0.00")} (tem {N(rp.Passiva.AsSup, "0.00")})", k24) },
            new Cel[] { "Taxa mínima As + Ap ≥ 0,15 %·Ac — KP33", PorItem(k33 == null ? "—" : $"{N(k33.Valor, "0.00")} ≥ {N(k33.Limite, "0.00")}", k33) },
            new Cel[] { "Considerada no cálculo: inferior / superior", new Cel($"{N(rp.Passiva.As, "0.00")} / {N(rp.Passiva.AsSup, "0.00")}", "", "", true) },
        }, numericas: new[] { false, true }));
        return sb.ToString();
    }

    /// <summary>Estações para as tabelas por seção: pontas, apoios, d dos apoios, quartos e meio.</summary>
    internal static List<int> Estacoes(ProtensaoModelo m, int n = 0)
    {
        var xs = m.X; double L = xs[xs.Length - 1], d = m.AlturaUtil[m.IMeio];
        var alvo = n > 0 ? Enumerable.Range(0, n + 1).Select(k => L * k / n).ToList()
                         : new List<double> { m.Xa, m.Xa + d, (m.Xa + m.Xb) / 4 + m.Xa * 0.75, (m.Xa + m.Xb) / 2, m.Xb - ((m.Xb - m.Xa) / 4), m.Xb - d, m.Xb };
        return alvo.Select(a => { int b = 0; for (int i = 1; i < xs.Length; i++) if (Math.Abs(xs[i] - a) < Math.Abs(xs[b] - a)) b = i; return b; }).Distinct().OrderBy(i => i).ToList();
    }

    /// <summary>VSd ≤ VRd2 numa estação, com o critério da KP26 (VSd ≤ VRd2, sem tolerância).</summary>
    private static Cel PorBielas(string texto, ProtensaoModelo m, int i)
    {
        double uso = m.VSd[i] / m.VRd2[i];
        var k = CriterioLimite.Classe(ToleranciaVerificacao.Atende(m.VSd[i], m.VRd2[i], true), uso);
        return new Cel(texto, CriterioLimite.Css(k), $"KP26: VSd/VRd2 = {N(uso, "0.00")} — {CriterioLimite.Rotulo(k)}", true);
    }

    private static string AbaCisalhamento(Ctx x)
    {
        var rp = x.C.Calculo.Protensao; var sb = new StringBuilder(Legenda());
        foreach (var m in rp.Modelos)
        {
            var kp26 = Item(m, "KP26");
            sb.Append($"<h4>{H(m.Nome)} — VSd/VRd2 máx. = {N(m.VSdSobreVRd2Max, "0.00")} em x = {N(m.XVSdSobreVRd2Max, "0")} cm</h4>");
            var ct = m.Contas;
            sb.Append(TabelaC(new[] { "x (cm)", "VSd", "VRd2", "VSd/VRd2", "Vc0", "M0", "MSd (do Vc)", "Vc", "Asw/s cortante", "Asw/s mínimo", "Asw/s (cm²/m)", "d (cm)", "bw (cm)" },
                Estacoes(m).Select(i => new[]
                {
                    (Cel)N(m.X[i], "0"), PorBielas(x.F(m.VSd[i], "0.0"), m, i), x.F(m.VRd2[i], "0.0"), PorBielas(N(m.VSd[i] / m.VRd2[i], "0.00"), m, i),
                    m.Vc0 == null ? "—" : x.F(m.Vc0[i], "0.0"), m.M0 == null ? "—" : x.M(m.M0[i], "0.0"), ct == null ? "—" : x.M(ct.MSdVc[i] / 100, "0.0"), x.F(m.Vc[i], "0.0"),
                    ct == null ? "—" : N(ct.AswCortante[i] * 100, "0.00"), ct == null ? "—" : N(ct.AswMinimo[i] * 100, "0.00"), N(m.Asw[i], "0.00"), N(m.AlturaUtil[i], "0.0"), N(m.Bw[i], "0.0"),
                }), numericas: Enumerable.Repeat(true, 13).ToList()));
            if (ct != null) sb.Append(PassoAPasso($"cisalhamento na seção que governa ({m.Nome.ToLowerInvariant()})", PassoAPassoProtensao.CortanteQueGoverna(rp, m)));
        }
        // estribos propostos × o necessário com torção e suspensão (KP27, do cálculo da viga)
        var kp27 = x.C.Calculo.Verificacoes.FirstOrDefault(v => v.Codigo == "KP27");
        if (kp27 != null)
        {
            var k = kp27.Situacao == SituacaoVerificacao.NaoAtende ? ClasseLimite.NaoAtende : CriterioLimite.Classe(true, kp27.Uso);
            sb.Append(TabelaC(new[] { "Estribos propostos × necessário com a protensão, a torção e a suspensão (KP27)", "Valor" }, new[]
            {
                new Cel[] { H(kp27.Descricao), new Cel($"{kp27.Valor} {kp27.Limite}", CriterioLimite.Css(k), CriterioLimite.Rotulo(k), true) },
            }, numericas: new[] { false, true }));
        }
        sb.Append("<p class=\"sub\">Modelo I (NBR 6118 17.4.2.2), Vc = Vc0·(1 + M0/MSd,máx) ≤ 2·Vc0 com M0 pela protensão (0,9·P∞); bw = menor largura ao longo de d. " +
                  "Asw/s = máx(cortante; mínimo), sem a torção e a suspensão (essas entram na KP27).</p>");
        return sb.ToString();
    }

    private static string AbaFissuras(Ctx x)
    {
        var rp = x.C.Calculo.Protensao; var sb = new StringBuilder(Legenda());
        foreach (var m in rp.Modelos)
        {
            double wk = m.Wk.Where(w => !double.IsNaN(w)).DefaultIfEmpty(0).Max();
            var kp19 = Item(m, "KP19");
            sb.Append($"<h4>{H(m.Nome)} — wk máx. = {N(wk, "0.000")} mm (combinação frequente){(kp19 == null ? " — informativo (no nível " + rp.Nivel + " valem as tensões)" : "")}</h4>");
            if (m.FissuraCritica.Count == 0) sb.Append("<p class=\"vazio\">Sem fissuração na combinação frequente (tração abaixo de α·fctk,inf) ou nível de protensão sem verificação de wk.</p>");
            else sb.Append(TabelaC(new[] { "Camada de controle", "x (cm)", "σs (MPa)", "Acr (cm²)", "ρr", "wk (mm)" },
                m.FissuraCritica.Select(f => new[]
                {
                    (Cel)(f.Nome + (f.Negativo ? " (negativo)" : "")), N(f.X, "0"), N(f.SigmaS, "0"), N(f.Acr, "0"), N(f.Rho, "0.0000"),
                    kp19 == null ? (Cel)N(f.Wk, "0.000")
                                 : new Cel(N(f.Wk, "0.000"), CriterioLimite.Css(CriterioLimite.Classe(ToleranciaVerificacao.Atende(f.Wk, 0.2, true), f.Wk / 0.2)), "KP19: wk ≤ 0,2 mm", true),
                }), numericas: new[] { false, true, true, true, true, true }));
            if (m.FissuraCritica.Count > 0) sb.Append(PassoAPasso($"abertura de fissuras ({m.Nome.ToLowerInvariant()})", new[] { PassoAPassoProtensao.Fissuras(m) }));
        }
        var kp30 = x.C.Calculo.Verificacoes.FirstOrDefault(v => v.Codigo == "KP30");
        sb.Append("<h4>Fretagem nas pontas</h4>").Append(TabelaC(new[] { "Grandeza", "Valor" }, new[]
        {
            new Cel[] { "Pi = Σ n·Ap·σ1 (cada ponta)", new Cel(x.F(rp.ForcaFretagem, "0.0"), "", "", true) },
            new Cel[] { "As = 0,04·Pi/fs (fs = 140 MPa = 14 kN/cm²)", new Cel(N(rp.AsFretagem, "0.00") + " cm²", kp30 == null ? "" : "c-conf", "KP30: conferir os estribos detalhados na zona", true) },
            new Cel[] { "Zona (h/4)", new Cel(N(rp.ZonaFretagem, "0") + " cm", "", "", true) },
        }, numericas: new[] { false, true }));
        return sb.ToString();
    }

    private static string AbaFlechas(Ctx x)
    {
        var rp = x.C.Calculo.Protensao; var sb = new StringBuilder(Legenda());
        var lin = new List<Cel[]>();
        foreach (var m in rp.Modelos)
        {
            double l = m.Xb - m.Xa;
            int ia = Arg(m.FlechaAto, false), it = Arg(m.FlechaInfinita.Select(Math.Abs).ToArray(), true), iq = Arg(m.FlechaVariavel.Select(Math.Abs).ToArray(), true);
            var kp28 = Item(m, "KP28"); var kp29 = Item(m, "KP29");
            lin.Add(new[]
            {
                (Cel)m.Nome, new Cel($"{N(m.FlechaAto[ia] * 10, "0.0")} (x = {N(m.X[ia], "0")})", "", "", true), new Cel(N(m.FlechaImediata[it] * 10, "0.0"), "", "", true),
                PorItem(kp28 == null ? $"{N(m.FlechaInfinita[it] * 10, "0.0")} ≤ {N(l / 250 * 10, "0.0")}" : $"{N(kp28.Valor * 10, "0.0")} ≤ {N(kp28.Limite * 10, "0.0")} (x = {N(kp28.X, "0")})", kp28),
                PorItem(kp29 == null ? $"{N(m.FlechaVariavel[iq] * 10, "0.0")} ≤ {N(l / 350 * 10, "0.0")}" : $"{N(kp29.Valor * 10, "0.0")} ≤ {N(kp29.Limite * 10, "0.0")} (x = {N(kp29.X, "0")})", kp29),
            });
        }
        sb.Append(TabelaC(new[] { "Modelo", "Ato (contraflecha −)", "Imediata (qp)", "|t∞| (qp) ≤ ℓ/250 — KP28", "|variável| ≤ ℓ/350 — KP29" }, lin, numericas: new[] { false, true, true, true, true }));
        if (rp.ModeloDaFlecha is { } mf)
        {
            int im = mf.IMeio;
            string S(double f) => f < 0 ? "para cima (contraflecha)" : "para baixo";
            sb.Append("<h4>No meio do vão (as do δ da folha e da deformada do 3D)</h4>").Append(Tabela(new[] { "Modelo", "x (cm)", "Ato", "t∞ (qp)" }, new[]
            {
                new[] { mf.Nome, N(mf.X[im], "0"), $"{N(mf.FlechaAto[im] * 10, "0.0")} — {S(mf.FlechaAto[im])}", $"{N(mf.FlechaInfinita[im] * 10, "0.0")} — {S(mf.FlechaInfinita[im])}" },
            }, numericas: new[] { false, true, true, true }));
        }
        sb.Append($"<p class=\"sub\">Flechas em mm (para baixo +). Na viga protendida, a flecha é a do cálculo da protensão (P0 + PP no ato; P∞ com as perdas, PP + CP + ψ2·SC, no tempo infinito) — não a elástica das cargas da análise. " +
                  $"t∞ = imediata × (1 + φ), φ = {N(rp.Fluencia, "0.00")} (simplificação a confirmar com o engenheiro); rigidez equivalente de 17.3.2.1.1 onde a quase permanente fissura.</p>");
        return sb.ToString();
    }

    private static string AbaReacoes(Ctx x)
    {
        var rp = x.C.Calculo.Protensao;
        var lin = new List<string[]>();
        foreach (var m in rp.Modelos)
            foreach (var (lado, q) in new[] { ("esquerdo", m.ReacaoE), ("direito", m.ReacaoD) })
                lin.Add(new[] { m.Nome, lado, x.F(q.G), x.F(q.Q), x.F(q.Hiper), x.F(q.Rd) });
        var sb = new StringBuilder(Legenda());
        sb.Append(Tabela(new[] { "Modelo", "Apoio", "G (perm.: PP + CP da análise)", "Q (var.)", "Hiperestático (P∞)", "Rd (ELU)" }, lin,
            numericas: new[] { false, false, true, true, true, true }));
        sb.Append("<p class=\"sub\">G = reação das permanentes que a protensão usa: o caso PP da análise (peça e laje) e o caso CP. O peso do 2º estágio só está aí se estiver nesses casos da análise (confira com as cargas do passo 1 da memória).</p>");
        sb.Append("<h4>Ancoragem nos apoios (18.3.2.4 b)</h4>").Append(TabelaC(new[] { "Modelo", "Apoio", "Rst = (aℓ/d)·Vd", "Fp das cordoalhas", "As que falta (cm²) — KP31" },
            rp.Modelos.SelectMany(m => new[] { ("esquerdo", m.AncoragemE), ("direito", m.AncoragemD) }.Select(t =>
            {
                var it = Item(m, "KP31", q => q.Descricao.Contains(t.Item1));
                return new[] { (Cel)m.Nome, t.Item1, new Cel(x.F(t.Item2.Rst), "", "", true), new Cel(x.F(t.Item2.Fp), "", "", true),
                    it == null ? new Cel(N(t.Item2.AsFalta, "0.00") + " (ponta com dente)", "", "", true) : PorItem($"{N(t.Item2.AsFalta, "0.00")} (tem {N(it.Valor, "0.00")})", it) };
            })),
            numericas: new[] { false, false, true, true, true }));
        return sb.ToString();
    }

    private static string AbaDetalhamento(Ctx x)
    {
        var c = x.C;
        var sb = new StringBuilder("<div class=\"cols2\"><div><h4>Armadura proposta</h4>");
        sb.Append(Lista(c.Calculo.ResumoProposta().Select(x.T)));
        var av = RespostaJanelaViga.Avisos(c);
        if (av.Count > 0) sb.Append("<h4>Avisos</h4>").Append(Lista(av.Select(x.T), "avisos"));
        sb.Append("</div><div><h4>Relação do aço</h4>").Append(TabelaRa(x.Ra, x.Cfg, c.Folha.Detalhamento)).Append("<h4>Posições</h4>").Append(Posicoes(x.Ra, x.Cfg)).Append("</div></div>");
        return sb.ToString();
    }

    private static string AbaPorSecao(Ctx x)
    {
        var rp = x.C.Calculo.Protensao; var m = Pior(rp);
        var est = Estacoes(m, 10).Union(Estacoes(m)).Distinct().OrderBy(i => i).ToList();
        var cab = new List<string> { "x (cm)", "P0", "P∞", "e (cm)", "σ ato topo", "σ ato base", "σ freq. topo", "σ freq. base", "MSd", "MRd", "x/d" };
        cab.AddRange(rp.Grupos.Select(g => $"σpd G{g.Linha}"));
        cab.AddRange(new[] { "VSd", "VRd2", "Vc0", "M0", "Vc", "Asw/s", "wk (mm)", "δ ato (mm)", "δ t∞ (mm)" });
        var kp19 = Item(m, "KP19");
        var lin = est.Select(i =>
        {
            var s = m.NaSecao(i);
            var l = new List<Cel> { N(s.X, "0"), x.F(s.P0, "0.0"), x.F(s.PInf, "0.0"), N(s.Excentricidade, "0.0") };
            double Tn(CombinacaoProtensao cb, bool topo) => s.Tensoes.TryGetValue(cb, out var t) ? (topo ? t.Topo : t.Base) : double.NaN;
            Cel Sg(CombinacaoProtensao cb, bool topo) { double v = Tn(cb, topo); return PorLimites(N(v), m, cb, topo ? FibraTensao.Topo : FibraTensao.Base, v, null, i); }
            l.AddRange(new[] { Sg(CombinacaoProtensao.Ato, true), Sg(CombinacaoProtensao.Ato, false), Sg(CombinacaoProtensao.Frequente, true), Sg(CombinacaoProtensao.Frequente, false) });
            // MSd ≤ MRd com o critério da KP20 (estações com MSd > 0, a partir da 2ª)
            var kM = i >= 1 && m.MSd[i] > 0 ? CriterioLimite.Classe(ToleranciaVerificacao.Atende(m.MSd[i], m.MRd[i], true), m.MSd[i] / m.MRd[i]) : ClasseLimite.Neutro;
            string tM = kM == ClasseLimite.Neutro ? "" : $"KP20: MSd/MRd = {N(m.MSd[i] / m.MRd[i], "0.00")} — {CriterioLimite.Rotulo(kM)}";
            l.AddRange(new[] { new Cel(x.M(s.MSd, "0.0"), CriterioLimite.Css(kM), tM, true), new Cel(x.M(s.MRd, "0.0"), CriterioLimite.Css(kM), tM, true), (Cel)N(s.Xd, "0.000") });
            l.AddRange(s.SigmaPdPorGrupo.Select(q => (Cel)N(q, "0")));
            l.AddRange(new[] { PorBielas(x.F(s.VSd, "0.0"), m, i), PorBielas(x.F(s.VRd2, "0.0"), m, i), (Cel)x.F(s.Vc0, "0.0"), x.M(s.M0, "0.0"), x.F(s.Vc, "0.0"), N(s.Asw, "0.00"),
                kp19 == null || double.IsNaN(s.Wk) ? (Cel)N(s.Wk, "0.000") : new Cel(N(s.Wk, "0.000"), CriterioLimite.Css(CriterioLimite.Classe(ToleranciaVerificacao.Atende(s.Wk, 0.2, true), s.Wk / 0.2)), "KP19: wk ≤ 0,2 mm", true),
                N(s.FlechaAto * 10, "0.0"), N(s.FlechaInfinita * 10, "0.0") });
            return (IEnumerable<Cel>)l;
        });
        var sb = new StringBuilder(Legenda());
        sb.Append($"<p class=\"sub\">{H(m.Nome)}; tensões e σpd em MPa (tração +); P, V e M nas unidades da janela; e em cm; Asw/s em cm²/m; flechas em mm.</p>");
        sb.Append("<div class=\"rolar\">").Append(TabelaC(cab, lin, cls: "tbv fixa1", numericas: Enumerable.Repeat(true, cab.Count).ToList())).Append("</div>");
        sb.Append(MapaTensoesJanela.Html(x.C, rp, Estacoes(m)));
        return sb.ToString();
    }

    private static string AbaHipoteses(Ctx x)
    {
        var rp = x.C.Calculo.Protensao;
        var sb = new StringBuilder("<h4>Hipóteses adotadas</h4>").Append(Lista(rp.Hipoteses.Select(x.T)));
        sb.Append("<h4>Escolhas a confirmar com o engenheiro</h4>").Append(Lista(new[]
        {
            "Fretagem com todas as cordoalhas (Pi = Σ n·Ap·σ1), também as isoladas.",
            "Flecha t∞ = imediata × (1 + φ).", "Ancoragem das cordoalhas até o eixo do apoio.",
        }));
        sb.Append("<p class=\"sub\">A memória de cálculo da protensão (P1 a P11), com as contas passo a passo, está na aba MEMORIAL.</p>");
        sb.Append("<h4>Referências</h4>").Append(Lista(new[]
        {
            "ABNT NBR 6118:2023 — Projeto de estruturas de concreto (9.4.5, 9.6, 13.4, 17.2, 17.3, 17.4, 18.3, 21.2).", "ABNT NBR 9062:2017 — Projeto e execução de estruturas de concreto pré-moldado.",
            "ABNT NBR 7483 — Cordoalhas de aço para estruturas de concreto protendido.",
        }));
        return sb.ToString();
    }

    // ------------------------------------------------------------------ documento exportado

    /// <summary>Folha de estilo do relatório exportado (a mesma que a página usa para o relatório e a impressão).</summary>
    public static string Estilo() => PaginaJanelaViga.EstiloRelatorio();

    /// <summary>Corpo do relatório (sem &lt;html&gt;): cabeçalho, folha, seções, fretagem e todas as abas.</summary>
    public static string Corpo(CalculoJanelaViga c, string unidades, ConfiguracaoArmadura cfg, string hospedeiro)
    {
        cfg ??= new ConfiguracaoArmadura();
        var res = RespostaJanelaViga.Montar(c, unidades, cfg);
        var sb = new StringBuilder();
        var resumo = res["resumo"];
        sb.Append($"<header class=\"rh\"><h1>{H(resumo["titulo"].Texto)}</h1><p>{H(resumo["subtitulo"].Texto)}</p>")
          .Append($"<p>PCEB · Programa de Cálculo Estrutural Brasileiro · janela de análise de viga ({H(hospedeiro)}) · {DateTime.Now.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)}</p></header>");
        sb.Append("<section class=\"pg folha-p fx\">").Append(res["folha"]["svg"].Texto.Replace("class=\"fx folha\"", "class=\"fx folha svgfolha\"")).Append("</section>");
        sb.Append("<section class=\"pg fx\"><h2>Seções com as armaduras e protensão</h2><div class=\"secs-p\">");
        foreach (var s in res["secoes"].Itens)
            sb.Append($"<figure><figcaption>{H(s["titulo"].Texto)} (x = {N(s["x"].Numero, "0.#")} cm)</figcaption>{s["svg"].Texto}<div class=\"sub\">{string.Join("<br>", s["legenda"].Itens.Select(q => H(q.Texto)))}</div></figure>");
        sb.Append("</div><h2>Tipo de fretagem adicionada</h2><div class=\"fret-p\">").Append(res["fretagem"]["svg"].Texto).Append("</div>")
          .Append(Lista(res["fretagem"]["textos"].Itens.Select(q => q.Texto))).Append("</section>");
        sb.Append("<section class=\"pg\">").Append(res["relatorio"]["cabecalho"].Texto).Append("</section>");
        foreach (var a in res["relatorio"]["abas"].Itens)
            sb.Append($"<section class=\"pg\"><h2>{H(a["titulo"].Texto)}</h2>{ParaExportar(a["html"].Texto)}</section>");
        return sb.ToString();
    }

    /// <summary>
    /// O HTML de uma aba no relatório exportado (sem JavaScript): o passo a passo aberto e, no mapa de cores, só a situação e a seção padrão
    /// (as outras, escondidas, saem do arquivo).
    /// </summary>
    internal static string ParaExportar(string html)
    {
        html = html.Replace("<details class=\"passos\">", "<details class=\"passos\" open>");
        // campos de tensões (D74): no relatório, todos os modelos, um depois do outro (sem o seletor)
        if (html.IndexOf("class=\"campos\"", StringComparison.Ordinal) >= 0)
            html = System.Text.RegularExpressions.Regex.Replace(
                System.Text.RegularExpressions.Regex.Replace(html, "(<div class=\"campovar\" data-k=\"\\d+\") hidden>", "$1>"),
                "<div class=\"campossel\">.*?</select></label></div>", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        if (html.IndexOf("class=\"mapa\"", StringComparison.Ordinal) < 0) return html;
        html = System.Text.RegularExpressions.Regex.Replace(html, "<div class=\"mapavar\" data-var=\"[^\"]*\" hidden>.*?<!--fimvar--></div>", "",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        html = System.Text.RegularExpressions.Regex.Replace(html, "<div class=\"mapasec\" data-x=\"[^\"]*\" hidden><svg.*?</svg></div>", "",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        return System.Text.RegularExpressions.Regex.Replace(html, "<div class=\"mapasel\">.*?</select></label></div>", "<p class=\"sub\">Relatório: a situação e a seção padrão (na janela, escolha outras).</p>",
            System.Text.RegularExpressions.RegexOptions.Singleline);
    }

    /// <summary>Relatório em HTML autônomo (sem recurso externo), para ler e imprimir.</summary>
    public static string Documento(CalculoJanelaViga c, string unidades, ConfiguracaoArmadura cfg, string hospedeiro) =>
        "<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">" +
        $"<title>{H(c.Dados.Nome)} — relatório PCEB</title><style>{Estilo()}</style></head><body class=\"rel\">{Corpo(c, unidades, cfg, hospedeiro)}</body></html>";
}
