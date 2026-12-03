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
    /// <summary>
    /// Altura total do 2º estágio sobre o topo da peça (cm): h,laje + e,laje (D70; sem laje, a capa); 0 = viga sem 2º estágio. A espessura
    /// da mesa (hf) é <see cref="Espessura"/>.
    /// </summary>
    public double Altura { get; set; }
    /// <summary>h,laje (D70): altura da nervura do 2º estágio entre as pontas das lajes (cm); 0 = a capa assenta direto na peça.</summary>
    public double HLaje { get; set; }
    /// <summary>b,2ºestágio digitado (D70, cm; 0 = a largura do topo da peça). Só vale com <see cref="HLaje"/> &gt; 0.</summary>
    public double BNervuraDigitada { get; set; }
    /// <summary>Mesas digitadas (D70): b1 à esquerda e b2 à direita da nervura (cm); null = automático pela norma.</summary>
    public double? MesaDigE { get; set; }
    public double? MesaDigD { get; set; }
    /// <summary>Avisos da seção do 2º estágio (mesa digitada acima do limite da norma, nervura fora do topo…): "conferir", sem bloquear.</summary>
    public List<string> Avisos { get; } = new List<string>();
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
    /// <summary>Balanço colaborante de cada lado, a partir da face da alma (com nervura, da face da nervura; cm).</summary>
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
    /// <summary>Seção do 2º estágio com a nervura sob a mesa (D70: h,laje &gt; 0).</summary>
    public bool ComNervura => Existe && HLaje > 1e-9;
    /// <summary>e,laje (D70): espessura da capa acima da laje = hf da mesa colaborante (cm); sem laje, a altura da capa.</summary>
    public double Espessura => Existe ? Altura - HLaje : 0;
    /// <summary>A capa avança para fora da alma (seção T ou L no 2º estágio).</summary>
    public bool TemMesa => Existe && B1E + B1D > 1e-6;
    /// <summary>x (seção) das bordas do topo da peça em que o 2º estágio assenta: a alma (sem o ressalto) ou o topo do polígono.</summary>
    public double BaseIni => Poligonal ? XBase - MesaE : XBase + RessE;
    public double BaseFim => Poligonal ? XBase + Bw + MesaD : XBase + Bw - RessD;
    /// <summary>
    /// x (seção) das faces da nervura (D70): b,2ºestágio digitado centrado no topo da peça, ou o topo inteiro; sem nervura, as faces da alma
    /// (de onde se medem os balanços, como antes).
    /// </summary>
    public double XNervIni => !ComNervura ? XBase : BNervuraDigitada > 1e-9 ? (BaseIni + BaseFim - BNervuraDigitada) / 2 : BaseIni;
    public double XNervFim => !ComNervura ? XBase + Bw : BNervuraDigitada > 1e-9 ? (BaseIni + BaseFim + BNervuraDigitada) / 2 : BaseFim;
    /// <summary>b,2ºestágio (D70): largura da nervura (cm); sem nervura, bw (a base dos balanços).</summary>
    public double BNervura => ComNervura ? XNervFim - XNervIni : Bw;
    /// <summary>Largura de contato do 2º estágio com o topo da peça (cm): a nervura sobre o topo; sem nervura, o topo (sem o ressalto).</summary>
    public double LarguraContato => !Existe ? 0 : !ComNervura ? BaseFim - BaseIni : Math.Max(0, Math.Min(XNervFim, BaseFim) - Math.Max(XNervIni, BaseIni));
    /// <summary>Largura colaborante bf = bw (com nervura, b,2ºestágio) + b1,esq + b1,dir (cm); 0 sem capa.</summary>
    public double Bf => Existe ? BNervura + B1E + B1D : 0;
    /// <summary>"T", "L", "retangular" ou "" (sem capa).</summary>
    public string Forma => !Existe ? "" : B1E > 1e-6 && B1D > 1e-6 ? "T" : TemMesa ? "L" : "retangular";
    /// <summary>x (seção) das faces esquerda e direita da capa.</summary>
    public double XIni => !Existe ? XBase : ComNervura ? XNervIni - B1E : XBase + RessE - B1E;
    public double XFim => !Existe ? XBase + Bw : ComNervura ? XNervFim + B1D : XBase + Bw - RessD + B1D;
    /// <summary>Quanto a capa sai para fora da caixa da seção à esquerda/direita (cm).</summary>
    public double ForaE => Existe ? Math.Max(0, -Math.Min(XIni, XNervIni)) : 0;
    public double ForaD => Existe ? Math.Max(0, Math.Max(XFim, XNervFim) - LarguraSecao) : 0;
    /// <summary>
    /// Camadas do 2º estágio de baixo para cima (altura, largura; cm): sem nervura, a mesa bf × e,laje; com nervura, b,2ºestágio × h,laje e
    /// a mesa bf × e,laje (a laje pré-moldada ao lado da nervura não entra). <paramref name="larguraMesa"/> substitui bf (o concreto armado do
    /// template usa a largura do topo + balanços, a mesma conta).
    /// </summary>
    public List<(double Altura, double Largura)> Camadas(double? larguraMesa = null)
    {
        var l = new List<(double, double)>();
        if (!Existe) return l;
        if (ComNervura) l.Add((HLaje, BNervura));
        l.Add((Espessura, larguraMesa ?? Bf));
        return l;
    }

    /// <summary>b1 pela norma: mín(0,10·a; 0,5·b2), b2 = 0 sem esse limite.</summary>
    public static double B1(double a, double b2) => Math.Max(0, b2 > 0 ? Math.Min(0.10 * a, 0.5 * b2) : 0.10 * a);

    /// <summary>
    /// Contorno da capa na seção (aberto: o fundo da capa sobre o topo da peça não é desenhado; o fundo dos balanços, sim), com a esquerda
    /// da caixa da seção em <paramref name="x0"/>, o topo da peça em <paramref name="yTopo"/> e a seção ampliada <paramref name="f"/> vezes.
    /// Com nervura (D70): a nervura sobe das bordas dela no topo da peça até a laje e a mesa fica por cima (seção T do croqui).
    /// </summary>
    public List<(double X, double Y)> Contorno(double x0, double yTopo, double f = 1)
    {
        var p = new List<(double X, double Y)>();
        double xa = x0 + f * XIni, xb = x0 + f * XFim, yc = yTopo + f * Altura;
        if (ComNervura)
        {
            double n0 = x0 + f * XNervIni, n1 = x0 + f * XNervFim, b0 = x0 + f * BaseIni, b1 = x0 + f * BaseFim, yl = yTopo + f * HLaje;
            if (n0 < b0 - 1e-6) p.Add((b0, yTopo));   // a nervura passa do topo da peça: o fundo do trecho de fora aparece
            p.AddRange(new[] { (n0, yTopo), (n0, yl) });
            if (xa < n0 - 1e-6) p.Add((xa, yl));
            p.AddRange(new[] { (xa, yc), (xb, yc) });
            if (xb > n1 + 1e-6) p.Add((xb, yl));
            p.AddRange(new[] { (n1, yl), (n1, yTopo) });
            if (n1 > b1 + 1e-6) p.Add((b1, yTopo));
            return p;
        }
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
        bool dig = MesaDigE.HasValue || MesaDigD.HasValue;
        // D70: a seção do croqui (nervura + mesa) antes da conta de bf
        string nerv = ComNervura
            ? $"Seção do 2º estágio (D70): nervura b,2ºestágio = {N(BNervura)} cm{(BNervuraDigitada > 1e-9 ? "" : " (o topo da peça)")} × h,laje = {N(HLaje)} cm " +
              $"sobre o topo da peça, entre as pontas das lajes, e a capa (mesa) com e,laje = {N(Espessura)} cm acima da laje; altura do 2º estágio " +
              $"h,laje + e,laje = {N(Altura)} cm. "
            : "";
        string lados = ComNervura ? "nervura entre as lajes (laje dos dois lados)"
                     : LajeEsq && LajeDir ? "laje dos dois lados" : LajeEsq || LajeDir ? $"laje só do lado {(LajeEsq ? "esquerdo" : "direito")}" : "sem laje lateral";
        string bwNome = ComNervura ? "b,2ºestágio" : "bw";
        if (!TemMesa)
        {
            if (ComNervura || dig)
                return nerv + $"Mesa colaborante da capa: {lados}; " + (dig ? "mesa digitada nula dos dois lados" : "sem mesa") +
                       $" → bf = {bwNome} = {N(BNervura)} cm (seção retangular); hf = {N(Espessura)} cm.";
            return $"Capa do 2º estágio (NBR 6118, 14.6.2.2): {lados} ({(Poligonal ? "sem mesa superior saliente" : "sem aba de laje nem ressalto")}) → a capa fica sobre a peça, " +
                   $"bf = {(Poligonal ? "bt (topo da peça)" : "bw")} = {N(Bw)} cm (seção retangular).";
        }
        string fa = Math.Abs(FatorA - 1) < 1e-9 ? "ℓ" : $"{N(FatorA, "0.0#")}·ℓ";
        string aTxt = $"a = {fa} = {(Math.Abs(FatorA - 1) < 1e-9 ? "" : $"{N(FatorA, "0.0#")} × {N(Vao, "0")} = ")}{N(A, "0")} cm (\"{OpcaoA}\"; ℓ = vão de cálculo)";
        string Lado(string nome, double b1, double b1n, double b2, double mesa, double? digitada)
        {
            string lim = $"0,10·a = {N(0.10 * A)} cm" + (b2 > 0 ? $" e 0,5·b2 = 0,5·{N(b2)} = {N(0.5 * b2)} cm" : " (b2 = 0: sem o limite 0,5·b2)");
            // D70: mesa digitada pelo engenheiro — vale a digitada; acima do limite da norma, conferir
            if (digitada.HasValue)
                return $"{nome}: mesa digitada ({(nome == "esquerda" ? "b1" : "b2")} do croqui) = {N(digitada.Value)} cm" +
                       (b1 > digitada.Value + 1e-6 ? $", menor que o balanço da mesa superior ({N(mesa)} cm): vale a mesa, b1 = {N(b1)} cm" : "") +
                       (digitada.Value > b1n + 1e-6 ? $" — passa do limite da norma (b1 ≤ {lim} → {N(b1n)} cm): conferir" : $" (limite da norma: {lim} → {N(b1n)} cm)");
            string t = $"{nome}: b1 ≤ 0,10·a = {N(0.10 * A)} cm" + (b2 > 0 ? $" e ≤ 0,5·b2 = 0,5·{N(b2)} = {N(0.5 * b2)} cm" : " (b2 = 0: sem o limite 0,5·b2)");
            // a capa não fica menor que a mesa superior da peça: b1 da norma menor que o balanço da mesa → vale a mesa
            return b1 > b1n + 1e-6 ? t + $" → {N(b1n)} cm, menor que o balanço da mesa superior ({N(mesa)} cm): vale a mesa, b1 = {N(b1)} cm"
                                   : t + $" → b1 = {N(b1)} cm";
        }
        var partes = new List<string>();
        if (B1E > 1e-6) partes.Add(Lado("esquerda", B1E, B1NormaE, B2E, MesaE, MesaDigE));
        if (B1D > 1e-6) partes.Add(Lado("direita", B1D, B1NormaD, B2D, MesaD, MesaDigD));
        string soma = Forma == "T" ? $"bf = {bwNome} + b1,esq + b1,dir = {N(BNervura)} + {N(B1E)} + {N(B1D)} = {N(Bf)} cm (seção T)"
                                   : $"bf = {bwNome} + b1 = {N(BNervura)} + {N(B1E + B1D)} = {N(Bf)} cm (seção L, capa só para o lado {(B1E > 0 ? "esquerdo" : "direito")})";
        string alma = Poligonal && !ComNervura ? $"b1 a partir da face da alma, bw = {N(Bw)} cm (largura da alma; mesa superior com {N(Bw + MesaE + MesaD)} cm); "
                    : ComNervura ? "b1 a partir das faces da nervura; " : "";
        return nerv + $"Mesa colaborante da capa (NBR 6118, 14.6.2.2): {lados}; {aTxt}; " + alma +
               string.Join("; ", partes) + $"; {soma}; hf = {N(Espessura)} cm.";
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
        Nervura(c, v);
        bool abaLaje = aba != null && aba.Existe && !aba.Consolo;
        bool comRess = ress != null && ress.Existe;
        // com a nervura entre as pontas das lajes (D70), há laje dos dois lados
        c.LajeEsq = c.ComNervura || (abaLaje && aba.Esquerda) || (comRess && !ress.Esquerda);
        c.LajeDir = c.ComNervura || (abaLaje && aba.Direita) || (comRess && ress.Esquerda);
        Balancos(c, v, vao ?? VaoAutomatico(L, e, d));
        if (comRess) { if (ress.Esquerda) c.RessE = ress.Largura; else c.RessD = ress.Largura; }
        AvisosNervura(c);
        // D70: os estribos sobem até o topo do 2º estágio na largura da peça; numa nervura mais estreita eles não cabem — conferir o detalhe
        double wEst = b - 2 * v.Numero("CobLateral");
        if (c.ComNervura && c.BNervura < wEst - 1e-6)
            c.Avisos.Add($"2º estágio: a nervura (b,2ºestágio = {Num(c.BNervura, "0.#")} cm) é mais estreita que os estribos que sobem nela " +
                         $"(b − 2·cobrimento = {Num(wEst, "0.#")} cm) — conferir o detalhe dos estribos na nervura.");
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
        Nervura(c, v);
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
        if (c.ComNervura) c.LajeEsq = c.LajeDir = true;   // D70: nervura entre as pontas das lajes
        Balancos(c, v, vao ?? VaoAutomatico(L, e, d));
        AvisosNervura(c);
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
        // D70: mesa digitada (b1 à esquerda, b2 à direita) vale como está; o limite da norma é calculado também para ela (aviso "conferir")
        c.MesaDigE = MesaDigitada(v, true);
        c.MesaDigD = MesaDigitada(v, false);
        c.B1NormaE = c.LajeEsq || c.MesaDigE.HasValue ? CapaViga.B1(c.A, c.B2E) : 0;
        c.B1NormaD = c.LajeDir || c.MesaDigD.HasValue ? CapaViga.B1(c.A, c.B2D) : 0;
        // a capa cobre a mesa superior da poligonal toda: b1 menor que o balanço da mesa → vale a mesa (anotado na memória); com a nervura
        // (D70) a capa fica acima da laje e não encosta na mesa da peça
        double mE = c.ComNervura ? 0 : c.MesaE, mD = c.ComNervura ? 0 : c.MesaD;
        c.B1E = Math.Max(c.MesaDigE ?? c.B1NormaE, mE);
        c.B1D = Math.Max(c.MesaDigD ?? c.B1NormaD, mD);
        void Conferir(string lado, double? dig, double norma, bool laje)
        {
            if (!dig.HasValue || dig.Value <= 1e-9) return;
            if (dig.Value > norma + 1e-6)
                c.Avisos.Add($"2º estágio: a mesa digitada à {lado} ({Num(dig.Value, "0.#")} cm) passa do limite da NBR 6118, 14.6.2.2 " +
                             $"(mín(0,10·a; 0,5·b2) = {Num(norma, "0.#")} cm) — conferir.");
            if (!laje)
                c.Avisos.Add($"2º estágio: a mesa digitada à {lado} fica num lado sem laje (sem aba de laje, ressalto nem h,laje) — conferir.");
        }
        Conferir("esquerda", c.MesaDigE, c.B1NormaE, c.LajeEsq);
        Conferir("direita", c.MesaDigD, c.B1NormaD, c.LajeDir);
    }

    /// <summary>h,laje e b,2ºestágio da viga (D70); b,2ºestágio só vale com h,laje &gt; 0.</summary>
    private static void Nervura(CapaViga c, ValoresTemplate v)
    {
        c.HLaje = Math.Min(AlturaLaje(v), c.Altura);
        c.BNervuraDigitada = c.HLaje > 1e-9 ? Math.Max(0, v.Numero(ParBNervura)) : 0;
        if (c.HLaje <= 1e-9 && v.Numero(ParBNervura) > 1e-9)
            c.Avisos.Add("2º estágio: b,2ºestágio digitado sem h,laje (a capa assenta direto na peça) — ignorado.");
    }

    /// <summary>A nervura mais larga que o topo da peça (D70): avisa, sem bloquear.</summary>
    private static void AvisosNervura(CapaViga c)
    {
        if (c.ComNervura && c.BNervuraDigitada > c.BaseFim - c.BaseIni + 1e-6)
            c.Avisos.Add($"2º estágio: a nervura (b,2ºestágio = {Num(c.BNervuraDigitada, "0.#")} cm) é mais larga que o topo da peça " +
                         $"({Num(c.BaseFim - c.BaseIni, "0.#")} cm) — conferir.");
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
        if (cp != null && (cp.TemMesa || cp.ComNervura)) r = Math.Max(r, cp.Altura + 3 * c.hC);
        return r;
    }

    /// <summary>Espaço acima do topo da seção poligonal ampliada <paramref name="f"/> vezes: a capa (e, em T/L, a linha de cotas dela).</summary>
    private static double FolgaTopoPoligono(Ctx c, CapaViga cp, double f) =>
        cp == null || !cp.Existe ? 0 : f * cp.Altura + (cp.TemMesa || cp.ComNervura ? 3 * c.hC : 0);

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
        // D70: o nome do croqui junto da medida quando cabe no trecho (0,75·h por caractere, como as faixas); senão, só a medida
        string Rotulo(string nome, double x)
        {
            string t = $"{nome} = {Num(x, "0.#")}";
            return t.Length * 0.75 * c.hC <= f * x - 0.5 * c.hC ? t : Num(x, "0.#");
        }
        double hc = c.hC, esc = c.escC, xa = sx0 + f * cp.XIni, xb = sx0 + f * cp.XFim, yc = sy1 + f * cp.Altura;
        if (cp.ComNervura)
        {
            // D70: h,laje (a nervura, da face dela) e e,laje (a capa, da face da mesa) numa cadeia vertical à esquerda de tudo
            double xn = sx0 + f * cp.XNervIni, yl0 = sy1 + f * cp.HLaje, xv = Math.Min(xa, xn) - 3 * hc;
            c.Cota(xn, sy1, xn, yl0, xv, (sy1 + yl0) / 2, Math.PI / 2, esc, Num(cp.HLaje, "0.#"));
            c.Cota(xa, yl0, xa, yc, xv, (yl0 + yc) / 2, Math.PI / 2, esc, Num(cp.Espessura, "0.#"));
            // os nomes do croqui na horizontal, à esquerda dos textos das cotas (a e,laje fina não comporta o nome)
            double ht = 0.8 * hc, xt = xv - 2.6 * hc;
            c.Texto("h,laje", xt, (sy1 + yl0) / 2 - ht / 2, ht, 2);
            c.Texto("e,laje", xt, Math.Max((yl0 + yc) / 2 - ht / 2, (sy1 + yl0) / 2 + ht), ht, 2);
        }
        else c.Cota(xa, sy1, xa, yc, xa - 3 * hc, sy1 + f * cp.Altura / 2, Math.PI / 2, esc, Real(cp.Altura));
        // com a nervura, a mesma cadeia com a largura dela mesmo sem mesa (b,2ºestágio digitado)
        if (!cp.TemMesa && !cp.ComNervura) return;
        double yl = Math.Max(yc, rs != null && rs.Existe ? sy1 + rs.Altura : yc) + 3 * hc;
        // cadeia: balanço | capa sobre a alma (D70: a nervura) | balanço (com o ressalto, a cota dele fica na mesma linha, antes da capa)
        double xa0 = sx0 + f * cp.XNervIni, xa1 = sx0 + f * cp.XNervFim;
        var xs = new List<double> { xa, xb };
        if (cp.B1E > 1e-6) xs.Add(xa0);
        if (cp.B1D > 1e-6) xs.Add(xa1);
        xs = xs.Distinct().OrderBy(x => x).ToList();
        for (int i = 0; i + 1 < xs.Count; i++)
        {
            double w = (xs[i + 1] - xs[i]) / f;
            // D70: os nomes do croqui (b1 | b,2ºestágio | b2) junto das medidas
            string t = !cp.ComNervura ? Real(w)
                     : Math.Abs(xs[i] - xa0) < 1e-6 && Math.Abs(xs[i + 1] - xa1) < 1e-6 ? Rotulo("b,2º", w)
                     : xs[i + 1] <= xa0 + 1e-6 ? Rotulo("b1", w) : Rotulo("b2", w);
            c.Cota(xs[i], yc, xs[i + 1], yc, (xs[i] + xs[i + 1]) / 2, yl, 0, esc, t);
        }
        if (!cp.TemMesa) return;
        // bf: a largura colaborante inteira (com o ressalto, a capa começa nele, mas bf conta a alma toda)
        double xbf0 = cp.B1E > 1e-6 ? xa : xa0, xbf1 = cp.B1D > 1e-6 ? xb : xa1;
        c.Cota(xbf0, yc, xbf1, yc, (xbf0 + xbf1) / 2, yl + 2.5 * hc, 0, esc, "bf = " + Num(cp.Bf, "0.#"));
    }
}
