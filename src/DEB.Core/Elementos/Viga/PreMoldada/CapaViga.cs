using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Estribos;
using DEB.Core.Modelo;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Estribo próprio da nervura do 2º estágio (D70, 03/12/2026): fechado, na largura da nervura, do topo do 2º estágio ao fundo da peça
/// (<see cref="TemplateVigaPreMoldada.EstriboNervura"/>). Coordenadas da seção: x a partir da face esquerda da alma; y acima do fundo
/// da peça; medidas externas (face das barras).
/// </summary>
public sealed class EstriboNervuraViga
{
    /// <summary>Faces da nervura (cm, x da seção).</summary>
    public double XNervIni { get; set; }
    public double XNervFim { get; set; }
    public double BNervura => XNervFim - XNervIni;
    /// <summary>Largura externa do estribo da peça (b − 2·cobrimento), que não cabe na nervura (cm).</summary>
    public double LarguraPeca { get; set; }
    /// <summary>Face externa esquerda do estribo (x) e a largura externa (b,2ºestágio − 2·cobrimento), cm.</summary>
    public double X0 { get; set; }
    public double Largura { get; set; }
    /// <summary>Face externa de baixo (cobrimento do fundo) e de cima (h + h,laje + e,laje − cobrimento), acima do fundo da peça (cm).</summary>
    public double Y0 { get; set; }
    public double Y1 { get; set; }
    public double Altura => Y1 - Y0;
    /// <summary>Bitola (mm) e aço: a bitola própria (parâmetro <c>NervEstBitola</c>, D70) ou a do estribo da peça; o aço do estribo da peça.</summary>
    public double Bitola { get; set; }
    public string Aco { get; set; } = "CA-50";
    /// <summary>Bitola própria digitada (D70, 03/12/2026: "parâmetro próprio"); false = a do estribo da peça.</summary>
    public bool BitolaPropria { get; set; }
    /// <summary>Espaçamento próprio (cm, um só ao longo da viga; D70); 0 = nas posições do estribo da peça (as zonas das pontas e do vão).</summary>
    public double Espacamento { get; set; }
    /// <summary>
    /// Seção poligonal (D70, item 4 de 03/12/2026): a largura da alma onde o estribo passa (a menor largura do polígono entre o fundo e o
    /// topo, cm) quando ela limita o estribo (mais estreita que a nervura); 0 = limitado só pela nervura.
    /// </summary>
    public double LarguraAlma { get; set; }
    public bool LimitadoPelaAlma => LarguraAlma > 0;
}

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
    /// <summary>
    /// Os lados com laje vêm da aba de laje ou do ressalto (D70, 03/12/2026: com eles a mesa automática fica só do lado da laje, também com
    /// h,laje &gt; 0). Interno: fora das referências de regressão.
    /// </summary>
    internal bool LadosPelaAba { get; set; }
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
            ? $"Seção do 2º estágio: nervura b,2ºestágio = {N(BNervura)} cm{(BNervuraDigitada > 1e-9 ? "" : " (o topo da peça)")} × h,laje = {N(HLaje)} cm " +
              $"sobre o topo da peça, entre as pontas das lajes, e a capa (mesa) com e,laje = {N(Espessura)} cm acima da laje; altura do 2º estágio " +
              $"h,laje + e,laje = {N(Altura)} cm. "
            : "";
        string lados = ComNervura && !LadosPelaAba ? "nervura entre as lajes (laje dos dois lados)"
                     : ComNervura && LajeEsq != LajeDir ? $"viga com aba/ressalto: laje só do lado {(LajeEsq ? "esquerdo" : "direito")} (a mesa automática fica desse lado)"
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
        // mesa automática (D70, decisão do engenheiro de 03/12/2026: "a mesa automática deve valer apenas para um lado apenas com a viga com
        // ressalto/aba"): viga com aba de laje ou ressalto → só o lado da laje, pela regra das abas/ressalto, também com h,laje > 0; viga sem
        // aba nem ressalto com a nervura entre as pontas das lajes → laje dos dois lados
        c.LadosPelaAba = abaLaje || comRess;
        c.LajeEsq = (c.ComNervura && !c.LadosPelaAba) || (abaLaje && aba.Esquerda) || (comRess && !ress.Esquerda);
        c.LajeDir = (c.ComNervura && !c.LadosPelaAba) || (abaLaje && aba.Direita) || (comRess && ress.Esquerda);
        Balancos(c, v, vao ?? VaoAutomatico(L, e, d));
        if (comRess) { if (ress.Esquerda) c.RessE = ress.Largura; else c.RessD = ress.Largura; }
        AvisosNervura(c);
        AvisoEstriboNervura(c, v);
        return c;
    }

    /// <summary>
    /// D70 (03/12/2026): a nervura mais estreita que o estribo da peça leva estribo próprio (<see cref="EstriboNervura"/>); só a nervura
    /// estreita demais para ele fica com aviso.
    /// </summary>
    private static void AvisoEstriboNervura(CapaViga c, ValoresTemplate v)
    {
        var en = EstriboNervura(v);
        if (en != null && en.Largura < 4 * en.Bitola / 10 + 2 - 1e-6)
            c.Avisos.Add($"2º estágio: a nervura (b,2ºestágio = {Num(c.BNervura, "0.#")} cm) deixa só {Num(en.Largura, "0.#")} cm para o estribo dela " +
                         (en.LimitadoPelaAlma ? $"(limitado pela alma de {Num(en.LarguraAlma, "0.#")} cm)" : "(b,2ºestágio − 2·cobrimento)") + " — conferir.");
        // D70 (04/12/2026): com a nervura estreita, o estribo da peça é sempre fechado
        if (AbertoTrocadoPorFechado(v)) c.Avisos.Add(AvisoEstriboAbertoComNervura);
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
        AvisoEstriboNervura(c, v);   // D70, item 4 de 03/12/2026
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
                c.Avisos.Add($"2º estágio: a mesa digitada à {lado} fica num lado sem laje " +
                             (c.LadosPelaAba ? "(a aba de laje ou o ressalto estão do outro lado)" : "(sem aba de laje, ressalto nem h,laje)") + " — conferir.");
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
    /// a saliência acima do topo. Nervura mais estreita que o estribo (D70, 03/12/2026): o estribo da peça fica na peça, h − cobrimento
    /// (o que sobe é o <see cref="EstriboNervura"/>).
    /// </summary>
    public static double TopoEstribo(ValoresTemplate v, double h)
    {
        double capa = Capa(v), cobT = v.Numero("CobTopo");
        if (capa > 0) return h + CapaDosEstribos(v) - cobT;
        return EstriboDaPecaAberto(v) ? h + Math.Max(0, v.Numero("EstSaliencia")) : h - cobT;
    }

    /// <summary>
    /// Topo (face externa, acima do fundo da viga, cm) da armadura transversal fechada que não é estribo da alma — estribos do dente
    /// Gerber, suspensão do dente, estribos curtos sobre as aberturas (D63, item 12): com 2º estágio, o topo da capa menos o cobrimento;
    /// com a nervura mais estreita que a peça (D70, 03/12/2026), o topo da peça menos o cobrimento (na largura da peça não cabem nela).
    /// </summary>
    public static double TopoTransversal(ValoresTemplate v, double h) => h + CapaDosEstribos(v) - v.Numero("CobTopo");

    /// <summary>
    /// Quanto os estribos da peça (largura b − 2·cobrimento) sobem acima do topo dela (cm): a altura do 2º estágio (D63, item 12); 0 com a
    /// nervura mais estreita que eles (D70, 03/12/2026: "quando houver uma nervura mais estreita haverá um estribo para ela") — o estribo da
    /// peça fecha no topo dela, como numa viga sem 2º estágio, e a nervura leva o <see cref="EstriboNervura"/>.
    /// </summary>
    public static double CapaDosEstribos(ValoresTemplate v) => EstriboNervura(v) != null ? 0 : Capa(v);

    /// <summary>
    /// Estribo próprio da nervura do 2º estágio (D70, decisão do engenheiro de 03/12/2026) — null quando não há: sem h,laje ou nervura com a
    /// largura da peça (b,2ºestágio ≥ b − 2·cobrimento: o estribo da peça cabe nela e sobe, como antes). Critério do detalhe (o mais próximo
    /// do que o template já faz — o estribo do ressalto, a faixa estreita acima da alma, desce "até o fundo da viga" e é ligado lá embaixo;
    /// pedido do usuário de 11/11/2026): estribo FECHADO na largura da nervura (b,2ºestágio − 2·cobrimento, centrado nela), do topo do 2º
    /// estágio (h + h,laje + e,laje − cobrimento) ATÉ O FUNDO DA PEÇA (cobrimento), por dentro do estribo da peça — ancorado nos dois banzos
    /// da treliça: fecha em volta das barras de baixo (banzo tracionado) e da mesa (banzo comprimido da seção composta). Bitola e espaçamento:
    /// os próprios (<see cref="ParNervEstBitola"/>, <see cref="ParNervEstEsp"/>; decisão de 03/12/2026) ou, vazios, os do estribo da peça (as
    /// mesmas posições das zonas); dois ramos por posição. Seção poligonal (I, terça, vértices; item 4 de 03/12/2026): o mesmo estribo, com a
    /// nervura no topo do polígono e a largura limitada também pela alma onde ele passa (<see cref="EstriboNervuraPoligono"/>).
    /// </summary>
    public static EstriboNervuraViga EstriboNervura(ValoresTemplate v)
    {
        double capa = Capa(v), hl = AlturaLaje(v);
        if (capa <= 0 || hl <= 1e-9) return null;
        SecaoViga sp;
        try { sp = SecaoPoligonalEm(v); }
        catch (ArgumentException) { return null; }
        EstriboNervuraViga r;
        if (sp != null) r = EstriboNervuraPoligono(v, sp, capa);
        else
        {
            double b = v.Numero("B"), h = v.Numero("H"), cobL = v.Numero("CobLateral");
            // a nervura como na CapaViga: b,2ºestágio digitado centrado no topo da peça (sem o ressalto), ou o topo inteiro
            var rs = LerRessalto(v, b, h, null);
            double t0 = rs.Existe && rs.Esquerda ? rs.Largura : 0, t1 = b - (rs.Existe && !rs.Esquerda ? rs.Largura : 0);
            double bd = Math.Max(0, v.Numero(ParBNervura));
            double x0 = bd > 1e-9 ? (t0 + t1 - bd) / 2 : t0, x1 = bd > 1e-9 ? (t0 + t1 + bd) / 2 : t1;
            double wPeca = b - 2 * cobL;
            if (x1 - x0 >= wPeca - 1e-6) return null;
            r = new EstriboNervuraViga
            {
                XNervIni = x0, XNervFim = x1, LarguraPeca = wPeca,
                X0 = x0 + cobL, Largura = Math.Max(0.5, x1 - x0 - 2 * cobL),
                Y0 = v.Numero("CobFundo"), Y1 = h + capa - v.Numero("CobTopo"),
            };
        }
        if (r == null) return null;
        double phiN = v.Numero(ParNervEstBitola);
        r.BitolaPropria = phiN > 0;
        r.Bitola = phiN > 0 ? phiN : v.Numero("EstBitola");
        r.Aco = v["EstAco"];
        r.Espacamento = Math.Max(0, v.Numero(ParNervEstEsp));
        return r;
    }

    /// <summary>
    /// Estribo da nervura na seção poligonal (D70, item 4 da decisão de 03/12/2026): a nervura b,2ºestágio centrada no topo do polígono (como
    /// na <see cref="CapaPoligono"/>) é estreita quando b,2ºestágio &lt; topo − 2·cobrimento (a peça que chega ao topo não cabe nela); então
    /// as peças do padrão fecham no topo do polígono e a nervura leva o estribo fechado, do topo do 2º estágio ao fundo da peça. Largura
    /// (critério registrado na D70): a da nervura menos os cobrimentos e, onde a alma for mais estreita que ela, a da alma por dentro das
    /// peças do padrão — face externa a cobrimento + øt da face da alma (bw,mín − 2·cobrimento − 2·øt), na menor largura do polígono
    /// entre o fundo e o topo que contém o meio da nervura. Coordenadas: x a partir da esquerda da caixa do polígono.
    /// </summary>
    private static EstriboNervuraViga EstriboNervuraPoligono(ValoresTemplate v, SecaoViga s, double capa)
    {
        if (s.Familia == FamiliaSecaoViga.U) return null;
        double cobL = v.Numero("CobLateral"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo");
        double tP = (v.Numero("EstBitola") > 0 ? v.Numero("EstBitola") : 6.3) / 10;
        var pts = s.Contorno.Contorno;
        var topo = pts.Where(q => q.Z >= s.H - 1e-6).Select(q => q.Y).ToList();
        double yt0 = topo.Count >= 2 ? topo.Min() : s.YMin, yt1 = topo.Count >= 2 ? topo.Max() : s.YMax;
        double bd = Math.Max(0, v.Numero(ParBNervura));
        if (bd <= 1e-9) return null;   // vazio = o topo inteiro: a peça cabe nela
        double n0 = (yt0 + yt1 - bd) / 2, n1 = (yt0 + yt1 + bd) / 2, wTopo = yt1 - yt0 - 2 * cobL, ym = (n0 + n1) / 2;
        if (n1 - n0 >= wTopo - 1e-6) return null;
        // a alma onde o estribo passa: a parte do polígono que contém o meio da nervura, em cada altura (nos vértices e entre eles)
        double a0 = double.NegativeInfinity, a1 = double.PositiveInfinity;
        var zs = pts.Select(q => q.Z).SelectMany(z => new[] { z - 0.01, z + 0.01 })
            .Concat(Enumerable.Range(0, 41).Select(i => cobF + i * (s.H - cobT - cobF) / 40))
            .Where(z => z >= cobF - 1e-9 && z <= s.H - cobT + 1e-9);
        foreach (double z in zs)
        {
            var c = s.Contorno.CortesHorizontais(z);
            for (int i = 0; i + 1 < c.Count; i += 2)
                if (c[i] <= ym + 1e-9 && c[i + 1] >= ym - 1e-9) { a0 = Math.Max(a0, c[i]); a1 = Math.Min(a1, c[i + 1]); break; }
        }
        double e0 = n0 + cobL, e1 = n1 - cobL, bwMin = 0;
        if (!double.IsInfinity(a0) && !double.IsInfinity(a1) && (a0 + cobL + tP > e0 + 1e-6 || a1 - cobL - tP < e1 - 1e-6))
        {
            bwMin = a1 - a0;
            e0 = Math.Max(e0, a0 + cobL + tP);
            e1 = Math.Min(e1, a1 - cobL - tP);
        }
        return new EstriboNervuraViga
        {
            XNervIni = n0 - s.YMin, XNervFim = n1 - s.YMin, LarguraPeca = wTopo,
            X0 = e0 - s.YMin, Largura = Math.Max(0.5, e1 - e0), LarguraAlma = bwMin,
            Y0 = cobF, Y1 = s.H + capa - cobT,
        };
    }

    /// <summary>
    /// Zonas do estribo da nervura (D70): vazio o espaçamento próprio, as zonas do estribo da peça (as mesmas posições); com ele, uma zona só
    /// do começo da primeira ao fim da última, com o espaçamento próprio. A barra é <see cref="BarraEstriboNervura"/>.
    /// </summary>
    public static List<ZonaEstriboViga> ZonasNervura(EstriboNervuraViga en, List<ZonaEstriboViga> zonas, ConfiguracaoArmadura cfg)
    {
        if (en == null || zonas.Count == 0) return new List<ZonaEstriboViga>();
        if (en.Espacamento <= 1e-9) return zonas;
        var z = new ZonaEstriboViga { Nome = "nervura", X1 = zonas[0].X1, X2 = zonas[zonas.Count - 1].X2, Esp = en.Espacamento, Barra = BarraEstriboNervura };
        z.Posicionar(true, cfg);
        return new List<ZonaEstriboViga> { z };
    }

    /// <summary>Nome da barra do estribo da nervura (D70, 03/12/2026).</summary>
    public const string BarraEstriboNervura = "estribonerv";

    /// <summary>Forma do estribo da nervura (fechado, medidas externas) para a relação do aço.</summary>
    private static BarraTemplate FormaEstriboNervura(EstriboNervuraViga en, ConfiguracaoArmadura cfg)
    {
        var f = GeradorEstribo.FechadoPadrao(new List<(double X, double Y)> { (0, 0), (en.Largura, 0), (en.Largura, en.Altura), (0, en.Altura) },
            en.Bitola, en.Aco, cfg.Dobramento);
        var bt = new BarraTemplate { Nome = BarraEstriboNervura, Bitola = en.Bitola, Aco = en.Aco, Estribo = true, Escala = 0, Quantidade = 1 };
        bt.Vertices.AddRange(f.Vertices.Select(p => (p.X, p.Y)));
        bt.Formatos.AddRange(f.Formatos);
        foreach (var s in f.Sobrepostos) bt.Sobrepostos.Add(s);
        foreach (var s in f.Cotados) bt.Cotados.Add(s);
        return bt;
    }

    /// <summary>
    /// Faixas do estribo da nervura (D70, 03/12/2026) em <paramref name="yF"/>: uma por zona dos estribos da peça (os mesmos trechos e
    /// espaçamentos, as de reforço das aberturas contadas), um estribo por posição — a relação do aço conta por elas.
    /// </summary>
    private static void CadeiaEstribosNervura(Ctx c, ConfiguracaoArmadura cfg, List<ZonaEstriboViga> zonas, double yF)
    {
        double hv = c.hV, esc = c.escV;
        foreach (var z in zonas)
        {
            FaixaTemplate f;
            if (z.Contada > 0) f = FaixaContada(BarraEstriboNervura, z.X1, z.X2, yF, z.Contada, yF + 0.8 * hv, esc, cfg);
            else
            {
                // a mesma conta da cadeia dos estribos da peça (CadeiaEstribos): a cota vai até a divisa
                double fim = z.FimFaixa ?? z.X2, e0 = Math.Max(0, Math.Min(1, cfg.EspacamentoInicialFaixa)) * z.Esp;
                f = new FaixaTemplate { Barra = BarraEstriboNervura, Tipo = TipoFaixa.Ortogonal, P1 = (z.X1, yF), P2 = (z.X2, yF), Posicao = ((z.X1 + z.X2) / 2, yF + 0.8 * hv),
                    Espacamento = z.Esp, Escala = esc, AfastamentoFinal = z.X2 - fim > 1e-6 ? z.X2 - fim + e0 : 0 };
            }
            f.TextoCentrado = true;
            c.R.Faixas.Add(f);
        }
    }

    /// <summary>
    /// Na SEÇÃO - ARMADURA (alma de sx0 a sx0 + b, fundo em sy0, topo da peça em sy1, altura h da peça): o estribo da nervura pela face (a
    /// cobrimento do concreto), do fundo da seção (no dente, o fundo do dente) ao topo do 2º estágio, e a indicação dele à esquerda, na
    /// altura da nervura (fora da mesa e do lado oposto ao das peles).
    /// </summary>
    private static void EstriboNervuraNaSecao(Ctx c, EstriboNervuraViga en, CapaViga cp, double sx0, double sy0, double sy1, double h, string barra)
    {
        double hc = c.hC, xa = sx0 + en.X0, xb = xa + en.Largura, yTopo = sy1 + en.Y1 - h;
        c.Retangulo(xa, sy0 + en.Y0, xb, yTopo, "ARM-BARRA-DETALHE");
        double yr = sy1 + (cp != null && cp.ComNervura ? cp.HLaje / 2 : (yTopo - sy1) / 2);
        double xEsq = sx0 + Math.Min(0, cp?.XIni ?? 0);
        c.R.Faixas.Add(new FaixaTemplate { Barra = barra, Tipo = TipoFaixa.Indicacao, Referencias = { (xa, yr) },
            Posicao = (xEsq - 4 * hc, yr), Escala = c.escC });
    }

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
