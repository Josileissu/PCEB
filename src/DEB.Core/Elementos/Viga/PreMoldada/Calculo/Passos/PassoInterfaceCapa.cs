using System;
using DEB.Core.Documentacao;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 11: ligação viga–capa — cisalhamento na interface (NBR 9062, 6.3.3 a 6.3.5; D51, parte 4), com as cargas do 2º estágio
/// (CP + SC). Os estribos do vão sobem na capa; se faltar, o espaçamento deles diminui. E o passo 12, a nota do ressalto.
/// </summary>
internal static class PassoInterfaceCapa
{
    public static void Executar(ContextoCalculoViga c)
    {
        if (c.Capa <= 0) return;
        var r = c.R; var k = c.Coef;
        var m11 = new PassoMemoria { Titulo = "11. Ligação viga–capa: cisalhamento na interface (NBR 9062, 6.3.3 a 6.3.5)" };
        var (md2, xMd2) = MomentoSegundoEstagio(c);
        double dCapa = (r.Inferior?.D ?? c.H - c.CobFundo - c.BitolaEstriboCm - 1) + c.Capa, z = 0.9 * dCapa;
        double fmd = md2 * 100 / z;                                        // kN: compressão na capa no Md máximo
        double av = Math.Max(1, Math.Min(xMd2 - c.Xa, c.Xb - xMd2));       // do momento nulo ao máximo (o lado mais curto)
        double bInt = c.DeGerador ? c.LarguraTopo : c.B;
        r.TauSd = fmd / (av * bInt);                                       // kN/cm²
        double fckMin = Math.Min(c.Fck, c.Cargas.FckCapa > 0 ? c.Cargas.FckCapa : 25);
        double fctdInt = 0.7 * TabelasNbr.Fctm(fckMin) / 10 / k.GamaC;     // kN/cm²
        // os estribos sobem na capa: os ramos do vão atravessam a interface (n ramos, D63, item 5)
        double phiI = r.EstBitola > 0 ? r.EstBitola : c.BitolaEstriboPadrao;
        int nI = r.RamosVao > 0 ? r.RamosVao : 2;
        double TauRd(double s) => TensaoResistente(nI * A(phiI), bInt, s, c.Fyd, fctdInt);
        double sAtual = r.EspVao > 0 ? r.EspVao : c.EspPadraoVao;
        double sUsado = sAtual;
        while (TauRd(sUsado) < r.TauSd - 1e-12 && sUsado > 5 + 1e-9) sUsado -= 2.5;
        r.TauRd = TauRd(sUsado);
        r.AsInterface = nI * A(phiI) / sUsado * 100;
        double limite = 0.25 * c.Fcd;
        m11.Linhas.Add($"Md do 2º estágio (γg·CP + γq·SC) = {N(md2, "0.0")} kN·m em x = {N(xMd2, "0")} cm; " +
                       $"z = 0,9·d = 0,9·{N(dCapa, "0.0")} = {N(z, "0.0")} cm → Fmd = Md/z = {N(fmd, "0.0")} kN (compressão na capa).");
        m11.Linhas.Add($"av = {N(av, "0")} cm (do momento nulo ao máximo); b = {N(bInt, "0.#")} cm → τsd = Fmd/(av·b) = {N(r.TauSd * 10, "0.000")} MPa.");
        m11.Linhas.Add($"Interface áspera (rugosidade ≥ 0,5 cm em 3 cm, 6.3.4); fctd do concreto mais fraco (C{N(fckMin, "0")}) = " +
                       $"{N(fctdInt * 10, "0.000")} MPa; estribos ø{N(phiI, "0.#")} c/{N(sUsado, "0.#")} atravessando ({nI} ramos, " +
                       $"As/(b·s) = {N(nI * A(phiI) / (bInt * sUsado) * 100, "0.00")} %, βs e βc da Tabela 10) → " +
                       $"τRd = βs·As·fyd/(b·s) + βc·fctd = {N(r.TauRd * 10, "0.000")} MPa; limite 0,25·fcd = {N(limite * 10, "0.00")} MPa.");
        if (sUsado < sAtual - 1e-9)
        {
            m11.Linhas.Add($"Para atender a interface, o espaçamento dos estribos do vão passa de {N(sAtual, "0.#")} para {N(sUsado, "0.#")} cm.");
            r.EspVao = sUsado; if (r.EspPonta > sUsado) r.EspPonta = sUsado;
        }
        r.Verificacoes.Add(K("K33", "Capa", "Cisalhamento na interface viga–capa", $"τsd = {N(r.TauSd * 10, "0.000")} MPa",
            $"≤ τRd = {N(r.TauRd * 10, "0.000")} MPa", r.TauSd > r.TauRd + 1e-12, "NBR 9062, 6.3.3",
            dica: "Reduza o espaçamento dos estribos que sobem na capa ou acrescente barras de ligação."));
        r.Verificacoes.Add(K("K34", "Capa", "Limite da tensão na interface", $"τsd = {N(r.TauSd * 10, "0.000")} MPa",
            $"< 0,25·fcd = {N(limite * 10, "0.00")} MPa", r.TauSd >= limite, "NBR 9062, 6.3.3", dica: "Aumente a largura da interface ou a altura da viga."));
        r.Verificacoes.Add(K("K35", "Capa", "Superfície da interface intencionalmente áspera (≥ 0,5 cm em 3 cm), limpa e saturada", "nota no desenho",
            "6.3.4 e 6.3.5 e)", true, "NBR 9062, 6.3.4", SituacaoVerificacao.Conferir,
            "Os coeficientes βs e βc da Tabela 10 valem para a superfície áspera: confirme a nota na prancha."));
        r.Memoria.Add(m11);
    }

    /// <summary>Md do 2º estágio (γg·CP + γq·SC, kN·m) e onde ele ocorre: da análise (o modelo que dá o maior) ou da biapoiada pelas cargas.</summary>
    private static (double Md, double X) MomentoSegundoEstagio(ContextoCalculoViga c)
    {
        var k = c.Coef; var cargas = c.Cargas; var analise = c.Analise;
        double md2 = 0, xMd2 = (c.Xa + c.Xb) / 2;
        if (analise != null)
            foreach (var mod in analise.Modelos)
                for (int i = 0; i < mod.Casos[CasoViga.CP].Count; i++)
                {
                    double m = k.GamaG * mod.Casos[CasoViga.CP][i].M + k.GamaQ * mod.Casos[CasoViga.SC][i].M;
                    if (m > md2) { md2 = m; xMd2 = mod.Casos[CasoViga.CP][i].X; }
                }
        else
        {
            var e2g = new EstaticaViga(c.L, c.Xa, c.Xb, (cargas.G + c.NAba * cargas.GAba) / 100, c.ConcentradasG);
            foreach (double x in e2g.Pontos())
            {
                double m = (k.GamaG * e2g.M(x) + k.GamaQ * c.EstaticaQ.M(x)) / 100;
                if (m > md2) { md2 = m; xMd2 = x; }
            }
        }
        return (md2, xMd2);
    }

    /// <summary>βs e βc da Tabela 10 da NBR 9062 (superfície áspera) para a taxa As/(b·s) em %: interpolação entre 0,2 % e 0,5 %.</summary>
    private static (double Bs, double Bc) Beta(double rhoPct) =>
        rhoPct <= 0.2 ? (0, 0.3) : rhoPct >= 0.5 ? (0.9, 0.6) : (0.9 * (rhoPct - 0.2) / 0.3, 0.3 + 0.3 * (rhoPct - 0.2) / 0.3);

    /// <summary>τRd = βs·As·fyd/(b·s) + βc·fctd (kN/cm²; NBR 9062, 6.3.3), com As (cm²) atravessando a interface a cada s (cm).</summary>
    private static double TensaoResistente(double asAtravessa, double b, double s, double fyd, double fctd)
    {
        var (bs, bc) = Beta(asAtravessa / (b * s) * 100);
        return bs * asAtravessa * fyd / (b * s) + bc * fctd;
    }

    /// <summary>Passo 12 — ressalto: só fôrma e apoio de alvenaria (decisão do usuário, 25/11/2026); a alvenaria entra no CP da viga.</summary>
    public static void Ressalto(ContextoCalculoViga c)
    {
        var ress = c.Ressalto;
        if (!ress.Existe) return;
        c.R.Memoria.Add(new PassoMemoria
        {
            Titulo = "12. Ressalto",
            Linhas =
            {
                $"Ressalto de {N(ress.Largura, "0.#")} × {N(ress.Altura, "0.#")} cm: só fôrma e apoio de alvenaria (decisão do usuário); " +
                "a carga da alvenaria entra no CP da viga " +
                "(tabela CARGA DA VIGA) e a armadura do ressalto é a construtiva do template.",
            },
        });
    }
}
