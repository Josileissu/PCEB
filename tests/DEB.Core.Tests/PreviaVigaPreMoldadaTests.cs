using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

public class PreviaVigaPreMoldadaTests
{
    private static ValoresTemplate ValoresPadrao() => new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);

    [Fact]
    public void PreviaValidaParaPadrao()
    {
        var previa = new PreviaVigaPreMoldada(ValoresPadrao(), new ConfiguracaoArmadura());
        Assert.True(previa.Valido);
        Assert.NotNull(previa.Resultado);
        Assert.NotNull(previa.Modelo);
    }
}
