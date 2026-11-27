using DEB.Core.Modelo;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Linhas de chamada editadas à mão (27/11/2026): as pontas ficam onde o usuário pôs.</summary>
public class LinhaChamadaEditadaTests
{
    private static DadosFaixa Indicacao() => new DadosFaixa
    {
        Tipo = TipoFaixa.Indicacao, Referencias = { (100, 0), (200, 0) },
    };

    [Fact]
    public void SetaMovidaViraAReferencia()
    {
        var f = Indicacao();
        // só a seta (início) saiu do lugar; a ponta junto ao texto está onde o plugin a põe
        Assert.True(f.RegistrarLinhaEditada(1, (230, 5), (150, 50), (150, 50), (140, 50)));
        Assert.Equal((230.0, 5.0), f.Referencias[1]);
        Assert.Equal((100.0, 0.0), f.Referencias[0]);
        Assert.Empty(f.PontasNoTexto);
    }

    [Fact]
    public void PontaJuntoAoTextoFicaRelativaAoTexto()
    {
        var f = Indicacao();
        Assert.True(f.RegistrarLinhaEditada(0, (100, 0), (130, 70), (150, 50), (140, 50)));
        Assert.Equal((-10.0, 20.0), f.PontaNoTexto(0));
        Assert.Null(f.PontaNoTexto(1));
        Assert.Equal((100.0, 0.0), f.Referencias[0]);
        // nova edição da mesma linha troca o registro (não acumula)
        Assert.True(f.RegistrarLinhaEditada(0, (100, 0), (145, 60), (130, 70), (140, 50)));
        Assert.Single(f.PontasNoTexto);
        Assert.Equal((5.0, 10.0), f.PontaNoTexto(0));
    }

    [Fact]
    public void SemMudancaNaoGrava()
    {
        var f = Indicacao();
        Assert.False(f.RegistrarLinhaEditada(0, (100, 0), (150, 50), (150, 50), (140, 50)));
        // linha do patamar e índice inválido: continuam calculados
        Assert.False(f.RegistrarLinhaEditada(1000, (0, 0), (1, 1), (5, 5), (0, 0)));
        Assert.False(f.RegistrarLinhaEditada(-1, (0, 0), (1, 1), (5, 5), (0, 0)));
    }

    [Fact]
    public void CorteComChamadaGuardaSoAPontaJuntoAoTexto()
    {
        // o lado do corte é o círculo (calculado): a referência não existe, só a ponta junto ao texto fica
        var f = new DadosFaixa { Tipo = TipoFaixa.CorteChamada };
        Assert.True(f.RegistrarLinhaEditada(0, (10, 10), (60, 40), (50, 40), (45, 40)));
        Assert.Empty(f.Referencias);
        Assert.Equal((15.0, 0.0), f.PontaNoTexto(0));
    }

    [Fact]
    public void PontasSobrevivemAoXDataEAoDeslocamento()
    {
        var f = Indicacao();
        f.RegistrarLinhaEditada(1, (230, 5), (130, 70), (150, 50), (140, 50));
        var g = CodecDados.DecodificarFaixa(CodecDados.Codificar(f));
        Assert.Equal(f.Referencias, g.Referencias);
        Assert.Equal((-10.0, 20.0), g.PontaNoTexto(1));
        // MOVE do conjunto: as referências andam, a ponta continua relativa ao texto
        g.Deslocar(50, 0);
        Assert.Equal((280.0, 5.0), g.Referencias[1]);
        Assert.Equal((-10.0, 20.0), g.PontaNoTexto(1));
        // faixa antiga (sem o campo) lê sem pontas
        Assert.Empty(CodecDados.DecodificarFaixa(CodecDados.Codificar(Indicacao())).PontasNoTexto);
    }
}
