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
/// Aba CAMPOS DE TENSÕES da janela de análise de viga (D74): a viga em elevação com o campo de tensões descontínuo do ELU
/// (<see cref="CamposTensoesViga"/>) — a MESMA apresentação na viga armada e na protendida: compressão em azul (intensidade = σ/limite),
/// tirantes em verde-azulado com a espessura proporcional à força e o rótulo dela, aproveitamento ≥ 90 % em laranja e &gt; 100 % em vermelho
/// (<see cref="CriterioLimite"/>), apoios e cargas, escala vertical ampliada; faixas dos aproveitamentos das bielas e dos estribos; os dentes
/// Gerber em detalhe (o modelo de bielas e tirantes do cálculo); a tabela por seção para conferir à mão. SVG feito aqui (D26); a página só
/// troca o modelo (seletor) quando há mais de um.
/// </summary>
internal static class CamposTensoesJanela
{
    private static string F(double v) => (Math.Round(v, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
    private static string N(double x, string f = "0.##") => double.IsNaN(x) || double.IsInfinity(x) ? "—" : Fmt.Virgula(Math.Abs(x) < 1e-9 ? 0 : x, f);
    private static string H(string s) => DesenhoSvg.Esc(s);
    private static string Pct(double uso) => CriterioLimite.UsoTexto(uso);

    // ------------------------------------------------------------------ cores (a convenção da D74)

    /// <summary>
    /// Classe do aproveitamento (a das tabelas, D71): passa de 100 % além da tolerância única (<see cref="ToleranciaVerificacao"/>, 0,1 % do
    /// limite, D73) não atende, ≥ 90 % atenção.
    /// </summary>
    internal static ClasseLimite Classe(double uso) =>
        double.IsNaN(uso) ? ClasseLimite.Neutro : CriterioLimite.Classe(ToleranciaVerificacao.Atende(uso, 1, true), uso);

    private const string Vermelho = "#d92d20", Laranja = "#f08c00", Tirante = "#0f766e";

    /// <summary>Compressão: azul do claro (0) ao escuro (90 %); laranja ≥ 90 %; vermelho &gt; 100 %. <paramref name="min"/> = intensidade mínima.</summary>
    internal static string CorCompressao(double uso, double min = 0)
    {
        var k = Classe(uso);
        if (k == ClasseLimite.NaoAtende) return Vermelho;
        if (k == ClasseLimite.Atencao) return Laranja;
        double t = Math.Max(min, Math.Min(1, (double.IsNaN(uso) ? 0 : uso) / CriterioLimite.LimiarAtencao));
        int L(double a, double b) => (int)Math.Round(a + (b - a) * t);
        return $"#{L(226, 29):x2}{L(236, 78):x2}{L(255, 216):x2}";
    }

    /// <summary>Tirante: verde-azulado; laranja ≥ 90 %; vermelho &gt; 100 %.</summary>
    internal static string CorTirante(double uso)
    {
        var k = Classe(uso);
        return k == ClasseLimite.NaoAtende ? Vermelho : k == ClasseLimite.Atencao ? Laranja : Tirante;
    }

    private static string Css(double uso) => CriterioLimite.Css(Classe(uso));

    // ------------------------------------------------------------------ aba

    /// <summary>
    /// O bloco da aba: aviso do modelo (limite inferior, não o CSFM), seletor de modelo (protendida com mais de um), e por modelo a elevação,
    /// a legenda, os dentes, a tabela por seção e as hipóteses; no fim, o que o CSFM completo exigiria. <paramref name="forca"/> e
    /// <paramref name="momento"/> formatam nas unidades da janela.
    /// </summary>
    public static string Html(CalculoJanelaViga c, Func<double, string, string> forca, Func<double, string, string> momento)
    {
        var mods = CamposTensoesViga.Montar(c.Calculo);
        var sb = new StringBuilder("<div class=\"campos\">");
        sb.Append("<p class=\"camposaviso\"><b>Campo de tensões descontínuo de equilíbrio (limite inferior) no ELU</b> — montado com os números do cálculo " +
                  "(treliça de Mörsch do modelo I, θ = 45°, a zona comprimida do estado último, a decalagem aℓ e, nos dentes Gerber, o modelo de bielas e " +
                  "tirantes do cálculo). Não é o CSFM (Compatible Stress Field Method): não há compatibilidade de deformações, fissuração nem tension " +
                  "stiffening — o desenho mostra um caminho de forças em equilíbrio que respeita os limites, e os aproveitamentos são os das verificações K/KP.</p>");
        if (mods.Count == 0)
            return sb.Append("<p class=\"vazio\">Sem campo de tensões: o cálculo não chegou à armadura inferior.</p></div>").ToString();
        int k0 = 0;
        var rp = c.Calculo.Protensao;
        if (rp != null && rp.Modelos.Count == mods.Count)
        {
            var pior = rp.Modelos.OrderBy(q => q.MRdSobreMSdMin).First();
            k0 = rp.Modelos.IndexOf(pior);
        }
        if (mods.Count > 1)
        {
            sb.Append("<div class=\"campossel\"><label>Modelo <select data-campos=\"m\">");
            for (int k = 0; k < mods.Count; k++) sb.Append($"<option value=\"{k}\"{(k == k0 ? " selected" : "")}>{H(mods[k].Nome)}</option>");
            sb.Append("</select></label></div>");
        }
        for (int k = 0; k < mods.Count; k++)
            sb.Append($"<div class=\"campovar\" data-k=\"{k}\"{(k == k0 ? "" : " hidden")}>").Append(Variante(mods[k], k, forca, momento)).Append("<!--fimcampo--></div>");
        sb.Append("<details class=\"passos\"><summary>O CSFM completo — possível etapa futura</summary><ul class=\"consid\">" +
                  "<li>O CSFM (Kaufmann, Mata-Falcón e colegas) resolve a viga como membrana por elementos finitos NÃO lineares: concreto só à compressão com " +
                  "a lei parabólica e a redução da resistência pela deformação transversal (kc, fib Model Code 2010), armaduras e cordoalhas discretas aderidas " +
                  "com tension stiffening (modelo do tirante fissurado), a protensão com a transferência, e verifica as deformações (εs, εc) além das tensões.</li>" +
                  "<li>O que exigiria aqui: malha 2D da elevação com a largura b(z) da seção e as mesas; um solver não linear próprio (Newton com controle de " +
                  "carga e amolecimento) — o núcleo tem hoje só a chapa 2D LINEAR (Chapa2D, pelo CalculiX, usada na escada); leis do aço com encruamento e da " +
                  "aderência; geração automática das barras a partir da proposta (estribos, longitudinais, dentes); pós-processamento (campos principais, " +
                  "deformações, abertura de fissuras) e validação contra ensaios ou contra um programa de referência.</li>" +
                  "<li>Estimativa honesta: da ordem de 2 a 3 meses de trabalho para uma primeira versão confiável na viga (o solver não linear e a validação são " +
                  "a maior parte), sem contar dentes e aberturas, que pedem malha mais fina e modelos de nó.</li></ul></details>");
        return sb.Append("</div>").ToString();
    }

    private static string Variante(CampoTensoesModelo cm, int k, Func<double, string, string> forca, Func<double, string, string> momento)
    {
        var sb = new StringBuilder();
        var e = cm.Estacoes;
        string Max(string nome, Func<EstacaoCampo, double> f)
        {
            var l = e.Where(q => !double.IsNaN(f(q))).ToList();
            if (l.Count == 0) return "";
            var q0 = l.OrderByDescending(f).First();
            string cls = Css(f(q0));
            return $"{H(nome)} <span class=\"{cls}\">{H(Pct(f(q0)))}</span> (x = {H(N(q0.X, "0"))})";
        }
        var partes = new List<string> { Max("banzo", q => q.UsoBanzo), Max("tirante", q => q.UsoTirante), Max("bielas", q => q.UsoBiela), Max("estribos", q => q.UsoEstribo) };
        if (e.Any(q => !double.IsNaN(q.UsoTiranteSup))) partes.Add(Max("tirante do negativo", q => q.UsoTiranteSup));
        foreach (var d in cm.Dentes)
        {
            double u = new[] { d.UsoTirante, d.UsoSuspensao, d.UsoBielaAB, d.UsoNoA, d.UsoNoB, d.UsoBielaCE }.Max();
            partes.Add($"dente {(d.Esquerda ? "esq." : "dir.")} <span class=\"{Css(u)}\">{H(Pct(u))}</span>");
        }
        sb.Append($"<p class=\"mapacap\"><b>{H(cm.Nome)}</b> — maiores aproveitamentos: {string.Join(" · ", partes.Where(p => p.Length > 0))}.</p>");
        sb.Append($"<p class=\"sub\">Tirante inferior: {H(cm.TextoTirante)}. Estribos: {H(cm.TextoEstribos)}. fcd2 = 0,60·αv2·fcd = {H(N(cm.Fcd2 * 10, "0.00"))} MPa " +
                  $"(αv2 = {H(N(cm.Alfav2, "0.000"))}); fyd = {H(N(cm.Fyd * 10, "0"))} MPa; fywd = {H(N(cm.Fywd * 10, "0"))} MPa.</p>");
        sb.Append(SvgElevacao(cm, $"ct{k}", forca));
        sb.Append(SvgLegenda(cm, $"ctl{k}"));
        if (cm.Dentes.Count > 0)
        {
            sb.Append("<div class=\"camposdentes\">");
            foreach (var d in cm.Dentes) sb.Append("<figure>").Append(SvgDente(d, forca)).Append(LegendaDente(d, forca)).Append("</figure>");
            sb.Append("</div>");
        }
        sb.Append(Tabela(cm, forca, momento));
        sb.Append("<h4>Hipóteses e simplificações deste modelo</h4><ul class=\"consid\">").Append(string.Concat(cm.Hipoteses.Select(h => $"<li>{H(h)}</li>")))
          .Append("<li>Leques (campos em leque) nos apoios e sob as cargas concentradas: desenhados entre o nó e o banzo oposto, no comprimento z·cot θ; " +
                  "a verificação dos nós dos apoios das pontas retas (pressão no aparelho de apoio) não faz parte do cálculo de hoje.</li>")
          .Append(cm.Dentes.Count > 0 ? "<li>Dentes Gerber: o modelo de bielas e tirantes do passo 7 (fase final" + (cm.Dentes.Any(d => d.Fase.Length > 0) ? ", com a capa" : "") +
                                         "); com a capa, a fase transitória (só a peça) está na memória e nas verificações K11 e K43 a K46.</li>" : "")
          .Append("</ul>");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ tabela

    private static string Tabela(CampoTensoesModelo cm, Func<double, string, string> forca, Func<double, string, string> momento)
    {
        var cab = new List<string> { "Seção", "x (cm)", "Md", "Vd", "z (cm)", "Fc", "Fs (com aℓ)", "Fs,R" };
        if (cm.Protendida) cab.Add("Pd = 0,9·P∞");
        cab.AddRange(new[] { "σcw (MPa)", "Asw/s nec.", "Asw/s adot.", "banzo", "tirante", "bielas", "estribos" });
        bool neg = cm.Estacoes.Any(q => !double.IsNaN(q.UsoTiranteSup) || q.FsSup > 0);
        if (neg) cab.AddRange(new[] { "Md−", "Fs,sup", "tir. sup." });
        var sb = new StringBuilder("<h4>Valores por seção (para conferir à mão)</h4>");
        sb.Append("<p class=\"sub\">Fc = Md/z; Fs = Md/z com a decalagem aℓ (no apoio: Rst = (aℓ/d)·Vd); Fs,R = a resistência do tirante; σcw = |Vd|/(bw·0,9d·sen θ·cos θ); " +
                  "aproveitamentos = demanda/resistência (bielas: σcw/fcd2 = Vd/VRd2" + (cm.Estacoes.Any(q => q.Td > 1e-9) ? " + Td/TRd2" : "") +
                  "; estribos: Asw/s necessário/adotado). Asw/s em cm²/m; forças e momentos nas unidades da janela.</p>");
        sb.Append("<div class=\"rolar\"><table class=\"tbv fixa1\"><thead><tr>");
        for (int i = 0; i < cab.Count; i++) sb.Append(i == 0 ? "<th>" : "<th class=\"n\">").Append(H(cab[i])).Append("</th>");
        sb.Append("</tr></thead><tbody>");
        foreach (var (i, nome) in cm.Conferencia)
        {
            var q = cm.Estacoes[i];
            string Td(string t, string cls = "", string tit = "") =>
                $"<td class=\"{("n " + cls).Trim()}\"{(tit.Length > 0 ? $" title=\"{H(tit)}\"" : "")}>{H(t)}</td>";
            sb.Append("<tr>").Append($"<td>{H(nome)}</td>").Append(Td(N(q.X, "0"))).Append(Td(momento(Math.Abs(q.Md) < 0.05 ? 0 : q.Md, "0.0"))).Append(Td(forca(Math.Abs(q.Vd) < 0.05 ? 0 : q.Vd, "0.0")))
              .Append(Td(N(q.ZEfetivo < q.Z - 1e-6 ? q.ZEfetivo : q.Z, "0.0"), "", q.ZEfetivo < q.Z - 1e-6 ? $"linha de pressões: Md/Pd (z do estado último = {N(q.Z, "0.0")} cm)" : ""))
              .Append(Td(forca(q.Fc, "0.0"))).Append(Td(forca(q.Fs, "0.0"), "", q.NoApoio ? "nó do apoio: Rst = (aℓ/d)·Vd (18.3.2.4)" : $"aℓ = {N(q.Al, "0.0")} cm"))
              .Append(Td(forca(q.FsR, "0.0")));
            if (cm.Protendida) sb.Append(Td(forca(q.Pd, "0.0")));
            sb.Append(Td(N(q.SigmaCw * 10, "0.00"))).Append(Td(N(q.AswNec, "0.00"))).Append(Td(N(q.AswAdotado, "0.00"), "",
                q.EstriboEsp > 0 ? $"ø{N(q.EstriboBitola, "0.#")} c/{N(q.EstriboEsp, "0.#")}, {q.EstriboRamos} ramos" : ""));
            foreach (var u in new[] { q.UsoBanzo, q.UsoTirante, q.UsoBiela, q.UsoEstribo })
                sb.Append(Td(Pct(u), Css(u), CriterioLimite.Rotulo(Classe(u))));
            if (neg)
                sb.Append(Td(q.MdNeg < 0 ? momento(q.MdNeg, "0.0") : "—")).Append(Td(q.FsSup > 0 ? forca(q.FsSup, "0.0") : "—"))
                  .Append(Td(double.IsNaN(q.UsoTiranteSup) ? (q.FsSup > 0 ? "na capa" : "—") : Pct(q.UsoTiranteSup), Css(q.UsoTiranteSup)));
            sb.Append("</tr>");
        }
        return sb.Append("</tbody></table></div>").ToString();
    }

    // ------------------------------------------------------------------ elevação

    /// <summary>Estações do desenho: no máximo ~110 (as pontas e os nós dos apoios sempre).</summary>
    private static List<EstacaoCampo> Amostra(CampoTensoesModelo cm)
    {
        var e = cm.Estacoes;
        int passo = Math.Max(1, (int)Math.Ceiling(e.Count / 110.0));
        var l = new List<EstacaoCampo>();
        for (int i = 0; i < e.Count; i++)
            if (i % passo == 0 || i == e.Count - 1 || e[i].NoApoio) l.Add(e[i]);
        return l;
    }

    /// <summary>
    /// Faixas com a cor por trecho, juntando os trechos vizinhos da mesma cor num só polígono: (x, cota de cima, cota de baixo, cor) por estação
    /// (a cor de cada trecho é a da estação da esquerda).
    /// </summary>
    private static void Faixas(StringBuilder sb, IList<(double X, double Y0, double Y1, string Cor)> p, string extra = "")
    {
        int i = 0;
        while (i < p.Count - 1)
        {
            int j = i;
            while (j + 1 < p.Count - 1 && p[j + 1].Cor == p[i].Cor) j++;
            var sup = new List<string>(); var inf = new List<string>();
            for (int q = i; q <= j + 1; q++) { sup.Add($"{F(p[q].X)},{F(p[q].Y0)}"); inf.Add($"{F(p[q].X)},{F(p[q].Y1)}"); }
            inf.Reverse();
            if (p[i].Cor != null) sb.Append($"<polygon points=\"{string.Join(" ", sup.Concat(inf))}\" fill=\"{p[i].Cor}\"{extra}/>");
            i = j + 1;
        }
    }

    private static string Texto(double x, double y, string t, double tam = 11, string ancora = "middle", string cor = "#111", bool negrito = false) =>
        $"<text x=\"{F(x)}\" y=\"{F(y)}\" font-size=\"{F(tam)}\" text-anchor=\"{ancora}\" fill=\"{cor}\"{(negrito ? " font-weight=\"700\"" : "")} " +
        $"stroke=\"#fff\" stroke-width=\"3\" paint-order=\"stroke\" stroke-linejoin=\"round\">{H(t)}</text>";

    /// <summary>Rótulos numa linha sem sobrepor: escolhe, na ordem de prioridade, os que ficam a pelo menos <paramref name="dist"/> dos já postos.</summary>
    private static List<(double Px, string T, string Cor)> SemSobrepor(IEnumerable<(double Px, string T, string Cor, int Prio)> l, double dist, double xMin, double xMax)
    {
        var ok = new List<(double Px, string T, string Cor)>();
        foreach (var r in l.OrderBy(q => q.Prio))
        {
            double w = r.T.Length * 5.6;   // largura aproximada do texto (11 px)
            double px = Math.Max(xMin + w / 2, Math.Min(xMax - w / 2, r.Px));
            if (ok.All(o => Math.Abs(o.Px - px) >= Math.Max(dist, (w + o.T.Length * 5.6) / 2 + 8))) ok.Add((px, r.T, r.Cor));
        }
        return ok;
    }

    /// <summary>A viga em elevação com o campo de tensões (escala vertical ampliada, no máximo ×3).</summary>
    internal static string SvgElevacao(CampoTensoesModelo cm, string id, Func<double, string, string> forca)
    {
        const double W = 1000, mx = 70;
        if (cm.Estacoes.Count < 2) return "<p class=\"vazio\">Sem seções para desenhar o campo de tensões.</p>";
        double L = cm.L, sx = W / L;
        double sz = Math.Max(sx, Math.Min(210 / cm.HTotal, 3 * sx)), Hp = cm.HTotal * sz;
        const double yTop = 78;
        double yBot = yTop + Hp;
        double X(double x) => mx + x * sx;
        double Y(double z) => yTop + (cm.HTotal - z) * sz;
        var est = Amostra(cm);
        var sb = new StringBuilder();
        double alturaSvg = yBot + 124;
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgcampo\" viewBox=\"0 0 {F(W + 2 * mx)} {F(alturaSvg)}\" role=\"img\" " +
                  $"aria-label=\"Campo de tensões — {H(cm.Nome)}\"><defs>" +
                  $"<pattern id=\"{id}_p\" width=\"6\" height=\"6\" patternUnits=\"userSpaceOnUse\" patternTransform=\"rotate(45)\"><rect width=\"6\" height=\"6\" fill=\"#0b4f49\"/>" +
                  "<line x1=\"0\" y1=\"0\" x2=\"0\" y2=\"6\" stroke=\"#7fd1c7\" stroke-width=\"2\"/></pattern></defs>");
        sb.Append($"<rect x=\"0\" y=\"0\" width=\"{F(W + 2 * mx)}\" height=\"{F(alturaSvg)}\" fill=\"#fff\"/>");
        // ---- contorno da peça (com os recortes dos dentes) e o 2º estágio
        double zDE = cm.AlturaDenteE > 0 ? cm.HPeca - cm.AlturaDenteE : 0, zDD = cm.AlturaDenteD > 0 ? cm.HPeca - cm.AlturaDenteD : 0;
        var cont = new List<(double, double)> { (0, zDE), (cm.CompDenteE, zDE), (cm.CompDenteE, 0), (L - cm.CompDenteD, 0), (L - cm.CompDenteD, zDD), (L, zDD), (L, cm.HPeca), (0, cm.HPeca) };
        string Pts(IEnumerable<(double X, double Z)> l) => string.Join(" ", l.Select(p => $"{F(X(p.X))},{F(Y(p.Z))}"));
        sb.Append($"<polygon points=\"{Pts(cont)}\" fill=\"#f3f4f6\" stroke=\"none\"/>");
        if (cm.HTotal > cm.HPeca + 1e-6)
            sb.Append($"<rect x=\"{F(X(0))}\" y=\"{F(Y(cm.HTotal))}\" width=\"{F(L * sx)}\" height=\"{F((cm.HTotal - cm.HPeca) * sz)}\" fill=\"#eef2f7\"/>");
        // ---- cordoalhas (protendida): aderentes cheias, isoladas tracejadas, fim da transferência
        foreach (var g in cm.Cordoalhas)
        {
            double a = g.Ini + g.IsolE, b = g.Fim - g.IsolD;
            string cor = g.NoTirante ? "#3f3f46" : "#a1a1aa";
            if (g.IsolE > 0) sb.Append($"<line x1=\"{F(X(g.Ini))}\" y1=\"{F(Y(g.Y))}\" x2=\"{F(X(a))}\" y2=\"{F(Y(g.Y))}\" stroke=\"#a1a1aa\" stroke-width=\"1\" stroke-dasharray=\"3 3\"/>");
            if (g.IsolD > 0) sb.Append($"<line x1=\"{F(X(b))}\" y1=\"{F(Y(g.Y))}\" x2=\"{F(X(g.Fim))}\" y2=\"{F(Y(g.Y))}\" stroke=\"#a1a1aa\" stroke-width=\"1\" stroke-dasharray=\"3 3\"/>");
            sb.Append($"<line x1=\"{F(X(a))}\" y1=\"{F(Y(g.Y))}\" x2=\"{F(X(b))}\" y2=\"{F(Y(g.Y))}\" stroke=\"{cor}\" stroke-width=\"1\"/>");
            foreach (double xt in new[] { a + g.Lbpt, b - g.Lbpt })
                sb.Append($"<line x1=\"{F(X(xt))}\" y1=\"{F(Y(g.Y) - 3)}\" x2=\"{F(X(xt))}\" y2=\"{F(Y(g.Y) + 3)}\" stroke=\"{cor}\" stroke-width=\"1\"/>");
        }
        // ---- alma: o campo de bielas (fundo por trecho com a cor do σcw/fcd2) e as bielas a θ
        var alma = est.Select(q => (X(q.X), Y0: Y(cm.HTotal - q.AlturaBanzo), Y1: Y(q.ZTirante), Cor: CorCompressao(Q(q.UsoBiela), 0) + "")).ToList();
        Faixas(sb, alma, " fill-opacity=\"0.55\"");
        double zMed = cm.Estacoes.Count > 0 ? cm.Estacoes.Average(q => q.Z) : cm.HTotal * 0.8;
        double passo = Math.Max(zMed / 2, L / 70);
        double cot = 1 / Math.Tan(cm.Theta);
        EstacaoCampo Em(double x) => cm.Estacoes.OrderBy(q => Math.Abs(q.X - x)).First();
        for (double xb = cm.X0 + passo / 2; xb < cm.X1; xb += passo)
        {
            var q0 = Em(xb);
            double zz = q0.Z, sgn = q0.Vd >= 0 ? 1 : -1;
            double xt = xb + sgn * zz * cot;
            if (xt < cm.X0 - 1e-6 || xt > cm.X1 + 1e-6) continue;
            var qm = Em((xb + xt) / 2);
            if (Math.Sign(qm.Vd) != 0 && Math.Sign(qm.Vd) != (int)sgn) continue;   // na troca de sinal do cortante, sem biela atravessada
            sb.Append($"<line x1=\"{F(X(xb))}\" y1=\"{F(Y(q0.ZTirante))}\" x2=\"{F(X(xt))}\" y2=\"{F(Y(cm.HTotal - qm.AlturaBanzo))}\" stroke=\"{CorCompressao(Q(qm.UsoBiela), 0.35)}\" stroke-width=\"2.2\" stroke-linecap=\"round\"/>");
        }
        // ---- leques: nos apoios (do nó do tirante ao banzo, em z·cot θ) e sob as cargas concentradas (do banzo ao tirante, dos dois lados)
        foreach (var lq in cm.Leques)
        {
            var q0 = Em(lq.X);
            string cor = CorCompressao(Q(q0.UsoBiela), 0.45);
            if (lq.Apoio)
                for (int f = 1; f <= 5; f++)
                {
                    double xt = lq.X + lq.Sentido * q0.Z * cot * f / 5;
                    sb.Append($"<line x1=\"{F(X(lq.X))}\" y1=\"{F(Y(q0.ZTirante))}\" x2=\"{F(X(xt))}\" y2=\"{F(Y(cm.HTotal - Em(xt).AlturaBanzo))}\" stroke=\"{cor}\" stroke-width=\"1.6\"/>");
                }
            else
                foreach (int s in new[] { -1, 1 })
                    for (int f = 1; f <= 3; f++)
                    {
                        double xt = lq.X + s * q0.Z * cot * f / 3;
                        if (xt < cm.X0 || xt > cm.X1) continue;
                        sb.Append($"<line x1=\"{F(X(lq.X))}\" y1=\"{F(Y(cm.HTotal - q0.AlturaBanzo))}\" x2=\"{F(X(xt))}\" y2=\"{F(Y(Em(xt).ZTirante))}\" stroke=\"{cor}\" stroke-width=\"1.6\"/>");
                    }
        }
        // ---- espalhamento da protensão nas pontas (região D): da ancoragem das cordoalhas do tirante até a altura toda, num comprimento ≈ h
        foreach (var pp in cm.PontasProtensao)
        {
            var g = cm.Cordoalhas.Where(q => q.NoTirante).ToList();
            if (g.Count == 0) continue;
            double yT = g.Average(q => q.Y);
            double x0 = pp.Esquerda ? g.Min(q => q.Ini + q.IsolE) : g.Max(q => q.Fim - q.IsolD), dir = pp.Esquerda ? 1 : -1;
            double comp = Math.Max(pp.Lbpt, cm.HTotal);
            for (int f = 1; f <= 4; f++)
                sb.Append($"<line x1=\"{F(X(x0 + dir * pp.Lbpt / 2))}\" y1=\"{F(Y(yT))}\" x2=\"{F(X(x0 + dir * comp))}\" y2=\"{F(Y(cm.HTotal * f / 4.4))}\" stroke=\"#3b82f6\" stroke-width=\"1.1\" stroke-dasharray=\"5 3\"/>");
            // fretagem: tirantes verticais na zona de h/4 junto da ponta
            for (int f = 0; f < 3; f++)
            {
                double xf = (pp.Esquerda ? 0 : L) + dir * (pp.ZonaFretagem * (f + 0.5) / 3);
                sb.Append($"<line x1=\"{F(X(xf))}\" y1=\"{F(Y(Math.Max(0, yT - 3)))}\" x2=\"{F(X(xf))}\" y2=\"{F(Y(Math.Min(cm.HPeca, yT + cm.HPeca * 0.45)))}\" stroke=\"{Tirante}\" stroke-width=\"1.2\"/>");
            }
        }
        // ---- banzo comprimido (zona comprimida do estado último) com a cor de Fc/FcR; na protendida, a linha de pressões
        var banzo = est.Select(q => (X(q.X), Y0: Y(cm.HTotal), Y1: Y(cm.HTotal - q.AlturaBanzo), Cor: q.Fc > 1e-6 && q.ZEfetivo >= q.Z - 1e-6 ? CorCompressao(Q(q.UsoBanzo), 0.3) : "#e5e7eb")).ToList();
        Faixas(sb, banzo);
        // linha de pressões: só onde a protensão governa (Pd > Md/z), com uma estação de cada lado
        if (cm.Protendida)
            for (int i = 0; i < est.Count; i++)
            {
                if (!(est[i].ZEfetivo < est[i].Z - 1e-6)) continue;
                int j = i;
                while (j + 1 < est.Count && est[j + 1].ZEfetivo < est[j + 1].Z - 1e-6) j++;
                var run = est.Skip(Math.Max(0, i - 1)).Take(Math.Min(est.Count, j + 2) - Math.Max(0, i - 1)).ToList();
                if (run.Count > 1)
                    sb.Append($"<polyline points=\"{string.Join(" ", run.Select(q => $"{F(X(q.X))},{F(Y(q.ZBanzo))}"))}\" fill=\"none\" stroke=\"#1e3a8a\" stroke-width=\"1.6\" stroke-dasharray=\"6 3\"/>");
                i = j;
            }
        // ---- tirante inferior: espessura ∝ força (demanda com aℓ), contorno da resistência, parcela da protensão
        double fRef = Math.Max(1e-6, est.Max(q => Math.Max(q.FsR, q.Fs)));
        const double tMax = 9;
        double T(double f) => tMax * Math.Min(1.3, Math.Max(0, f) / fRef);
        var tir = est.Select(q => (X(q.X), Y0: Y(q.ZTirante) - T(q.Fs), Y1: Y(q.ZTirante) + T(q.Fs), Cor: CorTirante(q.UsoTirante))).ToList();
        Faixas(sb, tir, " fill-opacity=\"0.85\"");
        if (cm.Protendida)
            Faixas(sb, est.Select(q => (X(q.X), Y0: Y(q.ZTirante) - T(q.Pd), Y1: Y(q.ZTirante) + T(q.Pd), Cor: $"url(#{id}_p)")).ToList(), " fill-opacity=\"0.9\"");
        foreach (int s in new[] { -1, 1 })
            sb.Append($"<polyline points=\"{string.Join(" ", est.Select(q => $"{F(X(q.X))},{F(Y(q.ZTirante) + s * T(q.FsR))}"))}\" fill=\"none\" stroke=\"{Tirante}\" stroke-width=\"1\" stroke-dasharray=\"4 3\"/>");
        // ---- tirante superior do negativo
        var neg = est.Where(q => q.FsSup > 1e-6).ToList();
        if (neg.Count > 1)
        {
            double fN = Math.Max(1e-6, neg.Max(q => double.IsNaN(q.FsSupR) ? q.FsSup : Math.Max(q.FsSup, q.FsSupR)));
            // na altura da armadura do negativo (a superior da peça ou, com capa, a da capa — D73, item 7)
            double yS = Y(neg.Average(q => q.ZTiranteSup > 0 ? q.ZTiranteSup : cm.HPeca - 4));
            var sup = est.Select(q => (X(q.X), Y0: yS - tMax * Math.Min(1.3, q.FsSup / fN), Y1: yS + tMax * Math.Min(1.3, q.FsSup / fN), Cor: q.FsSup > 1e-6 ? CorTirante(Q(q.UsoTiranteSup)) : null)).ToList();
            Faixas(sb, sup, " fill-opacity=\"0.8\"");
        }
        // ---- contorno por cima de tudo, apoios e cargas
        sb.Append($"<polygon points=\"{Pts(cont)}\" fill=\"none\" stroke=\"#222\" stroke-width=\"1.2\"/>");
        if (cm.HTotal > cm.HPeca + 1e-6)
            sb.Append($"<rect x=\"{F(X(0))}\" y=\"{F(Y(cm.HTotal))}\" width=\"{F(L * sx)}\" height=\"{F((cm.HTotal - cm.HPeca) * sz)}\" fill=\"none\" stroke=\"#222\" stroke-width=\"0.9\" stroke-dasharray=\"6 3\"/>");
        foreach (var (xa, zApoio) in new[] { (cm.Xa, cm.Xa < cm.CompDenteE ? zDE : 0), (cm.Xb, cm.Xb > L - cm.CompDenteD ? zDD : 0) })
            sb.Append($"<polygon points=\"{F(X(xa))},{F(Y(zApoio))} {F(X(xa) - 7)},{F(Y(zApoio) + 12)} {F(X(xa) + 7)},{F(Y(zApoio) + 12)}\" fill=\"#2563eb\"/>");
        // dentes: o modelo de bielas e tirantes em escala (detalhe abaixo do desenho)
        foreach (var d in cm.Dentes) DenteNaElevacao(sb, d, cm, X, Y);
        // cargas: distribuída (setas) e concentradas
        if (cm.CargaDistribuida > 1e-6)
        {
            sb.Append($"<line x1=\"{F(X(0))}\" y1=\"34\" x2=\"{F(X(L))}\" y2=\"34\" stroke=\"#6b7280\" stroke-width=\"1\"/>");
            for (double xx = 0; xx <= L + 1e-6; xx += L / 40)
                sb.Append($"<line x1=\"{F(X(xx))}\" y1=\"34\" x2=\"{F(X(xx))}\" y2=\"52\" stroke=\"#6b7280\" stroke-width=\"0.9\"/><polygon points=\"{F(X(xx))},{F(55)} {F(X(xx) - 2.5)},{F(50)} {F(X(xx) + 2.5)},{F(50)}\" fill=\"#6b7280\"/>");
            sb.Append(Texto(X(L), 26, $"pd = γg·g + γq·q = {N(cm.CargaDistribuida, "0.0")} kN/m", 11, "end", "#374151"));
        }
        foreach (var q in cm.Cargas)
        {
            sb.Append($"<line x1=\"{F(X(q.X))}\" y1=\"18\" x2=\"{F(X(q.X))}\" y2=\"{F(yTop - 6)}\" stroke=\"#111\" stroke-width=\"2\"/>" +
                      $"<polygon points=\"{F(X(q.X))},{F(yTop - 1)} {F(X(q.X) - 5)},{F(yTop - 10)} {F(X(q.X) + 5)},{F(yTop - 10)}\" fill=\"#111\"/>");
            sb.Append(Texto(X(q.X) + 6, 14, $"Fd = {forca(q.Fd, "0.0")}", 11, "start", "#111", true));
        }
        // ---- rótulos: Fc acima da viga, Fs abaixo (nas seções de conferência e nos máximos), σcw/fcd2 nos apoios
        var conf = cm.Conferencia.Select(c => cm.Estacoes[c.I]).ToList();
        int iFc = cm.Estacoes.Count > 0 ? Enumerable.Range(0, cm.Estacoes.Count).OrderByDescending(i => cm.Estacoes[i].Fc).First() : -1;
        int iFs = cm.Estacoes.Count > 0 ? Enumerable.Range(0, cm.Estacoes.Count).OrderByDescending(i => cm.Estacoes[i].UsoTirante).First() : -1;
        var rotFc = new List<(double, string, string, int)>();
        if (iFc >= 0) { var q = cm.Estacoes[iFc]; rotFc.Add((X(q.X), $"Fc,máx = {forca(q.Fc, "0")} · {Pct(q.UsoBanzo)}", CorTexto(q.UsoBanzo, "#1e3a8a"), 0)); }
        foreach (var q in conf.Where(q => q.Fc > 1e-6 && !q.NoApoio)) rotFc.Add((X(q.X), $"Fc = {forca(q.Fc, "0")}", CorTexto(q.UsoBanzo, "#1e3a8a"), 2));
        foreach (var (px, t, cor) in SemSobrepor(rotFc.Where(r => cm.Cargas.All(c => Math.Abs(X(c.X) - r.Item1) > 60)), 90, mx, mx + W))
            sb.Append(Texto(px, yTop - 12, t, 11, "middle", cor));
        var rotFs = new List<(double, string, string, int)>();
        foreach (var q in conf.Where(q => q.NoApoio)) rotFs.Add((X(q.X), $"Rst = {forca(q.Fs, "0")} · {Pct(q.UsoTirante)}", CorTexto(q.UsoTirante, Tirante), 0));
        if (iFs >= 0) { var q = cm.Estacoes[iFs]; rotFs.Add((X(q.X), $"Fs = {forca(q.Fs, "0")} · {Pct(q.UsoTirante)}", CorTexto(q.UsoTirante, Tirante), 1)); }
        foreach (var q in conf.Where(q => !q.NoApoio)) rotFs.Add((X(q.X), $"Fs = {forca(q.Fs, "0")}", CorTexto(q.UsoTirante, Tirante), 3));
        foreach (var (px, t, cor) in SemSobrepor(rotFs, 90, mx, mx + W))
            sb.Append(Texto(px, yBot + 27, t, 11, "middle", cor));
        // ---- faixas dos aproveitamentos: bielas e estribos
        double yB = yBot + 38, yE = yBot + 58, hF = 12;
        sb.Append(Texto(mx - 6, yB + 10, "bielas", 11, "end", "#1e3a8a")).Append(Texto(mx - 6, yE + 10, "estribos", 11, "end", Tirante));
        Faixas(sb, est.Select(q => (X(q.X), yB, yB + hF, CorCompressao(Q(q.UsoBiela), 0.2))).ToList());
        Faixas(sb, est.Select(q => (X(q.X), yE, yE + hF, CorFaixaEstribo(q.UsoEstribo))).ToList());
        sb.Append($"<rect x=\"{F(X(cm.X0))}\" y=\"{F(yB)}\" width=\"{F((cm.X1 - cm.X0) * sx)}\" height=\"{F(hF)}\" fill=\"none\" stroke=\"#9ca3af\" stroke-width=\"0.6\"/>");
        sb.Append($"<rect x=\"{F(X(cm.X0))}\" y=\"{F(yE)}\" width=\"{F((cm.X1 - cm.X0) * sx)}\" height=\"{F(hF)}\" fill=\"none\" stroke=\"#9ca3af\" stroke-width=\"0.6\"/>");
        // textos das faixas: o maior uso de cada lado e do meio (bielas); por zona de estribos (bitola, espaçamento, maior uso)
        var rotB = new List<(double, string, string, int)>();
        foreach (var grupo in new[] { cm.Estacoes.Where(q => q.X <= (cm.X0 + cm.X1) / 2), cm.Estacoes.Where(q => q.X > (cm.X0 + cm.X1) / 2) })
        {
            var q = grupo.OrderByDescending(r => r.UsoBiela).FirstOrDefault();
            if (q != null) rotB.Add((X(q.X), $"σcw/fcd2 {Pct(q.UsoBiela)}", "#111", 0));
        }
        foreach (var (px, t, cor) in SemSobrepor(rotB, 120, mx, mx + W)) sb.Append(Texto(px, yB + 10, t, 10, "middle", cor));
        var zonas = new List<(double X0, double X1, string T, double U)>();
        foreach (var q in cm.Estacoes)
        {
            string tz = q.EstriboEsp > 0 ? $"ø{N(q.EstriboBitola, "0.#")} c/{N(q.EstriboEsp, "0.#")}" : "—";
            if (zonas.Count > 0 && zonas[zonas.Count - 1].T == tz) { var z = zonas[zonas.Count - 1]; zonas[zonas.Count - 1] = (z.X0, q.X, tz, Math.Max(z.U, Q(q.UsoEstribo))); }
            else zonas.Add((q.X, q.X, tz, Q(q.UsoEstribo)));
        }
        var rotE = zonas.Select(z => (X((z.X0 + z.X1) / 2), $"{z.T} · {Pct(z.U)}", "#111", 0));
        foreach (var (px, t, cor) in SemSobrepor(rotE, 110, mx, mx + W)) sb.Append(Texto(px, yE + 10, t, 10, "middle", cor));
        // ---- eixo x
        double yX = yBot + 88;
        sb.Append($"<line x1=\"{F(X(0))}\" y1=\"{F(yX)}\" x2=\"{F(X(L))}\" y2=\"{F(yX)}\" stroke=\"#6b7280\" stroke-width=\"0.8\"/>");
        var marcas = new List<(double, string, string, int)> { (X(0), "0", "#374151", 0), (X(L), N(L, "0") + " cm", "#374151", 0), (X(cm.Xa), "apoio " + N(cm.Xa, "0"), "#374151", 1),
            (X(cm.Xb), "apoio " + N(cm.Xb, "0"), "#374151", 1), (X((cm.Xa + cm.Xb) / 2), N((cm.Xa + cm.Xb) / 2, "0"), "#374151", 2) };
        foreach (var (px, _, _, _) in marcas) sb.Append($"<line x1=\"{F(px)}\" y1=\"{F(yX - 3)}\" x2=\"{F(px)}\" y2=\"{F(yX + 3)}\" stroke=\"#6b7280\" stroke-width=\"0.8\"/>");
        foreach (var (px, t, cor) in SemSobrepor(marcas, 50, mx - 30, mx + W + 30)) sb.Append(Texto(px, yX + 14, t, 10, "middle", cor));
        sb.Append(Texto(mx + W, alturaSvg - 5, $"altura ampliada ×{N(sz / sx, "0.#")} (as bielas a 45° ficam mais inclinadas no desenho)", 10, "end", "#6b7280"));
        return sb.Append("</svg>").ToString();
    }

    /// <summary>Uso para cor: NaN vira 0 (sem demanda).</summary>
    private static double Q(double u) => double.IsNaN(u) ? 0 : u;

    private static string CorTexto(double uso, string normal)
    {
        var k = Classe(uso);
        return k == ClasseLimite.NaoAtende ? Vermelho : k == ClasseLimite.Atencao ? "#b45309" : normal;
    }

    private static string CorFaixaEstribo(double uso)
    {
        var k = Classe(uso);
        if (k == ClasseLimite.NaoAtende) return Vermelho;
        if (k == ClasseLimite.Atencao) return Laranja;
        double t = Math.Max(0.15, Math.Min(1, Q(uso) / CriterioLimite.LimiarAtencao));
        int L(double a, double b) => (int)Math.Round(a + (b - a) * t);
        return $"#{L(214, 15):x2}{L(240, 118):x2}{L(236, 110):x2}";
    }

    /// <summary>O dente no desenho da viga: as barras do modelo em escala (sem rótulos — o detalhe vem à parte).</summary>
    private static void DenteNaElevacao(StringBuilder sb, DenteCampo d, CampoTensoesModelo cm, Func<double, double> X, Func<double, double> Y)
    {
        double y0 = d.AlturaViga - d.AlturaDente;   // fundo do dente (cota do fundo da viga)
        double Xd(double x) => X(d.Esquerda ? x : cm.L - x);
        double Yd(double y) => Y(y0 + y);
        var q = d.R;
        double xE = q.NoC.X + (q.NoB.Y - q.NoC.Y);
        sb.Append(Linha(Xd(q.NoA.X), Yd(q.NoA.Y), Xd(q.NoB.X), Yd(q.NoB.Y), CorCompressao(d.UsoBielaAB, 0.45), 2.2));
        sb.Append(Linha(Xd(q.NoC.X), Yd(q.NoC.Y), Xd(xE), Yd(q.NoB.Y), CorCompressao(d.UsoBielaCE, 0.45), 2.2));
        sb.Append(Linha(Xd(q.NoA.X), Yd(q.NoA.Y), Xd(d.XSuspFim + 0.3 * d.AlturaViga), Yd(q.NoA.Y), CorTirante(d.UsoTirante), 2.4));
        sb.Append(Linha(Xd(q.NoB.X), Yd(q.NoB.Y), Xd(q.NoC.X), Yd(q.NoC.Y), CorTirante(d.UsoSuspensao), 2.4));
    }

    private static string Linha(double x1, double y1, double x2, double y2, string cor, double w, string extra = "") =>
        $"<line x1=\"{F(x1)}\" y1=\"{F(y1)}\" x2=\"{F(x2)}\" y2=\"{F(y2)}\" stroke=\"{cor}\" stroke-width=\"{F(w)}\" stroke-linecap=\"round\"{extra}/>";

    /// <summary>Legenda da convenção (a mesma nas duas vigas).</summary>
    internal static string SvgLegenda(CampoTensoesModelo cm, string id)
    {
        double W = 1140;
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgcampoleg\" viewBox=\"0 0 {F(W)} {(cm.Protendida ? 58 : 40)}\" role=\"img\" aria-label=\"legenda\"><defs>" +
                                   $"<linearGradient id=\"{id}_g\" x1=\"0\" y1=\"0\" x2=\"1\" y2=\"0\">");
        for (int i = 0; i <= 8; i++) sb.Append($"<stop offset=\"{F(i / 8.0)}\" stop-color=\"{CorCompressao(0.9 * i / 8 - 1e-9)}\"/>");
        sb.Append($"</linearGradient><pattern id=\"{id}_p\" width=\"6\" height=\"6\" patternUnits=\"userSpaceOnUse\" patternTransform=\"rotate(45)\"><rect width=\"6\" height=\"6\" fill=\"#0b4f49\"/>" +
                  "<line x1=\"0\" y1=\"0\" x2=\"0\" y2=\"6\" stroke=\"#7fd1c7\" stroke-width=\"2\"/></pattern></defs>");
        sb.Append($"<rect x=\"0\" y=\"0\" width=\"{F(W)}\" height=\"{(cm.Protendida ? 58 : 40)}\" fill=\"#fff\"/>");
        double x = 4;
        string T(double xx, double y, string t, string cor = "#111") => $"<text x=\"{F(xx)}\" y=\"{F(y)}\" font-size=\"11\" fill=\"{cor}\">{H(t)}</text>";
        sb.Append(T(x, 14, "compressão (bielas, leques, banzo): σ/limite"));
        sb.Append($"<rect x=\"{F(x)}\" y=\"20\" width=\"150\" height=\"12\" fill=\"url(#{id}_g)\" stroke=\"#555\" stroke-width=\"0.5\"/>");
        sb.Append(T(x + 154, 30, "0 → 90 %"));
        x = 248;
        sb.Append($"<rect x=\"{F(x)}\" y=\"20\" width=\"22\" height=\"12\" fill=\"{Laranja}\"/>").Append(T(x + 26, 30, "≥ 90 % (atenção)"));
        x = 370;
        sb.Append($"<rect x=\"{F(x)}\" y=\"20\" width=\"22\" height=\"12\" fill=\"{Vermelho}\"/>").Append(T(x + 26, 30, "> 100 % (não atende)"));
        x = 520;
        sb.Append(T(x, 14, "tirante: espessura ∝ força (com aℓ), cor pelo uso"));
        sb.Append($"<polygon points=\"{F(x)},26 {F(x + 60)},20 {F(x + 60)},32\" fill=\"{Tirante}\" fill-opacity=\"0.85\"/>");
        sb.Append($"<line x1=\"{F(x + 66)}\" y1=\"20\" x2=\"{F(x + 100)}\" y2=\"20\" stroke=\"{Tirante}\" stroke-dasharray=\"4 3\"/>" +
                  $"<line x1=\"{F(x + 66)}\" y1=\"32\" x2=\"{F(x + 100)}\" y2=\"32\" stroke=\"{Tirante}\" stroke-dasharray=\"4 3\"/>").Append(T(x + 104, 30, "resistência (tracejado)"));
        x = 800;
        sb.Append(T(x, 14, "faixas: bielas σcw/fcd2 · estribos Asw,nec/Asw,adot"));
        sb.Append($"<rect x=\"{F(x)}\" y=\"20\" width=\"40\" height=\"12\" fill=\"{CorFaixaEstribo(0.5)}\"/>").Append(T(x + 44, 30, "estribos (verde-azulado)"));
        sb.Append($"<polygon points=\"{F(x + 190)},26 {F(x + 200)},20 {F(x + 200)},32\" fill=\"#2563eb\"/>").Append(T(x + 204, 30, "apoio"));
        if (cm.Protendida)
        {
            x = 4;
            sb.Append($"<rect x=\"{F(x)}\" y=\"42\" width=\"34\" height=\"10\" fill=\"url(#{id}_p)\"/>").Append(T(x + 40, 51, "parcela da protensão no tirante (0,9·P∞)"));
            x = 290;
            sb.Append($"<line x1=\"{F(x)}\" y1=\"47\" x2=\"{F(x + 34)}\" y2=\"47\" stroke=\"#1e3a8a\" stroke-width=\"1.6\" stroke-dasharray=\"6 3\"/>").Append(T(x + 40, 51, "linha de pressões (onde Pd > Md/z)"));
            x = 540;
            sb.Append($"<line x1=\"{F(x)}\" y1=\"47\" x2=\"{F(x + 34)}\" y2=\"47\" stroke=\"#3b82f6\" stroke-width=\"1.1\" stroke-dasharray=\"5 3\"/>").Append(T(x + 40, 51, "espalhamento da protensão (região D) e fretagem"));
            x = 860;
            sb.Append($"<line x1=\"{F(x)}\" y1=\"47\" x2=\"{F(x + 34)}\" y2=\"47\" stroke=\"#3f3f46\"/>").Append(T(x + 40, 51, "cordoalhas (tracejado: isoladas)"));
        }
        return sb.Append("</svg>").ToString();
    }

    // ------------------------------------------------------------------ dente

    /// <summary>O dente em escala real (sem ampliação): o recorte, o modelo de bielas e tirantes do cálculo e as forças.</summary>
    internal static string SvgDente(DenteCampo d, Func<double, string, string> forca)
    {
        var q = d.R;
        double hv = d.AlturaViga, y0 = hv - d.AlturaDente;
        double xMax = Math.Max(d.XSuspFim + 0.3 * hv, q.NoC.X + (q.NoB.Y - q.NoC.Y)) + 0.35 * hv;
        double s = Math.Min(560 / xMax, 300 / hv), m = 26;
        double W = xMax * s + 2 * m, Ht = hv * s + 2 * m + 24;
        // a ponta direita aparece espelhada como ela é (a ponta à direita)
        double X(double x) => d.Esquerda ? m + x * s : W - m - x * s;
        double Y(double y) => m + 10 + (hv - y) * s;          // y do fundo da viga
        double Yd(double y) => Y(y0 + y);                      // y do fundo do dente
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgcampodente\" viewBox=\"0 0 {F(W)} {F(Ht)}\" role=\"img\" aria-label=\"dente {(d.Esquerda ? "esquerdo" : "direito")}\">");
        sb.Append($"<rect x=\"0\" y=\"0\" width=\"{F(W)}\" height=\"{F(Ht)}\" fill=\"#fff\"/>");
        var cont = new[] { (0.0, y0), (d.CompDente, y0), (d.CompDente, 0.0), (xMax, 0.0), (xMax, hv), (0.0, hv) };
        sb.Append($"<polygon points=\"{string.Join(" ", cont.Select(p => $"{F(X(p.Item1))},{F(Y(p.Item2))}"))}\" fill=\"#f3f4f6\" stroke=\"#222\" stroke-width=\"1.1\"/>");
        sb.Append($"<line x1=\"{F(X(xMax))}\" y1=\"{F(Y(0))}\" x2=\"{F(X(xMax))}\" y2=\"{F(Y(hv))}\" stroke=\"#fff\" stroke-width=\"3\"/>" +
                  $"<line x1=\"{F(X(xMax))}\" y1=\"{F(Y(0))}\" x2=\"{F(X(xMax))}\" y2=\"{F(Y(hv))}\" stroke=\"#999\" stroke-width=\"1\" stroke-dasharray=\"4 3\"/>");
        // forças → espessura (2 a 9 px)
        double fMax = new[] { q.Biela, q.BielaCE, q.Tirante, q.Suspensao, q.Banzo, q.Inferior }.Max();
        double Wd(double f) => 2 + 7 * Math.Min(1, f / Math.Max(fMax, 1e-6));
        double xE = q.NoC.X + (q.NoB.Y - q.NoC.Y);
        // banzo comprimido do topo do dente (B → viga) e o tirante inferior (C → viga)
        sb.Append(Linha(X(q.NoB.X), Yd(q.NoB.Y), X(xMax), Yd(q.NoB.Y), CorCompressao(d.UsoNoB, 0.4), Wd(q.Banzo), " stroke-opacity=\"0.7\""));
        sb.Append(Linha(X(q.NoC.X), Yd(q.NoC.Y), X(xMax), Yd(q.NoC.Y), Tirante, Wd(q.Inferior), " stroke-opacity=\"0.7\""));
        // bielas AB e CE; tirante do dente e suspensão
        sb.Append(Linha(X(q.NoA.X), Yd(q.NoA.Y), X(q.NoB.X), Yd(q.NoB.Y), CorCompressao(d.UsoBielaAB, 0.45), Wd(q.Biela)));
        sb.Append(Linha(X(q.NoC.X), Yd(q.NoC.Y), X(xE), Yd(q.NoB.Y), CorCompressao(d.UsoBielaCE, 0.45), Wd(q.BielaCE)));
        sb.Append(Linha(X(q.NoA.X), Yd(q.NoA.Y), X(d.XSuspFim + 0.3 * hv), Yd(q.NoA.Y), CorTirante(d.UsoTirante), Wd(q.Tirante)));
        sb.Append(Linha(X(q.NoB.X), Yd(q.NoB.Y), X(q.NoC.X), Yd(q.NoC.Y), CorTirante(d.UsoSuspensao), Wd(q.Suspensao)));
        // apoio e nós
        double xa0 = q.NoA.X - d.CompApoio / 2, xa1 = q.NoA.X + d.CompApoio / 2;
        sb.Append($"<rect x=\"{F(Math.Min(X(xa0), X(xa1)))}\" y=\"{F(Yd(0))}\" width=\"{F(Math.Abs(X(xa1) - X(xa0)))}\" height=\"5\" fill=\"#2563eb\"/>");
        foreach (var (no, nome, u) in new[] { (q.NoA, "A", d.UsoNoA), (q.NoB, "B", d.UsoNoB), (q.NoC, "C", d.UsoBielaCE) })
        {
            sb.Append($"<circle cx=\"{F(X(no.X))}\" cy=\"{F(Yd(no.Y))}\" r=\"4\" fill=\"#fff\" stroke=\"{CorTexto(u, "#111")}\" stroke-width=\"1.6\"/>");
            sb.Append(Texto(X(no.X) + (d.Esquerda ? -9 : 9), Yd(no.Y) - 6, nome, 12, d.Esquerda ? "end" : "start", CorTexto(u, "#111"), true));
        }
        // rótulos das forças junto das barras
        string Ab(string t, double xx, double yy, double u, string normal) => Texto(xx, yy, t, 10.5, "middle", CorTexto(u, normal));
        double mAB = (q.NoA.X + q.NoB.X) / 2, yAB = (q.NoA.Y + q.NoB.Y) / 2;
        sb.Append(Ab($"AB {forca(q.Biela, "0")} · {Pct(d.UsoBielaAB)}", X(mAB) + (d.Esquerda ? -4 : 4) - (d.Esquerda ? 40 : -40), Yd(yAB), d.UsoBielaAB, "#1e3a8a"));
        sb.Append(Ab($"T {forca(q.Tirante, "0")} · {Pct(d.UsoTirante)}", X((q.NoA.X + q.NoB.X) / 2), Yd(q.NoA.Y) - 7, d.UsoTirante, Tirante));
        sb.Append(Ab($"S {forca(q.Suspensao, "0")} · {Pct(d.UsoSuspensao)}", X(q.NoB.X) + (d.Esquerda ? 50 : -50), Yd((q.NoB.Y + Math.Max(q.NoA.Y, q.NoC.Y)) / 2), d.UsoSuspensao, Tirante));
        sb.Append(Ab($"CE {forca(q.BielaCE, "0")} · {Pct(d.UsoBielaCE)}", X((q.NoC.X + xE) / 2) + (d.Esquerda ? 46 : -46), Yd((q.NoC.Y + q.NoB.Y) / 2) + 10, d.UsoBielaCE, "#1e3a8a"));
        sb.Append(Texto(m, Ht - 6, $"Dente {(d.Esquerda ? "esquerdo" : "direito")} — {d.Nome}{(d.Fase.Length > 0 ? $" (fase {d.Fase})" : "")} · escala real", 11, "start", "#374151"));
        return sb.Append("</svg>").ToString();
    }

    private static string LegendaDente(DenteCampo d, Func<double, string, string> forca)
    {
        var q = d.R;
        string Li(string t, double u) => $"<li><span class=\"{Css(u)}\">{H(Pct(u))}</span> {H(t)}</li>";
        var sb = new StringBuilder("<figcaption><ul class=\"camposlist\">");
        sb.Append(Li($"biela AB {forca(q.Biela, "0.0")}: σ = {N(q.Concreto[2].Tensao * 10, "0.00")} ≤ fcd2 = {N(q.Concreto[2].Limite * 10, "0.00")} MPa (K11)", d.UsoBielaAB));
        sb.Append(Li($"nó A (apoio, CCT): σ = {N(Math.Max(q.Concreto[0].Tensao, q.Concreto[1].Tensao) * 10, "0.00")} ≤ fcd3 = {N(q.Concreto[0].Limite * 10, "0.00")} MPa (K43)", d.UsoNoA));
        sb.Append(Li($"nó B (topo, CCT): banzo c = {N(q.C, "0.0")} cm, σ = {N(q.Concreto[3].Tensao * 10, "0.00")} MPa (K44)", d.UsoNoB));
        sb.Append(Li($"biela CE {forca(q.BielaCE, "0.0")} no nó C (CTT): σ = {N(q.Concreto[4].Tensao * 10, "0.00")} ≤ fcd2 (K45)", d.UsoBielaCE));
        sb.Append(Li($"tirante T = Fd·cot θ + Hd = {forca(q.Tirante, "0.0")} × As·fyd = {forca(d.TiranteR, "0.0")} (K46)", d.UsoTirante));
        sb.Append(Li($"suspensão S = Fd = {forca(q.Suspensao, "0.0")} × As·fywd = {forca(d.SuspensaoR, "0.0")} (K10)", d.UsoSuspensao));
        sb.Append($"<li class=\"sub\">θ = {N(q.Theta1 * 180 / Math.PI, "0.0")}°, z = {N(q.Z, "0.0")} cm, a = {N(q.A, "0.0")} cm; banzo {forca(q.Banzo, "0.0")}; inferior + grampo no nó C {forca(q.Inferior, "0.0")}.</li>");
        return sb.Append("</ul></figcaption>").ToString();
    }
}
