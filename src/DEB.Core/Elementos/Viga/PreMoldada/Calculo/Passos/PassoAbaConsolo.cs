using System;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 5c: aba de laje como consolo corrido (D51, parte 2; NBR 9062, 7.3) e suspensão na alma (NBR 6118, 18.3.6).</summary>
internal static class PassoAbaConsolo
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        if (!(r.FdAba > 0)) return;
        var m5c = new PassoMemoria { Titulo = "5c. Aba de laje — consolo corrido (NBR 9062, 7.3) e suspensão na alma (NBR 6118, 18.3.6)" };
        double phiA0 = c.AbaEstriboPadrao, espA0 = c.AbaEspPadrao, fyd = c.Fyd;
        double eLaje = c.Cargas.ExcAba > 0 ? c.Cargas.ExcAba - c.B / 2 : c.Aba.Largura / 2;            // da face da alma à linha da carga
        bool neoAba = c.Neoprene;
        double hdAba = ConsoloCurto.FatorHorizontal(neoAba) * r.FdAba;                                    // kN/m
        double phiA = phiA0, sA = espA0, asTir = 0, dA = 0, ad = 0;
        foreach (double phi in BitolasEst.Where(x => x >= phiA0 - 1e-6).DefaultIfEmpty(phiA0))
        {
            dA = c.Aba.Altura - c.CobTopo - phi / 20;                                                      // na face da alma
            ad = ConsoloCurto.RelacaoAd(eLaje, dA);
            asTir = ConsoloCurto.Tirante(r.FdAba, hdAba, ad, fyd);                                         // cm²/m
            phiA = phi;
            sA = Math.Min(espA0, Alojamento.ArredondarEspacamento(A(phi) / (asTir / 100)));
            if (sA >= 7.5 - 1e-9) break;
        }
        r.AdAba = ad; r.AsTirAba = asTir; r.AbaEstBitola = phiA; r.AbaEstEsp = sA;
        m5c.Linhas.Add($"Carga na aba (por lado): Fd = γg·(g,laje + peso da aba) + γq·q,laje = {N(r.FdAba, "0.0")} kN/m, " +
                       $"a {N(eLaje, "0.0")} cm da face da alma; " +
                       $"Hd = {N(ConsoloCurto.FatorHorizontal(neoAba))}·Fd = {N(hdAba, "0.0")} kN/m ({(neoAba ? "elastômero" : "argamassa")}).");
        m5c.Linhas.Add($"d da aba na face da alma = {N(dA, "0.0")} cm; a/d = {N(ad, "0.00")} " +
                       $"({(ad <= 0.5 ? "consolo muito curto: atrito-cisalhamento, μ = 1,4" : ad <= 1 ? "consolo curto" : "a/d > 1: balanço — conferir")}).");
        m5c.Linhas.Add($"Tirante (ramo de cima do estribo da aba): As = {(ad <= 0.5 ? "0,8·Fd/(fyd·μ)" : "(0,1 + a/d)·Fd/fyd")} + Hd/fyd = " +
                       $"{N(asTir)} cm²/m → " +
                       $"ø{N(phiA, "0.#")} c/{N(sA, "0.#")} " +
                       $"= {N(A(phiA) / sA * 100)} cm²/m (padrão do escritório: ø{N(phiA0, "0.#")} c/{N(espA0, "0.#")}, o mínimo).");
        r.Verificacoes.Add(K("K24", "Aba", "Tirante da aba de laje (estribo da aba, por metro)", $"{VL(A(phiA) / sA * 100, asTir).V} cm²/m", $"≥ {VL(A(phiA) / sA * 100, asTir).L} cm²/m",
            Falta(A(phiA) / sA * 100, asTir) || ad > 1, "NBR 9062, 7.3", ad > 1 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende,
            "Aumente a altura da aba ou a bitola do estribo dela."));
        double vrd2Aba = Cisalhamento.VRd2(c.Alfav2, c.Fcd, 100, dA);                                      // kN por metro de aba
        r.Verificacoes.Add(K("K25", "Aba", "Biela da aba (estimativa: VRd2 por metro com o d da aba)", $"Fd = {VL(r.FdAba, vrd2Aba, "0.0").V} kN/m",
            $"≤ {VL(r.FdAba, vrd2Aba, "0.0").L} kN/m", Excede(r.FdAba, vrd2Aba), "NBR 9062, 7.3", SituacaoVerificacao.Conferir, "Aumente a altura da aba."));
        r.Verificacoes.Add(K("K26", "Aba", "Suspensão da carga da aba pelos estribos da alma (somada ao cortante)", $"{N(r.AsSuspAba)} cm²/m",
            "nos estribos da alma (passo 5)", false, "NBR 6118, 18.3.6"));
        r.Memoria.Add(m5c);
    }
}
