using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Modelo3D;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Viga com 2º estágio (D63, itens 11 e 12): a capa em T/L com a largura colaborante da NBR 6118 (14.6.2.2) e toda a armadura
/// transversal (estribos da alma, suspensão, estribos do dente, curtos das aberturas) subindo até o topo da capa menos o cobrimento.
/// </summary>
[Collection("Pilar")]
public class VigaSegundoEstagioTests
{
    private static ValoresTemplate Valores(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        v["Longitudinais"] = "Inferior|3|16|1|0|0||;Superior|2|10|1|0|0||";
        v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10";
        ajustar?.Invoke(v);
        return v;
    }

    private static CapaViga Capa(ValoresTemplate v)
    {
        var avisos = new List<string>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        return TemplateVigaPreMoldada.LerCapa(v, b, L, e, d, TemplateVigaPreMoldada.LerAba(v, h, L, e, d, avisos), TemplateVigaPreMoldada.LerRessalto(v, b, h, avisos));
    }

    private static void DuasAbas(ValoresTemplate v) { v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaLargura"] = "15"; v["AbaAltura"] = "20"; }

    private static ResultadoTemplate Gerar(ValoresTemplate v) => new TemplateVigaPreMoldada().Gerar(v, new ConfiguracaoArmadura());

    private static double Altura(BarraTemplate b) => b.Vertices.Max(p => p.Y) - b.Vertices.Min(p => p.Y);

    [Theory]
    [InlineData(600, 0, 60)]      // sem b2: 0,10·a
    [InlineData(600, 80, 40)]     // 0,5·b2 manda
    [InlineData(600, 200, 60)]    // 0,10·a manda
    [InlineData(300, 0, 30)]
    public void B1PelaNorma(double a, double b2, double b1) => Assert.Equal(b1, CapaViga.B1(a, b2), 9);

    [Fact]
    public void AbasDosDoisLadosFormamT()
    {
        // a = o vão de cálculo pelos apoios automáticos (os furos de pino do padrão, a 11,5 cm das pontas): 600 − 23 = 577 cm
        var c = Capa(Valores(DuasAbas));
        Assert.Equal("T", c.Forma);
        Assert.Equal(577, c.A, 9);
        Assert.Equal(57.7, c.B1E, 9);
        Assert.Equal(57.7, c.B1D, 9);
        Assert.Equal(20 + 2 * 57.7, c.Bf, 9);
        Assert.Equal(-57.7, c.XIni, 9);
        Assert.Equal(77.7, c.XFim, 9);
        Assert.Contains("14.6.2.2", c.Memoria());
        Assert.Contains("bf = bw + 2·b1", c.Memoria());
        // distância livre até a vizinha: b1 ≤ 0,5·b2
        var c2 = Capa(Valores(v => { DuasAbas(v); v["SegEstagioB2"] = "80"; }));
        Assert.Equal(40, c2.B1E, 9);
        Assert.Equal(100, c2.Bf, 9);
        Assert.Contains("0,5·b2", c2.Memoria());
    }

    [Fact]
    public void RessaltoFormaLSoParaOLadoDaLaje()
    {
        // ressalto rente à face esquerda: a laje (e a capa) fica do lado direito; a capa encosta no ressalto
        var c = Capa(Valores(v => { v["Ressalto"] = TemplateVigaPreMoldada.RessaltoEsq; v["RessaltoLargura"] = "8"; v["RessaltoAltura"] = "20"; }));
        Assert.Equal("L", c.Forma);
        Assert.Equal(0, c.B1E, 9);
        Assert.Equal(57.7, c.B1D, 9);
        Assert.Equal(20 + 57.7, c.Bf, 9);
        Assert.Equal(8, c.XIni, 9);
        Assert.Equal(77.7, c.XFim, 9);
        var cd = Capa(Valores(v => { v["Ressalto"] = TemplateVigaPreMoldada.RessaltoDir; v["RessaltoLargura"] = "8"; v["RessaltoAltura"] = "20"; }));
        Assert.Equal(57.7, cd.B1E, 9);
        Assert.Equal(0, cd.B1D, 9);
        Assert.Equal(12, cd.XFim, 9);
        // aba de laje de um lado só: L para o lado dela
        var ca = Capa(Valores(v => { v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "15"; v["AbaAltura"] = "20"; }));
        Assert.Equal("L", ca.Forma);
        Assert.Equal(57.7, ca.B1D, 9);
        Assert.Equal(0, ca.B1E, 9);
    }

    [Fact]
    public void SemLajeLateralACapaFicaRetangular()
    {
        var c = Capa(Valores());
        Assert.Equal("retangular", c.Forma);
        Assert.Equal(20, c.Bf, 9);
        Assert.False(c.TemMesa);
        // consolo curto (apoio de outra viga) não é laje
        var cc = Capa(Valores(v => { v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "25"; v["AbaAltura"] = "23.5"; v["AbaIni"] = "280"; v["AbaFim"] = "320"; }));
        Assert.False(cc.TemMesa);
        // sem 2º estágio: nada
        Assert.False(Capa(Valores(v => { DuasAbas(v); v["SegEstagio"] = "Não"; })).Existe);
    }

    [Fact]
    public void SecoesDesenhamACapaEmTComACotaDeBf()
    {
        var r = Gerar(Valores(DuasAbas));
        // a capa nas seções (forma e armadura): o contorno tracejado com a largura bf = 20 + 2·57,7 = 135,4
        var capas = r.Contornos.Where(k => k.Layer == "ARM-FURO-OCULTO" && Math.Abs(k.Vertices.Max(p => p.X) - k.Vertices.Min(p => p.X) - 135.4) < 1e-6).ToList();
        Assert.True(capas.Count >= 2, $"capas em T: {capas.Count}");
        Assert.All(capas, k => Assert.Equal(10, k.Vertices.Max(p => p.Y) - k.Vertices.Min(p => p.Y), 6));
        Assert.Contains(r.Cotas, q => q.Texto == "bf = " + KitDesenho.Num(135.4, "0.#"));
        // retangular: a capa na largura da alma, como antes
        var rr = Gerar(Valores());
        Assert.Contains(rr.Contornos, k => k.Layer == "ARM-FURO-OCULTO" && Math.Abs(k.Vertices.Max(p => p.X) - k.Vertices.Min(p => p.X) - 20) < 1e-6);
        Assert.DoesNotContain(rr.Cotas, q => q.Texto.StartsWith("bf"));
    }

    [Fact]
    public void CalculoUsaAMesaColaboranteNaCompressao()
    {
        var cargas = new CargasViga { G = 15, Q = 8 };
        var rT = CalculoViga.Calcular(Valores(DuasAbas), cargas);
        var rR = CalculoViga.Calcular(Valores(), cargas);
        Assert.Equal(135.4, rT.LarguraCapa, 6);
        Assert.Equal(20, rR.LarguraCapa, 6);
        Assert.Equal("T", rT.CapaSecao.Forma);
        var mem = rT.Memoria.SelectMany(m => m.Linhas).ToList();
        Assert.Contains(mem, l => l.Contains("Mesa colaborante da capa (NBR 6118, 14.6.2.2)") && l.Contains("bf = bw + 2·b1"));
        Assert.Contains(mem, l => l.Contains("a mesa colaborante (bf = 135,4 cm"));
        // a mesa larga sobe a linha neutra
        Assert.True(rT.XLn > 0 && rT.XLn < rR.XLn, $"x T = {rT.XLn}, x retangular = {rR.XLn}");
    }

    [Fact]
    public void EstribosDaAlmaSobemNaCapa()
    {
        double capa = 10;
        var com = Gerar(Valores());
        var sem = Gerar(Valores(v => v["SegEstagio"] = "Não"));
        Assert.Equal(Altura(sem.Barras.Single(b => b.Nome == "estribo")) + capa, Altura(com.Barras.Single(b => b.Nome == "estribo")), 6);
        // 4 ramos nas pontas: o estribo da ponta também
        var com4 = Gerar(Valores(v => v[TemplateVigaPreMoldada.ParRamosPonta] = "4"));
        var sem4 = Gerar(Valores(v => { v[TemplateVigaPreMoldada.ParRamosPonta] = "4"; v["SegEstagio"] = "Não"; }));
        var e4 = com4.Barras.Single(b => b.Nome == "estribo_4r");
        Assert.Equal(Altura(sem4.Barras.Single(b => b.Nome == "estribo_4r")) + capa, Altura(e4), 6);
        // aberto: as pernas até o topo da capa menos o cobrimento (a saliência é a capa); sem capa, a saliência acima do topo
        var ab = Gerar(Valores(v => v["EstTipo"] = TemplateVigaPreMoldada.EstAberto));
        var v0 = Valores();
        Assert.Equal(60 + capa - v0.Numero("CobTopo") - v0.Numero("CobFundo"), Altura(ab.Barras.Single(b => b.Nome == "estribo")), 6);
        var abSem = Gerar(Valores(v => { v["EstTipo"] = TemplateVigaPreMoldada.EstAberto; v["SegEstagio"] = "Não"; }));
        Assert.Equal(60 + v0.Numero("EstSaliencia") - v0.Numero("CobFundo"), Altura(abSem.Barras.Single(b => b.Nome == "estribo")), 6);
    }

    [Fact]
    public void EstribosDoDenteESuspensaoSobemNaCapa()
    {
        double capa = 10;
        void Dentes(ValoresTemplate v) { v["H"] = "75"; v["ExtE"] = "DG 45x25"; v["ExtD"] = "DG 45x25"; }
        var com = Gerar(Valores(Dentes));
        var sem = Gerar(Valores(v => { Dentes(v); v["SegEstagio"] = "Não"; }));
        foreach (var nome in new[] { "gerber_E", "gerber_D", "suspensao_E", "suspensao_D" })
        {
            var bs = sem.Barras.FirstOrDefault(b => b.Nome == nome);
            Assert.NotNull(bs);
            Assert.Equal(Altura(bs) + capa, Altura(com.Barras.First(b => b.Nome == nome)), 6);
        }
        // 3D (Revit e janela): o topo dos estribos do dente, da suspensão e da alma sobe a capa
        double Topo(List<BarDef> l, BarRole p) => l.Where(b => b.Role == p).SelectMany(b => b.Points).Max(q => q.C);
        var b3c = VigaRebarLayout.Compute(Valores(Dentes), new ConfiguracaoArmadura(), 0, 0);
        var b3s = VigaRebarLayout.Compute(Valores(v => { Dentes(v); v["SegEstagio"] = "Não"; }), new ConfiguracaoArmadura(), 0, 0);
        foreach (var p in new[] { BarRole.BeamGerber, BarRole.BeamHanger, BarRole.Stirrup })
            Assert.Equal(Topo(b3s, p) + U_.Mm(capa * 10), Topo(b3c, p), 9);
    }

    [Fact]
    public void EstriboCurtoDeCimaDaAberturaSobeNaCapa()
    {
        var v = Valores();
        var a = new AberturaViga { X = 300, Largura = 30, Altura = 20, Z = 20 };
        var com = TemplateVigaPreMoldada.EstriboCurto(v, a, 60, true);
        v["SegEstagio"] = "Não";
        var sem = TemplateVigaPreMoldada.EstriboCurto(v, a, 60, true);
        Assert.Equal(sem.Value.Y1 + 10, com.Value.Y1, 9);
        Assert.Equal(sem.Value.Y0, com.Value.Y0, 9);
    }
}
