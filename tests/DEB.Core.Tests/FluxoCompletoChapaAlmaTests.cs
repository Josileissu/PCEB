using DEB.Core.Elementos.Metalica;
using DEB.Core.Elementos.Metalica.Ligacoes;
using DEB.Core.Normas.Verificacao;
using System.Linq;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Fluxo completo da ligação por chapa de alma: modelo → validação → prévia → resultado.</summary>
[Collection("Pilar")]
public class FluxoCompletoChapaAlmaTests
{
    private static DadosChapaAlma DadosPadrao(PerfilI vigaDef = null, AcoEstrutural acoViga = null, AcoEstrutural acoChapa = null,
                                            TipoParafuso parafuso = null, int n = 3, double s = 75, double tp = 9.5,
                                            double ev = 38, double ehChapa = 40, double ehViga = 40, double a = 75,
                                            double perna = 6, double fw = 485, PerfilI pilar = null)
    {
        var viga = vigaDef ?? new PerfilI("W310x38.7", 300, 300, 15, 10, 5, false);
        var vigaFinal = pilar != null ? new PerfilI("W500x100", 500, 500, 20, 12, 6, false) : viga;
        return new DadosChapaAlma
        {
            Viga = pilar != null ? new PerfilI("W500x100", 500, 500, 20, 12, 6, false) : vigaFinal,
            AcoViga = acoViga ?? new AcoEstrutural { Nome = "A992", Fy = 345, Fu = 450 },
            AcoChapa = acoChapa ?? new AcoEstrutural { Nome = "A36", Fy = 250, Fu = 400 },
            Parafuso = parafuso ?? TipoParafuso.Lista[2],
            N = n, S = s, Tp = tp, Ev = ev, EhChapa = ehChapa, EhViga = ehViga,
            A = a, Perna = perna, Fw = fw,
        };
    }

    [Fact]
    public void ChapaPadraoComPilar()
    {
        var pilar = new PerfilI("W500x100", 500, 500, 20, 12, 6, false);
        var dados = DadosPadrao(pilar: pilar);
        var casos = new[] { ("ELU 1", 50.0, 0.0), ("ELU 2", 80.0, 10.0) };
        var modelo = ChapaAlmaModelo.De(dados, casos, pilar: pilar);
        var previa = new PreviaChapaAlma(modelo);
        Assert.True(previa.Valido, "Previa não válida: " + string.Join("; ", previa.Validar()));
        Assert.NotNull(previa.Resultado);
        Assert.True(previa.Resultado.Verificacoes.Count > 0, "Sem verificações");
        Assert.Contains(previa.Resultado.Verificacoes, v => v.Codigo.StartsWith("LC"));
    }

    [Fact]
    public void ChapaSemPilar()
    {
        var dados = DadosPadrao();
        var modelo = ChapaAlmaModelo.De(dados);
        var previa = new PreviaChapaAlma(modelo);
        Assert.True(previa.Valido, "Previa não válida: " + string.Join("; ", previa.Validar()));
        Assert.NotNull(previa.Resultado);
        // Geometria sem pilar ainda deve gerar resultado
        Assert.True(previa.Geometria.Count > 0, "Sem geometria sem pilar");
    }

    [Fact]
    public void ChapaComEsforcoAlto()
    {
        var dados = DadosPadrao();
        // Ajusta parâmetros para chapa alta: aumentar Ev e N para aumentar a altura
        dados.Ev = 200;
        dados.N = 10;
        dados.S = 50;
        dados.EhChapa = 60;
        var casos = new[] { ("ELU 1", 150.0, 20.0), ("ELU 2", 200.0, 30.0) }.ToList();
        var modelo = ChapaAlmaModelo.De(dados, casos);
        var previa = new PreviaChapaAlma(modelo);
        Assert.True(previa.Valido, "Previa não válida: " + string.Join("; ", previa.Validar()));
        Assert.NotNull(previa.Resultado);
        // Pelo menos algumas verificações devem sair
        Assert.True(previa.Resultado.Verificacoes.Count > 0, "Sem verificações com esforço alto");
    }

    [Fact]
    public void ChapaSemCasos()
    {
        var dados = DadosPadrao();
        var modelo = ChapaAlmaModelo.De(dados);
        var previa = new PreviaChapaAlma(modelo);
        // Valido deve avisar sobre falta de casos, mas não bloqueia
        Assert.Contains(previa.Validar(), a => a.Contains("casos de esforços"));
        Assert.True(previa.Valido, "Previa deveria continuar mesmo sem casos");
    }

    [Fact]
    public void GeometriaParidadeMontagem()
    {
        var dados = DadosPadrao();
        var modelo = ChapaAlmaModelo.De(dados);
        var geometria = modelo.Geometria();
        Assert.True(geometria.Count > 0, "Sem geometria montada");
        // Verifica que há caixas de chapa, solda e parafuso
        var temChapa = geometria.Any(c => c.Papel == PapelSolido.Chapa);
        var temSolda = geometria.Any(c => c.Papel == PapelSolido.Solda);
        var temParafuso = geometria.Any(c => c.Papel == PapelSolido.Parafuso);
        Assert.True(temChapa, "Sem caixa de chapa na geometria");
        Assert.True(temSolda, "Sem caixa de solda na geometria");
        Assert.True(temParafuso, "Sem caixa de parafuso na geometria");
    }

    [Fact]
    public void ModeloInvalido_Nulo()
    {
        var modelo = new ChapaAlmaModelo();
        var previa = new PreviaChapaAlma(modelo);
        Assert.False(previa.Valido);
        // Avisos sobre dados não informados
        Assert.Contains(previa.Validar(), a => a.Contains("Viga") || a.Contains("Aço") || a.Contains("Dados"));
    }
}
