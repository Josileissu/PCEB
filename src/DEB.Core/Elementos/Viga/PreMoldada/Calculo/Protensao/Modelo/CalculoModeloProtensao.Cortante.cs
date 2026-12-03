using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// Cisalhamento (modelo I, 17.4.2.2) com o efeito da protensão no Vc (17.4.2.2 b: M0), reações e ancoragem nos apoios.
internal sealed partial class CalculoModeloProtensao
{
    private double[] VSd, VRd2, Vc, dSh;

    private void CortanteElu()
    {
        bool use08h = pas.As > 0;
        double av2 = Cisalhamento.Alfav2(c.Fck), rhoMin = 0.2 * c.Fctm / c.Fywk;
        VSd = new double[n]; VRd2 = new double[n]; Vc = new double[n]; dSh = new double[n];
        double[] Asw = new double[n], bwArr = new double[n], Vc0s = new double[n], M0s = new double[n];
        // termos para o passo a passo (D71), das mesmas variáveis
        var ct = m.Contas;
        ct.BwMedio = new double[n]; ct.SigmaDescomp = new double[n]; ct.MSdVc = new double[n]; ct.AswCortante = new double[n]; ct.AswMinimo = new double[n];
        ct.NegativoDomina = new bool[n];
        ct.Fctd = fctd; ct.Fcd = lawB.Fcd; ct.Alfav2 = av2; ct.RhoSwMin = rhoMin; ct.Fywd = fywd; ct.W0Base = C.WiB; ct.W0Topo = C.WsB; ct.AlturaTotal = C.H; ct.Usa08h = use08h;
        // D73 (A3.2 da análise crítica): MSd,máx do Vc = o maior MSd do semitramo da estação (NBR 6118, 17.4.2.2 b: "MSd,máx é o momento
        // fletor de cálculo máximo no trecho em análise, que pode ser tomado como o de maior valor no semitramo considerado"), do mesmo sinal
        // que traciona a borda da estação; antes era o MSd da própria estação (perto do apoio MSd → 0 e Vc → 2·Vc0)
        var (posE, posD, negE, negD) = MomentosDoSemitramo();
        for (int i = 0; i < n; i++)
        {
            double dd = use08h ? Math.Max(flexAt[i].DEff, 0.8 * C.H) : flexAt[i].DEff, bmin = LarguraMinima(dd);
            dSh[i] = dd; bwArr[i] = bmin;
            VSd[i] = CortanteDeCalculo(i);
            VRd2[i] = Cisalhamento.VRd2(av2, lawB.Fcd, bmin, dd);
            double vc0 = Cisalhamento.Vc0(fctd, bmin, dd);
            double sigBotP = 0.9 * (PInf[i] / A + PeInf[i] / S.Wi), sigTopP = 0.9 * (PInf[i] / A - PeInf[i] / S.Ws);
            bool negDom = -MSdNeg[i] > MSd[i], esqSemi = x[i] <= (xa + xb) / 2;
            double M0 = Math.Max(0, negDom ? sigTopP * C.WsB : sigBotP * C.WiB);
            double mSemi = negDom ? (esqSemi ? negE : negD) : (esqSemi ? posE : posD);
            Vc[i] = Cisalhamento.VcComProtensao(vc0, M0, mSemi);
            Vc0s[i] = vc0; M0s[i] = M0 / 100;
            double aswV = Cisalhamento.AswPorCortante(VSd[i], Vc[i], dd, fywd), bwMed = LarguraMediaDaAlma(dd, bmin);
            Asw[i] = Math.Max(aswV, rhoMin * bwMed);
            ct.BwMedio[i] = bwMed; ct.SigmaDescomp[i] = negDom ? sigTopP : sigBotP; ct.NegativoDomina[i] = negDom; ct.MSdVc[i] = mSemi;
            ct.AswCortante[i] = aswV; ct.AswMinimo[i] = rhoMin * bwMed;
        }
        // D73 (A3.4): o cisalhamento da viga começa na face do recorte do dente (dentro do dente vale o cálculo do dente, NBR 9062 7.4)
        m.XIniCortante = c.E != null && c.E.TemDente ? c.E.CompDente : 0;
        m.XFimCortante = c.D != null && c.D.TemDente ? L - c.D.CompDente : L;
        int iv = -1; for (int i = 0; i < n; i++) if (NaViga(i) && (iv < 0 || VSd[i] / VRd2[i] > VSd[iv] / VRd2[iv])) iv = i;
        if (iv < 0) iv = 0;
        m.VSdSobreVRd2Max = VSd[iv] / VRd2[iv]; m.XVSdSobreVRd2Max = x[iv];
        m.ReacaoE = Reacao(ia, true); m.ReacaoD = Reacao(ib, false);
        m.VSd = VSd; m.VRd2 = VRd2; m.Vc = Vc; m.Asw = Asw.Select(a => a * 100).ToArray(); m.AlturaUtil = dSh; m.Bw = bwArr;
        m.Vc0 = Vc0s; m.M0 = M0s;
    }

    /// <summary>A estação está fora do dente: entre as faces dos recortes (D73; sem dente, a viga toda).</summary>
    private bool NaViga(int i) => x[i] >= m.XIniCortante - 1e-6 && x[i] <= m.XFimCortante + 1e-6;

    /// <summary>
    /// O maior MSd positivo e o maior |MSd| negativo (kN·cm, ≥ 0) de cada semitramo, entre o eixo do apoio e o meio do vão (17.4.2.2 b). Os
    /// MSd já trazem só o hiperestático da protensão, como pede a norma ("não se consideram os momentos isostáticos de protensão").
    /// </summary>
    private (double PosE, double PosD, double NegE, double NegD) MomentosDoSemitramo()
    {
        double meio = (xa + xb) / 2, posE = 0, posD = 0, negE = 0, negD = 0;
        for (int i = 0; i < n; i++)
        {
            if (x[i] < xa - 1e-6 || x[i] > xb + 1e-6) continue;
            double p = Math.Max(0, MSd[i]), q = Math.Max(0, -MSdNeg[i]);
            if (x[i] <= meio + 1e-6) { posE = Math.Max(posE, p); negE = Math.Max(negE, q); }
            if (x[i] >= meio - 1e-6) { posD = Math.Max(posD, p); negD = Math.Max(negD, q); }
        }
        return (posE, posD, negE, negD);
    }

    /// <summary>Menor largura da seção pré-moldada ao longo da altura útil (cm).</summary>
    private double LarguraMinima(double dd)
    {
        double bmin = double.PositiveInfinity, yTop = S.H, yBot = Math.Max(0, C.H - dd);
        for (int q = 0; q <= 40; q++) { double yy = yBot + (yTop - yBot) * q / 40, w = S.Largura(Math.Min(yy, S.H)); if (w > 0) bmin = Math.Min(bmin, w); }
        return double.IsInfinity(bmin) ? S.BwMin : bmin;
    }

    /// <summary>17.4.1.1.1: a armadura mínima usa a largura média da alma ao longo de d; as mesas (largura &gt; 1,5·mínima) ficam de fora.</summary>
    private double LarguraMediaDaAlma(double dd, double bmin)
    {
        double sW = 0, yb_ = Math.Max(0, C.H - dd), yt_ = S.H; int nW = 0;
        for (int q = 0; q < 40; q++) { double w = S.Largura(yb_ + (yt_ - yb_) * (q + 0.5) / 40); if (w > 0 && w <= 1.5 * bmin) { sW += w; nW++; } }
        return nW > 0 ? sW / nW : bmin;
    }

    /// <summary>Maior |Vd| na estação i (à esquerda e à direita dela), na envoltória do ELU com o hiperestático da protensão.</summary>
    private double CortanteDeCalculo(int i)
    {
        double vMax = 0;
        void EvalV(EsforcosProtensao q, double vh)
        {
            foreach (var (fg, fq, fh) in combos)
            {
                double G = fg * (q.Vg1 + q.VgL + q.Vg2) + fh * vh;
                foreach (double vext in new[] { G + fq * Math.Max(q.Vq, 0), G + fq * Math.Min(q.Vq, 0), G }) vMax = Math.Max(vMax, Math.Abs(vext));
            }
        }
        EvalV(esR[i], Vhi[i]);
        if (i > 0) EvalV(esL[i], Vhi[i]);
        return vMax;
    }

    // reações características: salto do cortante no apoio; hiperestático pelo cortante dele no vão; Rd pela envoltória do ELU
    private (double G, double Q, double H, double Rd) Reacao(int i, bool esq)
    {
        // reação = salto do cortante (forças à esquerda, para cima +): V logo à direita − V logo à esquerda
        bool ponta0 = x[i] <= 1e-6, pontaL = x[i] >= L - 1e-6;
        double G(EsforcosProtensao q) => q.Vg1 + q.VgL + q.Vg2;
        double gg = (pontaL ? 0 : G(esR[i])) - (ponta0 ? 0 : G(esL[i])), qq = (pontaL ? 0 : esR[i].Vq) - (ponta0 ? 0 : esL[i].Vq);
        double hh = esq ? Vhi[Math.Min(n - 1, i + 1)] : -Vhi[Math.Max(0, i - 1)];
        double rd = combos.Max(cb => cb.G * gg + cb.Q * Math.Max(qq, 0) + cb.H * hh);
        return (gg, qq, hh, rd);
    }

    private void Ancoragem() { m.AncoragemE = Ancorar(ia, true); m.AncoragemD = Ancorar(ib, false); }

    // ancoragem nos apoios (18.3.2.4 b): Rst = (aℓ/d)·Vd, descontada a parcela ancorada pelas cordoalhas aderentes
    private (double Rst, double Fp, double AsFalta) Ancorar(int i, bool esq)
    {
        double dd = dSh[i], vv = VSd[i], vc = Vc[i];
        double al = Cisalhamento.Decalagem(vv, vc, dd);
        double rst = Cisalhamento.ForcaNoApoio(al, dd, vv), fp = 0;
        for (int g = 0; g < ng; g++)
        {
            var gr = gs[g]; double sMid = sInf[g][iMid];
            double s = esq ? x[i] - gr.Ini - gr.IsolE : gr.Fim - gr.IsolD - x[i];
            if (s > 0) fp += gr.Ap * Math.Min(sMid * Math.Min(1, s / gr.Lbpt), sMid);
        }
        // D73: a conta única da armadura no apoio (K8, K16 e KP31)
        return (rst, fp, Cisalhamento.AsNoApoio(rst, fp, fyd));
    }
}
