using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Bitolas compostas e feixes nas longitudinais da viga (D63, item 4).</summary>
[Collection("Pilar")]
public class VigaComposicaoLongTests
{
    private const double B = 30, H = 60, Cob = 2.5, PhiT = 6.3;
    private static readonly ExtremidadeViga Reta = new ExtremidadeViga();

    private static LinhaLongViga L(int linha, string f, int q, double phi, int camada = 1, int feixe = 1) =>
        new LinhaLongViga { Linha = linha, Funcao = f, Quantidade = q, Bitola = phi, Camada = camada, Feixe = feixe, Ini = 0, Fim = 500 };

    private static List<(double X, double Y)> Pontos(LinhaLongViga l, List<LinhaLongViga> todas) =>
        TemplateVigaPreMoldada.PontosNaSecao(l, B, H, Cob, Cob, Cob, PhiT, todas);

    /// <summary>Bitolas da fila da esquerda para a direita (pelos pontos de cada linha).</summary>
    private static List<double> Fila(List<LinhaLongViga> todas) =>
        todas.SelectMany(l => Pontos(l, todas).Select(p => (p.X, l.Bitola))).OrderBy(q => q.X).Select(q => q.Bitola).ToList();

    [Theory]
    [InlineData("2x16;1x12.5", "16;12.5;16")]
    [InlineData("2x16;2x12.5", "16;12.5;12.5;16")]
    [InlineData("2x20;2x16;1x12.5", "20;16;12.5;16;20")]
    [InlineData("1x12.5;2x16", "16;12.5;16")]   // a ordem da tabela não importa: a maior vai aos cantos
    public void ArranjoSimetricoComAsMaioresNosCantos(string linhas, string esperado)
    {
        var todas = linhas.Split(';').Select((s, i) =>
        {
            var p = s.Split('x');
            return L(i + 1, TemplateVigaPreMoldada.FInferior, int.Parse(p[0]), double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture));
        }).ToList();
        var esp = esperado.Split(';').Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        Assert.Equal(esp, Fila(todas));
        TemplateVigaPreMoldada.ArranjoSimetrico(todas, out bool sim);
        Assert.True(sim);
    }

    [Fact]
    public void FilaUniformeEntreOsCantosEBarrasNoEstribo()
    {
        var todas = new List<LinhaLongViga> { L(1, TemplateVigaPreMoldada.FInferior, 2, 16), L(2, TemplateVigaPreMoldada.FInferior, 1, 12.5) };
        var p16 = Pontos(todas[0], todas);
        var p12 = Pontos(todas[1], todas);
        double t = PhiT / 10;
        Assert.Equal(Cob + t + 0.8, p16[0].X, 9);                 // canto: cobrimento + estribo + φ/2 do canto
        Assert.Equal(B - Cob - t - 0.8, p16[1].X, 9);
        Assert.Equal(B / 2, p12[0].X, 9);                         // a sobra ímpar no centro
        Assert.Equal(Cob + t + 0.8, p16[0].Y, 9);                 // todas encostadas no estribo do fundo
        Assert.Equal(Cob + t + 0.625, p12[0].Y, 9);
    }

    [Fact]
    public void LinhaSozinhaComoAntes()
    {
        var l = L(1, TemplateVigaPreMoldada.FInferior, 3, 16);
        var p = Pontos(l, new List<LinhaLongViga> { l });
        double t = PhiT / 10, xl = Cob + t + 0.8, xr = B - Cob - t - 0.8;
        Assert.Equal(new[] { xl, (xl + xr) / 2, xr }, p.Select(q => q.X).ToArray());
    }

    [Fact]
    public void SobrasImparesNaoFechamSimetricoEAvisam()
    {
        var todas = new List<LinhaLongViga> { L(1, TemplateVigaPreMoldada.FInferior, 1, 16), L(2, TemplateVigaPreMoldada.FInferior, 1, 12.5), L(3, TemplateVigaPreMoldada.FInferior, 2, 10) };
        Assert.Equal(new[] { 10, 16, 12.5, 10 }, Fila(todas));   // sobras no meio, da maior para a menor
        TemplateVigaPreMoldada.ArranjoSimetrico(todas, out bool sim);
        Assert.False(sim);
        var v = Valores("Inferior|1|16|1|0|0||;Inferior|1|12.5|1|0|0||;Superior|2|10|1|0|0||");
        var avisos = new List<string>();
        TemplateVigaPreMoldada.LerLongitudinais(v, 600, 2.5, Reta, Reta, avisos);
        Assert.Contains(avisos, a => a.Contains("não simétrico"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void FeixeSemSobreposicaoEDentroDoCobrimento(int n)
    {
        foreach (var f in new[] { TemplateVigaPreMoldada.FInferior, TemplateVigaPreMoldada.FSuperior })
        {
            var todas = new List<LinhaLongViga> { L(1, f, 2 * n, 12.5, feixe: n), L(2, f, 1, 12.5) };
            var pts = todas.SelectMany(l => Pontos(l, todas).Select(p => (p.X, p.Y, R: l.Bitola / 20, l.Linha))).ToList();
            Assert.Equal(2 * n + 1, pts.Count);
            double t = PhiT / 10;
            foreach (var p in pts)
            {
                // dentro do estribo (cobrimento + estribo)
                Assert.True(p.X - p.R >= Cob + t - 1e-9 && p.X + p.R <= B - Cob - t + 1e-9);
                Assert.True(p.Y - p.R >= Cob + t - 1e-9 && p.Y + p.R <= H - Cob - t + 1e-9);
            }
            for (int i = 0; i < pts.Count; i++)
                for (int j = i + 1; j < pts.Count; j++)
                {
                    double dd = Math.Sqrt(Math.Pow(pts[i].X - pts[j].X, 2) + Math.Pow(pts[i].Y - pts[j].Y, 2));
                    Assert.True(dd >= pts[i].R + pts[j].R - 1e-9, $"barras sobrepostas ({f}, feixe {n})");
                }
            // as barras de um feixe se tocam
            var f1 = Pontos(todas[0], todas).Take(n).ToList();
            Assert.Equal(1.25, Math.Sqrt(Math.Pow(f1[0].X - f1[1].X, 2) + Math.Pow(f1[0].Y - f1[1].Y, 2)), 9);
            if (n == 3)
            {
                // triângulo: a barra de cima (de baixo, nas superiores) para dentro da seção
                Assert.Equal(f == TemplateVigaPreMoldada.FInferior, f1[2].Y > f1[0].Y);
                Assert.Equal(1.25, Math.Sqrt(Math.Pow(f1[2].X - f1[0].X, 2) + Math.Pow(f1[2].Y - f1[0].Y, 2)), 9);
            }
        }
    }

    [Fact]
    public void FeixeContaComoUmaPosicaoEOFeixeVaiAoCantoPeloPhiN()
    {
        // pedido do engenheiro: feixes 2ø10 nos cantos e 1ø12.5 no centro (φn = 14,1 mm > 12,5)
        var todas = new List<LinhaLongViga> { L(1, TemplateVigaPreMoldada.FInferior, 4, 10, feixe: 2), L(2, TemplateVigaPreMoldada.FInferior, 1, 12.5) };
        var arr = TemplateVigaPreMoldada.ArranjoSimetrico(todas, out bool sim);
        Assert.True(sim);
        Assert.Equal(new[] { 1, 2, 1 }, arr.Select(l => l.Linha).ToArray());
        Assert.Equal(B / 2, Pontos(todas[1], todas).Single().X, 9);
    }

    private static ValoresTemplate Valores(string longs)
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        v["B"] = "30"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta";
        v["CobFundo"] = "2.5"; v["CobTopo"] = "2.5"; v["CobLateral"] = "2.5"; v["EstBitola"] = "6.3";
        v["Longitudinais"] = longs;
        return v;
    }

    [Fact]
    public void ValorAntigoSemAColunaFeixeLidoComUmaBarra()
    {
        var avisos = new List<string>();
        var ls = TemplateVigaPreMoldada.LerLongitudinais(Valores("Inferior|3|16|1|0|0||;Superior|2|10|1|0|0||"), 600, 2.5, Reta, Reta, avisos);
        Assert.All(ls, l => Assert.Equal(1, l.Feixe));
        var novo = TemplateVigaPreMoldada.LerLongitudinais(Valores("Inferior|4|10|1|0|0|||2"), 600, 2.5, Reta, Reta, avisos);
        Assert.Equal(2, novo.Single().Feixe);
        Assert.Equal(4, novo.Single().Quantidade);
        Assert.DoesNotContain(avisos, a => a.Contains("feixe"));
        // Qtd que não fecha feixes: avisa e arredonda para cima o número de feixes
        var torto = TemplateVigaPreMoldada.LerLongitudinais(Valores("Inferior|5|10|1|0|0|||2"), 600, 2.5, Reta, Reta, avisos);
        Assert.Equal(6, torto.Single().Quantidade);
        Assert.Contains(avisos, a => a.Contains("não fecham feixes de 2"));
    }

    [Fact]
    public void AreaEAlturaUtilDaComposicao()
    {
        // 2ø16 + 1ø12.5: As = soma das barras; d pelo centro de gravidade (as barras encostam no estribo, centros em alturas diferentes)
        var v = Valores("Inferior|2|16|1|0|0||;Inferior|1|12.5|1|0|0||;Superior|2|10|1|0|0||");
        var ls = TemplateVigaPreMoldada.LerLongitudinais(v, 600, 2.5, Reta, Reta, new List<string>());
        double area = ls.Where(l => l.Inferior).Sum(l => l.Quantidade * Math.PI * l.Bitola * l.Bitola / 400);
        Assert.Equal(2 * Math.PI * 1.6 * 1.6 / 4 + Math.PI * 1.25 * 1.25 / 4, area, 9);
        double t = 0.63, a16 = 2 * 16 * 16, a12 = 12.5 * 12.5;
        double yCg = (a16 * (2.5 + t + 0.8) + a12 * (2.5 + t + 0.625)) / (a16 + a12);
        Assert.Equal(60 - yCg, TemplateVigaPreMoldada.AlturaUtil(v), 9);
        // uma bitola só: como antes, h − cobrimento − estribo − φ/2
        Assert.Equal(60 - 2.5 - t - 0.8, TemplateVigaPreMoldada.AlturaUtil(Valores("Inferior|3|16|1|0|0||")), 9);
        // feixe em triângulo sobe o centro de gravidade: r·√3/3 acima da base
        double dTri = TemplateVigaPreMoldada.AlturaUtil(Valores("Inferior|3|16|1|0|0|||3"));
        Assert.Equal(60 - (2.5 + t + 0.8) - 0.8 * Math.Sqrt(3) / 3, dTri, 9);
    }

    [Fact]
    public void VerificacaoDeEspacamentoUsaOFeixeComoUmElemento()
    {
        var t = new TemplateVigaPreMoldada();
        var v = Valores("Inferior|6|12.5|1|0|0|||2;Superior|2|10|1|0|0||");
        var r = t.Gerar(v, new ConfiguracaoArmadura());
        // as barras do feixe se tocam, mas não acusam espaçamento livre nulo
        Assert.DoesNotContain(r.Avisos, a => a.Contains("V4"));
        Assert.Contains(r.Textos, x => x.Texto.Contains("(FEIXE DE 2)"));
        // relação do aço: as 6 barras
        Assert.Equal(6, r.Barras.Single(b => b.Nome == "long1").Quantidade);
    }
}
