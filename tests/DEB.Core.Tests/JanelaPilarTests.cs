using System;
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
            Assert.True(sw.ElapsedMilliseconds < 20000);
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
                Assert.True(s.Milissegundos < 60000);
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
}
