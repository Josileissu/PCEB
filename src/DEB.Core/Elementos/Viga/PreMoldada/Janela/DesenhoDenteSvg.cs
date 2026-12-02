using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DEB.Core.Documentacao;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Desenho do dente Gerber da janela de dentes e consolos (D67): a ponta ESQUERDA da viga em elevação, com a armadura do tipo do
/// catálogo nas MESMAS posições da folha (<see cref="TemplateVigaPreMoldada.PosicoesGerber"/>, <c>PosicoesSuspensao</c>,
/// <c>AlturaTirante</c>, <c>NiveisCostura</c>) — cada função com uma cor, para o engenheiro ver o que está editando.
/// </summary>
public static class DesenhoDenteSvg
{
    private static string F(double v) => (Math.Round(v, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
    private static string N(double x, string f = "0.#") => Fmt.Virgula(x, f);

    /// <summary>Classe CSS de cada armadura do dente (cores da página) e o nome dela na legenda.</summary>
    public const string ClsTirante = "dg-tir", ClsSuspensao = "dg-sus", ClsCostura = "dg-cos", ClsGerber = "dg-ger", ClsGrampo = "dg-gra";

    /// <summary>
    /// O dente <paramref name="t"/> na ponta de uma viga com os valores <paramref name="v"/> (altura, cobrimentos, capa, estribo da alma).
    /// Devolve o SVG (cm, y para cima invertido), a legenda (classe da cor + texto) e os avisos de geometria.
    /// </summary>
    public static (string Svg, List<(string Cls, string Texto)> Legenda, List<string> Avisos) Elevacao(TipoDente t, ValoresTemplate v)
    {
        var avisos = new List<string>();
        var leg = new List<(string, string)>();
        double h = Math.Max(1, v.Numero("H")), L = v.Numero("L"), capa = TemplateVigaPreMoldada.Capa(v);
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cob = v.Numero("CobPontas");
        double alt = Math.Max(1, t.Altura), comp = Math.Max(1, t.Comprimento);
        if (alt >= h - 1e-6) { avisos.Add($"O dente ({N(alt)} cm) é mais alto que a viga (h = {N(h)} cm): sem recorte."); alt = h; }
        if (L > 0 && comp > L / 2) avisos.Add($"O comprimento do dente ({N(comp)} cm) passa da metade da viga.");
        double rec = h - alt, topo = h + capa;
        double trecho = TemplateVigaPreMoldada.TrechoSuspensao(cob, TemplateVigaPreMoldada.AlturaUtil(v));
        var xsG = TemplateVigaPreMoldada.PosicoesGerber(t, cob, true, L);
        var xsS = TemplateVigaPreMoldada.PosicoesSuspensao(t, cob, true, L, trecho);
        var niv = TemplateVigaPreMoldada.NiveisCostura(t, cobT, cobF);
        bool tir = t.TiranteQtd > 0 && t.TiranteBitola > 0, gra = t.GrampoQtd > 0 && t.GrampoBitola > 0;
        // até onde o desenho vai: a barra mais comprida (sem passar do meio da viga) e uma folga
        double alcance = new[]
        {
            comp + trecho, xsS.Count > 0 ? xsS.Max() : 0, tir ? cob + t.TiranteComp : 0, niv.Count > 0 ? cob + t.CosturaPerna : 0,
            gra ? comp + cob + t.GrampoPerna : 0, comp + 1.2 * h,
        }.Max();
        double xmax = alcance + 12;
        bool cortado = L > 0 && xmax > L / 2;
        if (cortado) xmax = Math.Max(comp + 20, L / 2);
        double fs = Math.Max(2.6, Math.Max(xmax, topo) / 55);   // altura do texto das cotas, proporcional ao desenho

        var sb = new StringBuilder();
        double SY(double y) => topo - y;
        void Lin(double x1, double y1, double x2, double y2, string cls) =>
            sb.Append($"<line class=\"{cls}\" x1=\"{F(x1)}\" y1=\"{F(SY(y1))}\" x2=\"{F(Math.Min(x2, xmax))}\" y2=\"{F(SY(y2))}\"/>");
        void Txt(double x, double y, string s, string cls = "tc", string anc = "middle") =>
            sb.Append($"<text class=\"{cls}\" x=\"{F(x)}\" y=\"{F(SY(y))}\" font-size=\"{F(fs)}\" text-anchor=\"{anc}\">{DesenhoSvg.Esc(s)}</text>");

        // forma: o contorno aberto no corte (traço-ponto), a capa do 2º estágio tracejada
        sb.Append("<polyline class=\"cc\" points=\"")
          .Append(string.Join(" ", new[] { (xmax, h), (0.0, h), (0.0, rec), (comp, rec), (comp, 0.0), (xmax, 0.0) }.Select(p => $"{F(p.Item1)},{F(SY(p.Item2))}")))
          .Append("\"/>");
        Lin(xmax, -3, xmax, topo + 3, "ei");
        if (capa > 0) { Lin(0, topo, xmax, topo, "oc"); Lin(0, h, 0, topo, "oc"); }

        // armadura, nas posições da folha
        double yTopoEst = topo - cobT;
        foreach (double x in xsG) Lin(x, rec + cobF, x, yTopoEst, ClsGerber);
        foreach (double x in xsS.Where(x => x < xmax)) Lin(x, cobF, x, yTopoEst, ClsSuspensao);
        double yTir = rec + TemplateVigaPreMoldada.AlturaTirante(t, cobF);
        if (tir)
        {
            Lin(cob, yTir, cob + t.TiranteComp, yTir, ClsTirante);
            // barra transversal soldada na ponta
            sb.Append($"<circle class=\"{ClsTirante}\" cx=\"{F(cob)}\" cy=\"{F(SY(yTir))}\" r=\"{F(Math.Max(0.9, t.TiranteBitola / 10))}\"/>");
        }
        foreach (double y in niv) Lin(cob, rec + y, cob + t.CosturaPerna, rec + y, ClsCostura);
        if (gra)
        {
            double yg = cobF + v.Numero("EstBitola") / 10 + t.GrampoBitola / 20;
            Lin(comp + cob, yg, comp + cob + t.GrampoPerna, yg, ClsGrampo);
        }

        // cotas: altura do dente e recorte à esquerda; comprimento do dente e trecho da suspensão em cima
        double xc = -1.6 * fs;
        void CotaV(double ya, double yb, string s)
        {
            if (yb - ya < 0.5) return;
            Lin(xc, ya, xc, yb, "ct");
            foreach (double y in new[] { ya, yb }) Lin(xc - 0.25 * fs, y - 0.25 * fs, xc + 0.25 * fs, y + 0.25 * fs, "ct");
            double cx = xc - 0.4 * fs, cy = SY((ya + yb) / 2);
            sb.Append($"<text class=\"tc\" x=\"{F(cx)}\" y=\"{F(cy)}\" font-size=\"{F(fs)}\" text-anchor=\"middle\" transform=\"rotate(-90 {F(cx)} {F(cy)})\">{DesenhoSvg.Esc(s)}</text>");
        }
        double yc = topo + 1.2 * fs;
        void CotaH(double xa, double xb, string s)
        {
            if (xb - xa < 0.5 || xb > xmax) return;
            Lin(xa, yc, xb, yc, "ct");
            foreach (double x in new[] { xa, xb }) Lin(x - 0.25 * fs, yc - 0.25 * fs, x + 0.25 * fs, yc + 0.25 * fs, "ct");
            Txt((xa + xb) / 2, yc + 0.4 * fs, s);
        }
        CotaV(rec, h, N(alt));
        CotaV(0, rec, N(rec));
        CotaH(0, comp, N(comp));
        if (xsS.Count > 0 && trecho > 0) CotaH(comp, comp + trecho, N(trecho, "0"));
        if (rec > 3 * fs) Txt(comp / 2, rec / 2 - fs / 2, "recorte", "tx2");
        if (cortado) Txt(xmax - 0.5 * fs, -1.6 * fs, "meio da viga", "tx2", "end");

        string Barras(int q, double phi) => $"{q} ø{N(phi)}";
        if (tir) leg.Add((ClsTirante, $"Tirante {Barras(t.TiranteQtd, t.TiranteBitola)}, C = {N(t.TiranteComp)} cm, com barra soldada na ponta"));
        if (xsS.Count > 0)
            leg.Add((ClsSuspensao, $"Suspensão {Barras(t.SuspQtd, t.SuspBitola)}" + (trecho > 0 ? $" no trecho de {N(trecho, "0")} cm (cobrimento + d/4)" : $" c/{N(t.SuspEsp)}")));
        if (niv.Count > 0) leg.Add((ClsCostura, $"Costura {Barras(t.CosturaQtd, t.CosturaBitola)} (U), perna {N(t.CosturaPerna)} cm, em 2/3·d acima do tirante"));
        if (xsG.Count > 0) leg.Add((ClsGerber, $"Estribos do dente {Barras(t.EstGerberQtd, t.EstGerberBitola)}"));
        if (gra) leg.Add((ClsGrampo, $"Grampo {Barras(t.GrampoQtd, t.GrampoBitola)} (U), perna {N(t.GrampoPerna)} cm, no fundo da viga"));
        if (t.EstGerberQtd > 0 && xsG.Count == 0) avisos.Add("Os estribos do dente não cabem no comprimento dele com o cobrimento das pontas.");
        if (cortado) avisos.Add("Desenho cortado no meio da viga: há barra do dente mais comprida que meia viga.");

        double x0 = xc - 1.6 * fs, y0 = -(2.0 * fs + 1.2 * fs), wd = xmax - x0 + 2, ht = topo + 3 - y0 + (cortado ? 1.5 * fs : 0);
        string svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgdente fx\" viewBox=\"{F(x0)} {F(y0)} {F(wd)} {F(ht)}\" " +
                     $"preserveAspectRatio=\"xMidYMid meet\">{sb}</svg>";
        return (svg, leg, avisos);
    }
}
