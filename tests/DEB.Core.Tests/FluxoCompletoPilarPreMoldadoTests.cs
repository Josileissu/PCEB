using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Caso de referência completo do pilar pré-moldado: fluxo modelo → prévia → resultado.</summary>
public class FluxoCompletoPilarPreMoldadoTests
{
    private static ValoresTemplate ValoresPadrao() => new ValoresTemplate(new TemplatePilarPreMoldado().Parametros);

    [Fact]
    public void FluxoCompletoPilarPadrao()
    {
        var v = ValoresPadrao();
        var cfg = new ConfiguracaoArmadura { AlturaTextoMm = 2 };
        var previa = new PreviaPilarPreMoldado(v, cfg);

        // modelo válido
        Assert.True(previa.Valido);
        Assert.NotNull(previa.Modelo);

        // resultado gerado
        Assert.NotNull(previa.Resultado);
        Assert.True(previa.Resultado.Contornos.Count > 0, "Sem contornos");
        Assert.True(previa.Resultado.Barras.Count > 0, "Sem barras");
        Assert.True(previa.Resultado.Textos.Count > 0, "Sem textos");
        Assert.True(previa.Resultado.Cotas.Count > 0, "Sem cotas");
        Assert.True(previa.Resultado.Faixas.Count > 0, "Sem faixas");
        Assert.True(previa.Resultado.Verificacoes.Count > 0, "Sem verificações");

        // avisos do modelo e do template consolidados
        Assert.NotNull(previa.Avisos);
    }

    [Fact]
    public void FluxoCompletoComConsolos()
    {
        var v = ValoresPadrao();
        v["Consolos"] = "P61|1 e 3|592.5|0";
        var cfg = new ConfiguracaoArmadura { AlturaTextoMm = 2 };
        var previa = new PreviaPilarPreMoldado(v, cfg);

        Assert.True(previa.Valido);
        Assert.NotNull(previa.Resultado);
        Assert.True(previa.Resultado.Contornos.Count > 0);
        Assert.True(previa.Resultado.Barras.Count > 0);
        Assert.True(previa.Resultado.Textos.Count > 0);
        Assert.True(previa.Resultado.Cotas.Count > 0);
        Assert.True(previa.Resultado.Faixas.Count > 0);
        Assert.True(previa.Resultado.Verificacoes.Count > 0);
    }
}
