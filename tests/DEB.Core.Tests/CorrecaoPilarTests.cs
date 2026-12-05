using System.Linq;
using DEB.Core.Elementos.Pilar.Janela;
using DEB.Core.Persistencia;
using Xunit;
using Xunit.Abstractions;

namespace DEB.Core.Tests;

/// <summary>Botão "Corrigir" da janela do pilar (05/12/2026; o mesmo da viga, D66).</summary>
[Collection("Pilar")]
public class CorrecaoPilarTests
{
    private readonly ITestOutputHelper _saida;
    public CorrecaoPilarTests(ITestOutputHelper saida) { _saida = saida; }

    private static DadosPilarJanela Galpao() => ExemplosJanelaPilar.Pilares()[0].Copia();

    private static VerificacaoPilar NaoOk(CalculoJanelaPilar c, string grupo, string trecho) =>
        c.Verificacoes.First(v => v.Grupo == grupo && v.Item.Contains(trecho) && v.Situacao != "ok");

    [Fact]
    public void EspacamentoDosEstribos_EstribosMaisProximosNoMenorPasso()
    {
        var d = Galpao();
        double sMax = System.Math.Min(20, System.Math.Min(System.Math.Min(d.B, d.H), 12 * d.PhiL / 10));
        d.St = sMax + 3;   // corrente acima do máximo de 18.4.3
        var c0 = CalculoJanelaPilar.Rodar(d);
        var alvo = NaoOk(c0, CorrecaoPilar.GEstribos, "s ≤");
        var r = CorrecaoPilar.Propor(d, alvo.Grupo, alvo.Item, c0);
        _saida.WriteLine($"{r.Calculos} cálculos, {r.Milissegundos} ms: " + string.Join(" | ", r.Propostas.Select(p => $"{p.Id}: {p.Mudanca} ({p.Efeito})")));
        var p = r.Propostas.FirstOrDefault(q => q.Id == "s-");
        Assert.True(p != null, r.Mensagem);
        double esperado = CorrecaoPilar.EspacamentosEst.First(x => x <= sMax + 1e-9);   // o maior espaçamento usual que atende
        Assert.Equal(esperado, p.Dados.St, 9);
        Assert.All(p.Calculo.Verificacoes.Where(v => v.Grupo == alvo.Grupo && v.Item == alvo.Item), v => Assert.Equal("ok", v.Situacao));
        Assert.True(p.NaoDepois <= p.NaoAntes);
        Assert.Equal(sMax + 3, d.St, 9);   // os dados do pedido não mudam
    }

    [Fact]
    public void BitolaLongitudinalPequena_BitolaMaiorOuSugerida()
    {
        var d = Galpao();
        d.PhiL = 8;
        var c0 = CalculoJanelaPilar.Rodar(d);
        var alvo = NaoOk(c0, CorrecaoPilar.GLong, "φℓ ≥");
        var r = CorrecaoPilar.Propor(d, alvo.Grupo, alvo.Item, c0);
        _saida.WriteLine($"{r.Calculos} cálculos, {r.Milissegundos} ms: " + string.Join(" | ", r.Propostas.Select(p => $"{p.Id}: {p.Mudanca} ({p.Efeito})")));
        Assert.Contains(r.Propostas, q => q.Id == "phiL+" && q.Dados.PhiL >= 10);
        Assert.All(r.Propostas, q => Assert.True(q.NaoDepois <= q.NaoAntes));
        Assert.True(r.Propostas.First().NaoDepois <= r.Propostas.Last().NaoDepois);
    }

    [Fact]
    public void SemEstrategia_Mensagem()
    {
        var r = CorrecaoPilar.Propor(Galpao(), "Consolos", "Consolo 1: qualquer");
        Assert.Empty(r.Propostas);
        Assert.NotEqual("", r.Mensagem);
    }

    [Fact]
    public void BotaoSoOndeHaCorrecao()
    {
        Assert.False(CorrecaoPilar.TemCorrecao("Consolos", "Consolo 1 (CT), face 3: Armadura do tirante"));
        Assert.False(CorrecaoPilar.TemCorrecao("Cálice e ligações", "qualquer"));
        Assert.True(CorrecaoPilar.TemCorrecao(CorrecaoPilar.GEstribos, "s ≤ mín(20 cm; menor dimensão; 12·φℓ) — corrente"));
        Assert.True(CorrecaoPilar.TemCorrecao(CorrecaoPilar.GFlexo, "Aproveitamento máximo Md/MRd"));
        Assert.True(CorrecaoPilar.TemCorrecao(CorrecaoPilar.GDim, "Menor dimensão da seção"));
    }

    [Fact]
    public void ServicoCorrigir_DevolveOPilarAlterado()
    {
        var d = Galpao();
        d.St = 40;
        var c0 = CalculoJanelaPilar.Rodar(d);
        var alvo = NaoOk(c0, CorrecaoPilar.GEstribos, "s ≤");
        var srv = new ServicoJanelaPilar(new HospedeiroDemonstracaoPilar(ExemplosJanelaPilar.Pilares()));
        var msg = ValorJson.NovoObjeto().Definir("id", 1).Definir("pedido", "corrigir").Definir("pilar", ContratoJanelaPilar.ParaJson(d))
            .Definir("grupo", alvo.Grupo).Definir("item", alvo.Item);
        var resp = Json.Ler(srv.Receber(Json.Gravar(msg, indentado: false)));
        Assert.True(resp["ok"].Booleano, resp["erro"]?.Texto);
        Assert.True(resp["propostas"].Quantidade >= 1, resp["mensagem"].Texto);
        var p0 = resp["propostas"][0];
        Assert.Contains("→", p0["mudanca"].Texto);
        var volta = ContratoJanelaPilar.DeJson(p0["pilar"]);
        Assert.Equal(d.Id, volta.Id);
        Assert.Equal("s-", p0["id"].Texto);
        Assert.True(volta.St < 40);
        _saida.WriteLine($"{resp["calculos"].Numero} cálculos, {resp["ms"].Numero} ms: {p0["mudanca"].Texto}");
    }
}
