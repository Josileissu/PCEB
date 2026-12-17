using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// Verificações deste modelo (KP1 a KP33; a KP30, da fretagem, é comum aos modelos e fica no CalculoProtensao).
internal sealed partial class CalculoModeloProtensao
{
    private void Verificar()
    {
        VerificarAco();           // KP1, KP2
        VerificarAto();           // KP3 a KP8
        VerificarConcretagem();   // KP9 a KP13
        VerificarServico();       // KP14 a KP18
        VerificarFissuras();      // KP19
        VerificarFlexao();        // KP20 a KP25, KP32 a KP34
        VerificarCortante();      // KP26
        VerificarFlechas();       // KP28, KP29
        VerificarAncoragem();     // KP31
    }

    /// <summary>A tolerância única das verificações (D73).</summary>
    private static bool Ate(double v, double lim, bool maximo) => ToleranciaVerificacao.Atende(v, lim, maximo);

    private string Xs(int i) => $"x = {N(x[i], "0")} cm";

    private ItemVerificacao Add(string cod, string grupo, string desc, double val, double lim, bool? ok, string unid, int i, string sentido, string refer, string solic = "", string dica = "", string fmt = "0.00")
    {
        var q = new ItemVerificacao
        {
            Codigo = cod, Grupo = grupo, Descricao = desc, Valor = val, Limite = lim, Ok = ok, Unidade = unid, X = i >= 0 ? x[i] : double.NaN,
            Sentido = sentido, Referencia = refer, Solicitacao = solic, Dica = dica, Formato = fmt,
        };
        m.Itens.Add(q);
        return q;
    }

    private static string FibNm(bool topo) => topo ? "topo da viga" : "base da viga";

    private static string CNome(CombinacaoProtensao cb) => cb == CombinacaoProtensao.Rara ? "rara" : cb == CombinacaoProtensao.Frequente ? "frequente" : "quase permanente";

    private double Psi(CombinacaoProtensao cb) => cb == CombinacaoProtensao.Rara ? 1 : cb == CombinacaoProtensao.Frequente ? psi1 : psi2;

    private string SolEls(CombinacaoProtensao cb, int i) =>
        $"P∞ = {N(PInf[i], "0")} kN; Mg = {N((Mg1[i] + MgL[i] + Mg2[i]) / 100, "0.0")} kN·m; ψ·Mq = {N(Psi(cb))} × {N(Mq[i] / 100, "0.0")} kN·m ({Xs(i)})";

    private void VerificarAco()
    {
        double sLim = 0.77 * c.Fptk;
        for (int g = 0; g < ng; g++)
        {
            var gr = gs[g];
            string nomeG = $"grupo {gr.Linha} ({gr.Quantidade} ø{N(gr.Bitola, "0.0")}, fiada {gr.Fiada})";
            Add("KP1", "Tensões no aço", $"Tensão inicial σpi = F/Ap, {nomeG}", gr.SigmaPi, sLim, Ate(gr.SigmaPi, sLim, true), "MPa", -1, "≤",
                "NBR 6118, 9.6.1.2.1 (pré-tração, Errata 1: 0,77·fptk)", $"F = {N(gr.ForcaTf)} tf por cordoalha (1 tf = 10 kN); Ap = {N(gr.Ap1, "0.000")} cm²",
                "Diminua a força por cordoalha.", "0");
            int im = Ext(sP0[g], true);
            Add("KP2", "Tensões no aço", $"σp0 depois das perdas imediatas, {nomeG}", sP0[g][im] * 10, 0.74 * c.Fptk, Ate(sP0[g][im] * 10, 0.74 * c.Fptk, true), "MPa", im, "≤",
                "NBR 6118, 9.6.1.2.2", $"σpi = {N(gr.SigmaPi, "0")} MPa − acomodação − relaxação inicial − encurtamento elástico", "Diminua a força por cordoalha.", "0");
        }
    }

    /// <summary>
    /// Registra um limite de tensão (D71): o mesmo objeto decide a verificação (Atende) e colore as células das tabelas da janela.
    /// Valores em MPa (as tensões internas × 10, como as séries do <see cref="ProtensaoModelo"/>).
    /// </summary>
    private LimiteTensao Limite(string cod, string rotulo, string refer, FibraTensao fib, bool tracao, double limMPa, params CombinacaoProtensao[] cbs)
    {
        var l = new LimiteTensao
        {
            Codigo = cod, Rotulo = rotulo, Referencia = refer, Fibra = fib, Tracao = tracao, Limite = limMPa, Combinacoes = cbs,
            Escala = fctf * 10,
        };
        m.LimitesTensao.Add(l);
        return l;
    }

    private static FibraTensao Fib(bool topo) => topo ? FibraTensao.Topo : FibraTensao.Base;

    internal const string AvisoTopoFissurado = "Topo fissurado no ato da protensão";

    private void VerificarAto()
    {
        foreach (bool topo in new[] { true, false })
        {
            var a = topo ? st[CombinacaoProtensao.Ato].Topo : st[CombinacaoProtensao.Ato].Base;
            int iT = Ext(a, true), iC = Ext(a, false);
            string sol0(int i) => $"γp·P0 = {N(gp)} × {N(P0[i], "0")} kN; Mg1 = {N(Mg1[i] / 100, "0.0")} kN·m, peça isostática ({Xs(i)})";
            var lT = Limite(topo ? "KP3" : "KP4", "Tração no ato: 1,2·fctm,j", "NBR 6118, 17.2.4.3.2 b", Fib(topo), true, limAtoT * 10, CombinacaoProtensao.Ato);
            // D85: no topo, a opção da viga admite a fissura no ato (a armadura superior, KP7, absorve toda a tração): "conferir", com aviso
            lT.Tolerado = topo && TemplateVigaPreMoldada.TopoPodeFissurarNoAto(c.V);
            bool fissura = lT.Tolerado && !lT.Atende(a[iT] * 10);
            Add(topo ? "KP3" : "KP4", "Ato da protensão", $"Tração no ato, {FibNm(topo)}{(fissura ? " (topo fissurado, admitido pela opção da viga)" : "")}", a[iT] * 10, limAtoT * 10,
                lT.Situacao(a[iT] * 10), "MPa", iT, "≤", "NBR 6118, 17.2.4.3.2 b", sol0(iT),
                fissura ? "O topo fissura no ato: a armadura superior (KP7) tem de absorver toda a tração. Para não fissurar: cordoalhas superiores, isolamento nas pontas ou fcj maior."
                : topo ? "Ponha cordoalhas superiores, isole mais cordoalhas nas pontas ou detalhe a armadura do ato (KP7)." : "Detalhe a armadura do ato (KP8).");
            if (fissura && !c.R.Avisos.Any(q => q.StartsWith(AvisoTopoFissurado)))
                c.R.Avisos.Add($"{AvisoTopoFissurado}: tração de {N(a[iT] * 10)} MPa > 1,2·fctm,j = {N(limAtoT * 10)} MPa ({Xs(iT)}). Admitido pela opção " +
                               "\"Tração no topo no ato da protensão\" (critério de projeto, fora da verificação simplificada da NBR 6118, 17.2.4.3.2 b): " +
                               "a armadura superior (KP7) absorve toda a tração; confira as fissuras do topo no saque e na estocagem.");
            var lC = Limite(topo ? "KP5" : "KP6", "Compressão no ato: 0,7·fcj", "NBR 6118, 17.2.4.3.2 a", Fib(topo), false, limAtoC * 10, CombinacaoProtensao.Ato);
            Add(topo ? "KP5" : "KP6", "Ato da protensão", $"Compressão no ato, {FibNm(topo)}", a[iC] * 10, limAtoC * 10, lC.Atende(a[iC] * 10), "MPa", iC, "≥",
                "NBR 6118, 17.2.4.3.2 a", sol0(iC), "Aumente o fcj da liberação ou isole cordoalhas nas pontas.");
        }
        int iAt = Ext(AsAtoT, true), iAb = Ext(AsAtoB, true);
        if (AsAtoT[iAt] > 0)
            Add("KP7", "Ato da protensão", $"Armadura superior para a tração no ato (Δσs ≤ {N(ep.SigmaAtoArmaduraMPa, "0")} MPa)", pas.AsSup, AsAtoT[iAt], Ate(pas.AsSup, AsAtoT[iAt], false), "cm²", iAt, "≥",
                "NBR 6118, 17.2.4.3.2 c", $"resultante de tração no topo, estádio I ({Xs(iAt)})", "Aumente a armadura superior da peça.");
        if (AsAtoB[iAb] > 0)
            Add("KP8", "Ato da protensão", $"Armadura inferior para a tração no ato (Δσs ≤ {N(ep.SigmaAtoArmaduraMPa, "0")} MPa)", pas.As, AsAtoB[iAb], Ate(pas.As, AsAtoB[iAb], false), "cm²", iAb, "≥",
                "NBR 6118, 17.2.4.3.2 c", $"resultante de tração na base, estádio I ({Xs(iAb)})", "Aumente a armadura inferior.");
    }

    private void VerificarConcretagem()
    {
        if (!comp || esc) return;
        foreach (bool topo in new[] { true, false })
        {
            var a0 = topo ? st[CombinacaoProtensao.ConcretagemInicio].Topo : st[CombinacaoProtensao.ConcretagemInicio].Base;
            var a1 = topo ? st[CombinacaoProtensao.ConcretagemInfinito].Topo : st[CombinacaoProtensao.ConcretagemInfinito].Base;
            var envT = a0.Select((s, i) => Math.Max(s, a1[i])).ToArray(); var envC = a0.Select((s, i) => Math.Min(s, a1[i])).ToArray();
            int iT = Ext(envT, true), iC = Ext(envC, false);
            string sc(int i) => $"P0 e P∞; Mg1 + Mg,laje + Mq,constr = {N((Mg1[i] + MgL[i] + Mqc[i]) / 100, "0.0")} kN·m ({Xs(i)})";
            var lT = Limite(topo ? "KP9" : "KP10", "Tração na concretagem da capa: α·fctk,inf", "NBR 6118, 17.2.4.3 e NBR 9062", Fib(topo), true, fctf * 10,
                CombinacaoProtensao.ConcretagemInicio, CombinacaoProtensao.ConcretagemInfinito);
            Add(topo ? "KP9" : "KP10", "Concretagem da capa", $"Tração na concretagem da capa, {FibNm(topo)}", envT[iT] * 10, fctf * 10, lT.Atende(envT[iT] * 10), "MPa", iT, "≤",
                "NBR 6118, 17.2.4.3 e NBR 9062", sc(iT), "Escore a viga na concretagem ou reveja a protensão.");
            var lC = Limite(topo ? "KP11" : "KP12", "Compressão na concretagem da capa: 0,6·fck", "NBR 6118, 17.2.4.3 e NBR 9062", Fib(topo), false, -0.6 * c.Fck * MPa * 10,
                CombinacaoProtensao.ConcretagemInicio, CombinacaoProtensao.ConcretagemInfinito);
            Add(topo ? "KP11" : "KP12", "Concretagem da capa", $"Compressão na concretagem da capa, {FibNm(topo)}", envC[iC] * 10, -0.6 * c.Fck, lC.Atende(envC[iC] * 10), "MPa", iC, "≥",
                "NBR 6118, 17.2.4.3 e NBR 9062", sc(iC), "Reveja a protensão.");
        }
        int iF = 0; double w = double.PositiveInfinity;
        for (int i = 1; i < NU; i++) { double rr = MRdC[i] / Math.Max(MsdCons(i), 1e-4); if (rr < w) { w = rr; iF = i; } }
        Add("KP13", "Concretagem da capa", "ELU na concretagem: MSd ≤ MRd da seção pré-moldada", MsdCons(iF) / 100, MRdC[iF] / 100, Ate(MsdCons(iF), MRdC[iF], true), "kN·m", iF, "≤",
            "NBR 6118, Tabela 11.1 (γg = 1,3; γq = 1,2)", $"Md = 1,3·(Mg1 + Mg,laje) + 1,2·Mq,constr = {N(MsdCons(iF) / 100, "0.0")} kN·m", "Escore a viga ou aumente a armadura.", "0.0");
    }

    /// <summary>Serviço pelo nível de protensão (Tabela 13.4).</summary>
    private void VerificarServico()
    {
        var combosEls = c.Nivel == 3 ? new[] { (CombinacaoProtensao.Rara, "F"), (CombinacaoProtensao.Frequente, "D") }
                      : c.Nivel == 2 ? new[] { (CombinacaoProtensao.Frequente, "F"), (CombinacaoProtensao.QuasePermanente, "D") }
                      : new[] { (CombinacaoProtensao.Frequente, "W") };
        // D73 (A7.4c): a dica depende da fibra — tração no TOPO não se resolve aumentando a protensão (piora); na base, sim
        const string dicaTopo = "Tração no topo: diminua a protensão nas pontas (isole cordoalhas), ponha cordoalhas ou armadura passiva superior " +
                                "(aumentar a protensão piora o topo).";
        // D73 (A7.4a): o ELS-D só onde há protensão transferida (P∞ > 0); onde P = 0 a seção é de concreto armado e a descompressão não se aplica
        var comP = PInf.Select(p => p > 1e-6).ToArray();
        foreach (var (cb, tp) in combosEls)
            foreach (bool topo in new[] { true, false })
            {
                var a = EnvT(cb, t => topo ? t.Topo : t.Base);
                int iT = Ext(a, true);
                if (tp == "F")
                {
                    var lF = Limite(topo ? "KP14" : "KP15", $"ELS-F ({CNome(cb)}): tração ≤ α·fctk,inf", "NBR 6118, 13.4.2 e Tabela 13.4", Fib(topo), true, fctf * 10,
                        cb, CombinacaoProtensao.Permanente);
                    Add(topo ? "KP14" : "KP15", "Serviço", $"ELS-F ({CNome(cb)}): tração no {FibNm(topo)} ≤ α·fctk,inf", a[iT] * 10, fctf * 10, lF.Atende(a[iT] * 10), "MPa", iT, "≤",
                        "NBR 6118, 13.4.2 e Tabela 13.4", SolEls(cb, iT), topo ? dicaTopo : "Aumente a protensão (ou a altura da viga).");
                }
                else if (tp == "D")
                {
                    // descompressão: limite 0 (a tolerância única de 0,1 % de fct,f, D73), só nas estações com protensão transferida
                    var lD = Limite(topo ? "KP16" : "KP17", $"ELS-D ({CNome(cb)}): sem tração onde há protensão", "NBR 6118, 13.4.2 e Tabela 13.4", Fib(topo), true, 0,
                        cb, CombinacaoProtensao.Permanente);
                    lD.Aplica = comP;
                    int iD = -1;
                    for (int i = 0; i < n; i++) if (comP[i] && (iD < 0 || a[i] > a[iD])) iD = i;
                    if (iD < 0) continue;   // sem protensão transferida em lugar nenhum
                    var q = Add(topo ? "KP16" : "KP17", "Serviço", $"ELS-D ({CNome(cb)}): sem tração no {FibNm(topo)} (onde há protensão transferida)", a[iD] * 10, 0,
                        lD.Atende(a[iD] * 10), "MPa", iD, "≤", "NBR 6118, 13.4.2 e Tabela 13.4", SolEls(cb, iD), topo ? dicaTopo : "Aumente a protensão.");
                    q.UsoExibido = lD.Uso(a[iD] * 10);
                }
            }
        if (c.Nivel >= 2)
        {
            var cc = new List<(CombinacaoProtensao Cb, double Lv, double LvL)>
            {
                (CombinacaoProtensao.QuasePermanente, -0.45 * c.Fck, -0.45 * c.FckL), (CombinacaoProtensao.Frequente, -0.6 * c.Fck, -0.6 * c.FckL),
            };
            if (c.Nivel == 3) cc.Add((CombinacaoProtensao.Rara, -0.6 * c.Fck, -0.6 * c.FckL));
            foreach (var (cb, lv, lvL) in cc)
                foreach (int fib in comp ? new[] { 0, 1, 2 } : new[] { 0, 1 })
                {
                    var a = EnvC(cb, t => fib == 0 ? t.Topo : fib == 1 ? t.Base : t.TopoCapa);
                    int iC = Ext(a, false); double l = fib == 2 ? lvL : lv;
                    var lc = Limite("KP18", $"Compressão ({CNome(cb)}): {(cb == CombinacaoProtensao.QuasePermanente ? "0,45" : "0,6")}·fck{(fib == 2 ? " da capa" : "")}",
                        "NBR 6118, 17.2.4.4.1", fib == 0 ? FibraTensao.Topo : fib == 1 ? FibraTensao.Base : FibraTensao.TopoCapa, false, l, cb, CombinacaoProtensao.Permanente);
                    Add("KP18", "Serviço", $"Compressão ({CNome(cb)}), {(fib == 0 ? "topo da viga" : fib == 1 ? "base da viga" : "topo da capa")}", a[iC] * 10, l, lc.Atende(a[iC] * 10),
                        "MPa", iC, "≥", "NBR 6118, 17.2.4.4.1", SolEls(cb, iC), "Reveja a protensão ou a seção.");
                }
        }
    }

    private void VerificarFissuras()
    {
        if (c.Nivel != 1) return;
        if (nFalta > 0)
            Add("KP19", "Serviço", "Abertura de fissuras wk (frequente): não calculada em trecho fissurado", wkArr.Where(w => !double.IsNaN(w)).DefaultIfEmpty(0).Max(), 0.2, false, "mm", iW, "≤",
                "NBR 6118, 17.3.3.2 e Tabela 13.4", "", "Confira a armadura aderente de controle da fissuração.", "0.00");
        else
            Add("KP19", "Serviço", "Abertura de fissuras wk (frequente)", wkCrit, 0.2, Ate(wkCrit, 0.2, true), "mm", iW, "≤", "NBR 6118, 17.3.3.2 e Tabela 13.4",
                SolEls(CombinacaoProtensao.Frequente, iW) + (grW.Length > 0 ? "; controle: " + grW : ""), "Aumente a protensão ou a armadura passiva.");
    }

    private void VerificarFlexao()
    {
        int iF = 0; double worst = double.PositiveInfinity;
        for (int i = 1; i < NU; i++) { double rr = MRd[i] / Math.Max(MSd[i], 1e-4); if (MSd[i] > 0 && rr < worst) { worst = rr; iF = i; } }
        Add("KP20", "Flexão (ELU)", "MSd ≤ MRd (cordoalhas com pré-alongamento + armadura passiva)" + (comp ? " — seção composta" : ""), MSd[iF] / 100, MRd[iF] / 100, Ate(MSd[iF], MRd[iF], true), "kN·m", iF, "≤",
            "NBR 6118, 17.2.2 e 17.2.4.2.1", $"Md = {N(MSd[iF] / 100, "0.0")} kN·m (envoltória: γg/1,0, γq/0, γp = 1,2/0,9 no hiperestático)", "Aumente a protensão ou a armadura passiva.", "0.0");
        // D83: em todas as seções do vão — a de menor MRd (perto do apoio, onde as cordoalhas ainda não ancoraram ou estão isoladas)
        Add("KP21", "Flexão (ELU)", "MRd ≥ Md,mín = 0,8·W0·fctk,sup (seção de menor MRd no vão)", MRd[iMin] / 100, Mmin / 100, Ate(MRd[iMin], Mmin, false), "kN·m", iMin, "≥",
            "NBR 6118, 17.3.5.2.1", $"W0 = {N(C.WiB, "0")} cm³; fctk,sup = {N(c.Fctksup)} MPa", "Aumente a armadura passiva inferior (ela resiste ao Md,mín onde as cordoalhas não estão ancoradas).", "0.0");
        double need = AsNec[iAs];
        var q = Add("KP22", "Flexão (ELU)", "Armadura passiva inferior ≥ As,nec (envoltória do ELU, construção e Md,mín)", pas.As, double.IsInfinity(need) ? double.NaN : need,
            double.IsInfinity(need) ? false : Ate(pas.As, need, false), "cm²", iAs, double.IsInfinity(need) ? "seção insuficiente" : "≥", "NBR 6118, 17.2.2 e 17.3.5.2.1",
            $"Md = {N(MSd[iAs] / 100, "0.0")} kN·m ({Xs(iAs)})", "Aumente a armadura inferior (ou a protensão).");
        if (temNeg)
        {
            int iW2 = 0; double wR = double.PositiveInfinity;
            int iN = ArgMax(AsNecN); double needN = AsNecN[iN];
            // D73 (complemento f): de onde vem o momento negativo — da ligação ou de um balanço de verdade (o trecho de apoio não chega aqui)
            string origem(int i) => OrigemDoNegativo(i);
            if (comp)
            {
                // D73 (A2.4): com capa, a negativa da ligação é a armadura da CAPA (d do fundo da peça até ela, a compressão no fundo da peça) e o
                // programa não sabe o que vai detalhado lá — dimensiona e propõe a área (KP24, "conferir"); o porta-estribo da peça não entra (sem KP23).
                // A ductilidade (KP32) sai com essa área, na seção do maior |Md−|.
                iW2 = ArgMax(MSdNeg.Select(q => -q).ToArray());
                Add("KP24", "Flexão (ELU)", $"Momento negativo da ligação: armadura na capa (d = {N(C.H - csCapa, "0.0")} cm, do fundo da peça à armadura da capa)",
                    double.IsInfinity(needN) ? double.NaN : needN, double.NaN, double.IsInfinity(needN) ? false : (bool?)null, "cm²", iN,
                    double.IsInfinity(needN) ? "seção insuficiente" : "detalhar na capa", "NBR 6118, 17.2.2 e 14.6.4.3",
                    $"Md− = {N(MSdNeg[iN] / 100, "0.0")} kN·m {origem(iN)}",
                    double.IsInfinity(needN) ? "A compressão no fundo da peça não equilibra o negativo: diminua o αR ou aumente a seção."
                        : $"Detalhe As = {N(needN)} cm² de negativa na capa sobre o apoio (até onde o momento negativo acaba + aℓ + ℓb) e ancorada na ligação; " +
                          "a rigidez da ligação (αR) é conferida na K52 quando a tipologia da ligação é informada.");
            }
            else
            {
                for (int i = 0; i < n; i++) if (MSdNeg[i] < 0) { double rr = MRdN[i] / -MSdNeg[i]; if (rr < wR) { wR = rr; iW2 = i; } }
                Add("KP23", "Flexão (ELU)", "Momento negativo: |MSd| ≤ MRd", -MSdNeg[iW2] / 100, MRdN[iW2] / 100, Ate(-MSdNeg[iW2], MRdN[iW2], true), "kN·m", iW2, "≤",
                    "NBR 6118, 17.2.2", $"Md− = {N(MSdNeg[iW2] / 100, "0.0")} kN·m {origem(iW2)}", "Aumente a armadura superior (negativa).", "0.0");
                Add("KP24", "Flexão (ELU)", "Momento negativo: armadura superior ≥ As,nec", pas.AsSup, double.IsInfinity(needN) ? double.NaN : needN, double.IsInfinity(needN) ? false : Ate(pas.AsSup, needN, false),
                    "cm²", iN, double.IsInfinity(needN) ? "seção insuficiente" : "≥", "NBR 6118, 17.2.2", $"Md− = {N(MSdNeg[iN] / 100, "0.0")} kN·m {origem(iN)}", "Aumente a armadura superior (negativa).");
            }
            // a protensão comprime a zona comprimida do negativo: a ductilidade sai da seção com a menor folga
            Add("KP32", "Flexão (ELU)", "Ductilidade x/d no momento negativo", flexN[iW2].Xd, xdLim, Ate(flexN[iW2].Xd, xdLim, true), "", iW2, "≤", "NBR 6118, 14.6.4.3",
                $"Md− = {N(MSdNeg[iW2] / 100, "0.0")} kN·m {origem(iW2)}", "Aumente a altura da viga ou diminua a armadura negativa (menos engastamento).", "0.000");
        }
        // D83: a seção de maior x/d do vão, com a armadura de compressão quando ela é precisa (KP34)
        double xdV = flexAt[iXd].Xd, needC = AsCompNec[iCmp];
        Add("KP25", "Flexão (ELU)", "Ductilidade x/d (seção de maior x/d no vão)" + (asCmp > 0 ? " — com a armadura de compressão" : ""), xdV, xdLim, Ate(xdV, xdLim, true), "", iXd, "≤",
            "NBR 6118, 14.6.4.3", $"Md = {N(MSd[iXd] / 100, "0.0")} kN·m" + (asCmp > 0 ? $"; As' = {N(asCmp)} cm²" : ""),
            double.IsInfinity(needC) ? "Aumente a altura da viga (a armadura de compressão não resolve)."
                : needC > 0 ? $"Aumente a armadura de compressão para As' = {N(needC)} cm² (KP34) ou a altura da viga." : "Aumente a altura da viga ou ponha armadura de compressão.", "0.000");
        if (needC > 0)
            Add("KP34", "Flexão (ELU)", "Armadura de compressão (superior da peça) ≥ As',nec para x/d ≤ limite", pas.AsSup, double.IsInfinity(needC) ? double.NaN : needC,
                double.IsInfinity(needC) ? false : Ate(pas.AsSup, needC, false), "cm²", iCmp, double.IsInfinity(needC) ? "seção insuficiente" : "≥", "NBR 6118, 14.6.4.3, 17.2.2 e 18.2.4",
                $"x/d ≤ {N(xdLim)}; As inferior = {N(Math.Max(pas.As, double.IsInfinity(AsNec[iCmp]) ? AsMax : AsNec[iCmp]))} cm² ({Xs(iCmp)})",
                double.IsInfinity(needC) ? "Aumente a altura da viga: a linha neutra fica acima da armadura superior da peça."
                    : "Aumente a armadura superior da peça e prenda-a com estribos (18.2.4), ou aumente a altura da viga.");
        // taxa mínima absoluta (17.3.5.2.1): conta a armadura aderente tracionada — a passiva inferior e as cordoalhas abaixo do centro de gravidade.
        // D83: em todas as seções do vão — a de menos cordoalha aderente
        double ApTr(int i) => Enumerable.Range(0, ng).Where(g => gs[g].Y < S.Yc).Sum(g => Af[g][i]);
        int iT = ia; for (int i = ia; i <= ib; i++) if (ApTr(i) < ApTr(iT)) iT = i;
        double apTr = ApTr(iT), asTaxa = 0.0015 * S.A;
        Add("KP33", "Flexão (ELU)", "Taxa mínima de armadura de flexão: As + Ap ≥ 0,15 %·Ac (seção de menos cordoalha aderente no vão)", pas.As + apTr, asTaxa, Ate(pas.As + apTr, asTaxa, false), "cm²",
            iT, "≥", "NBR 6118, 17.3.5.2.1", $"As = {N(pas.As)} cm²; Ap = {N(apTr)} cm² (cordoalhas aderentes abaixo do centro de gravidade, {Xs(iT)}); Ac = {N(S.A, "0")} cm²",
            "Aumente a armadura passiva inferior.");
    }

    private void VerificarCortante()
    {
        // D73: a pior seção fora do dente (a mesma do VSdSobreVRd2Max)
        int iV = Array.IndexOf(x, m.XVSdSobreVRd2Max);
        Add("KP26", "Cisalhamento", "VSd ≤ VRd2 (bielas, com a menor largura ao longo de d)", VSd[iV], VRd2[iV], Ate(VSd[iV], VRd2[iV], true), "kN", iV, "≤", "NBR 6118, 17.4.2.2",
            $"Vd = {N(VSd[iV], "0.0")} kN (envoltória, com o hiperestático da protensão)", "Aumente a largura da alma.", "0.0");
    }

    /// <summary>Flechas: só no vão (as pontas além dos apoios são a distância ao eixo do apoio, não balanços).</summary>
    private void VerificarFlechas()
    {
        int iT = -1, iQ = -1; double rT = -1, rQ = -1;
        for (int i = ia; i <= ib; i++)
        {
            double a1 = Math.Abs(m.FlechaInfinita[i]) / (lvao / 250), a2 = Math.Abs(m.FlechaVariavel[i]) / (lvao / 350);
            if (a1 > rT) { rT = a1; iT = i; }
            if (a2 > rQ) { rQ = a2; iQ = i; }
        }
        string dirT = m.FlechaInfinita[iT] < 0 ? " (para cima: contraflecha)" : "";
        Add("KP28", "Deformação", "Flecha total no tempo infinito, quase permanente" + dirT, Math.Abs(m.FlechaInfinita[iT]), lvao / 250, Ate(Math.Abs(m.FlechaInfinita[iT]), lvao / 250, true), "cm", iT, "≤",
            "NBR 6118, 17.3.2 e Tabela 13.3", $"PP + CP + ψ2·SC = {N(psi2)}·SC, com P∞; × (1 + φ) = {N(1 + c.PhiF)}", "Reveja a protensão ou a altura da viga.", "0.00");
        Add("KP29", "Deformação", "Flecha da carga variável", Math.Abs(m.FlechaVariavel[iQ]), lvao / 350, Ate(Math.Abs(m.FlechaVariavel[iQ]), lvao / 350, true), "cm", iQ, "≤", "NBR 6118, Tabela 13.3",
            "SC (característica)", "Aumente a rigidez da viga.", "0.00");
    }

    /// <summary>
    /// De onde vem o momento negativo da estação i (D73, complemento f): com Md− entre os apoios, "(ligação semirrígida)"; senão, de um balanço
    /// de verdade (trecho além do eixo do apoio &gt; h, <see cref="BalancoDeVerdade"/>). O trecho de apoio (a ≤ h) não gera estas verificações.
    /// </summary>
    private string OrigemDoNegativo(int i)
    {
        double tol = 1e-6 * Math.Max(1, MSd.Max(Math.Abs));
        bool ligacao = Enumerable.Range(0, n).Any(j => x[j] > xa + 1e-6 && x[j] < xb - 1e-6 && MSdNeg[j] < -tol);
        if (ligacao) return "(ligação semirrígida)";
        double a = x[i] <= (xa + xb) / 2 ? xa : L - xb;
        return $"(balanço de {N(a, "0.#")} cm além do eixo do apoio)";
    }

    private void VerificarAncoragem()
    {
        foreach (var (anc, esq, i) in new[] { (m.AncoragemE, true, ia), (m.AncoragemD, false, ib) })
        {
            var ext = esq ? c.E : c.D;
            if (ext.TemDente) continue;   // na ponta com dente a ancoragem é a do dente (K9 a K29)
            Add("KP31", "Ancoragem", $"Ancoragem no apoio {(esq ? "esquerdo" : "direito")}: As que chega ao apoio ≥ (Rst − Fp)/fyd", pas.As, anc.AsFalta, Ate(pas.As, anc.AsFalta, false), "cm²", i, "≥",
                "NBR 6118, 18.3.2.4 b e 9.4.5", $"Rst = (aℓ/d)·Vd = {N(anc.Rst, "0.0")} kN; cordoalhas aderentes ancoram Fp = {N(anc.Fp, "0.0")} kN", "Ponha grampos no apoio.");
        }
    }
}
