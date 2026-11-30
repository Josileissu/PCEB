using DEB.Core.Geometria;
using DEB.Core.Geometria.Secao;
using Xunit;

namespace DEB.Core.Tests;

public class ElementoLinearTests
{
    [Fact]
    public void VolumeBase()
    {
        var e = new ElementoLinear { Secao = SecaoTransversal.Retangular(50, 50), Comprimento = 100 };
        Assert.Equal(50 * 50 * 100 / 1e6, e.Volume(), 9);
    }

    [Fact]
    public void VolumeComFeature()
    {
        var e = new ElementoLinear
        {
            Secao = SecaoTransversal.Retangular(50, 50), Comprimento = 100,
            Features = { new FeatureLocal { Posicao = 10, Comprimento = 20, Secao = SecaoTransversal.Retangular(20, 30) } },
        };
        Assert.Equal((50 * 50 * 100 + 20 * 30 * 20) / 1e6, e.Volume(), 9);
    }

    [Fact]
    public void FeatureSemSecaoNaoMudaVolume()
    {
        var e = new ElementoLinear
        {
            Secao = SecaoTransversal.Retangular(50, 50), Comprimento = 100,
            Features = { new FeatureLocal { Posicao = 10, Comprimento = 20 } },
        };
        Assert.Equal(50 * 50 * 100 / 1e6, e.Volume(), 9);
    }

    [Fact]
    public void RecorteSubtraiVolume()
    {
        var e = new ElementoLinear
        {
            Secao = SecaoTransversal.Retangular(20, 60), Comprimento = 600,
            Features = { new FeatureLocal { Posicao = 0, Comprimento = 25, Secao = SecaoTransversal.Retangular(20, 30), Recorte = true } },
        };
        Assert.Equal((20 * 60 * 600 - 20 * 30 * 25) / 1e6, e.Volume(), 9);
    }

    [Fact]
    public void FeaturesOrdenadas()
    {
        var e = new ElementoLinear
        {
            Secao = SecaoTransversal.Retangular(50, 50), Comprimento = 100,
            Features = { new FeatureLocal { Posicao = 30 }, new FeatureLocal { Posicao = 10 } },
        };
        Assert.Equal(10, e.FeaturesOrdenadas()[0].Posicao);
        Assert.Equal(30, e.FeaturesOrdenadas()[1].Posicao);
    }
}
