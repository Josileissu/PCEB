using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// D85: a opção "Tração no topo no ato da protensão". Pode fissurar (o padrão, critério de fábrica) = passar de 1,2·fctm,j sai "conferir",
/// com aviso, e a armadura superior (KP7) decide; Limitar = a verificação simplificada da NBR 6118 (17.2.4.3.2 b), "não atende".
/// </summary>
[Collection("Pilar")]
public class VigaTopoFissuradoTests
{
    private const string UmaFiada = "1|4|12.7|0|0|14";   // sem cordoalha em cima: 3,25 MPa de tração no topo no ato

    private static ResultadoCalculoViga Calcular(string opcao, string longitudinais = null)
    {
        var v = VigaProtensaoCalculoTests.Viga(UmaFiada, x =>
        {
            if (opcao == null) x[TemplateVigaPreMoldada.ParTopoAto] = new TemplateVigaPreMoldada().Parametros.First(p => p.Nome == TemplateVigaPreMoldada.ParTopoAto).Padrao;
            else x[TemplateVigaPreMoldada.ParTopoAto] = opcao;
            if (longitudinais != null) { x["Longitudinais"] = longitudinais; x[TemplateVigaPreMoldada.ParLongInformada] = "Sim"; }
        });
        var ent = VigaProtensaoCalculoTests.Rotulada();
        return CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, null), null, null, AnaliseViga.Rodar(v, ent));
    }

    private static ResultadoVerificacao Item(ResultadoCalculoViga r, string cod) =>
        r.Verificacoes.Where(x => x.Codigo == cod).OrderByDescending(x => x.Situacao).First();

    [Fact]
    public void Padrao_PodeFissurar_ConferirComAviso()
    {
        Assert.True(TemplateVigaPreMoldada.TopoPodeFissurarNoAto(new DEB.Core.Motor.ValoresTemplate(new TemplateVigaPreMoldada().Parametros)));
        var r = Calcular(null);
        var kp3 = Item(r, "KP3");
        Assert.Equal(SituacaoVerificacao.Conferir, kp3.Situacao);
        Assert.Contains("topo fissurado", kp3.Descricao);
        Assert.Contains("KP7", kp3.Dica);
        Assert.Single(r.Avisos, a => a.StartsWith("Topo fissurado no ato da protensão"));
        // a armadura superior proposta cobre a tração do ato: a KP7 atende
        Assert.Equal(SituacaoVerificacao.Ok, Item(r, "KP7").Situacao);
    }

    [Fact]
    public void Limitar_NaoAtendeSemAviso()
    {
        var r = Calcular(TemplateVigaPreMoldada.TopoAtoLimita);
        Assert.Equal(SituacaoVerificacao.NaoAtende, Item(r, "KP3").Situacao);
        Assert.DoesNotContain(r.Avisos, a => a.StartsWith("Topo fissurado"));
    }

    [Fact]
    public void PodeFissurar_ArmaduraSuperiorInsuficienteNaoAtende()
    {
        // armadura informada (D84) com pouca superior: a fissura é admitida, mas a KP7 reprova
        var r = Calcular(TemplateVigaPreMoldada.TopoAtoFissura, "Inferior|4|16|1|0|0||;Superior|2|8|1|0|0||");
        Assert.Equal(SituacaoVerificacao.Conferir, Item(r, "KP3").Situacao);
        Assert.Equal(SituacaoVerificacao.NaoAtende, Item(r, "KP7").Situacao);
    }

    [Fact]
    public void AsDuasOpcoes_MesmaArmaduraEMesmasTensoes()
    {
        var a = Calcular(TemplateVigaPreMoldada.TopoAtoFissura); var b = Calcular(TemplateVigaPreMoldada.TopoAtoLimita);
        Assert.Equal(Item(a, "KP3").Valor, Item(b, "KP3").Valor);
        Assert.Equal(a.Proposta["Longitudinais"], b.Proposta["Longitudinais"]);
    }
}
