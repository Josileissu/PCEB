using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Documentacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>
/// Passo a passo das contas da protensão (D71, pedido do engenheiro: "nas contas eu quero ver o passo a passo até chegar no valor, quero
/// saber os valores intermediários também"): perdas por grupo, decomposição das tensões na seção que governa cada limite, estado último
/// de flexão (camadas) e cisalhamento na seção que governa. Cada linha é uma <see cref="LinhaConta"/> com os termos tirados das MESMAS
/// variáveis que a conta guardou (<see cref="ContasModeloProtensao"/>, <see cref="ContasPerdasGrupo"/>, <see cref="ParcelasTensao"/>,
/// <see cref="DetalheFlexao"/>) — o texto não refaz a conta por outro caminho. Usado pela memória (P4 a P8) e pelas abas da janela.
/// Conversões das fórmulas: kN/cm² × 10 = MPa; kN ÷ cm² × 10 = MPa; kN·m ÷ cm³ × 1000 = MPa.
/// </summary>
internal static class PassoAPassoProtensao
{
    private static string N(double x, string f = "0.##") => LinhaConta.Num(x, f);
    internal static string Xs(double x) => $"x = {N(x, "0")} cm";

    private static string NomeComb(CombinacaoProtensao cb) => cb switch
    {
        CombinacaoProtensao.Ato => "ato da protensão",
        CombinacaoProtensao.ConcretagemInicio => "concretagem da capa (P0)",
        CombinacaoProtensao.ConcretagemInfinito => "concretagem da capa (P∞)",
        CombinacaoProtensao.Permanente => "permanente (P∞)",
        CombinacaoProtensao.Rara => "rara",
        CombinacaoProtensao.Frequente => "frequente",
        _ => "quase permanente",
    };

    internal static string NomeCombinacao(CombinacaoProtensao cb) => NomeComb(cb);

    internal static string NomeFibra(FibraTensao f) => f == FibraTensao.Topo ? "topo da peça" : f == FibraTensao.Base ? "base da peça" : "topo da capa";

    // ------------------------------------------------------------------ perdas

    /// <summary>Perdas imediatas e progressivas de um grupo na estação i do modelo m (P4 e P5).</summary>
    public static BlocoConta PerdasGrupo(ResultadoProtensao rp, ProtensaoModelo m, int g, int i)
    {
        var gr = rp.Grupos[g]; var sg = m.Grupos[g]; var cg = sg.Contas; var cm = m.Contas; var ep = rp.Entrada ?? new EntradaProtensao();
        var b = new BlocoConta
        {
            Titulo = $"Grupo {gr.Linha}: {gr.Quantidade} ø{N(gr.Bitola, "0.0")}, y = {N(gr.Y, "0.#")} cm — {m.Nome.ToLowerInvariant()}, {Xs(m.X[i])}",
        };
        double fKn = gr.ForcaTf * TemplateVigaPreMoldada.KnPorTf;
        b.Add(LinhaConta.De("σpi", "{F}/{Ap1} × 10", gr.SigmaPi, "MPa", "0")
            .T("F", fKn, "kN", "0.##").T("Ap1", gr.Ap1, "cm²", "0.000").Com(v => v("F") / v("Ap1") * 10)
            .Ref("tensão inicial por cordoalha; 1 tf = 10 kN"));
        b.Add(LinhaConta.De("Δσanc", "{δ}·{Ep}/({Lpista} × 1000)", gr.PerdaAncoragem, "MPa", "0.0")
            .T("δ", ep.AcomodacaoMm, "mm", "0.#").T("Ep", rp.Ep, "MPa", "0").T("Lpista", ep.ComprimentoPistaM, "m", "0.#")
            .Com(v => v("δ") * v("Ep") / (v("Lpista") * 1000)).Ref("acomodação da ancoragem na pista"));
        b.Add(LinhaConta.De("σ após acomodação", "{σpi} − {Δσanc}", gr.SigmaAposAcomodacao, "MPa", "0")
            .T("σpi", gr.SigmaPi, "MPa", "0.0").T("Δσanc", gr.PerdaAncoragem, "MPa", "0.0").Com(v => v("σpi") - v("Δσanc")));
        b.Txt($"ψ1000 = {N(gr.Psi1000Inicial * 100, "0.00")} % (NBR 6118, Tabela 8.3, {(ep.RelaxacaoBaixa ? "relaxação baixa" : "relaxação normal")}, " +
              $"com σ/fptk = {N(gr.SigmaAposAcomodacao, "0")}/{N(rp.Fptk, "0")} = {N(gr.SigmaAposAcomodacao / rp.Fptk, "0.000")}).");
        b.Add(LinhaConta.De("ψ(tj)", "{ψ1000}·({t}/41,67)^0,15", gr.PsiTj * 100, "%", "0.00")
            .T("ψ1000", gr.Psi1000Inicial * 100, "%", "0.000").T("t", Math.Max(1, ep.IdadeProtensaoDias), "dia(s)", "0.##")
            .Com(v => v("ψ1000") * Math.Pow(v("t") / 41.67, 0.15)).Ref("NBR 6118, 8.4.8"));
        b.Add(LinhaConta.De("Δσr,ini", "{ψ(tj)}/100·{σ}", gr.PerdaRelaxacaoInicial, "MPa", "0.0")
            .T("ψ(tj)", gr.PsiTj * 100, "%", "0.000").T("σ", gr.SigmaAposAcomodacao, "MPa", "0.0").Com(v => v("ψ(tj)") / 100 * v("σ"))
            .Ref("relaxação até a liberação"));
        b.Add(LinhaConta.De("σ1", "{σ} − {Δσr,ini}", gr.Sigma1, "MPa", "0")
            .T("σ", gr.SigmaAposAcomodacao, "MPa", "0.0").T("Δσr,ini", gr.PerdaRelaxacaoInicial, "MPa", "0.0").Com(v => v("σ") - v("Δσr,ini")));

        // encurtamento elástico: σc,g na altura do grupo, com as forças de TODOS os grupos que o sistema resolveu (P0 e P0·e do sistema,
        // σ1 − Δσ de cada grupo; iguais às de P0 quando nenhum grupo fica com Δσ < 0) e o peso próprio da peça isostática
        double p0s = 0, pe0s = 0;
        for (int j = 0; j < rp.Grupos.Count; j++)
        {
            var cj = m.Grupos[j].Contas;
            double fj = cj.Af[i] * (rp.Grupos[j].Sigma1 - cj.EncurtamentoSistema[i]) / 10;   // kN
            p0s += fj; pe0s += fj * cj.Ey;
        }
        double mg1 = cm.Mg1[i] / 100, eg = cg.Ey;
        double scg = cg.EncurtamentoSistema[i] / cm.AlfaPj;
        b.Add(LinhaConta.De("αp", "{Ep}/{Eci(tj)}", cm.AlfaPj, "", "0.000")
            .T("Ep", rp.Ep, "MPa", "0").T("Eci(tj)", rp.Ecij, "MPa", "0").Com(v => v("Ep") / v("Eci(tj)")).Ref("liberação"));
        b.Add(LinhaConta.De("eg", "{yc} − {y}", eg, "cm", "0.00").T("yc", cm.Yc, "cm", "0.00").T("y", gr.Y, "cm", "0.##").Com(v => v("yc") - v("y"))
            .Ref("excentricidade do grupo (abaixo do CG +)"));
        b.Add(LinhaConta.De("σc,g", "({P0}/{A} + {P0·e}·100·{eg}/{I} − {Mg1}·100·{eg}/{I}) × 10", scg, "MPa", "0.00")
            .T("P0", p0s, "kN", "0.#").T("A", cm.A, "cm²", "0").T("P0·e", pe0s / 100, "kN·m", "0.##").T("eg", eg, "cm", "0.00").T("I", cm.I, "cm⁴", "0")
            .T("Mg1", mg1, "kN·m", "0.##")
            .Com(v => (v("P0") / v("A") + v("P0·e") * 100 * v("eg") / v("I") - v("Mg1") * 100 * v("eg") / v("I")) * 10)
            .Ref("compressão no concreto na altura do grupo (+ = compressão); P0 = Σ Ap·(σ1 − Δσee) de todos os grupos, resolvido junto (9.6.3.3.2.1)"));
        double dee = sg.PerdaEncurtamento[i];
        b.Add(LinhaConta.De("Δσee", "{αp}·{σc,g}", cg.EncurtamentoSistema[i], "MPa", "0.0").T("αp", cm.AlfaPj, "", "0.000").T("σc,g", scg, "MPa", "0.000")
            .Com(v => v("αp") * v("σc,g")).Ref("NBR 6118, 9.6.3.3.2.1"));
        if (Math.Abs(dee - cg.EncurtamentoSistema[i]) > 1e-9)
            b.Txt($"Δσee < 0 (concreto tracionado na altura do grupo): adotado Δσee = {N(dee, "0.0")} MPa.");
        b.Add(LinhaConta.De("σp0", "{σ1} − {Δσee}", sg.Sigma0[i], "MPa", "0").T("σ1", gr.Sigma1, "MPa", "0.0").T("Δσee", dee, "MPa", "0.0")
            .Com(v => v("σ1") - v("Δσee")));
        b.Add(LinhaConta.De("P0,g", "{Ap}·{σp0}/10", sg.P0[i], "kN", "0.0").T("Ap", cg.Af[i], "cm²", "0.000").T("σp0", sg.Sigma0[i], "MPa", "0.0")
            .Com(v => v("Ap") * v("σp0") / 10).Ref(cg.Af[i] < gr.Ap - 1e-9 ? "Ap aderente nesta seção (transferência)" : ""));

        // perdas progressivas (9.6.3.4.2)
        double psi1000 = cg.Psi1000Inf[i] * 100, psiInf = cg.PsiInf[i] * 100, chi = cg.Chi[i], den = cg.Den[i], phi = cm.PhiF;
        b.Txt($"Perdas progressivas (NBR 6118, 9.6.3.4.2): φ(t∞,t0) = {N(phi, "0.00")}; εcs = {N(cm.EcsPorMil, "0.000")} ‰; " +
              $"ψ1000 = {N(psi1000, "0.00")} % (Tabela 8.3, σp0/fptk = {N(sg.Sigma0[i] / rp.Fptk, "0.000")}).");
        b.Add(LinhaConta.De("ψ∞", "2,5·{ψ1000} − {ψ(tj)}", psiInf, "%", "0.00").T("ψ1000", psi1000, "%", "0.000").T("ψ(tj)", gr.PsiTj * 100, "%", "0.000")
            .Com(v => Math.Max(0, 2.5 * v("ψ1000") - v("ψ(tj)"))));
        b.Add(LinhaConta.De("χ", "−ln(1 − {ψ∞}/100)", chi, "", "0.0000").T("ψ∞", psiInf, "%", "0.000")
            .Com(v => -Math.Log(1 - Math.Min(v("ψ∞") / 100, 0.5))));
        b.Add(LinhaConta.De("η", "1 + {e}²·{A}/{I}", cm.Eta[i], "", "0.000").T("e", m.Excentricidade[i], "cm", "0.00").T("A", cm.A, "cm²", "0").T("I", cm.I, "cm⁴", "0")
            .Com(v => 1 + v("e") * v("e") * v("A") / v("I")).Ref("e da resultante das cordoalhas"));
        b.Add(LinhaConta.De("ρp", "{Ap,tot}/{A}", cm.RhoP, "", "0.00000").T("Ap,tot", cm.ApTot, "cm²", "0.000").T("A", cm.A, "cm²", "0")
            .Com(v => v("Ap,tot") / v("A")));
        b.Add(LinhaConta.De("αp", "{Ep}/{Eci}", cm.AlfaP28, "", "0.000").T("Ep", rp.Ep, "MPa", "0").T("Eci", rp.Eci, "MPa", "0").Com(v => v("Ep") / v("Eci")));
        b.Add(LinhaConta.De("denominador", "(1 + {χ}) + (1 + 0,5·{φ})·{αp}·{η}·{ρp}", den, "", "0.0000")
            .T("χ", chi, "", "0.0000").T("φ", phi, "", "0.00").T("αp", cm.AlfaP28, "", "0.000").T("η", cm.Eta[i], "", "0.000").T("ρp", cm.RhoP, "", "0.00000")
            .Com(v => (1 + v("χ")) + (1 + 0.5 * v("φ")) * v("αp") * v("η") * v("ρp")));
        double scp = cg.SigmaCp0g[i];
        if (Math.Abs(scp - scg) > 1e-6)
            b.Add(LinhaConta.De("σc,p0g", "({P0}/{A} + {P0·e}·100·{eg}/{I} − {Mg1}·100·{eg}/{I}) × 10", scp, "MPa", "0.00")
                .T("P0", m.P0[i], "kN", "0.#").T("A", cm.A, "cm²", "0").T("P0·e", cm.Pe0[i] / 100, "kN·m", "0.##").T("eg", eg, "cm", "0.00").T("I", cm.I, "cm⁴", "0")
                .T("Mg1", mg1, "kN·m", "0.##")
                .Com(v => (v("P0") / v("A") + v("P0·e") * 100 * v("eg") / v("I") - v("Mg1") * 100 * v("eg") / v("I")) * 10)
                .Ref("com P0 e P0·e depois das perdas imediatas adotadas"));
        b.Add(LinhaConta.De("Δσcs", "{εcs}/1000·{Ep}/{den}", sg.PerdaRetracao[i], "MPa", "0.0").T("εcs", cm.EcsPorMil, "‰", "0.000").T("Ep", rp.Ep, "MPa", "0")
            .T("den", den, "", "0.0000").Com(v => v("εcs") / 1000 * v("Ep") / v("den")).Ref("retração"));
        b.Add(LinhaConta.De("Δσcc", "{αp}·{σc,p0g}·{φ}/{den}", sg.PerdaFluencia[i], "MPa", "0.0").T("αp", cm.AlfaP28, "", "0.000").T("σc,p0g", scp, "MPa", "0.00")
            .T("φ", phi, "", "0.00").T("den", den, "", "0.0000").Com(v => v("αp") * v("σc,p0g") * v("φ") / v("den"))
            .Ref("fluência; σc,p0g pela protensão P0 e pelo peso próprio"));
        b.Add(LinhaConta.De("Δσr", "{σp0}·{χ}/{den}", sg.PerdaRelaxacao[i], "MPa", "0.0").T("σp0", sg.Sigma0[i], "MPa", "0.0").T("χ", chi, "", "0.0000")
            .T("den", den, "", "0.0000").Com(v => v("σp0") * v("χ") / v("den")).Ref("relaxação"));
        double tot = sg.PerdaRetracao[i] + sg.PerdaFluencia[i] + sg.PerdaRelaxacao[i];
        b.Add(LinhaConta.De("σp∞", "{σp0} − ({Δσcs} + {Δσcc} + {Δσr})", sg.SigmaInf[i], "MPa", "0").T("σp0", sg.Sigma0[i], "MPa", "0.0")
            .T("Δσcs", sg.PerdaRetracao[i], "MPa", "0.0").T("Δσcc", sg.PerdaFluencia[i], "MPa", "0.0").T("Δσr", sg.PerdaRelaxacao[i], "MPa", "0.0")
            .Com(v => v("σp0") - (v("Δσcs") + v("Δσcc") + v("Δσr"))).Obs($"perdas progressivas {N(tot, "0.0")} MPa"));
        b.Add(LinhaConta.De("P∞,g", "{Ap}·{σp∞}/10", sg.PInf[i], "kN", "0.0").T("Ap", cg.Af[i], "cm²", "0.000").T("σp∞", sg.SigmaInf[i], "MPa", "0.0")
            .Com(v => v("Ap") * v("σp∞") / 10));
        if (gr.SigmaPi > 0)
            b.Add(LinhaConta.De("perda total", "(1 − {σp∞}/{σpi}) × 100", 100 * (1 - sg.SigmaInf[i] / gr.SigmaPi), "%", "0.0")
                .T("σp∞", sg.SigmaInf[i], "MPa", "0.0").T("σpi", gr.SigmaPi, "MPa", "0.0").Com(v => (1 - v("σp∞") / v("σpi")) * 100));
        return b;
    }

    // ------------------------------------------------------------------ tensões

    /// <summary>
    /// A seção, a combinação e o valor que governam um limite de tensão no modelo: o extremo (máximo na tração, mínimo na compressão) entre
    /// as combinações do limite, como a verificação (envoltória com a permanente).
    /// </summary>
    public static (CombinacaoProtensao Cb, int I, double V) Governante(ProtensaoModelo m, LimiteTensao lim)
    {
        CombinacaoProtensao cbG = lim.Combinacoes[0]; int iG = -1; double vG = double.NaN;
        foreach (var cb in lim.Combinacoes)
        {
            if (!m.Tensoes.TryGetValue(cb, out var t)) continue;
            var a = lim.Fibra == FibraTensao.Topo ? t.Topo : lim.Fibra == FibraTensao.Base ? t.Base : t.TopoCapa;
            if (a == null) continue;
            for (int i = 0; i < a.Length; i++)
            {
                double v = a[i]; if (double.IsNaN(v) || !lim.AplicaEm(i)) continue;   // D73: só onde o limite se aplica
                if (iG < 0 || (lim.Tracao ? v > vG : v < vG)) { iG = i; vG = v; cbG = cb; }
            }
        }
        return (cbG, iG, vG);
    }

    /// <summary>A tensão numa fibra decomposta em parcelas (a mesma soma que a conta fez), com o limite que ela confere.</summary>
    public static LinhaConta Decomposicao(ParcelasTensao p, FibraTensao fib, string grandeza = null)
    {
        grandeza ??= "σ " + NomeFibra(fib);
        bool mc = !double.IsNaN(p.Mc);
        if (fib == FibraTensao.TopoCapa)
            return LinhaConta.De(grandeza, "−{σMc,capa}", p.Capa, "MPa", "0.00").T("σMc,capa", -p.McCapa, "MPa", "0.00").Com(v => -v("σMc,capa"));
        bool topo = fib == FibraTensao.Topo;
        // parcelas em módulo, com o sinal na fórmula (tração +): topo = −σP + σPe − σM − σMc; base = −σP − σPe + σM + σMc
        string e = topo ? "−{σP} + {σPe} − {σM}" : "−{σP} − {σPe} + {σM}";
        var l = LinhaConta.De(grandeza, e + (mc ? (topo ? " − {σMc}" : " + {σMc}") : ""), topo ? p.Topo : p.Base, "MPa", "0.00")
            .T("σP", -p.PA, "MPa", "0.00").T("σPe", topo ? p.PeTopo : -p.PeBase, "MPa", "0.00").T("σM", topo ? -p.MTopo : p.MBase, "MPa", "0.00");
        if (mc) l.T("σMc", topo ? -p.McTopo : p.McBase, "MPa", "0.00");
        return l.Com(v => topo
            ? -v("σP") + v("σPe") - v("σM") - (mc ? v("σMc") : 0)
            : -v("σP") - v("σPe") + v("σM") + (mc ? v("σMc") : 0));
    }

    /// <summary>Decomposição completa da tensão que governa um limite: P, P·e, momentos por parcela, cada parcela e a soma (P6).</summary>
    public static BlocoConta TensaoQueGoverna(ResultadoProtensao rp, ProtensaoModelo m, LimiteTensao lim)
    {
        var (cb, i, v) = Governante(m, lim);
        var b = new BlocoConta();
        if (i < 0 || m.Contas == null || !m.Contas.Parcelas.TryGetValue(cb, out var arr) || arr[i] == null)
        {
            b.Titulo = $"{lim.Codigo} — {lim.Rotulo}: sem valor"; return b;
        }
        var p = arr[i]; var cm = m.Contas; var C = m.SecaoFinal;
        double uso = lim.Uso(v);
        if (Math.Abs(v) < 0.005 && Math.Abs(p.P) < 1e-6)
        {
            // valor nulo numa ponta sem protensão e sem momento: não há conta a mostrar
            b.Titulo = $"{lim.Codigo} — {lim.Rotulo}, {NomeFibra(lim.Fibra)}";
            b.Txt($"O extremo é σ = 0 em {Xs(m.X[i])} ({NomeComb(cb)}, {m.Nome.ToLowerInvariant()}): ponta sem protensão transferida e sem momento — " +
                  $"{(lim.Tracao ? "≤" : "≥")} {N(lim.Limite, "0.00")} MPa, {(lim.Atende(v) ? "atende" : lim.TextoExcede)}.");
            return b;
        }
        string sit = lim.Atende(v) ? (uso >= CriterioLimite.LimiarAtencao ? "atende, atenção" : "atende") : lim.TextoExcede;
        b.Titulo = $"{lim.Codigo} — {lim.Rotulo}, {NomeFibra(lim.Fibra)}: governa a combinação {NomeComb(cb)} em {Xs(m.X[i])} ({m.Nome.ToLowerInvariant()})";
        if (lim.Fibra != FibraTensao.TopoCapa)
        {
            bool topo = lim.Fibra == FibraTensao.Topo;
            double w = topo ? cm.Ws : cm.Wi;
            b.Add(LinhaConta.De("σP", "{P}/{A} × 10", -p.PA, "MPa", "0.00").T("P", p.P, "kN", "0.0").T("A", cm.A, "cm²", "0").Com(q => q("P") / q("A") * 10)
                .Ref($"P = {p.NomeP}"));
            b.Add(LinhaConta.De("σPe", "{P·e}/{W} × 1000", topo ? p.PeTopo : -p.PeBase, "MPa", "0.00")
                .T("P·e", p.Pe / 100, "kN·m", "0.00").T("W", w, "cm³", "0").Com(q => q("P·e") / q("W") * 1000));
            var lm = LinhaConta.De("M (peça)", string.Join(" + ", p.TermosM.Select(t => "{" + t.Nome + "}")), p.M / 100, "kN·m", "0.00");
            foreach (var (nome, val) in p.TermosM) lm.T(nome, val / 100, "kN·m", "0.00");
            b.Add(lm.Com(q => p.TermosM.Sum(t => q(t.Nome))).Ref("momentos que atuam na peça sozinha"));
            b.Add(LinhaConta.De("σM", "{M}/{W} × 1000", topo ? -p.MTopo : p.MBase, "MPa", "0.00")
                .T("M", p.M / 100, "kN·m", "0.00").T("W", w, "cm³", "0").Com(q => q("M") / q("W") * 1000));
        }
        if (!double.IsNaN(p.Mc))
        {
            var lc = LinhaConta.De("Mc (seção composta)", string.Join(" + ", p.TermosMc.Select(t => "{" + t.Nome + "}")), p.Mc / 100, "kN·m", "0.00");
            foreach (var (nome, val) in p.TermosMc) lc.T(nome, val / 100, "kN·m", "0.00");
            b.Add(lc.Com(q => p.TermosMc.Sum(t => q(t.Nome))).Ref("momentos que atuam depois da capa"));
            if (lim.Fibra == FibraTensao.TopoCapa)
                b.Add(LinhaConta.De("σMc,capa", "{nL}·{Mc}/{Ws,capa} × 1000", -p.McCapa, "MPa", "0.00").T("nL", C.NL, "", "0.000").T("Mc", p.Mc / 100, "kN·m", "0.00")
                    .T("Ws,capa", C.WsL, "cm³", "0").Com(q => q("nL") * q("Mc") / q("Ws,capa") * 1000).Ref("capa homogeneizada"));
            else
            {
                bool topo = lim.Fibra == FibraTensao.Topo;
                b.Add(LinhaConta.De("σMc", "{Mc}/{W} × 1000", topo ? -p.McTopo : p.McBase, "MPa", "0.00")
                    .T("Mc", p.Mc / 100, "kN·m", "0.00").T("W", topo ? C.WsB : C.WiB, "cm³", "0").Com(q => q("Mc") / q("W") * 1000)
                    .Ref("módulo da seção composta na fibra da peça"));
            }
        }
        b.Add(Decomposicao(p, lim.Fibra).Obs($"{(lim.Tracao ? "≤" : "≥")} {N(lim.Limite, "0.00")} MPa; uso {CriterioLimite.UsoTexto(uso)} — {sit}"));
        return b;
    }

    /// <summary>Uma linha por limite para a memória (P6): a decomposição na seção que governa, com o limite e o uso.</summary>
    public static LinhaConta LinhaDoLimite(ProtensaoModelo m, LimiteTensao lim)
    {
        var (cb, i, v) = Governante(m, lim);
        if (i < 0 || m.Contas == null || !m.Contas.Parcelas.TryGetValue(cb, out var arr) || arr[i] == null) return null;
        double uso = lim.Uso(v);
        if (Math.Abs(v) < 0.005 && Math.Abs(arr[i].P) < 1e-6)
            return LinhaConta.Texto_($"{lim.Codigo} {NomeFibra(lim.Fibra)}: o extremo é σ = 0 em {Xs(m.X[i])} ({NomeComb(cb)}; ponta sem protensão transferida e sem momento) — " +
                                     $"{lim.Rotulo}: {(lim.Tracao ? "≤" : "≥")} {N(lim.Limite, "0.00")} MPa, {(lim.Atende(v) ? "atende" : lim.TextoExcede)}.");
        string sit = lim.Atende(v) ? (uso >= CriterioLimite.LimiarAtencao ? "atende (atenção)" : "atende") : lim.TextoExcede;
        return Decomposicao(arr[i], lim.Fibra, $"{lim.Codigo} {NomeFibra(lim.Fibra)}, {NomeComb(cb)}, {Xs(m.X[i])}: σ")
            .Ref(lim.Referencia).Obs($"{lim.Rotulo}: {(lim.Tracao ? "≤" : "≥")} {N(lim.Limite, "0.00")} MPa; uso {CriterioLimite.UsoTexto(uso)} — {sit}");
    }

    // ------------------------------------------------------------------ flexão

    /// <summary>Estação da verificação de um código no modelo (pelo x do item), ou −1.</summary>
    public static int EstacaoDe(ProtensaoModelo m, string codigo)
    {
        var it = m.Itens.FirstOrDefault(q => q.Codigo == codigo);
        return it == null || double.IsNaN(it.X) ? -1 : Array.IndexOf(m.X, it.X);
    }

    /// <summary>ELU de flexão na seção de menor MRd/MSd (a da KP20): MSd, o estado último das camadas e o MRd (P7).</summary>
    public static BlocoConta FlexaoQueGoverna(ResultadoProtensao rp, ProtensaoModelo m, double gamaG, double gamaQ)
    {
        var b = new BlocoConta();
        int i = EstacaoDe(m, "KP20");
        var cm = m.Contas;
        if (i < 0 || cm == null) { b.Titulo = "ELU de flexão: sem seção"; return b; }
        b.Titulo = $"ELU de flexão na seção de menor MRd/MSd: {Xs(m.X[i])} ({m.Nome.ToLowerInvariant()})";
        var (fg, fq, fh) = cm.CombinacaoMSd[i];
        double mg = m.Mg1[i] + m.MgL[i] + m.Mg2[i];
        b.Add(LinhaConta.De("MSd", "{γg}·({Mg1} + {Mg,laje} + {Mg2}) + {γp}·{Mh∞} + {γq}·{Mq}", m.MSd[i], "kN·m", "0.0")
            .T("γg", fg, "", "0.##").T("Mg1", m.Mg1[i], "kN·m", "0.00").T("Mg,laje", m.MgL[i], "kN·m", "0.00").T("Mg2", m.Mg2[i], "kN·m", "0.00")
            .T("γp", fh, "", "0.##").T("Mh∞", m.MhInf[i], "kN·m", "0.00").T("γq", fq, "", "0.##").T("Mq", Math.Max(m.Mq[i], 0), "kN·m", "0.00")
            .Com(q => q("γg") * (q("Mg1") + q("Mg,laje") + q("Mg2")) + q("γp") * q("Mh∞") + q("γq") * q("Mq"))
            .Ref("NBR 6118, Tabela 11.1; a maior entre γg ou 1,0, γq ou 0 e γp = 1,2 ou 0,9 no hiperestático"));
        int iR = cm.Flexao.ContainsKey(i) ? i : cm.Flexao.Keys.OrderBy(k => Math.Abs(k - i)).ThenBy(k => k).First();
        if (iR != i)
        {
            int i0 = cm.Flexao.Keys.Where(k => k <= i).DefaultIfEmpty(cm.Flexao.Keys.Min()).Max(), i1 = cm.Flexao.Keys.Where(k => k >= i).DefaultIfEmpty(cm.Flexao.Keys.Max()).Min();
            double t = i1 > i0 ? (double)(i - i0) / (i1 - i0) : 0;
            b.Add(LinhaConta.De("MRd", "{MRd0} + ({MRd1} − {MRd0})·{t}", m.MRd[i], "kN·m", "0.0")
                .T("MRd0", m.MRd[i0], "kN·m", "0.0").T("MRd1", m.MRd[i1], "kN·m", "0.0").T("t", t, "", "0.###")
                .Com(q => q("MRd0") + (q("MRd1") - q("MRd0")) * q("t"))
                .Ref($"interpolado entre as seções resolvidas {Xs(m.X[i0])} e {Xs(m.X[i1])} (o estado último é resolvido a cada {cm.PassoFlexao} estações)"));
        }
        var d = cm.Flexao[iR];
        b.Txt($"Estado último da seção {Xs(m.X[iR])}: parábola-retângulo, εcu = {N(d.Ecu * 1000, "0.00")} ‰; cada grupo de cordoalhas é uma camada com o pré-alongamento " +
              "εp,pré = 0,9·σp∞/Ep + εc,p (γp = 0,9), mais a deformação da flexão εf = κ·(d − x); a tensão sai da lei do aço de protensão e fica limitada pela ancoragem (9.4.5.3).");
        b.Add(LinhaConta.De("κ", d.Dominio2 ? "0,010/({dmáx} − {x})" : "{εcu}/{x}", d.Kappa * 1000, "‰/cm", "0.0000")
            .T("dmáx", d.DMax, "cm", "0.00").T("x", d.X, "cm", "0.00").T("εcu", d.Ecu * 1000, "‰", "0.00")
            .Com(q => d.Dominio2 ? 10 / (q("dmáx") - q("x")) : q("εcu") / q("x"))
            .Ref(d.Dominio2 ? "domínio 2: a camada mais funda chega a 10 ‰" : "domínio 3/4: o concreto chega a εcu")
            .Obs($"x = {N(d.X, "0.00")} cm do topo, pelo equilíbrio ΣF = Cc"));
        b.Cabecalho = new List<string> { "Camada", "A (cm²)", "d (cm)", "εp,pré (‰)", "εf (‰)", "ε total (‰)", "σ (MPa)", "limite ancoragem (MPa)", "F = A·σ (kN)", "F·d (kN·m)" };
        b.Tabela = d.Camadas.Select(c => new List<string>
        {
            c.Nome, N(c.A, "0.000"), N(c.D, "0.00"), c.Protensao ? N(c.EpsPre * 1000, "0.000") : "—", N(c.EpsFlexao * 1000, "0.000"),
            N((c.EpsPre + c.EpsFlexao) * 1000, "0.000"), N(c.Sigma * 10, "0"), c.Protensao && !double.IsInfinity(c.Cap) ? N(c.Cap * 10, "0") : c.Protensao ? "ancorada" : "—", N(c.A * c.Sigma, "0.0"), N(c.A * c.Sigma * c.D / 100, "0.00"),
        }).ToList();
        double sF = d.Camadas.Sum(c => c.A * c.Sigma), sM = d.Camadas.Sum(c => c.A * c.Sigma * c.D) / 100;
        b.Add(LinhaConta.De("ΣF", "soma da tabela", sF, "kN", "0.0").Obs($"igual à resultante do concreto comprimido Cc = {N(d.Cc, "0.0")} kN (equilíbrio)"));
        b.Add(LinhaConta.De("zc", "{Mc}·100/{Cc}", d.Mc / d.Cc, "cm", "0.00").T("Mc", d.Mc / 100, "kN·m", "0.00").T("Cc", d.Cc, "kN", "0.0")
            .Com(q => q("Mc") * 100 / q("Cc")).Ref("profundidade da resultante do concreto a partir do topo"));
        // MRd = Σ A·σ·d − Cc·zc (a conta da resultante, na ordem de Estado)
        b.Add(LinhaConta.De("MRd", "{ΣF·d} − {Cc}·{zc}/100", d.MRd / 100, "kN·m", "0.0").T("ΣF·d", sM, "kN·m", "0.00").T("Cc", d.Cc, "kN", "0.0")
            .T("zc", d.Mc / d.Cc, "cm", "0.00").Com(q => q("ΣF·d") - q("Cc") * q("zc") / 100).Ref("NBR 6118, 17.2.2")
            .Obs(iR == i ? $"MRd/MSd = {N(m.MRd[i] / m.MSd[i], "0.00")}" : $"nesta seção resolvida; na seção da verificação MRd/MSd = {N(m.MRd[i] / m.MSd[i], "0.00")}"));
        b.Add(LinhaConta.De("x/d", "{x}/{d,ef}", d.X / d.DEff, "", "0.000").T("x", d.X, "cm", "0.00").T("d,ef", d.DEff, "cm", "0.00").Com(q => q("x") / q("d,ef"))
            .Ref("d,ef = CG das camadas tracionadas ponderado por A·fyd"));
        return b;
    }

    // ------------------------------------------------------------------ cisalhamento

    /// <summary>Cisalhamento na seção de maior VSd/VRd2 (a da KP26) e, se for outra, na de maior Asw/s: d, bw, VRd2, Vc0, M0, Vc e Asw/s (P8).</summary>
    public static List<BlocoConta> CortanteQueGoverna(ResultadoProtensao rp, ProtensaoModelo m)
    {
        var l = new List<BlocoConta>();
        int iV = EstacaoDe(m, "KP26");
        if (iV >= 0) l.Add(CortanteEm(m, iV, "maior VSd/VRd2"));
        // D73: entre os apoios e fora do dente (da face do recorte para dentro)
        int iA = Enumerable.Range(0, m.X.Length).Where(j => m.X[j] >= Math.Max(m.Xa, m.XIniCortante) - 1e-6 && m.X[j] <= Math.Min(m.Xb, m.XFimCortante) + 1e-6)
            .OrderByDescending(j => m.Asw[j]).ThenBy(j => j).FirstOrDefault();
        if (iA != iV && m.X.Length > 0 && !(iV >= 0 && Math.Abs(m.Asw[iA] - m.Asw[iV]) < 1e-4 * Math.Max(1, m.Asw[iV]) && Math.Abs(m.VSd[iA] - m.VSd[iV]) < 1e-4 * Math.Max(1, m.VSd[iV])))
            l.Add(CortanteEm(m, iA, "maior Asw/s entre os apoios"));
        // a seção a d do apoio esquerdo (a protensão já transferida entra no Vc pelo M0)
        double xd = m.Xa + m.AlturaUtil[m.IMeio];
        bool noDente = xd < m.XIniCortante - 1e-6;   // D73: dentro do dente, a face do recorte
        if (noDente) xd = m.XIniCortante;
        int iD = Enumerable.Range(0, m.X.Length).OrderBy(j => Math.Abs(m.X[j] - xd)).First();
        if (iD != iV && iD != iA) l.Add(CortanteEm(m, iD, noDente ? "face do recorte do dente esquerdo" : "a d do apoio esquerdo"));
        return l;
    }

    public static BlocoConta CortanteEm(ProtensaoModelo m, int i, string porque)
    {
        var cm = m.Contas; var b = new BlocoConta { Titulo = $"Cisalhamento na seção de {porque}: {Xs(m.X[i])} ({m.Nome.ToLowerInvariant()})" };
        double d = m.AlturaUtil[i], bw = m.Bw[i];
        if (cm.Usa08h)
            b.Add(LinhaConta.De("d", "máx({d,ef}; 0,8·{h})", d, "cm", "0.00").T("d,ef", m.DEfetiva[i], "cm", "0.00").T("h", cm.AlturaTotal, "cm", "0.##")
                .Com(q => Math.Max(q("d,ef"), 0.8 * q("h"))).Ref("com armadura passiva; d,ef das camadas tracionadas no ELU"));
        else b.Add(LinhaConta.De("d", "{d,ef}", d, "cm", "0.00").T("d,ef", m.DEfetiva[i], "cm", "0.00").Com(q => q("d,ef")).Ref("d das camadas tracionadas no ELU"));
        b.Txt($"bw = {N(bw, "0.0")} cm: a menor largura da peça ao longo de d.");
        b.Add(LinhaConta.De("VRd2", "0,27·{αv2}·{fcd}·{bw}·{d}/10", m.VRd2[i], "kN", "0.0").T("αv2", cm.Alfav2, "", "0.000").T("fcd", cm.Fcd * 10, "MPa", "0.00")
            .T("bw", bw, "cm", "0.0").T("d", d, "cm", "0.00").Com(q => 0.27 * q("αv2") * q("fcd") * q("bw") * q("d") / 10).Ref("NBR 6118, 17.4.2.2")
            .Obs($"VSd = {N(m.VSd[i], "0.0")} kN; VSd/VRd2 = {N(m.VSd[i] / m.VRd2[i], "0.00")}"));
        b.Add(LinhaConta.De("Vc0", "0,6·{fctd}·{bw}·{d}/10", m.Vc0[i], "kN", "0.0").T("fctd", cm.Fctd * 10, "MPa", "0.000").T("bw", bw, "cm", "0.0").T("d", d, "cm", "0.00")
            .Com(q => 0.6 * q("fctd") * q("bw") * q("d") / 10).Ref("NBR 6118, 17.4.2.2 b"));
        bool neg = cm.NegativoDomina[i];
        double w0 = neg ? cm.W0Topo : cm.W0Base;
        string bordo = neg ? "topo (o momento negativo domina)" : "base";
        b.Add(LinhaConta.De("σp,descomp.", neg ? "0,9·({P∞}/{A} − {P∞·e}/{Ws}) × 10" : "0,9·({P∞}/{A} + {P∞·e}/{Wi}) × 10", cm.SigmaDescomp[i] * 10, "MPa", "0.00")
            .T("P∞", m.PInf[i], "kN", "0.0").T("A", cm.A, "cm²", "0").T("P∞·e", cm.PeInf[i], "kN·cm", "0").T(neg ? "Ws" : "Wi", neg ? cm.Ws : cm.Wi, "cm³", "0")
            .Com(q => neg ? 0.9 * (q("P∞") / q("A") - q("P∞·e") / q("Ws")) * 10 : 0.9 * (q("P∞") / q("A") + q("P∞·e") / q("Wi")) * 10)
            .Ref($"compressão da protensão no {bordo}, γp = 0,9"));
        b.Add(LinhaConta.De("M0", "máx(0; {σp}·{W0}/1000)", m.M0[i], "kN·m", "0.00").T("σp", cm.SigmaDescomp[i] * 10, "MPa", "0.000").T("W0", w0, "cm³", "0")
            .Com(q => Math.Max(0, q("σp") * q("W0") / 1000)).Ref("momento de descompressão, W0 da seção final"));
        b.Add(LinhaConta.De("Vc", "mín({Vc0}·(1 + {M0}/{MSd,máx}); 2·{Vc0})", m.Vc[i], "kN", "0.0").T("Vc0", m.Vc0[i], "kN", "0.00").T("M0", m.M0[i], "kN·m", "0.00")
            .T("MSd,máx", cm.MSdVc[i] / 100, "kN·m", "0.00").Com(q => Math.Min(2 * q("Vc0"), q("Vc0") * (1 + q("M0") / Math.Max(q("MSd,máx"), 1e-6))))
            .Ref("NBR 6118, 17.4.2.2 b; MSd,máx = o maior do semitramo da seção"));
        b.Add(LinhaConta.De("Asw/s (cortante)", "máx(0; {VSd} − {Vc})·1000/(0,9·{d}·{fywd})", cm.AswCortante[i] * 100, "cm²/m", "0.00")
            .T("VSd", m.VSd[i], "kN", "0.0").T("Vc", m.Vc[i], "kN", "0.0").T("d", d, "cm", "0.00").T("fywd", cm.Fywd * 10, "MPa", "0")
            .Com(q => Math.Max(0, q("VSd") - q("Vc")) * 1000 / (0.9 * q("d") * q("fywd"))));
        b.Add(LinhaConta.De("Asw/s (mínimo)", "{ρsw,mín}·{bw,méd}", cm.AswMinimo[i] * 100, "cm²/m", "0.00").T("ρsw,mín", cm.RhoSwMin * 100, "%", "0.0000")
            .T("bw,méd", cm.BwMedio[i], "cm", "0.0").Com(q => q("ρsw,mín") * q("bw,méd")).Ref("NBR 6118, 17.4.1.1.1: 0,2·fctm/fywk; bw médio da alma ao longo de d"));
        b.Add(LinhaConta.De("Asw/s", "máx({cortante}; {mínimo})", m.Asw[i], "cm²/m", "0.00").T("cortante", cm.AswCortante[i] * 100, "cm²/m", "0.00")
            .T("mínimo", cm.AswMinimo[i] * 100, "cm²/m", "0.00").Com(q => Math.Max(q("cortante"), q("mínimo")))
            .Obs("sem torção e suspensão; com elas, ver a verificação KP27"));
        return b;
    }

    // ------------------------------------------------------------------ fissuras

    /// <summary>Abertura de fissuras de cada camada de controle na seção crítica (17.3.3.2), com as duas expressões e a menor.</summary>
    public static BlocoConta Fissuras(ProtensaoModelo m)
    {
        var b = new BlocoConta();
        if (m.FissuraCritica.Count == 0) return b;
        b.Titulo = $"Abertura de fissuras na seção crítica: {Xs(m.FissuraCritica[0].X)} ({m.Nome.ToLowerInvariant()}, combinação frequente, estádio II com αe = 15)";
        foreach (var f in m.FissuraCritica)
        {
            b.Txt($"{f.Nome}{(f.Negativo ? " (momento negativo)" : "")}: σs = {N(f.SigmaS, "0")} MPa; Acr = {N(f.Acr, "0")} cm²; ρr = {N(f.Rho, "0.0000")}; φ = {N(f.Phi, "0.#")} mm; η1 = {N(f.Eta1, "0.##")}.");
            b.Add(LinhaConta.De("wk1", "{φ}/(12,5·{η1})·{σs}/{Es}·3·{σs}/{fctm}", f.Wk1, "mm", "0.000").T("φ", f.Phi, "mm", "0.#").T("η1", f.Eta1, "", "0.##")
                .T("σs", f.SigmaS, "MPa", "0.0").T("Es", f.Es, "MPa", "0").T("fctm", f.Fctm, "MPa", "0.000")
                .Com(q => q("φ") / (12.5 * q("η1")) * q("σs") / q("Es") * 3 * q("σs") / q("fctm")).Ref("NBR 6118, 17.3.3.2"));
            b.Add(LinhaConta.De("wk2", "{φ}/(12,5·{η1})·{σs}/{Es}·(4/{ρr} + 45)", f.Wk2, "mm", "0.000").T("φ", f.Phi, "mm", "0.#").T("η1", f.Eta1, "", "0.##")
                .T("σs", f.SigmaS, "MPa", "0.0").T("Es", f.Es, "MPa", "0").T("ρr", f.Rho, "", "0.00000")
                .Com(q => q("φ") / (12.5 * q("η1")) * q("σs") / q("Es") * (4 / q("ρr") + 45)));
            b.Add(LinhaConta.De("wk", "mín({wk1}; {wk2})", f.Wk, "mm", "0.000").T("wk1", f.Wk1, "mm", "0.000").T("wk2", f.Wk2, "mm", "0.000")
                .Com(q => Math.Min(q("wk1"), q("wk2"))).Obs("limite 0,2 mm no nível 1 (Tabela 13.4); nos níveis 2 e 3, informativo"));
        }
        return b;
    }

    /// <summary>Todos os blocos do modelo (para os testes conferirem que as linhas fecham).</summary>
    public static IEnumerable<BlocoConta> Todos(ResultadoProtensao rp, ProtensaoModelo m, double gamaG, double gamaQ)
    {
        for (int g = 0; g < rp.Grupos.Count; g++) yield return PerdasGrupo(rp, m, g, m.IMeio);
        foreach (var lim in m.LimitesTensao) yield return TensaoQueGoverna(rp, m, lim);
        yield return FlexaoQueGoverna(rp, m, gamaG, gamaQ);
        foreach (var b in CortanteQueGoverna(rp, m)) yield return b;
        yield return Fissuras(m);
    }
}
