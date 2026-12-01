using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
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
        Assert.Contains("bf = bw + b1,esq + b1,dir", c.Memoria());
        Assert.Contains(TemplateVigaPreMoldada.CapaAVao, c.Memoria());
        // distância livre até a vizinha: b1 ≤ 0,5·b2 (os dois lados com o mesmo b2)
        var c2 = Capa(Valores(v => { DuasAbas(v); v["SegEstagioB2E"] = "80"; v["SegEstagioB2D"] = "80"; }));
        Assert.Equal(40, c2.B1E, 9);
        Assert.Equal(100, c2.Bf, 9);
        Assert.Contains("0,5·b2", c2.Memoria());
    }

    [Theory]
    [InlineData(TemplateVigaPreMoldada.CapaAVao, 1.0)]
    [InlineData(TemplateVigaPreMoldada.CapaAUma, 0.75)]
    [InlineData(TemplateVigaPreMoldada.CapaADuas, 0.60)]
    [InlineData(TemplateVigaPreMoldada.CapaABalanco, 2.0)]
    [InlineData("", 1.0)]   // desenho antigo, sem a opção: vão biapoiado
    public void DistanciaAPelaOpcaoDaViga(string opcao, double fator)
    {
        // ajuste do engenheiro (01/12/2026): a = ℓ, 0,75ℓ, 0,60ℓ ou 2ℓ (NBR 6118, 14.6.2.2), ℓ = vão de cálculo (577 cm)
        var c = Capa(Valores(v => { DuasAbas(v); v[TemplateVigaPreMoldada.ParCapaA] = opcao; }));
        Assert.Equal(577, c.Vao, 9);
        Assert.Equal(fator * 577, c.A, 9);
        Assert.Equal(0.1 * fator * 577, c.B1E, 9);
        Assert.Contains(opcao.Length > 0 ? opcao : TemplateVigaPreMoldada.CapaAVao, c.Memoria());
        // o cálculo usa a mesma opção (a sobre o vão de cálculo dele)
        var r = CalculoViga.Calcular(Valores(v => { DuasAbas(v); v[TemplateVigaPreMoldada.ParCapaA] = opcao; }), new CargasViga { G = 15, Q = 8 });
        Assert.Equal(fator * r.Vao, r.CapaSecao.A, 9);
        Assert.Equal(20 + 2 * 0.1 * fator * r.Vao, r.LarguraCapa, 6);
    }

    [Fact]
    public void B2PorLado()
    {
        // esquerda com a vizinha a 80 cm (b1 = 40), direita sem limite (b1 = 0,10·a = 57,7): T assimétrico
        var c = Capa(Valores(v => { DuasAbas(v); v["SegEstagioB2E"] = "80"; v["SegEstagioB2D"] = "0"; }));
        Assert.Equal(40, c.B1E, 9);
        Assert.Equal(57.7, c.B1D, 9);
        Assert.Equal(20 + 40 + 57.7, c.Bf, 9);
        Assert.Equal(-40, c.XIni, 9);
        Assert.Equal(77.7, c.XFim, 9);
        string m = c.Memoria();
        Assert.Contains("esquerda: b1 ≤ 0,10·a", m);
        Assert.Contains("0,5·b2 = 0,5·80 = 40", m);
        Assert.Contains("direita: b1 ≤ 0,10·a = 57,7 cm (b2 = 0: sem o limite 0,5·b2)", m);
        // a folha cota cada balanço e o bf
        var r = Gerar(Valores(v => { DuasAbas(v); v["SegEstagioB2E"] = "80"; v["SegEstagioB2D"] = "0"; }));
        Assert.Contains(r.Cotas, q => q.Texto == "bf = " + KitDesenho.Num(117.7, "0.#"));
    }

    [Fact]
    public void B2AntigoVaiParaOsDoisLados()
    {
        // desenho/projeto antigo (D63, itens 11 e 12) com o parâmetro único SegEstagioB2: o valor vale para os dois lados e o nome antigo
        // não volta a ser gravado (o bloco do CAD, a janela e o Revit leem tudo pelo indexador dos valores)
        var v = Valores(DuasAbas);
        v["SegEstagioB2"] = "80";
        Assert.Equal("80", v["SegEstagioB2E"]);
        Assert.Equal("80", v["SegEstagioB2D"]);
        Assert.Equal("80", v["SegEstagioB2"]);
        Assert.DoesNotContain("SegEstagioB2", v.Todos.Keys);
        var c = Capa(v);
        Assert.Equal(40, c.B1E, 9);
        Assert.Equal(40, c.B1D, 9);
        Assert.Contains(new TemplateVigaPreMoldada().Parametros, p => p.Nome == "SegEstagioB2E");
        Assert.DoesNotContain(new TemplateVigaPreMoldada().Parametros, p => p.Nome == "SegEstagioB2");
    }

    // ------------------------------------------------------------------ seções poligonais (ajuste de 01/12/2026, item 4)
    private static ValoresTemplate Poligonal(string forma, string pars = "")
    {
        var v = Valores();
        v["SecaoForma"] = forma; v["SecaoParametros"] = pars; v["L"] = "1000";
        return v;
    }

    private static CapaViga CapaPol(ValoresTemplate v)
    {
        var avisos = new List<string>();
        var s = TemplateVigaPreMoldada.SecaoPoligonalEm(v);
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        return TemplateVigaPreMoldada.CapaPoligono(v, s, v.Numero("L"), e, d);
    }

    [Fact]
    public void SecaoIComCapaFormaT()
    {
        // I padrão (bw = 12, bs = 40): a mesa superior sai dos dois lados da alma → T; b1 medido da FACE DA ALMA (NBR 6118, 14.6.2.2;
        // ajuste do engenheiro de 01/12/2026): bf = bw + b1,esq + b1,dir
        var c = CapaPol(Poligonal(TemplateVigaPreMoldada.SecaoI));
        Assert.True(c.Poligonal);
        Assert.Equal("T", c.Forma);
        Assert.Equal(12, c.Bw, 9);
        Assert.Equal(14, c.XBase, 9);
        Assert.Equal(14, c.MesaE, 9);
        Assert.Equal(14, c.MesaD, 9);
        Assert.Equal(977, c.A, 9);
        Assert.Equal(97.7, c.B1E, 9);
        Assert.Equal(12 + 2 * 97.7, c.Bf, 9);
        Assert.Equal(14 - 97.7, c.XIni, 9);
        Assert.Equal(14 + 12 + 97.7, c.XFim, 9);
        Assert.Contains("face da alma, bw = 12 cm", c.Memoria());
        Assert.Contains("bf = bw + b1,esq + b1,dir = 12 + 97,7 + 97,7", c.Memoria());
        // b1 da norma menor que o balanço da mesa (b2 = 20 → b1 = 10 < 14): a capa não fica menor que a mesa — vale a mesa, bf = 40
        var vm = Poligonal(TemplateVigaPreMoldada.SecaoI); vm["SegEstagioB2E"] = "20"; vm["SegEstagioB2D"] = "20";
        var cm = CapaPol(vm);
        Assert.Equal(10, cm.B1NormaE, 9);
        Assert.Equal(14, cm.B1E, 9);
        Assert.Equal(40, cm.Bf, 9);
        Assert.Equal(0, cm.XIni, 9);
        Assert.Equal(40, cm.XFim, 9);
        Assert.Contains("menor que o balanço da mesa superior (14 cm): vale a mesa, b1 = 14 cm", cm.Memoria());
        // terça T: idem, a alma (a meia altura) mais estreita que a mesa (bf = 21)
        var ct = CapaPol(Poligonal(TemplateVigaPreMoldada.SecaoTerca));
        Assert.Equal("T", ct.Forma);
        Assert.True(ct.Bw < 21 - 1e-6);
        Assert.Equal(21, ct.Bw + ct.MesaE + ct.MesaD, 6);
        Assert.Equal(ct.Bw + ct.B1E + ct.B1D, ct.Bf, 9);
    }

    [Fact]
    public void CalhaUNaoLevaCapa()
    {
        // ajuste do engenheiro de 01/12/2026: a calha U não leva capa do 2º estágio — marcado, é ignorado com aviso
        var v = Poligonal(TemplateVigaPreMoldada.SecaoU);
        Assert.Equal(0, TemplateVigaPreMoldada.Capa(v), 9);
        Assert.True(TemplateVigaPreMoldada.CapaIgnoradaNaCalha(v));
        Assert.False(CapaPol(v).Existe);
        var r = CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 }, secao: TemplateVigaPreMoldada.SecaoDaViga(v));
        Assert.Equal(0, r.Capa, 9);
        Assert.Equal(0, r.LarguraCapa, 9);
        Assert.Contains(TemplateVigaPreMoldada.AvisoCalhaSemCapa, r.Avisos);
        var rt = Gerar(v);
        Assert.Contains(TemplateVigaPreMoldada.AvisoCalhaSemCapa, rt.Avisos);
        // sem o 2º estágio, nada de aviso; a calha digitada pelos vértices também é reconhecida
        var s = Poligonal(TemplateVigaPreMoldada.SecaoU); s["SegEstagio"] = "Não";
        Assert.False(TemplateVigaPreMoldada.CapaIgnoradaNaCalha(s));
        var u = TemplateVigaPreMoldada.SecaoPoligonalEm(v);
        var vp = Poligonal(TemplateVigaPreMoldada.SecaoPoligono);
        vp["SecaoVertices"] = TemplateVigaPreMoldada.GravarVertices(u.Contorno.Contorno.Select(q => (q.Y, q.Z)));
        Assert.Equal(0, TemplateVigaPreMoldada.Capa(vp), 9);
        Assert.True(TemplateVigaPreMoldada.CapaIgnoradaNaCalha(vp));
    }

    [Fact]
    public void SecaoIComCapaNoCalculoENaFolha()
    {
        var v = Poligonal(TemplateVigaPreMoldada.SecaoI);
        var r = CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 }, secao: TemplateVigaPreMoldada.SecaoDaViga(v));
        Assert.True(r.CapaSecao.Poligonal);
        Assert.Equal("T", r.CapaSecao.Forma);
        Assert.Equal(12 + 2 * 0.1 * r.Vao, r.LarguraCapa, 6);
        Assert.Contains(r.Memoria.SelectMany(m => m.Linhas), l => l.Contains("Mesa colaborante da capa") && l.Contains("bw = 12 cm"));
        // folha: a capa em T tracejada nas seções (forma e armadura) e a cota de bf
        var gc = Gerar(Poligonal(TemplateVigaPreMoldada.SecaoI));
        Assert.Contains(gc.Cotas, q => q.Texto == "bf = " + KitDesenho.Num(12 + 2 * 97.7, "0.#"));
        Assert.True(gc.Contornos.Count(k => k.Layer == "ARM-FURO-OCULTO" && k.Vertices.Count == 6) >= 2, "capa em T nas seções do polígono");
    }

    [Fact]
    public void PecasDasSecoesPoligonaisSobemNaCapa()
    {
        // item 12 nas poligonais: as peças que chegam ao topo sobem a altura da capa (I, terça); as longitudinais ficam
        foreach (var forma in new[] { TemplateVigaPreMoldada.SecaoI, TemplateVigaPreMoldada.SecaoTerca })
        {
            var com = Poligonal(forma);
            var sem = Poligonal(forma); sem["SegEstagio"] = "Não";
            var s = TemplateVigaPreMoldada.SecaoPoligonalEm(com);
            var aC = PadroesArmaduraSecao.Montar(s, OpcoesPadraoSecao.DoTemplate(com));
            var aS = PadroesArmaduraSecao.Montar(s, OpcoesPadraoSecao.DoTemplate(sem));
            double topoC = aC.Pecas.SelectMany(p => p.Eixo).Max(q => q.Z), topoS = aS.Pecas.SelectMany(p => p.Eixo).Max(q => q.Z);
            Assert.Equal(topoS + 10, topoC, 6);
            Assert.True(aC.Pecas.Sum(p => p.Comprimento) > aS.Pecas.Sum(p => p.Comprimento), forma);
            Assert.Equal(aS.Barras.Select(b => (b.Y, b.Z)).Where(q => q.Z < s.H - 15), aC.Barras.Select(b => (b.Y, b.Z)).Where(q => q.Z < s.H - 15));
        }
        // calha U: não leva capa (01/12/2026) — com o 2º estágio marcado, nenhuma peça sobe
        var vu = Poligonal(TemplateVigaPreMoldada.SecaoU);
        var su = TemplateVigaPreMoldada.SecaoPoligonalEm(vu);
        var au = PadroesArmaduraSecao.Montar(su, OpcoesPadraoSecao.DoTemplate(vu));
        vu["SegEstagio"] = "Não";
        var au0 = PadroesArmaduraSecao.Montar(su, OpcoesPadraoSecao.DoTemplate(vu));
        Assert.Equal(au0.Pecas.SelectMany(p => p.Eixo).Max(q => q.Z), au.Pecas.SelectMany(p => p.Eixo).Max(q => q.Z), 6);
        Assert.Equal(au0.Pecas.Sum(p => p.Comprimento), au.Pecas.Sum(p => p.Comprimento), 6);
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
        Assert.Contains(mem, l => l.Contains("Mesa colaborante da capa (NBR 6118, 14.6.2.2)") && l.Contains("bf = bw + b1,esq + b1,dir"));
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
