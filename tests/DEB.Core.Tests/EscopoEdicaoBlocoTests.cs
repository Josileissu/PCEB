using System.Collections.Generic;
using DEB.Core.RelacaoAco;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>RA com um bloco em edição (27/11/2026): só mudam as relações que listam o bloco ou um bloco que o contém.</summary>
public class EscopoEdicaoBlocoTests
{
    [Fact]
    public void BlocoEOsQueOContem()
    {
        // detalhamento P1 inserido solto e dentro da prancha PR1
        var b = EscopoEdicaoBloco.Blocos("P1", new[] { new[] { "P1" }, new[] { "PR1", "P1" } });
        Assert.True(b.SetEquals(new[] { "P1", "PR1" }));
        // sem inserções: só ele
        Assert.Single(EscopoEdicaoBloco.Blocos("P2", new string[0][]));
    }

    [Fact]
    public void SoAsTabelasQueListamOBloco()
    {
        var b = EscopoEdicaoBloco.Blocos("P1", new[] { new[] { "PR1", "P1" } });
        Assert.True(EscopoEdicaoBloco.TabelaAfetada(new List<string> { "p1" }, b));          // RA parcial do bloco (nome sem caixa)
        Assert.True(EscopoEdicaoBloco.TabelaAfetada(new List<string> { "PR1", "V3" }, b));   // RA do bloco que o contém
        Assert.False(EscopoEdicaoBloco.TabelaAfetada(new List<string>(), b));               // RA do desenho inteiro: fica
        Assert.False(EscopoEdicaoBloco.TabelaAfetada(new List<string> { "P2" }, b));        // outro bloco
    }
}
