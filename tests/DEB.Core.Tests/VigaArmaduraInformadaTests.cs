using System;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// D84: com "Verificar com a armadura longitudinal informada" = Sim, o cálculo confere as barras da lista (inferior, superior, pele) em vez
/// de propor outras — a flexão, a protensão e a ancoragem no apoio passam a depender do que foi digitado. Com Não (o padrão), nada muda.
/// </summary>
[Collection("Pilar")]
public class VigaArmaduraInformadaTests
{
    private const string UmaFiada = "1|4|12.7|0|0|14";

    private static ResultadoCalculoViga Protendida(string longitudinais, bool informada)
    {
        var v = VigaProtensaoCalculoTests.Viga(UmaFiada, x =>
        {
            x["Longitudinais"] = longitudinais;
            x[TemplateVigaPreMoldada.ParLongInformada] = informada ? "Sim" : "Não";
        });
        var ent = VigaProtensaoCalculoTests.Rotulada();
        return CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, null), null, null, AnaliseViga.Rodar(v, ent));
    }

    private static ResultadoCalculoViga Armada(string longitudinais, bool informada)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40";
        v["Longitudinais"] = longitudinais;
        v[TemplateVigaPreMoldada.ParLongInformada] = informada ? "Sim" : "Não";
        return CalculoViga.Calcular(v, new CargasViga { G = 20, Q = 15 });
    }

    private static ResultadoVerificacao Item(ResultadoCalculoViga r, string cod) =>
        r.Verificacoes.Where(x => x.Codigo == cod).OrderByDescending(x => x.Situacao).First();

    [Fact]
    public void Padrao_ContinuaAProposta()
    {
        var r = Protendida("Inferior|2|25|1|0|0||;Superior|2|10|1|0|0||", false);
        Assert.False(r.Inferior.Informada);
        Assert.True(r.Inferior.Area < 9);   // a proposta não segue os 2 ø25 digitados
        Assert.Equal(SituacaoVerificacao.Ok, Item(r, "K1").Situacao);
    }

    [Fact]
    public void Protendida_VerificaAInferiorDigitada()
    {
        var pouca = Protendida("Inferior|2|8|1|0|0||;Superior|2|10|1|0|0||", true);
        Assert.True(pouca.Inferior.Informada);
        Assert.Equal(2 * Math.PI * 0.64 / 4, pouca.Inferior.Area, 6);
        Assert.Equal(SituacaoVerificacao.NaoAtende, Item(pouca, "K1").Situacao);
        Assert.Contains("informada", Item(pouca, "K1").Descricao);
        Assert.Contains(pouca.Memoria.SelectMany(m => m.Linhas), l => l.StartsWith("Armadura informada"));
        // a proposta devolvida ao desenho mantém as barras digitadas
        Assert.Contains("Inferior|2|8|1|0|0", pouca.Proposta["Longitudinais"]);

        var muita = Protendida("Inferior|4|20|1|0|0||;Superior|2|10|1|0|0||", true);
        Assert.Equal(4 * Math.PI * 4 / 4, muita.Inferior.Area, 6);
        Assert.Equal(SituacaoVerificacao.Ok, Item(muita, "K1").Situacao);
        // a ancoragem no apoio (KP31) e o ELU da protensão usam a armadura digitada
        Assert.NotEqual(Item(pouca, "KP31").Valor, Item(muita, "KP31").Valor);
        Assert.True(muita.MRd > pouca.MRd);
    }

    [Fact]
    public void Protendida_BitolasMisturadasSomamAArea()
    {
        var r = Protendida("Inferior|2|16|1|0|0||;Inferior|1|12.5|1|0|0||;Superior|2|10|1|0|0||", true);
        Assert.Equal(2 * Math.PI * 2.56 / 4 + Math.PI * 1.5625 / 4, r.Inferior.Area, 6);
        Assert.Equal(16, r.Inferior.Bitola);
        Assert.Equal(3, r.Inferior.N1);
        Assert.Contains("Inferior|1|12.5|1|0|0", r.Proposta["Longitudinais"]);
    }

    [Fact]
    public void Armada_AncoragemNoApoioDependeDaInferiorDigitada()
    {
        var pouca = Armada("Inferior|2|10|1|0|0||;Superior|2|10|1|0|0||", true);
        Assert.Equal(SituacaoVerificacao.NaoAtende, Item(pouca, "K1").Situacao);
        var muita = Armada("Inferior|4|20|1|0|0||;Superior|2|10|1|0|0||", true);
        Assert.Equal(SituacaoVerificacao.Ok, Item(muita, "K1").Situacao);
        Assert.NotEqual(Item(pouca, "K8").Valor, Item(muita, "K8").Valor);
        Assert.Equal(SituacaoVerificacao.Ok, Item(muita, "K8").Situacao);
    }

    [Fact]
    public void Superior_FicaADigitadaEAK4Acusa()
    {
        var prop = Armada("Inferior|4|20|1|0|0||;Superior|2|5|1|0|0||", false);
        var inf = Armada("Inferior|4|20|1|0|0||;Superior|2|5|1|0|0||", true);
        Assert.Contains("Superior|2|5|", inf.Proposta["Longitudinais"]);
        // se a proposta trocou a superior, a informada tem de acusar na K4
        if (!prop.Proposta["Longitudinais"].Contains("Superior|2|5|"))
            Assert.Equal(SituacaoVerificacao.NaoAtende, Item(inf, "K4").Situacao);
    }

    [Fact]
    public void SemInferiorNaLista_AK1Acusa()
    {
        var r = Armada("Superior|2|10|1|0|0||", true);
        Assert.Null(r.Inferior);
        Assert.Equal(SituacaoVerificacao.NaoAtende, Item(r, "K1").Situacao);
    }
}
