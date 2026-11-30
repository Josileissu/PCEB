using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

public class VigaPreMoldadaModeloTests
{
    private static ValoresTemplate ValoresPadrao() => new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);

    [Fact]
    public void FabricaTemExtremidades()
    {
        var modelo = VigaPreMoldadaModelo.De(ValoresPadrao());
        Assert.NotNull(modelo.ExtE);
        Assert.NotNull(modelo.ExtD);
        Assert.Equal(20, modelo.B);
        Assert.Equal(75, modelo.H);
        Assert.Equal(466, modelo.L);
    }

    [Fact]
    public void VolumeIgualAoTemplate()
    {
        var v = ValoresPadrao();
        var modelo = VigaPreMoldadaModelo.De(v);
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new System.Collections.Generic.List<string>());
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new System.Collections.Generic.List<string>());
        var aba = TemplateVigaPreMoldada.LerAba(v, v.Numero("H"), v.Numero("L"), e, d, new System.Collections.Generic.List<string>());
        var ress = TemplateVigaPreMoldada.LerRessalto(v, v.Numero("B"), v.Numero("H"), new System.Collections.Generic.List<string>());
        double vol = TemplateVigaPreMoldada.Volume(v.Numero("B"), v.Numero("H"), v.Numero("L"), e, d) + aba.VolumeCm3 / 1e6 + ress.VolumeCm3(v.Numero("L")) / 1e6;
        Assert.Equal(vol, modelo.Volume(), 9);
    }

    [Fact]
    public void CentroDeGravidadeIgualAoTemplate()
    {
        var v = ValoresPadrao();
        var modelo = VigaPreMoldadaModelo.De(v);
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new System.Collections.Generic.List<string>());
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new System.Collections.Generic.List<string>());
        var aba = TemplateVigaPreMoldada.LerAba(v, v.Numero("H"), v.Numero("L"), e, d, new System.Collections.Generic.List<string>());
        double cg = TemplateVigaPreMoldada.CentroDeGravidade(v.Numero("B"), v.Numero("H"), v.Numero("L"), e, d, aba);
        Assert.Equal(cg, modelo.CentroDeGravidade(), 9);
    }

    [Fact]
    public void ModeloInvalidoQuandoDimensaoPequena()
    {
        var modelo = new VigaPreMoldadaModelo { B = 5, H = 5, L = 10 };
        Assert.NotEmpty(modelo.Validar());
    }

    [Fact]
    public void ModeloPadraoValido()
    {
        var modelo = VigaPreMoldadaModelo.De(ValoresPadrao());
        Assert.Empty(modelo.Validar());
    }
}
