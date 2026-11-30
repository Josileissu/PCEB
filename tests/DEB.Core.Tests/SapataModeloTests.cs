using DEB.Core.Elementos.Fundacao.Sapata;
using Xunit;

namespace DEB.Core.Tests;

public class SapataModeloTests
{
    [Fact]
    public void VolumeSemColarinho()
    {
        var m = new SapataModelo { B = 100, L = 100, H = 30, Cobrimento = 3 };
        Assert.Equal(100 * 100 * 30 / 1e6, m.Volume(), 9);
    }

    [Fact]
    public void VolumeComColarinho()
    {
        var m = SapataModelo.Padrao();
        double v = 100 * 100 * 30 - 50 * 50 * 15;
        Assert.Equal(v / 1e6, m.Volume(), 9);
    }

    [Fact]
    public void PadraoValido()
    {
        var m = SapataModelo.Padrao();
        Assert.Empty(m.Validar());
    }

    [Fact]
    public void SapataSemColarinho()
    {
        var m = new SapataModelo { B = 100, L = 100, H = 30, Cobrimento = 3 };
        Assert.False(m.TemColarinho);
        Assert.Empty(m.Validar());
    }

    [Fact]
    public void ColarinhoInvalido()
    {
        var m = new SapataModelo { B = 50, L = 50, H = 20, Cobrimento = 3, ColarinhoB = 60, ColarinhoL = 60, ColarinhoH = 60 };
        Assert.NotEmpty(m.Validar());
    }
}
