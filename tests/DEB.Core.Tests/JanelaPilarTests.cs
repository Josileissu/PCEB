using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DEB.Core.Elementos.Pilar.Calculo;
using DEB.Core.Elementos.Pilar.Janela;
using DEB.Core.Elementos.Pilar.PreMoldado;
using Xunit;
using Xunit.Abstractions;

namespace DEB.Core.Tests;

public class JanelaPilarTests
{
    private readonly ITestOutputHelper _saida;
    public JanelaPilarTests(ITestOutputHelper saida) { _saida = saida; }

    [Fact]
    public void ExemplosCalculamEmTempoDeJanela()
    {
        foreach (var p in ExemplosJanelaPilar.Pilares())
        {
            var sw = Stopwatch.StartNew();
            var c = CalculoJanelaPilar.Rodar(p);
            _saida.WriteLine($"{p.Nome}: {c.Elu.Count} ELU + {c.Els.Count} ELS em {sw.ElapsedMilliseconds} ms; λ {c.LambdaX:0}/{c.LambdaY:0}; θ1 1/{1 / c.Theta1:0}; " +
                             $"fluência {c.ComFluencia}; {c.Situacao}");
            foreach (var e in c.Elu) _saida.WriteLine($"  {e.Comb.Nome}: {(e.R.Convergiu ? "ok" : e.R.Falha)} aprov {e.R.AproveitamentoMax:0.00} topo δx {e.R.Topo?.V * 10:0.0} δy {e.R.Topo?.W * 10:0.0} mm");
            foreach (var v in c.Verificacoes) _saida.WriteLine($"  [{v.Situacao}] {v.Grupo} · {v.Item}: {v.Valor} × {v.Limite} {v.Solicitacao}");
            foreach (var s in c.SecoesCriticas) _saida.WriteLine($"  seção {s.Nome} {s.Cota:0}: Nd {s.Nd:0} Mx {s.Mx:0} My {s.My:0} aprov {s.Aproveitamento:0.00} ({s.Comb})");
            Assert.True(c.Elu.Count >= 2);
            Assert.NotEmpty(c.SecoesCriticas);
            if (Environment.GetEnvironmentVariable("CI") == null) Assert.True(sw.ElapsedMilliseconds < 20000);
        }
    }

    [Fact]
    public void ConvencaoDaJanelaXEhBDaSecao()
    {
        // só vento em x num pilar em balanço: desloca em x (δx = V), momento no plano xz (Mz da seção), nada em y
        var d = new DadosPilarJanela { B = 40, H = 60, Comprimento = 700, Embutimento = 100, Fi = 0 };
        d.Cargas.Add(new CargaPilarJanela { Cota = 700, Caso = CasoCargaPilar.G, N = 300 });
        d.Cargas.Add(new CargaPilarJanela { Cota = 700, Caso = CasoCargaPilar.VentoX, Hx = 10 });
        var c = CalculoJanelaPilar.Rodar(d);
        var e = c.Elu.First(k => k.Comb.FVx > 0 && k.Comb.FG == 1.0);
        Assert.True(e.R.Convergiu, e.R.Falha);
        Assert.True(e.R.Topo.V > 0.1);
        Assert.True(Math.Abs(e.R.Base.MzTot) > 1.4 * 10 * 600);
        Assert.True(Math.Abs(e.R.Topo.W) < 1e-6);
        // convenção do engenheiro: Md,y = momento em torno de y, o que anda com δx (vento em x)
        var j = RespostaJanelaPilar.Montar(c);
        var cj = j["combinacoes"].Itens.First(k => k["nome"].Texto == e.Comb.Nome);
        Assert.True(Math.Abs(cj["my"][0].Numero) > 1.4 * 10 * 600);
        Assert.True(Math.Abs(cj["mx"][0].Numero) < 1e-6);
        Assert.True(cj["dx"][cj["dx"].Quantidade - 1].Numero > 0.1);
        // λ em x usa a inércia na direção de b (40): λx = 2·600·√12/40
        Assert.InRange(c.LambdaX / (2 * 600 * Math.Sqrt(12) / 40), 0.98, 1.02);
        Assert.InRange(c.LambdaY / (2 * 600 * Math.Sqrt(12) / 60), 0.98, 1.02);
    }

    [Fact]
    public void ServicoCalculaEDemonstracaoMontaAPagina()
    {
        var srv = new ServicoJanelaPilar(new HospedeiroDemonstracaoPilar(ExemplosJanelaPilar.Pilares()));
        var ini = DEB.Core.Persistencia.Json.Ler(srv.Receber("{\"id\":1,\"pedido\":\"inicio\"}"));
        Assert.True(ini["ok"].Booleano);
        Assert.Equal(2, ini["pilares"].Quantidade);
        var ruim = DEB.Core.Persistencia.Json.Ler(srv.Receber("{\"id\":2,\"pedido\":\"calcular\",\"pilar\":{\"b\":5}}"));
        Assert.False(ruim["ok"].Booleano);
        Assert.Contains("10 cm", ruim["erro"].Texto);
        string html = PaginaJanelaPilar.Demonstracao();
        Assert.Contains("window.PCEB_DEMO", html);
        Assert.DoesNotContain("/*__UI__*/", html);
        string saida = Environment.GetEnvironmentVariable("ARM_DEMO_PILAR");
        if (!string.IsNullOrEmpty(saida)) System.IO.File.WriteAllText(saida, html, new System.Text.UTF8Encoding(false));
    }

    [Fact]
    public void FolhaDoTemplateSaiDosDadosDaJanela()
    {
        foreach (var p in ExemplosJanelaPilar.Pilares())
        {
            var v = FolhaPilarJanela.Valores(p);
            Assert.Equal(p.Nome, v["Nome"]);
            Assert.Equal(p.Comprimento, v.Numero("L"), 6);
            Assert.Equal(-p.Embutimento / 100.0, v.Numero("CotaBase"), 6);
            var res = FolhaPilarJanela.Gerar(p);
            foreach (var a in res.Avisos) _saida.WriteLine($"{p.Nome}: {a}");
            Assert.NotEmpty(res.Barras);
            // a quantidade de longitudinais da folha é a da janela (as peças de uma emenda não contam duas vezes)
            var linhas = DEB.Core.Elementos.Pilar.PreMoldado.ArmaduraPorLinha.DaArmaduraSimples(p.PhiL, p.Nx, p.Ny);
            int n = linhas.Sum(l => l.Arranjo == DEB.Core.Elementos.Pilar.PreMoldado.ArmaduraPorLinha.Cantos ? 4 : 2 * l.PorFace);
            Assert.Equal(SecaoArmadaPilar.NumeroBarras(p), n);
            string svg = DEB.Core.Persistencia.Json.Ler(new ServicoJanelaPilar(new HospedeiroDemonstracaoPilar(new System.Collections.Generic.List<DadosPilarJanela> { p }))
                .Receber("{\"id\":1,\"pedido\":\"calcular\",\"pilar\":" + ContratoJanelaPilar.ParaJson(p) + "}"))["resultado"]["folha"]["svg"].Texto;
            Assert.StartsWith("<svg", svg);
            string saida = Environment.GetEnvironmentVariable("ARM_DEMO_PILAR");
            if (!string.IsNullOrEmpty(saida)) System.IO.File.WriteAllText(System.IO.Path.ChangeExtension(saida, null) + "_folha_" + p.Nome + ".svg", svg);
        }
    }

    [Fact]
    public void SugestaoDeArmaduraAtendeEMaisLeveQueAUsual()
    {
        foreach (var p in ExemplosJanelaPilar.Pilares())
        {
            // parte de uma armadura fraca (cantos φ10) e de uma pesada: as duas buscas chegam numa armadura que atende
            foreach (var (phi, n) in new[] { (10.0, 2), (25.0, 5) })
            {
                var d = p.Copia(); d.PhiL = phi; d.Nx = n; d.Ny = n;
                var s = SugestaoArmaduraPilar.Sugerir(d);
                _saida.WriteLine($"{p.Nome} de φ{phi} {n}×{n}: {s.Mensagem} [{s.CalculosCompletos} cálculos, {s.Milissegundos} ms]");
                foreach (var x in s.Tentativas) _saida.WriteLine("    " + x);
                Assert.NotNull(s.Dados);
                Assert.DoesNotContain(s.Calculo.Verificacoes, v => v.Situacao == "nao" &&
                    (v.Grupo == "Flexo-compressão oblíqua" || v.Grupo == "Armadura longitudinal" || v.Grupo == "Estribos"));
                Assert.All(s.Calculo.Elu, e => Assert.True(e.R.Convergiu));
                // tempo: só nas máquinas do projeto (a máquina da verificação do GitHub, CI=true, é 2 a 3 vezes mais lenta)
                if (Environment.GetEnvironmentVariable("CI") == null) Assert.True(s.Milissegundos < 60000, $"{s.Milissegundos} ms");
            }
            // seção quadrada: arranjo simétrico entre os de mesmo As
            var q = SugestaoArmaduraPilar.Candidatos(new DadosPilarJanela { B = 50, H = 50 }, 0).First(k => 2 * k.Nx + 2 * (k.Ny - 2) == 20 && k.Phi == 10);
            Assert.Equal(q.Nx, q.Ny);
            // a sugestão não é mais pesada que a armadura do exemplo, que atende
            var c = CalculoJanelaPilar.Rodar(p);
            var s2 = SugestaoArmaduraPilar.Sugerir(p, c);
            Assert.True(s2.Dados.Secao().As <= p.Secao().As + 1e-6, $"{s2.Dados.Secao().As} > {p.Secao().As}");
        }
    }

    [Fact]
    public void EstribosDaSugestaoSeguemA18_4_3()
    {
        var d = ExemplosJanelaPilar.Pilares()[0].Copia(); d.PhiL = 25;
        var c = CalculoJanelaPilar.Rodar(ExemplosJanelaPilar.Pilares()[0]);
        Assert.True(SugestaoArmaduraPilar.Estribos(d, c));
        Assert.True(d.PhiT >= 25 / 4.0);
        Assert.True(d.St <= Math.Min(20, 12 * 2.5) + 1e-9);
        Assert.Equal(6.3, SugestaoArmaduraPilar.BitolaEstribo(25));
        Assert.Equal(8, SugestaoArmaduraPilar.BitolaEstribo(32));
        Assert.Equal(6.3, SugestaoArmaduraPilar.BitolaEstribo(20));
    }

    [Fact]
    public void ContratoIdaEVolta()
    {
        var p = ExemplosJanelaPilar.Pavimentos();
        var j = ContratoJanelaPilar.ParaJson(p).ToString();
        var q = ContratoJanelaPilar.DeJson(DEB.Core.Persistencia.Json.Ler(j));
        Assert.Equal(j, ContratoJanelaPilar.ParaJson(q).ToString());
        Assert.Equal(TravamentoPilar.Mola, q.Niveis[0].TravX);
        Assert.Equal(30, q.Niveis[0].KX);
    }

    [Fact]
    public void TravamentoFixoRecebeOVento()
    {
        var d = ExemplosJanelaPilar.Pavimentos();
        var c = CalculoJanelaPilar.Rodar(d);
        var e = c.Elu.First(k => k.Comb.FVx > 0 && k.Comb.FG == 1.0);
        Assert.True(e.R.Convergiu, e.R.Falha);
        // as reações horizontais em x equilibram o vento (1,4·12) e o efeito da imperfeição
        double soma = e.R.Reacoes.Sum(r => r.Ry);
        Assert.True(Math.Abs(soma + 1.4 * 12) < 0.05 * 1.4 * 12 + 2, $"Σ Ry = {soma:0.00}");
    }

    [Fact]
    public void ZonasDeEstribosViramTrechosComSuplementares()
    {
        var d = ExemplosJanelaPilar.Pavimentos();   // base, topo e a zona do 1º piso (510 ± 30)
        var ts = EstribosPilarJanela.Trechos(d);
        Assert.Equal(new[] { "base", "corrente", "1º piso", "corrente", "topo" }, ts.Select(t => t.Nome).ToArray());
        Assert.Equal(480, ts[2].Y1, 6); Assert.Equal(540, ts[2].Y2, 6);
        Assert.Equal(860, ts[4].Y1, 6);
        // 30 × 50 com 4 φ20 na face de 50: as intermediárias ficam a 13,9 cm do canto — φ6,3 (12,6) não alcança, φ8 (16) sim
        Assert.Equal(TipoSuplementar.Grampos, d.SupCorrente);
        Assert.All(ts, t => Assert.Empty(t.Arranjo.Desprotegidas));
        var c = CalculoJanelaPilar.Rodar(d);
        Assert.Contains(c.Verificacoes, v => v.Item.StartsWith("Proteção contra a flambagem") && v.Item.EndsWith("1º piso"));
        // nível inexistente: a zona sai com aviso; sem suplementar, o corrente acusa
        d.Zonas.Add(new ZonaEstriboJanela { Nome = "x", Ref = "mezanino", De = -10, Ate = 10 });
        d.SupCorrente = TipoSuplementar.Nenhum;
        c = CalculoJanelaPilar.Rodar(d);
        Assert.Contains(c.Avisos, a => a.Contains("mezanino"));
        Assert.Contains(c.Verificacoes, v => v.Item.EndsWith("corrente") && v.Item.StartsWith("Proteção") && v.Situacao == "nao");
        // folha: zonas medidas do pé (Base) e o suplementar corrente
        var f = FolhaPilarJanela.Valores(d);
        Assert.Equal("Não", f["SuplementarCorrente"]);
        var z = f.Tabela("ZonasEstribos");
        Assert.Equal(3, z.Count);
        Assert.Equal(new[] { "1º piso", "Base", "480", "540", "8", "10", "Grampos nas barras" }, z[2]);
        // contrato de ida e volta
        var d2 = ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(d));
        Assert.Equal(d.Zonas.Count, d2.Zonas.Count);
        Assert.Equal(TipoSuplementar.Grampos, d2.Zonas[2].Suplementar);
        Assert.Equal(-30, d2.Zonas[2].De, 6);
    }

    [Fact]
    public void ConsoloRecebeACargaDoNivelECalculaPelaNbr9062()
    {
        var d = ExemplosJanelaPilar.Pavimentos();    // consolo trapezoidal na face 3 (+x), topo a 960; viga V8 com ex = 27 cm
        Assert.Single(d.Consolos);
        var q = ConsolosPilarJanela.Carga(d, d.Consolos[0], 3);
        Assert.Equal(220, q.Vg, 6); Assert.Equal(60, q.Vq, 6);
        Assert.Equal(27 - 15, q.A, 6);              // a = |e| − b/2
        Assert.Equal(0, ConsolosPilarJanela.Carga(d, d.Consolos[0], 1).Vg, 6);   // a face oposta não recebe
        var c = CalculoJanelaPilar.Rodar(d);
        Assert.Single(c.Consolos);
        Assert.NotNull(c.Consolos[0].Resultado);
        Assert.Contains(c.Verificacoes, v => v.Grupo == "Consolos" && v.Item.Contains("tirante"));
        // folha: a linha da tabela "Consolos" do PP-1, e a verificação C16 do template acha as barras da face (consolo de topo)
        var f = FolhaPilarJanela.Valores(d);
        var linha = f.Tabela("Consolos").Single();
        Assert.Equal(new[] { d.Consolos[0].Tipo, "3", "960", "0" }, linha.Take(4).ToArray());
        var folha = FolhaPilarJanela.Gerar(d);
        Assert.DoesNotContain(folha.Avisos, a => a.Contains("C16"));
        // contrato e validação
        var d2 = ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(d));
        Assert.Equal("3", d2.Consolos[0].Faces);
        Assert.Equal(960, d2.Consolos[0].Cota, 6);
        d2.Consolos.Add(new ConsoloJanela { Tipo = "não existe", Faces = "1", Cota = 500 });
        Assert.Contains(d2.Validar(), e => e.Contains("não existe"));
    }

    [Fact]
    public void FasesTransitoriasConferemComAContaAMao()
    {
        var d = ExemplosJanelaPilar.Galpao();   // 50 × 50, L = 1080, sem consolos: alças a 20 % (216 e 864)
        var (z1, z2) = FasesPilarJanela.Alcas(d);
        Assert.Equal(216, z1, 3); Assert.Equal(864, z2, 3);
        var fs = FasesPilarJanela.Calcular(d);
        var des = fs.Single(f => f.Nome == "Desforma");
        // q = 25 · 0,5 · 0,5 · 1,3 = 8,125 kN/m; balanço 2,16 m: M− = q a²/2 = 18,95 kN·m; vão 6,48 m: M+ = q l²/8 − M− = 23,70 kN·m
        Assert.Equal(-1895.4, des.M.Min(), 2);
        Assert.Equal(2369.25, des.M.Max(), 2);
        Assert.Equal(2369.25 / (50.0 * 50 * 50 / 6) * 10, des.SigmaT, 3);
        Assert.Equal(0.7 * 0.3 * Math.Pow(30, 2.0 / 3), des.FctkInf, 6);
        Assert.Equal(8.125 * 10.8 / 2, des.Reacoes[0] / 1, 3);   // kN
        // giro pelo furo a 30 % do topo: apoios no pé e a 756 cm
        var giro = fs.Single(f => f.Nome.StartsWith("Giro"));
        Assert.Equal(new[] { 0.0, 756.0 }, giro.Apoios.Select(a => Math.Round(a, 6)).ToArray());
        // montagem pelo método geral: em equilíbrio e com folga neste pilar
        var mont = fs.Single(f => f.Nome.StartsWith("Montagem"));
        Assert.NotNull(mont.Montagem);
        Assert.InRange(mont.Aproveitamento, 0.01, 1);
        // as verificações entram no cálculo e a folha leva fcj e alças
        var c = CalculoJanelaPilar.Rodar(d);
        Assert.Equal(10, c.Verificacoes.Count(v => v.Grupo == "Fases transitórias"));
        d.FcjSaque = 25; d.AlcaPct = 25;
        var v = FolhaPilarJanela.Valores(d);
        Assert.Equal("25", v["FcjSaque"]); Assert.Equal("25", v["AlcaPct"]);
    }

    [Fact]
    public void IncendioConfereComANormaEAContaAMao()
    {
        // tabelas da NBR 15200 e o incêndio-padrão
        Assert.Equal(20 + 345 * Math.Log10(481), IncendioPilarJanela.Iso834(60), 9);
        Assert.Equal(0.525, IncendioPilarJanela.Kc(550), 9);
        Assert.Equal(0.215, IncendioPilarJanela.KsCompressao(650), 9);
        Assert.Equal(1.36 - 0.136 * 5 + 0.0057 * 25, IncendioPilarJanela.Lambda(500), 9);
        // laje (uma face exposta): isoterma de 500 °C perto da literatura (EN 1992-1-2 anexo A: ~2, 3 e 3,5 cm em R60, R90 e R120)
        double A500(double t) { var c = IncendioPilarJanela.Temperaturas(100, 40, "2", t); for (double s = 0; s < 40; s += 0.05) if (c.Em(50, s) < 500) return s; return 40; }
        Assert.InRange(A500(60), 1.8, 2.6);
        Assert.InRange(A500(90), 2.6, 3.4);
        Assert.InRange(A500(120), 3.2, 4.0);
        // seção quadrada com as quatro faces: simétrica, centro frio, canto mais quente que o meio da face
        var q = IncendioPilarJanela.Temperaturas(30, 30, "1234", 90);
        Assert.Equal(q.Em(4, 15), q.Em(15, 4), 6);
        Assert.Equal(q.Em(4, 15), q.Em(26, 15), 6);
        Assert.True(q.Em(15, 15) < 150 && q.Em(4, 4) > q.Em(4, 15));

        // P1 do galpão com TRRF 90: duas combinações (imperfeição em x e y), seção reduzida, analítico fora (balanço, ℓef > 6 m)
        var d = ExemplosJanelaPilar.Galpao(); d.Trrf = 90;
        var r = CalculoJanelaPilar.Rodar(d);
        Assert.Equal(2, r.Fogo.Count);
        Assert.All(r.Fogo, e => Assert.True(e.R.Convergiu));
        Assert.All(r.Fogo, e => Assert.Equal(1.2, e.Comb.FG, 9));
        Assert.All(r.Fogo, e => Assert.Equal(1.0 * 0.7 * d.Psi2Q, e.Comb.FQ, 9));
        Assert.All(r.Fogo, e => Assert.Equal(0.7 * d.Psi2P, e.Comb.FP, 9));
        var inc = r.Incendio;
        Assert.InRange(inc.AreaReduzida, 0.6 * 2500, 0.85 * 2500);
        Assert.Equal(0, inc.DCgY, 1); Assert.Equal(0, inc.DCgZ, 1);
        Assert.Null(inc.TrfAnalitico);
        Assert.Contains("6 m", inc.AnaliticoFora);
        var v = r.Verificacoes.Single(x => x.Grupo == "Incêndio");
        Assert.Equal("ok", v.Situacao);
        // as barras de canto são as mais quentes e a área reduzida delas segue ks,θ
        var canto = inc.Barras.OrderByDescending(b => b.Theta).First();
        Assert.Equal(IncendioPilarJanela.KsCompressao(canto.Theta), canto.Ks, 9);
        Assert.Equal(inc.Barras.Sum(b => b.Ks) * Math.PI * d.PhiL * d.PhiL / 400, inc.Secao.As, 6);
        // as combinações de incêndio não entram na envoltória da temperatura ambiente
        Assert.DoesNotContain(r.Elu, e => e.Comb.Fogo);

        // uma face protegida: a isoterma não chega nela e o CG da seção reduzida anda para ela
        var d2 = ExemplosJanelaPilar.Galpao(); d2.Trrf = 90; d2.FacesFogo = "123";
        var i2 = IncendioPilarJanela.Calcular(d2);
        Assert.Equal(0, i2.A500[4]);
        Assert.True(i2.DCgZ > 0.5);

        // método analítico (8.3) num pilar contraventado, centrado: TRF pela fórmula com o ℓef do cálculo
        var b = new DadosPilarJanela { Nome = "PB", B = 30, H = 30, Comprimento = 360, Embutimento = 60, Cobrimento = 3, PhiL = 16, PhiT = 6.3, Nx = 3, Ny = 3, Trrf = 90, Fi = 0 };
        b.Niveis.Add(new DEB.Core.Elementos.Pilar.Janela.NivelPilar { Nome = "teto", Cota = 360, TravX = TravamentoPilar.Fixo, TravY = TravamentoPilar.Fixo });
        b.Cargas.Add(new CargaPilarJanela { Nome = "N", Cota = 360, Caso = CasoCargaPilar.G, N = 500 });
        var rb = CalculoJanelaPilar.Rodar(b);
        double lef = rb.LambdaX * 30 / Math.Sqrt(12) / 100, c1 = 30 + 6.3 + 8;
        double soma = 83 * 0.3 + 1.6 * (c1 - 30) + 9.6 * (5 - Math.Max(2, lef)) + 0.09 * 300 + 12;
        Assert.Equal(120 * Math.Pow(soma / 120, 1.8), rb.Incendio.TrfAnalitico.Value, 6);
        Assert.Contains(rb.Verificacoes, x => x.Grupo == "Incêndio" && x.Item.StartsWith("Método analítico"));

        // contrato: os campos vão e voltam
        var j = ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(d2));
        Assert.Equal(90, j.Trrf); Assert.Equal("123", j.FacesFogo); Assert.Equal(1.2, j.GamaGFogo); Assert.Equal(1.0, j.GamaQFogo);
    }

    [Fact]
    public void EmendaConfereComAContaAMao()
    {
        // lb de φ25 no graute de 50 MPa (NBR 6118 9.4.2.4): fbd = 2,25·fctd, lb = φ/4·fyd/fbd
        double fctd = 0.21 * Math.Pow(50, 2.0 / 3) / 1.4 / 10, fbd = 2.25 * fctd;
        Assert.Equal(2.5 / 4 * (500 / 1.15 / 10) / fbd, EmendaPilarJanela.Lb(25, 50, 500, 1.4, 1.15), 9);

        // P1 do galpão emendado a 600 cm do pé com 4 φ25 em bainhas
        var d = ExemplosJanelaPilar.Galpao();
        d.Emenda = EmendaPilarJanela.Bainhas; d.EmendaCota = 600;
        Assert.Empty(d.Validar());
        var r = CalculoJanelaPilar.Rodar(d);
        var em = r.Verificacoes.Where(v => v.Grupo == "Emenda").ToList();
        Assert.Equal(4, em.Count);
        // a junta só com as 4 barras: a conta da seção na cota, combinação a combinação
        var sec = EmendaPilarJanela.Secao(d);
        Assert.Equal(4, sec.Barras.Count);
        Assert.Equal(40, sec.FckMPa);
        double x = 600 - d.Embutimento, ap = 0, nMin = double.MaxValue, vMax = 0;
        foreach (var e in r.Elu)
        {
            var s = e.R.Secoes.OrderBy(t => Math.Abs(t.X - x)).First();
            ap = Math.Max(ap, FlexoCompressaoObliqua.Aproveitamento(sec, s.N, s.MyTot, s.MzTot));
            nMin = Math.Min(nMin, s.N); vMax = Math.Max(vMax, Math.Sqrt(s.Vy * s.Vy + s.Vz * s.Vz));
        }
        Assert.Equal(Fmt.Virgula(ap, "0.##"), em[0].Valor);
        Assert.Equal(ap <= 1 ? "ok" : "nao", em[0].Situacao);
        // ancoragem: 100 cm na bainha contra lb do graute
        double lb = EmendaPilarJanela.Lb(25, 50, 500, 1.4, 1.15);
        Assert.Equal(100 >= lb ? "ok" : "nao", em[1].Situacao);
        Assert.Contains(Fmt.Virgula(lb, "0"), em[1].Limite);
        // atrito: μ·(As·fyd + Nd,mín) ≤ 0,25·fcd·Ac
        double asE = 4 * Math.PI * 2.5 * 2.5 / 4, vrd = Math.Min(0.6 * (asE * 50 / 1.15 + Math.Max(0, nMin)), 0.25 * 4 / 1.4 * 2500);
        Assert.Contains(Fmt.Virgula(vrd, "0.#"), em[2].Limite);
        Assert.Equal(Fmt.Virgula(vMax, "0.#") + " kN", em[2].Valor);
        // escoramento da peça de cima: F = γ·0,75·q·Ca·b·L
        double f = d.GamaVentoMontagem * 0.75 * d.VentoMontagemQ * d.VentoMontagemCa * 50 / 1e4 * 480;
        Assert.Contains(Fmt.Virgula(f, "0.#"), em[3].Valor);

        // fases por peça: desforma, transporte e giro de cada uma, montagem da inferior
        Assert.Equal(7, r.Fases.Count);
        var dInf = r.Fases.Single(fa => fa.Nome == "Peça inferior: Desforma");
        var dSup = r.Fases.Single(fa => fa.Nome == "Peça superior: Desforma");
        Assert.Equal(25 * 0.25 * 6.0 * d.CoefDesforma, dInf.Reacoes.Sum(), 6);
        Assert.Equal(25 * 0.25 * 4.8 * d.CoefDesforma, dSup.Reacoes.Sum(), 6);
        var mont = r.Fases.Single(fa => fa.Montagem != null);
        Assert.StartsWith("Montagem da peça inferior", mont.Nome);
        Assert.Equal(600, mont.Montagem.Dados.Comprimento);

        // chapas soldadas: mais a solda (a conferir); validação da cota; contrato
        d.Emenda = EmendaPilarJanela.Chapas;
        // chapas: sem atrito; solda de cada barra (As·fyd ≤ 0,6·fw·0,707·a·ℓ/γw2), solda entre chapas por canto e a chapa
        var ch = EmendaPilarJanela.Verificar(d, r.Elu);
        Assert.DoesNotContain(ch, v => v.Item.Contains("atrito"));
        double fb = Math.PI * 2.5 * 2.5 / 4 * 50 / 1.15, fw20 = 0.6 * 48.5 * 0.707 * 0.8 * 20 / 1.35, fw30 = 0.6 * 48.5 * 0.707 * 0.8 * 30 / 1.35;
        var sb = ch.Single(v => v.Item == "Solda de cada barra na chapa");
        Assert.Equal("As·fyd = " + Fmt.Virgula(fb, "0.#") + " kN", sb.Valor);
        Assert.Contains(Fmt.Virgula(fw20, "0.#"), sb.Limite);
        Assert.Equal(fb <= fw20 ? "ok" : "nao", sb.Situacao);
        var sc2 = ch.Single(v => v.Item.StartsWith("Solda entre as chapas"));
        double rc = Math.Sqrt(fb * fb + vMax * vMax / 16);
        Assert.Equal(Fmt.Virgula(rc, "0.#") + " kN", sc2.Valor);
        Assert.Contains(Fmt.Virgula(fw30, "0.#"), sc2.Limite);
        Assert.Contains(Fmt.Virgula(15 * 1.25 * 25 / 1.10, "0.#"), ch.Single(v => v.Item.StartsWith("Chapa:")).Limite);
        d.EmendaCota = 50;
        Assert.Contains(d.Validar(), m => m.StartsWith("Emenda"));
        var j = ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(d));
        Assert.Equal(EmendaPilarJanela.Chapas, j.Emenda); Assert.Equal(50, j.EmendaCota); Assert.Equal(25, j.EmendaPhi); Assert.Equal(0.6, j.EmendaMu);
    }

    [Fact]
    public void ProtensaoConfereComAContaAMao()
    {
        var d = ExemplosJanelaPilar.Galpao();
        var sem = CalculoJanelaPilar.Rodar(d);
        d.Protensao = ProtensaoPilarJanela.Cordoalhas;          // 4 φ12,7 nos cantos, a 5 cm das faces, σpi = 1450 MPa
        Assert.Empty(d.Validar());
        var p = ProtensaoPilarJanela.Calcular(d);
        Assert.Equal(4, p.N); Assert.Equal(0.987, p.Ap1, 9);
        // perdas imediatas: acomodação δ·Ep/L e o encurtamento elástico centrado Δσ = αp·Ap·σ1/(Ac + αp·Ap)
        Assert.Equal(6 * 200000.0 / 120000, p.PerdaAncoragem, 9);
        double eci = 5600 * Math.Sqrt(40), ecij = eci * Math.Pow(d.FcjSaque / 40, 0.5), apj = 200000 / ecij;
        Assert.Equal(apj * p.Ap * p.Sigma1 / (2500 + apj * p.Ap), p.PerdaEncurtamento, 6);
        Assert.Equal(p.Sigma1 - p.PerdaEncurtamento, p.SigmaP0, 9);
        Assert.Equal(p.SigmaP0 - p.PerdaRetracao - p.PerdaFluencia - p.PerdaRelaxacao, p.SigmaInf, 9);
        Assert.InRange(1 - p.SigmaInf / p.SigmaPi, 0.08, 0.30);
        Assert.Equal(p.SigmaInf / 200000 + p.PInf / 2500 * 10 / eci, p.Eps0, 12);

        // seção: as cordoalhas entram com o pré-alongamento; NRd,máx pela conta à mão (εc2 = 2 ‰ em tudo)
        var sec = d.Secao();
        Assert.Equal(4, sec.Cordoalhas.Count);
        var semP = SecaoArmadaPilar.Retangular(ExemplosJanelaPilar.Galpao());
        double fcd = 0.85 * 4 / 1.4, sp = 20000 * (p.Eps0 - 0.002);   // elástica (abaixo de fpyd)
        Assert.True(sp < 0.9 * 190 / 1.15);
        Assert.Equal(FlexoCompressaoObliqua.Limites(semP).NMax + 4 * 0.987 * (-sp - fcd), FlexoCompressaoObliqua.Limites(sec).NMax, 6);

        // no pilar: ELU com Ap + As em equilíbrio, verificações da protensão, P0 nas tensões da desforma
        var r = CalculoJanelaPilar.Rodar(d);
        Assert.All(r.Elu, e => Assert.True(e.R.Convergiu));
        Assert.NotEqual(sem.SecoesCriticas.Max(x => x.Aproveitamento), r.SecoesCriticas.Max(x => x.Aproveitamento));
        var pv = r.Verificacoes.Where(v => v.Grupo == "Protensão").ToList();
        Assert.Equal(4, pv.Count);
        Assert.Equal("ok", pv[0].Situacao);                          // 1450 ≤ mín(1463; 1453,5)
        // embutimento de 80 cm < ℓbpd: o topo do cálice só com a armadura passiva — a mesma conta da janela sem protensão
        Assert.True(d.Embutimento < p.Lbpd);
        var rElu0 = r.Elu.Max(e => FlexoCompressaoObliqua.Aproveitamento(semP, e.R.Secoes[0].N, e.R.Secoes[0].MyTot, e.R.Secoes[0].MzTot));
        Assert.Equal(Fmt.Virgula(rElu0, "0.00"), pv[2].Valor);
        Assert.Equal(rElu0 <= 1 ? "ok" : "nao", pv[2].Situacao);
        double dsig = p.P0 / 2500 * 10;
        Assert.Equal(sem.Fases[0].SigmaT - dsig, r.Fases[0].SigmaT, 6);
        Assert.Equal(sem.Fases[0].SigmaC + dsig, r.Fases[0].SigmaC, 6);

        // protensão + emenda ainda não; contrato
        d.Emenda = EmendaPilarJanela.Bainhas;
        Assert.Contains(d.Validar(), m => m.StartsWith("Protensão com emenda"));
        var j = ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(d));
        Assert.Equal(ProtensaoPilarJanela.Cordoalhas, j.Protensao); Assert.Equal(12.7, j.ProtPhi); Assert.Equal(1450, j.ProtSigmaPi); Assert.Equal(5, j.ProtA);
    }

    [Fact]
    public void CaliceELigacoesConferemComAContaAMao()
    {
        // fatores do embutimento (NBR 9062:2017, tab. 15): lisa ou rugosa 1,5h → 2,0h, chaves 1,2h → 1,6h, interpolados em Md/(Nd·h) de 0,15 a 2,0
        Assert.Equal(1.5, LigacoesPilarJanela.FatorEmbutimento(0.1, "Lisa"), 9);
        Assert.Equal(1.6, LigacoesPilarJanela.FatorEmbutimento(3, "Chaves de cisalhamento"), 9);
        Assert.Equal(1.2 + 0.4 * (1.0 - 0.15) / 1.85, LigacoesPilarJanela.FatorEmbutimento(1.0, "Chaves de cisalhamento"), 9);
        // rugosa vai com a lisa (tab. 15)
        Assert.Equal(1.5 + 0.5 * (1.0 - 0.15) / 1.85, LigacoesPilarJanela.FatorEmbutimento(1.0, "Rugosa"), 9);
        var d = ExemplosJanelaPilar.Galpao();
        d.Interface = "Lisa";
        var cob = d.Niveis.Single(n => n.Nome == "cobertura");
        cob.Ligacao = LigacoesPilarJanela.Chumbador; cob.LigInterface = "Rugosa"; cob.LigAs = 2 * Math.PI * 2.0 * 2.0 / 4;
        var c = CalculoJanelaPilar.Rodar(d);
        var vs = c.Verificacoes.Where(v => v.Grupo == "Cálice e ligações").ToList();
        Assert.Equal(2, vs.Count);
        // embutimento: o maior ℓemb das combinações no topo do cálice, nas duas direções
        double lmin = 40;
        foreach (var e in c.Elu)
        {
            var s = e.R.Secoes[0];
            lmin = Math.Max(lmin, LigacoesPilarJanela.FatorEmbutimento(Math.Abs(s.MyTot) / (s.N * 50), "Lisa") * 50);
            lmin = Math.Max(lmin, LigacoesPilarJanela.FatorEmbutimento(Math.Abs(s.MzTot) / (s.N * 50), "Lisa") * 50);
        }
        Assert.Equal("≥ " + Fmt.Virgula(lmin, "0") + " cm", vs[0].Limite);
        Assert.Equal(80 >= lmin ? "ok" : "nao", vs[0].Situacao);
        // chumbador na cobertura (balanço: sem reação; a força é a do vento que chega pela viga): Hd ≤ μ·(As·fyd + 0,9·Ng), μ rugosa = 1,0
        double hx = 0, hy = 0;
        foreach (var e in c.Elu)
        {
            double ax = 0, ay = 0;
            foreach (var (k, f) in c.CargasNaCombinacao(e.Comb)) if (k.Cota == 1080) { ax += Math.Abs(f * k.Hx); ay += Math.Abs(f * k.Hy); }
            hx = Math.Max(hx, ax); hy = Math.Max(hy, ay);
        }
        Assert.Equal(1.4 * 6, hx, 6);
        Assert.Equal("Hd = " + Fmt.Virgula(Math.Sqrt(hx * hx + hy * hy), "0.#") + " kN", vs[1].Valor);
        Assert.Equal("≤ " + Fmt.Virgula(1.0 * (cob.LigAs * 50 / 1.15 + 0.9 * 120), "0.#") + " kN", vs[1].Limite);
        // contrato
        var j = ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(d));
        Assert.Equal("Lisa", j.Interface);
        var jc = j.Niveis.Single(n => n.Nome == "cobertura");
        Assert.Equal(LigacoesPilarJanela.Chumbador, jc.Ligacao); Assert.Equal("Rugosa", jc.LigInterface); Assert.Equal(cob.LigAs, jc.LigAs, 9);
        Assert.Equal("Lisa", FolhaPilarJanela.Valores(d)["Interface"]);
    }

    [Fact]
    public void PilarDoDesenhoPP1VoltaParaAJanela()
    {
        // ida e volta: janela → valores do template PP-1 → janela
        var d = ExemplosJanelaPilar.Pavimentos();
        d.Interface = "Rugosa"; d.PesoEspecifico = 25;
        var av = new List<string>();
        var r = FolhaPilarJanela.DeValores(FolhaPilarJanela.Valores(d), av);
        Assert.Empty(av);
        Assert.Equal(d.Nome, r.Nome); Assert.Equal(d.Quantidade, r.Quantidade);
        Assert.Equal(d.B, r.B); Assert.Equal(d.H, r.H); Assert.Equal(d.Comprimento, r.Comprimento); Assert.Equal(d.Embutimento, r.Embutimento);
        Assert.Equal("Rugosa", r.Interface); Assert.Equal(d.Fck, r.Fck); Assert.Equal(25, r.PesoEspecifico, 1); Assert.Equal(d.Cobrimento, r.Cobrimento);
        Assert.Equal(d.PhiL, r.PhiL); Assert.Equal(d.Nx, r.Nx); Assert.Equal(d.Ny, r.Ny); Assert.Equal(d.PhiT, r.PhiT); Assert.Equal(d.St, r.St);
        Assert.Equal(d.SupCorrente, r.SupCorrente);
        // o nível intermediário volta com a cota do pé; o topo entra como nível livre
        Assert.Equal(510, r.Niveis.Single(n => n.Nome == "1º piso").Cota, 6);
        Assert.Contains(r.Niveis, n => n.Nome == "topo" && n.Cota == d.Comprimento);
        Assert.All(r.Niveis, n => Assert.Equal(TravamentoPilar.Livre, n.TravX));
        // zonas (medidas do pé) e consolos
        Assert.Equal(d.Zonas.Count, r.Zonas.Count);
        var iv = d.Zonas.Select(z => EstribosPilarJanela.Intervalo(d, z)).ToList();
        for (int i = 0; i < r.Zonas.Count; i++) Assert.Equal(iv[i], EstribosPilarJanela.Intervalo(r, r.Zonas[i]));
        Assert.Equal(d.Consolos.Count, r.Consolos.Count);
        Assert.Equal(d.Consolos[0].Tipo, r.Consolos[0].Tipo); Assert.Equal("3", r.Consolos[0].Faces); Assert.Equal(960, r.Consolos[0].Cota);
        // armadura que a janela não tem: entra aproximada, com aviso
        var v = FolhaPilarJanela.Valores(d);
        v["Longitudinais"] = "Cantos|0|20|1||;Faces 1 e 3|2|16|1||";
        var av2 = new List<string>();
        var r2 = FolhaPilarJanela.DeValores(v, av2);
        Assert.Equal(20, r2.PhiL); Assert.Equal(4, r2.Ny);
        Assert.Contains(av2, a => a.Contains("bitolas mistas"));
    }

    [Fact]
    public void FolhaPP1ComEmendaECordoalhas()
    {
        // emenda com chapas: a junta nas 4 vistas, a cota e as notas; ida e volta janela → folha → janela
        var d = ExemplosJanelaPilar.Pavimentos();
        d.Emenda = EmendaPilarJanela.Chapas; d.EmendaCota = 600; d.EmendaNx = 3; d.EmendaNy = 2;
        var v = FolhaPilarJanela.Valores(d);
        Assert.Equal("Chapas", v["Emenda"]);
        var r = FolhaPilarJanela.Gerar(d);
        Assert.Contains(r.Textos, t => t.Texto.StartsWith("4) EMENDA A 600 cm DA BASE: 6 BARRAS φ25 CA-50 SOLDÁVEL"));
        Assert.Contains(r.Textos, t => t.Texto.Contains("SOLDADAS EM 4 CHAPAS DE CANTO (ABAS DE 15 cm) × 12,5 mm"));
        // detalhe da emenda: as barras das duas peças na relação do aço (6 por peça), a planta do canto
        var be = r.Barras.Single(bt => bt.Nome == "emenda");
        Assert.Equal(12, be.Quantidade); Assert.Equal(25, be.Bitola); Assert.Equal(d.EmendaAncoragem, be.Vertices[0].Y - be.Vertices[1].Y, 6);
        Assert.Contains(r.Textos, t => t.Texto == "DETALHE DA EMENDA (CANTO)");
        Assert.Contains(r.Textos, t => t.Texto.StartsWith("SOLDA NA OBRA ENTRE AS CHAPAS: 30 cm POR CANTO"));
        // ligações com as vigas: da janela para a folha (indicação no nível e nota) e de volta
        var cob = d.Niveis.OrderBy(q => q.Cota).Last();
        cob.Ligacao = LigacoesPilarJanela.Chumbador; cob.LigInterface = "Rugosa"; cob.LigAs = 6.28;
        var vl = FolhaPilarJanela.Valores(d);
        Assert.Single(vl.Tabela("Ligacoes"));
        var rl = FolhaPilarJanela.Gerar(d);
        Assert.Contains(rl.Textos, t => t.Texto == "LIGAÇÃO: CHUMBADOR (As = 6,28 cm²), INTERFACE RUGOSA");
        Assert.Contains(rl.Textos, t => t.Texto.StartsWith("5) LIGAÇÕES COM AS VIGAS"));
        var dl = FolhaPilarJanela.DeValores(vl, new List<string>());
        var nl = dl.Niveis.Single(q => q.Ligacao == LigacoesPilarJanela.Chumbador);
        Assert.Equal(cob.Cota, nl.Cota, 1); Assert.Equal(6.28, nl.LigAs, 6); Assert.Equal("Rugosa", nl.LigInterface);
        Assert.Contains(r.Textos, t => t.Texto.StartsWith("JUNTA GRAUTEADA"));
        Assert.DoesNotContain(r.Tabelas.SelectMany(tb => tb.Linhas), l => l[0].StartsWith("TAXA DE ARM. ATIVA"));
        var av = new List<string>();
        var dv = FolhaPilarJanela.DeValores(v, av);
        Assert.Equal("Chapas", dv.Emenda); Assert.Equal(600, dv.EmendaCota); Assert.Equal(3, dv.EmendaNx); Assert.Equal(d.EmendaPhi, dv.EmendaPhi);
        Assert.Equal(EmendaPilarJanela.Barras(d), EmendaPilarJanela.Barras(dv));

        // protensão: cordoalhas nos cortes da armadura, nota, quadro de peça protendida com a taxa ativa
        var p = ExemplosJanelaPilar.Pavimentos();
        p.Protensao = ProtensaoPilarJanela.Cordoalhas; p.ProtNx = 3; p.ProtNy = 3; p.ProtA = 12;
        var rp = FolhaPilarJanela.Gerar(p);
        int n = ProtensaoPilarJanela.Posicoes(p).Count;
        Assert.Equal(8, n);
        int cortes = rp.Textos.Count(t => t.Texto.StartsWith("SEÇÃO ") && t.Texto.EndsWith(" - ARMADURA"));
        Assert.True(cortes > 0);
        Assert.Equal(n * cortes, rp.Circulos.Count(c => c.Layer == "ARM-CORDOALHA"));
        double ptf = 1450 * 0.987 / 10 / 10;
        Assert.Contains(rp.Textos, t => t.Texto == $"4) PROTENSÃO: 8 CORDOALHAS φ12,7 mm CP-190 RB, σpi = 1450 MPa ({Fmt.Virgula(ptf, "0.0")} tf POR CORDOALHA);");
        var linhas = rp.Tabelas.SelectMany(tb => tb.Linhas).ToList();
        Assert.Contains(linhas, l => l[0].StartsWith("RESISTÊNCIA ATO DA PROT."));
        // na elevação: uma barra CP-190 da base ao topo com as 8 cordoalhas (entra na relação do aço); taxa ativa pela massa nominal
        var cord = rp.Barras.Single(bt => bt.Layer == "ARM-CORDOALHA");
        Assert.Equal("CP-190", cord.Aco); Assert.Equal(8, cord.Quantidade); Assert.Equal(12.7, cord.Bitola);
        Assert.Equal(p.Comprimento, cord.Vertices[1].Y - cord.Vertices[0].Y, 6);
        // volume do quadro (com o consolo)
        double vol = double.Parse(linhas.Single(l => l[0].StartsWith("VOLUME DE CONCRETO"))[1].Replace(" m³", "").Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
        string taxa = linhas.Single(l => l[0].StartsWith("TAXA DE ARM. ATIVA"))[1];
        Assert.Equal(8 * p.Comprimento / 100 * 0.792 / vol, double.Parse(taxa.Replace(" kg/m³", "").Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture), 0);
        Assert.DoesNotContain(rp.Avisos, a => a.Contains("espaço livre mínimo"));
        var dp = FolhaPilarJanela.DeValores(FolhaPilarJanela.Valores(p), new List<string>());
        Assert.Equal(ProtensaoPilarJanela.Posicoes(p), ProtensaoPilarJanela.Posicoes(dp));
        Assert.Equal(p.ProtSigmaPi, dp.ProtSigmaPi);

        // cordoalha em cima da barra passiva do canto: aviso
        p.ProtA = 5;
        Assert.Contains(FolhaPilarJanela.Gerar(p).Avisos, a => a.Contains("espaço livre mínimo"));
    }

    [Fact]
    public void MolasPeloPorticoConferemComAContaAMao()
    {
        // três pilares de galpão ligados na cobertura; o P1 é travado pelos outros dois: k = Σ 3EI/a³
        DadosPilarJanela Pilar(string nome, double b, double h, double emb, double cota, BasePilar bas = BasePilar.Engaste)
        {
            var d = new DadosPilarJanela { Nome = nome, Id = nome, B = b, H = h, Embutimento = emb, Comprimento = cota, Fck = 40, Base = bas };
            d.Niveis.Clear();
            d.Niveis.Add(new DEB.Core.Elementos.Pilar.Janela.NivelPilar { Nome = "cobertura", Cota = cota, TravX = TravamentoPilar.Mola, TravY = TravamentoPilar.Mola });
            return d;
        }
        var p1 = Pilar("P1", 40, 60, 80, 880);
        var p2 = Pilar("P2", 40, 60, 80, 880);
        var p3 = Pilar("P3", 50, 50, 100, 900);
        var lista = new List<DadosPilarJanela> { p1, p2, p3 };
        double eci = 5600 * Math.Sqrt(40) / 10;
        double kx = 3 * 0.8 * eci * 60 * Math.Pow(40, 3) / 12 / Math.Pow(800, 3) + 3 * 0.8 * eci * 50 * Math.Pow(50, 3) / 12 / Math.Pow(800, 3);
        double ky = 3 * 0.8 * eci * 40 * Math.Pow(60, 3) / 12 / Math.Pow(800, 3) + 3 * 0.8 * eci * 50 * Math.Pow(50, 3) / 12 / Math.Pow(800, 3);
        string msg = PorticoPilarJanela.Aplicar(lista, p1);
        Assert.Equal(kx, p1.Niveis[0].KX, 2); Assert.Equal(ky, p1.Niveis[0].KY, 2);
        Assert.Contains("P2, P3", msg);
        // base em mola: soma o giro (a·a/kθ) na flexibilidade; base rotulada fica de fora
        p3.Base = BasePilar.Mola; p3.KBase = 1e8;
        PorticoPilarJanela.Aplicar(lista, p1);
        double kx3 = 1 / (Math.Pow(800, 3) / (3 * 0.8 * eci * 50 * Math.Pow(50, 3) / 12) + 800.0 * 800 / 1e8);
        Assert.Equal(3 * 0.8 * eci * 60 * Math.Pow(40, 3) / 12 / Math.Pow(800, 3) + kx3, p1.Niveis[0].KX, 2);
        p3.Base = BasePilar.Rotula;
        var av = new List<string>();
        var ms = PorticoPilarJanela.Calcular(lista, p1, av);
        Assert.Equal(new[] { "P2" }, ms[0].Pilares);
        Assert.Contains(av, a => a.Contains("P3: base rotulada"));
        // dois níveis num pilar ligado: com o outro nível solto, a mola do nível de baixo é 1/F(a,a) = 3EI/a³
        p2.Niveis.Insert(0, new DEB.Core.Elementos.Pilar.Janela.NivelPilar { Nome = "mezanino", Cota = 480 });
        p1.Niveis.Insert(0, new DEB.Core.Elementos.Pilar.Janela.NivelPilar { Nome = "mezanino", Cota = 480, TravX = TravamentoPilar.Mola });
        PorticoPilarJanela.Aplicar(lista, p1);
        Assert.Equal(3 * 0.8 * eci * 60 * Math.Pow(40, 3) / 12 / Math.Pow(400, 3), p1.Niveis[0].KX, 2);
        // nível sem outro pilar: aviso, a mola fica
        p1.Niveis.Add(new DEB.Core.Elementos.Pilar.Janela.NivelPilar { Nome = "platibanda", Cota = 870, TravX = TravamentoPilar.Mola, KX = 7 });
        Assert.Contains("platibanda: nenhum outro pilar", PorticoPilarJanela.Aplicar(lista, p1));
        Assert.Equal(7, p1.Niveis.Last().KX);
    }

    [Fact]
    public void PilarDoModeloDoRevitEntraNaJanela()
    {
        // grupo levantado no modelo (o mesmo da exportação para o CAD): seção, comprimento, cota da base, embutimento e níveis
        var pc = new DEB.Core.Intercambio.PilarPeca
        {
            Marca = "P7", B = 40, H = 60, L = 900, CotaBase = -1.0, Embutimento = 100,
            Niveis = new List<DEB.Core.Intercambio.NivelPeca> { new DEB.Core.Intercambio.NivelPeca { Nome = "COBERTURA", Cota = 7.5 } },
        };
        var av = new List<string>();
        var d = FolhaPilarJanela.DePeca(pc, av);
        Assert.Equal("r:P7", d.Id); Assert.Equal("P7", d.Nome);
        Assert.Equal(40, d.B); Assert.Equal(60, d.H); Assert.Equal(900, d.Comprimento); Assert.Equal(100, d.Embutimento);
        Assert.Equal(850, d.Niveis.Single(n => n.Nome == "COBERTURA").Cota, 6);
        Assert.Contains(d.Niveis, n => n.Nome == "topo" && n.Cota == 900);
        Assert.Empty(d.Consolos);
        // sem armadura no modelo: a padrão da janela, sem aviso de armadura
        var pad = new DadosPilarJanela();
        Assert.Equal(pad.PhiL, d.PhiL); Assert.Equal(pad.Nx, d.Nx); Assert.Equal(pad.Ny, d.Ny);
        Assert.DoesNotContain(av, a => a.Contains("armadura por linha"));
        // sem níveis e sem embutimento no modelo: só o topo e o embutimento padrão, com aviso (nada inventado)
        var av2 = new List<string>();
        var d2 = FolhaPilarJanela.DePeca(new DEB.Core.Intercambio.PilarPeca { Marca = "P8", B = 30, H = 30, L = 600, CotaBase = -0.8 }, av2);
        Assert.Single(d2.Niveis);
        Assert.Equal(new DadosPilarJanela().Embutimento, d2.Embutimento);
        Assert.Contains(av2, a => a.Contains("não informa o embutimento"));
    }

    [Fact]
    public void PonteRolanteConfereComAContaAMao()
    {
        // 10 t, ponte 60 kN, carro 15 kN, vão 18 m, aproximação 80 cm, 2 rodas a 3 m por lado, viga de rolamento de 6 m
        var d = ExemplosJanelaPilar.Galpao();
        var p = PonteRolanteJanela.Cargas(d);
        Assert.Equal((30 + 115 * 1720.0 / 1800) / 2, p.PMaxRoda, 6);
        Assert.Equal((30 + 115 * 80.0 / 1800) / 2, p.PMinRoda, 6);
        Assert.Equal(1.5, p.K, 9);                                  // roda sobre o pilar + a outra a meio vão
        Assert.Equal(p.PMaxRoda * 1.5 * 1.25, p.RMax, 6);
        Assert.Equal(15.0 / 2 / 2 * 1.5, p.HT, 6);                  // 15 % de 100 kN governa
        Assert.Equal(0.10 * 2 * p.PMaxRoda, p.HL, 6);
        Assert.Equal(1.0, PonteRolanteJanela.FatorInfluencia(2, 600, 600), 9);
        Assert.Equal(3.0, PonteRolanteJanela.FatorInfluencia(4, 150, 600), 9);   // roda 2 sobre o pilar: 1 + 0,75 + 0,75 + 0,5
        // na janela: face 3 (+x) → vertical com ex = +45, transversal em x, longitudinal em y
        var c = CalculoJanelaPilar.Rodar(d);
        Assert.Contains(c.Elu, e => e.Comb.Ponte != null && e.Comb.Ponte.SinalL != 0);
        var k = c.Elu.First(e => e.Comb.Ponte != null && e.Comb.Ponte.Max && e.Comb.Ponte.SinalT > 0 && e.Comb.FVx == 0);
        Assert.Equal('x', k.Comb.ImpDir);
        Assert.True(k.R.Convergiu);
        Assert.Contains(c.Verificacoes, v => v.Grupo == "Ponte rolante" && v.Item.StartsWith("Deslocamento no nível do trilho δx"));
        // contrato: ida e volta
        var d2 = ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(d));
        Assert.Equal(PonteRolanteJanela.Calculada, d2.Ponte); Assert.Equal(45, d2.PonteExc); Assert.Equal(3, d2.PonteFace);
        // fabricante: as reações digitadas, com o impacto
        d.Ponte = PonteRolanteJanela.Fabricante; d.PonteRMax = 100; d.PonteRMin = 20; d.PonteHT = 8; d.PonteHL = 10; d.PonteImpacto = 0.1;
        p = PonteRolanteJanela.Cargas(d);
        Assert.Equal(110, p.RMax, 6); Assert.Equal(22, p.RMin, 6); Assert.Equal(8, p.HT); Assert.Equal(10, p.HL);
        // consolo no nível do trilho e na face da viga de rolamento recebe a reação e a frenagem
        d.Consolos.Add(new ConsoloJanela { Tipo = ConsolosPilarJanela.Catalogo[0].Nome, Faces = "3", Cota = 700 });
        var q = ConsolosPilarJanela.Carga(d, d.Consolos[0], 3);
        Assert.Equal(110, q.Vq, 6); Assert.Equal(8, q.Hq, 6); Assert.Equal(20, q.A, 6);
        Assert.Contains("ponte rolante", q.Nomes);
    }
}
