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
    public void IParDeEstribosEspelhadosLongitudinaisDasMesasEPele()
    {
        var s = SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8);
        var o = new OpcoesPadraoSecao { PhiEstribo = 8, NSuperior = 5, NInferior = 6, PhiInferior = 12.5 };
        var a = PadroesArmaduraSecao.Montar(s, o);
        Assert.True(a.TemPadrao);
        var ps = a.Pecas.Where(p => p.Id == "estribo_I").ToList();
        Assert.Equal(2, ps.Count);
        Assert.All(ps, p => Assert.False(p.Fechada));
        Assert.All(ps, p => Assert.Equal(8, p.Eixo.Count));
        double yc = 20, cl = 2.5 + 0.4;
        // 1ª peça: ramo reto na face direita da alma (de cima a baixo), mesas até a borda esquerda
        var d = ps[0].Eixo;
        Perto(yc + 6 - cl, d[3].Y); Perto(yc + 6 - cl, d[4].Y);
        Perto(140 - cl, d[3].Z); Perto(cl, d[4].Z);
        Perto(cl, d[2].Y); Perto(cl, d[5].Y);                       // horizontais até a ponta oposta das mesas
        Perto(yc + 6 - cl, d[0].Y); Perto(yc + 6 - cl, d[7].Y);     // os chanfros terminam no ramo reto
        Assert.True(d[0].Z < d[1].Z && d[7].Z > d[6].Z);            // chanfro sobe para fora em cima e desce para fora embaixo
        // a outra é o espelho (ramo na face esquerda) e as duas se cruzam nas mesas
        Perto(2 * yc - d[3].Y, ps[1].Eixo[3].Y);
        Perto(ps[0].Comprimento, ps[1].Comprimento, 1e-9);
        // comprimento: a soma dos trechos do eixo + as dobras (da ordem da soma 23 + 26 + 21 + 140 + 21 + 21 + 23 do desenho)
        Assert.InRange(ps[0].Comprimento, DEB.Core.Geometria.Secao.DeslocamentoPoligono.Comprimento(d, false) - 5, DEB.Core.Geometria.Secao.DeslocamentoPoligono.Comprimento(d, false) + 6);
        // sem grampos (correção do engenheiro, 27/11/2026): as N4/N5 do desenho são longitudinais das mesas. Mesa superior: N6/N7 em cima
        // e, embaixo, 4 barras (as pontas e uma junto a cada face da alma, no canto entre o ramo reto e o chanfro do outro estribo);
        // mesa inferior: as mesmas 4 em cima (junto às cordoalhas) e as do fundo
        Assert.Equal(new[] { "estribo_I" }, a.Pecas.Select(p => p.Id).Distinct().ToArray());
        var mesa = a.Barras.Where(b => b.Funcao == "Mesa").ToList();
        var cima = mesa.Where(b => b.Z > 70).ToList(); var baixo = mesa.Where(b => b.Z < 70).ToList();
        Assert.Equal(4, cima.Count); Assert.Equal(4, baixo.Count);
        double rb = 0.4 + 0.4;   // estribo/2 + φ/2 da mesa (8 mm)
        foreach (var grupo in new[] { cima, baixo })
        {
            var naAlma = grupo.Where(b => Math.Abs(b.Y - yc) < 6).OrderBy(b => b.Y).ToList();
            Assert.Equal(2, naAlma.Count);
            Perto(ps[1].Eixo[3].Y + rb, naAlma[0].Y); Perto(ps[0].Eixo[3].Y - rb, naAlma[1].Y);   // junto aos ramos retos
            Assert.Equal(2, grupo.Count(b => Math.Abs(b.Y - yc) > 12));                         // as pontas
        }
        // as da alma ficam entre o chanfro e a ponta da mesa: acima do X em cima, abaixo do X embaixo
        Assert.All(cima.Where(b => Math.Abs(b.Y - yc) < 6), b => Assert.InRange(b.Z, 140 - 12 - 8, 140 - 12 + 2));
        Assert.All(baixo.Where(b => Math.Abs(b.Y - yc) < 6), b => Assert.InRange(b.Z, 18 - 2, 18 + 8));
        // pele na alma (h > 60): espaçamento ≤ 20 cm
        int pele = a.Barras.Count(b => b.Funcao == "Pele");
        Assert.True(pele >= 2 * 4, $"pele = {pele}");
        Assert.Equal(5, a.Barras.Count(b => b.Funcao == "Superior"));
        Assert.Equal(6, a.Barras.Count(b => b.Funcao == "Inferior"));
    }

    [Fact]
    public void IFundoDoTalaoComAsBarrasEntreAsCordoalhasDaPrimeiraFiada()
    {
        // desenho do engenheiro (27/11/2026): a camada do fundo do talão é preenchida com barras entre as cordoalhas da 1ª fiada, no passo da
        // grade (5 cm); a quantidade sai da largura do talão
        var s = SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8);
        double yc = 20;
        var o = new OpcoesPadraoSecao { PhiEstribo = 8, NInferior = 4, PhiInferior = 12.5 };
        // 1ª fiada a 10 cm com 4 cordoalhas (nós ±2,5 e ±7,5): barras nos meios — 0, ±5, ±10, ±15 (o talão de 40 com cobrimento 2,5 e
        // estribo 8 deixa os centros das barras até 20 − 2,5 − 0,8 − 0,625 = 16,075 do eixo) = 7 barras
        foreach (double y in new[] { -7.5, -2.5, 2.5, 7.5 }) o.CordoalhasDadas.Add((y, 10, 12.7));
        foreach (double y in new[] { -7.5, -2.5, 2.5, 7.5 }) o.CordoalhasDadas.Add((y, 15, 12.7));
        var a = PadroesArmaduraSecao.Montar(s, o);
        var fundo = a.Barras.Where(b => b.Z < 6).OrderBy(b => b.Y).ToList();
        Assert.Equal(new[] { -15.0, -10, -5, 0, 5, 10, 15 }, fundo.Select(b => Math.Round(b.Y - yc, 6)).ToArray());
        // as da lista (4) de fora para dentro; as outras são construtivas das mesas
        Assert.Equal(new[] { "Inferior", "Inferior", "Mesa", "Mesa", "Mesa", "Inferior", "Inferior" }, fundo.Select(b => b.Funcao).ToArray());
        Perto(2.5 + 0.8 + 0.625, fundo[0].Z); Perto(2.5 + 0.8 + 0.4, fundo[3].Z);
        // espaço livre até as cordoalhas ≥ 2 cm (NBR 9062 9.2.1)
        foreach (var b in fundo)
            foreach (var q in o.CordoalhasDadas)
                Assert.True(Math.Sqrt(Math.Pow(b.Y - yc - q.Y, 2) + Math.Pow(b.Z - q.Z, 2)) - b.Bitola / 20 - q.Phi / 20 >= 2 - 1e-9);

        // 7 cordoalhas na 1ª fiada (nós 0, ±5, ±10, ±15) num talão de 50: 8 barras nos meios (±2,5 … ±17,5), como no desenho
        var s50 = SecaoViga.I(12, 140, 50, 12, 8, 50, 18, 8);
        var o50 = new OpcoesPadraoSecao { PhiEstribo = 8, NInferior = 0, PhiInferior = 10, PhiMesa = 10 };
        for (int i = -3; i <= 3; i++) o50.CordoalhasDadas.Add((5 * i, 10, 12.7));
        var f50 = PadroesArmaduraSecao.Montar(s50, o50).Barras.Where(b => b.Z < 6).OrderBy(b => b.Y).ToList();
        Assert.Equal(8, f50.Count);
        Assert.Equal(new[] { -17.5, -12.5, -7.5, -2.5, 2.5, 7.5, 12.5, 17.5 }, f50.Select(b => Math.Round(b.Y - 25, 6)).ToArray());

        // 1ª fiada a 5 cm: só ficam os meios com o espaço livre até as cordoalhas (com 2 cordoalhas em ±2,5: ±10 e ±15)
        var o5 = new OpcoesPadraoSecao { PhiEstribo = 8, NInferior = 4, PhiInferior = 12.5 };
        foreach (double y in new[] { -2.5, 2.5 }) o5.CordoalhasDadas.Add((y, 5, 12.7));
        Assert.Equal(new[] { -15.0, -10, 10, 15 }, PadroesArmaduraSecao.Montar(s, o5).Barras.Where(b => b.Z < 6).OrderBy(b => b.Y).Select(b => Math.Round(b.Y - yc, 6)).ToArray());
        // 7 cordoalhas a 5 cm no talão de 40: nenhum meio tem o espaço livre — fica o mínimo de 4 pegando os cantos, com aviso
        var o7 = new OpcoesPadraoSecao { PhiEstribo = 8, NInferior = 4, PhiInferior = 12.5 };
        for (int i = -3; i <= 3; i++) o7.CordoalhasDadas.Add((5 * i, 5, 12.7));
        var a7 = PadroesArmaduraSecao.Montar(s, o7);
        Assert.Equal(4, a7.Barras.Count(b => b.Z < 6));
        Assert.Contains(a7.Avisos, x => x.Contains("não deixa o espaço livre"));
    }

    [Fact]
    public void CalhaUParedesFundoEEstriboDeContorno()
    {
        var s = SecaoViga.U(40, 57, 40, 10, 5, 8);
        var a = PadroesArmaduraSecao.Montar(s, new OpcoesPadraoSecao { CobFundo = 1.5, CobTopo = 1.5, CobLateral = 1.5, PhiEstribo = 5 });
        Assert.Equal(new[] { "estribo_U", "parede_esq", "parede_dir", "fundo" }, a.Pecas.Select(p => p.Id).ToArray());
        // N4: U pelas faces externas, gancho no topo atravessando a parede e descendo 9 (parede alta) e 6 (baixa)
        var u = a.Pecas[0];
        Assert.False(u.Fechada);
        Assert.Equal(8, u.Eixo.Count);
        Perto(1.75, u.Eixo.Min(q => q.Y)); Perto(40 - 1.75, u.Eixo.Max(q => q.Y)); Perto(1.75, u.Eixo.Min(q => q.Z));
        Perto(57 - 1.75, u.Eixo[1].Z); Perto(57 - 1.75 - 9, u.Eixo[0].Z);
        Perto(40 - 1.75, u.Eixo[6].Z); Perto(40 - 1.75 - 6, u.Eixo[7].Z);
        Perto(5 - 1.75, u.Eixo[0].Y);                                  // a perna do gancho na face interna
        // N1: face interna da parede alta; gancho do topo para fora e descendo 6; embaixo desce 6 no fundo e dobra 5 para dentro
        var pe = a.Pecas[1];
        Assert.Equal(6, pe.Eixo.Count);
        Assert.True(pe.Eixo[1].Y < pe.Eixo[2].Y);
        Perto(6, pe.Eixo[1].Z - pe.Eixo[0].Z);
        Perto(5, pe.Eixo[5].Y - pe.Eixo[4].Y);
        Assert.True(pe.Eixo[4].Z < pe.Eixo[3].Z);
        // N3: de lado a lado por dentro do U, pernas de 5 subindo e dobra de 5 para dentro
        var n3 = a.Pecas[3];
        Assert.Equal(6, n3.Eixo.Count);
        Perto(1.75 + 0.5, n3.Eixo[2].Z); Perto(5, n3.Eixo[1].Z - n3.Eixo[2].Z); Perto(5, n3.Eixo[0].Y - n3.Eixo[1].Y);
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
        Assert.InRange(a.Cordoalhas.Count, 12, 14);   // o par de estribos cruza o talão: o que não couber vira aviso
        if (a.Cordoalhas.Count < 14) Assert.Contains(a.Avisos, x => x.Contains("não cabem"));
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
