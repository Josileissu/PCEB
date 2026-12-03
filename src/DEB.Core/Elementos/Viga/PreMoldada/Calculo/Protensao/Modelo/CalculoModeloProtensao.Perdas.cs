using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// Força de protensão por grupo ao longo da viga: transferência, perdas imediatas e progressivas, e os hiperestáticos.
internal sealed partial class CalculoModeloProtensao
{
    // por grupo e estação [g][i]: fator de transferência, área efetiva (cm²), perdas e tensões (kN/cm²)
    private double[][] fac, Af, dEE, sP0, sInf, dRet, dFlu, dRel;
    // termos das perdas para o passo a passo (D71): Δσ do sistema do encurtamento, σc,p0g, ψ1000, ψ∞, χ e o denominador
    private double[][] dEESist, scP0g, psi1000Inf, psiInfArr, chiArr, denArr;
    private double[] etaArr;
    private double[] ey, sig1;
    // resultantes por estação: força (kN) e força × excentricidade (kN·cm) no ato (0) e no tempo infinito
    private double[] P0, Pe0, PInf, PeInf, Pi, eRes;
    private double ApTot, apj, ap28;
    // hiperestáticos da protensão (kN·cm, kN)
    private double[] Mhi, Vhi;

    private void ForcasEPerdas()
    {
        fac = new double[ng][]; Af = new double[ng][]; ey = new double[ng];
        for (int g = 0; g < ng; g++)
        {
            ey[g] = S.Yc - gs[g].Y;
            fac[g] = x.Select(gs[g].Fator).ToArray();
            Af[g] = fac[g].Select(f => gs[g].Ap * f).ToArray();
        }
        ApTot = gs.Sum(g => g.Ap);
        sig1 = gs.Select(g => g.Sigma1 * MPa).ToArray();
        dEE = Matriz(ng, n); sP0 = Matriz(ng, n); sInf = Matriz(ng, n);
        dRet = Matriz(ng, n); dFlu = Matriz(ng, n); dRel = Matriz(ng, n);
        dEESist = Matriz(ng, n); scP0g = Matriz(ng, n); psi1000Inf = Matriz(ng, n); psiInfArr = Matriz(ng, n); chiArr = Matriz(ng, n); denArr = Matriz(ng, n);
        etaArr = new double[n];
        P0 = new double[n]; Pe0 = new double[n]; PInf = new double[n]; PeInf = new double[n]; Pi = new double[n]; eRes = new double[n];
        apj = Ep / Ecij; ap28 = Ep / Eci;
        for (int i = 0; i < n; i++)
        {
            // encurtamento elástico (9.6.3.3.2.1), por grupo: Δσg = αp·σc,g, com σc,g na altura do grupo pela força de TODOS os grupos
            // depois das perdas deles e pelo peso próprio
            var dsg = PerdasProtensao.EncurtamentoElastico(Enumerable.Range(0, ng).Select(g => Af[g][i]).ToArray(), sig1, ey, A, I, apj, Mg1[i]);
            for (int g = 0; g < ng; g++) dEESist[g][i] = dsg[g];
            double p0 = 0, pe0 = 0;
            for (int g = 0; g < ng; g++)
            {
                dEE[g][i] = Af[g][i] > 0 ? Math.Max(0, dsg[g]) : 0;
                sP0[g][i] = sig1[g] - dEE[g][i];
                p0 += Af[g][i] * sP0[g][i]; pe0 += Af[g][i] * sP0[g][i] * ey[g];
                Pi[i] += Af[g][i] * sig1[g];
            }
            P0[i] = p0; Pe0[i] = pe0;
            // perdas progressivas (9.6.3.4.2, processo simplificado), por grupo: numerador com a tensão do grupo e a do concreto na
            // altura dele; denominador (restrição do concreto pela armadura) com a resultante e a armadura total, como no motor
            double afTot = Enumerable.Range(0, ng).Sum(g => Af[g][i]);
            double eR = afTot > 0 ? Enumerable.Range(0, ng).Sum(g => Af[g][i] * ey[g]) / afTot : Enumerable.Range(0, ng).Sum(g => gs[g].Ap * ey[g]) / ApTot;
            eRes[i] = eR;
            double eta = 1 + eR * eR * A / I, rhop = ApTot / A;
            etaArr[i] = eta;
            double pinf = 0, peinf = 0;
            for (int g = 0; g < ng; g++)
            {
                double sc = p0 / A + pe0 * ey[g] / I - Mg1[i] * ey[g] / I;   // compressão +
                double psi1000 = TabelasProtensao.Psi1000(sP0[g][i] / fptk, ep.RelaxacaoBaixa);
                double psiInf = Math.Max(0, 2.5 * psi1000 / 100 - gs[g].PsiTj);
                (dRet[g][i], dFlu[g][i], dRel[g][i]) =
                    PerdasProtensao.Progressivas(sP0[g][i], sc, c.EcsPorMil / 1000, c.PhiF, psiInf, ap28, eta, rhop, Ep);
                // para o passo a passo (D71): os termos da conta, das mesmas variáveis
                var (chi, den) = PerdasProtensao.Termos(c.PhiF, psiInf, ap28, eta, rhop);
                scP0g[g][i] = sc; psi1000Inf[g][i] = psi1000 / 100; psiInfArr[g][i] = psiInf; chiArr[g][i] = chi; denArr[g][i] = den;
                sInf[g][i] = sP0[g][i] - (dRet[g][i] + dFlu[g][i] + dRel[g][i]);
                pinf += Af[g][i] * sInf[g][i]; peinf += Af[g][i] * sInf[g][i] * ey[g];
            }
            PInf[i] = pinf; PeInf[i] = peinf;
        }
        for (int g = 0; g < ng; g++)
            m.Grupos.Add(new SerieGrupo
            {
                Linha = gs[g].Linha, Fator = fac[g],
                Pi = Enumerable.Range(0, n).Select(i => Af[g][i] * sig1[g]).ToArray(),
                P0 = Enumerable.Range(0, n).Select(i => Af[g][i] * sP0[g][i]).ToArray(),
                PInf = Enumerable.Range(0, n).Select(i => Af[g][i] * sInf[g][i]).ToArray(),
                Sigma0 = sP0[g].Select(s => s * 10).ToArray(), SigmaInf = sInf[g].Select(s => s * 10).ToArray(),
                PerdaEncurtamento = dEE[g].Select(s => s * 10).ToArray(), PerdaRetracao = dRet[g].Select(s => s * 10).ToArray(),
                PerdaFluencia = dFlu[g].Select(s => s * 10).ToArray(), PerdaRelaxacao = dRel[g].Select(s => s * 10).ToArray(),
                Contas = new ContasPerdasGrupo
                {
                    Ey = ey[g], Af = Af[g], EncurtamentoSistema = dEESist[g].Select(s => s * 10).ToArray(), SigmaCp0g = scP0g[g].Select(s => s * 10).ToArray(),
                    Psi1000Inf = psi1000Inf[g], PsiInf = psiInfArr[g], Chi = chiArr[g], Den = denArr[g],
                },
            });
        m.Pi = Pi.ToArray(); m.P0 = P0.ToArray(); m.PInf = PInf.ToArray(); m.Excentricidade = eRes;
        m.Contas = new ContasModeloProtensao
        {
            A = A, I = I, Yc = S.Yc, Ws = S.Ws, Wi = S.Wi, Pe0 = Pe0, PeInf = PeInf, Mg1 = Mg1, Eta = etaArr, RhoP = ApTot / A, ApTot = ApTot,
            AlfaPj = apj, AlfaP28 = ap28, Ep = Ep * 10, Fptk = c.Fptk, PhiF = c.PhiF, EcsPorMil = c.EcsPorMil,
        };
    }

    /// <summary>
    /// Hiperestático da protensão na ligação semirrígida (11.3.3.5), pela sequência de construção (D69): a protensão é aplicada na pista,
    /// com a peça isostática, e a ligação só passa a existir na obra — a força que já estava na peça não gera hiperestático. O que a
    /// ligação restringe é a curvatura imposta DEPOIS dela: a variação de P·e pelas perdas progressivas, ΔP·e = P∞·e − P0·e (todas
    /// elas contadas depois da ligação), com as molas pelo αR.
    /// </summary>
    private void Hiperestaticos()
    {
        var dPe = Enumerable.Range(0, n).Select(i => PeInf[i] - Pe0[i]).ToArray();
        (Mhi, Vhi) = HiperestaticoProtensao.Calcular(x, dPe, xa, xb, sol.AlfaRE, sol.AlfaRD);
        m.MhInf = Mhi.Select(q => q / 100).ToArray();
    }
}
