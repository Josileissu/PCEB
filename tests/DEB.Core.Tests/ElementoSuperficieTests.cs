using DEB.Core.Geometria;
using Xunit;

namespace DEB.Core.Tests;

public class ElementoSuperficieTests
{
    [Fact]
    public void AreaRetangulo()
    {
        var s = new ElementoSuperficie
        {
            Contorno = new() { (0, 0), (100, 0), (100, 50), (0, 50) },
            Espessura = 10,
        };
        Assert.Equal(5000, s.Area());
        Assert.Equal(5000 * 10 / 1e6, s.Volume(), 9);
    }

    [Fact]
    public void AreaComAbertura()
    {
        var s = new ElementoSuperficie
        {
            Contorno = new() { (0, 0), (100, 0), (100, 50), (0, 50) },
            Aberturas = { new() { (20, 10), (40, 10), (40, 30), (20, 30) } },
            Espessura = 10,
        };
        Assert.Equal(5000 - 400, s.Area());
    }

    [Fact]
    public void VolumeSolido()
    {
        var s = new ElementoSuperficie { Contorno = new() { (0, 0), (100, 0), (100, 50), (0, 50) }, Espessura = 10 };
        var v = new SolidoExtrudado { Base = s, Altura = 40 };
        Assert.Equal(5000 * 40 / 1e6, v.Volume(), 9);
    }
}
