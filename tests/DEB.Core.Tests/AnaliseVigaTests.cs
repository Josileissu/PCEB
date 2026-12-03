using System;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Análise da viga pré-moldada no CAD: modelos rotulado e semirrígido (αR, NBR 9062), casos PP/CP/SC, pontuais e envoltória.</summary>
[Collection("Pilar")]
public class AnaliseVigaTests
{
    private static ValoresTemplate Viga(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40";
        ajustar?.Invoke(v);
        return v;
    }

    private static double MApoio(ModeloAnaliseViga m, CasoViga c, double x) => m.Casos[c].OrderBy(p => Math.Abs(p.X - x)).First().M;

    [Fact]
    public void RotuladoIgualABiapoiadaComPontuais()
    {
        var ent = new EntradaAnaliseViga
        {
            Semirrigido = false, ApoioE = 15, ApoioD = 15, VigaCP = 10,
            Pontuais = { new CargaConcentrada { X = 250, G = 30, Q = 12 } },
        };
        var r = AnaliseViga.Rodar(Viga(), ent);
        var m = Assert.Single(r.Modelos);
        var est = new EstaticaViga(600, 15, 585, 10.0 / 100, new[] { (250.0, 30.0) });
        foreach (var p in m.Casos[CasoViga.CP].Where(p => p.X > 1 && p.X < 599))
            Assert.Equal(est.M(p.X) / 100, p.M, 2);   // os pontos a x + 0,001 repetem o M do nó
        var rCP = m.Reacoes[CasoViga.CP];
        Assert.Equal(est.Ra, rCP.E, 3);
        Assert.Equal(est.Rb, rCP.D, 3);
        // cortante: salto de 30 kN na pontual
        Assert.Equal(est.V(250 - 1e-6), m.Casos[CasoViga.CP].First(p => Math.Abs(p.X - 250) < 1e-6).V, 3);
        Assert.Equal(est.V(250 + 1e-6), m.Casos[CasoViga.CP].First(p => Math.Abs(p.X - 250.001) < 1e-6).V, 3);
        // SC: só a parcela Q da pontual
        Assert.Equal(12 * (585 - 250) / 570.0, m.Reacoes[CasoViga.SC].E, 3);
    }

    [Theory]
    [InlineData(0.10)]
    [InlineData(0.50)]
    [InlineData(1.00)]
    public void SemirrigidoPeloAlfaR(double alfa)
    {
        // apoios nas pontas, seção constante, carga uniforme: M no apoio = q·ℓ²/12 · 3αR/(2 + αR) (αR = 1: engaste, q·ℓ²/12)
        var ent = new EntradaAnaliseViga { Rotulado = false, AlfaRE = alfa, AlfaRD = alfa, ApoioE = 0.0005, ApoioD = 0.0005, VigaCP = 12 };
        var r = AnaliseViga.Rodar(Viga(), ent);
        var m = Assert.Single(r.Modelos);
        double q = 12, l = 6, esperado = -q * l * l / 12 * 3 * alfa / (2 + alfa);
        Assert.Equal(esperado, MApoio(m, CasoViga.CP, 0), 1);
        Assert.Equal(esperado, MApoio(m, CasoViga.CP, 600), 1);
        Assert.Equal(q * l * l / 8 + esperado, MApoio(m, CasoViga.CP, 300), 1);
    }

    [Fact]
    public void EnvoltoriaPegaOPiorDosDoisModelos()
    {
        var ent = new EntradaAnaliseViga
        {
            AlfaRE = 0.1, AlfaRD = 0.1, ApoioE = 15, ApoioD = 15,
            LajePP = { Valor = 5, VaoInfluencia = 5 }, LajeCP = { Valor = 2, VaoInfluencia = 5 }, LajeSC = { Valor = 6, VaoInfluencia = 5 },
        };
        var r = AnaliseViga.Rodar(Viga(), ent);
        Assert.Equal(2, r.Modelos.Count);
        Assert.Equal(25, r.Linear[CasoViga.PP] - r.PPViga, 6);   // 5 kN/m² × 5 m
        Assert.Equal(30, r.Linear[CasoViga.SC], 6);
        var rot = r.Modelos[0]; var semi = r.Modelos[1];
        Assert.Equal(rot.Elu.Max(p => p.M), r.MdMax, 6);      // positivo: rotulado
        Assert.Equal(semi.Elu.Min(p => p.M), r.MdMin, 6);     // negativo no apoio: semirrígido
        Assert.True(r.MdMin < -1);
        Assert.True(semi.Elu.Max(p => p.M) < r.MdMax);
    }

    [Fact]
    public void VigaComDenteEAbaTemTrechosEEquilibrio()
    {
        // V101 do caso de teste: 19 × 150, L = 602, dentes de 25 × 75, aba de 20 a 20 cm do topo
        var v = Viga(x =>
        {
            x["B"] = "19"; x["H"] = "150"; x["L"] = "602"; x["Fck"] = "30";
            x["ExtE"] = "DG 75x25"; x["ExtD"] = "DG 75x25";
            x["Aba"] = TemplateVigaPreMoldada.AbaEsq; x["AbaLargura"] = "20"; x["AbaAltura"] = "23.5"; x["AbaAlturaPonta"] = "15"; x["AbaBase"] = "106.5";
        });
        var ent = new EntradaAnaliseViga { VigaCP = 9.9, LajePP = { Valor = 5, VaoInfluencia = 5 }, Pontuais = { new CargaConcentrada { X = 301, G = 20 } } };
        var cat = new[] { new TipoDente { Nome = "DG 75x25", Altura = 75, Comprimento = 25 } };
        var r = AnaliseViga.Rodar(v, ent, null, cat);
        Assert.Contains(r.Trechos, t => t.Secao.StartsWith("dente"));
        foreach (var m in r.Modelos)
        {
            var (e, d) = m.Reacoes[CasoViga.CP];
            Assert.Equal(9.9 * 6.02 + 20, e + d, 2);
            var (pe, pd) = m.Reacoes[CasoViga.PP];
            Assert.Equal(r.Linear[CasoViga.PP] * 6.02, pe + pd, 2);
        }
        var dente = r.Trechos.First(t => t.Secao.StartsWith("dente"));
        var vao = r.Trechos.First(t => !t.Secao.StartsWith("dente"));
        Assert.True(dente.I < vao.I / 4);
    }
    [Fact]
    public void V101ConferidaComPyNite()
    {
        // caso do arquivo de estudo (V101, 19 × 150, L = 602, dentes 75 × 25, aba de laje): mesmo modelo montado à parte no
        // PyNite 3.2.1 (25/11/2026), com o peso próprio médio uniforme — Md,máx = 524,74 kN·m (rotulado), Md,mín = −49,85 kN·m (semirrígido,
        // αR = 0,10), |Vd| = 363,65 kN. Com o peso próprio por trecho (D59, 27/11/2026): dentes 19 × 75 + aba = 1810 cm² (4,525 kN/m) e vão
        // 19 × 150 + aba = 3235 cm² (8,0875 kN/m) no lugar da média 7,79 kN/m — o peso sai das pontas e vai para o vão: Md,máx = 526,44
        // (estática do biapoiado à mão: 526,47 no x exato do máximo; 524,76 com a média, contra 524,74 do PyNite), Md,mín = −49,98 e
        // |Vd| = 364,17 kN (rotulado à mão: 364,00; o semirrígido soma o momento da ligação).
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "19"; v["H"] = "150"; v["L"] = "602"; v["Fck"] = "30"; v["ExtE"] = "DG 75x25"; v["ExtD"] = "DG 75x25";
        v["Aba"] = TemplateVigaPreMoldada.AbaEsq; v["AbaLargura"] = "20"; v["AbaAltura"] = "23.5"; v["AbaAlturaPonta"] = "15"; v["AbaBase"] = "106.5";
        var cat = new[] { new TipoDente { Nome = "DG 75x25", Altura = 75, Comprimento = 25 } };
        var ent = new EntradaAnaliseViga
        {
            ApoioE = 11.5, ApoioD = 11.5, AlfaRE = 0.1, AlfaRD = 0.1, VigaCP = 9.9,
            LajePP = { Valor = 5, VaoInfluencia = 5 }, LajeCP = { Valor = 2, VaoInfluencia = 5 }, LajeSC = { Valor = 6, VaoInfluencia = 5 },
            Pontuais = { new CargaConcentrada { X = 200, G = 20, Q = 10 } },
        };
        var r = AnaliseViga.Rodar(v, ent, null, cat);
        Assert.InRange(r.MdMax, 526.44 - 0.05, 526.44 + 0.05);
        Assert.InRange(r.MdMin, -49.98 - 0.05, -49.98 + 0.05);
        Assert.InRange(r.VdMax, 364.17 - 0.05, 364.17 + 0.05);
        Assert.Equal(new[] { 1810.0, 3235, 1810 }, r.Trechos.Select(t => Math.Round(t.A, 6)).ToArray());
        Assert.Equal(new[] { 4.525, 8.0875, 4.525 }, r.PPTrechos.Select(q => Math.Round(q, 9)).ToArray());
        Assert.Equal(73.469, r.Modelos[1].Reacoes[CasoViga.CP].E, 2);
    }
    [Fact]
    public void RigidezSecanteEFlechaComFissuracao()
    {
        // apoio na ponta por padrão; Rsec pelo αR com (EI)sec = 0,4·Eci·Ic; flecha total = elástica × Ic/Ie × (1 + αf)
        var ent = new EntradaAnaliseViga { AlfaRE = 0.1, AlfaRD = 0.1, VigaCP = 25, VigaSC = 10 };
        var r = AnaliseViga.Rodar(Viga(), ent);
        Assert.Equal(0, r.ApoioE);
        Assert.Equal(600, r.Vao, 6);
        double eci = 5600 * Math.Sqrt(40) / 10;
        Assert.Equal(0.4 * eci * 20 * Math.Pow(60, 3) / 12, r.EIsec, 0);
        var semi = r.Modelos[1];
        Assert.Equal(3 * r.EIsec / (600 * (1 / 0.1 - 1)) / 100, semi.RsecE, 3);
        Assert.True(r.As > 0);
        Assert.NotEmpty(semi.FlechaTotal);
        double el = semi.Els.Max(p => p.Flecha), tot = semi.FlechaTotal.Max(p => p.Flecha);
        Assert.True(tot > el);
        Assert.Equal(el * r.Ic / semi.Ie * (1 + r.AlfaF), tot, 6);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DesenhoDaAnaliseTemModeloTabelasEDiagramas(bool semirrigido)
    {
        var ent = new EntradaAnaliseViga
        {
            Semirrigido = semirrigido, VigaCP = 9.9, LajeSC = { Valor = 6, VaoInfluencia = 5 },
            Pontuais = { new CargaConcentrada { X = 200, G = 20, Q = 10 } },
        };
        var v = Viga();
        var r = AnaliseViga.Rodar(v, ent);
        var d = DesenhoAnaliseViga.Gerar(r, ent, v);
        var layers = d.Contornos.Select(c => c.Layer).ToHashSet();
        foreach (var l in new[] { DesenhoAnaliseViga.LBarra, DesenhoAnaliseViga.LSuporte, DesenhoAnaliseViga.LCargas, DesenhoAnaliseViga.LSecao,
                                  DesenhoAnaliseViga.LCortante, DesenhoAnaliseViga.LFletor, DesenhoAnaliseViga.LDeslocada, DesenhoAnaliseViga.LDeslocadaTotal })
            Assert.Contains(l, layers);
        Assert.Equal(semirrigido, layers.Contains(DesenhoAnaliseViga.LSemi));
        Assert.Equal(new[] { "CARGA DA LAJE", "CARGA DA VIGA", "CARGAS PONTUAIS", "PARÂMETROS DA ANÁLISE", "MODELOS (ENVOLTÓRIA)" }, d.Tabelas.Select(t => t.Titulo));
        Assert.Equal(semirrigido ? 3 : 2, d.Tabelas[4].Linhas.Count);
        // os diagramas ficam abaixo das seções (nada do Vd sobe até elas)
        double fundoSecoes = d.Contornos.Where(c => c.Layer == DesenhoAnaliseViga.LSecao).Min(c => c.Vertices.Min(p => p.Y));
        double topoVd = d.Contornos.Where(c => c.Layer == DesenhoAnaliseViga.LCortante).Max(c => c.Vertices.Max(p => p.Y));
        Assert.True(topoVd < fundoSecoes);
        Assert.DoesNotContain(d.Textos, t => t.Texto == "-0");
    }
    [Fact]
    public void TabelasDoDesenhoVoltamComoEntrada()
    {
        // o que o desenho escreve (em tf/kgf, as unidades do escritório) é lido de volta igual — é por elas que o engenheiro digita
        var ent = new EntradaAnaliseViga
        {
            ApoioE = 5, ApoioD = 7.5, AlfaRE = 0.15, AlfaRD = 0.2, Rotulado = true, Semirrigido = true, FatorRigidezSecante = 0.5, Torcao = false,
            VigaCP = 9.9, VigaSC = 1.5, LajePP = { Valor = 5, VaoInfluencia = 5 }, LajeCP = { Valor = 2, VaoInfluencia = 4.5 }, LajeSC = { Valor = 6, VaoInfluencia = 5 },
            Pontuais = { new CargaConcentrada { X = 200, G = 20, Q = 10 }, new CargaConcentrada { X = 410, G = 7 } },
        };
        var v = Viga();
        var d = DesenhoAnaliseViga.Gerar(AnaliseViga.Rodar(v, ent), ent, v);
        var erros = new System.Collections.Generic.List<string>();
        var lida = TabelasAnaliseViga.Ler(d.Tabelas.Select(t => (t.Titulo, t.Linhas)), erros);
        Assert.Empty(erros);
        Assert.Equal(5, lida.ApoioE, 6); Assert.Equal(7.5, lida.ApoioD, 6);
        Assert.Equal(0.15, lida.AlfaRE, 6); Assert.Equal(0.2, lida.AlfaRD, 6);
        Assert.Equal(0.5, lida.FatorRigidezSecante, 6);
        Assert.False(lida.Torcao);
        Assert.Equal(9.9, lida.VigaCP, 2); Assert.Equal(1.5, lida.VigaSC, 2);
        Assert.Equal(5, lida.LajePP.Valor, 2); Assert.Equal(4.5, lida.LajeCP.VaoInfluencia, 6); Assert.Equal(6, lida.LajeSC.Valor, 2);
        Assert.Equal(2, lida.Pontuais.Count);
        Assert.Equal(20, lida.Pontuais[0].G, 2); Assert.Equal(10, lida.Pontuais[0].Q, 2); Assert.Equal(410, lida.Pontuais[1].X, 6);
    }

    [Fact]
    public void TabelasDigitadasEmOutraUnidadeEComErros()
    {
        var tabs = new[]
        {
            ("CARGA DA LAJE", new System.Collections.Generic.List<string[]> { new[] { "TIPO" }, new[] { "PP,laje", "500", "kgf/m²", "5", "m" }, new[] { "SC,laje", "3", "kN/m²", "4", "m" } }),
            ("CARGA DA VIGA", new System.Collections.Generic.List<string[]> { new[] { "TIPO" }, new[] { "CP,viga", "abc", "kN/m" } }),
            ("PARÂMETROS DA ANÁLISE", new System.Collections.Generic.List<string[]> { new[] { "P" }, new[] { TabelasAnaliseViga.PAlfaE, "10", "" } }),
        };
        var erros = new System.Collections.Generic.List<string>();
        var e = TabelasAnaliseViga.Ler(tabs, erros);
        Assert.Equal(500 * 0.00980665, e.LajePP.Valor, 4);
        Assert.Equal(12, e.LajeSC.Linear, 6);
        Assert.Equal(0.10, e.AlfaRE, 6);   // 10 % → 0,10
        Assert.Contains(erros, x => x.Contains("abc"));
    }
    // ---------------- etapa 4, parte 1: longitudinais pela envoltória (positiva, negativa, pele) ----------------

    private static (ValoresTemplate V, TipoDente[] Cat) V101()
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["Nome"] = "V101"; v["B"] = "19"; v["H"] = "150"; v["L"] = "602"; v["Fck"] = "30"; v["ExtE"] = "DG 75x25"; v["ExtD"] = "DG 75x25";
        v["Aba"] = TemplateVigaPreMoldada.AbaEsq; v["AbaLargura"] = "20"; v["AbaAltura"] = "23.5"; v["AbaAlturaPonta"] = "15"; v["AbaBase"] = "106.5";
        return (v, new[] { new TipoDente { Nome = "DG 75x25", Altura = 75, Comprimento = 25 } });
    }

    private static EntradaAnaliseViga CargasV101(double alfa = 0.2) => new EntradaAnaliseViga
    {
        AlfaRE = alfa, AlfaRD = alfa, VigaCP = 9.9,
        LajePP = { Valor = 5, VaoInfluencia = 5 }, LajeCP = { Valor = 2, VaoInfluencia = 5 }, LajeSC = { Valor = 6, VaoInfluencia = 5 },
    };

    [Fact]
    public void CalculoComAnaliseArmaNegativasNasPontas()
    {
        var (v, cat) = V101();
        var ent = CargasV101();
        var an = AnaliseViga.Rodar(v, ent, null, cat);
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, an);
        // esforços da envoltória
        Assert.Equal(an.MdMax, r.MdMax, 6);
        Assert.Equal(an.MdMin, r.MdMin, 6);
        Assert.True(r.MdMin < -10);
        Assert.Equal(an.VdMax, Math.Max(r.VdE, r.VdD), 6);
        // uma negativa em cada ponta, com área ≥ a necessária e comprimento além do fim do negativo + aℓ
        Assert.Equal(2, r.Negativas.Count);
        foreach (var ng in r.Negativas)
        {
            Assert.True(ng.N >= 2);
            Assert.True(ng.N * Math.PI * ng.Bitola * ng.Bitola / 400 >= ng.AsNec - 1e-9);
            var lado = r.DiagramaNegativo.Where(p => ng.Lado == "esquerda" ? p.X <= 301 : p.X > 301).ToList();
            double fimNeg = ng.Lado == "esquerda" ? lado.Max(p => p.X) : 602 - lado.Min(p => p.X);
            Assert.True(ng.Fim - ng.Ini >= fimNeg + r.Al - 2.5);
        }
        Assert.Contains(r.Verificacoes, x => x.Codigo == "K22");
        Assert.Contains(r.Memoria, m => m.Titulo.StartsWith("5b."));
        // a proposta leva as negativas, e o template as desenha como ARMADURA NEGATIVA
        var linhas = r.Proposta.Tabela("Longitudinais");
        Assert.Equal(2, linhas.Count(l => l[0] == TemplateVigaPreMoldada.FNegativa));
        var catAntes = TemplateVigaPreMoldada.CatalogoDentes;
        try
        {
            TemplateVigaPreMoldada.CatalogoDentes = cat.ToList();
            var des = new TemplateVigaPreMoldada().Gerar(r.Proposta, new DEB.Core.Configuracao.ConfiguracaoArmadura());
            Assert.Contains(des.Textos, t => t.Texto.Contains("ARMADURA NEGATIVA"));
        }
        finally { TemplateVigaPreMoldada.CatalogoDentes = catAntes; }
    }

    [Fact]
    public void DenteCalculadoTemAsvDeUmQuartoDoTirante()
    {
        // decisão do usuário (30/11/2026): estribos verticais do dente Asv = 0,25·As,tir (mínimo 0,15 %·b·h), conferidos em K42
        var (v, cat) = V101();
        var ent = CargasV101();
        var an = AnaliseViga.Rodar(v, ent, null, cat);
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, an);
        Assert.NotEmpty(r.DentesPropostos);
        double A(double phi) => Math.PI * phi * phi / 400;
        foreach (var t in r.DentesPropostos)
        {
            double asTir = t.TiranteQtd * A(t.TiranteBitola), asv = t.EstGerberQtd * 2 * A(t.EstGerberBitola);
            Assert.True(asv >= Math.Max(0.25 * asTir, 0.0015 * 19 * t.Altura) - 1e-9, $"Asv {asv} < 0,25·{asTir}");
        }
        Assert.Contains(r.Verificacoes, x => x.Codigo == "K42" && x.Situacao != DEB.Core.Normas.Verificacao.SituacaoVerificacao.NaoAtende);
        Assert.Contains(r.Memoria, m => m.Linhas.Any(l => l.Contains("Asv = 0,25·As,tir")));
    }

    [Fact]
    public void DenteTemBielasETirantesNoConcreto()
    {
        // D61 (30/11/2026): o concreto do dente pelo modelo de bielas e tirantes (biela AB, nós A, B e C), na memória e nas verificações
        var (v, cat) = V101();
        var ent = CargasV101();
        var an = AnaliseViga.Rodar(v, ent, null, cat);
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, an);
        foreach (var k in new[] { "K11", "K43", "K44", "K45", "K46" }) Assert.Contains(r.Verificacoes, x => x.Codigo == k);
        Assert.Contains(r.Memoria, m => m.Linhas.Any(l => l.StartsWith("Bielas e tirantes do dente")));
        var dump = Environment.GetEnvironmentVariable("ARM_DUMP_DENTE");
        if (!string.IsNullOrEmpty(dump))
            System.IO.File.WriteAllLines(dump, r.Memoria.SelectMany(m => m.Linhas).Where(l => l.Contains("ente") || l.StartsWith("Resist"))
                .Concat(r.Verificacoes.Where(x => x.Grupo.Contains("Dente")).Select(x => $"{x.Codigo} {x.Descricao}: {x.Valor} {x.Limite} {x.Situacao}")));
        // equilíbrio do nó A: T = Fd·cot θ + Hd e biela = Fd/sen θ; o banzo no limite do nó B
        var bt = BielasTirantesDente.Calcular(new BielasTirantesDente.Entrada
        {
            Fd = 300, Hd = 48, B = 19, AlturaDente = 75, CompDente = 25, AlturaViga = 150, DVig = 143, XApoio = 11.5, CompApoio = 10,
            YTirante = 5, XSuspIni = 28, XSuspFim = 60, Fcd = 3.0 / 1.4, Fck = 30, Fyd = 43.48,
        });
        Assert.Equal(300 / Math.Tan(bt.Theta1) + 48, bt.Tirante, 6);
        Assert.Equal(300 / Math.Sin(bt.Theta1), bt.Biela, 6);
        Assert.Equal(bt.Banzo, bt.C * 19 * bt.Fcd3, 3);
        Assert.True(bt.CabeBanzo);
    }

    [Fact]
    public void SegundoEstagioUsaAlturaTotalETemFaseTransitoria()
    {
        // D62 (30/11/2026): com capa, estribos e dente com a altura total (peça + capa) e toda a carga; fase transitória com a peça
        // sozinha (PP + capa fresca + laje)
        var (v, cat) = V101();
        var ent = CargasV101();
        var semCapa = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, AnaliseViga.Rodar(v, ent, null, cat));
        v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10";
        var an = AnaliseViga.Rodar(v, ent, null, cat);
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, an);
        Assert.True(r.VdTransE > 0 && r.VdTransE < r.VdE);
        Assert.Contains(r.Verificacoes, x => x.Codigo == "K47");
        Assert.Contains(r.Memoria, m => m.Linhas.Any(l => l.Contains("fase transitória, peça sozinha")));
        Assert.Contains(r.Memoria, m => m.Linhas.Any(l => l.StartsWith("2º estágio: d = d da peça")));
        // VRd2 com d + capa: maior que o da peça sem capa (mesma seção)
        Assert.True(r.VRd2 > semCapa.VRd2 + 1e-6);
        var dump = Environment.GetEnvironmentVariable("ARM_DUMP_DENTE");
        if (!string.IsNullOrEmpty(dump))
            System.IO.File.WriteAllLines(dump, r.Memoria.SelectMany(m => m.Linhas).Where(l => l.Contains("ente") || l.StartsWith("Resist") || l.Contains("D62"))
                .Concat(r.Verificacoes.Where(x => x.Grupo.Contains("Dente") || x.Codigo == "K5" || x.Codigo == "K47" || x.Codigo == "K6").Select(x => $"{x.Codigo} {x.Descricao}: {x.Valor} {x.Limite} {x.Situacao}")));
    }

    [Fact]
    public void SoRotuladoNaoTemNegativaENemSomaComASuperior()
    {
        var (v, cat) = V101();
        var ent = CargasV101();
        ent.Semirrigido = false;
        var an = AnaliseViga.Rodar(v, ent, null, cat);
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, an);
        Assert.Empty(r.Negativas);
        Assert.DoesNotContain(r.Proposta.Tabela("Longitudinais"), l => l[0] == TemplateVigaPreMoldada.FNegativa);
        // com o semirrígido, a superior do template continua a mesma (a negativa não é reforço dela)
        var ent2 = CargasV101();
        var r2 = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent2, v, cat), null, cat, AnaliseViga.Rodar(v, ent2, null, cat));
        string Sup(ResultadoCalculoViga x) => string.Join(";", x.Proposta.Tabela("Longitudinais").Where(l => l[0] == TemplateVigaPreMoldada.FSuperior).Select(l => l[1] + "x" + l[2]));
        Assert.Equal(Sup(r), Sup(r2));
    }

    [Fact]
    public void NaSecaoSuperioresNosCantosENegativasEntreElas()
    {
        var sup = new LinhaLongViga { Linha = 1, Funcao = TemplateVigaPreMoldada.FSuperior, Quantidade = 2, Bitola = 10 };
        var neg = new LinhaLongViga { Linha = 2, Funcao = TemplateVigaPreMoldada.FNegativa, Quantidade = 3, Bitola = 16 };
        var todas = new[] { sup, neg };
        var ps = TemplateVigaPreMoldada.PontosNaSecao(sup, 30, 70, 3, 3, 3, 6.3, todas);
        var pn = TemplateVigaPreMoldada.PontosNaSecao(neg, 30, 70, 3, 3, 3, 6.3, todas);
        Assert.Equal(2, ps.Count); Assert.Equal(3, pn.Count);
        Assert.True(pn.Min(p => p.X) > ps.Min(p => p.X) + 1e-6 && pn.Max(p => p.X) < ps.Max(p => p.X) - 1e-6);
        Assert.Empty(ps.Select(p => Math.Round(p.X, 3)).Intersect(pn.Select(p => Math.Round(p.X, 3))));
    }
    // ---------------- etapa 4, parte 2: aba de laje (consolo corrido) e suspensão na alma ----------------

    [Fact]
    public void AbaDeLajeComoConsoloCorridoESuspensaoNaAlma()
    {
        var (v, cat) = V101();
        var ent = CargasV101();
        var an = AnaliseViga.Rodar(v, ent, null, cat);
        var c = AnaliseViga.CargasParaCalculo(ent, v, cat);
        Assert.Equal(35, c.GAba, 6);   // (5 + 2) kN/m² × 5 m, uma aba
        Assert.Equal(30, c.QAba, 6);
        var r = CalculoViga.Calcular(v, c, null, cat, an);
        // Fd = 1,4·(35 + peso da aba) + 1,4·30; tirante e estribo da aba proposto
        double pesoAba = 20 * (23.5 + 15) / 2 / 1e4 * 25;
        Assert.Equal(1.4 * (35 + pesoAba) + 1.4 * 30, r.FdAba, 6);
        Assert.True(r.AsTirAba > 0 && r.AbaEstBitola >= 8 && r.AbaEstEsp > 0);
        Assert.True(Math.PI * r.AbaEstBitola * r.AbaEstBitola / 400 / r.AbaEstEsp * 100 >= r.AsTirAba - 1e-9);
        Assert.Contains(r.Verificacoes, x => x.Codigo == "K24" && x.Situacao == DEB.Core.Normas.Verificacao.SituacaoVerificacao.Ok);
        Assert.Equal(r.FdAba / 43.478, r.AsSuspAba, 1);
        Assert.Equal(r.AbaEstEsp, r.Proposta.Numero("AbaEstEsp"), 6);
    }

    [Fact]
    public void TorcaoDesligadaMantemAAbaESuspensao()
    {
        var (v, cat) = V101();
        var lig = CargasV101();
        var des = CargasV101(); des.Torcao = false;
        var rl = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(lig, v, cat), null, cat, AnaliseViga.Rodar(v, lig, null, cat));
        var rd = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(des, v, cat), null, cat, AnaliseViga.Rodar(v, des, null, cat));
        Assert.True(rl.TdMax > 0);
        Assert.Equal(0, rd.TdMax);
        Assert.True(rd.FdAba > 0 && rd.AsSuspAba > 0);
        // sem a torção os estribos da ponta pedem menos (ou o mesmo, pelo padrão)
        Assert.True(rd.EspPonta >= rl.EspPonta - 1e-9);
    }
    // ---------------- etapa 4, parte 4: consolo lateral para outra viga ----------------

    [Fact]
    public void ConsoloLateralParaOutraViga()
    {
        // viga 30 × 70 com uma aba curta (consolo de 40 cm) no meio, recebendo outra viga: 120 + 40 kN
        var v = Viga(x =>
        {
            x["B"] = "30"; x["H"] = "70"; x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "25"; x["AbaAltura"] = "40"; x["AbaBase"] = "30";
            x["AbaIni"] = "280"; x["AbaFim"] = "320";
        });
        var ent = new EntradaAnaliseViga { ApoioE = 15, ApoioD = 15, Pontuais = { new CargaConcentrada { X = 300, G = 120, Q = 40 } } };
        var an = AnaliseViga.Rodar(v, ent);
        var c = AnaliseViga.CargasParaCalculo(ent, v);
        var r = CalculoViga.Calcular(v, c, null, null, an);
        Assert.Equal(1.4 * 120 + 1.4 * 40, r.FdConsolo, 6);
        Assert.Equal(r.FdConsolo / 43.478, r.AsSuspConsolo, 1);
        Assert.True(r.AsTirConsolo > 0 && r.AbaEstBitola > 0);
        Assert.Contains(r.Verificacoes, x => x.Codigo == "K30");
        Assert.Contains(r.Memoria, m => m.Titulo.StartsWith("5d."));
        // a suspensão da carga indireta vai em estribos próprios (K31), sem adensar as zonas da viga toda
        Assert.Contains(r.Verificacoes, x => x.Codigo == "K31");
        // os estribos extras vão para o template e são desenhados no trecho do consolo
        Assert.True(r.ConsoloSuspQtd >= 2);
        Assert.Equal(r.ConsoloSuspQtd, r.Proposta.Inteiro("ConsoloSuspQtd"));
        var des = new TemplateVigaPreMoldada().Gerar(r.Proposta, new DEB.Core.Configuracao.ConfiguracaoArmadura());
        Assert.Contains(des.Textos, t => t.Texto.Contains("SUSPENSÃO DO CONSOLO"));
        var semConsolo = Viga(x => { x["B"] = "30"; x["H"] = "70"; });
        var r0 = CalculoViga.Calcular(semConsolo, AnaliseViga.CargasParaCalculo(ent, semConsolo), null, null, AnaliseViga.Rodar(semConsolo, ent));
        Assert.Equal(r0.ZonaPonta, r.ZonaPonta, 6);
    }
    // ---------------- etapa 4, parte 4: ligação viga–capa (cisalhamento na interface) ----------------

    [Fact]
    public void LigacaoComACapaPeloCisalhamentoNaInterface()
    {
        // caso montado (pedido do usuário): 20 × 60, L = 600, capa de 10 cm (2º estágio), apoios nas pontas; 2º estágio = CP + SC
        var v = Viga(x => { x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "10"; });
        var ent = new EntradaAnaliseViga
        {
            Semirrigido = false, VigaCP = 2, LajeCP = { Valor = 2, VaoInfluencia = 5 }, LajeSC = { Valor = 3, VaoInfluencia = 5 }, FckCapa = 25,
        };
        var an = AnaliseViga.Rodar(v, ent);
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v), null, null, an);
        // à mão: Md2 = 1,4·(2 + 10)·6²/8 + 1,4·15·6²/8 = 170,1 kN·m no meio; Fmd = Md2/(0,9·(d + capa)); τsd = Fmd/(av·b), av = 300, b = 20
        double md2 = 1.4 * 12 * 36 / 8 + 1.4 * 15 * 36 / 8;
        double fmd = md2 * 100 / (0.9 * (r.Inferior.D + 10));
        Assert.Equal(fmd / (300 * 20), r.TauSd, 4);
        Assert.Contains(r.Memoria, m => m.Titulo.StartsWith("11."));
        Assert.Contains(r.Verificacoes, x => x.Codigo == "K33" && x.Situacao == DEB.Core.Normas.Verificacao.SituacaoVerificacao.Ok);
        Assert.True(r.TauRd >= r.TauSd);
        // o fck da capa vai e volta pela tabela de parâmetros
        var d = DesenhoAnaliseViga.Gerar(an, ent, v);
        var lida = TabelasAnaliseViga.Ler(d.Tabelas.Select(t => (t.Titulo, t.Linhas)));
        Assert.Equal(25, lida.FckCapa, 6);
    }
    // ---------------- etapa 5: memória de cálculo no espaço reservado ----------------

    [Fact]
    public void MemoriaDeCalculoNoDesenho()
    {
        var (v, cat) = V101();
        var ent = CargasV101();
        var an = AnaliseViga.Rodar(v, ent, null, cat);
        var calc = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, an);
        var linhas = MemoriaAnaliseViga.Linhas(an, ent, calc, "V101");
        // passos da análise (A1 a A5), do dimensionamento (inclusive negativas, aba, dente) e o quadro de verificações
        foreach (var t in new[] { "A1.", "A2.", "A3.", "A4.", "A5.", "2.", "5b.", "5c.", "7.", "Verificações" })
            Assert.Contains(linhas, l => l.Titulo && l.Texto.StartsWith(t));
        Assert.Contains(linhas, l => l.Texto.Contains("K9 [OK]"));
        Assert.All(linhas, l => Assert.True(l.Texto.Length <= 172));
        // desenho próprio (o CAD põe abaixo da viga armada), do topo para baixo, na camada PCEB_MEMORIA, nas unidades da configuração
        var mem = DesenhoAnaliseViga.Memoria(an, ent, calc, v).Textos;
        Assert.True(mem.Count > 40);
        Assert.All(mem, t => Assert.Equal(DesenhoAnaliseViga.LMemoria, t.Layer));
        Assert.True(mem.Max(t => t.Y) <= 0);
        Assert.Contains(mem, t => t.Texto.Contains(" tf"));
        // o desenho da análise não leva mais a memória
        Assert.DoesNotContain(DesenhoAnaliseViga.Gerar(an, ent, v, null, cat, 50, 2.0, calc).Textos, t => t.Layer == DesenhoAnaliseViga.LMemoria);
    }
}
