using System;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// D86: viga com 2º estágio — a armadura superior pode ir no topo da peça, abaixo da capa (opção "SupNaPeca"). Na protendida o cálculo liga
/// sozinho (no ato e no içamento a capa ainda não existe) e dimensiona as barras; na armada fica o padrão de sempre (só o porta-estribo).
/// </summary>
[Collection("Pilar")]
public class VigaSuperiorNaPecaTests
{
    private const string UmaFiada = "1|4|12.7|0|0|14";   // sem cordoalha em cima: tração no topo no ato

    private static void Capa(ValoresTemplate v) { v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10"; }

    private static ResultadoCalculoViga Protendida(Action<ValoresTemplate> ajustar = null)
    {
        var v = VigaProtensaoCalculoTests.Viga(UmaFiada, x => { Capa(x); x[TemplateVigaPreMoldada.ParTopoAto] = TemplateVigaPreMoldada.TopoAtoFissura; ajustar?.Invoke(x); });
        var ent = VigaProtensaoCalculoTests.Rotulada();
        return CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, null), null, null, AnaliseViga.Rodar(v, ent));
    }

    private static ResultadoVerificacao Item(ResultadoCalculoViga r, string cod) =>
        r.Verificacoes.Where(x => x.Codigo == cod).OrderByDescending(x => x.Situacao).First();

    private static ResultadoTemplate Desenho(ValoresTemplate v) => new TemplateVigaPreMoldada().Gerar(v, new ConfiguracaoArmadura());

    [Fact]
    public void ProtendidaComCapa_OCalculoPoeASuperiorNaPeca()
    {
        var r = Protendida();
        Assert.Equal("Sim", r.Proposta[TemplateVigaPreMoldada.ParSupNaPeca]);
        // a K4 e a KP7 conferem as barras do topo da peça (não o porta-estribo, que fica na capa) e elas bastam
        var k4 = Item(r, "K4");
        Assert.DoesNotContain("porta-estribo", k4.Descricao);
        Assert.Equal(SituacaoVerificacao.Ok, k4.Situacao);
        Assert.Equal(SituacaoVerificacao.Ok, Item(r, "KP7").Situacao);
        Assert.Contains(r.ResumoProposta(), l => l.StartsWith("Superior:"));
        Assert.Contains(r.Memoria.SelectMany(m => m.Linhas), l => l.StartsWith("Viga protendida com 2º estágio"));
        // o desenho da proposta leva a superior na peça e o porta-estribo na capa; a nota do capeamento fala só da negativa
        var d = Desenho(r.Proposta);
        Assert.Contains(d.Textos, t => t.Texto.StartsWith("ARMADURA SUPERIOR /") || t.Texto == "ARMADURA SUPERIOR");
        Assert.Contains(d.Barras, b => b.Nome == "portaestribo");
        Assert.Contains(d.Textos, t => t.Texto.StartsWith("ARMADURA NEGATIVA NO DETALHE DO CAPEAMENTO DA LAJE"));
        Assert.DoesNotContain(d.Avisos, a => a.Contains("(Superior)") && a.Contains("capeamento da laje"));
    }

    [Fact]
    public void ProtendidaComCapa_SemLinhaSuperiorNaLista_AProposataCria()
    {
        var r = Protendida(x => x["Longitudinais"] = "Inferior|3|16|1|0|0||");
        Assert.Contains("Superior|", r.Proposta["Longitudinais"]);
        Assert.Equal(SituacaoVerificacao.Ok, Item(r, "K4").Situacao);
    }

    [Fact]
    public void ProtendidaComCapa_ArmaduraInformadaRespeitaAOpcao()
    {
        const string lista = "Inferior|4|16|1|0|0||;Superior|2|8|1|0|0||";
        // opção desligada: como antes, só o porta-estribo
        var nao = Protendida(x => { x["Longitudinais"] = lista; x[TemplateVigaPreMoldada.ParLongInformada] = "Sim"; });
        Assert.Equal("Não", nao.Proposta[TemplateVigaPreMoldada.ParSupNaPeca]);
        Assert.Contains("porta-estribo", Item(nao, "K4").Descricao);
        // opção ligada: as barras digitadas vão na peça e a KP7 reprova os 2 ø8
        var sim = Protendida(x => { x["Longitudinais"] = lista; x[TemplateVigaPreMoldada.ParLongInformada] = "Sim"; x[TemplateVigaPreMoldada.ParSupNaPeca] = "Sim"; });
        Assert.DoesNotContain("porta-estribo", Item(sim, "K4").Descricao);
        Assert.Equal(SituacaoVerificacao.NaoAtende, Item(sim, "KP7").Situacao);
        Assert.Contains("Superior|2|8|", sim.Proposta["Longitudinais"]);
    }

    [Fact]
    public void ArmadaComCapa_ContinuaSoOPortaEstribo()
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40"; Capa(v);
        var r = CalculoViga.Calcular(v, new CargasViga { G = 20, Q = 15 });
        Assert.Equal("Não", r.Proposta[TemplateVigaPreMoldada.ParSupNaPeca]);
        Assert.Contains("porta-estribo", Item(r, "K4").Descricao);
        var d = Desenho(r.Proposta);
        Assert.DoesNotContain(d.Textos, t => t.Texto.StartsWith("ARMADURA SUPERIOR /") || t.Texto == "ARMADURA SUPERIOR");
        Assert.Contains(d.Textos, t => t.Texto.StartsWith("ARMADURA SUPERIOR NO DETALHE DO CAPEAMENTO DA LAJE"));
        // com a opção ligada à mão, a superior da lista entra na peça
        v[TemplateVigaPreMoldada.ParSupNaPeca] = "Sim";
        Assert.Contains(Desenho(v).Textos, t => t.Texto.StartsWith("ARMADURA SUPERIOR /") || t.Texto == "ARMADURA SUPERIOR");
    }

    [Fact]
    public void SemCapa_AOpcaoNaoMudaNada()
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        Assert.True(TemplateVigaPreMoldada.SuperiorNaPeca(v));
        Capa(v);
        Assert.False(TemplateVigaPreMoldada.SuperiorNaPeca(v));
    }
}
