using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

public class PreviaPilarPreMoldadoTests
{
    private static ValoresTemplate ValoresPadrao() => new ValoresTemplate(new TemplatePilarPreMoldado().Parametros);

    [Fact]
    public void PreviaValidaParaPadrao()
    {
        var previa = new PreviaPilarPreMoldado(ValoresPadrao(), new ConfiguracaoArmadura());
        Assert.True(previa.Valido);
        Assert.NotNull(previa.Resultado);
        Assert.NotNull(previa.Modelo);
    }

    [Fact]
    public void PreviaContemAvisosDoTemplate()
    {
        var previa = new PreviaPilarPreMoldado(ValoresPadrao(), new ConfiguracaoArmadura());
        // o template do pilar padrão não gera avisos de validação, mas pode gerar avisos de detalhamento
        Assert.NotNull(previa.Avisos);
    }
}
