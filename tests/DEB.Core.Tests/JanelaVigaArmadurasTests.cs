using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Aba ARMADURAS da janela de análise de viga (D63, item 2): a lista sai das definições dos parâmetros do template e cobre toda a
/// armadura; o valor editado na aba chega ao núcleo igual ao do cartão do formulário (o mesmo viga.valores do pedido "calcular").
/// </summary>
[Collection("Pilar")]   // o catálogo de dentes é estático
public class JanelaVigaArmadurasTests
{
    private static IReadOnlyList<ParametroTemplate> Par() => new TemplateVigaPreMoldada().Parametros;
    private static HashSet<string> NaAba() => new HashSet<string>(ArmadurasJanelaViga.Secoes().SelectMany(s => s.Parametros).Select(p => p.Nome));

    // critério independente do da aba (pelo rótulo e pelo tipo): parâmetro que fala de armadura tem de estar listado
    private static readonly Regex PareceArmadura = new Regex(@"estribo|armadura|barra|bitola|cobrimento|longitudin|grampo|cordoalha|suspens|porta-estribo|ramos",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Fact]
    public void AbaCobreTodosOsParametrosDeArmadura()
    {
        var aba = NaAba();
        var faltam = Par().Where(p => p.Tipo == TipoParametro.Bitola || PareceArmadura.IsMatch(p.Rotulo)).Where(p => !aba.Contains(p.Nome)).Select(p => p.Nome).ToList();
        Assert.True(faltam.Count == 0, "Parâmetros de armadura fora da aba ARMADURAS: " + string.Join(", ", faltam));
        // grupos que são só armadura entram inteiros
        foreach (var p in Par().Where(p => ArmadurasJanelaViga.GruposInteiros.Any(g => p.Grupo.StartsWith(g, StringComparison.Ordinal))))
            Assert.Contains(p.Nome, aba);
        // o que o pedido cobre: longitudinais (tabela, pele, soldada), estribos, porta-estribo, aba/consolo, ressalto, dentes, alças,
        // aberturas, cobrimentos, aços e cordoalhas
        foreach (var n in new[]
        {
            "LongAco", "Longitudinais", "InfSoldada", "EstAco", "EstBitola", "EstTipo", "EstSaliencia", "EstZonaPonta", "EstEspPonta", "EstEspVao",
            "EstRamosPonta", "EstRamosVao", "PortaEstriboQtd", "PortaEstriboBitola", "AbaEstForma", "AbaEstBitola", "AbaEstEsp", "AbaLongQtd",
            "AbaLongBitola", "ConsoloSuspQtd", "RessEstBitola", "RessEstEsp", "RessLongQtd", "RessLongBitola", "LigCapaBitola", "LigCapaEsp",
            "LigCapaSaida", "LigCapaAncoragem", "ExtE", "ExtD", "CantInfGrampoQtd", "CantInfGrampoBitola", "CantInfGrampoPerna", "Aberturas",
            "AbertCurtoBitola", "AbertBarrasBitola", "Alcas", "AlcaBitola", "CobFundo", "CobTopo", "CobLateral", "CobPontas", "Cordoalhas",
        })
            Assert.Contains(n, aba);
        // geometria e análise ficam de fora
        foreach (var n in new[] { "B", "H", "L", "Fck", "Aba", "AbaLargura", "Ressalto", "RessaltoLargura", "SegEstagio", "SegEstagioCapa", "Protendida", "CantInfAco", "Estocagem" })
            Assert.DoesNotContain(n, aba);
        // cada parâmetro uma vez só
        var todos = ArmadurasJanelaViga.Secoes().SelectMany(s => s.Parametros).Select(p => p.Nome).ToList();
        Assert.Equal(todos.Count, todos.Distinct().Count());
    }

    [Fact]
    public void ParametroNovoDeArmaduraApareceSozinho()
    {
        var par = Par().ToList();
        par.Add(new ParametroTemplate { Grupo = "08. Estribos", Nome = "EstNovo", Rotulo = "Novo", Tipo = TipoParametro.Numero });
        par.Add(new ParametroTemplate { Grupo = "10. Aba (apoio de laje)", Nome = "AbaPeleQtd", Rotulo = "Pele da aba", Tipo = TipoParametro.Bitola, Minimo = 5, Maximo = 10 });
        par.Add(new ParametroTemplate { Grupo = "15. Grupo novo", Nome = "FretagemBitola", Rotulo = "Fretagem", Tipo = TipoParametro.Bitola, Minimo = 5, Maximo = 10 });
        var secs = ArmadurasJanelaViga.Secoes(par);
        Assert.Contains(secs.Single(s => s.Id == "est").Parametros, p => p.Nome == "EstNovo");
        Assert.Contains(secs.Single(s => s.Id == "aba").Parametros, p => p.Nome == "AbaPeleQtd");
        Assert.Equal("15. Grupo novo", secs.Last().Titulo);
    }

    [Fact]
    public void InicioMandaAsDefinicoesDaAba()
    {
        var s = new ServicoJanelaViga(new HospedeiroDemonstracao(ExemplosJanelaViga.Vigas()));
        var m = ValorJson.NovoObjeto().Definir("id", 1).Definir("pedido", "inicio").Definir("unidades", "tf");
        var arm = Json.Ler(s.Receber(Json.Gravar(m, false)))["opcoes"]["armaduras"];
        var ps = arm["secoes"].Itens.SelectMany(q => q["parametros"].Itens).ToList();
        Assert.Equal(NaAba().OrderBy(x => x), ps.Select(p => p["nome"].Texto).OrderBy(x => x));
        ValorJson P(string n) => ps.Single(p => p["nome"].Texto == n);
        Assert.Equal("numero", P("EstEspVao")["tipo"].Texto);
        Assert.Equal(2, P("EstEspVao")["min"].Numero);
        Assert.Equal("cm", P("EstEspVao")["unidade"].Texto);
        Assert.Equal(new[] { "5", "6.3", "8", "10", "12.5", "16" }, P("EstBitola")["opcoes"].Itens.Select(q => q.Texto));
        Assert.Equal(new[] { "9.5", "12.7", "15.2" }, P("AlcaBitola")["opcoes"].Itens.Select(q => q.Texto));
        Assert.Equal(new[] { "2", "4", "6" }, P("EstRamosVao")["opcoes"].Itens.Select(q => q.Texto));
        var cols = P("Longitudinais")["colunas"].Itens.Select(c => c["nome"].Texto).ToList();
        Assert.Equal(new[] { "Funcao", "Qtd", "Bitola", "Camada", "DobraE", "DobraD", "Ini", "Fim", "Feixe" }, cols);
        Assert.Contains(P("Longitudinais")["colunas"][0]["opcoes"].Itens, q => q.Texto == TemplateVigaPreMoldada.FPele);
        Assert.Equal("valores.SegEstagio==Sim", arm["secoes"].Itens.Single(q => q["id"].Texto == "capa")["se"].Texto);
        // armadura dos dentes do catálogo (só leitura)
        Assert.Contains(arm["dentes"].Itens, d => d["nome"].Texto == "DG 45x25" && d["armadura"].Texto.Contains("tirante"));
    }

    [Fact]
    public void ValorPelaAbaChegaAoNucleoIgualAoDoCartao()
    {
        var s = new ServicoJanelaViga(new HospedeiroDemonstracao(ExemplosJanelaViga.Vigas()));
        ValorJson Pedir(string pedido, Action<ValorJson> mais)
        {
            var m = ValorJson.NovoObjeto().Definir("id", 3).Definir("pedido", pedido).Definir("unidades", "tf");
            mais(m);
            return Json.Ler(s.Receber(Json.Gravar(m, false)));
        }
        var original = Pedir("ler", m => m.Definir("idViga", "ex1"))["viga"];

        // cartão Detalhamento: a página grava o número como texto invariante em viga.valores (aplicarCampo)
        var cartao = Json.Ler(Json.Gravar(original, false));
        cartao["valores"].Definir("EstEspVao", "12");
        // aba ARMADURAS: a mesma regra no núcleo (ArmadurasJanelaViga.Aplicar), com vírgula
        var dados = ContratoJanelaViga.DeJson(Json.Ler(Json.Gravar(original, false)));
        var p = Par().Single(q => q.Nome == "EstEspVao");
        Assert.Null(ArmadurasJanelaViga.Aplicar(dados.Valores, p, "12,0"));
        var aba = ContratoJanelaViga.ParaJson(dados);

        var vc = ContratoJanelaViga.DeJson(cartao).Valores;
        var va = ContratoJanelaViga.DeJson(aba).Valores;
        Assert.Equal("12", va["EstEspVao"]);
        foreach (var q in Par()) Assert.Equal(vc[q.Nome], va[q.Nome]);

        // o cálculo pelo pedido de sempre dá o mesmo resultado nos dois caminhos e muda a folha
        string Folha(ValorJson v) { var r = Pedir("calcular", m => m.Definir("viga", v)); Assert.True(r["ok"].Booleano, r["erro"]?.Texto); return r["resultado"]["folha"]["svg"].Texto; }
        string fc = Folha(cartao), fa = Folha(aba);
        Assert.Equal(fc, fa);
        Assert.NotEqual(Folha(original), fa);

        // tabela: a linha acrescentada pela aba (texto "célula|célula;…") é lida pelo detalhamento
        var d2 = ContratoJanelaViga.DeJson(aba);
        var lp = Par().Single(q => q.Nome == "Longitudinais");
        Assert.Null(ArmadurasJanelaViga.Aplicar(d2.Valores, lp, d2.Valores["Longitudinais"] + ";Inferior|2|12.5|2|0|0|||1"));
        var e = new ExtremidadeViga(); var avisos = new List<string>();
        var longs = TemplateVigaPreMoldada.LerLongitudinais(d2.Valores, d2.Valores.Numero("L"), d2.Valores.Numero("CobPontas"), e, e, avisos);
        Assert.Contains(longs, l => l.Camada == 2 && Math.Abs(l.Bitola - 12.5) < 1e-9 && l.Quantidade == 2);
    }

    [Fact]
    public void AbaRespeitaMinimoMaximoInteiroEOpcoes()
    {
        var v = new ValoresTemplate(Par());
        ParametroTemplate P(string n) => Par().Single(q => q.Nome == n);
        Assert.Contains("mínimo", ArmadurasJanelaViga.Aplicar(v, P("EstEspVao"), "1"));
        Assert.Equal("15", v["EstEspVao"]);   // não gravou
        Assert.Contains("máximo", ArmadurasJanelaViga.Aplicar(v, P("CobFundo"), "20"));
        Assert.Contains("inteiro", ArmadurasJanelaViga.Aplicar(v, P("AbaLongQtd"), "2,5"));
        Assert.Contains("número", ArmadurasJanelaViga.Aplicar(v, P("EstEspPonta"), "dez"));
        Assert.NotNull(ArmadurasJanelaViga.Aplicar(v, P("EstTipo"), "Espiral"));
        Assert.Null(ArmadurasJanelaViga.Aplicar(v, P("EstTipo"), TemplateVigaPreMoldada.EstAberto));
        Assert.Null(ArmadurasJanelaViga.Aplicar(v, P("InfSoldada"), "Não"));
        Assert.Equal("Não", v["InfSoldada"]);
        // o núcleo confere os mesmos limites antes de calcular (o que a página deixasse passar)
        var d = ExemplosJanelaViga.Vigas()[0];
        d.Valores["EstEspVao"] = "1";
        Assert.Contains(ContratoJanelaViga.Validar(d), e => e.Contains("Vão: espaçamento"));
    }

    [Fact]
    public void PaginaTemAAbaArmaduras()
    {
        string h = PaginaJanelaViga.Pagina();
        Assert.Contains("ARMADURAS", h);
        Assert.Contains("data-tabp", h);
        Assert.Contains(".armcols", h);
    }
}
