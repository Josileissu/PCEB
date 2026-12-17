using System;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 4: içamento (alças, NBR 9062 5.3) e armadura superior — tração no ato da protensão, compressão da flexão e K4.</summary>
internal static class PassoIcamento
{
    /// <summary>βa do peso próprio quando ele alivia a tensão verificada (NBR 9062, 5.3.2.2).</summary>
    private const double BetaFavoravel = 0.8;

    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R; var padrao = c.Padrao;
        var m4 = new PassoMemoria { Titulo = "4. Içamento e armadura superior (NBR 9062, 5.3)" };
        double phiSup = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Select(l => l.Bitola).DefaultIfEmpty(10).Max();
        int nSup = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Select(l => l.Quantidade).DefaultIfEmpty(2).Max();
        double asSupNec = r.AsComprNec;
        var rp0 = c.ProtensaoPadrao;
        if (c.Protendida && rp0.AsAtoTopo > 0)
        {
            asSupNec = Math.Max(asSupNec, rp0.AsAtoTopo);
            // D83: a superior também é a armadura de compressão quando o x/d do momento positivo passa do limite
            if (rp0.AsCompNec > 0 && !double.IsInfinity(rp0.AsCompNec))
            {
                asSupNec = Math.Max(asSupNec, rp0.AsCompNec);
                m4.Linhas.Add($"Viga protendida: a ductilidade do momento positivo (x/d, 14.6.4.3) pede As' = {N(rp0.AsCompNec)} cm² de armadura de compressão (passo P7).");
            }
            m4.Linhas.Add($"Viga protendida: tração no topo no ato da protensão pede As,sup = {N(rp0.AsAtoTopo)} cm² (17.2.4.3.2 c, passo P6).");
        }
        if (c.Alcas) asSupNec = Math.Max(asSupNec, Alcas(c, m4, phiSup));   // na protendida, já com a protensão somada
        else m4.Linhas.Add("Viga sem alças no template: içamento não verificado.");
        if (r.AsComprNec > 0) m4.Linhas.Add($"Armadura de compressão da flexão: As' = {N(r.AsComprNec)} cm².");
        r.Superior = (nSup, phiSup);
        // D84: armadura informada sem superior na lista = sem superior (não os 2 ø10 de partida)
        if (c.ArmaduraInformada && !padrao.Any(l => l.Funcao == TemplateVigaPreMoldada.FSuperior)) r.Superior = (0, 0);
        // D86: na protendida com 2º estágio, a capa ainda não existe no ato nem no içamento — a superior vai no topo da peça
        bool ligar = !c.SuperiorNaPeca && c.Protendida && !c.ArmaduraInformada && asSupNec > 1e-9;
        if (ligar)
        {
            c.SuperiorNaPeca = true;
            m4.Linhas.Add("Viga protendida com 2º estágio: no ato da protensão e no içamento a capa ainda não existe — a armadura superior vai no topo " +
                          "da peça, abaixo da capa (o porta-estribo continua na capa).");
        }
        r.SuperiorNaPecaProposta = c.Capa > 0 && c.SuperiorNaPeca;
        if (!c.SuperiorNaPeca) PortaEstribo(c, m4, asSupNec);
        else Superior(c, m4, asSupNec);
        r.Memoria.Add(m4);
    }

    /// <summary>Momento negativo nas alças (peso próprio × coeficiente dinâmico, fcj do saque): a As,sup que ele pede (cm²).</summary>
    private static double Alcas(ContextoCalculoViga c, PassoMemoria m4, double phiSup)
    {
        var r = c.R; var k = c.Coef;
        double h = c.H, L = c.L, phiTcm = c.BitolaEstriboCm;
        var xs = TemplateVigaPreMoldada.PosicaoAlcas(c.V, c.B, L, c.ExtremidadeE, c.ExtremidadeD);
        double fcj = c.FcjSaque;
        var matJ = new Flexao(fcj, fcj / k.GamaC / 10, c.Fyd);
        var ei = new EstaticaViga(L, Math.Min(xs[0], xs[1]), Math.Max(xs[0], xs[1]), r.G1 / 100 * k.CoefDinamico);
        double mNeg = Math.Max(Math.Abs(ei.M(ei.Xa)), Math.Abs(ei.M(ei.Xb))) * k.GamaG / 100;   // kN·m
        double mPos = Math.Max(0, ei.M((ei.Xa + ei.Xb) / 2)) * k.GamaG / 100;
        double dSup = h - c.CobTopo - phiTcm - phiSup / 20;
        var fs = c.SecaoPeca.Armadura(matJ, mNeg * 100, dSup, c.CobFundo + phiTcm + 0.8, topo: false);   // negativo: compressão no fundo
        m4.Linhas.Add($"Alças a {N(Math.Min(xs[0], xs[1]), "0")} e {N(Math.Max(xs[0], xs[1]), "0")} cm da ponta esquerda; " +
                      $"carga = γg·βdin·g1 = {N(k.GamaG)}·{N(k.CoefDinamico)}·{N(r.G1, "0.00")} kN/m; fcj = {N(fcj)} MPa.");
        m4.Linhas.Add($"Momento negativo nas alças: Md− = {N(mNeg, "0.00")} kN·m → As,sup = {N(fs.As)} cm² (d = {N(dSup, "0.0")} cm). " +
                      $"Positivo entre as alças: {N(mPos, "0.00")} kN·m.");
        r.AsSupIcamento = Math.Max(fs.As, c.Protendida ? AlcasProtendida(c, m4, ei) : 0);
        return r.AsSupIcamento;
    }

    /// <summary>
    /// Viga protendida no içamento (NBR 6118 17.2.4.3.2 com a NBR 9062 5.3.2.2): a protensão (γp·P0) soma-se ao peso próprio pendurado nas
    /// alças, com βa desfavorável e favorável. Verifica as tensões (K49, K50) e devolve a As,sup da tração no topo (cm²).
    /// </summary>
    private static double AlcasProtendida(ContextoCalculoViga c, PassoMemoria m4, EstaticaViga ei)
    {
        var rp = c.ProtensaoPadrao; var mod = rp?.Modelos.FirstOrDefault(); var s = rp?.Secao;
        if (mod?.X == null || s == null || mod.Grupos.Count != rp.Grupos.Count) return 0;
        var ep = c.EntradaProtensao; double bDin = c.Coef.CoefDinamico, gp = ep.GamaPAto;
        (double T, double B, double X, double Beta) top = (double.NegativeInfinity, 0, 0, 0), bas = (0, double.PositiveInfinity, 0, 0);
        const int NX = 100;
        foreach (double x in Enumerable.Range(0, NX + 1).Select(i => c.L * i / NX).Concat(new[] { ei.Xa, ei.Xb }))
        {
            double p = 0, pe = 0, m1 = bDin > 0 ? ei.M(x) / bDin : 0;
            for (int g = 0; g < rp.Grupos.Count; g++)
            {
                double pg = ResultadoProtensao.Valor(mod.X, mod.Grupos[g].P0, x);
                p += pg; pe += pg * (s.Yc - rp.Grupos[g].Y);
            }
            foreach (double beta in new[] { bDin, BetaFavoravel })
            {
                var (t, b) = TensoesTransitorias.Fibras(gp * p, gp * pe, m1 * beta, s.A, s.Ws, s.Wi);
                if (t > top.T) top = (t, b, x, beta);
                if (b < bas.B) bas = (t, b, x, beta);
            }
        }
        double limT = rp.LimiteTracaoAto, limC = -rp.LimiteCompressaoAto, sT = top.T * 10, sC = -bas.B * 10;   // MPa
        double asT = TensoesTransitorias.TracaoNoTopo(top.T, top.B, s.H, s.Largura) / (ep.SigmaAtoArmaduraMPa / 10);
        m4.Linhas.Add($"Viga protendida no içamento (estádio I, γp = {N(gp)}; peso próprio com βa = {N(bDin)} ou {N(BetaFavoravel)}, o pior): " +
                      $"topo σ = {N(sT)} MPa em x = {N(top.X, "0")} cm (βa = {N(top.Beta)}; limite 1,2·fctm,j = {N(limT)} MPa); " +
                      $"base σ = −{N(sC)} MPa em x = {N(bas.X, "0")} cm (βa = {N(bas.Beta)}; limite {N(limC)} MPa).");
        if (asT > 0)
            m4.Linhas.Add($"Tração no topo no içamento absorvida por armadura passiva (17.2.4.3.2 c, Δσs ≤ {N(ep.SigmaAtoArmaduraMPa, "0")} MPa): " +
                          $"As,sup = {N(asT)} cm².");
        const string refer = "NBR 6118, 17.2.4.3.2; NBR 9062, 5.3.2.2";
        // D85: a opção da viga admite o topo fissurado (a armadura superior, K4, absorve toda a tração): "conferir", com aviso
        bool fissura = TemplateVigaPreMoldada.TopoPodeFissurarNoAto(c.V) && Excede(sT, limT);
        c.R.Verificacoes.Add(K("K49", "Içamento", "Tração no topo no içamento (protensão + peso próprio nas alças)" + (fissura ? " (topo fissurado, admitido pela opção da viga)" : ""),
            $"{VL(Math.Max(0, sT), limT).V} MPa", $"≤ 1,2·fctm,j = {VL(Math.Max(0, sT), limT).L} MPa", Excede(sT, limT), refer,
            fissura ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende,
            fissura ? "O topo fissura no içamento: a armadura superior (K4) tem de absorver toda a tração. Para não fissurar: alças mais perto das pontas, cordoalhas em cima, isolamento nas pontas ou fcj maior."
            : "Leve as alças para mais perto das pontas, isole cordoalhas nas pontas, ponha cordoalhas em cima ou saque com fcj maior."));
        if (fissura)
            c.R.Avisos.Add($"Topo fissurado no içamento: tração de {N(sT)} MPa > 1,2·fctm,j = {N(limT)} MPa (x = {N(top.X, "0")} cm). Admitido pela opção " +
                           "\"Tração no topo no ato da protensão\" (critério de projeto): a armadura superior (K4) absorve toda a tração.");
        c.R.Verificacoes.Add(K("K50", "Içamento", "Compressão na base no içamento (protensão + peso próprio nas alças)", $"{VL(sC, limC).V} MPa",
            $"≤ {VL(sC, limC).L} MPa", Excede(sC, limC), refer,
            dica: "Saque com fcj maior, diminua a protensão ou leve as alças para mais perto das pontas."));
        return asT;
    }

    /// <summary>Viga com 2º estágio: a peça leva só o porta-estribo; a superior vai no capeamento.</summary>
    private static void PortaEstribo(ContextoCalculoViga c, PassoMemoria m4, double asSupNec)
    {
        double asPorta = c.AsPortaEstribo;
        bool falta = Falta(asPorta, asSupNec);   // D73: a tolerância única
        m4.Linhas.Add($"Viga com 2º estágio: a peça leva só o porta-estribo ({N(asPorta)} cm²) — a superior vai no capeamento.");
        c.R.Verificacoes.Add(K("K4", "Içamento", "Armadura superior da peça no içamento (porta-estribo)", $"{N(asPorta)} cm²", $"≥ {N(asSupNec)} cm²", falta,
            "NBR 9062, 5.3", SituacaoVerificacao.Conferir, falta ? "Aumente o porta-estribo (bitola) ou leve as alças para mais perto das pontas." : ""));
    }

    private static void Superior(ContextoCalculoViga c, PassoMemoria m4, double asSupNec)
    {
        var r = c.R; double asSupPadrao = c.AsSupPadrao;
        if (c.ArmaduraInformada)   // D84: fica a superior digitada; a K4 diz se ela basta
            m4.Linhas.Add($"Armadura informada: superior da lista = {N(asSupPadrao)} cm² {(asSupNec > asSupPadrao + 1e-9 ? "<" : "≥")} {N(asSupNec)} cm² necessários.");
        else if (asSupNec > asSupPadrao + 1e-9)
        {
            // menor área com 2 ou 3 barras que resolve; na viga com 2º estágio (D86), também 4, se couberem na largura
            var ca = c.SecaoPeca;
            double wUtil = (ca.Retangular ? c.B : ca.Largura(ca.H - c.CobTopo - c.BitolaEstriboCm - 0.5)) - 2 * c.CobLateral - 2 * c.BitolaEstriboCm;
            bool Cabem(int n, double p) => n <= 3 || c.Capa > 0 && n * p / 10 + (n - 1) * Math.Max(2, p / 10) <= wUtil + 1e-9;
            var opc = BitolasLong.SelectMany(p => new[] { 2, 3, 4 }.Select(n => (n, p))).Where(o => Cabem(o.n, o.p) && o.n * A(o.p) >= asSupNec)
                .OrderBy(o => o.n * A(o.p)).ThenBy(o => o.n).FirstOrDefault();
            if (opc.n > 0) r.Superior = opc;
            m4.Linhas.Add($"Superior do padrão ({N(asSupPadrao)} cm²) < {N(asSupNec)} cm² → proposta: {r.Superior.N} ø{N(r.Superior.Bitola, "0.#")} = " +
                          $"{N(r.Superior.N * A(r.Superior.Bitola))} cm².");
        }
        else m4.Linhas.Add($"Superior do padrão: {N(asSupPadrao)} cm² ≥ {N(asSupNec)} cm² — mantida.");
        double asSup = Math.Max(asSupPadrao, r.Superior.N * A(r.Superior.Bitola));
        r.Verificacoes.Add(K("K4", "Içamento", "Armadura superior (içamento e compressão)", $"{VL(asSup, asSupNec).V} cm²", $"≥ {VL(asSup, asSupNec).L} cm²",
            Falta(asSup, asSupNec), "NBR 9062, 5.3"));
    }
}
