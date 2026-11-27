using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Peso próprio por trecho de seção na análise da viga (D59, 27/11/2026): cada trecho (ponta cheia, transição e vão da terça; dente; aba)
/// recebe a área dele × peso específico, em vez da média uniforme. Conferido contra a conta à mão (áreas pelos vértices do padrão da terça,
/// reações e momento do biapoiado pela estática).
/// </summary>
[Collection("Pilar")]   // o catálogo de dentes é estático
public class PesoProprioPorTrechoTests
{
    private static DadosVigaJanela Exemplo(string nome) => ExemplosJanelaViga.Vigas().First(v => v.Valores["Nome"] == nome);

    private static double Shoelace(IList<(double Y, double Z)> p)
    {
        double a = 0;
        for (int i = 0; i < p.Count; i++) { var (y0, z0) = p[i]; var (y1, z1) = p[(i + 1) % p.Count]; a += y0 * z1 - y1 * z0; }
        return Math.Abs(a) / 2;
    }

    /// <summary>
    /// Terça do exemplo (bf 21, h 30, mesa 6 junto da alma e 3,5 na ponta, alma 7 → 5, ponta cheia 21/18): os 8 vértices do vão e os mesmos
    /// sobre o trapézio da ponta, andando em linha reta com o enchimento s (0 = vão, 1 = ponta cheia).
    /// </summary>
    private static List<(double, double)> Terca(double s)
    {
        double c = 10.5;
        (double, double) Ponta(double z, bool dir) { double w = 18 + 3 * z / 30; return (dir ? c + w / 2 : c - w / 2, z); }
        var vao = new[] { (c - 2.5, 0.0), (c + 2.5, 0.0), (c + 3.5, 24.0), (21.0, 26.5), (21.0, 30.0), (0.0, 30.0), (0.0, 26.5), (c - 3.5, 24.0) };
        var pta = new[] { Ponta(0, false), Ponta(0, true), Ponta(24, true), Ponta(26.5, true), (21.0, 30.0), (0.0, 30.0), Ponta(26.5, false), Ponta(24, false) };
        return vao.Zip(pta, (a, b) => (a.Item1 + s * (b.Item1 - a.Item1), a.Item2 + s * (b.Item2 - a.Item2))).ToList();
    }

    [Fact]
    public void TercaComPesoPorTrechoReacoesEMomentoContraAContaAMao()
    {
        // áreas à mão: ponta cheia = trapézio (21 + 18)/2 × 30 = 585 cm²; vão = alma (5 + 7)/2 × 24 + mesa 21 × 6 − 2 × 7 × 2,5/2 = 144 + 108,5 = 252,5 cm²
        Assert.Equal(585, Shoelace(Terca(1)), 9);
        Assert.Equal(252.5, Shoelace(Terca(0)), 9);
        // transição (20 cm): a área varia em parábola com s → média exata por Simpson (A1 + 4·A½ + A0)/6
        double aTr = (585 + 4 * Shoelace(Terca(0.5)) + 252.5) / 6;
        double g = 25;   // kN/m³ (2500 kgf/m³ do template)
        double pP = 585 / 1e4 * g, pT = aTr / 1e4 * g, pV = 252.5 / 1e4 * g;   // kN/m

        var c = CalculoJanelaViga.Rodar(Exemplo("T1"), new ConfiguracaoArmadura());
        var r = c.Analise;
        double L = r.L;
        Assert.Equal(1014, L, 9);
        Assert.True(r.PPPorTrecho);
        var esperado = new[] { pP, pT, pV, pT, pP };
        Assert.Equal(esperado.Length, r.PPTrechos.Count);
        for (int i = 0; i < esperado.Length; i++) Assert.Equal(esperado[i], r.PPTrechos[i], 9);

        // trechos de carga (x0, x1 em cm; w em kN/m); sem laje no exemplo: o caso PP é só o peso próprio da viga
        Assert.Equal(0, c.Dados.Entrada.LajePP.Linear, 9);
        var trechos = new[] { (0.0, 20.0, pP), (20.0, 40.0, pT), (40.0, L - 40, pV), (L - 40, L - 20, pT), (L - 20, L, pP) };
        double W = trechos.Sum(t => t.Item3 * (t.Item2 - t.Item1) / 100);                 // kN
        Assert.Equal(W * 100 / L, r.PPViga, 9);                                           // a média = volume × γ / L
        Assert.Equal(W, r.Linear[CasoViga.PP] * L / 100, 9);

        // apoios nas pontas e peça simétrica: cada reação = W/2, nos dois modelos (rotulado e semirrígido)
        Assert.Equal(0, r.ApoioE, 9); Assert.Equal(0, r.ApoioD, 9);
        foreach (var m in r.Modelos)
        {
            Assert.Equal(W / 2, m.Reacoes[CasoViga.PP].E, 6);
            Assert.Equal(W / 2, m.Reacoes[CasoViga.PP].D, 6);
        }
        // momento do rotulado no nó mais perto do meio: M(x) = R·x − Σ w·(trecho à esquerda de x)·(braço)
        double MaMao(double x)
        {
            double m = W / 2 * x / 100;
            foreach (var (x0, x1, w) in trechos)
            {
                double b = Math.Min(x1, x);
                if (b <= x0) continue;
                m -= w * (b - x0) / 100 * (x - (x0 + b) / 2) / 100;
            }
            return m;   // kN·m
        }
        var rot = r.Modelos.First(m => m.AlfaRE <= 0 && m.AlfaRD <= 0);
        // (só os pontos das estações: o ponto extra logo à direita de cada nó, em x + 0,001, repete o esforço do nó)
        var pts = rot.Casos[CasoViga.PP];
        var meio = pts.Where((p, i) => i == 0 || p.X - pts[i - 1].X > 0.01).OrderBy(p => Math.Abs(p.X - L / 2)).First();
        Assert.Equal(MaMao(meio.X), meio.M, 6);
        // e nas divisas dos trechos (ponta cheia | transição | vão)
        foreach (double x in new[] { 20.0, 40.0 })
            Assert.Equal(MaMao(x), rot.Casos[CasoViga.PP].First(p => Math.Abs(p.X - x) < 1e-6).M, 6);
        // com a média uniforme o momento do meio seria W·L/8 — diferente: as pontas cheias pesam mais perto dos apoios
        Assert.True(Math.Abs(MaMao(L / 2) - W * L / 100 / 8) > 0.01);

        // a folha mostra que é por trecho: a linha do PP e a tabela CARGA DA VIGA com uma linha por trecho (A a E)
        var des = DesenhoAnaliseViga.Gerar(r, c.Dados.Entrada, c.Dados.Valores, UnidadesJanela.De("kN"), c.Catalogo, 50, 2.0, c.Calculo);
        Assert.Contains(des.Textos, t => t.Texto.StartsWith("PP,viga por trecho (A a E"));
        var tv = des.Tabelas.Single(t => t.Titulo == TabelasAnaliseViga.TViga);
        Assert.Equal(new[] { "PP,viga A", "PP,viga B", "PP,viga C", "PP,viga D", "PP,viga E" },
            tv.Linhas.Where(l => l[0].StartsWith("PP,viga")).Select(l => l[0]).ToArray());
        Assert.DoesNotContain(tv.Linhas, l => l[0] == "PP,viga");
    }

    [Fact]
    public void VigaPrismaticaContinuaComACargaUniforme()
    {
        // I do exemplo (sem dente nem aba): um trecho só, PP = área × γ, a mesma carga uniforme de antes
        var c = CalculoJanelaViga.Rodar(Exemplo("V5"), new ConfiguracaoArmadura());
        var r = c.Analise;
        Assert.False(r.PPPorTrecho);
        double pp = Assert.Single(r.PPTrechos);
        Assert.Equal(r.Trechos[0].A / 1e4 * 25, pp, 12);
        Assert.Equal(pp, r.PPViga, 12);
        // biapoiado com carga uniforme: Md do PP no meio = p·ℓ²/8
        var rot = r.Modelos.First(m => m.AlfaRE <= 0 && m.AlfaRD <= 0);
        double l = r.Vao / 100;
        Assert.Equal(r.Linear[CasoViga.PP] * l * l / 8, rot.Casos[CasoViga.PP].Max(p => p.M), 3);
        var des = DesenhoAnaliseViga.Gerar(r, c.Dados.Entrada, c.Dados.Valores, UnidadesJanela.De("kN"), c.Catalogo, 50, 2.0, c.Calculo);
        Assert.Contains(des.Tabelas.Single(t => t.Titulo == TabelasAnaliseViga.TViga).Linhas, q => q[0] == "PP,viga");
    }
}
