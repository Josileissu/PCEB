using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Janela de dentes Gerber e consolos da análise de viga (D67).</summary>
[Collection("Pilar")]
public class DentesJanelaVigaTests
{
    private static readonly ConfiguracaoArmadura Cfg = new ConfiguracaoArmadura();
    private const string Fixo = "Dente fixo de teste";

    private static DadosVigaJanela Exemplo(string id) => ExemplosJanelaViga.Vigas().First(v => v.Id == id);

    /// <summary>Roda com um tipo a mais no catálogo (os outros testes continuam achando os tipos deles) e restaura no fim.</summary>
    private static void ComTipoFixo(Action<TipoDente> acao)
    {
        var antes = TemplateVigaPreMoldada.CatalogoDentes;
        try
        {
            var t = antes.First().Clonar();
            t.Nome = Fixo; t.ArmaduraFixa = true;
            TemplateVigaPreMoldada.CatalogoDentes = antes.Concat(new[] { t }).ToList();
            acao(t);
        }
        finally { TemplateVigaPreMoldada.CatalogoDentes = antes; }
    }

    private static Func<ValorJson, ValorJson> Servico()
    {
        var s = new ServicoJanelaViga(new HospedeiroDemonstracao(ExemplosJanelaViga.Vigas()));
        return m => Json.Ler(s.Receber(Json.Gravar(m.Definir("id", 1).Definir("unidades", "tf"), false)));
    }

    private static ValorJson Pedido(string nome) => ValorJson.NovoObjeto().Definir("pedido", nome);

    [Fact]
    public void ArmaduraFixa_NaoPropoeTipoNovoEConfereADoCatalogo()
    {
        var v = Exemplo("ex1");
        Assert.NotEmpty(CalculoJanelaViga.Rodar(v, Cfg).Calculo.DentesPropostos);   // sem fixar: a análise propõe
        ComTipoFixo(t =>
        {
            v.Valores["ExtE"] = Fixo; v.Valores["ExtD"] = Fixo;
            var c = CalculoJanelaViga.Rodar(v, Cfg);
            Assert.Empty(c.Calculo.DentesPropostos);
            Assert.Contains(RespostaJanelaViga.Verificacoes(c), x => x.Grupo.Contains("Dente"));
            // armadura fixa insuficiente é acusada, não trocada
            t.TiranteQtd = 1; t.TiranteBitola = 6.3; t.SuspQtd = 1; t.SuspBitola = 5;
            var fraco = CalculoJanelaViga.Rodar(v, Cfg);
            Assert.Empty(fraco.Calculo.DentesPropostos);
            Assert.Contains(RespostaJanelaViga.Verificacoes(fraco), x => x.Codigo == "K9" && x.Situacao == SituacaoVerificacao.NaoAtende);
        });
    }

    [Fact]
    public void PedidoDentes_CatalogoDesenhadoCalculadosEConsolo()
    {
        var pedir = Servico();
        var viga = pedir(Pedido("ler").Definir("idViga", "ex1"))["viga"];
        var r = pedir(Pedido("dentes").Definir("viga", viga));
        Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
        Assert.Equal(TemplateVigaPreMoldada.CatalogoDentes.Count, r["catalogo"].Quantidade);
        var t = r["catalogo"][0];
        Assert.Contains("svgdente", t["svg"].Texto);
        Assert.Contains(DesenhoDenteSvg.ClsTirante, t["svg"].Texto);
        Assert.True(t["legenda"].Quantidade >= 2);
        Assert.Equal(DentesJanelaViga.Campos.Count, r["campos"].Quantidade);
        Assert.Equal(viga["valores"]["ExtE"].Texto, r["pontas"]["e"].Texto);
        Assert.True(r["calculados"].Quantidade >= 1);
        Assert.True(r["calculados"][0]["pontas"].Quantidade >= 1);
        Assert.Contains(r["verificacoes"].Itens, x => x["codigo"].Texto == "K9");
        Assert.False(r["podeGravar"].Booleano);   // a demonstração não guarda o catálogo
        // consolo/aba: os parâmetros do grupo 10 menos o lado (que é da forma da seção)
        var nomes = r["consolo"]["parametros"].Itens.Select(p => p["nome"].Texto).ToList();
        Assert.Contains("AbaLargura", nomes);
        Assert.DoesNotContain("Aba", nomes);
        Assert.False(r["consolo"]["existe"].Booleano);
    }

    [Fact]
    public void PedidoDentes_VigaComAba_TrazSecaoEVerificacoes()
    {
        var pedir = Servico();
        var comAba = ExemplosJanelaViga.Vigas().First(v => (v.Valores["Aba"] ?? "Sem aba") != "Sem aba" || v.Forma == "L" || v.Forma == "TI");
        var viga = pedir(Pedido("ler").Definir("idViga", comAba.Id))["viga"];
        var c = pedir(Pedido("dentes").Definir("viga", viga))["consolo"];
        Assert.True(c["existe"].Booleano);
        Assert.Contains("<svg", c["svg"].Texto);
        Assert.True(c["verificacoes"].Quantidade >= 1);
    }

    [Fact]
    public void DesenharDente_AcompanhaAEdicaoERecusaMedidaInvalida()
    {
        var pedir = Servico();
        var viga = pedir(Pedido("ler").Definir("idViga", "ex1"))["viga"];
        var t = TemplateVigaPreMoldada.CatalogoDentes.First().Clonar();
        t.Nome = ""; t.GrampoQtd = 2; t.GrampoBitola = 10;   // o nome ainda vazio não impede o desenho
        var r = pedir(Pedido("desenharDente").Definir("viga", viga).Definir("tipo", DentesJanelaViga.ParaJson(t)));
        Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
        Assert.Contains(DesenhoDenteSvg.ClsGrampo, r["svg"].Texto);
        t.Altura = 0;
        var ruim = pedir(Pedido("desenharDente").Definir("viga", viga).Definir("tipo", DentesJanelaViga.ParaJson(t)));
        Assert.False(ruim["ok"].Booleano);
        Assert.Contains("mínimo", ruim["erro"].Texto);
    }

    [Fact]
    public void GravarDentes_TrocaOCatalogoERecusaNomeRepetido()
    {
        var antes = TemplateVigaPreMoldada.CatalogoDentes;
        try
        {
            var pedir = Servico();
            var novo = antes.First().Clonar();
            novo.Nome = Fixo; novo.ArmaduraFixa = true; novo.TiranteQtd = 5;
            var lista = ValorJson.NovaLista();
            foreach (var t in antes) lista.Adicionar(DentesJanelaViga.ParaJson(t));
            lista.Adicionar(DentesJanelaViga.ParaJson(novo));
            var r = pedir(Pedido("gravarDentes").Definir("catalogo", lista));
            Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
            var gravado = TemplateVigaPreMoldada.CatalogoDentes.Single(t => t.Nome == Fixo);
            Assert.True(gravado.ArmaduraFixa);
            Assert.Equal(5, gravado.TiranteQtd);
            Assert.Contains("até fechar", r["mensagem"].Texto);
            Assert.True(r["opcoes"].Tem("opExtE"));
            Assert.Contains(r["opcoes"]["opExtE"].Itens, o => o.Texto == Fixo);

            // nome repetido: nada muda
            int n = TemplateVigaPreMoldada.CatalogoDentes.Count;
            lista.Adicionar(DentesJanelaViga.ParaJson(novo));
            var rep = pedir(Pedido("gravarDentes").Definir("catalogo", lista));
            Assert.False(rep["ok"].Booleano);
            Assert.Contains(Fixo, rep["erro"].Texto);
            Assert.Equal(n, TemplateVigaPreMoldada.CatalogoDentes.Count);
        }
        finally { TemplateVigaPreMoldada.CatalogoDentes = antes; }
    }

    [Fact]
    public void Validar_NomeLimitesEBitolaComercial()
    {
        var t = TemplateVigaPreMoldada.CatalogoDentes.First().Clonar();
        Assert.Empty(DentesJanelaViga.Validar(t));
        var volta = DentesJanelaViga.DeJson(DentesJanelaViga.ParaJson(t));
        Assert.Equal(t.Resumo, volta.Resumo);
        Assert.Equal(t.TiranteComp, volta.TiranteComp);
        t.Nome = TemplateVigaPreMoldada.Reta; t.TiranteBitola = 11; t.Comprimento = 1000;
        var e = DentesJanelaViga.Validar(t);
        Assert.Contains(e, x => x.Contains("ponta sem dente"));
        Assert.Contains(e, x => x.Contains("bitola comercial"));
        Assert.Contains(e, x => x.Contains("máximo"));
    }
}
