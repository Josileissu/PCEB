using System;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Geometria.Secao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>D57, passo 3: padrões de armadura por família de seção, gerados do contorno deslocado.</summary>
[Collection("Pilar")]
public class VigaPadroesSecaoTests
{
    private static readonly OpcoesPadraoSecao Op = new OpcoesPadraoSecao { CobFundo = 2.5, CobTopo = 2.5, CobLateral = 2.5, PhiEstribo = 6.3, NInferior = 3, PhiInferior = 12.5, NSuperior = 2, PhiSuperior = 10 };

    private static void Perto(double esperado, double atual, double tol = 1e-6) =>
        Assert.True(Math.Abs(esperado - atual) <= tol, $"esperado {esperado}, obtido {atual}");

    [Fact]
    public void RetangularEstriboFechadoECantos()
    {
        var a = PadroesArmaduraSecao.Montar(SecaoViga.Retangulo(20, 60), Op);
        Assert.True(a.TemPadrao);
        var e = Assert.Single(a.Pecas);
        Assert.True(e.Fechada && e.Ganchos);
        Perto(2.5 + 0.315, e.Eixo.Min(q => q.Y)); Perto(20 - 2.815, e.Eixo.Max(q => q.Y)); Perto(60 - 2.815, e.Eixo.Max(q => q.Z));
        var inf = a.Barras.Where(b => b.Funcao == "Inferior").ToList();
        Assert.Equal(3, inf.Count);
        Perto(2.5 + 0.63 + 0.625, inf.Min(b => b.Y)); Perto(2.5 + 0.63 + 0.625, inf[0].Z);
        Assert.Equal(2, a.Barras.Count(b => b.Funcao == "Superior"));
        Assert.True(e.Comprimento > 2 * (14.37 + 54.37));
    }

    [Fact]
    public void TEstriboNaAlmaENaMesa()
    {
        var s = SecaoViga.T(20, 60, 60, 15);   // alma de y = 20 a 40
        var a = PadroesArmaduraSecao.Montar(s, Op);
        Assert.Equal(2, a.Pecas.Count);
        var alma = a.Pecas.Single(p => p.Id == "estribo");
        Perto(20 + 2.815, alma.Eixo.Min(q => q.Y)); Perto(40 - 2.815, alma.Eixo.Max(q => q.Y));
        Perto(2.815, alma.Eixo.Min(q => q.Z)); Perto(60 - 2.815, alma.Eixo.Max(q => q.Z));   // altura toda (D31)
        var mesa = a.Pecas.Single(p => p.Id == "estribo_mesa");
        Perto(2.815, mesa.Eixo.Min(q => q.Y)); Perto(60 - 2.815, mesa.Eixo.Max(q => q.Y));
        Perto(45 + 2.815, mesa.Eixo.Min(q => q.Z));
        Assert.True(a.Barras.Count(b => b.Funcao == "Mesa") >= 2);
    }

    [Fact]
    public void LEstriboNaAlmaENaAba()
    {
        var s = SecaoViga.Digitada(SecaoTransversal.L(20, 60, 15, 20).Contorno().Contorno);
        var a = PadroesArmaduraSecao.Montar(s, Op);
        Assert.Equal(new[] { "estribo", "estribo_mesa" }, a.Pecas.Select(p => p.Id).ToArray());
        Assert.Contains("aba", a.Padrao);
        var aba = a.Pecas[1];
        Perto(40 - 2.815, aba.Eixo.Max(q => q.Y)); Perto(15 - 2.815, aba.Eixo.Max(q => q.Z));
    }

    [Fact]
    public void IParDeCEspelhadosGramposEPele()
    {
        var s = SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8);
        var o = new OpcoesPadraoSecao { PhiEstribo = 8, NSuperior = 5, NInferior = 6, PhiInferior = 12.5, TraspasseC = 5 };
        var a = PadroesArmaduraSecao.Montar(s, o);
        Assert.True(a.TemPadrao);
        var cs = a.Pecas.Where(p => p.Id == "C").ToList();
        Assert.Equal(2, cs.Count);
        Assert.All(cs, p => Assert.False(p.Fechada));
        double yc = 20;
        // a C da esquerda começa e termina 5 cm além do eixo; a da direita é o espelho
        Perto(yc + 5, cs[0].Eixo.First().Y); Perto(yc + 5, cs[0].Eixo.Last().Y);
        Assert.True(cs[0].Eixo.Min(q => q.Y) < yc - 10);
        Perto(cs[0].Eixo.Min(q => q.Y), 2 * yc - cs[1].Eixo.Max(q => q.Y), 1e-9);
        Perto(cs[0].Comprimento, cs[1].Comprimento, 1e-9);
        // meio contorno: passa pelas mísulas (vértices inclinados) e pela alma
        Assert.Contains(cs[0].Eixo, q => Math.Abs(q.Y - (yc - 6 + 2.5 + 0.4)) < 1e-6);
        // grampos: nas barras do meio das mesas
        Assert.Equal(3, a.Pecas.Count(p => p.Id == "grampo_mesa_sup"));
        Assert.Equal(4, a.Pecas.Count(p => p.Id == "grampo_mesa_inf"));
        Assert.All(a.Pecas.Where(p => p.Id.StartsWith("grampo")), p => Assert.True(p.Ganchos && p.Eixo.Count == 2));
        // pele na alma (h > 60): espaçamento ≤ 20 cm
        int pele = a.Barras.Count(b => b.Funcao == "Pele");
        Assert.True(pele >= 2 * 4, $"pele = {pele}");
        Assert.Equal(5, a.Barras.Count(b => b.Funcao == "Superior"));
        Assert.Equal(6, a.Barras.Count(b => b.Funcao == "Inferior"));
    }

    [Fact]
    public void CalhaUParedesFundoEEstriboDeContorno()
    {
        var s = SecaoViga.U(40, 57, 40, 10, 5, 8);
        var a = PadroesArmaduraSecao.Montar(s, new OpcoesPadraoSecao { CobFundo = 1.5, CobTopo = 1.5, CobLateral = 1.5, PhiEstribo = 5 });
        Assert.Equal(new[] { "estribo_U", "parede_esq", "parede_dir", "fundo" }, a.Pecas.Select(p => p.Id).ToArray());
        var u = a.Pecas[0];
        Assert.False(u.Fechada);
        Perto(1.75, u.Eixo.Min(q => q.Y)); Perto(40 - 1.75, u.Eixo.Max(q => q.Y)); Perto(1.75, u.Eixo.Min(q => q.Z));
        Perto(57 - 1.75, u.Eixo.First().Z); Perto(40 - 1.75, u.Eixo.Last().Z);   // paredes de alturas diferentes
        var pe = a.Pecas[1];
        Assert.Equal(4, pe.Eixo.Count);
        Assert.True(pe.Eixo[0].Y < pe.Eixo[1].Y);   // o gancho do topo vai para fora (esquerda)
        Assert.Equal(2, a.Barras.Count(b => b.Funcao == "Parede"));
    }

    [Fact]
    public void TercaPernaUnicaNoVaoEEstriboNasPontas()
    {
        var p = SecaoViga.ParametrosGerador("terca").ToDictionary(q => q.Nome, q => q.Padrao);
        var o = new OpcoesPadraoSecao { CobFundo = 2.5, CobTopo = 2.5, CobLateral = 2.5, PhiEstribo = 4.2, PhiInferior = 12.7, PhiMesa = 5 };
        var vao = PadroesArmaduraSecao.Montar(SecaoViga.TercaTEm(p, 500, 1000), o);
        var perna = Assert.Single(vao.Pecas);
        Assert.Equal("perna", perna.Id);
        Assert.True(perna.Ganchos && !perna.Fechada && perna.Eixo.Count == 2);
        Perto(10.5, perna.Eixo[0].Y);   // no eixo da alma
        Assert.Equal(2, vao.Barras.Count(b => b.Funcao == "Mesa"));
        var ponta = PadroesArmaduraSecao.Montar(SecaoViga.TercaTEm(p, 5, 1000), o);
        var est = Assert.Single(ponta.Pecas);
        Assert.Equal("estribo_ponta", est.Id);
        Assert.True(est.Fechada);
        Assert.InRange(est.Eixo.Count, 4, 6);   // trapézio (com as pontas da mesa, se ficarem na envoltória)
    }

    [Fact]
    public void PoligonalSemPadraoVaiParaARetangularEquivalenteComAviso()
    {
        var s = SecaoViga.Digitada(new[] { (0.0, 0.0), (30.0, 0.0), (30.0, 20.0), (20.0, 50.0), (0.0, 60.0) });
        Assert.Equal(FamiliaSecaoViga.Poligonal, s.Familia);
        var a = PadroesArmaduraSecao.Montar(s, Op);
        Assert.False(a.TemPadrao);
        Assert.Contains(a.Avisos, x => x.Contains("retangular equivalente"));
        Assert.Single(a.Pecas);
    }

    [Fact]
    public void CordoalhasNaGradeDentroDoContornoDeslocado()
    {
        var s = SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8);
        var o = new OpcoesPadraoSecao { PhiEstribo = 8, NCordoalhas = 14, PhiCordoalha = 12.7 };
        var a = PadroesArmaduraSecao.Montar(s, o);
        Assert.Equal(14, a.Cordoalhas.Count);
        var dentro = DeslocamentoPoligono.ParaDentro(s.Contorno.Contorno, 2.5 + 0.8 + 0.635);
        Assert.All(a.Cordoalhas, q => Assert.True(DeslocamentoPoligono.Dentro(dentro, q.Y, q.Z), $"({q.Y}; {q.Z})"));
        Assert.All(a.Cordoalhas, q => Assert.True(Math.Abs(q.Z / 5 - Math.Round(q.Z / 5)) < 1e-9));   // fiadas de 5 cm
        Assert.Equal(0, a.Cordoalhas.Sum(q => q.Y - 20), 6);                                       // simétricas no eixo
        // muitas cordoalhas: as que não cabem abaixo da meia altura viram aviso
        var b = PadroesArmaduraSecao.Montar(s, new OpcoesPadraoSecao { PhiEstribo = 8, NCordoalhas = 80 });
        Assert.Contains(b.Avisos, x => x.Contains("não cabem"));
    }

    /// <summary>Desenhos para conferir a olho (só com ARM_SECAO_SVG = pasta): uma página HTML com as seções e os padrões.</summary>
    [Fact]
    public void DesenhosParaConferir()
    {
        string pasta = Environment.GetEnvironmentVariable("ARM_SECAO_SVG");
        var p = SecaoViga.ParametrosGerador("terca").ToDictionary(q => q.Nome, q => q.Padrao);
        var casos = new (string, SecaoViga, OpcoesPadraoSecao)[]
        {
            ("retangular", SecaoViga.Retangulo(20, 60), Op),
            ("T", SecaoViga.T(20, 60, 60, 15), Op),
            ("L", SecaoViga.Digitada(SecaoTransversal.L(20, 60, 15, 20).Contorno().Contorno), Op),
            ("I", SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8), new OpcoesPadraoSecao { PhiEstribo = 8, NSuperior = 5, NInferior = 6, NCordoalhas = 12 }),
            ("calha U", SecaoViga.U(40, 57, 40, 10, 5, 8), new OpcoesPadraoSecao { CobFundo = 1.5, CobTopo = 1.5, CobLateral = 1.5, PhiEstribo = 5, NCordoalhas = 4 }),
            ("terça vão", SecaoViga.TercaTEm(p, 500, 1000), new OpcoesPadraoSecao { PhiEstribo = 4.2, PhiInferior = 12.7, PhiMesa = 5 }),
            ("terça ponta", SecaoViga.TercaTEm(p, 5, 1000), new OpcoesPadraoSecao { PhiEstribo = 5, PhiInferior = 12.7, NSuperior = 2, PhiSuperior = 5 }),
        };
        var html = new StringBuilder("<!doctype html><meta charset=utf-8><style>:root{--f-cc:#ddd;--f-ar:#e44;--f-cd:#39f;--f-ci:#39f;--f-ct:#7c7;--f-tx:#eee;--f-tx2:#aaa;--f-oc:#888}" +
            "body{background:#1c1c1c;color:#ddd;font:13px Arial}.c{display:inline-block;width:330px;vertical-align:top;margin:8px}.fx line,.fx polyline,.fx polygon,.fx circle{vector-effect:non-scaling-stroke;fill:none}" +
            ".fx text{fill:var(--f-tx)}.fx .tc{fill:var(--f-ct)}.fx .cc{stroke:var(--f-cc);stroke-width:1.3}.fx .oc{stroke:var(--f-oc);stroke-dasharray:6 4}.fx .ct{stroke:var(--f-ct);stroke-width:.8}" +
            ".fx .ae2{stroke:var(--f-ar);stroke-width:1.3}.fx .arS{stroke:var(--f-ar);fill:var(--f-ar)}.fx .cdS{stroke:var(--f-cd);fill:var(--f-cd)}svg{width:320px;height:360px}</style>");
        foreach (var (nome, s, o) in casos)
        {
            var a = PadroesArmaduraSecao.Montar(s, o);
            var (svg, leg) = SecoesJanelaViga.SvgPadrao(s, a);
            Assert.StartsWith("<svg", svg);
            Assert.Contains(leg, l => l.StartsWith("Padrão:"));
            html.Append($"<div class=c><b>{nome}</b>{svg}<ul>{string.Concat(leg.Select(l => "<li>" + System.Net.WebUtility.HtmlEncode(l)))}</ul></div>");
        }
        if (!string.IsNullOrEmpty(pasta)) { Directory.CreateDirectory(pasta); File.WriteAllText(Path.Combine(pasta, "padroes.html"), html.ToString(), new UTF8Encoding(false)); }
    }
}
