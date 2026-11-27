using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Geometria.Secao;
using DEB.Core.Motor;
using DEB.Core.Pecas;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>D57, passo 1: toda seção de viga é um polígono; propriedades pela integração no contorno, conferidas à mão.</summary>
[Collection("Pilar")]
public class VigaSecaoPoligonalTests
{
    private static void Perto(double esperado, double atual, double tol = 1e-6) =>
        Assert.True(Math.Abs(esperado - atual) <= tol * Math.Max(1, Math.Abs(esperado)), $"esperado {esperado}, obtido {atual}");

    [Fact]
    public void RetanguloPelaIntegracao()
    {
        var s = SecaoViga.Retangulo(20, 60);
        Assert.Equal(FamiliaSecaoViga.Retangular, s.Familia);
        Assert.True(s.Retangular);
        Perto(1200, s.Area);
        Perto(30, s.CG.Z);
        Perto(20 * Math.Pow(60, 3) / 12, s.Inercia);
        Perto(60 * Math.Pow(20, 3) / 12, s.Iz);
        Perto(0, s.Iyz);
        Perto(160, s.Perimetro);
        Assert.False(s.Assimetrica);
    }

    [Fact]
    public void TPelaIntegracaoIgualAContaAMao()
    {
        // alma 20 × 45, mesa 60 × 15: A = 1800; zg = 37,5; I = 151875 + 202500 + 16875 + 202500
        var s = SecaoViga.T(20, 60, 60, 15);
        Perto(1800, s.Area);
        Perto(37.5, s.CG.Z);
        Perto(573750, s.Inercia);
        Perto(0, s.Iyz);
        Assert.Equal(FamiliaSecaoViga.T, s.Familia);
    }

    [Fact]
    public void LTemProdutoDeInerciaNaoNulo()
    {
        // alma 20 × 60 + aba 20 × 15 no fundo, à direita: yg = 14, zg = 25,5; Iyz = 1200·(−4)·4,5 + 300·16·(−18) = −108000
        var p = SecaoTransversal.L(20, 60, 15, 20).Contorno();
        Perto(-108000, p.Iyz);
        var s = SecaoViga.Digitada(p.Contorno);
        Assert.Equal(FamiliaSecaoViga.L, s.Familia);
        Assert.True(s.Assimetrica);
    }

    [Fact]
    public void IComMisulasIgualAoPoligonoDoExemplo()
    {
        // o polígono da viga V4 dos exemplos da janela: mesas 50 × 12 (+ mísula 5) e 40 × 15 (+ mísula 10), alma 16, h = 80
        var ex = new List<(double, double)> { (-20, 0), (20, 0), (20, 15), (8, 25), (8, 63), (25, 68), (25, 80), (-25, 80), (-25, 68), (-8, 63), (-8, 25), (-20, 15) };
        var s = SecaoViga.I(16, 80, 50, 12, 5, 40, 15, 10);
        var r = new SecaoPoligonal { Contorno = ex };
        Perto(r.Area, s.Area);
        Perto(r.CG.Z, s.CG.Z);
        Perto(r.Iy, s.Inercia);
        var dig = SecaoViga.Digitada(ex);
        Assert.Equal(FamiliaSecaoViga.I, dig.Familia);
        Perto(16, dig.LarguraAlma, 1e-3);
    }

    [Fact]
    public void ISemMisulaIgualAIDaD28()
    {
        var s = SecaoViga.I(15, 90, 50, 15, 0, 40, 20, 0);
        var d28 = SecaoTransversal.I(15, 90, 15, 17.5, 17.5, 20, 12.5, 12.5);
        Perto(d28.Area, s.Area);
        Perto(d28.Iy, s.Inercia);
        Assert.Equal(FamiliaSecaoViga.I, SecaoViga.Digitada(s.Contorno.Contorno).Familia);
    }

    [Fact]
    public void CalhaUPelaIntegracaoEReconhecida()
    {
        // b = 40, paredes 57 e 40, fundo 10, paredes de 5 (topo) a 8 (fundo)
        var s = SecaoViga.U(40, 57, 40, 10, 5, 8);
        double area = 40 * 10 + (5 + 8) / 2.0 * 47 + (5 + 8) / 2.0 * 30;
        Perto(area, s.Area);
        Assert.Equal(FamiliaSecaoViga.U, s.Familia);
        Assert.True(s.Assimetrica);   // paredes de alturas diferentes
        Assert.Equal(FamiliaSecaoViga.U, SecaoViga.Digitada(s.Contorno.Contorno).Familia);
    }

    [Fact]
    public void TercaTVariaDaPontaCheiaAoVao()
    {
        var p = SecaoViga.ParametrosGerador("terca").ToDictionary(q => q.Nome, q => q.Padrao);   // bf 21, h 30, biP 18, cP 20, tP 20
        double L = 1000;
        var ponta = SecaoViga.TercaTEm(p, 0, L);
        Perto((21 + 18) / 2.0 * 30, ponta.Area);
        var vao = SecaoViga.TercaTEm(p, L / 2, L);
        var vao2 = SecaoViga.TercaT(21, 30, 6, 3.5, 7, 5);
        Perto(vao2.Area, vao.Area);
        // mesa: 21 × 3,5 + a faixa da mísula (largura de 7 a 21 em 2,5) + alma (7 + 5)/2 × 24
        Perto(21 * 3.5 + (7 + 21) / 2.0 * 2.5 + (7 + 5) / 2.0 * 24, vao.Area);
        var meio = SecaoViga.TercaTEm(p, 30, L);   // no meio da transição
        Assert.InRange(meio.Area, vao.Area + 1, ponta.Area - 1);
        Assert.Equal(FamiliaSecaoViga.TercaT, SecaoViga.Digitada(vao.Contorno.Contorno).Familia);
    }

    [Fact]
    public void DeslocamentoDoRetanguloEDoT()
    {
        var r = DeslocamentoPoligono.ParaDentro(SecaoPoligonal.Retangulo(20, 60).Contorno, 3);
        Assert.Equal(4, r.Count);
        Perto(14 * 54, Math.Abs(DeslocamentoPoligono.AreaComSinal(r)));
        Assert.Contains(r, q => Math.Abs(q.Y - 3) < 1e-9 && Math.Abs(q.Z - 3) < 1e-9);
        // cobrimento por face: fundo 4, topo 2, laterais 3
        var f = DeslocamentoPoligono.ParaDentro(SecaoPoligonal.Retangulo(20, 60).Contorno, DeslocamentoPoligono.PorFace(4, 2, 3));
        Assert.Contains(f, q => Math.Abs(q.Y - 3) < 1e-9 && Math.Abs(q.Z - 4) < 1e-9);
        Assert.Contains(f, q => Math.Abs(q.Y - 17) < 1e-9 && Math.Abs(q.Z - 58) < 1e-9);
        var t = SecaoViga.T(20, 60, 60, 15).Contorno.Contorno;
        var td = DeslocamentoPoligono.ParaDentro(t, 2);
        Assert.True(DeslocamentoPoligono.Valido(t, td));
        // o canto reentrante da mesa com a alma: face da alma a y = 20 + 2, fundo da mesa a z = 45 + 2
        Assert.Contains(td, q => Math.Abs(q.Y - 22) < 1e-9 && Math.Abs(q.Z - 47) < 1e-9);
        // deslocamento maior que a metade da alma: inválido
        Assert.False(DeslocamentoPoligono.Valido(t, DeslocamentoPoligono.ParaDentro(t, 11)));
    }

    /// <summary>A soma das partes (alma + abas), como a análise fazia antes da D57.</summary>
    private static (double A, double Zg, double I) SecaoPorPartes(double x, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba)
    {
        bool denteE = e.TemDente && x < e.CompDente - 1e-6, denteD = d.TemDente && x > L - d.CompDente + 1e-6;
        double recorte = denteE ? e.Recorte(h) : denteD ? d.Recorte(h) : 0;
        var partes = new List<SecaoPoligonal> { SecaoPoligonal.Retangulo(b, h - recorte, 0, recorte) };
        if (aba.Em(x))
        {
            double z0 = aba.Base, z1 = aba.Base + aba.Altura, zp = z1 - aba.AltPonta;
            if (z1 > recorte + 1e-6)
            {
                double zc0 = Math.Max(z0, recorte), zcp = Math.Max(zp, recorte);
                if (aba.Esquerda) partes.Add(new SecaoPoligonal { Contorno = { (0, zc0), (0, z1), (-aba.Largura, z1), (-aba.Largura, zcp) } });
                if (aba.Direita) partes.Add(new SecaoPoligonal { Contorno = { (b, zc0), (b + aba.Largura, zcp), (b + aba.Largura, z1), (b, z1) } });
            }
        }
        double A = partes.Sum(p => p.Area), zg = partes.Sum(p => p.Area * p.CG.Z) / A;
        return (A, zg, partes.Sum(p => p.Iy + p.Area * Math.Pow(p.CG.Z - zg, 2)));
    }

    [Theory]
    [InlineData(TemplateVigaPreMoldada.AbaSem, 0, 0, 0)]
    [InlineData(TemplateVigaPreMoldada.AbaDois, 15, 0, 0)]
    [InlineData(TemplateVigaPreMoldada.AbaDir, 20, 12, 0)]
    [InlineData(TemplateVigaPreMoldada.AbaEsq, 20, 12, 37.5)]
    [InlineData(TemplateVigaPreMoldada.AbaDois, 15, 12, 55)]
    public void AnaliseDaSecaoNaoMudouComOPoligono(string aba, double alt, double altPonta, double baseAba)
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        v["B"] = "30"; v["H"] = "70"; v["L"] = "600"; v["Aba"] = aba; v["AbaLargura"] = "18"; v["AbaAltura"] = Fmt.N(alt);
        v["AbaAlturaPonta"] = Fmt.N(altPonta); v["AbaBase"] = Fmt.N(baseAba);
        var av = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, av);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, av);
        var ab = TemplateVigaPreMoldada.LerAba(v, 70, 600, e, d, av);
        foreach (double x in new[] { 5.0, 20, 150, 300, 590 })
        {
            var antes = SecaoPorPartes(x, 30, 70, 600, e, d, ab);
            var agora = AnaliseViga.Secao(x, 30, 70, 600, e, d, ab);
            Perto(antes.A, agora.A, 1e-12);
            Perto(antes.Zg, agora.Zg, 1e-12);
            Perto(antes.I, agora.I, 1e-10);
        }
    }

    [Fact]
    public void SecaoDoTemplatePelaForma()
    {
        var d = new DadosVigaJanela { Forma = "L" };
        d.Valores["B"] = "30"; d.Valores["H"] = "70"; d.Valores["Aba"] = TemplateVigaPreMoldada.AbaDir; d.Valores["AbaLargura"] = "15"; d.Valores["AbaAltura"] = "25";
        d.AplicarForma();
        var s = d.SecaoVao();
        Assert.Equal(FamiliaSecaoViga.L, s.Familia);
        Perto(30 * 70 + 15 * 25, s.Area);
        var r = new DadosVigaJanela();
        Assert.Equal(FamiliaSecaoViga.Retangular, r.SecaoVao().Familia);
    }

    [Fact]
    public void GeradoresNaJanelaMontamOPoligonoEVoltamDoJson()
    {
        var d = new DadosVigaJanela { Forma = "I" };
        d.SecaoParametros["bw"] = 14; d.SecaoParametros["h"] = 100;
        d.Entrada.FlexaoObliqua = true; d.Entrada.LateralQ = 1.5; d.Entrada.TorcaoSecao = true; d.Entrada.ExcTorcao = 4; d.Entrada.Estagios = true;
        d.AplicarForma();
        Assert.True(d.Poligonal && d.Gerador);
        Assert.Equal(12, d.Poligono.Count);
        Perto(100, d.Valores.Numero("H"));
        Perto(14, d.Valores.Numero("B"), 0.05);
        var j = ContratoJanelaViga.DeJson(Json.Ler(Json.Gravar(ContratoJanelaViga.ParaJson(d))));
        Assert.Equal("I", j.Forma);
        Perto(14, j.SecaoParametros["bw"]);
        Assert.True(j.Entrada.FlexaoObliqua && j.Entrada.TorcaoSecao && j.Entrada.Estagios);
        Perto(1.5, j.Entrada.LateralQ); Perto(4, j.Entrada.ExcTorcao);
        Assert.Equal(FamiliaSecaoViga.I, j.SecaoVao().Familia);
        // parâmetro que não forma a seção: erro de entrada
        var ruim = new DadosVigaJanela { Forma = "U" };
        ruim.SecaoParametros["hf"] = 80;
        Assert.Contains(ContratoJanelaViga.Validar(ruim), m => m.Contains("Calha U"));
    }

    [Fact]
    public void TercaComSecaoVariavelNaAnalise()
    {
        var d = new DadosVigaJanela { Forma = "terca" };
        d.Valores["L"] = "800"; d.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; d.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        d.AplicarForma();
        d.PrepararCalculo();
        Assert.NotNull(d.Entrada.ContornoEm);
        var r = AnaliseViga.Rodar(d.Valores, d.Entrada);
        var vao = SecaoViga.DoGerador("terca", d.SecaoParametros);
        double ppVao = vao.Area / 1e4 * 25;   // kN/m só com a seção do vão
        Assert.True(r.PPViga > ppVao + 1e-6, "as pontas cheias pesam mais que a seção do vão");
        Assert.True(r.PPViga < ppVao * 1.2);
    }
}
