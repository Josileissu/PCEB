using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>
/// A protensão de UM modelo de ligação (rotulado ou semirrígido), dividida por assunto nos arquivos desta pasta: forças e perdas,
/// tensões, flexão no ELU, fissuras, cortante, flechas e verificações (KP1…). <see cref="Executar"/> é o índice.
/// Os campos guardam o que um passo deixa para os seguintes, com os nomes da notação das fórmulas (P0, Pe0, MSd, sInf…).
/// Unidades internas: cm, kN, kN·cm, kN/cm² (tração +); as séries do <see cref="ProtensaoModelo"/> saem em kN, kN·m, cm e MPa.
/// </summary>
internal sealed partial class CalculoModeloProtensao
{
    private const double MPa = 0.1;   // MPa → kN/cm²

    // ---- dados comuns aos modelos e deste modelo
    private readonly Contexto c;
    private readonly SolicitacoesProtensao sol;
    private readonly ProtensaoModelo m;
    private readonly PerfilLarguras S;
    private readonly List<GrupoProtensao> gs;
    private readonly CoeficientesViga k;
    private readonly EntradaProtensao ep;
    private readonly PassivaProtensao pas;
    private readonly int ng;
    private readonly double L, xa, xb, lvao, A, I;
    // materiais em kN/cm²
    private readonly double Ep, Ecs, Ecij, Eci, Es, fpyd, fptd, fyd, fywd, fptk, fctm, fctmj, fctkinf, fctksup, fctd;

    // ---- estações (divisões iguais + os apoios), seção composta e esforços característicos (kN·cm, kN)
    private double[] x;
    private int n, NU, ia, ib, iMid;
    private SecaoComposta C;
    private bool comp, esc;
    private EsforcosProtensao[] es, esL, esR;
    private double[] Mg1, MgL, Mg2, Mq, Mqc;

    public CalculoModeloProtensao(Contexto contexto, SolicitacoesProtensao solicitacoes)
    {
        c = contexto; sol = solicitacoes;
        S = c.S; gs = c.R.Grupos; k = c.K; ep = c.Ep_; pas = c.Passiva;
        L = c.L; xa = sol.Xa; xb = sol.Xb; lvao = xb - xa; A = S.A; I = S.I;
        ng = gs.Count;
        Ep = c.Ep * MPa; Ecs = c.Ecs * MPa; Ecij = c.Ecij * MPa; Eci = c.Eci * MPa; Es = c.Es * MPa;
        fpyd = c.Fpyd * MPa; fptd = c.Fptd * MPa; fyd = c.Fyd * MPa; fywd = c.Fywd * MPa; fptk = c.Fptk * MPa;
        fctm = c.Fctm * MPa; fctmj = c.Fctmj * MPa; fctkinf = c.Fctkinf * MPa; fctksup = c.Fctksup * MPa; fctd = c.Fctd * MPa;
        m = new ProtensaoModelo { Nome = sol.Nome, Xa = xa, Xb = xb };
        gp = ep.GamaPAto; psi1 = k.Psi1; psi2 = k.Psi2;
        fctf = c.AlfaF * fctkinf;
        limAtoC = -(c.Fck <= 50 ? 0.7 * c.Fckj : 0.7 * (1 - (c.Fckj - 50) / 200) * c.Fckj) * MPa; limAtoT = 1.2 * fctmj;
        lawB = new LeiConcreto(c.Fck, k.GamaC); lawL = new LeiConcreto(c.FckL, k.GamaC);
        ys = pas.YAs; csSup = pas.CsSup; AsMax = 0.04 * S.A;
        // D73: a negativa na capa — cobrimento do topo + estribo + meia barra de ø10 (hipótese: a posição da armadura da capa não é dado de entrada)
        csCapa = c.V.Numero("CobTopo") + (c.V.Numero("EstBitola") > 0 ? c.V.Numero("EstBitola") : 6.3) / 10 + 0.5;
    }

    /// <summary>Calcula o modelo, na ordem em que um passo depende do anterior.</summary>
    public ProtensaoModelo Executar()
    {
        Estacoes();
        SecaoDoModelo();
        Esforcos();
        ForcasEPerdas();        // transferência, perdas imediatas e progressivas, por grupo
        Hiperestaticos();       // ligação semirrígida: só o que a protensão muda depois dela
        Tensoes();              // ato, concretagem da capa e serviço
        MomentosDeCalculo();
        FlexaoElu();            // MRd e armadura passiva necessária
        GuardarFlexao();
        MomentoNegativo();
        ArmaduraDoAto();
        Fissuras();
        CortanteElu();
        Flechas();
        Ancoragem();
        Verificar();            // KP1 a KP33
        return m;
    }

    private void Estacoes()
    {
        var xsL = Enumerable.Range(0, ep.Estacoes + 1).Select(i => L * i / ep.Estacoes).ToList();
        foreach (double xx in new[] { xa, xb }) if (xsL.All(q => Math.Abs(q - xx) > 1e-3)) xsL.Add(xx);
        xsL.Sort();
        x = xsL.ToArray();
        n = x.Length; NU = n - 1;
        m.X = x;
        int Perto(double xv) { int bi = 0; for (int i = 1; i < n; i++) if (Math.Abs(x[i] - xv) < Math.Abs(x[bi] - xv)) bi = i; return bi; }
        ia = Perto(xa); ib = Perto(xb); iMid = Perto((xa + xb) / 2);
        m.IMeio = iMid;
    }

    /// <summary>
    /// Seção composta deste modelo: a mesa colaborante do desenho (CapaViga, D63; 14.6.2.2 com a pela opção da viga e o ℓ deste modelo).
    /// </summary>
    private void SecaoDoModelo()
    {
        var capaM = c.Capa > 0 ? c.CapaPara(lvao) : null;
        // D70: com a nervura (h,laje > 0), a nervura b,2ºestágio × h,laje e a mesa bf × e,laje
        C = capaM == null || !capaM.Existe ? SecaoComposta.Sem(S)
            : capaM.ComNervura ? SecaoComposta.Com(S, capaM.Bf, c.Capa - capaM.HLaje, c.NL, capaM.BNervura, capaM.HLaje)
            : SecaoComposta.Com(S, capaM.Bf, c.Capa, c.NL);
        m.LarguraColaborante = C.Bc; m.SecaoFinal = C; m.Capa = capaM;
        comp = c.Capa > 0; esc = comp && ep.Escorado;
    }

    private void Esforcos()
    {
        es = new EsforcosProtensao[n]; esL = new EsforcosProtensao[n]; esR = new EsforcosProtensao[n];
        for (int i = 0; i < n; i++) { es[i] = sol.Em(x[i], 0); esL[i] = sol.Em(x[i], -1); esR[i] = sol.Em(x[i], 1); }
        Mg1 = es.Select(q => q.Mg1 + 0.0).ToArray();   // + 0,0: sem zero negativo nas tensões
        MgL = es.Select(q => q.MgL).ToArray(); Mg2 = es.Select(q => q.Mg2).ToArray();
        Mq = es.Select(q => q.Mq).ToArray(); Mqc = es.Select(q => q.Mqc).ToArray();
    }

    // ---- auxiliares numéricos
    private static int Ext(double[] a, bool maior) { int bi = 0; for (int i = 1; i < a.Length; i++) if (maior ? a[i] > a[bi] : a[i] < a[bi]) bi = i; return bi; }

    private static void Interpolar(List<(int I, double V)> s, double[] o)
    {
        s = s.OrderBy(q => q.I).ToList();
        for (int k = 0; k + 1 < s.Count; k++)
        {
            var (i0, f0) = s[k]; var (i1, f1) = s[k + 1];
            for (int i = i0; i <= i1; i++)
                o[i] = !double.IsInfinity(f0) && !double.IsInfinity(f1) ? f0 + (f1 - f0) * (i1 > i0 ? (double)(i - i0) / (i1 - i0) : 0) : double.PositiveInfinity;
        }
    }

    private static int ArgMax(double[] a) { int b = 0; for (int i = 1; i < a.Length; i++) if (a[i] > a[b]) b = i; return b; }

    private static double[][] Matriz(int ng, int n) => Enumerable.Range(0, ng).Select(_ => new double[n]).ToArray();
}
