using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Fundacao.Bloco;
using DEB.Core.Motor;
using DEB.Core.Motor.Entrada;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Fluxo completo do bloco sobre estacas: valores → elemento → motor → modelo → prévia → resultado.</summary>
[Collection("Pilar")]
public class FluxoCompletoBlocoEstacasTests
{
    private static ValoresTemplate ValoresPadrao() => new ValoresTemplate(new TemplateBlocoEstacas().Parametros);

    [Fact]
    public void FluxoCompletoBlocoPadrao()
    {
        var previa = new PreviaBlocoEstacas(ValoresPadrao(), new ConfiguracaoArmadura());

        Assert.True(previa.Valido);
        Assert.NotNull(previa.Modelo);
        Assert.NotNull(previa.Resultado);
        Assert.True(previa.Modelo.Posicoes.Count > 0, "Modelo sem posições");
        Assert.True(previa.Resultado.Contornos.Count > 0, "Sem contornos");
        Assert.True(previa.Resultado.Barras.Count > 0, "Sem barras");
        Assert.True(previa.Resultado.Textos.Count > 0, "Sem textos");
        Assert.True(previa.Resultado.Cotas.Count > 0, "Sem cotas");
        Assert.True(previa.Resultado.Faixas.Count > 0, "Sem faixas");
        Assert.NotNull(previa.Avisos);
    }

    [Fact]
    public void PreviaDoElementoUsaOPerfilDeFabricaQuandoNaoInformado()
    {
        var elemento = ConversorBloco.DeValores(ValoresPadrao());
        var previa = new PreviaBlocoEstacas(elemento, null, null);

        Assert.True(previa.Valido);
        Assert.True(previa.Resultado.Contornos.Count > 0, "Sem contornos");
        Assert.True(previa.Resultado.Barras.Count > 0, "Sem barras");
    }

    [Fact]
    public void BlocoDeUmaEstacaSemPrincipal()
    {
        var v = ValoresPadrao();
        v["NEstX"] = "1";
        v["NEstY"] = "1";

        var previa = new PreviaBlocoEstacas(v, new ConfiguracaoArmadura());

        Assert.True(previa.Valido);
        Assert.Null(previa.Modelo.Posicao("principal_x"));
        Assert.NotNull(previa.Modelo.Posicao("estribo_vertical_y"));
        Assert.True(previa.Resultado.Contornos.Count > 0, "Sem contornos");
        Assert.True(previa.Resultado.Barras.Count > 0, "Sem barras");
    }

    [Fact]
    public void BlocoTriangularDeTresEstacas()
    {
        var v = ValoresPadrao();
        v["Arranjo"] = TemplateBlocoEstacas.Triangulo;
        v["NEstX"] = "3";
        v["NEstY"] = "1";
        v["DiamEstaca"] = "50";
        v["EspX"] = "150";
        v["DistFace"] = "40";

        var previa = new PreviaBlocoEstacas(v, new ConfiguracaoArmadura());

        Assert.True(previa.Valido);
        Assert.NotNull(previa.Modelo.Posicao("principal_lado1"));
        Assert.True(previa.Resultado.Contornos.Count > 0, "Sem contornos");
        Assert.True(previa.Resultado.Barras.Count > 0, "Sem barras");
    }

    [Fact]
    public void ValidacaoDoModeloChegaNaPrevia()
    {
        var v = ValoresPadrao();
        v["PilarEx"] = "200";   // pilar muito fora do bloco: o motor avisa

        var previa = new PreviaBlocoEstacas(v, new ConfiguracaoArmadura());

        Assert.True(previa.Valido);   // avisos não bloqueiam a geração
        Assert.Contains(previa.Validar(), a => a.Contains("pilar"));
        Assert.Contains(previa.Avisos, a => a.Contains("pilar"));
    }
}
