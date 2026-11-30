using DEB.Core.Configuracao.Projeto;
using DEB.Core.Elementos.Contencao;
using Xunit;

namespace DEB.Core.Tests;

public class MuroArrimoModeloTests
{
    [Fact]
    public void VolumePositivo()
    {
        var modelo = MuroArrimoModelo.De(new DadosMuro());
        Assert.True(modelo.Volume() > 0);
    }

    [Fact]
    public void SecaoComAreaPositiva()
    {
        var modelo = MuroArrimoModelo.De(new DadosMuro());
        Assert.True(modelo.Secao.Area > 0);
    }

    [Fact]
    public void DadosPadraoValidos()
    {
        var modelo = MuroArrimoModelo.De(new DadosMuro());
        Assert.Empty(modelo.Validar());
    }

    [Fact]
    public void DaConfiguracao()
    {
        var modelo = MuroArrimoModelo.DaConfiguracao(new ConfiguracaoProjeto());
        Assert.NotNull(modelo.Dados);
        Assert.True(modelo.Volume() > 0);
    }

    [Fact]
    public void DadosInvalidosGeramErros()
    {
        var dados = new DadosMuro { AlturaFuste = 0, EspessuraTopo = 0, EspessuraBase = 0.1, EspessuraSapata = 0 };
        var modelo = MuroArrimoModelo.De(dados);
        Assert.NotEmpty(modelo.Validar());
    }
}
