using DEB.Core.Configuracao.Projeto;
using DEB.Core.Elementos.Contencao;
using Xunit;

namespace DEB.Core.Tests;

public class FluxoCompletoMuroArrimoTests
{
    [Fact]
    public void FluxoCompletoMuroPadrao()
    {
        var previa = new PreviaMuroArrimo(new DadosMuro(), new ConfiguracaoProjeto());
        Assert.True(previa.Valido);
        Assert.NotNull(previa.Modelo);
        Assert.NotNull(previa.Resultado);
        Assert.True(previa.Resultado.Forcas.Count > 0);
        Assert.True(previa.Resultado.Verificacoes.Count > 0);
        Assert.NotNull(previa.Avisos);
    }
}
