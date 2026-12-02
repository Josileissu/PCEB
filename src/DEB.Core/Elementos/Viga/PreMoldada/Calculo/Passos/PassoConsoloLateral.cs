using System;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 5d: consolo lateral para outra viga (D51, parte 4; NBR 9062, 7.3; carga indireta, 7.3.8) — tirante e suspensão.</summary>
internal static class PassoConsoloLateral
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        if (!(r.FdConsolo > 0)) return;
        var m5d = new PassoMemoria { Titulo = "5d. Consolo lateral para outra viga (NBR 9062, 7.3; carga indireta, 7.3.8)" };
        double eC = c.Cargas.ExcAba > 0 ? c.Cargas.ExcAba - c.B / 2 : c.Aba.Largura / 2;   // da face da alma à reação
        double hdC = ConsoloCurto.FatorHorizontal(c.Neoprene) * r.FdConsolo;
        double lc = c.Aba.Comprimento;
        var arr = Tirante(c, eC, hdC, lc);
        r.AdConsolo = arr.Ad; r.AsTirConsolo = arr.Nec;
        m5d.Linhas.Add($"Reação da viga apoiada: Fd = Σ(γg·G + γq·Q) = {N(r.FdConsolo, "0.0")} kN, a {N(eC, "0.0")} cm da face da alma; " +
                       $"Hd = {N(hdC, "0.0")} kN; consolo de {N(lc, "0")} cm.");
        if (arr.N > 0)
        {
            m5d.Linhas.Add($"d = {N(arr.D, "0.0")} cm; a/d = {N(arr.Ad, "0.00")}; " +
                           $"tirante: As = {(arr.Ad <= 0.5 ? "0,8·Fd/(fyd·μ)" : "(0,1 + a/d)·Fd/fyd")} + Hd/fyd ≥ " +
                           $"ω mín = {N(arr.Nec)} cm² → " +
                           $"{arr.N} estribos fechados ø{N(arr.Phi, "0.#")} (ramo de cima) = {N(arr.N * A(arr.Phi))} cm², " +
                           $"c/{N(arr.S, "0.#")} no comprimento do consolo.");
            r.AbaEstBitola = arr.Phi; r.AbaEstEsp = arr.S;
        }
        else r.Avisos.Add("Consolo lateral: o tirante não cabe em estribos no comprimento do consolo — aumentar o consolo ou usar barras de tirante.");
        double phiSusp = r.EstBitola > 0 ? r.EstBitola : 8;
        int nSusC = Alojamento.Barras(r.AsSuspConsolo, r.RamosVao * A(phiSusp));
        r.ConsoloSuspQtd = nSusC;
        m5d.Linhas.Add($"Suspensão da carga indireta (7.3.8): As = Fd/fyd = {N(r.AsSuspConsolo)} cm² em estribos fechados PRÓPRIOS da alma, " +
                       "no trecho do consolo, " +
                       $"além dos de cortante → {nSusC} estribos ø{N(phiSusp, "0.#")} ({r.RamosVao} ramos).");
        r.Verificacoes.Add(K("K31", "Consolo", "Estribos de suspensão próprios no trecho do consolo (além dos de cortante)",
            $"{nSusC} ø{N(phiSusp, "0.#")}", $"≥ {N(r.AsSuspConsolo)} cm²", true, "NBR 9062, 7.3.8", SituacaoVerificacao.Conferir,
            "Desenhados no trecho do consolo (faixa \"SUSPENSÃO DO CONSOLO\"): confira o alojamento entre os estribos da zona."));
        r.Verificacoes.Add(K("K30", "Consolo", "Tirante do consolo lateral (estribos fechados)",
            arr.N > 0 ? $"{N(arr.N * A(arr.Phi))} cm²" : "não cabe", $"≥ {N(arr.Nec)} cm²", arr.N == 0 || arr.Ad > 1, "NBR 9062, 7.3.5",
            arr.Ad > 1 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende));
        r.Verificacoes.Add(K("K32", "Consolo", "Torção pela reação fora do eixo da alma",
            $"T ≈ {N(r.FdConsolo * (eC + c.B / 2) / 100, "0.0")} kN·m", "conferir", true, "NBR 6118, 17.5", SituacaoVerificacao.Conferir,
            "A reação no consolo de um lado só torce a viga: confira a torção e a ligação nos apoios."));
        r.Memoria.Add(m5d);
    }

    /// <summary>
    /// Tirante em estribos fechados do consolo (o ramo de cima é o tirante) no comprimento dele, a cobrimento das pontas: a menor área
    /// entre as bitolas que cabem (espaçamento ≥ 5 cm e ≥ ø + 2 cm); ω ≥ 0,04 (7.3.5.2).
    /// </summary>
    private static (int N, double Phi, double S, double Nec, double D, double Ad) Tirante(ContextoCalculoViga c, double eC, double hdC, double lc)
    {
        var r = c.R;
        double fyd = c.Fyd, cobP = c.CobPontas;
        (int N, double Phi, double S, double Nec, double D, double Ad) arr = (0, 0, 0, 0, 0, 99);
        foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6))
        {
            double dC = c.Aba.Altura - c.CobTopo - phi / 20, ad = ConsoloCurto.RelacaoAd(eC, dC);
            double nec = ConsoloCurto.Tirante(r.FdConsolo, hdC, ad, fyd);
            nec = Math.Max(nec, ConsoloCurto.TiranteMinimo(lc, dC, c.Fck, TabelasNbr.Fyk(c.AcoLongitudinal)));   // ω ≥ 0,04 (7.3.5.2)
            int n = Alojamento.Barras(nec, A(phi));
            double sp = n > 1 ? (lc - 2 * cobP) / (n - 1) : lc;
            if (sp < Math.Max(5, phi / 10 + 2) - 1e-9) continue;
            if (arr.N == 0 || n * A(phi) < arr.N * A(arr.Phi) - 1e-9)
                arr = (n, phi, Alojamento.ArredondarEspacamento(Math.Min(sp, 20)), nec, dC, ad);
        }
        return arr;
    }
}
