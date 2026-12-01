using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Modelo;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Seção do 2º estágio (capa concretada na obra) com a mesa colaborante (D63, item 11; NBR 6118, 14.6.2.2): a capa de altura
/// <see cref="Altura"/> fica sobre o topo da peça e avança para cada lado que recebe laje — as abas de laje (seção T com abas dos dois
/// lados, L com uma) e o lado da laje do ressalto (a face dele que dá para a laje) —, de b1 = mín(0,10·a; 0,5·b2) a partir da face da
/// alma, com a = distância entre os pontos de momento nulo (opção da viga: ℓ, 0,75ℓ, 0,60ℓ ou 2ℓ, ℓ = vão de cálculo) e b2 = distância
/// livre até a viga vizinha de cada lado (0 = sem esse limite). Sem laje lateral, a capa fica só sobre a peça (retangular, como antes).
/// Seção poligonal (I, terça, vértices): a capa assenta no topo do polígono e os lados com laje são os da mesa superior saliente, com b1
/// medido da face da alma (bw = largura da alma) e nunca menor que o balanço da mesa (<see cref="TemplateVigaPreMoldada.CapaPoligono"/>);
/// a calha U não leva capa. Coordenadas da seção: a alma de <see cref="XBase"/> a XBase + <see cref="Bw"/> (no template, de 0 a bw);
/// esquerda = lado esquerdo das seções (o de cima da planta), como a aba e o ressalto.
/// </summary>
public sealed class CapaViga
{
    /// <summary>Altura da capa (hf, cm); 0 = viga sem 2º estágio.</summary>
    public double Altura { get; set; }
    /// <summary>
    /// Largura da alma bw (cm), de onde se medem os balanços b1 (NBR 6118, 14.6.2.2): a alma do template; na poligonal com mesa superior
    /// saliente (I, terça), a alma a meia altura; na poligonal sem mesa (retangular, trapezoidal, T invertido), o topo do polígono.
    /// </summary>
    public double Bw { get; set; }
    /// <summary>x (seção) da face esquerda da alma: 0 no template; na poligonal, a partir da esquerda da caixa.</summary>
    public double XBase { get; set; }
    /// <summary>Seção poligonal: quanto a mesa superior sai além da face da alma à esquerda/direita (cm) — a capa nunca fica menor que ela.</summary>
    public double MesaE { get; set; }
    public double MesaD { get; set; }
    /// <summary>b1 pela norma, mín(0,10·a; 0,5·b2), antes de comparar com a mesa superior (cm; 0 no lado sem laje).</summary>
    public double B1NormaE { get; set; }
    public double B1NormaD { get; set; }
    /// <summary>Largura da caixa da seção (cm): o que a capa passa dela de cada lado é <see cref="ForaE"/> e <see cref="ForaD"/>.</summary>
    public double LarguraSecao { get; set; }
    /// <summary>Seção poligonal: a base da capa é o topo do polígono (e não a alma do template).</summary>
    public bool Poligonal { get; set; }
    /// <summary>Lados que recebem laje (a capa avança sobre eles).</summary>
    public bool LajeEsq { get; set; }
    public bool LajeDir { get; set; }
    /// <summary>Balanço colaborante de cada lado, a partir da face da alma (cm).</summary>
    public double B1E { get; set; }
    public double B1D { get; set; }
    /// <summary>Distância entre os pontos de momento nulo usada (cm), o vão de cálculo ℓ (cm), o fator a/ℓ e a opção escolhida.</summary>
    public double A { get; set; }
    public double Vao { get; set; }
    public double FatorA { get; set; } = 1;
    public string OpcaoA { get; set; } = TemplateVigaPreMoldada.CapaAVao;
    /// <summary>Distância livre até a viga vizinha de cada lado (cm; 0 = sem limite).</summary>
    public double B2E { get; set; }
    public double B2D { get; set; }
    /// <summary>Largura do ressalto rente à face esquerda/direita (cm): a capa encosta nele, não passa por cima.</summary>
    public double RessE { get; set; }
    public double RessD { get; set; }

    public bool Existe => Altura > 0;
    /// <summary>A capa avança para fora da alma (seção T ou L no 2º estágio).</summary>
    public bool TemMesa => Existe && B1E + B1D > 1e-6;
    /// <summary>Largura colaborante bf = bw + b1,esq + b1,dir (cm); 0 sem capa.</summary>
    public double Bf => Existe ? Bw + B1E + B1D : 0;
    /// <summary>"T", "L", "retangular" ou "" (sem capa).</summary>
    public string Forma => !Existe ? "" : B1E > 1e-6 && B1D > 1e-6 ? "T" : TemMesa ? "L" : "retangular";
    /// <summary>x (seção) das faces esquerda e direita da capa.</summary>
    public double XIni => Existe ? XBase + RessE - B1E : XBase;
    public double XFim => Existe ? XBase + Bw - RessD + B1D : XBase + Bw;
    /// <summary>Quanto a capa sai para fora da caixa da seção à esquerda/direita (cm).</summary>
    public double ForaE => Existe ? Math.Max(0, -XIni) : 0;
    public double ForaD => Existe ? Math.Max(0, XFim - LarguraSecao) : 0;

    /// <summary>b1 pela norma: mín(0,10·a; 0,5·b2), b2 = 0 sem esse limite.</summary>
    public static double B1(double a, double b2) => Math.Max(0, b2 > 0 ? Math.Min(0.10 * a, 0.5 * b2) : 0.10 * a);

    /// <summary>
    /// Contorno da capa na seção (aberto: o fundo da capa sobre o topo da peça não é desenhado; o fundo dos balanços, sim), com a esquerda
    /// da caixa da seção em <paramref name="x0"/>, o topo da peça em <paramref name="yTopo"/> e a seção ampliada <paramref name="f"/> vezes.
    /// </summary>
    public List<(double X, double Y)> Contorno(double x0, double yTopo, double f = 1)
    {
        var p = new List<(double X, double Y)>();
        double xa = x0 + f * XIni, xb = x0 + f * XFim, yc = yTopo + f * Altura;
        // o fundo do balanço vai da borda do topo da peça (a face da alma; na poligonal, a ponta da mesa superior) até a face da capa
        if (B1E > MesaE + 1e-6) p.Add((x0 + f * (XBase - MesaE), yTopo));
        p.AddRange(new[] { (xa, yTopo), (xa, yc), (xb, yc), (xb, yTopo) });
        if (B1D > MesaD + 1e-6) p.Add((x0 + f * (XBase + Bw + MesaD), yTopo));
        return p;
    }

    /// <summary>A conta de bf para a memória de cálculo e o relatório.</summary>
    public string Memoria()
    {
        string N(double x, string f = "0.#") => Fmt.Virgula(x, f);
        if (!Existe) return "";
        string lados = LajeEsq && LajeDir ? "laje dos dois lados" : LajeEsq || LajeDir ? $"laje só do lado {(LajeEsq ? "esquerdo" : "direito")}" : "sem laje lateral";
        if (!TemMesa)
            return $"Capa do 2º estágio (NBR 6118, 14.6.2.2): {lados} ({(Poligonal ? "sem mesa superior saliente" : "sem aba de laje nem ressalto")}) → a capa fica sobre a peça, " +
                   $"bf = {(Poligonal ? "bt (topo da peça)" : "bw")} = {N(Bw)} cm (seção retangular).";
        string fa = Math.Abs(FatorA - 1) < 1e-9 ? "ℓ" : $"{N(FatorA, "0.0#")}·ℓ";
        string aTxt = $"a = {fa} = {(Math.Abs(FatorA - 1) < 1e-9 ? "" : $"{N(FatorA, "0.0#")} × {N(Vao, "0")} = ")}{N(A, "0")} cm (\"{OpcaoA}\"; ℓ = vão de cálculo)";
        string Lado(string nome, double b1, double b1n, double b2, double mesa)
        {
            string t = $"{nome}: b1 ≤ 0,10·a = {N(0.10 * A)} cm" + (b2 > 0 ? $" e ≤ 0,5·b2 = 0,5·{N(b2)} = {N(0.5 * b2)} cm" : " (b2 = 0: sem o limite 0,5·b2)");
            // a capa não fica menor que a mesa superior da peça: b1 da norma menor que o balanço da mesa → vale a mesa
            return b1 > b1n + 1e-6 ? t + $" → {N(b1n)} cm, menor que o balanço da mesa superior ({N(mesa)} cm): vale a mesa, b1 = {N(b1)} cm"
                                   : t + $" → b1 = {N(b1)} cm";
        }
        var partes = new List<string>();
        if (B1E > 1e-6) partes.Add(Lado("esquerda", B1E, B1NormaE, B2E, MesaE));
        if (B1D > 1e-6) partes.Add(Lado("direita", B1D, B1NormaD, B2D, MesaD));
        string soma = Forma == "T" ? $"bf = bw + b1,esq + b1,dir = {N(Bw)} + {N(B1E)} + {N(B1D)} = {N(Bf)} cm (seção T)"
                                   : $"bf = bw + b1 = {N(Bw)} + {N(B1E + B1D)} = {N(Bf)} cm (seção L, capa só para o lado {(B1E > 0 ? "esquerdo" : "direito")})";
        string alma = Poligonal ? $"b1 a partir da face da alma, bw = {N(Bw)} cm (largura da alma; mesa superior com {N(Bw + MesaE + MesaD)} cm); " : "";
        return $"Mesa colaborante da capa (NBR 6118, 14.6.2.2): {lados}; {aTxt}; " + alma +
               string.Join("; ", partes) + $"; {soma}; hf = {N(Altura)} cm.";
    }
}

public sealed partial class TemplateVigaPreMoldada
{
    /// <summary>
    /// A capa do 2º estágio com a mesa colaborante (D63, item 11). Lados com laje: as abas de laje (o consolo curto, apoio de outra viga,
    /// não conta) e o lado da laje do ressalto (oposto à face em que ele está rente). <paramref name="vao"/> = vão de cálculo ℓ (null = pelos
    /// apoios automáticos, o mesmo do cálculo sem apoios digitados); a = ℓ × o fator da opção da viga.
    /// </summary>
    public static CapaViga LerCapa(ValoresTemplate v, double b, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba, RessaltoViga ress, double? vao = null)
    {
        var c = new CapaViga { Altura = Capa(v), Bw = b, LarguraSecao = b };
        if (!c.Existe) return c;
        bool abaLaje = aba != null && aba.Existe && !aba.Consolo;
        bool comRess = ress != null && ress.Existe;
        c.LajeEsq = (abaLaje && aba.Esquerda) || (comRess && !ress.Esquerda);
        c.LajeDir = (abaLaje && aba.Direita) || (comRess && ress.Esquerda);
        Balancos(c, v, vao ?? VaoAutomatico(L, e, d));
        if (comRess) { if (ress.Esquerda) c.RessE = ress.Largura; else c.RessD = ress.Largura; }
        return c;
    }

    /// <summary>
    /// A capa da seção poligonal (D63, ajustes do engenheiro de 01/12/2026): assenta no topo do polígono e avança para o lado em que a mesa
    /// superior sai além da alma (o topo passa da largura a meia altura): a I e a terça (mesa larga dos dois lados) = T; polígono com a mesa de
    /// um lado = L; retangular, trapezoidal, T invertido e L com a aba embaixo = retangular, sobre o topo. b1 = mín(0,10·a; 0,5·b2) medido da
    /// face da alma (bw = largura da alma a meia altura, NBR 6118, 14.6.2.2), e nunca menor que o balanço da mesa superior (a capa cobre a
    /// mesa toda). A calha U não leva capa do 2º estágio (sem capa: <see cref="Capa"/> = 0 e aviso).
    /// </summary>
    public static CapaViga CapaPoligono(ValoresTemplate v, SecaoViga s, double L, ExtremidadeViga e, ExtremidadeViga d, double? vao = null)
    {
        var c = new CapaViga { Altura = s.Familia == FamiliaSecaoViga.U ? 0 : Capa(v), Poligonal = true, LarguraSecao = s.B, Bw = s.B };
        if (!c.Existe) return c;
        var pts = s.Contorno.Contorno;
        double yt0 = s.YMin, yt1 = s.YMax;
        var topo = pts.Where(q => q.Z >= s.H - 1e-6).Select(q => q.Y).ToList();
        if (topo.Count >= 2) { yt0 = topo.Min(); yt1 = topo.Max(); }
        double ya0 = yt0, ya1 = yt1;   // faces da alma (sem mesa saliente: as bordas do topo)
        var meio = s.Contorno.CortesHorizontais(s.H / 2);
        bool podeMesa = s.Familia != FamiliaSecaoViga.Retangular && s.Familia != FamiliaSecaoViga.Trapezoidal && s.Familia != FamiliaSecaoViga.TInvertido;
        if (podeMesa && meio.Count >= 2)
        {
            c.LajeEsq = yt0 < meio.Min() - 1;
            c.LajeDir = yt1 > meio.Max() + 1;
            if (c.LajeEsq) { ya0 = meio.Min(); c.MesaE = ya0 - yt0; }
            if (c.LajeDir) { ya1 = meio.Max(); c.MesaD = yt1 - ya1; }
        }
        c.XBase = ya0 - s.YMin;
        c.Bw = ya1 - ya0;
        Balancos(c, v, vao ?? VaoAutomatico(L, e, d));
        return c;
    }

    /// <summary>
    /// A capa da viga: a da seção poligonal (<paramref name="secao"/> ou a do template) ou a do template (alma, aba, ressalto).
    /// </summary>
    public static CapaViga CapaDaViga(ValoresTemplate v, double b, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba, RessaltoViga ress,
        double? vao = null, SecaoViga secao = null)
    {
        secao ??= SecaoPoligonalEm(v);
        return secao != null ? CapaPoligono(v, secao, L, e, d, vao) : LerCapa(v, b, L, e, d, aba, ress, vao);
    }

    /// <summary>Vão de cálculo pelos apoios automáticos (os furos de pino; sem furo, o meio do dente; ponta reta, 10 cm).</summary>
    private static double VaoAutomatico(double L, ExtremidadeViga e, ExtremidadeViga d) =>
        Math.Max(0, L - Calculo.CalculoViga.ApoioAutomatico(e) - Calculo.CalculoViga.ApoioAutomatico(d));

    /// <summary>a = fator da opção × ℓ, b2 de cada lado e os balanços b1 dos lados com laje.</summary>
    private static void Balancos(CapaViga c, ValoresTemplate v, double vao)
    {
        c.Vao = vao;
        c.FatorA = FatorCapaA(v);
        c.OpcaoA = OpcaoCapaA(v);
        c.A = c.FatorA * vao;
        c.B2E = Math.Max(0, v.Numero("SegEstagioB2E"));
        c.B2D = Math.Max(0, v.Numero("SegEstagioB2D"));
        c.B1NormaE = c.LajeEsq ? CapaViga.B1(c.A, c.B2E) : 0;
        c.B1NormaD = c.LajeDir ? CapaViga.B1(c.A, c.B2D) : 0;
        // a capa cobre a mesa superior da poligonal toda: b1 menor que o balanço da mesa → vale a mesa (anotado na memória)
        c.B1E = Math.Max(c.B1NormaE, c.MesaE);
        c.B1D = Math.Max(c.B1NormaD, c.MesaD);
    }

    /// <summary>
    /// Topo (face externa, acima do fundo da viga, cm) dos estribos da alma (D63, item 12): com 2º estágio, até o topo da capa menos o
    /// cobrimento — fechado ou aberto (a saliência do aberto passa a ser a capa); sem capa, o fechado até h − cobrimento e o aberto com
    /// a saliência acima do topo.
    /// </summary>
    public static double TopoEstribo(ValoresTemplate v, double h)
    {
        double capa = Capa(v), cobT = v.Numero("CobTopo");
        if (capa > 0) return h + capa - cobT;
        return v["EstTipo"] == EstAberto ? h + Math.Max(0, v.Numero("EstSaliencia")) : h - cobT;
    }

    /// <summary>
    /// Topo (face externa, acima do fundo da viga, cm) da armadura transversal fechada que não é estribo da alma — estribos do dente
    /// Gerber, suspensão do dente, estribos curtos sobre as aberturas (D63, item 12): com 2º estágio, o topo da capa menos o cobrimento.
    /// </summary>
    public static double TopoTransversal(ValoresTemplate v, double h) => h + Capa(v) - v.Numero("CobTopo");

    /// <summary>Espaço acima do topo da alma na seção (o ressalto e a capa em T/L, com a linha de cotas em cima deles).</summary>
    private static double FolgaTopoSecao(Ctx c, RessaltoViga rs, CapaViga cp)
    {
        double r = rs != null && rs.Existe ? rs.Altura + 3 * c.hC : 0;
        if (cp != null && cp.TemMesa) r = Math.Max(r, cp.Altura + 3 * c.hC);
        return r;
    }

    /// <summary>Espaço acima do topo da seção poligonal ampliada <paramref name="f"/> vezes: a capa (e, em T/L, a linha de cotas dela).</summary>
    private static double FolgaTopoPoligono(Ctx c, CapaViga cp, double f) =>
        cp == null || !cp.Existe ? 0 : f * cp.Altura + (cp.TemMesa ? 3 * c.hC : 0);

    /// <summary>A capa na seção (tracejado, como antes) com a esquerda da caixa em sx0, o topo da peça em sy1 e a ampliação f.</summary>
    private static void CapaNaSecao(Ctx c, CapaViga cp, double sx0, double sy1, double f = 1)
    {
        if (cp == null || !cp.Existe) return;
        c.R.Contornos.Add(new ContornoTemplate { Vertices = cp.Contorno(sx0, sy1, f), Layer = "ARM-FURO-OCULTO" });
    }

    /// <summary>
    /// Cotas da capa na seção de forma: a altura do lado esquerdo dela e, na seção T/L, os balanços colaborantes numa linha acima (a do
    /// ressalto, se houver, que fica na mesma linha) e a largura bf numa segunda linha. <paramref name="f"/> = ampliação da seção (poligonal:
    /// os textos levam a medida real).
    /// </summary>
    private static void CotasCapaNaSecao(Ctx c, CapaViga cp, RessaltoViga rs, double sx0, double sy1, double f = 1)
    {
        if (cp == null || !cp.Existe) return;
        string Real(double x) => Math.Abs(f - 1) < 1e-9 ? "" : Num(x, "0.#");
        double hc = c.hC, esc = c.escC, xa = sx0 + f * cp.XIni, xb = sx0 + f * cp.XFim, yc = sy1 + f * cp.Altura;
        c.Cota(xa, sy1, xa, yc, xa - 3 * hc, sy1 + f * cp.Altura / 2, Math.PI / 2, esc, Real(cp.Altura));
        if (!cp.TemMesa) return;
        double yl = Math.Max(yc, rs != null && rs.Existe ? sy1 + rs.Altura : yc) + 3 * hc;
        // cadeia: balanço | capa sobre a alma | balanço (com o ressalto, a cota dele fica na mesma linha, antes da capa)
        double xa0 = sx0 + f * cp.XBase, xa1 = sx0 + f * (cp.XBase + cp.Bw);
        var xs = new List<double> { xa, xb };
        if (cp.B1E > 1e-6) xs.Add(xa0);
        if (cp.B1D > 1e-6) xs.Add(xa1);
        xs = xs.Distinct().OrderBy(x => x).ToList();
        for (int i = 0; i + 1 < xs.Count; i++) c.Cota(xs[i], yc, xs[i + 1], yc, (xs[i] + xs[i + 1]) / 2, yl, 0, esc, Real((xs[i + 1] - xs[i]) / f));
        // bf: a largura colaborante inteira (com o ressalto, a capa começa nele, mas bf conta a alma toda)
        double xbf0 = cp.B1E > 1e-6 ? xa : xa0, xbf1 = cp.B1D > 1e-6 ? xb : xa1;
        c.Cota(xbf0, yc, xbf1, yc, (xbf0 + xbf1) / 2, yl + 2.5 * hc, 0, esc, "bf = " + Num(cp.Bf, "0.#"));
    }
}
