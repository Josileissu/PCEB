using DEB.Core.Elementos.Metalica;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Fluxo completo do perfil I: modelo → validação → prévia → resultado.</summary>
[Collection("Pilar")]
public class FluxoCompletoPerfilITests
{
    [Fact]
    public void PerfilPadraoComAcaoETresCasos()
    {
        var modelo = PerfilIModelo.De("W 310 x 38,7", "A992", new ComprimentosBarra { Lx = 600, Ly = 600, Lz = 600, Lb = 600, Cb = 1.0 },
            new[] { new EsforcosAco { Nome = "C1", N = 100, Mx = 5000, My = 3000, Vy = 100, Vx = 0 } });
        var previa = new PreviaPerfilI(modelo);
        Assert.True(previa.Valido, "Previa não válida: " + string.Join("; ", previa.Validar()));
        Assert.NotNull(previa.Resultado);
        Assert.True(previa.Resultado.Verificacoes.Count > 0, "Sem verificações");
        Assert.Contains(previa.Resultado.Verificacoes, v => v.Codigo.StartsWith("MT"));
    }

    [Fact]
    public void PerfilSemAcao()
    {
        var modelo = PerfilIModelo.De("W 310 x 38,7", null, new ComprimentosBarra { Lx = 600, Ly = 600, Lz = 600, Lb = 600, Cb = 1.0 });
        var previa = new PreviaPerfilI(modelo);
        Assert.False(previa.Valido);
        Assert.Contains(previa.Validar(), a => a.Contains("Aço"));
    }

    [Fact]
    public void PerfilSemCasosDeFlambagem()
    {
        var modelo = PerfilIModelo.De("W 310 x 38,7", "A992 (50 ksi)", new ComprimentosBarra { Lx = 600, Ly = 600, Lz = 600, Lb = 600, Cb = 1.0 });
        var previa = new PreviaPerfilI(modelo);
        // Valido deve ser falso porque não há casos de esforços, mas a prévia pode continuar
        Assert.Contains(previa.Validar(), a => a.Contains("casos de esforços"));
    }

    [Fact]
    public void GeometriaParidadeSecaoI()
    {
        var modelo = PerfilIModelo.De("W 310 x 38,7", "A992 (50 ksi)", new ComprimentosBarra { Lx = 600, Ly = 600, Lz = 600, Lb = 600, Cb = 1.0 });
        Assert.NotNull(modelo.Secao);
        Assert.True(modelo.Volume() > 0);
        Assert.True(modelo.Massa() > 0);
        var elemento = modelo.Elemento;
        Assert.NotNull(elemento);
        Assert.True(elemento.Comprimento > 0);
    }

    [Fact]
    public void PerfilInvalido_Nulo()
    {
        var modelo = new PerfilIModelo();
        var previa = new PreviaPerfilI(modelo);
        Assert.False(previa.Valido);
        Assert.Contains(previa.Validar(), a => a.Contains("Perfil"));
    }
}
