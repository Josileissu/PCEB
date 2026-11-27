using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>D57, passo 2: concreto armado pela integração do polígono em faixas b(z), conferido contra a retangular e a T clássica.</summary>
[Collection("Pilar")]
public class VigaConcretoArmadoPoligonoTests
{
    private static readonly Flexao Mat = new Flexao(40, 40 / 1.4 / 10, 500 / 1.15 / 10);

    private static void Perto(double esperado, double atual, double tol = 1e-6) =>
        Assert.True(Math.Abs(esperado - atual) <= tol * Math.Max(1, Math.Abs(esperado)), $"esperado {esperado}, obtido {atual}");

    [Theory]
    [InlineData(10206)]
    [InlineData(25000)]
    [InlineData(60000)]   // armadura dupla
    public void RetanguloIntegradoIgualAFormulaFechada(double md)
    {
        var integ = ConcretoArmadoSecao.PorIntegracao(SecaoViga.Retangulo(20, 60));
        var f = Mat.Armadura(md, 20, 56.07, 4);
        var p = integ.Armadura(Mat, md, 56.07, 4);
        Perto(f.As, p.As, 1e-7); Perto(f.AsCompr, p.AsCompr, 1e-7); Perto(f.X, p.X, 1e-7);
        // o caso particular usa a fórmula fechada sem diferença nenhuma
        var ret = new ConcretoArmadoSecao(SecaoViga.Retangulo(20, 60)).Armadura(Mat, md, 56.07, 4);
        Assert.Equal(f.As, ret.As); Assert.Equal(f.X, ret.X);
    }

    [Fact]
    public void MomentoResistenteDevolveOMd()
    {
        var t = new ConcretoArmadoSecao(SecaoViga.T(20, 60, 80, 12));
        var a = t.Armadura(Mat, 30000, 55, 4);
        Perto(30000, t.MRd(Mat, a.As, 55), 1e-6);
        var r = ConcretoArmadoSecao.PorIntegracao(SecaoViga.Retangulo(20, 60));
        double xr = Math.Min(4 * Mat.Fyd / (Mat.AlfaC * Mat.Fcd * 20 * Mat.Lambda), Mat.XdLim * 55);
        Perto(4 * Mat.Fyd * (55 - Mat.Lambda * xr / 2), r.MRd(Mat, 4, 55), 1e-7);
    }

    [Fact]
    public void TComLinhaNeutraNaMesaIgualARetanguloDaMesa()
    {
        // λx ≤ hf: a T trabalha como retângulo bf × h (teoria clássica)
        var t = new ConcretoArmadoSecao(SecaoViga.T(20, 60, 80, 15));
        var p = t.Armadura(Mat, 20000, 55, 4);
        var r = Mat.Armadura(20000, 80, 55, 4);
        Assert.True(Mat.Lambda * p.X <= 15);
        Perto(r.As, p.As, 1e-7); Perto(r.X, p.X, 1e-7);
    }

    [Fact]
    public void TComLinhaNeutraNaAlmaIgualAContaClassica()
    {
        // bf = 50, hf = 8, bw = 15, d = 72, Md = 75000 kN·cm: mesa saliente Rf = αc·fcd·(bf − bw)·hf, Mf = Rf·(d − hf/2); o resto na alma bw
        double bf = 50, hf = 8, bw = 15, d = 72, md = 75000;
        var t = new ConcretoArmadoSecao(SecaoViga.T(bw, 80, bf, hf));
        var p = t.Armadura(Mat, md, d, 4);
        double rf = Mat.AlfaC * Mat.Fcd * (bf - bw) * hf, mf = rf * (d - hf / 2);
        var alma = Mat.Armadura(md - mf, bw, d, 4);
        Assert.True(Mat.Lambda * alma.X > hf);
        Perto(rf / Mat.Fyd + alma.As, p.As, 1e-6);
        Perto(alma.X, p.X, 1e-6);
    }

    [Fact]
    public void TInvertidoNoPositivoEhAAlma()
    {
        // aba no fundo: o bloco comprimido fica na alma (b = bw) — a mesma armadura da alma retangular
        var ti = SecaoViga.Digitada(DEB.Core.Geometria.Secao.SecaoTransversal.T(20, 60, 15, 15, 15, invertida: true).Contorno().Contorno);
        Assert.Equal(FamiliaSecaoViga.TInvertido, ti.Familia);
        var p = new ConcretoArmadoSecao(ti).Armadura(Mat, 20000, 55, 4);
        var r = Mat.Armadura(20000, 20, 55, 4);
        Perto(r.As, p.As, 1e-7);
        Perto(20, new ConcretoArmadoSecao(ti).BwEntre(p.X, 55), 1e-9);
    }

    [Fact]
    public void LarguraQueDiminuiParaABordaComprimidaUsaNoventaPorCento()
    {
        // trapézio mais estreito no topo (17.2.2 e): 0,9·αc·fcd
        var tr = SecaoViga.Digitada(new[] { (0.0, 0.0), (40.0, 0.0), (30.0, 60.0), (10.0, 60.0) });
        var ca = new ConcretoArmadoSecao(tr);
        Assert.Equal(0.9, ca.FatorBloco(10, true));
        Assert.Equal(1.0, ca.FatorBloco(10, false));   // no fundo (negativo) a largura cresce para a borda
        var t = new ConcretoArmadoSecao(SecaoViga.T(20, 60, 60, 12));
        Assert.Equal(1.0, t.FatorBloco(20, true));
    }

    [Fact]
    public void BwDaIEADaAlma()
    {
        var i = new ConcretoArmadoSecao(SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8));
        Perto(12, i.BwEntre(10, 130), 1e-9);
        // terça: alma afinando até o pé — bw = a menor entre a linha neutra e a armadura (perto do pé)
        var tc = new ConcretoArmadoSecao(SecaoViga.TercaT(21, 30, 6, 3.5, 7, 5));
        Assert.InRange(tc.BwEntre(3, 27), 5, 5.3);
    }

    [Fact]
    public void EstadioIIDoRetanguloIntegrado()
    {
        var integ = ConcretoArmadoSecao.PorIntegracao(SecaoViga.Retangulo(20, 60));
        var f = new ConcretoArmadoSecao(SecaoViga.Retangulo(20, 60)).EstadioII(8, 6, 55);
        var p = integ.EstadioII(8, 6, 55);
        Perto(f.X, p.X, 1e-7);
        Perto(f.I, p.I, 1e-5);
    }

    [Fact]
    public void TorcaoDaSecaoConvexaPeloContorno()
    {
        // retângulo integrado: he = A/u, Ae = (b − he)(h − he), ue = 2(b + h − 2he) — o mesmo da TorcaoViga
        var integ = ConcretoArmadoSecao.PorIntegracao(SecaoViga.Retangulo(30, 60));
        var st = integ.Torcao(4);
        var rf = TorcaoViga.Secao(30, 60, 4);
        Perto(rf.He, st.He, 1e-9); Perto(rf.Ae, st.Ae, 1e-9); Perto(rf.Ue, st.Ue, 1e-9);
        // trapézio (convexo): he = A/u
        var tr = new ConcretoArmadoSecao(SecaoViga.Digitada(new[] { (0.0, 0.0), (40.0, 0.0), (35.0, 60.0), (5.0, 60.0) }));
        var s2 = tr.Torcao(4);
        Assert.NotNull(s2);
        Perto(tr.Ac / tr.Secao.Perimetro, s2.He, 1e-9);
        Assert.True(s2.Ae > 0 && s2.Ae < tr.Ac);
        // T não é convexa: vale a composição de retângulos (17.5.1.4.2), com as parcelas somando 1
        var t = new ConcretoArmadoSecao(SecaoViga.T(20, 60, 60, 15));
        Assert.Null(t.Torcao(4));
        var ret = t.RetangulosTorcao();
        Assert.Equal(2, ret.Count);
        Perto(1, ret.Sum(q => q.Parcela), 1e-12);
    }

    private static ValoresTemplate Viga(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40";
        ajustar?.Invoke(v);
        return v;
    }

    [Fact]
    public void CalculoComSecaoRetangularIgualAoDeAntes()
    {
        var c = new CargasViga { G = 10, Q = 5, ApoioE = 15, ApoioD = 15 };
        var antes = CalculoViga.Calcular(Viga(), c);
        var agora = CalculoViga.Calcular(Viga(), c, secao: SecaoViga.Retangulo(20, 60));
        Assert.Equal(antes.Verificacoes.Select(x => x.Codigo + x.Valor + x.Limite + x.Situacao), agora.Verificacoes.Select(x => x.Codigo + x.Valor + x.Limite + x.Situacao));
        Assert.Equal(antes.Inferior.Texto, agora.Inferior.Texto);
        Assert.Equal(antes.MRd, agora.MRd);
        Assert.Equal(antes.VRd2, agora.VRd2);
        Assert.Equal(antes.FlechaTotal, agora.FlechaTotal);
        Assert.Equal(antes.Wk, agora.Wk);
        // com a capa (2º estágio), também
        var vc = Viga(v => { v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "8"; });
        var a2 = CalculoViga.Calcular(vc, c);
        var b2 = CalculoViga.Calcular(vc, c, secao: SecaoViga.Retangulo(20, 60));
        Assert.Equal(a2.AsNec, b2.AsNec); Assert.Equal(a2.MRd, b2.MRd); Assert.Equal(a2.GCapa, b2.GCapa);
    }

    [Fact]
    public void TNoTopoAproveitaAMesaComPoucaDiferenca()
    {
        var c = new CargasViga { G = 25, Q = 12, ApoioE = 15, ApoioD = 15 };
        var v = Viga(x => { x["H"] = "60"; });
        var alma = CalculoViga.Calcular(v, c);
        var t = CalculoViga.Calcular(v, c, secao: SecaoViga.T(20, 60, 60, 12));
        Assert.True(t.SecaoPoligonal);
        Assert.True(t.AsNec <= alma.AsNec + 1e-9);
        Assert.True(alma.AsNec - t.AsNec < 0.10 * alma.AsNec, $"alma {alma.AsNec}, T {t.AsNec}");
        Assert.Equal(20, t.Bw, 6);
        Assert.Contains(t.Memoria, m => m.Linhas.Any(l => l.Contains("polígono")));
    }

    [Fact]
    public void JanelaCalculaIUeTerca()
    {
        foreach (var forma in new[] { "I", "U", "terca" })
        {
            var d = new DadosVigaJanela { Forma = forma };
            d.Valores["L"] = forma == "terca" ? "1000" : "1200"; d.Valores["ExtE"] = "Reta"; d.Valores["ExtD"] = "Reta";
            d.Entrada.VigaCP = 2; d.Entrada.VigaSC = 2;
            var c = CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura());
            Assert.NotNull(c.Secao);
            Assert.True(c.Calculo.SecaoPoligonal);
            Assert.True(c.Calculo.Bw > 0 && c.Calculo.Bw < 20);
            Assert.True(c.Calculo.Verificacoes.Count > 0);
        }
    }
}
