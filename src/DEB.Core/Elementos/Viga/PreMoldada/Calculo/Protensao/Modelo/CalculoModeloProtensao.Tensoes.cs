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
        for (int i = 0; i < n; i++)
        {
            // ato: peça isostática, sem o hiperestático da protensão (a ligação semirrígida ainda não existe na liberação)
            Por(CombinacaoProtensao.Ato, i, Pre(gp * P0[i], gp * Pe0[i], Mg1[i]), null);
            if (comp && !esc)
            {
                Por(CombinacaoProtensao.ConcretagemInicio, i, Pre(P0[i], Pe0[i], Mg1[i] + MgL[i] + Mqc[i]), null);   // capa ainda fresca: a ligação não existe, sem hiperestático (D69)
                Por(CombinacaoProtensao.ConcretagemInfinito, i, Pre(PInf[i], PeInf[i], Mg1[i] + MgL[i] + Mqc[i]), null);
            }
            double mpre = Mg1[i] + (esc ? 0 : MgL[i]), mcp = Mg2[i] + (esc ? MgL[i] : 0);
            var bas = Pre(PInf[i], PeInf[i], mpre + Mhi[i]);
            Por(CombinacaoProtensao.Permanente, i, bas, mcp);
            Por(CombinacaoProtensao.Rara, i, bas, mcp + Mq[i]);
            Por(CombinacaoProtensao.Frequente, i, bas, mcp + psi1 * Mq[i]);
            Por(CombinacaoProtensao.QuasePermanente, i, bas, mcp + psi2 * Mq[i]);
        }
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

    /// <summary>Guarda as tensões de uma combinação, somando o momento mc que atua na seção composta (quando houver).</summary>
    private void Por(CombinacaoProtensao cb, int i, (double T, double B) s, double? mc)
    {
        var t = st[cb];
        double sT = s.T, sB = s.B, sL = 0;
        if (mc.HasValue) { sT -= mc.Value / C.WsB; sB += mc.Value / C.WiB; sL = comp ? -c.NL * mc.Value / C.WsL : 0; }
        t.Topo[i] = sT; t.Base[i] = sB;
        if (t.TopoCapa != null) t.TopoCapa[i] = mc.HasValue ? sL : double.NaN;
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
