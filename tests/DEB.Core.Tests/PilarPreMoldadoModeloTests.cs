using System;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Modelo canônico do pilar pré-moldado (D26/D28): geometria, cobrimentos, zonas, armadura e verificações.</summary>
public class PilarPreMoldadoModeloTests
{
    private static ValoresTemplate ValoresPadrao() => new ValoresTemplate(new TemplatePilarPreMoldado().Parametros);

    [Fact]
    public void VolumeTotalSemConsolos()
    {
        var modelo = new PilarPreMoldadoModelo { B = 50, H = 50, L = 1390.5, Chanfro = 0 };
        Assert.Equal(3.476, modelo.Volume(), 3);
        Assert.Equal(3.476, modelo.VolumeTotal(), 3);
    }

    [Fact]
    public void AlturaCGSemConsolos()
    {
        var modelo = new PilarPreMoldadoModelo { B = 50, H = 50, L = 1390.5, Chanfro = 0 };
        Assert.Equal(695.25, modelo.AlturaCG(), 6);
    }

    [Fact]
    public void PosicoesLongitudinaisDoPadrao()
    {
        var v = ValoresPadrao();
        double L = v.Numero("L");
        var cob = TemplatePilarPreMoldado.Cobrimentos(v);
        var zonas = TemplatePilarPreMoldado.LerZonas(v, cob[5], L - cob[4], L, new System.Collections.Generic.List<string>());
        var linhas = TemplatePilarPreMoldado.LerLongitudinais(v, cob[5], L - cob[4], new System.Collections.Generic.List<string>());
        var modelo = new PilarPreMoldadoModelo
        {
            B = v.Numero("B"), H = v.Numero("H"), L = L, Chanfro = v.Numero("Chanfro"),
            Cobrimentos = cob, Zonas = zonas, Linhas = linhas,
        };
        var pos = modelo.PosicoesLongitudinais(5, zonas.Max(z => z.Bitola));
        Assert.True(pos.Definido);
        Assert.Equal(12, pos.PorLinha.Values.Sum(b => b.Count));
    }

    [Fact]
    public void VerificarArmaduraAdicionaVerificacoes()
    {
        var v = ValoresPadrao();
        double L = v.Numero("L");
        var cob = TemplatePilarPreMoldado.Cobrimentos(v);
        var zonas = TemplatePilarPreMoldado.LerZonas(v, cob[5], L - cob[4], L, new System.Collections.Generic.List<string>());
        var linhas = TemplatePilarPreMoldado.LerLongitudinais(v, cob[5], L - cob[4], new System.Collections.Generic.List<string>());
        var modelo = new PilarPreMoldadoModelo
        {
            B = v.Numero("B"), H = v.Numero("H"), L = L, Chanfro = v.Numero("Chanfro"),
            Cobrimentos = cob, Zonas = zonas, Linhas = linhas,
        };
        var r = new ResultadoTemplate();
        modelo.VerificarArmadura(r, v);
        Assert.True(r.Verificacoes.Count > 0);
    }

    [Fact]
    public void FabricaDeValoresTemZonasELinhas()
    {
        var v = ValoresPadrao();
        var modelo = PilarPreMoldadoModelo.De(v);
        Assert.Equal(v.Numero("B"), modelo.B);
        Assert.Equal(v.Numero("H"), modelo.H);
        Assert.Equal(v.Numero("L"), modelo.L);
        Assert.True(modelo.Zonas.Count > 0);
        Assert.True(modelo.Linhas.Count > 0);
        Assert.Empty(modelo.Validar());
    }

    [Fact]
    public void ModeloInvalidoQuandoDimensaoPequena()
    {
        var modelo = new PilarPreMoldadoModelo { B = 5, H = 5, L = 10, Chanfro = 0 };
        Assert.NotEmpty(modelo.Validar());
    }
}
