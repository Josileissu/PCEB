using System;
using System.Linq;
using DEB.Core.Elementos.Pilar.Calculo;
using DEB.Core.Pecas;
using Xunit;
using Xunit.Abstractions;

namespace DEB.Core.Tests;

/// <summary>
/// Método geral da 2ª ordem local (D75): pilar em balanço conferido com o OpenSees (Gabaritos/opensees_metodo_geral.py:
/// fibras, Concrete01 com 1,10·fcd, Steel01, P-Delta, forceBeamColumn e dispBeamColumn) e com a solução fechada elástica.
/// </summary>
public class MetodoGeralTests
{
    private readonly ITestOutputHelper _saida;
    public MetodoGeralTests(ITestOutputHelper saida) { _saida = saida; }

    /// <summary>40 × 40, 12 ∅16 (4 por face), fck 40, CA-50 — a seção do gabarito do OpenSees.</summary>
    private static SecaoArmada Pilar40()
    {
        var s = new SecaoArmada { Concreto = SecaoPoligonal.Retangulo(40, 40), FckMPa = 40, FykMPa = 500, GamaC = 1.4, GamaS = 1.15 };
        double[] p = { 4.9, 14.97, 25.03, 35.1 };
        foreach (var y in p) { s.Barras.Add((y, 4.9, 16)); s.Barras.Add((y, 35.1, 16)); }
        foreach (var z in new[] { 14.97, 25.03 }) { s.Barras.Add((4.9, z, 16)); s.Barras.Add((35.1, z, 16)); }
        return s;
    }

    private static EntradaMetodoGeral Balanco(SecaoArmada s, double l, double p, double hz, double hy = 0)
    {
        var e = new EntradaMetodoGeral { Secao = s, L = l, Segmentos = 80 };
        e.Cargas.Add(new CargaPilar { X = l, N = p, Hz = hz, Hy = hy });
        return e;
    }

    [Theory]
    [InlineData(600, 800, 10, 1.2783, 7022.65)]
    [InlineData(1000, 300, 6, 11.4973, 9449.20)]
    public void IgualAoOpenSees(double l, double p, double h, double topoRef, double mBaseRef)
    {
        var r = MetodoGeral.Calcular(Balanco(Pilar40(), l, p, h));
        Assert.True(r.Convergiu, r.Falha);
        _saida.WriteLine($"L={l} P={p} H={h}: topo {r.Topo.W:0.0000} cm (OpenSees {topoRef}, {(r.Topo.W / topoRef - 1) * 100:+0.00;-0.00} %), " +
                         $"M base {r.Base.MyTot:0.0} kN·cm (OpenSees {mBaseRef}, {(r.Base.MyTot / mBaseRef - 1) * 100:+0.00;-0.00} %), {r.Iteracoes} iterações, " +
                         $"λ = {r.LambdaZ:0}, aproveitamento {r.AproveitamentoMax:0.00}");
        Assert.True(Math.Abs(r.Topo.W - topoRef) < 0.015 * topoRef, $"topo {r.Topo.W:0.0000} × {topoRef}");
        Assert.True(Math.Abs(r.Base.MyTot - mBaseRef) < 0.01 * mBaseRef, $"M base {r.Base.MyTot:0.00} × {mBaseRef}");
        // 2ª ordem: momento na base = H·L + P·Δtopo (equilíbrio na posição deformada)
        Assert.True(Math.Abs(r.Base.MyTot - (h * l + p * r.Topo.W)) < 1e-4 * mBaseRef);
        Assert.Equal(h * l, r.Base.My1, 6);
    }

    /// <summary>Vinculações conferidas com o OpenSees (função pilar do gabarito): P no topo, H no meio ou no topo.</summary>
    [Theory]
    [InlineData("biapoiado", 1000, 1500, 500, 10, 0.42331, 3134.97, 0, 0)]
    [InlineData("engaste-apoio", 1200, 1500, 600, 10, 0.29077, 2142.95, 2586.42, 0)]
    [InlineData("balanço travado", 1000, 500, 1000, 6, 0.69536, 3347.68, 1688.78, -16.0729)]
    public void VinculacoesIguaisAoOpenSees(string caso, double l, double p, double xh, double h, double uRef, double mMeioRef, double mBaseRef, double rTravRef)
    {
        var e = new EntradaMetodoGeral { Secao = Pilar40(), L = l, Segmentos = 80 };
        e.Cargas.Add(new CargaPilar { X = l, N = p });
        e.Cargas.Add(new CargaPilar { X = xh, Hz = h });
        if (caso == "biapoiado") e.Vinculacao = Vinculacao.Biapoiado;
        else if (caso == "engaste-apoio") e.Vinculacao = Vinculacao.EngasteApoio;
        else e.Apoios.Add(new ApoioPilar { X = l / 2, DeslZ = Vinculo.Fixo, Nome = "travamento" });
        var r = MetodoGeral.Calcular(e);
        Assert.True(r.Convergiu, r.Falha);
        double u = caso == "balanço travado" ? r.Topo.W : r.Em(l / 2).W;
        double mMeio = Math.Abs(r.Em(l / 2).MyTot), mBase = Math.Abs(r.Base.MyTot);
        _saida.WriteLine($"{caso}: u {u:0.00000} (OpenSees {uRef}, {(u / uRef - 1) * 100:+0.00;-0.00} %), M meio {mMeio:0.00} ({mMeioRef}, " +
                         $"{(mMeio / mMeioRef - 1) * 100:+0.00;-0.00} %), M base {mBase:0.00} ({mBaseRef}), {r.Iteracoes} iterações, λ = {r.LambdaZ:0}");
        Assert.True(Math.Abs(u - uRef) < 0.015 * uRef, $"u {u:0.00000} × {uRef}");
        Assert.True(Math.Abs(mMeio - mMeioRef) < 0.01 * mMeioRef, $"M meio {mMeio:0.00} × {mMeioRef}");
        Assert.True(Math.Abs(mBase - mBaseRef) < 0.01 * Math.Max(mBaseRef, mMeioRef), $"M base {mBase:0.00} × {mBaseRef}");
        if (rTravRef != 0)
        {
            var rt = r.Reacoes.Single(a => a.Nome == "travamento");
            Assert.True(Math.Abs(rt.Rz - rTravRef) < 0.01 * Math.Abs(rTravRef), $"reação no travamento {rt.Rz:0.000} × {rTravRef}");
        }
        // equilíbrio das forças horizontais: soma das reações + H = 0
        Assert.True(Math.Abs(r.Reacoes.Sum(a => a.Rz) + h) < 1e-3 * h, "Σ Rz + H");
    }

    [Fact]
    public void MolaRigidaIgualAoTravamentoEMolaNulaIgualAoBalanco()
    {
        EntradaMetodoGeral Caso(ApoioPilar a)
        {
            var e = Balanco(Pilar40(), 1000, 300, 6);
            if (a != null) e.Apoios.Add(a);
            return e;
        }
        var fixo = MetodoGeral.Calcular(Caso(new ApoioPilar { X = 500, DeslZ = Vinculo.Fixo }));
        var rigida = MetodoGeral.Calcular(Caso(new ApoioPilar { X = 500, DeslZ = Vinculo.Mola, KZ = 1e7 }));
        var nula = MetodoGeral.Calcular(Caso(new ApoioPilar { X = 500, DeslZ = Vinculo.Mola, KZ = 0 }));
        var bal = MetodoGeral.Calcular(Balanco(Pilar40(), 1000, 300, 6));
        Assert.True(fixo.Convergiu && rigida.Convergiu && nula.Convergiu && bal.Convergiu, $"fixo: {fixo.Falha} | rígida: {rigida.Falha} | nula: {nula.Falha} | balanço: {bal.Falha}");
        Assert.True(Math.Abs(rigida.Topo.W - fixo.Topo.W) < 0.005 * fixo.Topo.W);
        Assert.True(Math.Abs(nula.Topo.W - bal.Topo.W) < 1e-6 * bal.Topo.W);
        // uma mola intermediária fica entre os dois
        var media = MetodoGeral.Calcular(Caso(new ApoioPilar { X = 500, DeslZ = Vinculo.Mola, KZ = 2 }));
        Assert.True(media.Topo.W < bal.Topo.W && media.Topo.W > fixo.Topo.W);
    }

    [Fact]
    public void BaseRotuladaSemTravamentoEMecanismo()
    {
        var e = Balanco(Pilar40(), 600, 800, 10);
        e.Vinculacao = Vinculacao.Personalizada;
        e.Apoios.Add(new ApoioPilar { X = 0, GiroMy = Vinculo.Livre, GiroMz = Vinculo.Livre });
        var r = MetodoGeral.Calcular(e);
        Assert.False(r.Convergiu);
        Assert.Contains("mecanismo", r.Falha);
    }

    [Fact]
    public void BaseSemirrigidaDeslocaMaisQueOEngaste()
    {
        var eng = MetodoGeral.Calcular(Balanco(Pilar40(), 600, 800, 10));
        var e = Balanco(Pilar40(), 600, 800, 10);
        e.Vinculacao = Vinculacao.Personalizada;
        e.Apoios.Add(new ApoioPilar { X = 0, GiroMy = Vinculo.Mola, KGiroMy = 5e7, GiroMz = Vinculo.Fixo });
        var semi = MetodoGeral.Calcular(e);
        Assert.True(eng.Convergiu && semi.Convergiu, semi.Falha);
        // giro da base = M/k: o topo anda pelo menos giro·L a mais
        double giro = semi.Base.MyTot / 5e7;
        Assert.True(semi.Topo.W > eng.Topo.W + 0.9 * giro * 600, $"{semi.Topo.W} × {eng.Topo.W} + {giro * 600}");
    }

    [Fact]
    public void ImperfeicaoEntreTravamentosEhCurvaENaoDesaprumo()
    {
        // biapoiado só com P: a imperfeição senoidal θ1·ℓ/2 gera momento no meio, nenhum nas pontas
        var e = new EntradaMetodoGeral { Secao = Pilar40(), L = 600, Vinculacao = Vinculacao.Biapoiado, Theta1Z = 1.0 / 300 };
        e.Cargas.Add(new CargaPilar { X = 600, N = 1500 });
        var r = MetodoGeral.Calcular(e);
        Assert.True(r.Convergiu, r.Falha);
        double mMin = 1500 * 600 / 300.0 / 2;                                   // N·ea com ea = θ1·ℓ/2
        Assert.True(Math.Abs(r.Em(300).MyTot) > mMin, $"{r.Em(300).MyTot:0} > {mMin:0}");
        Assert.True(Math.Abs(r.Base.MyTot) < 1 && Math.Abs(r.Topo.MyTot) < 1);
        Assert.Equal(600 / Math.Sqrt(40.0 * 40 * 40 * 40 / 12 / (40 * 40)), r.LambdaZ, 1);   // le = ℓ entre travamentos
    }

    [Fact]
    public void PerdeEstabilidadeComoNoOpenSees()
    {
        // 10 m, P = 400 kN, H = 8 kN: o OpenSees também não encontra equilíbrio (91 % da carga)
        var r = MetodoGeral.Calcular(Balanco(Pilar40(), 1000, 400, 8));
        Assert.False(r.Convergiu);
        Assert.False(string.IsNullOrEmpty(r.Falha));
    }

    [Fact]
    public void ElasticoIgualASolucaoFechada()
    {
        // seção grande, pouco carregada: comportamento praticamente linear com o módulo inicial da parábola (2·1,10·fcd/εc2)
        var s = new SecaoArmada { Concreto = SecaoPoligonal.Retangulo(100, 100), FckMPa = 30, FykMPa = 500, GamaC = 1.4, GamaS = 1.15 };
        foreach (var (y, z) in new[] { (5.0, 5.0), (95.0, 5.0), (5.0, 95.0), (95.0, 95.0) }) s.Barras.Add((y, z, 20));
        double l = 1500, p = 500, h = 2;
        var r = MetodoGeral.Calcular(Balanco(s, l, p, h));
        Assert.True(r.Convergiu, r.Falha);
        double e0 = 2 * 1.10 * 30 / 1.4 / 10 / 0.002;                                    // kN/cm²
        double asz2 = 4 * Math.PI * 2.0 * 2.0 / 4 * 45 * 45;
        double ei = e0 * Math.Pow(100, 4) / 12 + (21000 - e0) * asz2;
        double k = Math.Sqrt(p / ei);
        double topo = h / (p * k) * (Math.Tan(k * l) - k * l);                              // balanço com P e H no topo
        Assert.True(Math.Abs(r.Topo.W - topo) < 0.02 * topo, $"topo {r.Topo.W:0.0000} × {topo:0.0000}");
    }

    [Fact]
    public void ObliquaSimetricaDeslocaIgualNasDuasDirecoes()
    {
        var r = MetodoGeral.Calcular(Balanco(Pilar40(), 600, 600, 6, 6));
        Assert.True(r.Convergiu, r.Falha);
        Assert.True(Math.Abs(r.Topo.V - r.Topo.W) < 1e-3 * r.Topo.W, $"v {r.Topo.V} × w {r.Topo.W}");
        Assert.True(r.Topo.W > 0 && r.Base.MyTot > r.Base.My1 && r.Base.MzTot > r.Base.Mz1);
    }

    [Fact]
    public void FluenciaEImperfeicaoAumentamOMomento()
    {
        var b = MetodoGeral.Calcular(Balanco(Pilar40(), 600, 800, 10));
        var e = Balanco(Pilar40(), 600, 800, 10);
        e.Theta1Z = 1.0 / 300;
        var ri = MetodoGeral.Calcular(e);
        e.Fi = 2.0; e.NSg = 500; e.MSgY = 3000;
        var rf = MetodoGeral.Calcular(e);
        Assert.True(ri.Convergiu && rf.Convergiu, ri.Falha + rf.Falha);
        Assert.True(ri.Base.MyTot > b.Base.MyTot + 800 * 600 / 300.0 * 0.99, "desaprumo: ao menos N·θ1·L a mais");
        Assert.True(rf.EccZ > 0 && rf.Base.MyTot > ri.Base.MyTot);
    }

    [Fact]
    public void GamaF3ConvergeEVerificaAResistencia()
    {
        var e = Balanco(Pilar40(), 600, 800, 10);
        e.UsarGamaF3 = true;
        var r = MetodoGeral.Calcular(e);
        Assert.True(r.Convergiu, r.Falha);
        Assert.Equal(800, r.Base.N, 6);                                       // esforços devolvidos já × γf3
        Assert.True(r.Base.MyTot > r.Base.My1);
        Assert.False(double.IsNaN(r.Base.Aproveitamento));
        Assert.InRange(r.AproveitamentoMax, 0.01, 1.0);
    }

    [Fact]
    public void PesoProprioEntraNaNormal()
    {
        var e = Balanco(Pilar40(), 600, 800, 10);
        e.PesoProprio = 1.4 * 0.4 * 0.4 * 25 / 100;                           // kN/cm
        var r = MetodoGeral.Calcular(e);
        Assert.True(r.Convergiu, r.Falha);
        // a seção da base leva todo o peso acima dela
        double esperado = 800 + e.PesoProprio * 600;
        Assert.InRange(r.Base.N, esperado - 1e-6, esperado + 1e-6);
        double topo = 800 + e.PesoProprio * 0.5 * 600 / 80;                 // meio trecho no nó do topo
        Assert.InRange(r.Topo.N, topo - 1e-6, topo + 1e-6);
    }

    [Fact]
    public void MomentoCurvaturaCresceAteOEsgotamento()
    {
        var mk = MetodoGeral.MomentoCurvatura(Pilar40(), 800, 0, 30);
        Assert.True(mk.Count > 10);
        for (int i = 1; i < mk.Count; i++) Assert.True(mk[i].M > mk[i - 1].M && mk[i].Kappa > mk[i - 1].Kappa);
        // o momento máximo da deformabilidade (1,10·fcd) passa do resistente de cálculo (0,85·fcd)
        double mrd = FlexoCompressaoObliqua.Resistente(Pilar40(), 800, 0).Value.My;
        Assert.True(mk.Last().M > mrd * 0.98, $"{mk.Last().M:0} × MRd {mrd:0}");
    }
}
