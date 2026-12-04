using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.PreMoldado;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>NBR 6118 18.2.4: barras protegidas pelo estribo poligonal (até 20φt do canto, no máximo duas por canto) e os suplementares.</summary>
public class SuplementaresPilarTests
{
    /// <summary>n barras por face num quadrado de lado útil s (centros das barras de canto a canto), origem 0.</summary>
    private static List<(double X, double Y)> Quadrado(double s, int n)
    {
        var l = new List<(double, double)>();
        for (int i = 0; i < n; i++) { double x = s * i / (n - 1); l.Add((x, 0)); l.Add((x, s)); }
        for (int j = 1; j < n - 1; j++) { double y = s * j / (n - 1); l.Add((0, y)); l.Add((s, y)); }
        return l;
    }

    [Fact]
    public void BarraAte20PhiTDoCantoEstaProtegida()
    {
        // 3 por face, meio a 11 cm do canto; φt 6,3 → 20φt = 12,6 cm
        var b = Quadrado(22, 3);
        Assert.Empty(SuplementaresPilar.Desprotegidas(b, new[] { SuplementaresPilar.Externo(b) }, 6.3));
        // meio a 13 cm: as 4 do meio ficam sem proteção
        b = Quadrado(26, 3);
        Assert.Equal(4, SuplementaresPilar.Desprotegidas(b, new[] { SuplementaresPilar.Externo(b) }, 6.3).Count);
    }

    [Fact]
    public void MaisDeDuasBarrasNoTrechoDe20PhiT()
    {
        // 6 por face a 4 cm (lado 20): do canto, 4, 8 e 12 cm ≤ 12,6 — três no trecho: nenhum canto garante (leitura literal)
        var b = Quadrado(20, 6);
        var d = SuplementaresPilar.Desprotegidas(b, new[] { SuplementaresPilar.Externo(b) }, 6.3);
        Assert.Equal(16, d.Count);
        // 5 por face a 5 cm (lado 20): 5 e 10 no trecho de cada canto (duas), 15 também ≤ 12,6? não: 15 > 12,6 → todas garantidas
        b = Quadrado(20, 5);
        Assert.Empty(SuplementaresPilar.Desprotegidas(b, new[] { SuplementaresPilar.Externo(b) }, 6.3));
    }

    [Fact]
    public void GramposEstriboInternoELosango()
    {
        var b = Quadrado(41.7, 4); // 50 × 50 com 4 φ20 por face: intermediárias a 13,9 cm do canto
        var g = SuplementaresPilar.Montar(TipoSuplementar.Grampos, b, 6.3);
        Assert.Equal(8, g.SemSuplementar);
        Assert.Equal(4, g.Amarras.Count);
        Assert.Empty(g.Desprotegidas);
        var e = SuplementaresPilar.Montar(TipoSuplementar.EstriboInterno, b, 6.3);
        Assert.Equal(2, e.Amarras.Count(a => a.Fechada));
        Assert.Empty(e.Desprotegidas);
        Assert.Empty(e.Avisos);
        // losango com número par de barras por face: não há barra no meio → aviso e grampos
        var l = SuplementaresPilar.Montar(TipoSuplementar.Losango, b, 6.3);
        Assert.NotEmpty(l.Avisos);
        Assert.Empty(l.Desprotegidas);
        // 3 por face, meio longe do canto: um losango resolve as 4
        var b3 = Quadrado(52, 3);
        var l3 = SuplementaresPilar.Montar(TipoSuplementar.Losango, b3, 6.3);
        Assert.Single(l3.Amarras);
        Assert.True(l3.Amarras[0].Fechada);
        Assert.Empty(l3.Desprotegidas);
        // nenhum: só avisa
        var n = SuplementaresPilar.Montar(TipoSuplementar.Nenhum, b3, 6.3);
        Assert.Equal(4, n.Desprotegidas.Count);
    }

    [Fact]
    public void EixoDoSuplementarEncostaNasBarras()
    {
        var a = new AmarraSuplementar { Tipo = TipoSuplementar.EstriboInterno };
        a.Pontos.AddRange(new[] { (10.0, 0.0), (20.0, 0.0), (20.0, 30.0), (10.0, 30.0) });
        var e = SuplementaresPilar.Eixo(a, 20, 6.3);   // afasta 1 + 0,315 cm
        Assert.Equal(10 - 1.315, e.Min(p => p.X), 6);
        Assert.Equal(30 + 1.315, e.Max(p => p.Y), 6);
        var l = new AmarraSuplementar { Tipo = TipoSuplementar.Losango };
        l.Pontos.AddRange(new[] { (10.0, 0.0), (20.0, 10.0), (10.0, 20.0), (0.0, 10.0) });
        var el = SuplementaresPilar.Eixo(l, 20, 6.3);
        // vértice de baixo desce r·√2
        Assert.Equal(-1.315 * Math.Sqrt(2), el.Min(p => p.Y), 6);
        Assert.Equal("Sim", SuplementaresPilar.Texto(SuplementaresPilar.Ler("sim")));
        Assert.Equal(TipoSuplementar.Nenhum, SuplementaresPilar.Ler("Não"));
        // grampo em S ("caranguejo"): mesmo arranjo dos grampos, forma própria na relação
        Assert.Equal(TipoSuplementar.GrampoS, SuplementaresPilar.Ler(SuplementaresPilar.Texto(TipoSuplementar.GrampoS)));
        Assert.Equal(TipoSuplementar.GrampoS, SuplementaresPilar.Ler("caranguejo"));
        Assert.Equal(TipoSuplementar.Grampos, SuplementaresPilar.Ler("Grampos nas barras"));
        var b = Quadrado(41.7, 4);
        var s = SuplementaresPilar.Montar(TipoSuplementar.GrampoS, b, 6.3);
        Assert.Equal(4, s.Amarras.Count);
        Assert.Empty(s.Desprotegidas);
        Assert.All(s.Amarras, q => Assert.StartsWith("S", q.Forma));
    }
}
