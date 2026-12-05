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
            // em cada nível, a perna da esquerda (a da indicação, do lado oposto ao da pele: D51-RA) e a da direita, à mesma distância das faces
            var nivel = r.Circulos.Where(k => k.Layer == "ARM-BARRA-SECAO" && Math.Abs(k.Y - y) < 1e-6 && Math.Abs(k.Raio - rc) < 1e-6).ToList();
            Assert.Equal(2, nivel.Count);
            Perto(40 - 2 * (cobL + tg + rc), nivel.Max(k => k.X) - nivel.Min(k => k.X));
            Perto(xd, nivel.Min(k => k.X));
        }
        // estribo do dente pela face: a cobrimento (não cobrimento + φ/2)
        var g = r.Faixas.Single(f => f.Barra == "gerber_E" && f.Tipo == TipoFaixa.Indicacao).Referencias[0];
        Assert.Contains(r.Contornos, k => k.Layer == "ARM-BARRA-DETALHE" && k.Fechado && Math.Abs(k.Vertices.Min(q => q.X) - g.X) < 1e-6
                                         && Math.Abs(k.Vertices.Max(q => q.X) - k.Vertices.Min(q => q.X) - (40 - 2 * cobL)) < 1e-6);
    }

    private static double Peca(IReadOnlyList<(double X, double Y)> eixo, bool fechada, double phi, string aco, bool estribo, bool ganchos) =>
        Calculo.ComprimentoPorEixo.Calcular(eixo.Select(q => (q.X, q.Y, 0.0)).ToList(), fechada, phi, aco, estribo, ganchos, new ConfiguracaoArmadura());

    [Fact]
    public void RelacaoDoAcoDasPecasDoPadraoBateComAPeca()
    {
        // a forma da relação vai pelas medidas externas: o comprimento é o da peça (ComprimentoPorEixo); antes, pelo eixo, saía menor
        var cfg = new ConfiguracaoArmadura();
        var casos = new[]
        {
            (TemplateVigaPreMoldada.SecaoI, "bw=12;h=140;bs=40;hs=12;ms=8;bi=40;hi=18;mi=8", "8", "2.5"),
            (TemplateVigaPreMoldada.SecaoU, "b=40;hE=57;hD=40;hf=10;tTopo=5;tBase=8", "5", "1.5"),
        };
        foreach (var (forma, par, est, cob) in casos)
        {
            var t = new TemplateVigaPreMoldada();
            var v = new ValoresTemplate(t.Parametros);
            foreach (var (k, x) in new[] { ("L", "1200"), ("ExtE", TemplateVigaPreMoldada.Reta), ("ExtD", TemplateVigaPreMoldada.Reta), ("SecaoForma", forma),
                ("SecaoParametros", par), ("EstBitola", est), ("CobFundo", cob), ("CobTopo", cob), ("CobLateral", cob), ("Longitudinais", "Inferior|4|12.5|1|0|0||;Superior|2|10|1|0|0||") })
                v[k] = x;
            var r = t.Gerar(v, cfg);
            var arr = PadroesArmaduraSecao.Montar(TemplateVigaPreMoldada.SecaoPoligonalEm(v), OpcoesPadraoSecao.DoTemplate(v, false, cfg));
            var grupos = arr.Pecas.GroupBy(p => p.Id).ToList();
            foreach (var g in grupos)
            {
                var bt = r.Barras.Single(b => b.Nome == (g.Key == grupos[0].Key ? "estribo" : "estribo_" + g.Key));
                Assert.True(Math.Abs(MedidaBarra.Unitario(bt, cfg) - g.First().Comprimento) < 0.5, $"{forma} {g.Key}: relação {MedidaBarra.Unitario(bt, cfg)} × peça {g.First().Comprimento}");
            }
            if (forma == TemplateVigaPreMoldada.SecaoI) Assert.Equal(239, MedidaBarra.Unitario(r.Barras.Single(b => b.Nome == "estribo"), cfg));
        }
    }

    /// <summary>Entre as coordenadas dos vértices da forma há dois que distam <paramref name="d"/> (a medida externa de um lado; os ganchos ficam de fora).</summary>
    private static void Dist(IEnumerable<double> cs, double d)
    {
        var l = cs.ToList();
        Assert.True(l.Any(a => l.Any(b => Math.Abs(b - a - d) < 1e-6)), $"nenhum lado com a medida externa {d}: {string.Join(" ", l)}");
    }

    [Fact]
    public void RelacaoDoAcoDaAbaRessaltoELigacaoPelasMedidasExternas()
    {
        var cfg = new ConfiguracaoArmadura();
        var t = new TemplateVigaPreMoldada();
        foreach (var ajuste in new Action<ValoresTemplate>[]
        {
            VigaRessaltoTests.V119,
            v => { v["B"] = "30"; v["H"] = "70"; v["L"] = "457"; v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaLargura"] = "15"; v["AbaAltura"] = "15"; v["AbaAlturaPonta"] = "12"; v["AbaBase"] = "55"; v["AbaEstForma"] = TemplateVigaPreMoldada.AbaGrampo; },
            v => { v["B"] = "40"; v["H"] = "50"; v["L"] = "600"; v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "15"; v["AbaAltura"] = "20"; v["AbaEstForma"] = TemplateVigaPreMoldada.AbaFechado; },
            v => { v["B"] = "40"; v["H"] = "50"; v["L"] = "600"; v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "15"; v["AbaAltura"] = "20"; v["AbaEstForma"] = TemplateVigaPreMoldada.AbaEstribo; },
        })
        {
            var v = new ValoresTemplate(t.Parametros);
            ajuste(v);
            var r = t.Gerar(v, cfg);
            double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
            var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
            var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
            var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, new List<string>());
            double phiA = v.Numero("AbaEstBitola");
            var fa = r.Barras.Single(x => x.Nome == "abaestribo");
            if (TemplateVigaPreMoldada.GrampoUnicoNaAba(v, aba))
                Perto(Peca(TemplateVigaPreMoldada.PoligonoGrampoUnicoAba(v, aba, b, 0, 0), false, phiA, v["EstAco"], false, false), MedidaBarra.Unitario(fa, cfg), 0.5);
            else if (TemplateVigaPreMoldada.GrampoNaAba(v, aba) && !TemplateVigaPreMoldada.EstriboNaAba(v, aba))
                Perto(Peca(TemplateVigaPreMoldada.PoligonoGrampoAba(v, aba, b, 0, 0, true), false, phiA, v["EstAco"], false, false), MedidaBarra.Unitario(fa, cfg), 0.5);
            else
            {
                // estribo fechado da aba: a forma tem as medidas externas (o eixo + φ)
                var eixo = TemplateVigaPreMoldada.EstriboNaAba(v, aba) ? TemplateVigaPreMoldada.PoligonoEstriboProprioAba(v, aba, b, 0, 0, true) : TemplateVigaPreMoldada.PoligonoEstriboAba(v, aba, b, 0, 0);
                Dist(fa.Vertices.Select(q => q.X), eixo.Max(q => q.X) - eixo.Min(q => q.X) + phiA / 10);
            }
            var rs = TemplateVigaPreMoldada.LerRessalto(v, b, h, new List<string>());
            if (!rs.Existe) continue;
            var (x1, y1, x2, y2) = TemplateVigaPreMoldada.CaixaEstriboRessalto(v, rs, b, h, 0, 0);
            var fr = r.Barras.Single(x => x.Nome == "ressestribo");
            double phiR = v.Numero("RessEstBitola");
            Dist(fr.Vertices.Select(q => q.X), x2 - x1 + phiR / 10);
            Dist(fr.Vertices.Select(q => q.Y), y2 - y1 + phiR / 10);
            var lc = r.Barras.Single(x => x.Nome == "ligcapa");
            Perto(Peca(TemplateVigaPreMoldada.PoligonoLigacaoCapa(v, rs, b, h, 0, 0), false, v.Numero("LigCapaBitola"), v["LongAco"], false, false), MedidaBarra.Unitario(lc, cfg), 0.5);
        }
    }

    [Fact]
    public void JanelaAbaDeUmLadoComAArmaduraDentroDoConcreto()
    {
        // ex3: L com aba à direita. As barras 3D (VigaRebarLayout, as do Revit) e o contorno da seção do CAD estavam espelhados: a armadura
        // da aba aparecia fora do concreto, do lado oposto
        var dv = Elementos.Viga.PreMoldada.Janela.ExemplosJanelaViga.Vigas().Single(q => q.Id == "ex3");
        var c = Elementos.Viga.PreMoldada.Janela.CalculoJanelaViga.Rodar(dv, new ConfiguracaoArmadura());
        // 3D da janela: cada ponto das barras da aba dentro do concreto do trecho
        var m = Elementos.Viga.PreMoldada.Janela.RespostaJanelaViga.Modelo3D(c);
        var trechos = m["concreto"].Itens.Select(t => (X0: t["x0"].Numero, X1: t["x1"].Numero,
            Pol: t["pol"].Itens.Select(p => (Y: p.Itens.ElementAt(0).Numero, Z: p.Itens.ElementAt(1).Numero)).ToList())).ToList();
        var aba = m["barras"].Itens.Where(bb => bb["papel"].Texto.StartsWith("BeamLedge")).ToList();
        Assert.NotEmpty(aba);
        foreach (var bb in aba)
            foreach (var p in bb["p"].Itens)
            {
                double x = p.Itens.ElementAt(0).Numero, z = p.Itens.ElementAt(1).Numero, y = p.Itens.ElementAt(2).Numero;
                var tr = trechos.First(t => x >= t.X0 - 1e-6 && x <= t.X1 + 1e-6);
                Assert.True(DeslocamentoPoligono.Dentro(tr.Pol, y, z, 0.01), $"{bb["papel"].Texto} ({x}; {y}; {z}) fora do concreto");
            }
        // seção 2D da janela: linhas e pontos das barras dentro do contorno
        foreach (var (letra, x, _) in Elementos.Viga.PreMoldada.Janela.SecoesJanelaViga.Posicoes(c))
        {
            string svg = Elementos.Viga.PreMoldada.Janela.SecoesJanelaViga.Secao(c, x).Svg;
            List<(double Y, double Z)> Pts(string s) => s.Split(' ').Select(q => q.Split(',')).Select(q => (double.Parse(q[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(q[1], System.Globalization.CultureInfo.InvariantCulture))).ToList();
            var cc = Pts(System.Text.RegularExpressions.Regex.Match(svg, "class=\"cc\" points=\"([^\"]+)\"").Groups[1].Value);
            var linhas = System.Text.RegularExpressions.Regex.Matches(svg, "class=\"ae2\" points=\"([^\"]+)\"").Cast<System.Text.RegularExpressions.Match>().SelectMany(k => Pts(k.Groups[1].Value)).ToList();
            var pontos = System.Text.RegularExpressions.Regex.Matches(svg, "class=\"arS\" cx=\"([^\"]+)\" cy=\"([^\"]+)\"").Cast<System.Text.RegularExpressions.Match>()
                .Select(k => (double.Parse(k.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), double.Parse(k.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))).ToList();
            Assert.NotEmpty(linhas);
            foreach (var q in linhas.Concat(pontos)) Assert.True(DeslocamentoPoligono.Dentro(cc, q.Item1, q.Item2, 0.05), $"seção {letra}: ({q.Item1}; {q.Item2}) fora do concreto");
        }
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

    /// <summary>D63, item 9: abas dos dois lados com grampo = uma barra aberta, pernas cruzando a alma até a face oposta.</summary>
    [Fact]
    public void GrampoUnicoNasDuasAbasCruzaAAlmaAteAFaceOposta()
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        v["B"] = "30"; v["H"] = "70"; v["L"] = "457"; v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaLargura"] = "15"; v["AbaAltura"] = "15";
        v["AbaAlturaPonta"] = "12"; v["AbaBase"] = "55"; v["AbaEstForma"] = TemplateVigaPreMoldada.AbaGrampo;
        double b = 30, h = 70, L = 457;
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, new List<string>());
        Assert.True(TemplateVigaPreMoldada.GrampoUnicoNaAba(v, aba));
        Assert.Equal(1, TemplateVigaPreMoldada.GramposPorPosicao(v, aba));
        var u = TemplateVigaPreMoldada.PoligonoGrampoUnicoAba(v, aba, b, 0, 0);
        Assert.Equal(6, u.Count);
        // topo de ponta a ponta, uma vez só
        Assert.Equal(u[2].Y, u[3].Y, 6);
        Assert.True(u[2].X < 0 && u[3].X > b);
        // a perna da aba esquerda termina junto da face DIREITA da alma e a da direita junto da face ESQUERDA (cruzam na alma)
        Assert.True(u[0].X > b / 2 && u[0].X < b);
        Assert.True(u[5].X < b / 2 && u[5].X > 0);
        // uma barra "abaestribo" na relação, aberta, com 5 trechos
        var r = t.Gerar(v, new ConfiguracaoArmadura());
        var fa = r.Barras.Single(x => x.Nome == "abaestribo");
        Assert.Equal(6, fa.Vertices.Count);
        Assert.False(fa.Fechada);
    }

    /// <summary>D63: abas de laje dos dois lados no modo padrão também viram a barra única; a seção T de verdade leva estribo fechado na mesa.</summary>
    [Theory]
    [InlineData("12", true)]   // aba de laje (fundo inclinado): barra única aberta
    [InlineData("0", false)]   // seção T (mesa retangular no topo): estribo fechado em volta da mesa
    public void AbasDosDoisLadosNoModoPadrao(string alturaPonta, bool barraUnica)
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        v["B"] = "25"; v["H"] = "60"; v["L"] = "500"; v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaLargura"] = "20"; v["AbaAltura"] = "18";
        v["AbaAlturaPonta"] = alturaPonta; v["AbaBase"] = "42"; v["AbaEstForma"] = TemplateVigaPreMoldada.AbaEstribo;
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
        var aba = TemplateVigaPreMoldada.LerAba(v, 60, 500, e, d, new List<string>());
        Assert.Equal(!barraUnica, aba.MesaT);
        Assert.Equal(barraUnica, TemplateVigaPreMoldada.GrampoUnicoNaAba(v, aba));
        var fa = new TemplateVigaPreMoldada().Gerar(v, new ConfiguracaoArmadura()).Barras.Single(x => x.Nome == "abaestribo");
        if (barraUnica) Assert.Equal(6, fa.Vertices.Count);
        else
        {
            // estribo fechado da mesa: largura total da mesa menos os cobrimentos (medida externa)
            Assert.True(fa.Estribo);
            double largura = fa.Vertices.Max(q => q.X) - fa.Vertices.Min(q => q.X);
            Assert.InRange(largura, 25 + 40 - 2 * 3.5, 25 + 40);
        }
    }
}
