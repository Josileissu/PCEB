using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// ELU de flexão (17.2.2): camadas com o pré-alongamento de cada grupo e o limite de ancoragem (9.4.5.3); armadura passiva necessária.
internal sealed partial class CalculoModeloProtensao
{
    private const int NF = 180, FS = 4;   // fatias da zona comprimida; passo das estações com o ELU resolvido (as outras interpolam)
    private const double epu = 0.035;
    private readonly LeiConcreto lawB, lawL;
    private readonly double ys, csSup, csCapa, AsMax;
    private List<(double G, double Q, double H)> combos;
    private double[] MSd, MSdNeg, MRd, MRdC, AsNec, MRdN, AsNecN;
    private Flex[] flexAt, flexN;
    private Flex fMid;
    private double Mmin;
    private SortedSet<int> stIdx;
    private int iAs;
    private bool temNeg;

    internal sealed class Flex
    {
        public double MRd, X, Xd, SigP, DEff, FLaje;
        /// <summary>Tensão de cada camada no estado último (MPa): cordoalhas por grupo e a passiva no fim.</summary>
        public double[] SigCamadas;
    }

    private double SigPs(double eps) => AcoProtensao.Tensao(eps, Ep, fpyd, fptd, epu);

    private double SigSs(double eps) => Math.Max(-fyd, Math.Min(fyd, Es * eps));

    /// <summary>
    /// Estado último na estação i: seção final (com a capa) ou só a pré-moldada, com a passiva do template ou asOv, momento positivo ou negativo.
    /// </summary>
    private Flex Flexao(int i, bool final, double? asOv, bool neg, DetalheFlexao det = null)
    {
        double AsU = asOv ?? (neg ? pas.AsSup : pas.As);
        double Htop = final ? C.H : S.H;
        Func<double, double> width = final ? (Func<double, double>)(y => y <= S.H ? S.Largura(Math.Min(y, S.H)) : C.LarguraSegundoEstagio(y)) : S.Largura;
        Func<double, LeiConcreto> law = final ? (Func<double, LeiConcreto>)(y => y > S.H + 1e-9 ? lawL : lawB) : (_ => lawB);
        double ecu = law(neg ? 0 : Htop).Ecu;
        double Depth(double yy) => neg ? yy : Htop - yy;
        double Pn = 0.9 * PInf[i], Pen = 0.9 * PeInf[i];
        var lay = new List<(double A, double D, bool P, double Cap, double Ep0)>();
        for (int g = 0; g < ng; g++)
        {
            var gr = gs[g]; double si = sInf[g][i], yy = gr.Y;
                double cap = AcoProtensao.TensaoAncorada(gr.Aderente(x[i]), gr.Lbpt, gr.Lbp28, si, fpyd);
            double epR = 0.9 * si / Ep + (Pn / A + Pen * (S.Yc - yy) / I) / Ecs;
            lay.Add((gr.Ap, Depth(yy), true, cap, epR));
        }
        // negativo na seção final com capa (D73, A2.4): a armadura é a da capa, a csCapa do topo do 2º estágio; sem capa, o porta-estribo da peça
        if (AsU > 0) lay.Add((AsU, neg ? (final && comp ? C.H - csCapa : S.H - csSup) : Htop - ys, false, 0, 0));
        double dmax = lay.Max(l => l.D), x23 = ecu / (ecu + 0.010) * dmax;
        (double F, double M, double SigP, double CcL, double Cc, double Mc) Estado(double xn)
        {
            double kap = xn < x23 ? 0.010 / (dmax - xn) : ecu / xn;
            double xc = Math.Min(xn, Htop), dz = xc / NF, Cc = 0, Mc = 0, CcL = 0;
            for (int f = 0; f < NF; f++)
            {
                double z = (f + 0.5) * dz, y = neg ? z : Htop - z;
                double fc = law(y).Sigma(kap * (xn - z)) * width(y) * dz;
                Cc += fc; Mc += fc * z;
                if (y > S.H) CcL += fc;
            }
            double T = 0, MT = 0, sigP = double.NaN, pd = double.NegativeInfinity;
            foreach (var l in lay)
            {
                double s = l.P ? Math.Min(l.Cap, SigPs(l.Ep0 + kap * (l.D - xn))) : SigSs(kap * (l.D - xn));
                T += l.A * s; MT += l.A * s * l.D;
                if (l.P && l.D > pd) { sigP = s; pd = l.D; }
            }
            return (Cc - T, MT - Mc, sigP, CcL, Cc, Mc);
        }
        double lo = 1e-3 * Htop, hi = Htop, xnS;
        if (Estado(hi).F < 0) xnS = hi;
        else if (Estado(lo).F > 0) xnS = lo;
        else { for (int it = 0; it < 55; it++) { double md = 0.5 * (lo + hi); if (Estado(md).F > 0) hi = md; else lo = md; } xnS = 0.5 * (lo + hi); }
        var sS = Estado(xnS);
        // tensão de cada camada no estado último (MPa): as cordoalhas na ordem dos grupos e, por último, a passiva (se houver)
        double kapS = xnS < x23 ? 0.010 / (dmax - xnS) : ecu / xnS;
        var sigCam = lay.Select(l => 10 * (l.P ? Math.Min(l.Cap, SigPs(l.Ep0 + kapS * (l.D - xnS))) : SigSs(kapS * (l.D - xnS)))).ToArray();
        double num = 0, den = 0;
        foreach (var l in lay) { if (l.D <= Htop / 2 && l.P && lay.Count > 1) continue; double ff = l.P ? fpyd : fyd; num += l.A * ff * l.D; den += l.A * ff; }
        if (!(den > 0)) foreach (var l in lay) { double ff = l.P ? fpyd : fyd; num += l.A * ff * l.D; den += l.A * ff; }
        double dEff = num / den;
        if (det != null)
        {
            // o estado último desta estação para o passo a passo (D71): as mesmas grandezas de Estado(xnS)
            det.X = xnS; det.Kappa = kapS; det.Ecu = ecu; det.DMax = dmax; det.X23 = x23; det.Htop = Htop; det.Dominio2 = xnS < x23;
            det.MRd = sS.M; det.Cc = sS.Cc; det.Mc = sS.Mc; det.DEff = dEff;
            int k = 0;
            foreach (var l in lay)
            {
                double epsF = kapS * (l.D - xnS);
                det.Camadas.Add(new CamadaFlexao
                {
                    Nome = l.P ? $"grupo {gs[k].Linha}" : "As passiva", Protensao = l.P, A = l.A, D = l.D, EpsPre = l.Ep0, EpsFlexao = epsF,
                    Sigma = l.P ? Math.Min(l.Cap, SigPs(l.Ep0 + epsF)) : SigSs(epsF), Cap = l.Cap,
                });
                if (l.P) k++;
            }
        }
        return new Flex { MRd = sS.M, X = xnS, Xd = xnS / dEff, SigP = sS.SigP, DEff = dEff, FLaje = sS.CcL, SigCamadas = sigCam };
    }

    private void MomentosDeCalculo()
    {
        // ELU: γg ou 1,0 nas permanentes; γq ou 0 na variável; γp = 1,2 ou 0,9 no hiperestático (Tabela 11.1; o isostático está na resistência)
        combos = new List<(double G, double Q, double H)>();
        foreach (double fg in new[] { k.GamaG, 1.0 }) foreach (double fq in new[] { k.GamaQ, 0.0 }) foreach (double fh in new[] { 1.2, 0.9 }) combos.Add((fg, fq, fh));
        MSd = new double[n]; MSdNeg = new double[n];
        m.Contas.CombinacaoMSd = new (double G, double Q, double H)[n];
        for (int i = 0; i < n; i++)
        {
            double up = double.NegativeInfinity, dn = 0;
            foreach (var (fg, fq, fh) in combos)
            {
                double G = fg * (Mg1[i] + MgL[i] + Mg2[i]) + fh * Mhi[i];
                double cand = G + fq * Math.Max(Mq[i], 0);
                if (cand > up) m.Contas.CombinacaoMSd[i] = (fg, fq, fh);   // a combinação que dá o MSd (passo a passo, D71)
                up = Math.Max(up, cand);
                dn = Math.Min(dn, G + fq * Math.Min(Mq[i], 0));
            }
            MSd[i] = up; MSdNeg[i] = dn;
        }
    }

    /// <summary>Resolve o ELU de FS em FS estações e interpola o MRd nas outras (que ficam com o estado da resolvida mais próxima).</summary>
    private (double[] Out, Flex[] Objs) Amostrar(Func<int, Flex> fn)
    {
        var o = new double[n]; var objs = new Flex[n];
        for (int i = 0; i < n; i += FS) objs[i] = fn(i);
        if (objs[NU] == null) objs[NU] = fn(NU);
        for (int i = 0; i < n; i++)
        {
            int i0 = i / FS * FS, i1 = Math.Min(NU, i0 + FS);
            if (i == i0) { o[i] = objs[i0].MRd; continue; }
            double t = (double)(i - i0) / (i1 - i0);
            o[i] = objs[i0].MRd + (objs[i1].MRd - objs[i0].MRd) * t;
            objs[i] = objs[t < 0.5 ? i0 : i1];
        }
        return (o, objs);
    }

    private double MsdCons(int i) => ep.GamaGConstrucao * (Mg1[i] + MgL[i]) + ep.GamaQConstrucao * Mqc[i];   // antes da ligação: sem hiperestático (D69)

    private void FlexaoElu()
    {
        m.Contas.PassoFlexao = FS;
        (MRd, flexAt) = Amostrar(i => { var d = new DetalheFlexao(); m.Contas.Flexao[i] = d; return Flexao(i, true, null, false, d); });
        fMid = flexAt[iMid];
        Mmin = 0.8 * C.WiB * fctksup;
        if (comp && !esc)
        {
            MRdC = Amostrar(i => Flexao(i, false, null, false)).Out;
            m.MRdConstrucao = MRdC.Select(q => q / 100).ToArray(); m.MSdConstrucao = Enumerable.Range(0, n).Select(i => MsdCons(i) / 100).ToArray();
        }
        stIdx = new SortedSet<int>(); for (int i = 0; i <= NU; i += 20) stIdx.Add(i); stIdx.Add(NU); stIdx.Add(ia); stIdx.Add(ib); stIdx.Add(iMid);
        var smp = stIdx.Select(i => (I: i, F: AsReq(i, true, MSd[i], false), C: comp && !esc ? AsReq(i, false, MsdCons(i), false) : 0)).ToList();
        double asMinMid = AsReq(iMid, true, Mmin, false);
        double[] AsNecFin = new double[n], AsNecCons = new double[n]; AsNec = new double[n];
        Interpolar(smp.Select(s => (s.I, s.F)).ToList(), AsNecFin);
        Interpolar(smp.Select(s => (s.I, s.C)).ToList(), AsNecCons);
        for (int i = 0; i < n; i++) AsNec[i] = Math.Max(Math.Max(AsNecFin[i], AsNecCons[i]), i == iMid ? asMinMid : 0);
        iAs = ArgMax(AsNec);
    }

    // armadura passiva necessária no ELU (mesma posição da As do template), secante com salvaguarda por bissecção
    private double AsReq(int i, bool final, double Mt, bool neg)
    {
        if (!(Mt > 0) || Flexao(i, final, 0, neg).MRd >= Mt) return 0;
        if (Flexao(i, final, AsMax, neg).MRd < Mt) return double.PositiveInfinity;
        double a0 = 0, m0 = Flexao(i, final, 0, neg).MRd, a1 = Math.Min(AsMax, (Mt - m0) / (fyd * 0.85 * (final ? C.H : S.H))), lo = 0, hi = AsMax;
        for (int it = 0; it < 12; it++)
        {
            double m1 = Flexao(i, final, a1, neg).MRd;
            if (m1 >= Mt) hi = Math.Min(hi, a1); else lo = Math.Max(lo, a1);
            if (Math.Abs(m1 - Mt) <= 1e-4 * Mt && m1 >= Mt) return a1;
            double dm = m1 - m0;
            double a2 = a1 + (Mt - m1) * (a1 - a0) / (dm != 0 ? dm : 1);
            if (!(a2 > lo && a2 < hi)) a2 = 0.5 * (lo + hi);
            a0 = a1; m0 = m1; a1 = a2;
        }
        return hi;
    }

    private void GuardarFlexao()
    {
        m.MSd = MSd.Select(q => q / 100).ToArray(); m.MSdNeg = MSdNeg.Select(q => q / 100).ToArray(); m.MRd = MRd.Select(q => q / 100).ToArray(); m.AsNec = AsNec;
        m.Xd = flexAt.Select(f => f.Xd).ToArray(); m.DEfetiva = flexAt.Select(f => f.DEff).ToArray(); m.SigmaPd = flexAt.Select(f => f.SigP * 10).ToArray();
        m.SigmaPdCamadas = Enumerable.Range(0, ng).Select(g => flexAt.Select(f => f.SigCamadas != null && g < f.SigCamadas.Length ? f.SigCamadas[g] : double.NaN).ToArray()).ToArray();
        m.SigmaSdPassiva = flexAt.Select(f => f.SigCamadas != null && pas.As > 0 && f.SigCamadas.Length > ng ? f.SigCamadas[ng] : double.NaN).ToArray();
        m.MRdMeioSoAp = Flexao(iMid, true, 0, false).MRd / 100;
        m.Mg1 = Mg1.Select(q => q / 100).ToArray(); m.MgL = MgL.Select(q => q / 100).ToArray(); m.Mg2 = Mg2.Select(q => q / 100).ToArray(); m.Mq = Mq.Select(q => q / 100).ToArray();
        {
            double piIni = Enumerable.Range(0, ng).Sum(g => Af[g][iMid] * gs[g].SigmaPi * MPa);
            m.PerdaTotalPctMeio = piIni > 0 ? 100 * (1 - PInf[iMid] / piIni) : 0;
            int iw = -1; double w = double.PositiveInfinity;
            for (int i = 0; i < n; i++) if (MSd[i] > 1e-6 * Math.Max(1, MSd.Max()) && MRd[i] / MSd[i] < w) { w = MRd[i] / MSd[i]; iw = i; }
            m.MRdSobreMSdMin = iw >= 0 ? w : double.PositiveInfinity; m.XMRdSobreMSdMin = iw >= 0 ? x[iw] : double.NaN;
        }
        {
            // compressão que cai na capa no estado último, na seção do maior MSd (para a interface, NBR 9062 6.3.3)
            int iFl = ArgMax(MSd);
            m.ForcaCapaElu = comp ? flexAt[iFl].FLaje : 0; m.XForcaCapaElu = x[iFl]; m.MSdCapaElu = Math.Max(0, MSd[iFl]) / 100;
        }
        m.MRdMeio = fMid.MRd / 100; m.XdMeio = fMid.Xd; m.SigmaPdMeio = fMid.SigP * 10; m.MdMin = Mmin / 100;
    }

    /// <summary>
    /// Momento negativo (só quando as cargas o produzem). D73, complemento f (decisão do engenheiro de 03/12/2026): o trecho de apoio — da
    /// ponta da peça ao eixo do apoio, onde o modelo tem o apoio — é um balancinho carregado (Md = −pd·a²/2 no eixo, p. ex. −0,16 kN·m com
    /// a = 10 cm): é físico, mas fica na região do apoio e NÃO gera as verificações do negativo (KP23, KP24, KP32) nem a negativa da ligação.
    /// Elas só saem com momento negativo entre os apoios (ligação semirrígida) ou num balanço de verdade (<see cref="BalancoDeVerdade"/>).
    /// Os esforços (MSdNeg) não mudam.
    /// </summary>
    private void MomentoNegativo()
    {
        double refM = Math.Max(MSd.Max(), 1), tol = 1e-6 * refM;
        bool ligacao = Enumerable.Range(0, n).Any(i => x[i] > xa + 1e-6 && x[i] < xb - 1e-6 && MSdNeg[i] < -tol);
        bool balE = BalancoDeVerdade(xa), balD = BalancoDeVerdade(L - xb);
        bool Conta(int i) => MSdNeg[i] < -tol && (ligacao || (x[i] <= xa + 1e-6 && balE) || (x[i] >= xb - 1e-6 && balD));
        temNeg = Enumerable.Range(0, n).Any(Conta);
        // o momento do trecho de apoio que ficou de fora (para a memória)
        m.MdNegApoioDesprezado = temNeg ? 0 : MSdNeg.DefaultIfEmpty(0).Min() / 100;
        if (temNeg)
        {
            AsNecN = new double[n];
            Interpolar(stIdx.Select(i => (i, AsReq(i, true, -MSdNeg[i], true))).ToList(), AsNecN);
            // D73 (A2.4): com capa, a negativa da ligação vai na capa — o MRd e a ductilidade saem com a área necessária nela (a proposta), não com o
            // porta-estribo da peça; sem capa, com a superior da peça, como antes
            (MRdN, flexN) = comp ? Amostrar(i => Flexao(i, true, double.IsInfinity(AsNecN[i]) ? AsMax : AsNecN[i], true)) : Amostrar(i => Flexao(i, true, null, true));
            m.MRdNeg = MRdN.Select(q => q / 100).ToArray(); m.AsNecNeg = AsNecN;
            m.DNegativaCapa = comp ? C.H - csCapa : 0;
        }
    }

    /// <summary>
    /// Balanço de verdade (D73, complemento f): o trecho além do eixo do apoio mais longo que a altura da peça (a &gt; h). Até h é o trecho de
    /// apoio da ponta (a distância ao eixo do apoio, o mesmo critério das flechas: "as pontas além dos apoios não são balanços").
    /// </summary>
    internal bool BalancoDeVerdade(double a) => a > S.H + 1e-6;
}
