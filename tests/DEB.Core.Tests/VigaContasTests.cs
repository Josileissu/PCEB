using System;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Contas puras da viga (pasta Calculo/Contas), cada uma conferida à mão com números redondos: C25 (fcd = 2,5/1,4 kN/cm²,
/// fctm = 2,565 MPa), CA-50 (fyd = 50/1,15 kN/cm²), seção 20 × 50 com d = 45 cm.
/// </summary>
public class VigaContasTests
{
    private const double Fcd = 2.5 / 1.4, Fyd = 50 / 1.15;

    private static void Perto(double esperado, double obtido, double tol = 0.001) =>
        Assert.True(Math.Abs(obtido - esperado) <= tol * Math.Max(1e-9, Math.Abs(esperado)), $"esperado {esperado}, obtido {obtido}");

    // ---------------------------------------------------------------- flexão

    [Fact]
    public void Flexao_Simples_ArmaduraELinhaNeutra()
    {
        var f = new Flexao(25, Fcd, Fyd);
        // Md = 100 kN·m: x = (45/0,8)·[1 − √(1 − 2·10000/(0,85·fcd·20·45²))] = 10,05 cm; As = 10000/(fyd·(45 − 0,4·10,05)) = 5,61 cm²
        var s = f.Simples(10000, 20, 45);
        Perto(10.048, s.X);
        Perto(5.612, s.As);
        Assert.Equal(0, s.AsCompr);
        Perto(10000, f.MRd(s.As, 20, 45));          // ida e volta: a armadura calculada resiste ao momento
        Assert.Equal(s, f.Armadura(10000, 20, 45, 4));
    }

    [Fact]
    public void Flexao_Dupla_AcimaDoMomentoLimite()
    {
        var f = new Flexao(25, Fcd, Fyd);
        // Mlim = 0,85·fcd·20·0,8·20,25·(45 − 8,1) = 18147 kN·cm (x/d = 0,45)
        Perto(18147, f.MomentoLimite(20, 45));
        // Md = 250 kN·m: As' = (25000 − 18147)/(fyd·41) = 3,84 cm²; As = 18147/(fyd·36,9) + As' = 15,15 cm²
        var d = f.Dupla(25000, 20, 45, 4);
        Perto(3.844, d.AsCompr, 0.002);
        Perto(15.155, d.As, 0.002);
        Perto(0.45, d.XsobreD);
        Assert.Equal(d, f.Armadura(25000, 20, 45, 4));
    }

    [Fact]
    public void Flexao_MinimaEMaxima()
    {
        Perto(1.5, Flexao.AsMinima(25, 1000));      // 0,15 % de Ac
        Perto(40, Flexao.AsMaxima(1000));           // 4 % de Ac
    }

    // ---------------------------------------------------------------- cisalhamento

    [Fact]
    public void Cisalhamento_BielaConcretoEEstribos()
    {
        Perto(0.9, Cisalhamento.Alfav2(25));
        Perto(390.54, Cisalhamento.VRd2(0.9, Fcd, 20, 45));          // 0,27·0,9·fcd·20·45
        Perto(69.12, Cisalhamento.Vc0(0.128, 20, 45));               // 0,6·fctd·bw·d
        Perto(0.001026, Cisalhamento.TaxaMinima(0.2565, 500));       // 0,2·fctm/fywk, fctm em kN/cm² e fywk em MPa
        Perto(0.04593, Cisalhamento.AswPorCortante(150, 69.12, 45, 43.48));
        Assert.Equal(0, Cisalhamento.AswPorCortante(50, 69.12, 45, 43.48));
        Perto(157.167, Cisalhamento.VRd3(69.12, 0.05, 45, 43.48));
    }

    [Fact]
    public void Cisalhamento_EspacamentoMaximo()
    {
        Assert.False(Cisalhamento.EspacamentoRigoroso(100, 390));
        Assert.True(Cisalhamento.EspacamentoRigoroso(300, 390));
        Perto(27, Cisalhamento.EspacamentoMaximo(100, 390, 45));     // 0,6·d
        Perto(30, Cisalhamento.EspacamentoMaximo(100, 390, 60));     // teto de 30 cm
        Perto(13.5, Cisalhamento.EspacamentoMaximo(300, 390, 45));   // 0,3·d
        Perto(20, Cisalhamento.EspacamentoMaximo(300, 390, 80));     // teto de 20 cm
    }

    [Fact]
    public void Cisalhamento_DecalagemEArmaduraNoApoio()
    {
        Perto(41.73, Cisalhamento.Decalagem(150, 69.12, 45));        // d·Vd/(2·(Vd − Vc))
        Perto(45, Cisalhamento.Decalagem(50, 69.12, 45));            // Vd ≤ Vc: d
        Perto(22.5, Cisalhamento.Decalagem(150, 0, 45));             // piso de 0,5·d
        Perto(3.199, Cisalhamento.AsNoApoio(41.73, 45, 150, 43.48));
    }

    // ---------------------------------------------------------------- alojamento e ancoragem

    [Fact]
    public void Alojamento_BarrasCamadaEArredondamentos()
    {
        Assert.Equal(3, Alojamento.Barras(3.0, 1.227));
        Assert.Equal(2, Alojamento.Barras(2.454, 1.227));            // área exata não pede uma barra a mais
        Assert.Equal(2, Alojamento.Barras(0.5, 1.227));              // mínimo de duas
        Assert.Equal(4, Alojamento.Barras(0.5, 1.227, 4));
        Assert.Equal(4, Alojamento.CabemNaCamada(14, 1.6, 2));       // (14 + 2)/(1,6 + 2) = 4,4
        Assert.Equal(3, Alojamento.CabemNaCamada(14, 2.5, 2));       // espaçamento livre ≥ ø: (14 + 2,5)/5 = 3,3
        Perto(12.5, Alojamento.ArredondarEspacamento(13.7));
        Perto(15, Alojamento.ArredondarEspacamento(15));
        Perto(85, Alojamento.ArredondarComprimento(81));
        Perto(80, Alojamento.ArredondarComprimento(80));
    }

    [Fact]
    public void Ancoragem_LbNecessarioEMinimos()
    {
        Perto(45, AncoragemBarra.LbNecessario(60, 3, 4, 16));        // lb·As,nec/As,ef
        Perto(18, AncoragemBarra.LbNecessario(60, 1, 4, 16));        // 0,3·lb
        Perto(16, AncoragemBarra.LbNecessario(30, 1, 4, 16));        // 10ø
        Perto(10, AncoragemBarra.LbNecessario(30, 1, 4, 8));         // 10 cm
    }

    // ---------------------------------------------------------------- consolo e dente

    [Fact]
    public void ConsoloCurto_TiranteMinimoESuspensao()
    {
        Perto(0.16, ConsoloCurto.FatorHorizontal(true));
        Perto(0.5, ConsoloCurto.FatorHorizontal(false));
        Perto(0.25, ConsoloCurto.RelacaoAd(10, 40));
        Perto(99, ConsoloCurto.RelacaoAd(10, 0));
        Perto(1.6822, ConsoloCurto.Tirante(100, 16, 0.4, 43.48));    // muito curto: 0,8·Fd/(1,4·fyd) + Hd/fyd
        Perto(2.4379, ConsoloCurto.Tirante(100, 16, 0.8, 43.48));    // curto: (0,1 + a/d)·Fd/fyd + Hd/fyd
        Perto(2.8979, ConsoloCurto.Tirante(100, 16, 1.5, 43.48));    // a/d limitado a 1
        Perto(2.88, ConsoloCurto.TiranteMinimo(30, 40, 30, 500));    // ω = 0,04
        Perto(2.2999, ConsoloCurto.Suspensao(100, 43.48));
        Perto(2.2989, ConsoloCurto.Suspensao(100, 50));              // fywd limitado a 435 MPa
    }

    [Fact]
    public void ArmadurasDente_CosturaEEstribosVerticais()
    {
        var c1 = ArmadurasDente.Costura(0.4, 4, 30, 25);             // a/d ≤ 0,5: 0,5·As,tir/d em 2/3·d
        Perto(0.5, c1.K); Perto(20, c1.Faixa); Perto(1.3333, c1.As);
        var c2 = ArmadurasDente.Costura(0.8, 4, 30, 25);
        Perto(0.4, c2.K); Perto(1.0667, c2.As);
        Perto(0.75, ArmadurasDente.Costura(0.8, 1, 30, 25).As);      // mínimo 0,15 %·b na faixa
        Assert.Equal(2, ArmadurasDente.NiveisCostura(20, 15));       // a cada 10 cm
        Assert.Equal(4, ArmadurasDente.NiveisCostura(20, 6));        // e ≤ a
        Perto(1, ArmadurasDente.EstribosVerticais(4));
        Perto(1.5, ArmadurasDente.EstribosVerticaisMinimos(25, 40));
    }

    // ---------------------------------------------------------------- pele, flecha, fissuração e interface

    [Fact]
    public void ArmaduraPele_AreaEEspacamento()
    {
        Perto(1.6, ArmaduraPele.AreaPorFace(20, 80));                // 0,10 % da alma
        Perto(20, ArmaduraPele.EspacamentoMaximo(75));
        Perto(15, ArmaduraPele.EspacamentoMaximo(45));               // d/3
        Assert.Equal(3, ArmaduraPele.BarrasPeloEspacamento(70, 75));
    }

    [Fact]
    public void Flecha_ModulosBransonEFluencia()
    {
        Perto(28000, Flecha.Eci(25, 1));                             // 5600·√fck
        Perto(41612, Flecha.Eci(60, 1));                             // 21500·(fck/10 + 1,25)^(1/3)
        Perto(24150, Flecha.Ecs(25, 28000));                         // αi = 0,8625
        Perto(40000, Flecha.Ecs(90, 40000));                         // αi ≤ 1
        Perto(3206.2, Flecha.MomentoFissuracao(1.5, 0.2565, 208333, 25));
        Perto(475, Flecha.Branson(50, 100, 1000, 400));              // 0,125·Ic + 0,875·III
        Perto(1000, Flecha.Branson(150, 100, 1000, 400));            // não fissurou: Ic
        Perto(1000, Flecha.Branson(150, 0, 1000, 400));
        Perto(2, Flecha.Xi(71));
        Perto(0.67728, Flecha.Xi(1));
        Perto(1.32272, Flecha.AlfaF(1, 0));
        Perto(0.88181, Flecha.AlfaF(1, 0.01));
        Perto(1.5, Flecha.Contraflecha(3.2, 2, 5));                  // o que passa do limite, de meio em meio centímetro
        Perto(1, Flecha.Contraflecha(3.2, 2, 1));                    // sem passar do teto
    }

    [Fact]
    public void Fissuracao_TensaoAreaEAberturas()
    {
        Perto(240, Fissuracao.TensaoAco(8, 10000, 45, 15, 100000));  // MPa
        Perto(158, Fissuracao.AreaCritica(10, 1.6, 3, 50));          // 10 × (3 + 0,8 + 12)
        Perto(0.1825, Fissuracao.Wk1(16, 240, 210000, 2.565));
        Perto(0.15929, Fissuracao.Wk2(16, 240, 210000, 0.02));
        Perto(0.4, Fissuracao.Limite(ClasseAgressividade.I));
        Perto(0.3, Fissuracao.Limite(ClasseAgressividade.II));
        Perto(0.3, Fissuracao.Limite(ClasseAgressividade.III));
        Perto(0.2, Fissuracao.Limite(ClasseAgressividade.IV));
    }

    [Fact]
    public void InterfaceCapa_TensoesEBetas()
    {
        Perto(0.1, InterfaceCapa.TensaoSolicitante(500, 250, 20));
        Perto(0.12825, InterfaceCapa.Fctd(25, 1.4));
        Assert.Equal((0, 0.3), InterfaceCapa.Beta(0.1));
        var (bs, bc) = InterfaceCapa.Beta(0.35);
        Perto(0.45, bs); Perto(0.45, bc);
        Assert.Equal((0.9, 0.6), InterfaceCapa.Beta(0.6));
        Perto(0.25566, InterfaceCapa.TensaoResistente(1, 20, 10, 43.48, 0.1));   // ρ = 0,5 %: 0,9·As·fyd/(b·s) + 0,6·fctd
        Perto(0.25, InterfaceCapa.Limite(1));
    }

    [Fact]
    public void Torcao_InteracaoDasBielas()
    {
        Perto(0.5, TorcaoViga.InteracaoBielas(100, 400, 500, 2000));
    }

    // ---------------------------------------------------------------- estabilidade lateral

    [Fact]
    public void EstabilidadeLateral_DoisLimites()
    {
        // L = 1000, h = 80, bf = 40: L/bf = 25 e L·h/bf² = 50 → atende
        Perto(25, EstabilidadeLateral.Esbeltez(1000, 40));
        Perto(50, EstabilidadeLateral.Indice(1000, 80, 40));
        Assert.True(EstabilidadeLateral.Atende(1000, 80, 40));
        // bf = 20: L/bf = 50 (no limite) e L·h/bf² = 200 → atende; h = 201 passa de 500; L = 1002 passa de 50 (D73: a tolerância única
        // de 0,1 % aceita L = 1001, L/bf = 50,05)
        Assert.True(EstabilidadeLateral.Atende(1000, 80, 20));
        Assert.False(EstabilidadeLateral.Atende(1000, 201, 20));
        Assert.True(EstabilidadeLateral.Atende(1001, 80, 20));
        Assert.False(EstabilidadeLateral.Atende(1002, 80, 20));
    }

    // ---------------------------------------------------------------- tensões nas fases transitórias

    [Fact]
    public void TensoesTransitorias_FibrasEResultante()
    {
        // seção 20 × 50: A = 1000, W = 20·50²/6; P = 1000 kN centrada → −1 nas duas fibras
        double w = 20 * 50 * 50 / 6.0;
        var (t0, b0) = TensoesTransitorias.Fibras(1000, 0, 0, 1000, w, w);
        Perto(-1, t0); Perto(-1, b0);
        // 10 cm abaixo do centro: ±P·e/W = ±1,2; o peso próprio (M > 0) alivia o topo
        var (t1, b1) = TensoesTransitorias.Fibras(1000, 10000, 0, 1000, w, w);
        Perto(0.2, t1); Perto(-2.2, b1);
        var (t2, _) = TensoesTransitorias.Fibras(1000, 10000, 2500, 1000, w, w);
        Perto(-0.1, t2);
        // diagrama +0,2 no topo e −0,2 na base: tração na metade de cima = 0,2·25/2·20 = 50 kN; sem tração no topo, zero
        Perto(50, TensoesTransitorias.TracaoNoTopo(0.2, -0.2, 50, _ => 20));
        Perto(0, TensoesTransitorias.TracaoNoTopo(-0.1, -2, 50, _ => 20));
    }

    // ---------------------------------------------------------------- contas da protensão

    [Fact]
    public void PerdasProtensao_EncurtamentoEProgressivas()
    {
        // um grupo centrado: Δσ·(1 + αp·Ap/A) = αp·Ap·σ1/A
        var d = PerdasProtensao.EncurtamentoElastico(new[] { 10.0 }, new[] { 140.0 }, new[] { 0.0 }, 2000, 1e6, 6, 0);
        Perto(6 * 10 * 140 / 2000.0 / (1 + 6 * 10 / 2000.0), d[0]);
        // dois grupos iguais na mesma cota valem um grupo com a área somada
        var d2 = PerdasProtensao.EncurtamentoElastico(new[] { 5.0, 5.0 }, new[] { 140.0, 140.0 }, new[] { 0.0, 0.0 }, 2000, 1e6, 6, 0);
        Perto(d[0], d2[0]); Perto(d[0], d2[1]);
        // sem relaxação (χ = 0) e sem armadura (ρ = 0): retração = εcs·Ep e fluência = αp·σc·φ
        var (ret, flu, rel) = PerdasProtensao.Progressivas(130, 1.0, 0.0004, 2.5, 0, 6, 1, 0, 20000);
        Perto(8, ret); Perto(15, flu); Perto(0, rel);
    }

    [Fact]
    public void HiperestaticoProtensao_EngasteAnulaACurvaturaImposta()
    {
        var x = new[] { 0.0, 250, 500, 750, 1000 }; var pe = new[] { 5000.0, 5000, 5000, 5000, 5000 };
        var (m0, _) = HiperestaticoProtensao.Calcular(x, pe, 0, 1000, 0, 0);
        Perto(0, m0[2]);
        var (m1, v1) = HiperestaticoProtensao.Calcular(x, pe, 0, 1000, 1, 1);
        Perto(5000, m1[0]); Perto(5000, m1[2]); Perto(0, v1[2]);
    }

    [Fact]
    public void Flecha_PorCurvaturaConstante()
    {
        // curvatura constante κ em viga biapoiada de 1000 cm: flecha no meio = κ·L²/8
        var x = new double[101]; var kap = new double[101];
        for (int i = 0; i <= 100; i++) { x[i] = 10.0 * i; kap[i] = 1e-6; }
        var f = Flecha.PorCurvatura(x, kap, 0, 100);
        Perto(1e-6 * 1000 * 1000 / 8, f[50]); Perto(0, f[0]); Perto(0, f[100]);
    }

    [Fact]
    public void AcoProtensao_DiagramaAncoragemEVcComProtensao()
    {
        // Ep = 20000, fpyd = 146, fptd = 165: elástico até εyd = 0,0073 e endurece até 3,5 %
        Perto(100, AcoProtensao.Tensao(0.005, 20000, 146, 165));
        Perto(146, AcoProtensao.Tensao(0.0073, 20000, 146, 165));
        Perto(165, AcoProtensao.Tensao(0.05, 20000, 146, 165));
        // transferência linear até ℓbpt = 60; ℓbpd = 60 + 100·46/146 = 91,5: além dele, sem limite
        Perto(50, AcoProtensao.TensaoAncorada(30, 60, 100, 100, 146));
        Perto(0, AcoProtensao.TensaoAncorada(-1, 60, 100, 100, 146));
        Assert.True(double.IsPositiveInfinity(AcoProtensao.TensaoAncorada(200, 60, 100, 100, 146)));
        // Vc = Vc0·(1 + M0/MSd) ≤ 2·Vc0
        Perto(3, Cisalhamento.VcComProtensao(2, 50, 100)); Perto(4, Cisalhamento.VcComProtensao(2, 500, 100));
        // tração nas duas fibras: cada metade da altura para a sua face
        var (rt, rb) = TensoesTransitorias.Tracoes(0.2, 0.2, 50, _ => 20);
        Perto(100, rt); Perto(100, rb);
    }
}
