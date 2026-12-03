using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// Tensões de estádio I (tração +) nas fibras do topo e da base da viga e no topo da capa, e a armadura para a tração no ato.
internal sealed partial class CalculoModeloProtensao
{
    private readonly Dictionary<CombinacaoProtensao, TensoesFibras> st = new Dictionary<CombinacaoProtensao, TensoesFibras>();
    private readonly double gp, psi1, psi2, fctf, limAtoC, limAtoT;
    private double[] AsAtoT, AsAtoB;

    private void Tensoes()
    {
        TensoesFibras Nova() => new TensoesFibras { Topo = new double[n], Base = new double[n], TopoCapa = comp ? new double[n] : null };
        foreach (CombinacaoProtensao cb in Enum.GetValues(typeof(CombinacaoProtensao)))
            if (comp && !esc || (cb != CombinacaoProtensao.ConcretagemInicio && cb != CombinacaoProtensao.ConcretagemInfinito)) st[cb] = Nova();
        foreach (var kv in st) parcelas[kv.Key] = new ParcelasTensao[n];
        for (int i = 0; i < n; i++)
        {
            // ato: peça isostática, sem o hiperestático da protensão (a ligação semirrígida ainda não existe na liberação)
            Por(CombinacaoProtensao.Ato, i, PreP("γp·P0", gp * P0[i], gp * Pe0[i], Mg1[i], ("Mg1", Mg1[i])), null);
            if (comp && !esc)
            {
                // capa ainda fresca: a ligação não existe, sem hiperestático (D69)
                Por(CombinacaoProtensao.ConcretagemInicio, i, PreP("P0", P0[i], Pe0[i], Mg1[i] + MgL[i] + Mqc[i], ("Mg1", Mg1[i]), ("Mg,laje", MgL[i]), ("Mq,constr", Mqc[i])), null);
                Por(CombinacaoProtensao.ConcretagemInfinito, i, PreP("P∞", PInf[i], PeInf[i], Mg1[i] + MgL[i] + Mqc[i], ("Mg1", Mg1[i]), ("Mg,laje", MgL[i]), ("Mq,constr", Mqc[i])), null);
            }
            double mpre = Mg1[i] + (esc ? 0 : MgL[i]), mcp = Mg2[i] + (esc ? MgL[i] : 0);
            var tm = esc ? new[] { ("Mg1", Mg1[i]), ("Mh∞ (hiperestático)", Mhi[i]) } : new[] { ("Mg1", Mg1[i]), ("Mg,laje", MgL[i]), ("Mh∞ (hiperestático)", Mhi[i]) };
            var tc = esc ? new List<(string, double)> { ("Mg2", Mg2[i]), ("Mg,laje", MgL[i]) } : new List<(string, double)> { ("Mg2", Mg2[i]) };
            ParcelasTensao Bas() => PreP("P∞", PInf[i], PeInf[i], mpre + Mhi[i], tm);
            Por(CombinacaoProtensao.Permanente, i, Bas(), mcp, tc.ToArray());
            Por(CombinacaoProtensao.Rara, i, Bas(), mcp + Mq[i], tc.Concat(new[] { ("Mq", Mq[i]) }).ToArray());
            Por(CombinacaoProtensao.Frequente, i, Bas(), mcp + psi1 * Mq[i], tc.Concat(new[] { ($"ψ1·Mq = {N(psi1)} × Mq", psi1 * Mq[i]) }).ToArray());
            Por(CombinacaoProtensao.QuasePermanente, i, Bas(), mcp + psi2 * Mq[i], tc.Concat(new[] { ($"ψ2·Mq = {N(psi2)} × Mq", psi2 * Mq[i]) }).ToArray());
        }
        m.Contas.Parcelas = parcelas;
        CortantesPorEstagio();
        AvisarCompressaoNaLiberacao();
        // ---- tensões para a janela (MPa)
        foreach (var kv in st)
            m.Tensoes[kv.Key] = new TensoesFibras
            {
                Topo = kv.Value.Topo.Select(s => s * 10).ToArray(), Base = kv.Value.Base.Select(s => s * 10).ToArray(),
                TopoCapa = kv.Value.TopoCapa?.Select(s => s * 10).ToArray(),
            };
    }

    /// <summary>Protensão P, P·e e o momento Mm na seção pré-moldada.</summary>
    private (double T, double B) Pre(double P, double Pe, double Mm) =>
        (-P / A + Pe / S.Ws - Mm / S.Ws, -P / A - Pe / S.Wi + Mm / S.Wi);   // mesma conta de TensoesTransitorias.Fibras, na ordem que as referências fixaram

    /// <summary>
    /// A conta de <see cref="Pre"/> com as parcelas guardadas (D71: o passo a passo mostra os mesmos números): −P/A, P·e/W e M/W, na mesma
    /// ordem de soma (kN/cm²; passam a MPa em <see cref="Por"/>).
    /// </summary>
    private ParcelasTensao PreP(string nomeP, double P, double Pe, double Mm, params (string, double)[] termosM)
    {
        double pa = -P / A, peT = Pe / S.Ws, peB = Pe / S.Wi, mT = Mm / S.Ws, mB = Mm / S.Wi;
        var p = new ParcelasTensao { NomeP = nomeP, P = P, Pe = Pe, M = Mm, PA = pa, PeTopo = peT, PeBase = -peB, MTopo = -mT, MBase = mB, Topo = pa + peT - mT, Base = pa - peB + mB };
        p.TermosM.AddRange(termosM);
        return p;
    }

    private readonly Dictionary<CombinacaoProtensao, ParcelasTensao[]> parcelas = new Dictionary<CombinacaoProtensao, ParcelasTensao[]>();

    /// <summary>Guarda as tensões de uma combinação, somando o momento mc que atua na seção composta (quando houver).</summary>
    private void Por(CombinacaoProtensao cb, int i, ParcelasTensao p, double? mc, params (string, double)[] termosMc)
    {
        var t = st[cb];
        double sT = p.Topo, sB = p.Base, sL = 0;
        if (mc.HasValue)
        {
            double mcT = mc.Value / C.WsB, mcB = mc.Value / C.WiB;
            sT -= mcT; sB += mcB; sL = comp ? -c.NL * mc.Value / C.WsL : 0;
            p.Mc = mc.Value; p.McTopo = -mcT; p.McBase = mcB; p.McCapa = sL; p.McBaseCapa = comp ? -c.NL * mc.Value / C.WsB : 0;
            p.TermosMc.AddRange(termosMc);
        }
        t.Topo[i] = sT; t.Base[i] = sB;
        if (t.TopoCapa != null) t.TopoCapa[i] = mc.HasValue ? sL : double.NaN;
        // as parcelas em MPa (× 10, como as séries da janela), com as tensões guardadas acima
        p.PA *= 10; p.PeTopo *= 10; p.PeBase *= 10; p.MTopo *= 10; p.MBase *= 10; p.McTopo *= 10; p.McBase *= 10; p.McCapa *= 10; p.McBaseCapa *= 10;
        p.Topo = sT * 10; p.Base = sB * 10;
        p.Capa = t.TopoCapa != null && mc.HasValue ? sL * 10 : double.NaN;
        p.BaseCapa = t.TopoCapa != null && mc.HasValue ? p.McBaseCapa : double.NaN;
        parcelas[cb][i] = p;
    }

    /// <summary>
    /// Cortante de cada situação por estágio (D71, mapa de cores do cisalhamento, 04/12/2026), com as MESMAS cargas e a mesma sequência das
    /// tensões normais acima: ato = g1 na peça; concretagem da capa = g1 + g,laje + q,constr na peça; serviço = g1 (+ g,laje sem
    /// escoramento) + o hiperestático da protensão na peça e g2 (+ g,laje com escoramento) + ψ·q na seção composta. Nas estações com salto
    /// vale o lado de maior |V|.
    /// </summary>
    private void CortantesPorEstagio()
    {
        bool Vao(int i, int lado) => lado > 0 ? x[i] >= xa - 1e-6 && x[i] < xb - 1e-6 : x[i] > xa + 1e-6 && x[i] <= xb + 1e-6;
        foreach (var cb in st.Keys)
        {
            var ce = new CortantesEstagio { Peca = new double[n], Composta = new double[n], Lado = new int[n], Hiperestatico = new double[n] };
            double fq = cb == CombinacaoProtensao.Rara ? 1 : cb == CombinacaoProtensao.Frequente ? psi1 : cb == CombinacaoProtensao.QuasePermanente ? psi2 : 0;
            bool servico = cb != CombinacaoProtensao.Ato && cb != CombinacaoProtensao.ConcretagemInicio && cb != CombinacaoProtensao.ConcretagemInfinito;
            (double P, double C, double H) Em(EsforcosProtensao q, int i, int lado)
            {
                if (cb == CombinacaoProtensao.Ato) return (q.Vg1, 0, 0);
                if (!servico) return (q.Vg1 + q.VgL + q.Vqc, 0, 0);
                double h = Vao(i, lado) ? Vhi[i] : 0;
                return (q.Vg1 + (esc ? 0 : q.VgL) + h, q.Vg2 + (esc ? q.VgL : 0) + fq * q.Vq, h);
            }
            for (int i = 0; i < n; i++)
            {
                var d = i < n - 1 ? Em(esR[i], i, 1) : ((double P, double C, double H)?)null;
                var e = i > 0 ? Em(esL[i], i, -1) : ((double P, double C, double H)?)null;
                bool usaE = e.HasValue && (!d.HasValue || Math.Abs(e.Value.P + e.Value.C) > Math.Abs(d.Value.P + d.Value.C) + 1e-9);
                var v = usaE ? e.Value : d.Value;
                ce.Peca[i] = v.P; ce.Composta[i] = v.C; ce.Hiperestatico[i] = v.H; ce.Lado[i] = usaE ? -1 : 1;
            }
            ce.TextoPeca = cb == CombinacaoProtensao.Ato ? "g1 (peso próprio da peça)"
                         : !servico ? "g1 + g,laje + q,construção (capa fresca)"
                         : (esc ? "g1" : "g1 + g,laje") + (sol.AlfaRE > 0 || sol.AlfaRD > 0 ? " + hiperestático da protensão (ΔP·e)" : "");
            ce.TextoComposta = !servico ? "" : (esc ? "g2 + g,laje" : "g2") +
                (cb == CombinacaoProtensao.Rara ? " + q" : cb == CombinacaoProtensao.Frequente ? $" + ψ1·q (ψ1 = {N(psi1)})" : cb == CombinacaoProtensao.QuasePermanente ? $" + ψ2·q (ψ2 = {N(psi2)})" : "");
            m.Contas.Cortantes[cb] = ce;
        }
    }

    // envoltória com e sem a carga variável (a permanente sozinha também é uma combinação de serviço)
    private double[] EnvT(CombinacaoProtensao cb, Func<TensoesFibras, double[]> f) => Enumerable.Range(0, n).Select(i => Math.Max(f(st[cb])[i], f(st[CombinacaoProtensao.Permanente])[i])).ToArray();

    private double[] EnvC(CombinacaoProtensao cb, Func<TensoesFibras, double[]> f) => Enumerable.Range(0, n).Select(i => Math.Min(f(st[cb])[i], f(st[CombinacaoProtensao.Permanente])[i])).ToArray();

    private void AvisarCompressaoNaLiberacao()
    {
        // 8.2.11: a fluência da Tabela 8.1 (linear) vale para compressão até 0,5·fc no primeiro carregamento (aqui P0 com γp = 1,0)
        double scAto = -Enumerable.Range(0, n).Min(i => { var q = Pre(P0[i], Pe0[i], Mg1[i]); return Math.Min(q.T, q.B); }) * 10;
        if (scAto > 0.5 * c.Fckj + 1e-9)
        {
            string avF = $"Compressão no concreto na liberação ({N(scAto, "0.0")} MPa) acima de 0,5·fcj = {N(0.5 * c.Fckj, "0.0")} MPa: a fluência " +
                         "da Tabela 8.1 não cobre esse nível (NBR 6118, 8.2.11) — as perdas e a contraflecha reais são maiores que as calculadas.";
            if (!c.R.Avisos.Any(a => a.StartsWith("Compressão no concreto na liberação"))) c.R.Avisos.Add(avF);
        }
    }

    /// <summary>Armadura para a tração no ato (17.2.4.3.2 c): resultante das trações do estádio I, com Δσs limitado.</summary>
    private void ArmaduraDoAto()
    {
        double sigAto = ep.SigmaAtoArmaduraMPa * MPa;
        var ato = st[CombinacaoProtensao.Ato];
        AsAtoT = new double[n]; AsAtoB = new double[n];
        for (int i = 0; i < n; i++)
        {
            var (rT, rB) = TensoesTransitorias.Tracoes(ato.Topo[i], ato.Base[i], S.H, S.Largura);
            AsAtoT[i] = rT / sigAto; AsAtoB[i] = rB / sigAto;
        }
        m.AsAtoTopo = AsAtoT; m.AsAtoBase = AsAtoB;
    }
}
