using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Pecas;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Desenho da análise com a seção poligonal (D57, ajustes do engenheiro de 27/11/2026): as seções do "MODELO DE ANÁLISE" são os polígonos
/// que a análise usa em cada trecho (rigidez e peso próprio), e o δ da viga protendida é o do cálculo da protensão.
/// </summary>
[Collection("Pilar")]   // o catálogo de dentes é estático
public class VigaAnaliseSecaoPoligonalTests
{
    private static DadosVigaJanela Exemplo(string nome) => ExemplosJanelaViga.Vigas().First(v => v.Valores["Nome"] == nome);

    private static ResultadoTemplate Desenho(CalculoJanelaViga c) =>
        DesenhoAnaliseViga.Gerar(c.Analise, c.Dados.Entrada, c.Dados.Valores, UnidadesJanela.De("tf"), c.Catalogo, 50, 2.0, c.Calculo);

    private static double Area(IEnumerable<(double X, double Y)> p) => Math.Abs(new SecaoPoligonal { Contorno = p.Select(q => (q.X, q.Y)).ToList() }.Area);

    [Fact]
    public void SecaoIDoModeloEOPoligonoDaAnalise()
    {
        var c = CalculoJanelaViga.Rodar(Exemplo("V5"), new ConfiguracaoArmadura());
        var r = c.Analise;
        var s = SecaoViga.DoGerador("I", new Dictionary<string, double>());
        var t = Assert.Single(r.Trechos);
        Assert.Equal("I 40×140", t.Secao);
        Assert.Equal(s.Area, t.A, 6);
        Assert.Equal(s.Inercia, t.I, 3);
        Assert.Equal(s.Area, Area(r.ContornosTrechos[0].Select(p => (p.Y, p.Z))), 6);
        // peso próprio = área do polígono × 25 kN/m³
        Assert.Equal(s.Area / 1e4 * 25, r.PPViga, 6);
        // rigidez: a inércia do vão é a do polígono
        Assert.Equal(s.Inercia, r.Ic, 3);

        var des = Desenho(c);
        var sec = Assert.Single(des.Contornos, q => q.Layer == DesenhoAnaliseViga.LSecao && q.Fechado);
        Assert.Equal(12, sec.Vertices.Count);
        Assert.Equal(s.Area, Area(sec.Vertices), 6);
        Assert.Contains(des.Textos, q => q.Texto == "I 40 x 140");
        Assert.DoesNotContain(des.Textos, q => q.Texto.StartsWith("12 x", StringComparison.Ordinal));
    }

    [Fact]
    public void TercaTemPontaCheiaTransicaoEVaoNoModelo()
    {
        var c = CalculoJanelaViga.Rodar(Exemplo("T1"), new ConfiguracaoArmadura());
        var r = c.Analise;
        double L = r.L;
        Assert.Equal(new[] { "ponta cheia 21×30", "transição 21×30", "terça T 21×30", "transição 21×30", "ponta cheia 21×30" }, r.Trechos.Select(t => t.Secao).ToArray());
        Assert.Equal(new[] { 0, 20, 40, L - 40, L - 20 }, r.Trechos.Select(t => Math.Round(t.X0, 6)).ToArray());
        var par = new Dictionary<string, double>();
        for (int i = 0; i < r.Trechos.Count; i++)
        {
            var t = r.Trechos[i];
            var esperado = SecaoViga.DoGerador("terca", par, (t.X0 + t.X1) / 2, L);
            Assert.Equal(esperado.Area, Area(r.ContornosTrechos[i].Select(p => (p.Y, p.Z))), 6);
            Assert.Equal(esperado.Area, t.A, 6);
        }
        Assert.True(r.Trechos[0].A > 2 * r.Trechos[2].A);   // a ponta cheia pesa mais que o dobro do vão
        // peso próprio = volume integrado (pontas cheias, transições e vão), o mesmo do template; a análise integra por trecho (D59, exata) e o
        // template por Simpson em 200 passos sobre a peça toda: diferem menos de 1e-4
        double gc = 25, vol = TemplateVigaPreMoldada.VolumePoligonal(c.Dados.Valores, 21, 30, L, TemplateVigaPreMoldada.LerExtremidade(c.Dados.Valores, true, c.Catalogo, new List<string>()),
            TemplateVigaPreMoldada.LerExtremidade(c.Dados.Valores, false, c.Catalogo, new List<string>()));
        Assert.Equal(vol * gc / (L / 100), r.PPViga, 1e-4 * r.PPViga);

        // desenho: cinco seções sem sobreposição (os trechos curtos das pontas são afastados, com linha de chamada)
        var des = Desenho(c);
        var secs = des.Contornos.Where(q => q.Layer == DesenhoAnaliseViga.LSecao && q.Fechado).ToList();
        Assert.Equal(5, secs.Count);
        var caixas = secs.Select(q => (q.Vertices.Min(p => p.X), q.Vertices.Max(p => p.X))).OrderBy(q => q.Item1).ToList();
        for (int i = 0; i + 1 < caixas.Count; i++) Assert.True(caixas[i].Item2 < caixas[i + 1].Item1, "seções do modelo sobrepostas");
        Assert.Contains(des.Textos, q => q.Texto == "ponta cheia 21 x 30");
        Assert.Contains(des.Textos, q => q.Texto == "transição 21 x 30");
        Assert.True(des.Contornos.Count(q => q.Layer == DesenhoAnaliseViga.LSecao && !q.Fechado) >= 4);
    }

    [Fact]
    public void DenteNaSecaoPoligonalEACaixaDoPoligonoNaRigidezNoPesoENoDesenho()
    {
        var v = Exemplo("V5");
        string dente = TemplateVigaPreMoldada.CatalogoDentes.First().Nome;
        v.Valores["ExtE"] = dente; v.Valores["ExtD"] = dente;
        var c = CalculoJanelaViga.Rodar(v, new ConfiguracaoArmadura());
        var r = c.Analise; var val = c.Dados.Valores;
        var e = TemplateVigaPreMoldada.LerExtremidade(val, true, c.Catalogo, new List<string>());
        var d = TemplateVigaPreMoldada.LerExtremidade(val, false, c.Catalogo, new List<string>());
        Assert.True(e.TemDente);
        var s = SecaoViga.DoGerador("I", new Dictionary<string, double>());
        var t0 = r.Trechos[0];
        Assert.StartsWith("dente", t0.Secao);
        // a caixa do polígono (40 de largura) com a altura do dente, como a folha e o 3D desenham
        Assert.Equal(s.B * e.AlturaPonta(s.H), t0.A, 6);
        Assert.Equal(t0.A, Area(r.ContornosTrechos[0].Select(p => (p.Y, p.Z))), 6);
        // peso próprio = volume do template (a tabela de produção da folha)
        double vol = TemplateVigaPreMoldada.VolumePoligonal(val, s.B, s.H, r.L, e, d);
        Assert.Equal(vol * 25 / (r.L / 100), r.PPViga, 6);
    }

    [Fact]
    public void FlechaDaProtendidaNoDesenhoEADoCalculoDaProtensao()
    {
        var c = CalculoJanelaViga.Rodar(Exemplo("V5"), new ConfiguracaoArmadura());
        var mp = c.Calculo.Protensao.ModeloDaFlecha;
        Assert.NotNull(mp);
        int im = mp.IMeio;
        double fa = mp.FlechaAto[im], fi = mp.FlechaInfinita[im];
        Assert.True(fa < 0, "a protensão dá contraflecha no ato");
        var des = Desenho(c);
        // o eixo do δ e as curvas: no meio do vão, a distância ao eixo = flecha × escala do diagrama
        var linhasD = des.Contornos.Where(q => q.Layer == DesenhoAnaliseViga.LDeslocada).ToList();
        var eixo = linhasD.First(q => q.Vertices.Count == 2 && Math.Abs(q.Vertices[0].X) < 1e-9 && Math.Abs(q.Vertices[1].X - c.Analise.L) < 1e-9);
        double yD = eixo.Vertices[0].Y;
        var ato = linhasD.OrderByDescending(q => q.Vertices.Count).First();
        var tinf = des.Contornos.Where(q => q.Layer == DesenhoAnaliseViga.LDeslocadaTotal).OrderByDescending(q => q.Vertices.Count).First();
        Assert.Equal(mp.X.Length, ato.Vertices.Count);
        double fmax = mp.FlechaAto.Concat(mp.FlechaInfinita).Max(Math.Abs), esc = 45 / fmax;
        Assert.Equal(mp.X[im], ato.Vertices[im].X, 9);
        Assert.Equal(-fa * esc, ato.Vertices[im].Y - yD, 6);
        Assert.Equal(-fi * esc, tinf.Vertices[im].Y - yD, 6);
        // contraflecha para cima (acima do eixo) e os valores escritos são os do cálculo da protensão (mm)
        Assert.True(ato.Vertices[im].Y > yD);
        Assert.Contains(des.Textos, q => q.Layer == DesenhoAnaliseViga.LDeslocada && q.Texto == Fmt.Virgula(fa * 10, "0.00"));
        Assert.Contains(des.Textos, q => q.Layer == DesenhoAnaliseViga.LDeslocadaTotal && q.Texto == Fmt.Virgula(fi * 10, "0.00"));
        Assert.Contains(des.Textos, q => q.Texto.Contains("contraflecha"));
        Assert.DoesNotContain(des.Textos, q => q.Texto.StartsWith("elástica", StringComparison.Ordinal));
        // a janela: a deformada do 3D e as séries da protensão usam o mesmo modelo
        var json = RespostaJanelaViga.Montar(c, "tf", new ConfiguracaoArmadura());
        Assert.Equal(fi, json["protensao"]["flechaInfMeio"].Numero, 9);
        Assert.Equal(fa, json["protensao"]["flechaAtoMeio"].Numero, 9);
        var def = json["modelo3d"]["deformada"]["d"];
        Assert.Equal(Math.Round(fi, 4), def[im].Numero, 9);
    }

    [Fact]
    public void SecoesQueSeEncostamSaoAfastadasEAsOutrasNaoMudam()
    {
        var c = DesenhoAnaliseViga.CentrosSemSobrepor(new[] { 10.0, 30, 500 }, new[] { 50.0, 50, 50 });
        Assert.Equal(500, c[2]);
        Assert.Equal(50, c[1] - c[0], 9);
        Assert.Equal(20, (c[0] + c[1]) / 2, 9);
        var sem = DesenhoAnaliseViga.CentrosSemSobrepor(new[] { 10.0, 300 }, new[] { 50.0, 50 });
        Assert.Equal(new[] { 10.0, 300 }, sem.ToArray());
    }
}
