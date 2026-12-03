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
}

/// <summary>
/// A grandeza pintada no mapa de cores (D71: a tensão normal, interpretação do pedido do engenheiro a confirmar). Trocar a grandeza = criar
/// outra com o nome, a unidade e a função dos valores por altura; o desenho não muda.
/// </summary>
internal sealed class GrandezaMapa
{
    public string Nome = "", Unidade = "", Formato = "0.00", Negativo = "", Positivo = "";
    public Func<ProtensaoModelo, CombinacaoProtensao, int, DistribuicaoAltura> Valores;

    /// <summary>Tensão normal (MPa, tração +): na peça linear entre a base e o topo; no 2º estágio entre a interface e o topo da capa.</summary>
    public static GrandezaMapa TensaoNormal(double hPeca, double hTotal) => new GrandezaMapa
    {
        Nome = "Tensão normal σ", Unidade = "MPa", Negativo = "compressão", Positivo = "tração",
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
}

/// <summary>
/// Mapa de cores da aba POR SEÇÃO (D71, pedido do engenheiro: "conseguiríamos ver as seções com um diagrama de cores (arco-íris)"):
/// a seção transversal (peça + 2º estágio) pintada pela tensão normal ao longo da altura, numa escala contínua arco-íris (azul = maior
/// compressão, verde = zero, vermelho = maior tração), com a linha neutra, o salto na interface peça/capa, os valores nas fibras extremas e
/// a legenda; e a viga em elevação (x × altura) pintada com a mesma escala. Seletores: modelo, situação e seção x. Tudo em SVG feito aqui;
/// a página só mostra/esconde (D26).
/// </summary>
internal static class MapaTensoesJanela
{
    private static string F(double v) => (Math.Round(v, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
    private static string N(double x, string f = "0.##") => Fmt.Virgula(x, f);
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
    internal static double Maximo(GrandezaMapa g, ProtensaoModelo m, CombinacaoProtensao cb)
    {
        double s = 0;
        for (int i = 0; i < m.X.Length; i++)
            foreach (var t in g.Valores(m, cb, i).Trechos) s = Math.Max(s, Math.Max(Math.Abs(t.V0), Math.Abs(t.V1)));
        return s;
    }

    /// <summary>O bloco da aba: seletores, legenda, elevação e seções (uma visível de cada vez; a padrão = o meio do vão, ELS frequente).</summary>
    public static string Html(CalculoJanelaViga c, ResultadoProtensao rp, List<int> estacoesTabela)
    {
        var mods = rp.Modelos;
        if (mods.Count == 0) return "";
        var m0 = mods.OrderBy(q => q.MRdSobreMSdMin).First();
        double hPeca = rp.Secao.H;
        var sb = new StringBuilder("<div class=\"mapa\">");
        sb.Append("<h4>Mapa de cores da tensão normal (arco-íris)</h4>");
        sb.Append("<p class=\"sub\">Azul = maior compressão, verde = zero, vermelho = maior tração (MPa, tração +); a escala é simétrica e a mesma na seção e na " +
                  "elevação de cada situação. A peça e o 2º estágio têm tensões por estágio: na interface a tensão salta (a capa só recebe as cargas aplicadas " +
                  "depois de endurecer). Linha tracejada = linha neutra (σ = 0). Mesmos valores da aba TENSÕES ELS.</p>");
        // seletores
        var situacoes = Situacoes.Where(cb => mods.Any(m => m.Tensoes.ContainsKey(cb))).ToList();
        var cbPad = situacoes.Contains(CombinacaoProtensao.Frequente) ? CombinacaoProtensao.Frequente : situacoes[0];
        sb.Append("<div class=\"mapasel\"><label>Modelo <select data-mapa=\"m\">");
        for (int k = 0; k < mods.Count; k++) sb.Append($"<option value=\"{k}\"{(mods[k] == m0 ? " selected" : "")}>{H(mods[k].Nome)}</option>");
        sb.Append("</select></label><label>Situação <select data-mapa=\"c\">");
        foreach (var cb in situacoes) sb.Append($"<option value=\"{(int)cb}\"{(cb == cbPad ? " selected" : "")}>{H(NomeSituacao(cb))}</option>");
        sb.Append("</select></label><label>Seção <select data-mapa=\"x\">");
        var est = EstacoesSecao(m0, estacoesTabela);
        foreach (int i in est) sb.Append($"<option value=\"{i}\"{(i == m0.IMeio ? " selected" : "")}>x = {N(m0.X[i], "0")} cm{(i == m0.IMeio ? " (meio do vão)" : "")}</option>");
        sb.Append("</select></label></div>");
        var g = GrandezaMapa.TensaoNormal(hPeca, mods.Max(m => m.SecaoFinal?.H ?? hPeca));
        for (int k = 0; k < mods.Count; k++)
        {
            var m = mods[k];
            var geo = Geometria(c, m);
            double hTot = m.SecaoFinal?.H ?? hPeca;
            var gm = GrandezaMapa.TensaoNormal(hPeca, hTot);
            foreach (var cb in situacoes)
            {
                if (!m.Tensoes.ContainsKey(cb)) continue;
                bool pad = m == m0 && cb == cbPad;
                double smax = Maximo(gm, m, cb);
                sb.Append($"<div class=\"mapavar\" data-var=\"{k}|{(int)cb}\"{(pad ? "" : " hidden")}>");
                string esc = N(smax, "0.0");
                sb.Append($"<p class=\"mapacap\"><b>{H(m.Nome)} — {H(NomeSituacao(cb))}</b>: escala ±{esc} MPa</p>");
                sb.Append("<div class=\"mapalin\"><div class=\"mapasecs\">");
                foreach (int i in EstacoesSecao(m, estacoesTabela))
                    sb.Append($"<div class=\"mapasec\" data-x=\"{i}\"{(i == m.IMeio ? "" : " hidden")}>{SvgSecao(gm, m, cb, i, geo.Peca, geo.Capa, smax, $"s{k}_{(int)cb}_{i}")}</div>");
                sb.Append("</div><div class=\"mapaelev\">").Append(SvgElevacao(gm, m, cb, smax, EstacoesSecao(m, estacoesTabela), $"e{k}_{(int)cb}")).Append("</div></div>");
                sb.Append(SvgLegenda(gm, smax, $"l{k}_{(int)cb}")).Append("<!--fimvar--></div>");
            }
        }
        return sb.Append("</div>").ToString();
    }

    /// <summary>A seção pintada numa estação: gradiente vertical na peça e no 2º estágio, linha neutra e os valores das fibras extremas.</summary>
    internal static string SvgSecao(GrandezaMapa g, ProtensaoModelo m, CombinacaoProtensao cb, int i, List<(double Y, double Z)> peca, List<(double Y, double Z)> capa, double smax, string id)
    {
        var dist = g.Valores(m, cb, i);
        var todos = peca.Concat(capa ?? new List<(double, double)>()).ToList();
        double y0 = todos.Min(p => p.Y), y1 = todos.Max(p => p.Y), zMax = todos.Max(p => p.Z);
        double hT = Math.Max(zMax, 1), fs = Math.Max(2.0, hT / 20), larg = y1 - y0;
        double xr = y1 + 0.06 * larg + 2;                                  // coluna dos valores à direita
        double vbx = y0 - 0.06 * larg - 2 - 2.5 * fs, vbw = (xr + 13 * fs) - vbx, vby = -zMax - 3.2 * fs, vbh = zMax + 4.4 * fs;
        string Y(double z) => F(-z);
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgmapa\" viewBox=\"{F(vbx)} {F(vby)} {F(vbw)} {F(vbh)}\" role=\"img\" aria-label=\"{H(g.Nome)} na seção x = {N(m.X[i], "0")} cm\"><defs>");
        int ip = 0;
        foreach (var t in dist.Trechos)
        {
            sb.Append($"<linearGradient id=\"{id}_{ip}\" gradientUnits=\"userSpaceOnUse\" x1=\"0\" y1=\"{Y(t.Z0)}\" x2=\"0\" y2=\"{Y(t.Z1)}\">");
            const int K = 16;
            for (int k = 0; k <= K; k++)
            {
                double v = t.V0 + (t.V1 - t.V0) * k / K;
                sb.Append($"<stop offset=\"{F((double)k / K)}\" stop-color=\"{Cor(Escala(v, smax))}\"/>");
            }
            sb.Append("</linearGradient>");
            ip++;
        }
        sb.Append("</defs>");
        string Pts(IEnumerable<(double Y, double Z)> l) => string.Join(" ", l.Select(p => F(p.Y) + "," + Y(p.Z)));
        // peça (trecho 0) e 2º estágio (trecho 1, se houver tensão nele; sem tensão = cinza: ainda não existe ou está fresca)
        sb.Append($"<polygon points=\"{Pts(peca)}\" fill=\"url(#{id}_0)\" stroke=\"#222\" stroke-width=\"0.35\"/>");
        if (capa != null)
            sb.Append(dist.Trechos.Count > 1
                ? $"<polygon points=\"{Pts(capa)}\" fill=\"url(#{id}_1)\" stroke=\"#222\" stroke-width=\"0.35\"/>"
                : $"<polygon points=\"{Pts(capa)}\" fill=\"#d7d7d7\" stroke=\"#777\" stroke-width=\"0.3\" stroke-dasharray=\"1.5 1\"/>");
        // linhas neutras (σ = 0 dentro de um trecho)
        foreach (var t in dist.Trechos)
            if (t.V0 * t.V1 < 0)
            {
                double z = t.Z0 + (t.Z1 - t.Z0) * (0 - t.V0) / (t.V1 - t.V0);
                var (a, b2) = Largura(t.Capa ? capa : peca, z);
                if (b2 > a) sb.Append($"<line x1=\"{F(a - 1)}\" y1=\"{Y(z)}\" x2=\"{F(b2 + 1)}\" y2=\"{Y(z)}\" stroke=\"#000\" stroke-width=\"0.45\" stroke-dasharray=\"2 1.2\"/>" +
                                      $"<text x=\"{F(a - 1.5)}\" y=\"{F(-z + fs * 0.35)}\" font-size=\"{F(fs * 0.8)}\" text-anchor=\"end\" fill=\"#000\">LN</text>");
            }
        // valores nas fibras extremas: coluna à direita, sem sobrepor (sobem/descem até a distância mínima), com a linha de chamada
        var rot = new List<(double Z, string T)>();
        var tp = dist.Trechos.FirstOrDefault(t => !t.Capa);
        rot.Add((0, $"base: {N(tp.V0)}"));
        rot.Add((tp.Z1, $"topo da peça: {N(tp.V1)}"));
        foreach (var t in dist.Trechos.Where(q => q.Capa))
        {
            rot.Add((t.Z0, $"base da capa: {N(t.V0)}"));
            rot.Add((t.Z1, $"topo da capa: {N(t.V1)}"));
        }
        if (capa != null && dist.Trechos.All(q => !q.Capa)) rot.Add((zMax, "capa: sem tensão"));
        var zs = rot.Select(r => r.Z).ToList();
        double gap = fs * 1.15;
        // de cima para baixo: cada rótulo pelo menos "gap" abaixo do anterior
        var ordem = Enumerable.Range(0, rot.Count).OrderByDescending(k => rot[k].Z).ThenByDescending(k => k).ToList();
        var zTxt = new double[rot.Count]; double ult = double.PositiveInfinity;
        foreach (int k in ordem) { double zz = Math.Min(rot[k].Z, ult - gap); zTxt[k] = zz; ult = zz; }
        double desloc = Math.Max(0, -zTxt.Min() - 0.4 * fs);   // se desceu abaixo do fundo, sobe tudo
        for (int k = 0; k < rot.Count; k++)
        {
            double zt = zTxt[k] + desloc;
            var (a, bb) = Largura(dist.Trechos.Any(q => q.Capa) && rot[k].T.Contains("capa") ? capa : peca, Math.Min(Math.Max(rot[k].Z, 0.01), zMax - 0.01));
            double xa = Math.Max(bb, a) + 0.5;
            sb.Append($"<polyline points=\"{F(xa)},{Y(rot[k].Z)} {F(xr - 1)},{Y(zt)} {F(xr)},{Y(zt)}\" fill=\"none\" stroke=\"#555\" stroke-width=\"0.25\"/>");
            sb.Append($"<text x=\"{F(xr + 0.6)}\" y=\"{F(-zt + fs * 0.35)}\" font-size=\"{F(fs)}\" fill=\"#111\">{H(rot[k].T)}</text>");
        }
        sb.Append($"<text x=\"{F(vbx + 1)}\" y=\"{F(vby + fs * 1.2)}\" font-size=\"{F(fs)}\" fill=\"#111\" font-weight=\"700\">x = {N(m.X[i], "0")} cm · {H(g.Unidade)}</text>");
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
    /// estágio), a linha neutra e a marca da seção escolhida (uma por estação do seletor; a página mostra a escolhida).
    /// </summary>
    internal static string SvgElevacao(GrandezaMapa g, ProtensaoModelo m, CombinacaoProtensao cb, double smax, List<int> marcas, string id)
    {
        int n = m.X.Length; double L = m.X[n - 1];
        const double W = 900, Hp = 120, mx = 40, my = 20;
        double hTot = 0;
        for (int i = 0; i < n; i++) foreach (var t in g.Valores(m, cb, i).Trechos) hTot = Math.Max(hTot, t.Z1);
        if (hTot <= 0) return "";
        double sx = W / L, sz = Hp / hTot;
        string X(double x) => F(mx + x * sx);
        string Z(double z) => F(my + (hTot - z) * sz);
        int passo = Math.Max(1, (int)Math.Ceiling(n / 90.0));
        var cols = Enumerable.Range(0, n).Where(i => i % passo == 0).ToList(); if (cols[cols.Count - 1] != n - 1) cols.Add(n - 1);
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgelev\" viewBox=\"0 0 {F(W + 2 * mx)} {F(Hp + 2 * my + 18)}\" role=\"img\" aria-label=\"{H(g.Nome)} ao longo da viga\"><defs>");
        var bordas = new List<double>();
        for (int k = 0; k < cols.Count; k++)
        {
            double xa = k == 0 ? 0 : (m.X[cols[k - 1]] + m.X[cols[k]]) / 2, xb = k == cols.Count - 1 ? L : (m.X[cols[k]] + m.X[cols[k + 1]]) / 2;
            var d = g.Valores(m, cb, cols[k]);
            int ip = 0;
            foreach (var t in d.Trechos)
            {
                sb.Append($"<linearGradient id=\"{id}_{k}_{ip}\" x1=\"0\" y1=\"1\" x2=\"0\" y2=\"0\">");
                const int K = 4;
                for (int q = 0; q <= K; q++) sb.Append($"<stop offset=\"{F((double)q / K)}\" stop-color=\"{Cor(Escala(t.V0 + (t.V1 - t.V0) * q / K, smax))}\"/>");
                sb.Append("</linearGradient>");
                ip++;
            }
        }
        sb.Append("</defs>");
        for (int k = 0; k < cols.Count; k++)
        {
            double xa = k == 0 ? 0 : (m.X[cols[k - 1]] + m.X[cols[k]]) / 2, xb = k == cols.Count - 1 ? L : (m.X[cols[k]] + m.X[cols[k + 1]]) / 2;
            var d = g.Valores(m, cb, cols[k]);
            int ip = 0;
            foreach (var t in d.Trechos)
            {
                sb.Append($"<rect x=\"{X(xa)}\" y=\"{Z(t.Z1)}\" width=\"{F((xb - xa) * sx + 0.4)}\" height=\"{F((t.Z1 - t.Z0) * sz)}\" fill=\"url(#{id}_{k}_{ip})\"/>");
                ip++;
            }
        }
        // linha neutra ao longo da viga (por trecho; quebra onde não há zero)
        foreach (bool capa in new[] { false, true })
        {
            var pts = new List<string>();
            void Fechar() { if (pts.Count > 1) sb.Append($"<polyline points=\"{string.Join(" ", pts)}\" fill=\"none\" stroke=\"#000\" stroke-width=\"1\" stroke-dasharray=\"4 3\"/>"); pts.Clear(); }
            foreach (int i in cols)
            {
                var t = g.Valores(m, cb, i).Trechos.Where(q => q.Capa == capa).Select(q => ((double, double, double, double)?)(q.Z0, q.V0, q.Z1, q.V1)).FirstOrDefault();
                if (t is { } tt && tt.Item2 * tt.Item4 < 0) pts.Add($"{X(m.X[i])},{Z(tt.Item1 + (tt.Item3 - tt.Item1) * (0 - tt.Item2) / (tt.Item4 - tt.Item2))}");
                else Fechar();
            }
            Fechar();
        }
        // contorno, apoios e interface
        double hP = g.Valores(m, cb, m.IMeio).Trechos.First(q => !q.Capa).Z1;
        sb.Append($"<rect x=\"{X(0)}\" y=\"{Z(hP)}\" width=\"{F(L * sx)}\" height=\"{F(hP * sz)}\" fill=\"none\" stroke=\"#222\" stroke-width=\"1\"/>");
        if (hTot > hP + 1e-9) sb.Append($"<rect x=\"{X(0)}\" y=\"{Z(hTot)}\" width=\"{F(L * sx)}\" height=\"{F((hTot - hP) * sz)}\" fill=\"{(g.Valores(m, cb, m.IMeio).Trechos.Any(q => q.Capa) ? "none" : "#d7d7d7")}\" stroke=\"#222\" stroke-width=\"0.8\"/>");
        foreach (double xa in new[] { m.Xa, m.Xb })
            sb.Append($"<polygon points=\"{X(xa)},{Z(0)} {F(mx + xa * sx - 6)},{F(my + hTot * sz + 10)} {F(mx + xa * sx + 6)},{F(my + hTot * sz + 10)}\" fill=\"#3d7bff\"/>");
        foreach (int i in marcas)
            sb.Append($"<g data-xm=\"{i}\"{(i == m.IMeio ? "" : " hidden")}><line x1=\"{X(m.X[i])}\" y1=\"{F(my - 8)}\" x2=\"{X(m.X[i])}\" y2=\"{F(my + hTot * sz + 4)}\" stroke=\"#000\" stroke-width=\"1.6\"/>" +
                      $"<text x=\"{X(m.X[i])}\" y=\"{F(my - 10)}\" font-size=\"11\" text-anchor=\"middle\" fill=\"#000\">x = {N(m.X[i], "0")}</text></g>");
        sb.Append($"<text x=\"{F(mx)}\" y=\"{F(Hp + 2 * my + 14)}\" font-size=\"11\" fill=\"#333\">0</text>");
        sb.Append($"<text x=\"{F(mx + W)}\" y=\"{F(Hp + 2 * my + 14)}\" font-size=\"11\" fill=\"#333\" text-anchor=\"end\">{N(L, "0")} cm · altura ampliada ×{N(sz / sx, "0.#")}</text>");
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Legenda da escala: barra arco-íris de −smáx a +smáx com o zero marcado.</summary>
    internal static string SvgLegenda(GrandezaMapa g, double smax, string id)
    {
        const double W = 420, Hb = 14, mx = 30;
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgleg\" viewBox=\"0 0 {F(W + 2 * mx)} 52\" role=\"img\" aria-label=\"escala\"><defs><linearGradient id=\"{id}\" x1=\"0\" y1=\"0\" x2=\"1\" y2=\"0\">");
        for (int k = 0; k <= 24; k++) sb.Append($"<stop offset=\"{F(k / 24.0)}\" stop-color=\"{Cor(k / 24.0)}\"/>");
        sb.Append($"</linearGradient></defs><rect x=\"{F(mx)}\" y=\"16\" width=\"{F(W)}\" height=\"{F(Hb)}\" fill=\"url(#{id})\" stroke=\"#333\" stroke-width=\"0.6\"/>");
        foreach (double f in new[] { -1, -0.5, 0, 0.5, 1 })
        {
            double x = mx + (0.5 + 0.5 * f) * W;
            sb.Append($"<line x1=\"{F(x)}\" y1=\"{(f == 0 ? 11 : 14)}\" x2=\"{F(x)}\" y2=\"{F(16 + Hb + 3)}\" stroke=\"#000\" stroke-width=\"{(f == 0 ? "2" : "0.8")}\"/>");
            sb.Append($"<text x=\"{F(x)}\" y=\"{F(16 + Hb + 15)}\" font-size=\"11\" text-anchor=\"middle\" fill=\"#111\"{(f == 0 ? " font-weight=\"700\"" : "")}>{N(f * smax, "0.0")}</text>");
        }
        sb.Append($"<text x=\"{F(mx)}\" y=\"10\" font-size=\"11\" fill=\"#1d39c4\">← {H(g.Negativo)}</text>");
        sb.Append($"<text x=\"{F(mx + W / 2)}\" y=\"9\" font-size=\"11\" text-anchor=\"middle\" fill=\"#111\">{H(g.Nome)} ({H(g.Unidade)})</text>");
        sb.Append($"<text x=\"{F(mx + W)}\" y=\"10\" font-size=\"11\" text-anchor=\"end\" fill=\"#b42318\">{H(g.Positivo)} →</text>");
        return sb.Append("</svg>").ToString();
    }
}
