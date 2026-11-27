using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Geometria.Secao;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Seções de armadura pela FACE da barra (pedido do engenheiro, 27/11/2026): a linha dos estribos e das barras dobradas fica a cobrimento
/// da face do concreto (não a cobrimento + φ/2, que é o eixo do 3D), e o U horizontal (costura, grampo) aparece com as duas pernas.
/// </summary>
[Collection("Pilar")]   // o catálogo de dentes é estático
public class SecaoArmaduraFaceTests
{
    private static void Perto(double esperado, double atual, double tol = 1e-6) =>
        Assert.True(Math.Abs(esperado - atual) <= tol, $"esperado {esperado}, obtido {atual}");

    private static (ResultadoTemplate R, ValoresTemplate V) Gerar(Action<ValoresTemplate> ajustar)
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        ajustar?.Invoke(v);
        Assert.Empty(CatalogoTemplates.Validar(t, v));
        return (t.Gerar(v, new ConfiguracaoArmadura()), v);
    }

    [Fact]
    public void RetangularDoPadraoNaFaceEEixoInalterado()
    {
        var o = new OpcoesPadraoSecao { CobFundo = 3, CobTopo = 2.5, CobLateral = 2, PhiEstribo = 8 };
        var a = PadroesArmaduraSecao.Montar(SecaoViga.Retangulo(20, 60), o);
        var e = Assert.Single(a.Pecas);
        // a linha desenhada: a cobrimento de cada face
        Perto(2, e.Face.Min(q => q.Y)); Perto(18, e.Face.Max(q => q.Y)); Perto(3, e.Face.Min(q => q.Z)); Perto(57.5, e.Face.Max(q => q.Z));
        // o eixo (3D e comprimento) continua a cobrimento + φ/2
        Perto(2.4, e.Eixo.Min(q => q.Y)); Perto(3.4, e.Eixo.Min(q => q.Z));
        Perto(Calculo.ComprimentoPorEixo.Calcular(e.Eixo.Select(q => (q.Y, q.Z, 0.0)).ToList(), true, 8, "CA-50", true, true, new ConfiguracaoArmadura()),
            e.Comprimento);
    }

    [Fact]
    public void RetangularDoTemplateNaFace()
    {
        var (r, v) = Gerar(v => { v["B"] = "40"; v["H"] = "50"; v["L"] = "600"; v["CobFundo"] = "3"; v["CobTopo"] = "2.5"; v["CobLateral"] = "2"; v["EstBitola"] = "8";
            v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta; });
        var formas = r.Contornos.Where(k => k.Layer == "ARM-FORMA" && k.Fechado && k.Vertices.Count == 4).ToList();
        var estribos = r.Contornos.Where(k => k.Layer == "ARM-BARRA-DETALHE" && k.Fechado && k.Vertices.Count == 4).ToList();
        Assert.NotEmpty(estribos);
        foreach (var est in estribos)
        {
            double x0 = est.Vertices.Min(p => p.X), x1 = est.Vertices.Max(p => p.X), y0 = est.Vertices.Min(p => p.Y), y1 = est.Vertices.Max(p => p.Y);
            Perto(40 - 2 * 2, x1 - x0); Perto(50 - 3 - 2.5, y1 - y0);   // pela face: medidas externas do estribo (a forma da relação)
            Assert.Contains(formas, f => Math.Abs(f.Vertices.Min(p => p.X) + 2 - x0) < 1e-6 && Math.Abs(f.Vertices.Min(p => p.Y) + 3 - y0) < 1e-6);
        }
        // a forma da relação do aço continua com as mesmas medidas externas
        var forma = r.Barras.Single(b => b.Nome == "estribo");
        Perto(36, forma.Vertices.Max(p => p.X) - forma.Vertices.Min(p => p.X), 1e-6);
    }

    [Fact]
    public void IParDeCNaFaceComOChanfroAteORamo()
    {
        var s = SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8);   // alma de y = 14 a 26
        var o = new OpcoesPadraoSecao { CobFundo = 3, CobTopo = 2.5, CobLateral = 2, PhiEstribo = 8 };
        var ps = PadroesArmaduraSecao.Montar(s, o).Pecas.Where(p => p.Id == "estribo_I").ToList();
        Assert.Equal(2, ps.Count);
        foreach (var p in ps)
        {
            Perto(140 - 2.5, p.Face.Max(q => q.Z)); Perto(3, p.Face.Min(q => q.Z));
            // ramo reto a cobrimento da face da alma do seu lado; as mesas a cobrimento da borda oposta; as pontas (chanfros) chegam até o ramo
            bool direito = p.Eixo[3].Y > 20;
            double ramo = direito ? 26 - 2 : 14 + 2;
            Perto(direito ? 2 : ramo, p.Face.Min(q => q.Y)); Perto(direito ? ramo : 38, p.Face.Max(q => q.Y));
            Perto(ramo, p.Face[3].Y); Perto(ramo, p.Face[4].Y);
            Perto(ramo, p.Face[0].Y); Perto(ramo, p.Face[p.Face.Count - 1].Y);
            // o eixo segue a cobrimento + φ/2
            Perto(140 - 2.9, p.Eixo.Max(q => q.Z)); Perto(direito ? 26 - 2.4 : 14 + 2.4, p.Eixo[3].Y);
        }
    }

    [Fact]
    public void CalhaUNaFace()
    {
        var s = SecaoViga.U(40, 57, 40, 10, 5, 8);
        var a = PadroesArmaduraSecao.Montar(s, new OpcoesPadraoSecao { CobFundo = 1.5, CobTopo = 1.5, CobLateral = 1.5, PhiEstribo = 5 });
        var u = a.Pecas.Single(p => p.Id == "estribo_U");
        // U de contorno pelas faces externas: a 1,5 da face (o eixo fica a 1,75)
        Perto(1.5, u.Face.Min(q => q.Y)); Perto(40 - 1.5, u.Face.Max(q => q.Y)); Perto(1.5, u.Face.Min(q => q.Z));
        Perto(57 - 1.5, u.Face[1].Z); Perto(40 - 1.5, u.Face[6].Z);
        Perto(5 - 1.5, u.Face[0].Y);   // a perna do gancho a cobrimento da face interna da parede
        Perto(1.75, u.Eixo.Min(q => q.Y));
        // a barra do fundo: a camada de baixo encosta no U (face a 1,5 + 0,5)
        var f = a.Pecas.Single(p => p.Id == "fundo");
        Perto(2, f.Face.Min(q => q.Z));
        // nenhuma linha sai do concreto
        foreach (var p in a.Pecas)
            Assert.All(p.Face, q => Assert.True(DeslocamentoPoligono.Dentro(s.Contorno.Contorno, q.Y, q.Z, 1e-6), $"{p.Id}: ({q.Y}; {q.Z}) fora"));
    }

    [Fact]
    public void PernaUnicaDaTercaVaiAteOCobrimento()
    {
        var p = SecaoViga.ParametrosGerador("terca").ToDictionary(q => q.Nome, q => q.Padrao);
        var o = new OpcoesPadraoSecao { CobFundo = 2.5, CobTopo = 2.5, CobLateral = 2.5, PhiEstribo = 5 };
        var vao = PadroesArmaduraSecao.Montar(SecaoViga.TercaTEm(p, 500, 1000), o);
        var perna = vao.Pecas.Single(q => q.Id == "perna");
        double h = SecaoViga.TercaTEm(p, 500, 1000).H;
        Perto(2.5, perna.Face.Min(q => q.Z)); Perto(h - 2.5, perna.Face.Max(q => q.Z));
        Perto(perna.Eixo[0].Y, perna.Face[0].Y);   // no meio da alma: não anda para o lado
    }

    [Fact]
    public void DenteComAsDuasPernasDaCosturaEGerberNaFace()
    {
        var (r, v) = Gerar(v =>
        {
            v["B"] = "40"; v["H"] = "50"; v["L"] = "767"; v["ExtE"] = "DG 35x25"; v["ExtD"] = "DG 35x25";
            v["Longitudinais"] = "Inferior|4|25|1|0|0||;Superior|2|16|1|0|0||";
        });
        var dente = TemplateVigaPreMoldada.CatalogoDentes.First(d => d.Nome == "DG 35x25");
        double cobL = v.Numero("CobLateral"), tg = dente.EstGerberBitola / 10, rc = dente.CosturaBitola / 20;
        var ind = r.Faixas.Single(f => f.Barra == "costura_E" && f.Tipo == TipoFaixa.Indicacao);
        Assert.NotEmpty(ind.Referencias);
        foreach (var (xd, y) in ind.Referencias)
        {
            // em cada nível, a perna da direita (a da indicação) e a da esquerda, à mesma distância das faces
            var nivel = r.Circulos.Where(k => k.Layer == "ARM-BARRA-SECAO" && Math.Abs(k.Y - y) < 1e-6 && Math.Abs(k.Raio - rc) < 1e-6).ToList();
            Assert.Equal(2, nivel.Count);
            Perto(40 - 2 * (cobL + tg + rc), nivel.Max(k => k.X) - nivel.Min(k => k.X));
            Perto(xd, nivel.Max(k => k.X));
        }
        // estribo do dente pela face: a cobrimento (não cobrimento + φ/2)
        var g = r.Faixas.Single(f => f.Barra == "gerber_E" && f.Tipo == TipoFaixa.Indicacao).Referencias[0];
        Assert.Contains(r.Contornos, k => k.Layer == "ARM-BARRA-DETALHE" && k.Fechado && Math.Abs(k.Vertices.Min(q => q.X) - g.X) < 1e-6
                                         && Math.Abs(k.Vertices.Max(q => q.X) - k.Vertices.Min(q => q.X) - (40 - 2 * cobL)) < 1e-6);
    }

    [Fact]
    public void FaceDaBarraAbertaPeloLadoDeForaDasDobras()
    {
        // U aberto para cima dentro de um retângulo 20 × 30, eixo a 3 + 0,5: a linha vai a 3 da face (lado de fora das dobras)
        var concreto = new List<(double Y, double Z)> { (0, 0), (20, 0), (20, 30), (0, 30) };
        var eixo = new List<(double Y, double Z)> { (3.5, 20), (3.5, 3.5), (16.5, 3.5), (16.5, 20) };
        var f = DeslocamentoPoligono.FaceDaBarra(eixo, false, 0.5, concreto, 3);
        Assert.Equal(4, f.Count);
        Perto(3, f[0].Y); Perto(20, f[0].Z); Perto(3, f[1].Y); Perto(3, f[1].Z); Perto(17, f[2].Y); Perto(3, f[2].Z); Perto(17, f[3].Y);
    }
}
