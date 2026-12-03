using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 5: cisalhamento no ELU — estribos verticais, modelo I (NBR 6118, 17.4.2.2). 2º estágio (D62, decisão do engenheiro,
/// 30/11/2026): os estribos (e o dente, passo 7) usam a altura TOTAL, peça + capa, com todas as cargas; e uma fase transitória confere a
/// peça sozinha (d da peça) com o peso próprio, a capa fresca e a laje, antes da capa endurecer. Vale o que pedir mais. Nervura mais
/// estreita que o estribo da peça (D70, 03/12/2026): o estribo da nervura soma os 2 ramos dele aos da peça na fase final (seção composta)
/// e não conta na fase transitória (<see cref="ContextoCalculoViga.RamosNervura"/>).
/// </summary>
internal static class PassoCisalhamento
{
    /// <summary>Fase transitória (só com capa): a peça sozinha com g = PP + capa fresca + laje (γg), d da peça.</summary>
    internal sealed class Transitoria
    {
        public double G;            // kN/m
        public EstaticaViga E;
        public double VdMax;        // kN
        public double VRd2, Vc;     // kN
    }

    /// <summary>Estribos escolhidos: bitola (mm), espaçamentos (cm), s,máx (cm), Asw/s da ponta (cm²/cm) e a zona das pontas (cm).</summary>
    private sealed class Estribos
    {
        public double AswPonta, SMax, Phi, SP, SV, Zona, X0E, X0D;
        /// <summary>Com o estribo da nervura (D70): Asw/s da ponta na fase final (peça + nervura) e na transitória (só a peça), cm²/cm.</summary>
        public double AswFinalPonta, AswTransPonta;
        public bool Rigoroso;
    }

    public static void Executar(ContextoCalculoViga c)
    {
        Resistencias(c);
        var t = c.TransitoriaCortante = FaseTransitoria(c);
        ArmaduraMinimaERamos(c);
        CargasIndiretas(c);
        var s = EscolherEstribos(c, t);
        Zonas(c, t, s);
        Memoria(c, t, s);
        Verificacoes(c, t, s);
        ComProtensao(c, s);
    }

    /// <summary>Alturas úteis, bw (D57: a menor largura entre a linha neutra e a armadura tracionada), VRd2 e Vc0.</summary>
    private static void Resistencias(ContextoCalculoViga c)
    {
        var r = c.R; var ca = c.SecaoPeca;
        double dV1 = c.AlturaUtilPeca = r.Inferior?.D ?? c.H - c.CobFundo - c.BitolaEstriboCm - 1;
        double dV = c.AlturaUtil = dV1 + c.Capa;
        double av2 = c.Alfav2 = Cisalhamento.Alfav2(c.Fck);
        // bw (D57): a menor largura entre a linha neutra e a armadura tracionada (na retangular, b) — a da peça (a alma)
        double bw = ca.Retangular ? c.B : ca.BwEntre(r.XLn > 0 ? r.XLn : 0.25 * dV1, dV1);
        r.Bw = bw;
        r.VRd2 = Cisalhamento.VRd2(av2, c.Fcd, bw, dV);
        r.Vc = Cisalhamento.Vc0(c.Fctd, bw, dV);
    }

    private static Transitoria FaseTransitoria(ContextoCalculoViga c)
    {
        var r = c.R;
        double gTrans = r.G1 + r.GCapa + c.PesoLajeAntesDaCapa;
        var t = new Transitoria { G = gTrans, E = new EstaticaViga(c.L, c.Xa, c.Xb, gTrans / 100) };
        t.VdMax = Math.Max(Vd1(c, t, c.Xa + 1e-6), Vd1(c, t, c.Xb - 1e-6));
        t.VRd2 = Cisalhamento.VRd2(c.Alfav2, c.Fcd, r.Bw, c.AlturaUtilPeca);
        t.Vc = Cisalhamento.Vc0(c.Fctd, r.Bw, c.AlturaUtilPeca);
        r.VdTransE = Vd1(c, t, c.Xa + 1e-6); r.VdTransD = Vd1(c, t, c.Xb - 1e-6);
        return t;
    }

    private static double Vd1(ContextoCalculoViga c, Transitoria t, double x) => c.Capa > 0 ? c.Coef.GamaG * Math.Abs(t.E.V(x)) : 0;

    /// <summary>
    /// Mínimo ρsw = 0,2·fctm/fywk e os ramos. Cortante + torção (17.7.2.3): soma por ramo — o cortante dividido pelos n ramos + o ramo
    /// da torção em cada ramo (estribos iguais: os de fora levam a torção, todos têm a mesma bitola) → total n·(Asw/n + A90) =
    /// Asw + n·A90. Ramos por zona (D63, item 5): os escolhidos para as pontas e para o vão (2, 4 ou 6; seção poligonal, 2); a proposta
    /// não muda o número de ramos.
    /// </summary>
    private static void ArmaduraMinimaERamos(ContextoCalculoViga c)
    {
        var r = c.R;
        // ρsw,mín·bw,méd (cm²/cm): a largura média da alma ao longo de d da peça (17.4.1.1.1; D73, decisão do engenheiro de 03/12/2026:
        // "a largura média"), a mesma função da KP27 (mesas de fora: largura > 1,5 × o bw do cortante, como na protendida); o bw do cortante (VRd2, Vc) continua o menor entre a linha neutra e a armadura
        c.BwMinimo = Cisalhamento.LarguraMediaDaAlma(c.SecaoPeca.Largura, Math.Max(0, c.H - c.AlturaUtilPeca), c.H, r.Bw);
        c.AswMinimo = Cisalhamento.TaxaMinima(c.Fctm, c.Fywk) * c.BwMinimo;
        bool poligonalTpl = TemplateVigaPreMoldada.SecaoPoligonalEm(c.V) != null;
        c.RamosPonta = poligonalTpl ? 2 : TemplateVigaPreMoldada.RamosEstribo(c.V, true);
        c.RamosVao = poligonalTpl ? 2 : TemplateVigaPreMoldada.RamosEstribo(c.V, false);
        r.RamosPonta = c.RamosPonta; r.RamosVao = c.RamosVao;
        // D70 (03/12/2026): o estribo próprio da nervura estreita, 2 ramos (bitola e espaçamento próprios ou os do estribo da peça)
        c.EstriboNervura = c.Capa > 0 ? TemplateVigaPreMoldada.EstriboNervura(c.V) : null;
        c.RamosNervura = c.EstriboNervura != null ? 2 : 0;
        // com a nervura estreita, o estribo da peça é sempre fechado (D70, decisão do engenheiro de 04/12/2026; aviso na capa)
        // o duplo (D72) vale como o fechado; na torção, pela decisão única TemplateVigaPreMoldada.DuploResisteTorcao
        c.EstriboAberto = TemplateVigaPreMoldada.EstriboDaPecaSemTorcao(c.V);
        c.NomeEstriboSemTorcao = TemplateVigaPreMoldada.NomeEstriboSemTorcao(c.V);
    }

    /// <summary>
    /// Aba de laje (consolo corrido): a carga da laje sobe pelos estribos da alma no trecho da aba (suspensão, NBR 6118 18.3.6).
    /// Consolo lateral para outra viga (aba curta, NBR 9062 7.3): a reação da viga apoiada é carga INDIRETA — estribos de suspensão
    /// PRÓPRIOS no trecho do consolo (7.3.8), além dos de cortante (passo 5d); não entram nas zonas (não adensam a viga toda).
    /// </summary>
    private static void CargasIndiretas(ContextoCalculoViga c)
    {
        var r = c.R; var aba = c.Aba; var cargas = c.Cargas; var k = c.Coef;
        c.FdAbaPorCm = 0;   // kN/cm, todos os lados
        if (aba.Existe && !aba.Consolo && (cargas.GAba > 0 || cargas.QAba > 0))
        {
            double gAbaProprio = aba.Largura * (aba.Altura + aba.AltPonta) / 2 / 1e4 * c.PesoEspecifico;   // kN/m por lado
            r.FdAba = k.GamaG * (cargas.GAba + gAbaProprio) + k.GamaQ * cargas.QAba;                    // kN/m por lado
            c.FdAbaPorCm = c.LadosAba * r.FdAba / 100;
            r.AsSuspAba = c.FdAbaPorCm / c.Fywd * 100;                                                   // cm²/m
        }
        var noConsolo = aba.Existe && aba.Consolo ? cargas.Concentradas.Where(q => aba.Em(q.X)).ToList() : new List<CargaConcentrada>();
        if (noConsolo.Count > 0)
        {
            r.FdConsolo = noConsolo.Sum(q => k.GamaG * q.G + k.GamaQ * q.Q);
            r.AsSuspConsolo = ConsoloCurto.Suspensao(r.FdConsolo, c.Fywd);
        }
    }

    private static double AswCortante(ContextoCalculoViga c, double vd) =>
        Math.Max(c.AswMinimo, Cisalhamento.AswPorCortante(vd, c.R.Vc, c.AlturaUtil, c.Fywd));

    // D73: a mesma regra da protendida (KP27), Cisalhamento.EstribosNecessarios
    private static double AswFinal(ContextoCalculoViga c, double vd, double x, int n) =>
        Cisalhamento.EstribosNecessarios(c.AswMinimo, Cisalhamento.AswPorCortante(vd, c.R.Vc, c.AlturaUtil, c.Fywd), n * c.As90Em(x), c.SuspensaoAbaEm(x));

    private static double AswTrans(ContextoCalculoViga c, Transitoria t, double x, int n)
    {
        if (c.Capa <= 0) return 0;
        double cortante = Cisalhamento.AswPorCortante(Vd1(c, t, x), t.Vc, c.AlturaUtilPeca, c.Fywd);
        return Cisalhamento.EstribosNecessarios(c.AswMinimo, cortante, n * c.As90Em(x), c.SuspensaoAbaEm(x));
    }

    private static double AswTot(ContextoCalculoViga c, Transitoria t, double vd, double x, int n) =>
        Math.Max(AswFinal(c, vd, x, n), AswTrans(c, t, x, n));

    /// <summary>
    /// Torção com os dois estribos (D70, decisão do engenheiro de 03/12/2026: "Considera o conjunto todo"), em x, com n ramos da peça ø
    /// <paramref name="phi"/> c/<paramref name="s"/>: a parcela da torção T = n·A90 (a do cortante + torção, 17.7.2.3) vai primeiro para o
    /// estribo da peça, até Ot = n·A(ø)/s (0 se ele for aberto: só o fechado resiste à torção); o que falta vai para o da nervura, que vale k
    /// (<see cref="ContextoCalculoViga.KTorcaoNervura"/>) por unidade de área — precisa de (T − Ot)/k dele. Devolve o que isso pede a mais
    /// na soma, (T − Ot)·(1/k − 1) (cm²/cm), e se o estribo da nervura dá conta, (T − Ot)/k ≤ Asw,n/s.
    /// </summary>
    internal static (double Extra, double Falta, bool Cabe) TorcaoNaNervura(ContextoCalculoViga c, double x, int n, double phi, double s)
    {
        double tor = n * c.As90Em(x);
        if (tor <= 1e-15) return (0, 0, true);
        double falta = Math.Max(0, tor - (c.EstriboAberto ? 0 : n * A(phi) / s));
        if (falta <= 1e-15) return (0, 0, true);
        double k = c.KTorcaoNervura(phi);
        if (k <= 1e-9) return (double.PositiveInfinity, falta, false);
        return (falta * (1 / k - 1), falta, falta / k <= c.AswNervura(phi, s) + 1e-12);
    }

    /// <summary>Com o estribo da nervura: peça + nervura (cm²/cm) com os estribos da peça ø<paramref name="phi"/> c/<paramref name="s"/>.</summary>
    internal static double TemFinal(ContextoCalculoViga c, int n, double phi, double s) =>
        NervuraComoAPeca(c) ? (n + c.RamosNervura) * A(phi) / s : n * A(phi) / s + c.AswNervura(phi, s);

    /// <summary>O estribo da nervura com a bitola e as posições do estribo da peça (os parâmetros próprios vazios) — 0 ramos = sem ele.</summary>
    internal static bool NervuraComoAPeca(ContextoCalculoViga c) =>
        c.EstriboNervura == null || !c.EstriboNervura.BitolaPropria && c.EstriboNervura.Espacamento <= 0;

    /// <summary>A conta do Asw/s de peça + nervura para a memória: "(2 + 2)·A(ø)/s" ou, com bitola/espaçamento próprios, "2·A(ø)/s + 2·A(øn)/sn".</summary>
    internal static string FormulaFinal(ContextoCalculoViga c, int n) =>
        NervuraComoAPeca(c) ? $"({n} + {c.RamosNervura})·A(ø)/s"
            : $"{n}·A(ø)/s + {c.RamosNervura}·A(øn)/{(c.EstriboNervura.Espacamento > 0 ? "sn" : "s")}";

    /// <summary>Com o estribo da nervura: o Asw/s da fase final em x com a torção que passa ao estribo da nervura (cm²/cm).</summary>
    private static double NecFinal(ContextoCalculoViga c, double vd, double x, int n, double phi, double s) =>
        AswFinal(c, vd, x, n) + TorcaoNaNervura(c, x, n, phi, s).Extra;

    /// <summary>
    /// Com o estribo da nervura (D70, 03/12/2026): os estribos da peça ø<paramref name="phi"/> c/<paramref name="s"/> atendem às duas fases em x
    /// — fase final com a peça + a nervura (bitola e espaçamento próprios ou os da peça) e a torção pelos dois; transitória só com a peça.
    /// </summary>
    private static bool AtendeComNervura(ContextoCalculoViga c, Transitoria t, double vd, double x, int n, double phi, double s)
    {
        var tn = TorcaoNaNervura(c, x, n, phi, s);
        return tn.Cabe && AswFinal(c, vd, x, n) + tn.Extra <= TemFinal(c, n, phi, s) + 1e-12 && AswTrans(c, t, x, n) <= n * A(phi) / s + 1e-12;
    }

    /// <summary>
    /// Com o estribo da nervura (D70, 03/12/2026): o maior espaçamento (cm) dos estribos da peça (n ramos, ø <paramref name="phi"/>) que atende às
    /// duas fases — fase final com a peça + a nervura, n·A/s + Asw,n/s ≥ Asw/s final; transitória só com a peça, n·A/s ≥ Asw/s transitória.
    /// Sem torção, direto; com torção (a parte que passa à nervura depende de s), pela bisseção de <see cref="AtendeComNervura"/>.
    /// </summary>
    private static double SComNervura(ContextoCalculoViga c, Transitoria t, double vd, double x, int n, double phi)
    {
        if (c.As90Em(x) > 1e-15)
        {
            double lo = 0.1, hi = 1000;
            if (AtendeComNervura(c, t, vd, x, n, phi, hi)) return hi;
            if (!AtendeComNervura(c, t, vd, x, n, phi, lo)) return lo;
            for (int i = 0; i < 80; i++) { double m = (lo + hi) / 2; if (AtendeComNervura(c, t, vd, x, n, phi, m)) lo = m; else hi = m; }
            return lo;
        }
        double fin = AswFinal(c, vd, x, n), tr = AswTrans(c, t, x, n), sF;
        var en = c.EstriboNervura;
        if (en.Espacamento > 0)
        {
            // espaçamento próprio: a nervura dá Asw,n/s fixo e a peça leva o resto
            double resto = fin - c.AswNervura(phi, 1);
            sF = resto > 1e-12 ? n * A(phi) / resto : 1000;
        }
        else sF = (en.BitolaPropria ? n * A(phi) + c.RamosNervura * A(en.Bitola) : (n + c.RamosNervura) * A(phi)) / fin;
        return tr > 1e-12 ? Math.Min(sF, n * A(phi) / tr) : sF;
    }

    /// <summary>Bitola e espaçamentos: o Asw/s da ponta, s,máx (18.3.3.2) e o padrão do escritório (o mínimo).</summary>
    private static Estribos EscolherEstribos(ContextoCalculoViga c, Transitoria t)
    {
        var r = c.R;
        double dV = c.AlturaUtil, dV1 = c.AlturaUtilPeca, xa = c.Xa, xb = c.Xb, phiT0 = c.BitolaEstriboPadrao;
        int nRP = c.RamosPonta, nRV = c.RamosVao;
        double vdMax = Math.Max(r.VdE, r.VdD);
        var s = new Estribos();
        s.AswPonta = Math.Max(AswTot(c, t, r.VdE, xa + 1e-6, nRP), AswTot(c, t, r.VdD, xb - 1e-6, nRP));
        bool nerv = c.RamosNervura > 0;
        if (nerv)
        {
            s.AswFinalPonta = Math.Max(AswFinal(c, r.VdE, xa + 1e-6, nRP), AswFinal(c, r.VdD, xb - 1e-6, nRP));
            s.AswTransPonta = Math.Max(AswTrans(c, t, xa + 1e-6, nRP), AswTrans(c, t, xb - 1e-6, nRP));
        }
        s.Rigoroso = Cisalhamento.EspacamentoRigoroso(vdMax, r.VRd2);
        s.SMax = Cisalhamento.EspacamentoMaximo(vdMax, r.VRd2, dV);
        if (c.Capa > 0) s.SMax = Math.Min(s.SMax, Cisalhamento.EspacamentoMaximo(t.VdMax, t.VRd2, dV1));   // a peça sozinha
        double phiEst = phiT0, sP = 0;
        foreach (double p in BitolasEst.Where(x => x >= phiT0 - 1e-6).DefaultIfEmpty(phiT0))
        {
            phiEst = p;
            double sNec = nerv ? Math.Min(SComNervura(c, t, r.VdE, xa + 1e-6, nRP, p), SComNervura(c, t, r.VdD, xb - 1e-6, nRP, p))
                               : nRP * A(p) / s.AswPonta;
            sP = Math.Min(Math.Min(Alojamento.ArredondarEspacamento(sNec), s.SMax), c.EspPadraoPonta);
            if (sP >= 7.5 - 1e-9) break;
        }
        if (sP < 5)
        {
            r.Avisos.Add($"Estribos: com ø{N(phiEst, "0.#")} o espaçamento nas pontas fica {N(sP, "0.#")} cm — " +
                         (nRP < 6 ? $"usar {nRP + 2} ramos ou aumentar a seção." : "aumentar a seção."));
            sP = Math.Max(sP, 2.5);
        }
        // D70: com a torção pelos dois estribos, o Asw/s final pede a parte da torção que passa à nervura (depende de ø e s)
        if (nerv)
            s.AswFinalPonta = Math.Max(NecFinal(c, r.VdE, xa + 1e-6, nRP, phiEst, sP), NecFinal(c, r.VdD, xb - 1e-6, nRP, phiEst, sP));
        double sV = Math.Min(Math.Min(Alojamento.ArredondarEspacamento(nRV * A(phiEst) / c.AswMinimo), s.SMax), c.EspPadraoVao);
        if (sV < sP && nRV == nRP) sV = sP;
        s.Phi = phiEst; s.SP = sP; s.SV = sV;
        return s;
    }

    /// <summary>Zona das pontas: até onde a cortante pede mais que o espaçamento do vão (das duas pontas, a maior; o template é simétrico).</summary>
    private static void Zonas(ContextoCalculoViga c, Transitoria t, Estribos s)
    {
        var r = c.R; var e = c.ExtremidadeE; var d = c.ExtremidadeD;
        double xa = c.Xa, xb = c.Xb, L = c.L, cobP = c.CobPontas;
        int nRP = c.RamosPonta, nRV = c.RamosVao;
        double capV = nRV * A(s.Phi) / s.SV;
        double xFimE = xa, xIniD = xb;
        foreach (var p in r.Diagrama)
        {
            if (c.RamosNervura > 0 ? AtendeComNervura(c, t, Math.Abs(p.Vd), p.X, nRV, s.Phi, s.SV) : AswTot(c, t, Math.Abs(p.Vd), p.X, nRV) <= capV + 1e-12) continue;
            if (p.X <= (xa + xb) / 2) xFimE = Math.Max(xFimE, p.X); else xIniD = Math.Min(xIniD, p.X);
        }
        s.X0E = (e.TemDente ? e.CompDente : 0) + cobP; s.X0D = (d.TemDente ? d.CompDente : 0) + cobP;
        double zona = Math.Max(Math.Max(xFimE - s.X0E, (L - xIniD) - s.X0D), 0);
        zona = Math.Ceiling(zona / 10 - 1e-9) * 10;
        double zonaPad = c.ZonaPadrao;
        if (zona > 0 || zonaPad > 0) zona = Math.Max(zona, zonaPad);
        if (s.SV <= s.SP + 1e-9 && nRV == nRP) zona = 0;   // um espaçamento só (com ramos diferentes a zona das pontas fica)
        s.Zona = zona;
        r.EstBitola = s.Phi; r.EspPonta = s.SP; r.EspVao = s.SV; r.ZonaPonta = zona;
        c.BitolaEstribo = s.Phi; c.EspPonta = s.SP;
    }

    private static void Memoria(ContextoCalculoViga c, Transitoria t, Estribos s)
    {
        var r = c.R;
        double dV = c.AlturaUtil, dV1 = c.AlturaUtilPeca, xa = c.Xa, bw = r.Bw, capa = c.Capa, fywd = c.Fywd;
        double phiEst = s.Phi, sP = s.SP, sV = s.SV, zona = s.Zona;
        int nRP = c.RamosPonta, nRV = c.RamosVao;
        double vdMax = Math.Max(r.VdE, r.VdD);
        bool torcao = c.SecaoTorcao != null;
        var m5 = new PassoMemoria { Titulo = "5. Cisalhamento no ELU — estribos verticais, modelo I (NBR 6118, 17.4.2.2)" };
        if (c.DoPoligono)
            m5.Linhas.Add($"bw = {N(bw, "0.0")} cm: a menor largura do polígono entre a linha neutra (x = {N(r.XLn, "0.0")} cm do topo) " +
                          "e a armadura tracionada.");
        m5.Linhas.Add($"d = {N(dV, "0.0")} cm; αv2 = 1 − fck/250 = {N(c.Alfav2, "0.000")}; VRd2 = 0,27·αv2·fcd·b·d = {N(r.VRd2, "0.0")} kN; " +
                      $"Vd,máx = {N(vdMax, "0.0")} kN (Vd/VRd2 = {N(r.VdSobreVRd2, "0.00")}).");
        m5.Linhas.Add($"Vc = Vc0 = 0,6·fctd·b·d = 0,6·{N(c.Fctd * 10, "0.000")}·{N(bw, "0.#")}·{N(dV, "0.0")}/10 = {N(r.Vc, "0.0")} kN " +
                      "(flexão simples, 17.4.2.2 b).");
        bool comNervura = c.CapaSecao != null && c.CapaSecao.ComNervura;
        if (capa > 0)
            m5.Linhas.Add($"2º estágio: d = d da peça {N(dV1, "0.0")} + capa {N(capa, "0.#")} = {N(dV, "0.0")} cm com todas as cargas" +
                          // D70 (decisão do engenheiro, 03/12/2026: "cortante, isso aí vale o da seção inteira")
                          (comNervura ? $" (cortante pela seção inteira: d com o 2º estágio todo, h,laje {N(c.CapaSecao.HLaje, "0.#")} + e,laje " +
                                        $"{N(c.CapaSecao.Espessura, "0.#")} cm)" : "") + ". " +
                          "Fase transitória (capa fresca, peça sozinha): " +
                          $"g = PP {N(r.G1, "0.00")} + capa {N(r.GCapa, "0.00")} + laje {N(t.G - r.G1 - r.GCapa, "0.00")} = {N(t.G, "0.00")} kN/m → " +
                          $"Vd = {N(t.VdMax, "0.0")} kN; d = {N(dV1, "0.0")} cm, " +
                          $"VRd2 = {N(t.VRd2, "0.0")} kN, Vc = {N(t.Vc, "0.0")} kN, Asw/s = {N(AswTrans(c, t, xa + 1e-6, nRP) * 100, "0.00")} cm²/m na ponta. " +
                          "Os estribos atendem às duas fases.");
        double rhoMin = Cisalhamento.TaxaMinima(c.Fctm, c.Fywk);
        m5.Linhas.Add($"Asw/s = (Vsd − Vc)/(0,9·d·fywd), fywd = {N(fywd * 10, "0")} MPa; mínimo ρsw = 0,2·fctm/fywk = {N(rhoMin * 100, "0.000")} % × " +
                      $"bw,méd {N(c.BwMinimo, "0.0")} cm (a largura média da alma ao longo de d, 17.4.1.1.1) → {N(c.AswMinimo * 100, "0.00")} cm²/m.");
        if (c.FdAbaPorCm > 0)
            m5.Linhas.Add($"Suspensão da carga da aba no trecho dela (18.3.6): Fd = {N(c.FdAbaPorCm * 100, "0.0")} kN/m ÷ fywd = " +
                          $"{N(r.AsSuspAba, "0.00")} cm²/m, " +
                          "somada aos estribos da alma (a favor da segurança: sem contar o ramo do estribo da aba na face oposta).");
        double susp = c.SuspensaoAbaEm(xa + 1e-6);
        int nN = c.RamosNervura;
        if (nN > 0)
        {
            // D70 (03/12/2026): o estribo da nervura estreita e onde cada estribo conta
            var en = c.EstriboNervura;
            // D70 (03/12/2026): bitola e espaçamento próprios (parâmetros) ou os do estribo da peça
            string proprio = NervuraComoAPeca(c) ? "com a bitola e os espaçamentos dele"
                : (en.BitolaPropria ? $"com bitola própria øn = {N(en.Bitola, "0.#")}" : "com a bitola dele") +
                  (en.Espacamento > 0 ? $" e espaçamento próprio sn = {N(en.Espacamento, "0.#")} cm" : " e os espaçamentos dele");
            m5.Linhas.Add($"Estribo da nervura: b,2ºestágio = {N(en.BNervura, "0.#")} cm < b − 2·cobrimento = {N(en.LarguraPeca, "0.#")} cm — o estribo " +
                          "da peça não cabe na nervura: fecha no topo da peça (h − cobrimento), e a nervura leva estribo próprio, fechado, " +
                          $"{N(en.Largura, "0.#")} × {N(en.Altura, "0.#")} cm (medidas externas), do fundo da peça ao topo do 2º estágio, por dentro do " +
                          $"estribo da peça, {proprio} ({nN} ramos por posição)." +
                          (en.LimitadoPelaAlma ? $" Seção poligonal: a alma ({N(en.LarguraAlma, "0.#")} cm) é mais estreita que a nervura — o estribo passa por " +
                                                 "dentro das peças da alma (bw − 2·cobrimento − 2·øt)." : ""));
            m5.Linhas.Add("Onde cada estribo conta: na fase final (seção composta, d com o 2º estágio inteiro) o estribo da nervura fecha em volta das " +
                          "barras de baixo (banzo tracionado) e da mesa (banzo comprimido) — ancorado nos dois banzos da treliça, os 2 ramos dele somam " +
                          $"aos {nRP} da peça: Asw/s = {FormulaFinal(c, nRP)}. Na fase transitória (peça sozinha, capa fresca) a parte de cima dele " +
                          $"ainda está fora do concreto e ele não fecha no banzo comprimido da peça: conta só o estribo da peça, {nRP}·A(ø)/s.");
            double tFin = TemFinal(c, nRP, phiEst, sP), tPeca = nRP * A(phiEst) / sP;
            m5.Linhas.AddRange(ComposicaoNaPonta(c, t, nRP));
            m5.Linhas.Add($"Na ponta: fase final Asw/s = {N(s.AswFinalPonta * 100, "0.00")} cm²/m" +
                          (capa > 0 ? $"; fase transitória {N(s.AswTransPonta * 100, "0.00")} cm²/m" : "") +
                          $" → ø{N(phiEst, "0.#")} c/{N(sP, "0.#")}" +
                          (NervuraComoAPeca(c) ? "" : $" e a nervura ø{N(c.BitolaNervura(phiEst), "0.#")} c/{N(c.EspacamentoNervura(sP), "0.#")}") +
                          $": peça + nervura {FormulaFinal(c, nRP)} = {N(tFin * 100, "0.00")} cm²/m; " +
                          $"só a peça {nRP}·A(ø)/s = {N(tPeca * 100, "0.00")} cm²/m.");
            m5.Linhas.Add($"No vão: ø{N(phiEst, "0.#")} c/{N(sV, "0.#")} (peça {nRV} ramos = {N(nRV * A(phiEst) / sV * 100, "0.00")} cm²/m, o mínimo da peça " +
                          $"sozinha; + nervura {nN} = {N(TemFinal(c, nRV, phiEst, sV) * 100, "0.00")} cm²/m na seção composta); " +
                          $"s,máx = {(s.Rigoroso ? "0,3d ≤ 20 cm" : "0,6d ≤ 30 cm")} = {N(s.SMax, "0.#")} cm (18.3.3.2)" +
                          (zona > 0 ? $"; zona das pontas: {N(zona, "0")} cm a partir da face do dente (ou da ponta)." : "."));
        }
        else
        {
            m5.Linhas.AddRange(ComposicaoNaPonta(c, t, nRP));
            m5.Linhas.Add($"Na ponta: Asw/s,nec = {N(s.AswPonta * 100, "0.00")} cm²/m" +
                          $" → ø{N(phiEst, "0.#")} c/{N(sP, "0.#")} ({nRP} ramos: As,sw = {nRP}·A(ø)/s = {nRP} × {N(A(phiEst), "0.000")}/{N(sP, "0.#")} × 100 = " +
                          $"{N(nRP * A(phiEst) / sP * 100, "0.00")} cm²/m ≥ {N(s.AswPonta * 100, "0.00")}).");
            m5.Linhas.Add($"No vão: ø{N(phiEst, "0.#")} c/{N(sV, "0.#")} ({nRV} ramos = {N(nRV * A(phiEst) / sV * 100, "0.00")} cm²/m); " +
                          $"s,máx = {(s.Rigoroso ? "0,3d ≤ 20 cm" : "0,6d ≤ 30 cm")} = {N(s.SMax, "0.#")} cm (18.3.3.2)" +
                          (zona > 0 ? $"; zona das pontas: {N(zona, "0")} cm a partir da face do dente (ou da ponta)." : "."));
        }
        if (capa > 0)
            m5.Linhas.Add("Com a capa, a interface viga–capa (passo 11) pode apertar o espaçamento dos estribos; o valor final é o do passo 11 e do resumo da armadura.");
        m5.Linhas.Add($"O padrão do escritório é o mínimo: espaçamentos até {N(c.EspPadraoPonta, "0.#")} (pontas) e {N(c.EspPadraoVao, "0.#")} cm (vão), " +
                      $"bitola a partir de ø{N(c.BitolaEstriboPadrao, "0.#")}.");
        r.Memoria.Add(m5);
        // para a janela: VRd3 dos estribos propostos, zona das pontas e decalagem aℓ (modelo I)
        // D70: na seção composta, o estribo da nervura soma (nN = 0 sem ele)
        r.VRd3Ponta = Cisalhamento.VRd3(r.Vc, TemFinal(c, nRP, phiEst, sP), dV, fywd);
        r.VRd3Vao = Cisalhamento.VRd3(r.Vc, TemFinal(c, nRV, phiEst, sV), dV, fywd);
        r.XZonaE = zona > 0 ? s.X0E + zona : c.L / 2; r.XZonaD = zona > 0 ? c.L - s.X0D - zona : c.L / 2;
        r.Al = Cisalhamento.Decalagem(vdMax, r.Vc, dV);
        m5.Linhas.Add($"VRd3 = Vc + Vsw: pontas {N(r.VRd3Ponta, "0.0")} kN, vão {N(r.VRd3Vao, "0.0")} kN. " +
                      $"Decalagem do diagrama de Md: aℓ = {N(r.Al, "0.0")} cm (17.4.2.2 c).");
    }

    /// <summary>
    /// A composição do Asw/s da ponta, passo a passo (D71; o texto de antes somava as parcelas, mas a conta é outra): na ponta que governa,
    /// cortante (Vd − Vc)/(0,9·d·fywd) + torção n·A90, depois o mínimo ρsw·bw (vale o maior) e, por fim, a suspensão da aba somada — as mesmas
    /// funções de <see cref="AswFinal"/> e <see cref="AswTrans"/>.
    /// </summary>
    private static IEnumerable<string> ComposicaoNaPonta(ContextoCalculoViga c, Transitoria t, int n)
    {
        var r = c.R;
        double xe = c.Xa + 1e-6, xd = c.Xb - 1e-6;
        bool esq = AswTot(c, t, r.VdE, xe, n) >= AswTot(c, t, r.VdD, xd, n);
        double x = esq ? xe : xd, vd = esq ? r.VdE : r.VdD;
        double fin = AswFinal(c, vd, x, n), tr = AswTrans(c, t, x, n);
        bool final = fin >= tr;
        double d = final ? c.AlturaUtil : c.AlturaUtilPeca, vc = final ? r.Vc : t.Vc, v = final ? vd : Vd1(c, t, x);
        double cort = Cisalhamento.AswPorCortante(v, vc, d, c.Fywd), tor = n * c.As90Em(x), susp = c.SuspensaoAbaEm(x);
        double soma = cort + tor, base_ = Cisalhamento.EstribosNecessarios(c.AswMinimo, cort, tor, 0);
        string lado = esq ? "esquerda" : "direita";
        var l = new List<string>
        {
            $"Na ponta que governa ({lado}{(c.Capa > 0 ? (final ? ", fase final com a capa" : ", fase transitória, peça sozinha") : "")}), passo a passo:",
            $"  → cortante: Asw,V/s = máx(0; Vd − Vc)/(0,9·d·fywd) = máx(0; {N(v, "0.0")} − {N(vc, "0.0")})/(0,9 × {N(d, "0.0")} × {N(c.Fywd * 10, "0")}/10) × 100 = {N(cort * 100, "0.00")} cm²/m" +
            (v <= vc ? " (Vd ≤ Vc: o concreto resiste sozinho)" : "") + ";",
        };
        if (tor > 0) l.Add($"  → torção: {n} ramos × A90/s = {n} × {N(c.As90Em(x) * 100, "0.00")} = {N(tor * 100, "0.00")} cm²/m (A90 do passo 10, por ramo);");
        l.Add($"  → cortante{(tor > 0 ? " + torção" : "")} = {N(soma * 100, "0.00")} cm²/m; mínimo ρsw·bw,méd = {N(c.AswMinimo * 100, "0.00")} cm²/m (17.4.1.1.1) → vale o maior: {N(base_ * 100, "0.00")} cm²/m;");
        if (susp > 0) l.Add($"  → + suspensão da aba (18.3.6), somada fora do mínimo: {N(base_ * 100, "0.00")} + {N(susp * 100, "0.00")} = {N((base_ + susp) * 100, "0.00")} cm²/m;");
        l.Add($"  → Asw/s,nec na ponta = {N(Math.Max(fin, tr) * 100, "0.00")} cm²/m" + (c.Capa > 0 ? $" (o maior entre a fase final, {N(fin * 100, "0.00")}, e a transitória, {N(tr * 100, "0.00")})." : "."));
        return l;
    }

    private static void Verificacoes(ContextoCalculoViga c, Transitoria t, Estribos s)
    {
        var r = c.R;
        double vdMax = Math.Max(r.VdE, r.VdD), phiEst = s.Phi, sP = s.SP, sV = s.SV;
        int nRP = c.RamosPonta;
        bool torcao = c.SecaoTorcao != null;
        var k5 = VL(vdMax, r.VRd2, "0.0");
        r.Verificacoes.Add(K("K5", "Cisalhamento", "Compressão das bielas (VRd2)", $"Vd = {k5.V} kN", $"≤ VRd2 = {k5.L} kN",
            Excede(vdMax, r.VRd2), "NBR 6118, 17.4.2.2", dica: "Aumente a largura (b) ou a altura da viga."));
        if (c.Capa > 0)
        {
            var k47 = VL(t.VdMax, t.VRd2, "0.0");
            r.Verificacoes.Add(K("K47", "Cisalhamento", "Compressão das bielas na fase transitória (peça sozinha, capa fresca)",
                $"Vd = {k47.V} kN", $"≤ VRd2 = {k47.L} kN", Excede(t.VdMax, t.VRd2), "NBR 6118, 17.4.2.2; NBR 9062, 11.3",
                dica: "Aumente a largura da peça ou escore a viga até a capa endurecer."));
        }
        int nN = c.RamosNervura;
        if (nN > 0)
        {
            // D70 (03/12/2026): peça + nervura na fase final; só a peça na transitória
            double tFin = TemFinal(c, nRP, phiEst, sP), tPeca = nRP * A(phiEst) / sP;
            // D70: a torção que passa à nervura tem de caber nela (passo 10)
            bool cabe = TorcaoNaNervura(c, c.Xa + 1e-6, nRP, phiEst, sP).Cabe && TorcaoNaNervura(c, c.Xb - 1e-6, nRP, phiEst, sP).Cabe;
            r.Verificacoes.Add(K("K6", "Cisalhamento",
                (torcao ? "Estribos nas pontas (Asw/s, cortante + torção)" : "Estribos nas pontas (Asw/s)") + ": peça + nervura na seção composta; só a peça na fase transitória",
                $"{N(tFin * 100, "0.00")} cm²/m (peça {nRP} + nervura {nN} ramos); {N(tPeca * 100, "0.00")} cm²/m (peça)",
                $"≥ {N(s.AswFinalPonta * 100, "0.00")}; ≥ {N(s.AswTransPonta * 100, "0.00")} cm²/m",
                Falta(tFin, s.AswFinalPonta) || Falta(tPeca, s.AswTransPonta) || !cabe, torcao ? "NBR 6118, 17.4.2.2 e 17.7.2.3" : "NBR 6118, 17.4.2.2"));
        }
        else
        {
            var k6 = VL(nRP * A(phiEst) / sP * 100, s.AswPonta * 100, "0.00");
            r.Verificacoes.Add(K("K6", "Cisalhamento", torcao ? "Estribos nas pontas (Asw/s, cortante + torção)" : "Estribos nas pontas (Asw/s)",
                $"{k6.V} cm²/m" + (nRP != 2 ? $" ({nRP} ramos)" : ""),
                $"≥ {k6.L} cm²/m", Falta(nRP * A(phiEst) / sP, s.AswPonta),
                torcao ? "NBR 6118, 17.4.2.2 e 17.7.2.3" : "NBR 6118, 17.4.2.2"));
        }
        var k7 = VL(Math.Max(sP, sV), s.SMax, "0.#");
        r.Verificacoes.Add(K("K7", "Cisalhamento", "Espaçamento máximo dos estribos com o Vd", $"{k7.V} cm",
            $"≤ {k7.L} cm ({(s.Rigoroso ? "Vd > 0,67·VRd2" : "Vd ≤ 0,67·VRd2")})", Excede(Math.Max(sP, sV), s.SMax), "NBR 6118, 18.3.3.2"));
    }

    /// <summary>
    /// Estribos na seção x da peça protendida — a conta ÚNICA da KP27 e do campo de tensões (D73 + D74): o necessário pela regra do K6
    /// (<see cref="Cisalhamento.EstribosNecessarios"/>: máx(mínimo; cortante + torção n·A90) + suspensão da aba, + a parte da torção que passa ao
    /// estribo da nervura) com as parcelas do cálculo da protensão em x (<paramref name="aswCortante"/> = (VSd − Vc)/(0,9·d·fywd), Vc com M0 e o
    /// MSd,máx do semitramo; <paramref name="aswMinimo"/> = ρsw·bw), e o adotado: n ramos da peça ø<paramref name="phi"/> c/<paramref name="s"/>
    /// + o estribo da nervura na seção composta (D70). Tudo em cm²/cm; Cabe = a torção que passa à nervura cabe nela.
    /// </summary>
    internal static (double Tem, double Nec, bool Cabe, double Cortante, double Minimo, double Torcao, double Suspensao, double Extra)
        EstribosComProtensaoEm(ContextoCalculoViga c, double aswCortante, double aswMinimo, double x, int n, double phi, double s)
    {
        // D70: o estribo da nervura soma na seção composta (RamosNervura = 0 sem ele), com a torção pelos dois estribos (passo 10)
        double tem = TemFinal(c, n, phi, s);
        var tn = c.RamosNervura > 0 ? TorcaoNaNervura(c, x, n, phi, s) : (Extra: 0.0, Falta: 0.0, Cabe: true);
        double tor = n * c.As90Em(x), susp = c.SuspensaoAbaEm(x), extra = tn.Cabe ? tn.Extra : 0;
        double nec = Cisalhamento.EstribosNecessarios(aswMinimo, aswCortante, tor, susp) + extra;
        return (tem, nec, tn.Cabe, aswCortante, aswMinimo, tor, susp, extra);
    }

    /// <summary>
    /// Estribos na seção x do concreto armado (K6, zonas e o campo de tensões da D74): o Asw/s necessário e o que os estribos ø<paramref name="phi"/>
    /// c/<paramref name="s"/> com n ramos dão, nas duas fases — final (cortante <paramref name="vd"/> + torção + suspensão, mínimo; peça + nervura) e
    /// transitória (peça sozinha, capa fresca; 0 sem capa). As mesmas funções da escolha dos estribos (<see cref="AtendeComNervura"/>). cm²/cm.
    /// </summary>
    internal static (double NecFinal, double TemFinal, double NecTrans, double TemTrans) EstribosEm(ContextoCalculoViga c, double vd, double x, int n, double phi, double s)
    {
        var t = c.TransitoriaCortante;
        var tn = c.RamosNervura > 0 ? TorcaoNaNervura(c, x, n, phi, s) : (Extra: 0.0, Falta: 0.0, Cabe: true);
        double necF = AswFinal(c, vd, x, n) + (tn.Cabe ? tn.Extra : double.PositiveInfinity);
        double necT = t == null ? 0 : AswTrans(c, t, x, n);
        return (necF, TemFinal(c, n, phi, s), necT, n * A(phi) / s);
    }

    /// <summary>Os estribos adotados em x (a proposta final): ramos e espaçamento da zona das pontas ou do vão (a mesma regra da KP27).</summary>
    internal static (int Ramos, double Esp) EstriboAdotadoEm(ResultadoCalculoViga r, double x) =>
        r.ZonaPonta > 0 && (x <= r.XZonaE || x >= r.XZonaD) ? (r.RamosPonta, r.EspPonta) : (r.RamosVao, r.EspVao);

    /// <summary>
    /// Estribos propostos (concreto armado, Vc sem a protensão) contra o Asw/s da protensão (Vc com M0 e o hiperestático). D73: a MESMA regra
    /// do K6, com os ramos da zona (pontas ou vão) e o estribo da nervura como no K6/K15; o Td é o da seção x, o mesmo do passo 5. A conta é a
    /// de <see cref="EstribosComProtensaoEm"/>, a mesma do campo de tensões (D74).
    /// </summary>
    private static void ComProtensao(ContextoCalculoViga c, Estribos s)
    {
        var rp = c.ProtensaoFinal; var r = c.R;
        if (rp == null || rp.Modelos.Count == 0) return;
        double xa = c.Xa, xb = c.Xb;
        double pior = double.PositiveInfinity, xPior = xa, tem = 0, nec = 0;
        int nPior = c.RamosPonta;
        (double Cort, double Min, double Tor, double Susp, double Extra) parc = default;
        // D73 (A3.4): entre os apoios e fora do dente — da face do recorte para dentro (no dente vale o passo 7)
        double x0 = Math.Max(xa, c.ExtremidadeE.TemDente ? c.ExtremidadeE.CompDente : 0), x1 = Math.Min(xb, c.L - (c.ExtremidadeD.TemDente ? c.ExtremidadeD.CompDente : 0));
        foreach (double xx in rp.Modelos[0].X.Where(q => q >= x0 - 1e-6 && q <= x1 + 1e-6))
        {
            // os ramos e o espaçamento da zona em x (a proposta, EstriboAdotadoEm); o modelo de ligação que pede mais nesta seção
            var (n, sx) = EstriboAdotadoEm(r, xx);
            var q = rp.Modelos.Select(m => { var (cort, min) = ResultadoProtensao.AswParcelasDe(m, xx); return EstribosComProtensaoEm(c, cort, min, xx, n, s.Phi, sx); })
                .OrderByDescending(p => p.Nec).First();
            double t = q.Tem * 100, nn = q.Nec * 100;
            double razao = q.Cabe ? t / nn : 0;
            if (nn > 1e-9 && razao < pior) { pior = razao; xPior = xx; tem = t; nec = nn; nPior = n; parc = (q.Cortante, q.Minimo, q.Torcao, q.Suspensao, q.Extra); }
        }
        if (double.IsInfinity(pior)) return;
        string conta = $"máx(mínimo {N(parc.Min * 100, "0.00")}; cortante {N(parc.Cort * 100, "0.00")}" +
                       (parc.Tor > 0 ? $" + torção {nPior}·A90 {N(parc.Tor * 100, "0.00")}" : "") + ")" +
                       (parc.Susp > 0 ? $" + suspensão {N(parc.Susp * 100, "0.00")}" : "") +
                       (parc.Extra > 0 ? $" + torção na nervura {N(parc.Extra * 100, "0.00")}" : "");
        // D73: a tolerância única (o estribo da nervura que não dá conta da torção não atende, razão 0)
        bool atende = pior > 0 && !Falta(tem, nec);
        var kp = VL(tem, nec, "0.00");
        r.Verificacoes.Add(new ResultadoVerificacao
        {
            Codigo = "KP27", Grupo = "Protensão — Cisalhamento",
            Descricao = "Estribos propostos ≥ Asw/s com o efeito da protensão (Vc com M0, + torção e suspensão; a regra do K6)",
            Valor = $"{kp.V} cm²/m (x = {N(xPior, "0")} cm, {nPior} ramos" + (c.RamosNervura > 0 ? $" + nervura {c.RamosNervura}" : "") + ")",
            Limite = $"≥ {kp.L} cm²/m = {conta}", Referencia = "NBR 6118, 17.4.1.1.1, 17.4.2.2 e 17.7.2.3",
            Situacao = atende ? SituacaoVerificacao.Ok : SituacaoVerificacao.NaoAtende, Dica = atende ? "" : "Aumente os estribos.",
            Solicitacao = $"Vd = {N(rp.Modelos.Max(m => ResultadoProtensao.Valor(m.X, m.VSd, xPior)), "0.0")} kN (x = {N(xPior, "0")} cm)",
            Uso = 1 / pior,   // necessário / proposto (D71: cor de atenção)
        });
    }
}
