using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Seção do 2º estágio pelo croqui do engenheiro (D70): nervura b,2ºestágio × h,laje sobre o topo da peça, entre as pontas das lajes, e a
/// mesa (capa) b1 + b,2ºestágio + b2 com e,laje acima da laje. Com os campos novos vazios, tudo como antes (D63).
/// </summary>
[Collection("Pilar")]
public class VigaSegundoEstagioSecaoTests
{
    private static ValoresTemplate Valores(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "40"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        v["Longitudinais"] = "Inferior|3|16|1|0|0||;Superior|2|10|1|0|0||";
        v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "5";
        ajustar?.Invoke(v);
        return v;
    }

    /// <summary>O caso do croqui: h,laje 20, e,laje 5, b1 30 (esquerda), b2 45 (direita).</summary>
    private static void Croqui(ValoresTemplate v)
    {
        v[TemplateVigaPreMoldada.ParHLaje] = "20"; v[TemplateVigaPreMoldada.ParMesaE] = "30"; v[TemplateVigaPreMoldada.ParMesaD] = "45";
    }

    private static CapaViga Capa(ValoresTemplate v)
    {
        var avisos = new List<string>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        return TemplateVigaPreMoldada.LerCapa(v, b, L, e, d, TemplateVigaPreMoldada.LerAba(v, h, L, e, d, avisos), TemplateVigaPreMoldada.LerRessalto(v, b, h, avisos));
    }

    private static double Altura(BarraTemplate b) => b.Vertices.Max(p => p.Y) - b.Vertices.Min(p => p.Y);

    [Fact]
    public void CamposVaziosDeixamTudoComoAntes()
    {
        // sem h,laje e sem mesas digitadas: a capa de antes (altura = e,laje, base na alma, sem mesa numa viga sem laje lateral)
        var v = Valores();
        Assert.Equal(5, TemplateVigaPreMoldada.Capa(v), 9);
        Assert.Equal(0, TemplateVigaPreMoldada.AlturaLaje(v), 9);
        Assert.Null(TemplateVigaPreMoldada.MesaDigitada(v, true));
        var c = Capa(v);
        Assert.False(c.ComNervura);
        Assert.Equal(5, c.Espessura, 9);
        Assert.Equal(40, c.Bf, 9);
        Assert.Equal("retangular", c.Forma);
        Assert.Single(c.Camadas());
        Assert.Empty(c.Avisos);
        // b,2ºestágio sem h,laje: ignorado, com aviso
        var cb = Capa(Valores(x => x[TemplateVigaPreMoldada.ParBNervura] = "30"));
        Assert.False(cb.ComNervura);
        Assert.Equal(40, cb.Bf, 9);
        Assert.Contains(cb.Avisos, a => a.Contains("ignorado"));
    }

    [Fact]
    public void GeometriaDoCroqui()
    {
        // B = 40, b,2ºestágio vazio (= o topo da peça, 40), h,laje 20, e,laje 5, b1 30, b2 45
        var v = Valores(Croqui);
        Assert.Equal(25, TemplateVigaPreMoldada.Capa(v), 9);   // altura do 2º estágio = h,laje + e,laje
        var c = Capa(v);
        Assert.True(c.ComNervura);
        Assert.Equal(25, c.Altura, 9);
        Assert.Equal(20, c.HLaje, 9);
        Assert.Equal(5, c.Espessura, 9);
        Assert.Equal(40, c.BNervura, 9);
        Assert.Equal(0, c.XNervIni, 9);
        Assert.Equal(40, c.XNervFim, 9);
        Assert.Equal(30, c.B1E, 9);
        Assert.Equal(45, c.B1D, 9);
        Assert.Equal(30 + 40 + 45, c.Bf, 9);
        Assert.Equal(-30, c.XIni, 9);
        Assert.Equal(85, c.XFim, 9);
        Assert.Equal(30, c.ForaE, 9);
        Assert.Equal(45, c.ForaD, 9);
        Assert.Equal("T", c.Forma);
        Assert.Equal(40, c.LarguraContato, 9);
        // camadas: a nervura 40 × 20 e a mesa 115 × 5
        Assert.Equal(new[] { (20.0, 40.0), (5.0, 115.0) }, c.Camadas());
        // contorno (aberto) com o topo da peça em y = 0: nervura, mesa, nervura
        var p = c.Contorno(0, 0);
        Assert.Equal(new (double, double)[] { (0, 0), (0, 20), (-30, 20), (-30, 25), (85, 25), (85, 20), (40, 20), (40, 0) }, p);
        // memória: as cinco medidas
        string m = c.Memoria();
        Assert.Contains("nervura b,2ºestágio = 40 cm (o topo da peça) × h,laje = 20 cm", m);
        Assert.Contains("e,laje = 5 cm", m);
        Assert.Contains("bf = b,2ºestágio + b1,esq + b1,dir = 40 + 30 + 45 = 115 cm (seção T)", m);
        Assert.Contains("hf = 5 cm", m);
    }

    [Fact]
    public void NervuraDigitadaCentradaNoTopo()
    {
        // b,2ºestágio 30 numa peça de 40: centrada (5 cm de cada lado), b1 e b2 a partir das faces dela
        var c = Capa(Valores(x => { Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = "30"; }));
        Assert.Equal(5, c.XNervIni, 9);
        Assert.Equal(35, c.XNervFim, 9);
        Assert.Equal(30, c.BNervura, 9);
        Assert.Equal(-25, c.XIni, 9);
        Assert.Equal(80, c.XFim, 9);
        Assert.Equal(105, c.Bf, 9);
        Assert.Equal(30, c.LarguraContato, 9);
        // 30 < 40 − 2·2,5: o estribo da peça não cabe — a nervura leva o estribo dela (D70, 03/12/2026), sem o aviso de antes
        Assert.DoesNotContain(c.Avisos, a => a.Contains("mais estreita que os estribos"));
        Assert.NotNull(TemplateVigaPreMoldada.EstriboNervura(Valores(x => { Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = "30"; })));
        // a nervura mais larga que o topo: conferir
        var cl = Capa(Valores(x => { Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = "50"; }));
        Assert.Equal(-5, cl.XNervIni, 9);
        Assert.Equal(40, cl.LarguraContato, 9);
        Assert.Contains(cl.Avisos, a => a.Contains("mais larga que o topo"));
        Assert.Equal((-5.0, 0.0), cl.Contorno(0, 0)[1]);   // o fundo do trecho de fora aparece: (0, 0) → (−5, 0)
    }

    [Fact]
    public void MesasVaziasPelaNormaEZeroSemMesa()
    {
        // vazio = automático: com a nervura (viga sem aba nem ressalto) há laje dos dois lados, b1 = 0,10·a (a = 577 cm, sem b2 da norma)
        var c = Capa(Valores(x => x[TemplateVigaPreMoldada.ParHLaje] = "20"));
        Assert.True(c.LajeEsq && c.LajeDir);
        Assert.Equal(57.7, c.B1E, 9);
        Assert.Equal(57.7, c.B1D, 9);
        Assert.Equal(40 + 2 * 57.7, c.Bf, 9);
        // 0 digitado = sem mesa desse lado (L); a distância à viga vizinha (b2 da norma) limita a automática
        var cl = Capa(Valores(x => { x[TemplateVigaPreMoldada.ParHLaje] = "20"; x[TemplateVigaPreMoldada.ParMesaE] = "0"; x["SegEstagioB2D"] = "60"; }));
        Assert.Equal(0, cl.B1E, 9);
        Assert.Equal(30, cl.B1D, 9);
        Assert.Equal("L", cl.Forma);
        Assert.Empty(cl.Avisos);
    }

    [Fact]
    public void MesaAcimaDaNormaPedeConferir()
    {
        // b2 (mesa à direita) 45 > 0,5·60 = 30: vale a digitada, com aviso e K51 "conferir" (sem bloquear)
        var v = Valores(x => { Croqui(x); x["SegEstagioB2D"] = "60"; });
        var c = Capa(v);
        Assert.Equal(45, c.B1D, 9);
        Assert.Equal(30, c.B1NormaD, 9);
        Assert.Contains(c.Avisos, a => a.Contains("direita (45 cm) passa do limite"));
        Assert.Contains("passa do limite da norma", c.Memoria());
        var r = CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 });
        var k = r.Verificacoes.Single(x => x.Codigo == "K51");
        Assert.Equal(SituacaoVerificacao.Conferir, k.Situacao);
        Assert.Contains(r.Avisos, a => a.Contains("passa do limite"));
        // dentro do limite: K51 ok
        var rOk = CalculoViga.Calcular(Valores(Croqui), new CargasViga { G = 15, Q = 8 });
        Assert.Equal(SituacaoVerificacao.Ok, rOk.Verificacoes.Single(x => x.Codigo == "K51").Situacao);
        // sem mesa digitada, sem K51 (as referências de antes não mudam)
        Assert.DoesNotContain(CalculoViga.Calcular(Valores(), new CargasViga { G = 15, Q = 8 }).Verificacoes, x => x.Codigo == "K51");
    }

    [Fact]
    public void SecaoCompostaDoConcretoArmadoConferidaAMao()
    {
        // peça 40 × 60 + nervura 30 × 20 + mesa 105 × 5:
        // A = 2400 + 600 + 525 = 3525 cm²; S = 2400·30 + 600·70 + 525·82,5 = 157312,5 → yc = 44,6277 cm do fundo
        // I = 40·60³/12 + 2400·(30 − yc)² + 30·20³/12 + 600·(70 − yc)² + 105·5³/12 + 525·(82,5 − yc)² = 2393886,3 cm⁴
        var c = Capa(Valores(x => { Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = "30"; }));
        var s = new ConcretoArmadoSecao(SecaoViga.Retangulo(40, 60), c.Camadas());
        Assert.Equal(85, s.H, 9);
        Assert.False(s.Retangular);
        Assert.Equal(40, s.Largura(30), 9);
        Assert.Equal(30, s.Largura(70), 9);
        Assert.Equal(105, s.Largura(83), 9);
        var (area, _) = s.Faixa(0, 85);
        Assert.Equal(3525, area, 6);
        var (i, zg) = s.BrutaPerfil();
        double yc = 157312.5 / 3525;
        Assert.Equal(44.6276596, zg, 5);
        Assert.Equal(yc, zg, 6);
        Assert.Equal(720000 + 2400 * Math.Pow(30 - yc, 2) + 20000 + 600 * Math.Pow(70 - yc, 2) + 1093.75 + 525 * Math.Pow(82.5 - yc, 2), i, 3);
        Assert.Equal(2393886.3, i, 1);
        // uma camada só = o construtor de antes
        var s1 = new ConcretoArmadoSecao(SecaoViga.Retangulo(40, 60), new[] { (5.0, 40.0) });
        Assert.True(s1.Retangular);
        Assert.Equal(65, s1.H, 9);
    }

    [Fact]
    public void SecaoCompostaDaProtensaoConferidaAMao()
    {
        // a mesma seção com o 2º estágio homogeneizado por nL = 0,8: A = 2400 + 0,8·(600 + 525) = 3300 cm²;
        // S = 72000 + 0,8·(42000 + 43312,5) = 140250 → yc = 42,5 cm; I = 720000 + 2400·12,5² + 0,8·(20000 + 600·27,5² + 1093,75 + 525·40²) = 2146875 cm⁴
        var s = new PerfilLarguras(new List<(double Y, double B)> { (0, 40), (60, 40) }, 200);
        var c = SecaoComposta.Com(s, 105, 5, 0.8, 30, 20);
        Assert.Equal(3300, c.A, 6);
        Assert.Equal(42.5, c.Yc, 6);
        Assert.Equal(2146875, c.I, 3);
        Assert.Equal(85, c.H, 9);
        Assert.Equal(60, c.HPeca, 9);
        Assert.Equal(2146875 / (85 - 42.5), c.WsL, 6);
        Assert.Equal(2146875 / (60 - 42.5), c.WsB, 6);
        Assert.Equal(30, c.LarguraSegundoEstagio(70), 9);
        Assert.Equal(105, c.LarguraSegundoEstagio(82), 9);
        Assert.Equal(0, c.LarguraSegundoEstagio(30), 9);
        // sem nervura: o de antes
        var c0 = SecaoComposta.Com(s, 105, 5, 0.8);
        var c1 = SecaoComposta.Com(s, 105, 5, 0.8, 0, 0);
        Assert.Equal(c0.I, c1.I, 9);
        Assert.Equal(c0.H, c1.H, 9);
        Assert.Equal(105, c0.LarguraSegundoEstagio(62), 9);
    }

    [Fact]
    public void PesoInterfaceEMemoriaDoCalculo()
    {
        // peso do 2º estágio sobre a viga: b,2ºestágio × (h,laje + e,laje) × γ = 0,30 × 0,25 × 25 = 1,875 kN/m
        var v = Valores(x => { Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = "30"; });
        var r = CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 });
        Assert.Equal(25, r.Capa, 9);
        Assert.Equal(0.30 * 0.25 * 25, r.GCapa, 9);
        Assert.Equal(105, r.LarguraCapa, 9);
        var mem = r.Memoria.SelectMany(m => m.Linhas).ToList();
        Assert.Contains(mem, l => l.Contains("b,2ºestágio × (h,laje + e,laje) = 0,30 × (0,20 + 0,05) m"));
        Assert.Contains(mem, l => l.Contains("hf = 5 cm, seção T, sobre a nervura b,2ºestágio = 30 cm × h,laje = 20 cm"));
        // interface = o contato da nervura com o topo (30 cm, não a largura da peça)
        Assert.Contains(mem, l => l.Contains("b = 30 cm (contato da nervura"));
        // sem a nervura: a capa na largura do topo (0,40 × 0,05 × 25 = 0,5 kN/m) e a interface na peça
        var r0 = CalculoViga.Calcular(Valores(), new CargasViga { G = 15, Q = 8 });
        Assert.Equal(0.40 * 0.05 * 25, r0.GCapa, 9);
        Assert.Contains(r0.Memoria.SelectMany(m => m.Linhas), l => l.Contains("b = 40 cm →"));
        // a mesa entra na flexão: d com o 2º estágio inteiro e momento resistente maior que o da capa de 5 cm sem laje
        Assert.True(r.MRd > r0.MRd, $"MRd nervura = {r.MRd}, sem = {r0.MRd}");
    }

    [Fact]
    public void EstribosSobemAteOTopoDoSegundoEstagio()
    {
        // topo = h + h,laje + e,laje − cobrimento (o estribo fechado: + 20 cm em relação à capa de 5 cm sem laje)
        var v = Valores(Croqui);
        Assert.Equal(60 + 25 - v.Numero("CobTopo"), TemplateVigaPreMoldada.TopoEstribo(v, 60), 9);
        Assert.Equal(60 + 25 - v.Numero("CobTopo"), TemplateVigaPreMoldada.TopoTransversal(v, 60), 9);
        var cfg = new ConfiguracaoArmadura();
        var com = new TemplateVigaPreMoldada().Gerar(v, cfg);
        var sem = new TemplateVigaPreMoldada().Gerar(Valores(), cfg);
        Assert.Equal(Altura(sem.Barras.Single(b => b.Nome == "estribo")) + 20, Altura(com.Barras.Single(b => b.Nome == "estribo")), 6);
    }

    [Fact]
    public void FolhaDesenhaNervuraEMesaComAsCotas()
    {
        var r = new TemplateVigaPreMoldada().Gerar(Valores(x => { Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = "30"; }), new ConfiguracaoArmadura());
        // o contorno do 2º estágio (8 vértices: nervura + mesa) e as cotas com os nomes do croqui
        Assert.Contains(r.Contornos, k => k.Layer == "ARM-FURO-OCULTO" && k.Vertices.Count == 8);
        var textos = r.Cotas.Select(k => k.Texto).ToList();
        foreach (var t in new[] { "20", "5", "b1 = 30", "b2 = 45", "bf = 105" })
            Assert.Contains(t, textos);
        Assert.Contains(r.Textos, t => t.Texto == "h,laje");
        Assert.Contains(r.Textos, t => t.Texto == "e,laje");
    }

    // ------------------------------------------------------------------ D70, 03/12/2026: estribo da nervura e mesa automática

    private static ValoresTemplate Estreita(Action<ValoresTemplate> ajustar = null) => Valores(x =>
    {
        Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = "30"; ajustar?.Invoke(x);
    });

    [Fact]
    public void NervuraEstreitaLevaEstriboProprio()
    {
        // peça 40 × 60, cobrimentos 2,5: o estribo da peça tem 35 cm; nervura de 30 centrada (5 a 35) → estribo dela 25 cm, de 7,5 a 32,5
        var v = Estreita();
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo");
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        Assert.NotNull(en);
        Assert.Equal(30, en.BNervura, 9);
        Assert.Equal(35, en.LarguraPeca, 9);
        Assert.Equal(7.5, en.X0, 9);
        Assert.Equal(25, en.Largura, 9);
        Assert.Equal(cobF, en.Y0, 9);                     // desce até o fundo da peça (critério do estribo do ressalto)
        Assert.Equal(60 + 25 - cobT, en.Y1, 9);           // sobe até o topo do 2º estágio
        Assert.Equal(v.Numero("EstBitola"), en.Bitola, 9);
        // o estribo da peça (e a transversal do dente/abertura) fecha no topo da peça, como numa viga sem 2º estágio
        Assert.Equal(0, TemplateVigaPreMoldada.CapaDosEstribos(v), 9);
        Assert.Equal(60 - cobT, TemplateVigaPreMoldada.TopoEstribo(v, 60), 9);
        Assert.Equal(60 - cobT, TemplateVigaPreMoldada.TopoTransversal(v, 60), 9);
        // nervura com a largura da peça (vazio = o topo), ou até b − 2·cobrimento: o estribo da peça sobe, como antes
        foreach (var bn in new[] { "", "35", "40" })
        {
            var w = Valores(x => { Croqui(x); x[TemplateVigaPreMoldada.ParBNervura] = bn; });
            Assert.Null(TemplateVigaPreMoldada.EstriboNervura(w));
            Assert.Equal(25, TemplateVigaPreMoldada.CapaDosEstribos(w), 9);
            Assert.Equal(60 + 25 - cobT, TemplateVigaPreMoldada.TopoEstribo(w, 60), 9);
        }
        // sem h,laje não há nervura (b,2ºestágio ignorado); seção poligonal: também (D70, item 4 de 03/12/2026; ver SecaoIComNervuraEstreita)
        Assert.Null(TemplateVigaPreMoldada.EstriboNervura(Valores(x => x[TemplateVigaPreMoldada.ParBNervura] = "30")));
        Assert.NotNull(TemplateVigaPreMoldada.EstriboNervura(Estreita(x => { x["SecaoForma"] = TemplateVigaPreMoldada.SecaoI; x["SecaoParametros"] = ""; })));
    }

    [Fact]
    public void FolhaTemOEstriboDaNervuraNaRelacaoNasFaixasENaSecao()
    {
        var cfg = new ConfiguracaoArmadura();
        var v = Estreita();
        var r = new TemplateVigaPreMoldada().Gerar(v, cfg);
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        // forma do estribo da nervura na relação (25 × 80 externos) e a do estribo da peça sem subir no 2º estágio (= a viga sem 2º estágio)
        var fn = r.Barras.Single(b => b.Nome == TemplateVigaPreMoldada.BarraEstriboNervura);
        Assert.True(fn.Estribo);
        Assert.Equal(en.Altura, Altura(fn), 6);
        Assert.Equal(en.Largura, fn.Vertices.Max(p => p.X) - fn.Vertices.Min(p => p.X), 6);
        var semCapa = new TemplateVigaPreMoldada().Gerar(Valores(x => x["SegEstagio"] = "Não"), cfg);
        Assert.Equal(Altura(semCapa.Barras.Single(b => b.Nome == "estribo")), Altura(r.Barras.Single(b => b.Nome == "estribo")), 6);
        // faixas: uma por zona dos estribos da peça, com os mesmos trechos e espaçamentos (a relação conta por elas)
        var fe = r.Faixas.Where(f => f.Barra == "estribo" && f.Tipo == TipoFaixa.Ortogonal).OrderBy(f => f.P1.X).ToList();
        var fnv = r.Faixas.Where(f => f.Barra == TemplateVigaPreMoldada.BarraEstriboNervura && f.Tipo == TipoFaixa.Ortogonal).OrderBy(f => f.P1.X).ToList();
        Assert.NotEmpty(fnv);
        Assert.Equal(fe.Select(f => (f.P1.X, f.P2.X, f.Espacamento)), fnv.Select(f => (f.P1.X, f.P2.X, f.Espacamento)));
        Assert.All(fnv, f => Assert.Equal(1, f.Repeticoes));
        // na seção de armadura: a indicação do estribo da nervura; na elevação, o rótulo da faixa dele
        Assert.Contains(r.Faixas, f => f.Barra == TemplateVigaPreMoldada.BarraEstriboNervura && f.Tipo == TipoFaixa.Indicacao);
        Assert.Contains(r.Textos, t => t.Texto.Contains("ESTRIBO DA NERVURA"));
        // sem a nervura estreita, nada disso
        var larga = new TemplateVigaPreMoldada().Gerar(Valores(Croqui), cfg);
        Assert.DoesNotContain(larga.Barras, b => b.Nome == TemplateVigaPreMoldada.BarraEstriboNervura);
        Assert.DoesNotContain(larga.Faixas, f => f.Barra == TemplateVigaPreMoldada.BarraEstriboNervura);
    }

    [Fact]
    public void Modelo3DTemOEstriboDaNervura()
    {
        var v = Estreita();
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        var bars = DEB.Core.Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout.Compute(v, new ConfiguracaoArmadura(), 0, 0);
        var est = bars.Where(b => b.Role == DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D.BarRole.Stirrup).SelectMany(b => b.Instances()).ToList();
        double Cm(double pes) => pes * 30.48;
        var altos = est.Where(p => Cm(p.Max(q => q.C)) > 60).ToList();          // os que sobem no 2º estágio: só os da nervura
        var baixos = est.Where(p => Cm(p.Max(q => q.C)) < 60).ToList();         // os da peça, fechados no topo dela
        Assert.NotEmpty(altos);
        Assert.Equal(altos.Count, baixos.Count);                                // um da nervura por estribo da peça
        double t = v.Numero("EstBitola") / 10;
        Assert.All(altos, p =>
        {
            Assert.Equal(en.X0 + t / 2, Cm(p.Min(q => q.B)), 3);
            Assert.Equal(en.X0 + en.Largura - t / 2, Cm(p.Max(q => q.B)), 3);
            Assert.Equal(en.Y0 + t / 2, Cm(p.Min(q => q.C)), 3);
            Assert.Equal(en.Y1 - t / 2, Cm(p.Max(q => q.C)), 3);
        });
    }

    [Fact]
    public void CortanteSomaOEstriboDaNervuraSoNaSecaoComposta()
    {
        // carga alta: na ponta, peça + nervura somam 4 ramos na fase final; a peça sozinha atende à fase transitória
        var v = Estreita();
        var r = CalculoViga.Calcular(v, new CargasViga { G = 60, Q = 30 });
        var k6 = r.Verificacoes.Single(x => x.Codigo == "K6");
        Assert.Equal(SituacaoVerificacao.Ok, k6.Situacao);
        Assert.Contains("peça 2 + nervura 2 ramos", k6.Valor);
        var mem = r.Memoria.SelectMany(m => m.Linhas).ToList();
        Assert.Contains(mem, l => l.StartsWith("Estribo da nervura: b,2ºestágio = 30 cm < b − 2·cobrimento = 35 cm"));
        Assert.Contains(mem, l => l.Contains("Asw/s = (2 + 2)·A(ø)/s") && l.Contains("conta só o estribo da peça, 2·A(ø)/s"));
        Assert.Contains(mem, l => l.Contains("cortante pela seção inteira: d com o 2º estágio todo, h,laje 20 + e,laje 5 cm"));
        // VRd3 = Vc + (2 + 2)·A(ø)/s·0,9·d·fywd, d com o 2º estágio inteiro (d da peça + 25): o Asw/s de dentro do VRd3 é o de 4 ramos da memória
        double d = r.Inferior.D + 25, fywd = 500 / 1.15 / 10;
        double aswP = (r.VRd3Ponta - r.Vc) / (0.9 * d * fywd);
        Assert.Contains(mem, l => l.StartsWith("Na ponta: fase final") && l.Contains($"(2 + 2)·A(ø)/s = {Fmt.Virgula(aswP * 100, "0.00")} cm²/m"));
        // interface viga–capa: quem atravessa é o estribo da nervura (2 ramos)
        Assert.Contains(mem, l => l.Contains("estribos da nervura ø") && l.Contains("(2 ramos,") && l.Contains("não atravessa a interface"));
        // a mesma viga com a nervura larga: o estribo da peça sobe e conta sozinho (a memória de antes)
        var r0 = CalculoViga.Calcular(Valores(Croqui), new CargasViga { G = 60, Q = 30 });
        Assert.DoesNotContain(r0.Memoria.SelectMany(m => m.Linhas), l => l.StartsWith("Estribo da nervura"));
        Assert.DoesNotContain("nervura", r0.Verificacoes.Single(x => x.Codigo == "K6").Valor);
        double asw0 = (r0.VRd3Ponta - r0.Vc) / (0.9 * (r0.Inferior.D + 25) * fywd);
        Assert.Contains(r0.Memoria.SelectMany(m => m.Linhas), l => l.StartsWith("Na ponta: Asw/s") && l.Contains("As,sw = 2·A(ø)/s = ") && l.Contains($"= {Fmt.Virgula(asw0 * 100, "0.00")} cm²/m"));
    }

    [Fact]
    public void MesaAutomaticaSoDoLadoDaLajeComAbaOuRessalto()
    {
        // com aba de laje à direita (L) e h,laje > 0: a mesa automática só do lado da aba; sem aba nem ressalto, dos dois lados
        var cAba = Capa(Valores(x =>
        {
            x[TemplateVigaPreMoldada.ParHLaje] = "20"; x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "15"; x["AbaAltura"] = "20";
        }));
        Assert.True(cAba.ComNervura);
        Assert.False(cAba.LajeEsq);
        Assert.True(cAba.LajeDir);
        Assert.Equal(0, cAba.B1E, 9);
        Assert.Equal(57.7, cAba.B1D, 9);
        Assert.Equal("L", cAba.Forma);
        Assert.Contains("laje só do lado direito", cAba.Memoria());
        // ressalto à esquerda: a laje fica do lado direito (o oposto da face em que ele está rente)
        var cRess = Capa(Valores(x => { x[TemplateVigaPreMoldada.ParHLaje] = "20"; x["Ressalto"] = TemplateVigaPreMoldada.RessaltoEsq; }));
        Assert.False(cRess.LajeEsq);
        Assert.True(cRess.LajeDir);
        Assert.Equal(0, cRess.B1E, 9);
        Assert.True(cRess.B1D > 0);
        // sem aba nem ressalto: dos dois lados
        var cLivre = Capa(Valores(x => x[TemplateVigaPreMoldada.ParHLaje] = "20"));
        Assert.True(cLivre.LajeEsq && cLivre.LajeDir);
        Assert.Equal("T", cLivre.Forma);
        // mesa digitada vale como digitada, também do lado sem laje (com o aviso de conferir)
        var cDig = Capa(Valores(x =>
        {
            x[TemplateVigaPreMoldada.ParHLaje] = "20"; x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "15"; x["AbaAltura"] = "20";
            x[TemplateVigaPreMoldada.ParMesaE] = "30";
        }));
        Assert.Equal(30, cDig.B1E, 9);
        Assert.Contains(cDig.Avisos, a => a.Contains("à esquerda fica num lado sem laje (a aba de laje ou o ressalto estão do outro lado)"));
        // sem h,laje com aba: a regra de antes (só o lado da aba)
        var cAntes = Capa(Valores(x => { x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "15"; x["AbaAltura"] = "20"; }));
        Assert.False(cAntes.LajeEsq);
        Assert.True(cAntes.LajeDir);
    }

    // ------------------------------------------------------------------ D70, decisões do engenheiro de 03/12/2026 (itens 2 a 5)

    private static double Cm(double pes) => pes * 30.48;
    private static double AreaBarra(double phiMm) => Math.PI * phiMm * phiMm / 400;

    [Fact]
    public void ParametrosDoEstriboDaNervuraVaziosSaoOsDaPeca()
    {
        // padrão vazio: a bitola e as posições do estribo da peça (o comportamento de antes) e o vazio passa na validação dos parâmetros
        var v = Estreita();
        Assert.Equal("", v[TemplateVigaPreMoldada.ParNervEstBitola]);
        Assert.Equal("", v[TemplateVigaPreMoldada.ParNervEstEsp]);
        Assert.Empty(CatalogoTemplates.Validar(new TemplateVigaPreMoldada(), v));
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        Assert.False(en.BitolaPropria);
        Assert.Equal(v.Numero("EstBitola"), en.Bitola, 9);
        Assert.Equal(0, en.Espacamento, 9);
        // digitado fora dos limites: a validação de sempre
        Assert.NotEmpty(CatalogoTemplates.Validar(new TemplateVigaPreMoldada(), Estreita(x => x[TemplateVigaPreMoldada.ParNervEstBitola] = "3")));
    }

    [Fact]
    public void EstriboDaNervuraComBitolaEEspacamentoProprios()
    {
        var cfg = new ConfiguracaoArmadura();
        var v = Estreita(x => { x[TemplateVigaPreMoldada.ParNervEstBitola] = "8"; x[TemplateVigaPreMoldada.ParNervEstEsp] = "12.5"; });
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        Assert.True(en.BitolaPropria);
        Assert.Equal(8, en.Bitola, 9);
        Assert.Equal(12.5, en.Espacamento, 9);
        // relação e faixas: a barra da nervura com ø8 e uma faixa só, c/12,5, do começo da 1ª zona ao fim da última
        var r = new TemplateVigaPreMoldada().Gerar(v, cfg);
        var fn = r.Barras.Single(b => b.Nome == TemplateVigaPreMoldada.BarraEstriboNervura);
        Assert.Equal(8, fn.Bitola, 9);
        Assert.Equal(6.3, r.Barras.Single(b => b.Nome == "estribo").Bitola, 9);
        var faixas = r.Faixas.Where(f => f.Barra == TemplateVigaPreMoldada.BarraEstriboNervura && f.Tipo == TipoFaixa.Ortogonal).ToList();
        var fe = r.Faixas.Where(f => f.Barra == "estribo" && f.Tipo == TipoFaixa.Ortogonal).ToList();
        var f1 = Assert.Single(faixas);
        Assert.Equal(12.5, f1.Espacamento, 9);
        Assert.Equal(fe.Min(f => f.P1.X), f1.P1.X, 6);
        Assert.Equal(fe.Max(f => f.P2.X), f1.P2.X, 6);
        // 3D: os estribos da nervura com ø8, no espaçamento próprio
        var est = DEB.Core.Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout.Compute(v, cfg, 0, 0)
            .Where(b => b.Role == DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D.BarRole.Stirrup && Math.Abs(b.DiameterMm - 8) < 1e-9).ToList();
        Assert.NotEmpty(est);
        Assert.All(est, b => Assert.True(b.Count == 1 || Math.Abs(Cm(b.Spacing) - 12.5) < 1e-3));
        // só a bitola própria: nas posições do estribo da peça
        var vb = Estreita(x => x[TemplateVigaPreMoldada.ParNervEstBitola] = "8");
        var rb = new TemplateVigaPreMoldada().Gerar(vb, cfg);
        var fnb = rb.Faixas.Where(f => f.Barra == TemplateVigaPreMoldada.BarraEstriboNervura && f.Tipo == TipoFaixa.Ortogonal).OrderBy(f => f.P1.X).ToList();
        Assert.Equal(fe.OrderBy(f => f.P1.X).Select(f => (f.P1.X, f.P2.X, f.Espacamento)), fnb.Select(f => (f.P1.X, f.P2.X, f.Espacamento)));
        Assert.Equal(8, rb.Barras.Single(b => b.Nome == TemplateVigaPreMoldada.BarraEstriboNervura).Bitola, 9);
    }

    [Fact]
    public void CortanteEInterfaceUsamOEstriboProprioDaNervura()
    {
        var v = Estreita(x => { x[TemplateVigaPreMoldada.ParNervEstBitola] = "8"; x[TemplateVigaPreMoldada.ParNervEstEsp] = "12.5"; });
        var r = CalculoViga.Calcular(v, new CargasViga { G = 60, Q = 30 });
        var mem = r.Memoria.SelectMany(m => m.Linhas).ToList();
        Assert.Contains(mem, l => l.StartsWith("Estribo da nervura:") && l.Contains("bitola própria øn = 8 e espaçamento próprio sn = 12,5 cm"));
        Assert.Contains(mem, l => l.Contains("Asw/s = 2·A(ø)/s + 2·A(øn)/sn"));
        // VRd3 da ponta = Vc + (2·A(ø)/s + 2·A(ø8)/12,5)·0,9·d·fywd: a nervura entra com a bitola e o espaçamento dela
        double d = r.Inferior.D + 25, fywd = 500 / 1.15 / 10;
        double esperado = 2 * AreaBarra(r.EstBitola) / r.EspPonta + 2 * AreaBarra(8) / 12.5;
        Assert.Equal(esperado, (r.VRd3Ponta - r.Vc) / (0.9 * d * fywd), 9);
        var k6 = r.Verificacoes.Single(x => x.Codigo == "K6");
        Assert.StartsWith(Fmt.Virgula(esperado * 100, "0.00") + " cm²/m (peça 2 + nervura 2 ramos)", k6.Valor);
        // a peça leva menos que com a nervura igual a ela (ø8 c/12,5 dá mais que ø6,3 nas posições da peça): a proposta não pode piorar o total
        Assert.Equal(SituacaoVerificacao.Ok, k6.Situacao);
        // interface: o estribo da nervura com a bitola dele; ø8 c/12,5 não passa e a proposta muda só o espaçamento próprio (para 10)
        Assert.Contains(mem, l => l.Contains("estribos da nervura ø8 c/10 atravessando (2 ramos,"));
        Assert.Contains(mem, l => l.StartsWith("Para atender a interface, o espaçamento próprio do estribo da nervura passa de 12,5 para 10 cm"));
        Assert.Equal(10, r.Proposta.Numero(TemplateVigaPreMoldada.ParNervEstEsp), 9);
        Assert.Equal(r.EspVao, r.Proposta.Numero("EstEspVao"), 9);
        // carga baixa: o espaçamento próprio atende e fica como digitado
        var rl = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 5 });
        Assert.Contains(rl.Memoria.SelectMany(m => m.Linhas), l => l.Contains("estribos da nervura ø8 c/12,5 atravessando (2 ramos,"));
        Assert.Equal(12.5, rl.Proposta.Numero(TemplateVigaPreMoldada.ParNervEstEsp), 9);
    }

    [Fact]
    public void DenteComNervuraEstreitaLevaOEstriboDaNervuraAteOFundoDoDente()
    {
        // "Param no topo da capa": com a nervura estreita, quem sobe no trecho do dente é o estribo da nervura (um por estribo do dente, do fundo
        // do dente ao topo do 2º estágio; e um por estribo da suspensão, do fundo da peça); os do dente e da suspensão fecham no topo da peça
        var cfg = new ConfiguracaoArmadura();
        var v = Estreita(x => { x["H"] = "75"; x["L"] = "700"; x["ExtE"] = "DG 45x25"; x["ExtD"] = "DG 45x25"; });
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo");
        var r = new TemplateVigaPreMoldada().Gerar(v, cfg);
        var dente = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new List<string>()).Dente;
        var fg = r.Barras.Single(b => b.Nome == "gerber_E");
        Assert.Equal(dente.Altura - cobF - cobT, Altura(fg), 6);                                 // o do dente fecha no topo da peça
        var fnd = r.Barras.Single(b => b.Nome == TemplateVigaPreMoldada.BarraNervuraDente(true));
        Assert.Equal(en.Y1 - (75 - dente.Altura) - cobF, Altura(fnd), 6);                      // do fundo do dente ao topo do 2º estágio
        Assert.Equal(en.Largura, fnd.Vertices.Max(p => p.X) - fnd.Vertices.Min(p => p.X), 6);
        Assert.Equal(dente.EstGerberQtd, fnd.Quantidade);
        Assert.Contains(r.Faixas, f => f.Barra == TemplateVigaPreMoldada.BarraNervuraDente(true) && f.Tipo == TipoFaixa.Ortogonal);
        Assert.Contains(r.Faixas, f => f.Barra == TemplateVigaPreMoldada.BarraNervuraDente(false) && f.Tipo == TipoFaixa.Indicacao);   // seção no dente
        // 3D: um estribo da nervura por estribo do dente, do fundo do dente
        double t = en.Bitola / 10, zDente = 75 - dente.Altura;
        var est = DEB.Core.Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout.Compute(v, cfg, 0, 0)
            .Where(b => b.Role == DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D.BarRole.Stirrup).SelectMany(b => b.Instances()).ToList();
        var noDente = est.Where(p => Math.Abs(Cm(p.Min(q => q.C)) - (zDente + cobF + t / 2)) < 1e-3).ToList();
        Assert.Equal(2 * dente.EstGerberQtd, noDente.Count);
        Assert.All(noDente, p => Assert.Equal(en.Y1 - t / 2, Cm(p.Max(q => q.C)), 3));
        // nervura na largura da peça: os do dente sobem pelo 2º estágio (como antes) e não há estribo da nervura
        var vl = Valores(x => { Croqui(x); x["H"] = "75"; x["L"] = "700"; x["ExtE"] = "DG 45x25"; x["ExtD"] = "DG 45x25"; });
        var rl = new TemplateVigaPreMoldada().Gerar(vl, cfg);
        Assert.Equal(dente.Altura + 25 - cobF - cobT, Altura(rl.Barras.Single(b => b.Nome == "gerber_E")), 6);
        Assert.DoesNotContain(rl.Barras, b => b.Nome.StartsWith("estribonerv"));
    }

    [Fact]
    public void SecaoIComNervuraEstreita()
    {
        // I padrão (bw 12, bs 40, h 140) e nervura de 30: mais estreita que o topo (40 − 2·2,5) — o estribo da nervura desce até o fundo e
        // passa pela alma (12 < 30): largura externa = bw − 2·cobrimento − 2·øt = 12 − 5 − 1,26 = 5,74, centrado na alma
        var cfg = new ConfiguracaoArmadura();
        var v = Estreita(x => { x["SecaoForma"] = TemplateVigaPreMoldada.SecaoI; x["SecaoParametros"] = ""; x["L"] = "1000"; });
        var sp = TemplateVigaPreMoldada.SecaoPoligonalEm(v);
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        Assert.NotNull(en);
        Assert.True(en.LimitadoPelaAlma);
        Assert.Equal(12, en.LarguraAlma, 6);
        Assert.Equal(12 - 5 - 1.26, en.Largura, 6);
        Assert.Equal(sp.B / 2, en.X0 + en.Largura / 2, 6);
        Assert.Equal(v.Numero("CobFundo"), en.Y0, 9);
        Assert.Equal(140 + 25 - v.Numero("CobTopo"), en.Y1, 9);
        Assert.Equal(0, TemplateVigaPreMoldada.CapaDosEstribos(v), 9);
        // o padrão da família: as peças fecham no topo do polígono e a peça "nervura" sobe até o topo do 2º estágio
        var arr = PadroesArmaduraSecao.Montar(sp, OpcoesPadraoSecao.DoTemplate(v, false, cfg));
        var pn = arr.Pecas.Single(p => p.Id == PadroesArmaduraSecao.IdNervura);
        Assert.True(pn.Fechada);
        Assert.Equal(en.Y1 - t(en) / 2, pn.Eixo.Max(q => q.Z), 6);
        Assert.Equal(en.Y0 + t(en) / 2, pn.Eixo.Min(q => q.Z), 6);
        Assert.All(arr.Pecas.Where(p => p.Id != PadroesArmaduraSecao.IdNervura), p => Assert.True(p.Eixo.Max(q => q.Z) <= 140 + 1e-6));
        // a folha: a forma na relação (barra da nervura, contada pelas faixas) e a indicação na seção
        var r = new TemplateVigaPreMoldada().Gerar(v, cfg);
        Assert.Single(r.Barras, b => b.Nome == TemplateVigaPreMoldada.BarraEstriboNervura);
        Assert.Contains(r.Faixas, f => f.Barra == TemplateVigaPreMoldada.BarraEstriboNervura && f.Tipo == TipoFaixa.Ortogonal);
        Assert.Contains(r.Faixas, f => f.Barra == TemplateVigaPreMoldada.BarraEstriboNervura && f.Tipo == TipoFaixa.Indicacao);
        // cálculo: os 2 ramos da nervura no cortante e o critério da alma na memória
        var c = CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 }, secao: sp);
        Assert.Contains("nervura 2 ramos", c.Verificacoes.Single(x => x.Codigo == "K6").Valor);
        Assert.Contains(c.Memoria.SelectMany(m => m.Linhas), l => l.Contains("a alma (12 cm) é mais estreita que a nervura"));
        // nervura vazia (= o topo do polígono): como antes, as peças sobem no 2º estágio
        var vt = Valores(x => { Croqui(x); x["SecaoForma"] = TemplateVigaPreMoldada.SecaoI; x["SecaoParametros"] = ""; x["L"] = "1000"; });
        Assert.Null(TemplateVigaPreMoldada.EstriboNervura(vt));
        static double t(EstriboNervuraViga e) => e.Bitola / 10;
    }

    [Fact]
    public void TorcaoContaOsDoisEstribos()
    {
        // aba de laje à direita com carga (torção de equilíbrio) e a nervura estreita: K15 soma o estribo da peça e o da nervura, este com o
        // peso k = Ae,n/Ae
        Action<ValoresTemplate> aba = x => { x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "15"; x["AbaAltura"] = "20"; };
        var cargas = new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 };
        var r = CalculoViga.Calcular(Estreita(aba), cargas);
        Assert.True(r.TdMax > 0);
        var k15 = r.Verificacoes.Single(x => x.Codigo == "K15");
        Assert.StartsWith("Estribos nas pontas, peça + nervura", k15.Descricao);
        Assert.Contains("nervura", k15.Valor);
        var mem = r.Memoria.SelectMany(m => m.Linhas).ToList();
        var linhaK = mem.Single(l => l.StartsWith("Torção com os dois estribos (D70"));
        Assert.Contains("considera o conjunto todo", linhaK);
        Assert.Contains("k = Ae,n/Ae = ", linhaK);
        // a soma: o total de K15 é o de K6 (peça + nervura, os mesmos estribos)
        string Primeiro(string s) => s.Substring(0, s.IndexOf(' '));
        Assert.Equal(Primeiro(r.Verificacoes.Single(x => x.Codigo == "K6").Valor), Primeiro(k15.Valor));
        // a mesma viga com a nervura larga: o K15 de antes (estribo da peça por ramo)
        var r0 = CalculoViga.Calcular(Valores(x => { Croqui(x); aba(x); }), cargas);
        Assert.Equal("Estribo por ramo nas pontas (cortante + torção)", r0.Verificacoes.Single(x => x.Codigo == "K15").Descricao);
        // estribo da peça aberto (U) pedido com a nervura estreita: vira fechado (D70, 04/12/2026) — mesma conta do fechado, com aviso
        var ra = CalculoViga.Calcular(Estreita(x => { aba(x); x["EstTipo"] = TemplateVigaPreMoldada.EstAberto; }), cargas);
        Assert.DoesNotContain(ra.Memoria.SelectMany(m => m.Linhas), l => l.Contains("o estribo da peça é aberto (U)"));
        Assert.Equal(k15.Valor, ra.Verificacoes.Single(x => x.Codigo == "K15").Valor);
        Assert.Contains(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, ra.Avisos);
    }

    [Fact]
    public void JanelaCotaANervuraEAMesa()
    {
        var d = ExemplosJanelaViga.Vigas().Single(q => q.Id == "ex8");
        var c = CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura());
        var (svg, _) = SecoesJanelaViga.Secao(c, d.Valores.Numero("L") / 2);
        foreach (var t in new[] { "b,2º = 25", "h,laje = 20", "e,laje = 5", "b1 = ", "b2 = ", "bf = " })
            Assert.Contains(t, svg);
        Assert.DoesNotContain("CAPA bf", svg);
        // o estribo da nervura entra no cortante da janela também (o cálculo é o mesmo)
        Assert.Contains("nervura", c.Calculo.Verificacoes.Single(x => x.Codigo == "K6").Valor);
    }
}
