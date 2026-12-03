using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Geometria.Secao;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>D57, passos 4 e 5: seção poligonal no template e na janela; opções de flexão oblíqua, torção da seção e estágios.</summary>
[Collection("Pilar")]
public class VigaOpcoesSecaoTests
{
    private static ValoresTemplate Viga(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "25"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "35";
        ajustar?.Invoke(v);
        return v;
    }

    [Fact]
    public void FlexaoObliquaNaRetangularSemLateralBateComAFlexaoSimples()
    {
        var c = new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, FlexaoObliqua = true };
        var r = CalculoViga.Calcular(Viga(), c, secao: SecaoViga.Retangulo(25, 60));
        var k36 = r.Verificacoes.Single(x => x.Codigo == "K36");
        // parábola-retângulo × bloco retangular: o mesmo Md/MRd a poucos por cento
        Assert.InRange(r.AproveitamentoObliqua, 0.93 * r.MdMax / r.MRd, 1.07 * r.MdMax / r.MRd);
        Assert.Equal(SituacaoVerificacao.Ok, k36.Situacao);
        // a carga lateral aumenta o aproveitamento
        var cl = new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, FlexaoObliqua = true, LateralQ = 6 };
        var rl = CalculoViga.Calcular(Viga(), cl, secao: SecaoViga.Retangulo(25, 60));
        Assert.True(rl.AproveitamentoObliqua > r.AproveitamentoObliqua + 0.01);
        Assert.Contains(rl.Memoria, m => m.Titulo.StartsWith("3b."));
        // desligada: nada muda
        var off = CalculoViga.Calcular(Viga(), new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15 }, secao: SecaoViga.Retangulo(25, 60));
        Assert.DoesNotContain(off.Verificacoes, x => x.Codigo == "K36");
    }

    [Fact]
    public void FlexaoObliquaNaSecaoLAssimetrica()
    {
        var l = SecaoViga.Digitada(SecaoTransversal.L(25, 60, 15, 20).Contorno().Contorno);
        Assert.True(l.Assimetrica);
        var c = new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, FlexaoObliqua = true };
        var r = CalculoViga.Calcular(Viga(), c, secao: l);
        Assert.True(r.AproveitamentoObliqua > 0);
        Assert.Contains(r.Memoria.Single(m => m.Titulo.StartsWith("3b.")).Linhas, s => s.Contains("assimétrica"));
    }

    [Fact]
    public void TorcaoDaSecaoPeloCentroDeTorcaoDoPoligono()
    {
        // retangular: o CG está no centro de torção — sem torção pelas cargas verticais
        var c = new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, TorcaoSecao = true };
        var r = CalculoViga.Calcular(Viga(), c, secao: SecaoViga.Retangulo(25, 60));
        Assert.Equal(0, r.TdE, 9);
        Assert.Contains(r.Avisos, a => a.Contains("simétrica"));
        // L: o centro de torção fica no cruzamento das linhas médias da alma e da aba (y = 12,5; z = 7,5); e = yCG − 12,5
        var l = SecaoViga.Digitada(SecaoTransversal.L(25, 60, 15, 20).Contorno().Contorno);
        var ct = l.CentroTorcao.Value;
        Assert.Equal(12.5, ct.Y, 9); Assert.Equal(7.5, ct.Z, 9);
        double e = l.CG.Y - 12.5;
        Assert.True(e > 1);
        var rl = CalculoViga.Calcular(Viga(), c, secao: l);
        Assert.Contains(rl.Memoria, m => m.Titulo.StartsWith("10. Torção da seção"));
        Assert.Contains(rl.Verificacoes, x => x.Codigo == "K14");
        // seção composta de retângulos (17.5.1.4.2): a alma leva a parcela dela; a aba aparece para conferir
        double pAlma = new ConcretoArmadoSecao(l).RetangulosTorcao().Single(q => q.Nome == "alma").Parcela;
        Assert.InRange(pAlma, 0.01, 0.999);
        double mt = (1.4 * (rl.G1 + 15) + 1.4 * 8) * e / 100;   // kN·cm/cm, no comprimento todo (os balanços vão para o apoio)
        Assert.Equal(mt * pAlma * 600 / 2 / 100, rl.TdE, 3);
        Assert.Contains(rl.Verificacoes, x => x.Codigo == "K40");
        // calha U de paredes desiguais: o centro de torção puxa para a parede mais alta (mais rígida)
        var u = SecaoViga.U(40, 57, 40, 10, 5, 8);
        Assert.True(u.CentroTorcao.Value.Y < 20);
        // I simétrica: sem excentricidade
        Assert.Equal(20, SecaoViga.I(12, 140, 40, 12, 8, 40, 18, 8).CentroTorcao.Value.Y, 9);
    }

    [Fact]
    public void EstagiosDeConstrucaoNaVigaComCapa()
    {
        var v = Viga(x => { x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "8"; });
        var baseC = new CargasViga { G = 20, Q = 10, ApoioE = 15, ApoioD = 15, GLaje = 6 };
        var off = CalculoViga.Calcular(v, baseC, secao: SecaoViga.Retangulo(25, 60));
        var onC = new CargasViga { G = 20, Q = 10, ApoioE = 15, ApoioD = 15, GLaje = 6, Estagios = true };
        var on = CalculoViga.Calcular(v, onC, secao: SecaoViga.Retangulo(25, 60));
        // 1º estágio só com PP + capa + laje: menos que todas as permanentes
        Assert.True(on.AsNec <= off.AsNec + 1e-9);
        Assert.Contains(on.Memoria.SelectMany(m => m.Linhas), s => s.Contains("Estágios de construção"));
        Assert.Contains(on.Memoria.SelectMany(m => m.Linhas), s => s.StartsWith("Estágios: 1º, a peça sozinha"));
        Assert.NotEqual(off.FlechaImediata, on.FlechaImediata);
        // peça isolada na montagem, só com o peso próprio: ℓ/500 (NBR 9062, Tabela 9)
        var k41 = on.Verificacoes.Single(x => x.Codigo == "K41");
        Assert.Contains("500", k41.Limite);
        Assert.True(on.FlechaMontagem > 0);
        // sem capa: aviso, nada muda
        var semCapa = CalculoViga.Calcular(Viga(), onC, secao: SecaoViga.Retangulo(25, 60));
        Assert.Contains(semCapa.Avisos, a => a.Contains("não tem capa"));
    }

    [Fact]
    public void SecaoPoligonalVaiParaOTemplateEVoltaDoDesenho()
    {
        var d = new DadosVigaJanela { Forma = "U" };
        d.SecaoParametros["hE"] = 60;
        d.AplicarForma();
        Assert.Equal(TemplateVigaPreMoldada.SecaoU, d.Valores["SecaoForma"]);
        Assert.Contains("hE=60", d.Valores["SecaoParametros"]);
        var sp = TemplateVigaPreMoldada.SecaoDaViga(d.Valores);
        Assert.Equal(FamiliaSecaoViga.U, sp.Familia);
        Assert.Equal(60, sp.H, 6);
        // a viga lida do desenho volta com a forma e os parâmetros
        var lida = new DadosVigaJanela();
        foreach (var kv in d.Valores.Todos) lida.Valores[kv.Key] = kv.Value;
        lida.Forma = DadosVigaJanela.FormaDe(lida.Valores);
        lida.SincronizarDoTemplate();
        Assert.Equal("U", lida.Forma);
        Assert.Equal(60, lida.SecaoParametros["hE"], 6);
        // poligonal digitada
        var p = new DadosVigaJanela { Forma = "P", Poligono = { (-20, 0), (20, 0), (20, 15), (8, 25), (8, 63), (25, 68), (25, 80), (-25, 80), (-25, 68), (-8, 63), (-8, 25), (-20, 15) } };
        p.AplicarForma();
        Assert.Equal(12, TemplateVigaPreMoldada.LerVertices(p.Valores["SecaoVertices"]).Count);
        Assert.Equal(FamiliaSecaoViga.I, TemplateVigaPreMoldada.SecaoDaViga(p.Valores).Familia);
        // do template: a seção do concreto armado é a alma + aba
        var t = new DadosVigaJanela { Forma = "ret" };
        t.AplicarForma();
        Assert.Equal(TemplateVigaPreMoldada.SecaoDoTemplate, t.Valores["SecaoForma"]);
        Assert.Null(TemplateVigaPreMoldada.SecaoPoligonalEm(t.Valores));
    }

    private sealed class HospedeiroQueAplica : IHospedeiroJanelaViga
    {
        public string Nome => "teste";
        public ConfiguracaoArmadura Configuracao { get; } = new ConfiguracaoArmadura();
        public List<DadosVigaJanela> Listar(List<string> avisos) => new List<DadosVigaJanela>();
        public bool PodeAplicar => true;
        public string RotuloAplicar => "COLOCAR NO CAD";
        public string MotivoSemAplicar => "";
        public DadosVigaJanela Aplicada;
        public string Aplicar(DadosVigaJanela dados, CalculoJanelaViga calculo) { Aplicada = dados; return "ok"; }
        public string SalvarArquivo(string n, string e, string c) => null;
        public string AbrirArquivo(string e) => null;
    }

    [Fact]
    public void ColocarNoCadLiberadoParaSecaoComPadraoEBloqueadoSemPadrao()
    {
        var h = new HospedeiroQueAplica();
        var s = new ServicoJanelaViga(h);
        var i = new DadosVigaJanela { Forma = "I" };
        i.Valores["L"] = "1200"; i.Valores["ExtE"] = "Reta"; i.Valores["ExtD"] = "Reta";
        string Pedido(DadosVigaJanela d) => Json.Gravar(ValorJson.NovoObjeto().Definir("id", 1).Definir("pedido", "aplicar").Definir("viga", ContratoJanelaViga.ParaJson(d)), false);
        var r = Json.Ler(s.Receber(Pedido(i)));
        Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
        Assert.Equal(TemplateVigaPreMoldada.SecaoI, h.Aplicada.Valores["SecaoForma"]);
        // polígono genérico (sem família): fica na janela
        var p = new DadosVigaJanela { Forma = "P", Poligono = { (0, 0), (30, 0), (30, 20), (20, 50), (0, 60) } };
        p.Valores["L"] = "600"; p.Valores["ExtE"] = "Reta"; p.Valores["ExtD"] = "Reta";
        var rp = Json.Ler(s.Receber(Pedido(p)));
        Assert.False(rp["ok"].Booleano);
        Assert.Contains("sem padrão", rp["erro"].Texto);
    }

    /// <summary>Hospedeiro que lista as vigas como o CAD: valores do bloco e a forma pela <see cref="DadosVigaJanela.FormaDe"/>, sem mais nada.</summary>
    private sealed class HospedeiroComVigas : IHospedeiroJanelaViga
    {
        public List<DadosVigaJanela> Vigas = new List<DadosVigaJanela>();
        public string Nome => "teste";
        public ConfiguracaoArmadura Configuracao { get; } = new ConfiguracaoArmadura();
        public List<DadosVigaJanela> Listar(List<string> avisos) => Vigas.Select(v => v.Copia()).ToList();
        public bool PodeAplicar => true;
        public string RotuloAplicar => "COLOCAR NO CAD";
        public string MotivoSemAplicar => "";
        public string Aplicar(DadosVigaJanela dados, CalculoJanelaViga calculo) => "ok";
        public string SalvarArquivo(string n, string e, string c) => null;
        public string AbrirArquivo(string e) => null;
    }

    [Fact]
    public void VigaLidaDoDesenhoMantemOsParametrosDaSecao()
    {
        // GstarCAD 2021 (27/11/2026): o hospedeiro do CAD já devolve a forma ("I") pela FormaDe; o serviço só sincronizava os parâmetros da
        // seção quando a forma vinha "ret" — a I lida de volta perdia os parâmetros (h = 150 voltava ao padrão do gerador, 140)
        var h = new HospedeiroComVigas();
        var i = new DadosVigaJanela { Id = "b:1", Origem = "detalhamento V20" };
        i.Valores["Nome"] = "V20"; i.Valores["L"] = "1500"; i.Valores["ExtE"] = "Reta"; i.Valores["ExtD"] = "Reta";
        i.Valores["SecaoForma"] = TemplateVigaPreMoldada.SecaoI; i.Valores["SecaoParametros"] = "bw=12;h=150;bs=40;hs=12;ms=8;bi=40;hi=18;mi=8";
        i.Forma = DadosVigaJanela.FormaDe(i.Valores);
        var poli = new List<(double X, double Y)> { (-15, 0), (15, 0), (15, 20), (8, 30), (8, 60), (-8, 60), (-8, 30), (-15, 20) };
        var p = new DadosVigaJanela { Id = "b:2", Origem = "detalhamento VP" };
        p.Valores["Nome"] = "VP"; p.Valores["L"] = "800"; p.Valores["ExtE"] = "Reta"; p.Valores["ExtD"] = "Reta";
        p.Valores["SecaoForma"] = TemplateVigaPreMoldada.OpcaoDaForma("P"); p.Valores["SecaoVertices"] = TemplateVigaPreMoldada.GravarVertices(poli);
        p.Forma = DadosVigaJanela.FormaDe(p.Valores);
        h.Vigas.Add(i); h.Vigas.Add(p);
        Assert.Equal("I", i.Forma);
        Assert.Equal("P", p.Forma);
        var s = new ServicoJanelaViga(h);
        Assert.True(Json.Ler(s.Receber("{\"id\":1,\"pedido\":\"inicio\"}"))["ok"].Booleano);
        var ri = Json.Ler(s.Receber("{\"id\":2,\"pedido\":\"ler\",\"idViga\":\"b:1\"}"));
        Assert.True(ri["ok"].Booleano, ri["erro"]?.Texto);
        Assert.Equal(150, ri["viga"]["secao"]["h"]?.Numero ?? 0, 6);
        var ci = CalculoJanelaViga.Rodar(ContratoJanelaViga.DeJson(ri["viga"]), new ConfiguracaoArmadura());
        Assert.Equal(150, TemplateVigaPreMoldada.LerParametrosSecao(ci.Dados.Valores["SecaoParametros"])["h"], 6);
        Assert.Equal("150", ci.Dados.Valores["H"]);
        // poligonal digitada: os vértices voltam
        var rp = Json.Ler(s.Receber("{\"id\":3,\"pedido\":\"ler\",\"idViga\":\"b:2\"}"));
        Assert.True(rp["ok"].Booleano, rp["erro"]?.Texto);
        Assert.Equal(poli.Count, rp["viga"]["poligono"].Quantidade);
        var cp = CalculoJanelaViga.Rodar(ContratoJanelaViga.DeJson(rp["viga"]), new ConfiguracaoArmadura());
        Assert.Equal("60", cp.Dados.Valores["H"]);
        Assert.Equal(p.Valores["SecaoVertices"], cp.Dados.Valores["SecaoVertices"]);
    }

    [Fact]
    public void TercaComEstriboVariavelNaTransicaoECobrimentoDaPecaDelgada()
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        v["L"] = "1014"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["SecaoForma"] = TemplateVigaPreMoldada.SecaoTerca; v["EstBitola"] = "5"; v["EstAco"] = "CA-60";
        v["SecaoParametros"] = "cP=20;tP=40"; v["EstEspPonta"] = "5";
        var r = t.Gerar(v, new ConfiguracaoArmadura());
        var var0 = r.Barras.Single(b => b.Nome == "estribo_transicao");
        Assert.True(var0.ComprimentosVar.Count >= 4);
        Assert.Single(var0.SegmentosVar);
        Assert.True(var0.ComprimentosVar.Max() - var0.ComprimentosVar.Min() > 1);   // varia ao longo da transição
        Assert.Contains(r.Barras, b => b.Nome == "estribo_estribo_ponta");
        Assert.Contains(r.Faixas, f => f.Barra == "estribo_transicao");
        // cobrimento: peça delgada protendida (NBR 9062 9.2.1.1.2) — 35 − 5 − 5 = 25 mm na classe II e 30 − 10 = 20 na I; o piso de 15 mm
        var d = new DEB.Core.Normas.Verificacao.DadosCobrimento { Elemento = ElementoCobrimento.PecaDelgadaProtendida, Protendido = true, FckMPa = 40, AguaCimentoAte045 = true };
        Assert.Equal(25, DEB.Core.Normas.Verificacao.RegrasCobrimento.Exigido(d).Mm, 6);
        d.Classe = ClasseAgressividade.I;
        Assert.Equal(20, DEB.Core.Normas.Verificacao.RegrasCobrimento.Exigido(d).Mm, 6);
    }

    [Fact]
    public void CobrimentoAbaixoDoMinimoComoAlternativaProjetual()
    {
        // D59: o 1,5 cm da terça é alternativa projetual do engenheiro (não sai da Tabela 7.2): sem a marca, NÃO ATENDE; com ela, CONFERIR
        var d = new DEB.Core.Normas.Verificacao.DadosCobrimento { Elemento = ElementoCobrimento.PecaDelgadaProtendida, Protendido = true, FckMPa = 40, AguaCimentoAte045 = true, CobrimentoMm = 15 };
        var sem = DEB.Core.Normas.Verificacao.RegrasCobrimento.Verificar(d).First();
        Assert.Equal(DEB.Core.Normas.Verificacao.SituacaoVerificacao.NaoAtende, sem.Situacao);
        Assert.Equal("NÃO ATENDE", sem.Selo);
        d.AlternativaProjetual = true;
        var com = DEB.Core.Normas.Verificacao.RegrasCobrimento.Verificar(d).First();
        Assert.Equal(DEB.Core.Normas.Verificacao.SituacaoVerificacao.Conferir, com.Situacao);
        Assert.Equal("CONFERIR (alternativa projetual)", com.Selo);
        Assert.Equal("15 mm (adotado)", com.Valor);
        Assert.Equal("≥ 25 mm (mínimo normativo)", com.Limite);
        Assert.Contains("Mínimo da norma: 25 mm; adotado: 15 mm", com.Dica);
        Assert.Contains("alternativa projetual do engenheiro — justificar (controle de qualidade, durabilidade, ensaio)", com.Dica);
        // a marca não muda nada quando o cobrimento atende
        d.CobrimentoMm = 35;   // a Tabela 7.2 inteira (protendido, classe II): OK
        Assert.Equal(DEB.Core.Normas.Verificacao.SituacaoVerificacao.Ok, DEB.Core.Normas.Verificacao.RegrasCobrimento.Verificar(d).First().Situacao);

        // a terça do exemplo da janela (T1) voltou a 1,5 cm com a marca: verificação CONFERIR, e a barra do pé da alma de 5 cm cabe
        var c = CalculoJanelaViga.Rodar(ExemplosJanelaViga.Vigas().First(v => v.Valores["Nome"] == "T1"), new ConfiguracaoArmadura());
        Assert.Equal("1.5", c.Dados.Valores["CobFundo"]);
        Assert.True(c.Dados.Valores.SimNao("CobAlternativa"));
        var g = c.Folha.Verificacoes.Single(x => x.Grupo == "Cobrimento" && (x.Codigo == "G1" || x.Codigo == "G2"));
        Assert.Equal("CONFERIR (alternativa projetual)", g.Selo);
        Assert.DoesNotContain(c.Folha.Verificacoes, x => x.Grupo == "Cobrimento" && x.Situacao == DEB.Core.Normas.Verificacao.SituacaoVerificacao.NaoAtende);
        Assert.DoesNotContain(RespostaJanelaViga.Avisos(c), a => a.StartsWith("Terça T: alma"));
    }

    [Fact]
    public void TemplateDesenhaASecaoPoligonalComOPadrao()
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        v["L"] = "1200"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["SecaoForma"] = TemplateVigaPreMoldada.SecaoI;
        var r = t.Gerar(v, new ConfiguracaoArmadura());
        // o par de C é o "estribo" das zonas, com 2 repetições; sem grampos nas mesas (correção do engenheiro, 27/11/2026)
        var est = r.Barras.Single(b => b.Nome == "estribo");
        Assert.Equal(2, est.Repeticoes);
        Assert.DoesNotContain(r.Barras, b => b.Nome.Contains("grampo"));
        Assert.Contains(r.Barras, b => b.Nome == "longsec");   // as longitudinais das mesas, numa linha própria
        // título e planta pela envoltória (b = 40 do padrão do gerador)
        Assert.Contains(r.Textos, x => x.Texto.Contains("(40 x 140)"));
        Assert.Contains(r.Contornos, c => c.Layer == "ARM-BARRA-DETALHE" && !c.Fechado && c.Vertices.Count > 6);   // os C na seção
    }
}
