using System;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 4: içamento (alças, NBR 9062 5.3) e armadura superior — tração no ato da protensão, compressão da flexão e K4.</summary>
internal static class PassoIcamento
{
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
            m4.Linhas.Add($"Viga protendida: tração no topo no ato da protensão pede As,sup = {N(rp0.AsAtoTopo)} cm² (17.2.4.3.2 c, passo P6).");
        }
        if (c.Alcas) asSupNec = Math.Max(asSupNec, Alcas(c, m4, phiSup));
        else m4.Linhas.Add("Viga sem alças no template: içamento não verificado.");
        if (r.AsComprNec > 0) m4.Linhas.Add($"Armadura de compressão da flexão: As' = {N(r.AsComprNec)} cm².");
        r.Superior = (nSup, phiSup);
        if (c.Capa > 0) PortaEstribo(c, m4, asSupNec);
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
        r.AsSupIcamento = fs.As;
        m4.Linhas.Add($"Alças a {N(Math.Min(xs[0], xs[1]), "0")} e {N(Math.Max(xs[0], xs[1]), "0")} cm da ponta esquerda; " +
                      $"carga = γg·βdin·g1 = {N(k.GamaG)}·{N(k.CoefDinamico)}·{N(r.G1, "0.00")} kN/m; fcj = {N(fcj)} MPa.");
        m4.Linhas.Add($"Momento negativo nas alças: Md− = {N(mNeg, "0.00")} kN·m → As,sup = {N(fs.As)} cm² (d = {N(dSup, "0.0")} cm). " +
                      $"Positivo entre as alças: {N(mPos, "0.00")} kN·m.");
        return fs.As;
    }

    /// <summary>Viga com 2º estágio: a peça leva só o porta-estribo; a superior vai no capeamento.</summary>
    private static void PortaEstribo(ContextoCalculoViga c, PassoMemoria m4, double asSupNec)
    {
        double asPorta = c.AsPortaEstribo;
        bool falta = asSupNec > asPorta + 1e-9;
        m4.Linhas.Add($"Viga com 2º estágio: a peça leva só o porta-estribo ({N(asPorta)} cm²) — a superior vai no capeamento.");
        c.R.Verificacoes.Add(K("K4", "Içamento", "Armadura superior da peça no içamento (porta-estribo)", $"{N(asPorta)} cm²", $"≥ {N(asSupNec)} cm²", falta,
            "NBR 9062, 5.3", SituacaoVerificacao.Conferir, falta ? "Aumente o porta-estribo (bitola) ou leve as alças para mais perto das pontas." : ""));
    }

    private static void Superior(ContextoCalculoViga c, PassoMemoria m4, double asSupNec)
    {
        var r = c.R; double asSupPadrao = c.AsSupPadrao;
        if (asSupNec > asSupPadrao + 1e-9)
        {
            // menor bitola com 2 (ou 3) barras que resolve
            var opc = BitolasLong.SelectMany(p => new[] { 2, 3 }.Select(n => (n, p))).Where(o => o.n * A(o.p) >= asSupNec)
                .OrderBy(o => o.n * A(o.p)).ThenBy(o => o.n).FirstOrDefault();
            if (opc.n > 0) r.Superior = opc;
            m4.Linhas.Add($"Superior do padrão ({N(asSupPadrao)} cm²) < {N(asSupNec)} cm² → proposta: {r.Superior.N} ø{N(r.Superior.Bitola, "0.#")} = " +
                          $"{N(r.Superior.N * A(r.Superior.Bitola))} cm².");
        }
        else m4.Linhas.Add($"Superior do padrão: {N(asSupPadrao)} cm² ≥ {N(asSupNec)} cm² — mantida.");
        double asSup = Math.Max(asSupPadrao, r.Superior.N * A(r.Superior.Bitola));
        r.Verificacoes.Add(K("K4", "Içamento", "Armadura superior (içamento e compressão)", $"{N(asSup)} cm²", $"≥ {N(asSupNec)} cm²",
            asSup < asSupNec - 1e-9, "NBR 9062, 5.3"));
    }
}
