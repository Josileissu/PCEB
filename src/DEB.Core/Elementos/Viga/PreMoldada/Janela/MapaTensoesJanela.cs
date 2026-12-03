using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Distribuição de uma grandeza ao longo da altura da seção numa estação: trechos lineares (z de baixo para cima, cm) — na peça e no 2º
/// estágio, que tem salto na interface (as tensões são por estágio).
/// </summary>
internal sealed class DistribuicaoAltura
{
    public List<(double Z0, double V0, double Z1, double V1, bool Capa)> Trechos { get; } = new List<(double, double, double, double, bool)>();

    public double Valor(double z)
    {
        foreach (var t in Trechos)
            if (z >= t.Z0 - 1e-9 && z <= t.Z1 + 1e-9) return t.Z1 > t.Z0 ? t.V0 + (t.V1 - t.V0) * (z - t.Z0) / (t.Z1 - t.Z0) : t.V0;
        return double.NaN;
    }

    /// <summary>O ponto de maior |valor| (z, valor; nas pontas dos trechos).</summary>
    public (double Z, double V) Extremo()
    {
        (double Z, double V) r = (double.NaN, 0);
        foreach (var t in Trechos)
            foreach (var (z, v) in new[] { (t.Z0, t.V0), (t.Z1, t.V1) })
                if (double.IsNaN(r.Z) || Math.Abs(v) > Math.Abs(r.V) + 1e-12) r = (z, v);
        return r;
    }
}

/// <summary>
/// A grandeza pintada no mapa de cores (D71). Decisão do engenheiro de 04/12/2026: a tensão normal confirmada e, além dela, "pode ser a von
/// mises, ou treska, ou resultante das tensões" — o seletor tem σ (padrão), τ = V·S/(I·b), as principais σ1 e σ2, von Mises √(σ² + 3τ²) e
/// Tresca √(σ² + 4τ²), todas por estágio (a mesma sequência de construção das tensões normais). As com sinal (σ, τ) usam a escala simétrica;
/// as de sinal único (σ1 ≥ 0, σ2 ≤ 0, Mises, Tresca), a escala de zero ao extremo.
/// </summary>
internal sealed class GrandezaMapa
{
    public const string Sigma = "sigma", Tau = "tau", Sigma1 = "s1", Sigma2 = "s2", Mises = "mises", Tresca = "tresca";
    /// <summary>As grandezas na ordem do seletor.</summary>
    public static readonly string[] Ids = { Sigma, Tau, Sigma1, Sigma2, Mises, Tresca };

    public string Id = Sigma, Nome = "", Unidade = "MPa", Formato = "0.00", Negativo = "", Positivo = "", Formula = "";
    /// <summary>Sinal único (σ1, σ2, Mises, Tresca): escala de zero ao extremo; senão, simétrica.</summary>
    public bool Sequencial;
    public Func<ProtensaoModelo, CombinacaoProtensao, int, DistribuicaoAltura> Valores;
    /// <summary>Por que a grandeza não pode ser mostrada nesta situação (null = disponível).</summary>
    public Func<ProtensaoModelo, CombinacaoProtensao, string> Indisponivel = (m, cb) => null;

    public static string NomeDe(string id) => id switch
    {
        Tau => "Tensão de cisalhamento τ",
        Sigma1 => "Tensão principal σ1 (tração)",
        Sigma2 => "Tensão principal σ2 (compressão)",
        Mises => "von Mises √(σ² + 3τ²)",
        Tresca => "Tresca √(σ² + 4τ²)",
        _ => "Tensão normal σ",
    };

    /// <summary>Tensão normal (MPa, tração +): na peça linear entre a base e o topo; no 2º estágio entre a interface e o topo da capa.</summary>
    public static GrandezaMapa TensaoNormal(double hPeca, double hTotal) => new GrandezaMapa
    {
        Id = Sigma, Nome = NomeDe(Sigma), Negativo = "compressão", Positivo = "tração",
        Formula = "σ = −P/A ± P·e/W ∓ M/W na peça e ∓ Mc/Wc na seção composta (as mesmas contas da aba TENSÕES ELS); linear em cada estágio, com salto na interface.",
        Valores = (m, cb, i) =>
        {
            var d = new DistribuicaoAltura();
            if (!m.Tensoes.TryGetValue(cb, out var t)) return d;
            d.Trechos.Add((0, t.Base[i], hPeca, t.Topo[i], false));
            // 2º estágio: o topo da capa guardado pela conta e a base dela (interface) pelas parcelas da mesma conta
            double tc = t.TopoCapa == null ? double.NaN : t.TopoCapa[i];
            double bc = m.Contas != null && m.Contas.Parcelas.TryGetValue(cb, out var pa) && pa[i] != null ? pa[i].BaseCapa : double.NaN;
            if (hTotal > hPeca + 1e-9 && !double.IsNaN(tc) && !double.IsNaN(bc)) d.Trechos.Add((hPeca, bc, hTotal, tc, true));
            return d;
        },
    };

    /// <summary>
    /// A grandeza <paramref name="id"/> (<see cref="Ids"/>) com a seção pré-moldada <paramref name="peca"/>. τ e as que dependem dela usam o
    /// cortante por estágio da mesma situação (<see cref="CortantesEstagio"/>) e a seção composta do modelo; sem ele, ficam indisponíveis.
    /// </summary>
    public static GrandezaMapa Por(string id, PerfilLarguras peca)
    {
        if (id == Sigma || !Ids.Contains(id)) return new GrandezaMapa
        {
            Id = Sigma, Nome = NomeDe(Sigma), Negativo = "compressão", Positivo = "tração", Formula = TensaoNormal(0, 0).Formula,
            Valores = (m, cb, i) => TensaoNormal(peca.H, m.SecaoFinal?.H ?? peca.H).Valores(m, cb, i),
        };
        Func<double, double, double> f = id switch
        {
            Tau => (s, t) => t,
            Sigma1 => (s, t) => s / 2 + Math.Sqrt(s * s / 4 + t * t),
            Sigma2 => (s, t) => s / 2 - Math.Sqrt(s * s / 4 + t * t),
            Mises => (s, t) => Math.Sqrt(s * s + 3 * t * t),
            _ => (s, t) => Math.Sqrt(s * s + 4 * t * t),
        };
        var g = new GrandezaMapa
        {
            Id = id, Nome = NomeDe(id), Sequencial = id != Tau,
            Negativo = id == Tau ? "sentido −V" : id == Sigma2 ? "maior compressão" : "0",
            Positivo = id == Tau ? "sentido +V" : id == Sigma2 ? "0" : "maior",
            Formula = id switch
            {
                Tau => "τ = V·S/(I·b) por estágio: o cortante da peça sozinha na seção pré-moldada e o da seção composta na seção homogeneizada " +
                       "(2º estágio × nL), dividido pela largura real em cada altura (peça, nervura b,2ºestágio, mesa bf); ∫τ·b·dz = V. Sinal = o do V.",
                Sigma1 => "σ1 = σ/2 + √((σ/2)² + τ²) ≥ 0 (estado plano: σ na direção da viga, τ no plano vertical).",
                Sigma2 => "σ2 = σ/2 − √((σ/2)² + τ²) ≤ 0.",
                Mises => "σvM = √(σ² + 3τ²) (= |σ| onde τ = 0, nas fibras extremas).",
                _ => "σTr = σ1 − σ2 = √(σ² + 4τ²).",
            },
        };
        g.Indisponivel = (m, cb) => m.Contas == null || !m.Contas.Cortantes.ContainsKey(cb)
            ? "sem o cortante desta situação na análise: τ, σ1, σ2, von Mises e Tresca ficam indisponíveis (vale só a tensão normal)." : null;
        g.Valores = (m, cb, i) => Combinada(peca, m, cb, i, f);
        return g;
    }

    /// <summary>
    /// σ (a distribuição da tensão normal) e τ (<see cref="TensaoCisalhamento"/>) nos mesmos nós de altura, combinados por
    /// <paramref name="f"/>(σ, τ). O 2º estágio só entra quando trabalha (tem tensão normal na situação).
    /// </summary>
    internal static DistribuicaoAltura Combinada(PerfilLarguras s, ProtensaoModelo m, CombinacaoProtensao cb, int i, Func<double, double, double> f)
    {
        var d = new DistribuicaoAltura();
        var sig = TensaoNormal(s.H, m.SecaoFinal?.H ?? s.H).Valores(m, cb, i);
        if (sig.Trechos.Count == 0 || m.Contas == null || !m.Contas.Cortantes.TryGetValue(cb, out var ce)) return d;
        bool capa = sig.Trechos.Any(t => t.Capa);
        var c = m.SecaoFinal; var pc = TensaoCisalhamento.PerfilComposto(s, c);
        double v1 = ce.Peca[i], v2 = ce.Composta[i];
        foreach (var (za, zb, emCapa) in TensaoCisalhamento.Intervalos(s, c, capa))
        {
            var tr = sig.Trechos.First(t => t.Capa == emCapa);
            double Sg(double z) => tr.Z1 > tr.Z0 ? tr.V0 + (tr.V1 - tr.V0) * (z - tr.Z0) / (tr.Z1 - tr.Z0) : tr.V0;
            double eps = (zb - za) * 1e-6;
            double t0 = 10 * TensaoCisalhamento.Tau(s, c, pc, v1, v2, za, za + eps), t1 = 10 * TensaoCisalhamento.Tau(s, c, pc, v1, v2, zb, zb - eps);
            d.Trechos.Add((za, f(Sg(za), t0), zb, f(Sg(zb), t1), emCapa));
        }
        return d;
    }
}

/// <summary>
/// Mapa de cores da aba POR SEÇÃO (D71, pedido do engenheiro: "conseguiríamos ver as seções com um diagrama de cores (arco-íris)"; grandezas
/// novas em 04/12/2026): a seção transversal (peça + 2º estágio) pintada pela grandeza escolhida ao longo da altura, numa escala contínua
/// arco-íris (simétrica nas grandezas com sinal: azul = menor, verde = zero, vermelho = maior; de zero ao extremo nas de sinal único), com a
/// linha neutra (na tensão normal), os valores nas fibras extremas, o extremo e a legenda; e a viga em elevação (x × altura) com a mesma
/// escala. Seletores: modelo, situação, grandeza e seção x. Tudo em SVG feito aqui (D26). Tamanho (04/12/2026): a aba leva só a variante
/// padrão (o modelo que governa, ELS frequente, σ); as outras o núcleo devolve sob pedido ("mapa", <see cref="VarianteDoPedido"/>) — a
/// página só troca o bloco e mostra a seção x escolhida.
/// </summary>
internal static class MapaTensoesJanela
{
    private static string F(double v) => (Math.Round(v, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
    private static string N(double x, string f = "0.##") => Fmt.Virgula(Math.Abs(x) < 0.005 ? 0 : x, f);   // sem "−0" (τ nas fibras extremas)
    private static string H(string s) => DesenhoSvg.Esc(s);

    /// <summary>As situações do mapa, na ordem do seletor.</summary>
    internal static readonly CombinacaoProtensao[] Situacoes =
    {
        CombinacaoProtensao.Ato, CombinacaoProtensao.ConcretagemInicio, CombinacaoProtensao.Rara, CombinacaoProtensao.Frequente, CombinacaoProtensao.QuasePermanente,
    };

    internal static string NomeSituacao(CombinacaoProtensao cb) => cb switch
    {
        CombinacaoProtensao.Ato => "Ato da protensão (γp·P0, peça isostática)",
        CombinacaoProtensao.ConcretagemInicio => "Concretagem da capa (P0, capa fresca)",
        CombinacaoProtensao.Rara => "ELS rara (P∞)",
        CombinacaoProtensao.Frequente => "ELS frequente (P∞)",
        CombinacaoProtensao.QuasePermanente => "ELS quase permanente (P∞)",
        _ => cb.ToString(),
    };

    /// <summary>Cor da escala arco-íris para t ∈ [0, 1] (0 = azul, 0,5 = verde, 1 = vermelho), em #rrggbb.</summary>
    public static string Cor(double t)
    {
        t = Math.Max(0, Math.Min(1, double.IsNaN(t) ? 0.5 : t));
        double h = 240 * (1 - t) / 60, x = 1 - Math.Abs(h % 2 - 1);
        double r, g, b;
        if (h < 1) { r = 1; g = x; b = 0; }
        else if (h < 2) { r = x; g = 1; b = 0; }
        else if (h < 3) { r = 0; g = 1; b = x; }
        else { r = 0; g = x; b = 1; }
        // um pouco mais escuro no verde e no ciano (legível no fundo claro)
        double k = 0.92;
        return $"#{(int)Math.Round(255 * r * k):x2}{(int)Math.Round(255 * g * k):x2}{(int)Math.Round(255 * b * k):x2}";
    }

    /// <summary>t da escala simétrica: −smáx → 0, zero → 0,5, +smáx → 1.</summary>
    public static double Escala(double v, double smax) => smax > 1e-12 ? 0.5 + 0.5 * v / smax : 0.5;

    /// <summary>Faixa da escala da grandeza: simétrica (−smáx, +smáx) ou, nas de sinal único, de zero ao extremo.</summary>
    internal static (double Lo, double Hi) Faixa(GrandezaMapa g, double extremo)
    {
        double s = Math.Abs(extremo);
        if (!g.Sequencial) return (-s, s);
        return extremo < 0 ? (-s, 0) : (0, s);
    }

    /// <summary>t ∈ [0, 1] do valor na faixa (0 = azul, 1 = vermelho).</summary>
    internal static double T(double v, (double Lo, double Hi) f) => f.Hi - f.Lo > 1e-12 ? (v - f.Lo) / (f.Hi - f.Lo) : (f.Lo < 0 ? 1 : 0);

    /// <summary>Geometria para o mapa: o contorno da peça (Y, Z; Z = 0 no fundo) e o do 2º estágio (fechado; null sem capa).</summary>
    internal static (List<(double Y, double Z)> Peca, List<(double Y, double Z)> Capa) Geometria(CalculoJanelaViga c, ProtensaoModelo m)
    {
        var v = c.Calculo.Proposta; double L = v.Numero("L"), b = v.Numero("B"), h = v.Numero("H");
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo);
        List<(double Y, double Z)> peca; double x0, zTopo;
        if (c.Dados.Poligonal && c.Secao != null)
        {
            var s = SecoesJanelaViga.SecaoEm(c, L / 2);
            peca = s.Contorno.Contorno.Select(p => (p.Y, p.Z)).ToList(); x0 = s.YMin; zTopo = s.H;
        }
        else
        {
            var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, lixo);
            peca = AnaliseViga.ContornoSecao(L / 2, b, h, L, e, d, aba); x0 = 0; zTopo = h;
        }
        double z0 = peca.Min(p => p.Z);
        peca = peca.Select(p => (p.Y, p.Z - z0)).ToList(); zTopo -= z0;
        List<(double, double)> capa = null;
        if (m.Capa != null && m.Capa.Existe) capa = m.Capa.Contorno(x0, zTopo).Select(p => (p.X, p.Y)).ToList();
        return (peca, capa);
    }

    /// <summary>Estações do seletor x: pontas, apoios, d dos apoios, quartos e meio (as da tabela da aba).</summary>
    internal static List<int> EstacoesSecao(ProtensaoModelo m, List<int> estacoes) => estacoes.Union(new[] { m.IMeio }).Distinct().OrderBy(i => i).ToList();

    /// <summary>Maior |valor| da grandeza na situação (todas as estações e fibras): a escala da seção e da elevação.</summary>
    internal static double Maximo(GrandezaMapa g, ProtensaoModelo m, CombinacaoProtensao cb) => Math.Abs(Extremo(g, m, cb).V);

    /// <summary>O extremo da grandeza na situação (maior |valor|): valor, estação e altura z (cm do fundo) e se é no 2º estágio.</summary>
    internal static (double V, int I, double Z, bool Capa) Extremo(GrandezaMapa g, ProtensaoModelo m, CombinacaoProtensao cb)
    {
        (double V, int I, double Z, bool Capa) r = (0, 0, 0, false);
        for (int i = 0; i < m.X.Length; i++)
            foreach (var t in g.Valores(m, cb, i).Trechos)
                foreach (var (z, v) in new[] { (t.Z0, t.V0), (t.Z1, t.V1) })
                    if (Math.Abs(v) > Math.Abs(r.V) + 1e-12) r = (v, i, z, t.Capa);
        return r;
    }

    /// <summary>
    /// O bloco da aba: seletores (modelo, situação, grandeza, seção), texto e a variante padrão (o modelo que governa, ELS frequente,
    /// tensão normal, meio do vão). As outras variantes vêm sob pedido (<see cref="VarianteDoPedido"/>).
    /// </summary>
    public static string Html(CalculoJanelaViga c, ResultadoProtensao rp, List<int> estacoesTabela)
    {
        var mods = rp.Modelos;
        if (mods.Count == 0) return "";
        var m0 = mods.OrderBy(q => q.MRdSobreMSdMin).First();
        int k0 = mods.IndexOf(m0);
        var sb = new StringBuilder("<div class=\"mapa\">");
        sb.Append("<h4>Mapa de cores das tensões (arco-íris)</h4>");
        sb.Append("<p class=\"sub\">Tensões no estádio I, em MPa (tração +), por estágio: a peça e o 2º estágio têm tensões por estágio — na interface a tensão " +
                  "salta (a capa só recebe as cargas aplicadas depois de endurecer). Grandezas com sinal (σ, τ): escala simétrica, azul = menor, verde = zero, " +
                  "vermelho = maior; de sinal único (σ1, σ2, von Mises, Tresca): de zero (ou do extremo negativo) ao extremo. A escala é a mesma na seção e na " +
                  "elevação de cada situação. Linha tracejada = linha neutra (σ = 0). Mesmos valores da aba TENSÕES ELS.</p>");
        var situacoes = SituacoesDe(rp);
        var cbPad = situacoes.Contains(CombinacaoProtensao.Frequente) ? CombinacaoProtensao.Frequente : situacoes[0];
        sb.Append("<div class=\"mapasel\"><label>Modelo <select data-mapa=\"m\">");
        for (int k = 0; k < mods.Count; k++) sb.Append($"<option value=\"{k}\"{(k == k0 ? " selected" : "")}>{H(mods[k].Nome)}</option>");
        sb.Append("</select></label><label>Situação <select data-mapa=\"c\">");
        foreach (var cb in situacoes) sb.Append($"<option value=\"{(int)cb}\"{(cb == cbPad ? " selected" : "")}>{H(NomeSituacao(cb))}</option>");
        sb.Append("</select></label><label>Grandeza <select data-mapa=\"g\">");
        foreach (var id in GrandezaMapa.Ids) sb.Append($"<option value=\"{id}\"{(id == GrandezaMapa.Sigma ? " selected" : "")}>{H(GrandezaMapa.NomeDe(id))}</option>");
        sb.Append("</select></label><label>Seção <select data-mapa=\"x\">");
        var est = EstacoesSecao(m0, estacoesTabela);
        foreach (int i in est) sb.Append($"<option value=\"{i}\"{(i == m0.IMeio ? " selected" : "")}>x = {N(m0.X[i], "0")} cm{(i == m0.IMeio ? " (meio do vão)" : "")}</option>");
        sb.Append("</select></label></div>");
        sb.Append(Variante(c, rp, k0, cbPad, GrandezaMapa.Sigma, estacoesTabela));
        return sb.Append("</div>").ToString();
    }

    private static List<CombinacaoProtensao> SituacoesDe(ResultadoProtensao rp) => Situacoes.Where(cb => rp.Modelos.Any(m => m.Tensoes.ContainsKey(cb))).ToList();

    /// <summary>
    /// Uma variante do mapa sob pedido da página (pedido "mapa": modelo <paramref name="k"/>, situação <paramref name="cb"/>, grandeza
    /// <paramref name="gId"/>), com as estações da tabela da aba.
    /// </summary>
    public static string VarianteDoPedido(CalculoJanelaViga c, int k, int cb, string gId)
    {
        var rp = c.Calculo.Protensao;
        if (rp == null || rp.Modelos.Count == 0) throw new ArgumentException("Mapa de cores: a viga não é protendida (sem tensões calculadas).");
        if (k < 0 || k >= rp.Modelos.Count) throw new ArgumentException($"Mapa de cores: modelo {k} inexistente.");
        var sit = (CombinacaoProtensao)cb;
        if (!rp.Modelos[k].Tensoes.ContainsKey(sit)) throw new ArgumentException($"Mapa de cores: o modelo {rp.Modelos[k].Nome} não tem a situação {NomeSituacao(sit)}.");
        var pior = rp.Modelos.OrderBy(q => q.MRdSobreMSdMin).First();
        return Variante(c, rp, k, sit, gId, RelatorioJanelaViga.Estacoes(pior));
    }

    /// <summary>
    /// O bloco de uma variante (modelo, situação, grandeza): legenda do texto, seções nas estações do seletor (visível <paramref name="iSel"/>;
    /// −1 = o meio do vão), elevação e legenda da escala; ou o motivo da grandeza indisponível na situação.
    /// </summary>
    internal static string Variante(CalculoJanelaViga c, ResultadoProtensao rp, int k, CombinacaoProtensao cb, string gId, List<int> estacoesTabela, int iSel = -1)
    {
        var m = rp.Modelos[k];
        var g = GrandezaMapa.Por(gId, rp.Secao);
        if (iSel < 0) iSel = m.IMeio;
        var sb = new StringBuilder($"<div class=\"mapavar\" data-var=\"{k}|{(int)cb}|{g.Id}\">");
        string semV = g.Indisponivel(m, cb);
        if (semV != null)
        {
            sb.Append($"<p class=\"mapacap\"><b>{H(m.Nome)} — {H(NomeSituacao(cb))} — {H(g.Nome)}</b>: indisponível nesta situação — {H(semV)}</p>");
            return sb.Append("<!--fimvar--></div>").ToString();
        }
        var geo = Geometria(c, m);
        var ext = Extremo(g, m, cb);
        var fx = Faixa(g, ext.V);
        string esc = g.Sequencial ? $"de {N(fx.Lo, "0.0#")} a {N(fx.Hi, "0.0#")} MPa" : $"±{N(fx.Hi, "0.0#")} MPa";
        sb.Append($"<p class=\"mapacap\"><b>{H(m.Nome)} — {H(NomeSituacao(cb))} — {H(g.Nome)}</b>: escala {esc}; extremo {N(ext.V, "0.00")} MPa em " +
                  $"x = {N(m.X[ext.I], "0")} cm, z = {N(ext.Z, "0.#")} cm do fundo ({(ext.Capa ? "2º estágio" : "peça")}).</p>");
        sb.Append($"<p class=\"sub\">{H(g.Formula)}");
        if (g.Id != GrandezaMapa.Sigma && m.Contas.Cortantes.TryGetValue(cb, out var ce))
            sb.Append(H($" Cortante (o da análise, característico, desta situação): na peça sozinha {ce.TextoPeca}" +
                        (ce.TextoComposta.Length > 0 ? $"; na seção composta {ce.TextoComposta}" : "") +
                        ". As cordoalhas são retas (pré-tração): a protensão não tem componente vertical — o cortante dela é só o do hiperestático."));
        sb.Append("</p>");
        sb.Append("<div class=\"mapalin\"><div class=\"mapasecs\">");
        foreach (int i in EstacoesSecao(m, estacoesTabela))
            sb.Append($"<div class=\"mapasec\" data-x=\"{i}\"{(i == iSel ? "" : " hidden")}>{SvgSecao(g, m, cb, i, geo.Peca, geo.Capa, fx, $"s{k}_{(int)cb}_{g.Id}_{i}")}</div>");
        sb.Append("</div><div class=\"mapaelev\">").Append(SvgElevacao(g, m, cb, fx, EstacoesSecao(m, estacoesTabela), $"e{k}_{(int)cb}_{g.Id}", iSel)).Append("</div></div>");
        sb.Append(SvgLegenda(g, fx, $"l{k}_{(int)cb}_{g.Id}"));
        return sb.Append("<!--fimvar--></div>").ToString();
    }

    /// <summary>Paradas de gradiente de um grupo de trechos (peça ou 2º estágio), de baixo para cima: (z, valor).</summary>
    private static List<(double Z, double V)> Paradas(IList<(double Z0, double V0, double Z1, double V1, bool Capa)> ts, int subdiv)
    {
        var l = new List<(double, double)>();
        foreach (var t in ts)
            for (int q = 0; q <= subdiv; q++) l.Add((t.Z0 + (t.Z1 - t.Z0) * q / subdiv, t.V0 + (t.V1 - t.V0) * q / subdiv));
        return l;
    }

    /// <summary>A seção pintada numa estação: gradiente vertical na peça e no 2º estágio, linha neutra e os valores das fibras extremas.</summary>
    internal static string SvgSecao(GrandezaMapa g, ProtensaoModelo m, CombinacaoProtensao cb, int i, List<(double Y, double Z)> peca, List<(double Y, double Z)> capa,
        (double Lo, double Hi) fx, string id)
    {
        var dist = g.Valores(m, cb, i);
        var todos = peca.Concat(capa ?? new List<(double, double)>()).ToList();
        double y0 = todos.Min(p => p.Y), y1 = todos.Max(p => p.Y), zMax = todos.Max(p => p.Z);
        double hT = Math.Max(zMax, 1), fs = Math.Max(2.0, hT / 20), larg = y1 - y0;
        double xr = y1 + 0.06 * larg + 2;                                  // coluna dos valores à direita
        double vbx = y0 - 0.06 * larg - 2 - 2.5 * fs, vbw = (xr + 15 * fs) - vbx, vby = -zMax - 3.2 * fs, vbh = zMax + 4.4 * fs;
        string Y(double z) => F(-z);
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgmapa\" viewBox=\"{F(vbx)} {F(vby)} {F(vbw)} {F(vbh)}\" role=\"img\" aria-label=\"{H(g.Nome)} na seção x = {N(m.X[i], "0")} cm\"><defs>");
        // um gradiente por grupo (peça, 2º estágio) com as paradas nos nós da distribuição
        var grupos = new[] { false, true }.Select(cp => dist.Trechos.Where(t => t.Capa == cp).ToList()).ToList();
        for (int gi = 0; gi < 2; gi++)
        {
            var ts = grupos[gi];
            if (ts.Count == 0) continue;
            double za = ts.Min(t => t.Z0), zb = ts.Max(t => t.Z1);
            sb.Append($"<linearGradient id=\"{id}_{gi}\" gradientUnits=\"userSpaceOnUse\" x1=\"0\" y1=\"{Y(za)}\" x2=\"0\" y2=\"{Y(zb)}\">");
            foreach (var (z, v) in Paradas(ts, ts.Count == 1 ? 16 : 1))
                sb.Append($"<stop offset=\"{(zb > za ? (z - za) / (zb - za) : 0).ToString("0.####", CultureInfo.InvariantCulture)}\" stop-color=\"{Cor(T(v, fx))}\"/>");
            sb.Append("</linearGradient>");
        }
        sb.Append("</defs>");
        string Pts(IEnumerable<(double Y, double Z)> l) => string.Join(" ", l.Select(p => F(p.Y) + "," + Y(p.Z)));
        // peça e 2º estágio (sem tensão = cinza: ainda não existe ou está fresca)
        sb.Append($"<polygon points=\"{Pts(peca)}\" fill=\"url(#{id}_0)\" stroke=\"#222\" stroke-width=\"0.35\"/>");
        if (capa != null)
            sb.Append(grupos[1].Count > 0
                ? $"<polygon points=\"{Pts(capa)}\" fill=\"url(#{id}_1)\" stroke=\"#222\" stroke-width=\"0.35\"/>"
                : $"<polygon points=\"{Pts(capa)}\" fill=\"#d7d7d7\" stroke=\"#777\" stroke-width=\"0.3\" stroke-dasharray=\"1.5 1\"/>");
        // linhas neutras (σ = 0 dentro de um trecho), só na tensão normal
        if (g.Id == GrandezaMapa.Sigma)
            foreach (var t in dist.Trechos)
                if (t.V0 * t.V1 < 0)
                {
                    double z = t.Z0 + (t.Z1 - t.Z0) * (0 - t.V0) / (t.V1 - t.V0);
                    var (a, b2) = Largura(t.Capa ? capa : peca, z);
                    if (b2 > a) sb.Append($"<line x1=\"{F(a - 1)}\" y1=\"{Y(z)}\" x2=\"{F(b2 + 1)}\" y2=\"{Y(z)}\" stroke=\"#000\" stroke-width=\"0.45\" stroke-dasharray=\"2 1.2\"/>" +
                                          $"<text x=\"{F(a - 1.5)}\" y=\"{F(-z + fs * 0.35)}\" font-size=\"{F(fs * 0.8)}\" text-anchor=\"end\" fill=\"#000\">LN</text>");
                }
        // valores nas fibras extremas (e o extremo da seção nas outras grandezas): coluna à direita, sem sobrepor, com a linha de chamada
        var rot = new List<(double Z, string T, bool Capa)>();
        var tPeca = grupos[0];
        if (tPeca.Count > 0)
        {
            rot.Add((0, $"base: {N(tPeca[0].V0)}", false));
            rot.Add((tPeca[tPeca.Count - 1].Z1, $"topo da peça: {N(tPeca[tPeca.Count - 1].V1)}", false));
        }
        if (grupos[1].Count > 0)
        {
            rot.Add((grupos[1][0].Z0, $"base da capa: {N(grupos[1][0].V0)}", true));
            rot.Add((grupos[1][grupos[1].Count - 1].Z1, $"topo da capa: {N(grupos[1][grupos[1].Count - 1].V1)}", true));
        }
        if (g.Id != GrandezaMapa.Sigma && dist.Trechos.Count > 0)
        {
            var ex = dist.Extremo();
            bool exCapa = dist.Trechos.Any(t => t.Capa && ex.Z >= t.Z0 - 1e-9 && ex.Z <= t.Z1 + 1e-9) && ex.Z > tPeca.LastOrDefault().Z1 - 1e-9;
            if (rot.All(r => Math.Abs(r.Z - ex.Z) > 1e-6)) rot.Add((ex.Z, $"máx |·|: {N(ex.V)} (z = {N(ex.Z, "0.#")})", exCapa));
        }
        if (capa != null && grupos[1].Count == 0) rot.Add((zMax, "capa: sem tensão", true));
        double gap = fs * 1.15;
        // de cima para baixo: cada rótulo pelo menos "gap" abaixo do anterior
        var ordem = Enumerable.Range(0, rot.Count).OrderByDescending(q => rot[q].Z).ThenByDescending(q => q).ToList();
        var zTxt = new double[rot.Count]; double ult = double.PositiveInfinity;
        foreach (int q in ordem) { double zz = Math.Min(rot[q].Z, ult - gap); zTxt[q] = zz; ult = zz; }
        double desloc = rot.Count > 0 ? Math.Max(0, -zTxt.Min() - 0.4 * fs) : 0;   // se desceu abaixo do fundo, sobe tudo
        for (int q = 0; q < rot.Count; q++)
        {
            double zt = zTxt[q] + desloc;
            var (a, bb) = Largura(rot[q].Capa && capa != null ? capa : peca, Math.Min(Math.Max(rot[q].Z, 0.01), zMax - 0.01));
            double xa = Math.Max(bb, a) + 0.5;
            sb.Append($"<polyline points=\"{F(xa)},{Y(rot[q].Z)} {F(xr - 1)},{Y(zt)} {F(xr)},{Y(zt)}\" fill=\"none\" stroke=\"#555\" stroke-width=\"0.25\"/>");
            sb.Append($"<text x=\"{F(xr + 0.6)}\" y=\"{F(-zt + fs * 0.35)}\" font-size=\"{F(fs)}\" fill=\"#111\">{H(rot[q].T)}</text>");
        }
        string cab = $"x = {N(m.X[i], "0")} cm · {g.Unidade}";
        if (g.Id != GrandezaMapa.Sigma && m.Contas != null && m.Contas.Cortantes.TryGetValue(cb, out var ce))
            cab += $" · V: peça {N(ce.Peca[i], "0.0")} + composta {N(ce.Composta[i], "0.0")} kN";
        sb.Append($"<text x=\"{F(vbx + 1)}\" y=\"{F(vby + fs * 1.2)}\" font-size=\"{F(fs)}\" fill=\"#111\" font-weight=\"700\">{H(cab)}</text>");
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Menor e maior y do contorno na cota z (cm).</summary>
    private static (double A, double B) Largura(List<(double Y, double Z)> pol, double z)
    {
        if (pol == null || pol.Count < 2) return (0, 0);
        double a = double.PositiveInfinity, b = double.NegativeInfinity;
        for (int k = 0; k < pol.Count; k++)
        {
            var p = pol[k]; var q = pol[(k + 1) % pol.Count];
            if ((p.Z <= z && q.Z >= z) || (q.Z <= z && p.Z >= z))
            {
                double y = Math.Abs(q.Z - p.Z) < 1e-9 ? Math.Min(p.Y, q.Y) : p.Y + (z - p.Z) / (q.Z - p.Z) * (q.Y - p.Y);
                double y2 = Math.Abs(q.Z - p.Z) < 1e-9 ? Math.Max(p.Y, q.Y) : y;
                a = Math.Min(a, Math.Min(y, y2)); b = Math.Max(b, Math.Max(y, y2));
            }
        }
        return double.IsInfinity(a) ? (0, 0) : (a, b);
    }

    /// <summary>
    /// A viga em elevação (x × altura, escala vertical ampliada) pintada com a mesma escala: uma faixa por grupo de estações (peça e 2º
    /// estágio, um gradiente cada, com as paradas nos nós da distribuição), a linha neutra (tensão normal) e a marca da seção escolhida
    /// (uma por estação do seletor; a página mostra a escolhida).
    /// </summary>
    internal static string SvgElevacao(GrandezaMapa g, ProtensaoModelo m, CombinacaoProtensao cb, (double Lo, double Hi) fx, List<int> marcas, string id, int iSel = -1)
    {
        int n = m.X.Length; double L = m.X[n - 1];
        if (iSel < 0) iSel = m.IMeio;
        const double W = 900, Hp = 120, mx = 40, my = 20;
        var dists = new Dictionary<int, DistribuicaoAltura>();
        DistribuicaoAltura D(int i) { if (!dists.TryGetValue(i, out var d)) dists[i] = d = g.Valores(m, cb, i); return d; }
        double hTot = 0;
        for (int i = 0; i < n; i++) foreach (var t in D(i).Trechos) hTot = Math.Max(hTot, t.Z1);
        if (hTot <= 0) return "";
        double sx = W / L, sz = Hp / hTot;
        string X(double x) => F(mx + x * sx);
        string Z(double z) => F(my + (hTot - z) * sz);
        // colunas: até ~90 na tensão normal (2 trechos), até ~60 nas outras (muitos nós por coluna)
        int passo = Math.Max(1, (int)Math.Ceiling(n / (g.Id == GrandezaMapa.Sigma ? 90.0 : 60.0)));
        var cols = Enumerable.Range(0, n).Where(i => i % passo == 0).ToList(); if (cols[cols.Count - 1] != n - 1) cols.Add(n - 1);
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgelev\" viewBox=\"0 0 {F(W + 2 * mx)} {F(Hp + 2 * my + 18)}\" role=\"img\" aria-label=\"{H(g.Nome)} ao longo da viga\"><defs>");
        for (int k = 0; k < cols.Count; k++)
        {
            var d = D(cols[k]);
            for (int gi = 0; gi < 2; gi++)
            {
                var ts = d.Trechos.Where(t => t.Capa == (gi == 1)).ToList();
                if (ts.Count == 0) continue;
                double za = ts.Min(t => t.Z0), zb = ts.Max(t => t.Z1);
                sb.Append($"<linearGradient id=\"{id}_{k}_{gi}\" x1=\"0\" y1=\"1\" x2=\"0\" y2=\"0\">");
                foreach (var (z, v) in Paradas(ts, ts.Count == 1 ? 4 : 1))
                    sb.Append($"<stop offset=\"{(zb > za ? (z - za) / (zb - za) : 0).ToString("0.###", CultureInfo.InvariantCulture)}\" stop-color=\"{Cor(T(v, fx))}\"/>");
                sb.Append("</linearGradient>");
            }
        }
        sb.Append("</defs>");
        for (int k = 0; k < cols.Count; k++)
        {
            double xa = k == 0 ? 0 : (m.X[cols[k - 1]] + m.X[cols[k]]) / 2, xb = k == cols.Count - 1 ? L : (m.X[cols[k]] + m.X[cols[k + 1]]) / 2;
            var d = D(cols[k]);
            for (int gi = 0; gi < 2; gi++)
            {
                var ts = d.Trechos.Where(t => t.Capa == (gi == 1)).ToList();
                if (ts.Count == 0) continue;
                double za = ts.Min(t => t.Z0), zb = ts.Max(t => t.Z1);
                sb.Append($"<rect x=\"{X(xa)}\" y=\"{Z(zb)}\" width=\"{F((xb - xa) * sx + 0.4)}\" height=\"{F((zb - za) * sz)}\" fill=\"url(#{id}_{k}_{gi})\"/>");
            }
        }
        // linha neutra ao longo da viga (por trecho; quebra onde não há zero) — só na tensão normal
        if (g.Id == GrandezaMapa.Sigma)
            foreach (bool capa in new[] { false, true })
            {
                var pts = new List<string>();
                void Fechar() { if (pts.Count > 1) sb.Append($"<polyline points=\"{string.Join(" ", pts)}\" fill=\"none\" stroke=\"#000\" stroke-width=\"1\" stroke-dasharray=\"4 3\"/>"); pts.Clear(); }
                foreach (int i in cols)
                {
                    var t = D(i).Trechos.Where(q => q.Capa == capa).Select(q => ((double, double, double, double)?)(q.Z0, q.V0, q.Z1, q.V1)).FirstOrDefault();
                    if (t is { } tt && tt.Item2 * tt.Item4 < 0) pts.Add($"{X(m.X[i])},{Z(tt.Item1 + (tt.Item3 - tt.Item1) * (0 - tt.Item2) / (tt.Item4 - tt.Item2))}");
                    else Fechar();
                }
                Fechar();
            }
        // contorno, apoios e interface
        var dm = D(m.IMeio);
        double hP = dm.Trechos.Where(q => !q.Capa).Select(q => q.Z1).DefaultIfEmpty(hTot).Max();
        sb.Append($"<rect x=\"{X(0)}\" y=\"{Z(hP)}\" width=\"{F(L * sx)}\" height=\"{F(hP * sz)}\" fill=\"none\" stroke=\"#222\" stroke-width=\"1\"/>");
        if (hTot > hP + 1e-9) sb.Append($"<rect x=\"{X(0)}\" y=\"{Z(hTot)}\" width=\"{F(L * sx)}\" height=\"{F((hTot - hP) * sz)}\" fill=\"{(dm.Trechos.Any(q => q.Capa) ? "none" : "#d7d7d7")}\" stroke=\"#222\" stroke-width=\"0.8\"/>");
        foreach (double xa in new[] { m.Xa, m.Xb })
            sb.Append($"<polygon points=\"{X(xa)},{Z(0)} {F(mx + xa * sx - 6)},{F(my + hTot * sz + 10)} {F(mx + xa * sx + 6)},{F(my + hTot * sz + 10)}\" fill=\"#3d7bff\"/>");
        foreach (int i in marcas)
            sb.Append($"<g data-xm=\"{i}\"{(i == iSel ? "" : " hidden")}><line x1=\"{X(m.X[i])}\" y1=\"{F(my - 8)}\" x2=\"{X(m.X[i])}\" y2=\"{F(my + hTot * sz + 4)}\" stroke=\"#000\" stroke-width=\"1.6\"/>" +
                      $"<text x=\"{X(m.X[i])}\" y=\"{F(my - 10)}\" font-size=\"11\" text-anchor=\"middle\" fill=\"#000\">x = {N(m.X[i], "0")}</text></g>");
        sb.Append($"<text x=\"{F(mx)}\" y=\"{F(Hp + 2 * my + 14)}\" font-size=\"11\" fill=\"#333\">0</text>");
        sb.Append($"<text x=\"{F(mx + W)}\" y=\"{F(Hp + 2 * my + 14)}\" font-size=\"11\" fill=\"#333\" text-anchor=\"end\">{N(L, "0")} cm · altura ampliada ×{N(sz / sx, "0.#")}</text>");
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Legenda da escala: barra arco-íris da faixa (simétrica com o zero marcado, ou de zero ao extremo).</summary>
    internal static string SvgLegenda(GrandezaMapa g, (double Lo, double Hi) fx, string id)
    {
        const double W = 420, Hb = 14, mx = 30;
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgleg\" viewBox=\"0 0 {F(W + 2 * mx)} 52\" role=\"img\" aria-label=\"escala\"><defs><linearGradient id=\"{id}\" x1=\"0\" y1=\"0\" x2=\"1\" y2=\"0\">");
        for (int k = 0; k <= 24; k++) sb.Append($"<stop offset=\"{F(k / 24.0)}\" stop-color=\"{Cor(k / 24.0)}\"/>");
        sb.Append($"</linearGradient></defs><rect x=\"{F(mx)}\" y=\"16\" width=\"{F(W)}\" height=\"{F(Hb)}\" fill=\"url(#{id})\" stroke=\"#333\" stroke-width=\"0.6\"/>");
        foreach (double f in new[] { 0, 0.25, 0.5, 0.75, 1 })
        {
            double x = mx + f * W, v = fx.Lo + (fx.Hi - fx.Lo) * f;
            bool zero = Math.Abs(v) < 1e-9;
            sb.Append($"<line x1=\"{F(x)}\" y1=\"{(zero ? 11 : 14)}\" x2=\"{F(x)}\" y2=\"{F(16 + Hb + 3)}\" stroke=\"#000\" stroke-width=\"{(zero ? "2" : "0.8")}\"/>");
            sb.Append($"<text x=\"{F(x)}\" y=\"{F(16 + Hb + 15)}\" font-size=\"11\" text-anchor=\"middle\" fill=\"#111\"{(zero ? " font-weight=\"700\"" : "")}>{N(v + 0.0, "0.0#")}</text>");
        }
        sb.Append($"<text x=\"{F(mx)}\" y=\"10\" font-size=\"11\" fill=\"#1d39c4\">← {H(g.Negativo)}</text>");
        sb.Append($"<text x=\"{F(mx + W / 2)}\" y=\"9\" font-size=\"11\" text-anchor=\"middle\" fill=\"#111\">{H(g.Nome)} ({H(g.Unidade)})</text>");
        sb.Append($"<text x=\"{F(mx + W)}\" y=\"10\" font-size=\"11\" text-anchor=\"end\" fill=\"#b42318\">{H(g.Positivo)} →</text>");
        return sb.Append("</svg>").ToString();
    }
}
