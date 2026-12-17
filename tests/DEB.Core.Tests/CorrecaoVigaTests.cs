using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Botão "Corrigir" das verificações da janela de análise de viga (D66).</summary>
[Collection("Pilar")]
public class CorrecaoVigaTests
{
    private static readonly ConfiguracaoArmadura Cfg = new ConfiguracaoArmadura();

    private static DadosVigaJanela Exemplo(string id) => ExemplosJanelaViga.Vigas().First(v => v.Id == id);

    private static ResultadoVerificacao NaoOk(DadosVigaJanela v, string codigo) =>
        RespostaJanelaViga.Verificacoes(CalculoJanelaViga.Rodar(v, Cfg)).First(x => x.Codigo == codigo && x.Situacao != SituacaoVerificacao.Ok);

    [Fact]
    public void VariasEstrategias_CadaUmaResolveAVerificacaoSemPiorarAViga()
    {
        var v = Exemplo("ex1");
        var alvo = NaoOk(v, "K13");   // abertura de fissuras
        var r = CorrecaoViga.Propor(v, alvo.Codigo, alvo.Descricao, Cfg);
        Assert.True(r.Propostas.Count >= 2, r.Mensagem);
        Assert.Equal("", r.Mensagem);
        foreach (var p in r.Propostas)
        {
            var depois = RespostaJanelaViga.Verificacoes(CalculoJanelaViga.Rodar(p.Viga, Cfg));
            Assert.All(depois.Where(x => x.Codigo == "K13"), x => Assert.Equal(SituacaoVerificacao.Ok, x.Situacao));
            Assert.Equal(p.NaoDepois, depois.Count(x => x.Situacao == SituacaoVerificacao.NaoAtende));
            Assert.True(p.NaoDepois < p.NaoAntes, p.Efeito);
            Assert.Contains("→", p.Mudanca);
        }
        // a melhor primeiro; a viga do pedido não é alterada
        Assert.True(r.Propostas.First().NaoDepois <= r.Propostas.Last().NaoDepois);
        Assert.Equal(Exemplo("ex1").Valores.Numero("H"), v.Valores.Numero("H"));
        Assert.Equal(Exemplo("ex1").Valores.Numero("Fck"), v.Valores.Numero("Fck"));
    }

    [Fact]
    public void UmaSoEstrategia_NoMenorPassoQueResolve()
    {
        var v = Exemplo("ex6");
        var alvo = NaoOk(v, "G2");   // cobrimento de 1,5 cm na protendida
        var r = CorrecaoViga.Propor(v, alvo.Codigo, alvo.Descricao, Cfg);
        var p = Assert.Single(r.Propostas);
        Assert.Equal("cob", p.Id);
        Assert.Equal(3.5, p.Viga.Valores.Numero("CobFundo"), 6);
        Assert.Contains("1,5 → 3,5 cm", p.Mudanca);
        // um passo antes ainda não atende: 3,5 cm é o menor
        var antes = v.Copia();
        foreach (string n in new[] { "CobFundo", "CobTopo", "CobLateral", "CobPontas" }) antes.Valores[n] = "3";
        Assert.Contains(RespostaJanelaViga.Verificacoes(CalculoJanelaViga.Rodar(antes, Cfg)), x => x.Codigo == "G2" && x.Situacao != SituacaoVerificacao.Ok);
    }

    [Fact]
    public void SemEstrategia_DevolveAMensagemComADica()
    {
        var v = Exemplo("ex3");
        var alvo = NaoOk(v, "K20");   // gancho dos estribos: só no desenho
        var r = CorrecaoViga.Propor(v, alvo.Codigo, alvo.Descricao, Cfg);
        Assert.Empty(r.Propostas);
        Assert.StartsWith("Nenhuma correção automática resolve esta verificação", r.Mensagem);
        Assert.False(string.IsNullOrWhiteSpace(alvo.Dica));
        Assert.Contains(alvo.Dica, r.Mensagem);
    }

    [Fact]
    public void VerificacaoQueJaAtendeOuNaoExiste_NaoPropoeNada()
    {
        var v = Exemplo("ex1");
        Assert.Contains("já atende", CorrecaoViga.Propor(v, "K1", "", Cfg).Mensagem);
        Assert.Contains("não está mais na lista", CorrecaoViga.Propor(v, "ZZ9", "", Cfg).Mensagem);
    }

    [Fact]
    public void Protendida_PropostasMexemNaProtensaoENoIcamento()
    {
        var v = Exemplo("ex4");
        v.Valores[DEB.Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.ParTopoAto] = DEB.Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.TopoAtoLimita;   // D85: com o padrão (pode fissurar) a K49 sai "conferir"
        var alvo = NaoOk(v, "K49");   // tração no topo no içamento
        var r = CorrecaoViga.Propor(v, alvo.Codigo, alvo.Descricao, Cfg);
        var ids = r.Propostas.Select(p => p.Id).ToList();
        Assert.Contains("alcas-", ids);
        Assert.Contains("fcj", ids);
        Assert.All(r.Propostas, p => Assert.True(p.NaoDepois < p.NaoAntes, p.Efeito));
    }

    [Fact]
    public void Assunto_SaiDoGrupoDaVerificacao()
    {
        Assert.Equal(EstrategiasCorrecaoViga.Flexao, EstrategiasCorrecaoViga.Assunto("K1", "Cálculo — Flexão"));
        Assert.Equal(EstrategiasCorrecaoViga.Ato, EstrategiasCorrecaoViga.Assunto("KP3", "Protensão — Ato da protensão"));
        Assert.Equal(EstrategiasCorrecaoViga.TensoesServico, EstrategiasCorrecaoViga.Assunto("KP16", "Protensão — Serviço"));
        Assert.Equal(EstrategiasCorrecaoViga.Cobrimento, EstrategiasCorrecaoViga.Assunto("G2", "Cobrimento"));
        Assert.Equal(EstrategiasCorrecaoViga.Dente, EstrategiasCorrecaoViga.Assunto("D3", "Dente esquerdo"));
        Assert.Equal(EstrategiasCorrecaoViga.Outro, EstrategiasCorrecaoViga.Assunto("X1", "Grupo novo"));
        // assunto desconhecido tenta o catálogo inteiro; ids sem repetição
        Assert.Equal(EstrategiasCorrecaoViga.Todas.Count, EstrategiasCorrecaoViga.Para("X1", "Grupo novo").Count());
        Assert.Equal(EstrategiasCorrecaoViga.Todas.Count, EstrategiasCorrecaoViga.Todas.Select(e => e.Id).Distinct().Count());
    }

    [Fact]
    public void Servico_PedidoCorrigirDevolveAVigaAlteradaEATabelaTemOBotao()
    {
        var s = new ServicoJanelaViga(new HospedeiroDemonstracao(ExemplosJanelaViga.Vigas()));
        ValorJson Pedir(ValorJson m) => Json.Ler(s.Receber(Json.Gravar(m.Definir("id", 1).Definir("unidades", "tf"), false)));
        var viga = Pedir(ValorJson.NovoObjeto().Definir("pedido", "ler").Definir("idViga", "ex6"))["viga"];
        var res = Pedir(ValorJson.NovoObjeto().Definir("pedido", "calcular").Definir("viga", viga))["resultado"];
        // o botão só aparece nas linhas que não estão OK
        string verif = res["relatorio"]["abas"].Itens.First(a => a["id"].Texto == "verif")["html"].Texto;
        Assert.Contains("data-corr=\"G2\"", verif);
        int linhasNaoOk = verif.Split(new[] { "data-sit=\"nao\"", "data-sit=\"conf\"" }, System.StringSplitOptions.None).Length - 1;
        Assert.Equal(linhasNaoOk, verif.Split(new[] { "data-corr=" }, System.StringSplitOptions.None).Length - 1);
        Assert.Contains(".rel .tbv .ccorr{display:none}", PaginaJanelaViga.Html());

        var alvo = NaoOk(Exemplo("ex6"), "G2");
        var r = Pedir(ValorJson.NovoObjeto().Definir("pedido", "corrigir").Definir("viga", viga).Definir("codigo", "G2").Definir("descricao", alvo.Descricao));
        Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
        var p = Assert.Single(r["propostas"].Itens);
        Assert.Equal("Aumentar o cobrimento", p["titulo"].Texto);
        Assert.StartsWith("NÃO ATENDE", p["efeito"].Texto);
        Assert.Equal("3.5", p["viga"]["valores"]["CobFundo"].Texto);
        // a viga devolvida calcula e a verificação fica OK
        var res2 = Pedir(ValorJson.NovoObjeto().Definir("pedido", "calcular").Definir("viga", p["viga"]));
        Assert.True(res2["ok"].Booleano, res2["erro"]?.Texto);
        string verif2 = res2["resultado"]["relatorio"]["abas"].Itens.First(a => a["id"].Texto == "verif")["html"].Texto;
        Assert.DoesNotContain("data-corr=\"G2\"", verif2);

        var semCodigo = Pedir(ValorJson.NovoObjeto().Definir("pedido", "corrigir").Definir("viga", viga));
        Assert.False(semCodigo["ok"].Booleano);
    }
}
