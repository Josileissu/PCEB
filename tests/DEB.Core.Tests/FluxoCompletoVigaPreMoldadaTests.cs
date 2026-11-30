using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Caso de referência completo da viga pré-moldada: fluxo modelo → prévia → resultado.</summary>
public class FluxoCompletoVigaPreMoldadaTests
{
    private static ValoresTemplate ValoresPadrao() => new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);

    [Fact]
    public void FluxoCompletoVigaPadrao()
    {
        var v = ValoresPadrao();
        var cfg = new ConfiguracaoArmadura { AlturaTextoMm = 2 };
        var previa = new PreviaVigaPreMoldada(v, cfg);

        Assert.True(previa.Valido);
        Assert.NotNull(previa.Modelo);
        Assert.NotNull(previa.Resultado);
        Assert.True(previa.Resultado.Contornos.Count > 0, "Sem contornos");
        Assert.True(previa.Resultado.Barras.Count > 0, "Sem barras");
        Assert.True(previa.Resultado.Textos.Count > 0, "Sem textos");
        Assert.True(previa.Resultado.Cotas.Count > 0, "Sem cotas");
        Assert.True(previa.Resultado.Faixas.Count > 0, "Sem faixas");
        Assert.True(previa.Resultado.Verificacoes.Count > 0, "Sem verificações");
        Assert.NotNull(previa.Avisos);
    }

    [Fact]
    public void FluxoCompletoVigaComAba()
    {
        var v = ValoresPadrao();
        v["Aba"] = TemplateVigaPreMoldada.AbaDois;
        v["AbaLargura"] = "15";
        v["AbaAltura"] = "15";
        var cfg = new ConfiguracaoArmadura { AlturaTextoMm = 2 };
        var previa = new PreviaVigaPreMoldada(v, cfg);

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
