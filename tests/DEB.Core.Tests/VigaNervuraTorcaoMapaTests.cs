using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Decisões do engenheiro de 04/12/2026 sobre a viga com nervura estreita do 2º estágio e o mapa de cores (D70 e D71): (1) estribo da peça
/// sempre fechado com a nervura estreita; (2) o estribo da nervura só conta na torção com os ramos dentro da parede he da seção vazada
/// equivalente (NBR 6118, 17.5.1.4.1, 17.5.1.6 e 18.3.4); (3) mapa de cores com τ, σ1, σ2, von Mises e Tresca; (5) campos do estribo da
/// nervura na aba ARMADURAS (vazio = o estribo da peça).
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class VigaNervuraTorcaoMapaTests
{
    private static ValoresTemplate Valores(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "40"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        v["Longitudinais"] = "Inferior|3|16|1|0|0||;Superior|2|10|1|0|0||";
        v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "5";
        v[TemplateVigaPreMoldada.ParHLaje] = "20"; v[TemplateVigaPreMoldada.ParMesaE] = "30"; v[TemplateVigaPreMoldada.ParMesaD] = "45";
        ajustar?.Invoke(v);
        return v;
    }

    /// <summary>Nervura estreita (b,2ºestágio digitado, centrada) na peça 40 × 60.</summary>
    private static ValoresTemplate Estreita(string bNervura, Action<ValoresTemplate> ajustar = null) => Valores(x =>
    {
        x[TemplateVigaPreMoldada.ParBNervura] = bNervura; ajustar?.Invoke(x);
    });

    private static readonly Action<ValoresTemplate> Aba = x => { x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "15"; x["AbaAltura"] = "20"; };

    // ------------------------------------------------------------------ (1) estribo da peça sempre fechado com a nervura estreita

    [Fact]
    public void AbertoComNervuraEstreitaViraFechado()
    {
        var cfg = new ConfiguracaoArmadura();
        var va = Estreita("30", x => x["EstTipo"] = TemplateVigaPreMoldada.EstAberto);
        var vf = Estreita("30", x => x["EstTipo"] = TemplateVigaPreMoldada.EstFechado);
        Assert.False(TemplateVigaPreMoldada.EstriboDaPecaAberto(va));
        Assert.True(TemplateVigaPreMoldada.AbertoTrocadoPorFechado(va));
        // desenho e relação: a mesma forma do fechado, com o aviso
        var ra = new TemplateVigaPreMoldada().Gerar(va, cfg); var rf = new TemplateVigaPreMoldada().Gerar(vf, cfg);
        var ea = ra.Barras.Single(b => b.Nome == "estribo"); var ef = rf.Barras.Single(b => b.Nome == "estribo");
        Assert.Equal(ef.Vertices, ea.Vertices);
        Assert.True(ea.Vertices.Count > 4);   // fechado com ganchos (o U tem 4 vértices)
        Assert.Contains(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, ra.Avisos);
        Assert.DoesNotContain(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, rf.Avisos);
        // 3D: todos os estribos fechados
        var est = DEB.Core.Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout.Compute(va, cfg, 0, 0)
            .Where(b => b.Role == DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D.BarRole.Stirrup).ToList();
        Assert.NotEmpty(est);
        Assert.All(est, b => Assert.True(b.Closed));
        // cálculo: o mesmo do fechado (o U não perde a torção), com o aviso
        var cargas = new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 };
        var ca = CalculoViga.Calcular(Estreita("30", x => { Aba(x); x["EstTipo"] = TemplateVigaPreMoldada.EstAberto; }), cargas);
        var cf = CalculoViga.Calcular(Estreita("30", Aba), cargas);
        Assert.Equal(cf.Verificacoes.Single(x => x.Codigo == "K15").Valor, ca.Verificacoes.Single(x => x.Codigo == "K15").Valor);
        Assert.Contains(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, ca.Avisos);
    }

    [Fact]
    public void AbertoSemNervuraEstreitaContinuaAberto()
    {
        var cfg = new ConfiguracaoArmadura();
        // nervura na largura da peça (b,2ºestágio vazio): o estribo da peça sobe e o U vale como antes
        var v = Valores(x => x["EstTipo"] = TemplateVigaPreMoldada.EstAberto);
        Assert.Null(TemplateVigaPreMoldada.EstriboNervura(v));
        Assert.True(TemplateVigaPreMoldada.EstriboDaPecaAberto(v));
        Assert.False(TemplateVigaPreMoldada.AbertoTrocadoPorFechado(v));
        var r = new TemplateVigaPreMoldada().Gerar(v, cfg);
        Assert.Equal(4, r.Barras.Single(b => b.Nome == "estribo").Vertices.Count);
        Assert.DoesNotContain(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, r.Avisos);
    }

    // ------------------------------------------------------------------ (2) contorno crítico da torção

    /// <summary>dn = (b − (bn − øn))/2: o eixo do ramo do estribo da nervura medido da face da peça (cm).</summary>
    private static double Dn(ValoresTemplate v, double phiPeca)
    {
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        double phiN = en.BitolaPropria ? en.Bitola : phiPeca;
        return (v.Numero("B") - (en.Largura - phiN / 10)) / 2;
    }

    [Fact]
    public void NervuraDentroDaParedeContaNaTorcao()
    {
        // peça 40 × 60: A/u = 2400/200 = 12 cm = he; nervura 30 → estribo 25 cm, eixo do ramo a (40 − 24,2)/2 = 7,9 cm da face: dentro
        var cargas = new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 };
        var v = Estreita("30", Aba);
        var r = CalculoViga.Calcular(v, cargas);
        var mem = r.Memoria.SelectMany(m => m.Linhas).ToList();
        string dn = Fmt.Virgula(Dn(v, r.EstBitola), "0.0");
        Assert.Contains(mem, l => l.StartsWith("Contorno crítico da torção") && l.Contains("A = b·h = 40 × 60 = 2400 cm²") && l.Contains("he = A/u = 12,0 cm"));
        Assert.Contains(mem, l => l.Contains($"= {dn} cm da face ≤ he = 12,0 cm: DENTRO da parede"));
        Assert.Contains(mem, l => l.StartsWith("Torção com os dois estribos") && l.Contains("k = Ae,n/Ae = "));
        Assert.StartsWith("Estribos nas pontas, peça + nervura (cortante + torção pelos dois estribos fechados)", r.Verificacoes.Single(x => x.Codigo == "K15").Descricao);
    }

    [Fact]
    public void NervuraForaDaParedeNaoContaNaTorcao()
    {
        // nervura 15 → estribo 10 cm, eixo do ramo a (40 − 9,2)/2 ≈ 15,4 cm da face > he = 12 cm: fora da parede (no núcleo)
        var cargas = new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 };
        var v = Estreita("15", Aba);
        var r = CalculoViga.Calcular(v, cargas);
        var mem = r.Memoria.SelectMany(m => m.Linhas).ToList();
        string dn = Fmt.Virgula(Dn(v, r.EstBitola), "0.0");
        Assert.True(Dn(v, r.EstBitola) > 12);
        Assert.Contains(mem, l => l.Contains($"= {dn} cm da face > he = 12,0 cm: FORA da parede") && l.Contains("NÃO conta na torção"));
        Assert.DoesNotContain(mem, l => l.StartsWith("Torção com os dois estribos"));
        var k15 = r.Verificacoes.Single(x => x.Codigo == "K15");
        Assert.Contains("torção só no estribo da peça", k15.Descricao);
        Assert.Equal(SituacaoVerificacao.Ok, k15.Situacao);
        // continua contando no cortante: K6 com peça + nervura, e K6 e K15 com os mesmos estribos
        var k6 = r.Verificacoes.Single(x => x.Codigo == "K6");
        Assert.Contains("nervura 2 ramos", k6.Valor);
        Assert.Equal(SituacaoVerificacao.Ok, k6.Situacao);
        string Primeiro(string s) => s.Substring(0, s.IndexOf(' '));
        Assert.Equal(Primeiro(k6.Valor), Primeiro(k15.Valor));
    }

    [Fact]
    public void ForaDaParedeAPecaLevaATorcaoToda()
    {
        // torção forte: dentro da parede o estribo da nervura ajuda; fora, a peça leva tudo e o espaçamento da ponta não pode ser maior
        var cargas = new CargasViga { GAba = 60, QAba = 40, ApoioE = 15, ApoioD = 15 };
        var rIn = CalculoViga.Calcular(Estreita("30", Aba), cargas);
        var rOut = CalculoViga.Calcular(Estreita("15", Aba), cargas);
        Assert.True(rOut.EspPonta <= rIn.EspPonta + 1e-9 || rOut.EstBitola > rIn.EstBitola);
        foreach (var r in new[] { rIn, rOut })
            foreach (var c in new[] { "K6", "K15" })
                Assert.NotEqual(SituacaoVerificacao.NaoAtende, r.Verificacoes.Single(x => x.Codigo == c).Situacao);
        // fora da parede: a torção que a peça leva (Ot) cobre T
        var lin = rOut.Memoria.SelectMany(m => m.Linhas).Single(l => l.StartsWith("Na ponta: T = "));
        Assert.Contains("o estribo da nervura fica com o cortante", lin);
    }

    [Fact]
    public void SecaoVazadaGuardaAEU()
    {
        var s = TorcaoViga.Secao(40, 60, 4);
        Assert.Equal(2400, s.A, 9); Assert.Equal(200, s.U, 9); Assert.Equal(12, s.He, 9);
        Assert.True(s.NaParede(12)); Assert.False(s.NaParede(12.01));
    }

    /// <summary>
    /// O trecho da memória da torção nos dois casos (ramo dentro e fora da parede), para o engenheiro: só roda com ARM_NERVURA_SAIDA = pasta.
    /// </summary>
    [Fact]
    public void GerarMemoriaTorcaoParaConferir()
    {
        string saida = Environment.GetEnvironmentVariable("ARM_NERVURA_SAIDA");
        if (string.IsNullOrEmpty(saida)) return;
        Directory.CreateDirectory(saida);
        var cargas = new CargasViga { GAba = 60, QAba = 40, ApoioE = 15, ApoioD = 15 };
        var sb = new StringBuilder("<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><style>body{font:14px/1.45 Segoe UI,Arial;margin:18px;max-width:1300px}" +
                                   "h2{font-size:17px;margin:18px 0 6px}li{margin:3px 0}.k{font-family:Consolas,monospace;font-size:13px;background:#f4f4f4;padding:6px}</style></head><body>");
        foreach (var (nome, bn) in new[] { ("Ramo DENTRO da parede: peça 40 × 60, b,2ºestágio = 30 cm", "30"), ("Ramo FORA da parede: peça 40 × 60, b,2ºestágio = 15 cm", "15") })
        {
            var r = CalculoViga.Calcular(Estreita(bn, Aba), cargas);
            var m10 = r.Memoria.First(m => m.Titulo.StartsWith("10."));
            sb.Append($"<h2>{nome} (aba à direita com g = 60 e q = 40 kN/m)</h2><p><b>{m10.Titulo}</b></p><ul>");
            foreach (var l in m10.Linhas) sb.Append("<li>").Append(System.Net.WebUtility.HtmlEncode(l)).Append("</li>");
            sb.Append("</ul><div class=\"k\">");
            foreach (var c in new[] { "K6", "K15" })
            {
                var k = r.Verificacoes.Single(x => x.Codigo == c);
                sb.Append(System.Net.WebUtility.HtmlEncode($"{k.Codigo} — {k.Descricao}: {k.Valor} {k.Limite} → {k.Selo}")).Append("<br>");
            }
            sb.Append(System.Net.WebUtility.HtmlEncode($"Estribos propostos: ø{r.EstBitola} c/{r.EspPonta} (pontas) c/{r.EspVao} (vão)")).Append("</div>");
        }
        File.WriteAllText(Path.Combine(saida, "memoria_torcao.html"), sb.Append("</body></html>").ToString(), new UTF8Encoding(false));
    }

    // ------------------------------------------------------------------ (3) mapa de cores: τ, σ1, σ2, von Mises, Tresca

    private static CalculoJanelaViga Viga(string id) =>
        CalculoJanelaViga.Rodar(id == "clareza" ? JanelaVigaClarezaTests.VigaExemplo() : ExemplosJanelaViga.Vigas().First(v => v.Id == id), new ConfiguracaoArmadura());

    public static IEnumerable<object[]> Protendidas() => JanelaVigaClarezaTests.Protendidas();

    [Theory]
    [MemberData(nameof(Protendidas))]
    public void TauIntegraParaOCortante(string id)
    {
        var c = Viga(id); var rp = c.Calculo.Protensao; var s = rp.Secao;
        foreach (var m in rp.Modelos)
        {
            var sc = m.SecaoFinal; var pc = TensaoCisalhamento.PerfilComposto(s, sc);
            foreach (var cb in MapaTensoesJanela.Situacoes.Where(m.Tensoes.ContainsKey))
            {
                var ce = m.Contas.Cortantes[cb];
                for (int i = 0; i < m.X.Length; i += 5)
                {
                    // ∫τ·b·dz por estágio (Simpson por intervalo: τ·b = V·S/I é cúbico em z dentro do intervalo)
                    double Integral(double v1, double v2)
                    {
                        double soma = 0;
                        foreach (var (za, zb, _) in TensaoCisalhamento.Intervalos(s, sc, true))
                        {
                            double zm = (za + zb) / 2, e = (zb - za) * 1e-6;
                            double f(double z, double zl) => TensaoCisalhamento.Tau(s, sc, pc, v1, v2, z, zl) * TensaoCisalhamento.LarguraReal(s, sc, zl);
                            soma += (zb - za) / 6 * (f(za, za + e) + 4 * f(zm, zm) + f(zb, zb - e));
                        }
                        return soma;
                    }
                    Assert.Equal(ce.Peca[i], Integral(ce.Peca[i], 0), 6);
                    Assert.Equal(ce.Composta[i], Integral(0, ce.Composta[i]), 6);
                    // τ nula nas fibras extremas
                    Assert.Equal(0, TensaoCisalhamento.Tau(s, sc, pc, ce.Peca[i], ce.Composta[i], 0, 1e-6), 9);
                    Assert.Equal(0, TensaoCisalhamento.Tau(s, sc, pc, 0, ce.Composta[i], sc.H, sc.H - 1e-6), 9);
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Protendidas))]
    public void PrincipaisEMisesCoerentesComSigmaETau(string id)
    {
        var c = Viga(id); var rp = c.Calculo.Protensao; var s = rp.Secao;
        var g = GrandezaMapa.Ids.ToDictionary(q => q, q => GrandezaMapa.Por(q, s));
        foreach (var m in rp.Modelos)
            foreach (var cb in MapaTensoesJanela.Situacoes.Where(m.Tensoes.ContainsKey))
                for (int i = 0; i < m.X.Length; i += 4)
                {
                    var d = g.ToDictionary(kv => kv.Key, kv => kv.Value.Valores(m, cb, i));
                    var sig = d[GrandezaMapa.Sigma];
                    var t = m.Tensoes[cb];
                    // nas fibras extremas (τ = 0): σ1 e σ2 = σ e 0; von Mises = Tresca = |σ|
                    double zTopo = sig.Trechos.Max(q => q.Z1);
                    foreach (double z in new[] { 0, zTopo })
                    {
                        double sg = sig.Valor(z);
                        Assert.Equal(0, d[GrandezaMapa.Tau].Valor(z), 6);
                        Assert.Equal(Math.Max(sg, 0), d[GrandezaMapa.Sigma1].Valor(z), 6);
                        Assert.Equal(Math.Min(sg, 0), d[GrandezaMapa.Sigma2].Valor(z), 6);
                        Assert.Equal(Math.Abs(sg), d[GrandezaMapa.Mises].Valor(z), 6);
                        Assert.Equal(Math.Abs(sg), d[GrandezaMapa.Tresca].Valor(z), 6);
                    }
                    Assert.Equal(t.Base[i], sig.Valor(0), 9);
                    // em todos os nós: Tresca = σ1 − σ2, σ1·σ2 = −τ², Mises² = σ² + 3τ², e σ1 ≥ 0 ≥ σ2
                    var tau = d[GrandezaMapa.Tau];
                    for (int k = 0; k < tau.Trechos.Count; k++)
                    {
                        var tt = tau.Trechos[k];
                        foreach (var (z, tv, pega) in new[] { (tt.Z0, tt.V0, (Func<(double, double, double, double, bool), double>)(q => q.Item2)), (tt.Z1, tt.V1, q => q.Item4) })
                        {
                            double s1 = pega(d[GrandezaMapa.Sigma1].Trechos[k]), s2 = pega(d[GrandezaMapa.Sigma2].Trechos[k]);
                            double vm = pega(d[GrandezaMapa.Mises].Trechos[k]), tr = pega(d[GrandezaMapa.Tresca].Trechos[k]);
                            double sg = s1 + s2;   // σ = σ1 + σ2
                            Assert.True(s1 >= -1e-12 && s2 <= 1e-12);
                            Assert.Equal(tr, s1 - s2, 9);
                            Assert.Equal(-tv * tv, s1 * s2, 6);
                            Assert.Equal(sg * sg + 3 * tv * tv, vm * vm, 6);
                        }
                    }
                }
    }

    [Fact]
    public void TauNoEstagioCertoENaLarguraReal()
    {
        // ato: só a peça (o 2º estágio não trabalha); serviço: a capa leva o cortante da seção composta, dividido pela largura real
        var c = Viga("clareza"); var rp = c.Calculo.Protensao; var s = rp.Secao;
        var m = rp.Modelos[0]; var g = GrandezaMapa.Por(GrandezaMapa.Tau, s);
        var ato = g.Valores(m, CombinacaoProtensao.Ato, m.IMeio - 3);
        Assert.All(ato.Trechos, t => Assert.False(t.Capa));
        var serv = g.Valores(m, CombinacaoProtensao.Rara, 2);
        Assert.Contains(serv.Trechos, t => t.Capa);
        // no apoio, |τ| máximo da peça perto do CG (alma), não nas fibras extremas
        var ex = serv.Extremo();
        Assert.True(ex.Z > 0.15 * s.H && ex.Z < s.H, $"extremo de τ em z = {ex.Z}");
        // V da situação é o da análise: cortante na seção composta = Vg2 + Vq na rara (o mesmo sinal do da peça perto do apoio esquerdo)
        var ce = m.Contas.Cortantes[CombinacaoProtensao.Rara];
        Assert.True(Math.Abs(ce.Composta[2]) > 0);
        Assert.Equal(Math.Sign(ce.Peca[2]), Math.Sign(ce.Composta[2]));
    }

    [Fact]
    public void AbaLevaSoAVariantePadraoEOsOutrosVemSobPedido()
    {
        var c = Viga("clareza"); var rp = c.Calculo.Protensao;
        var abas = RelatorioJanelaViga.Abas(c, "kN", new ConfiguracaoArmadura(), null);
        string ps = abas["abas"].Itens.First(a => a["id"].Texto == "porsecao")["html"].Texto;
        Assert.Equal(1, CountOf(ps, "class=\"mapavar\""));
        Assert.Contains("data-mapa=\"g\"", ps);
        foreach (var id in GrandezaMapa.Ids) Assert.Contains($"value=\"{id}\"", ps);
        Assert.True(ps.Length < 250_000, $"aba Por seção com {ps.Length} caracteres");
        // cada variante sob pedido: a grandeza na legenda; as de sinal único com escala de zero ao extremo
        foreach (var id in GrandezaMapa.Ids)
            foreach (var cb in MapaTensoesJanela.Situacoes.Where(rp.Modelos[1].Tensoes.ContainsKey))
            {
                string h = MapaTensoesJanela.VarianteDoPedido(c, 1, (int)cb, id);
                Assert.Contains($"data-var=\"1|{(int)cb}|{id}\"", h);
                Assert.Contains(GrandezaMapa.NomeDe(id).Substring(0, 6), h);
                Assert.Contains("extremo", h);
                Assert.True(h.Length < 400_000, $"{id}/{cb}: {h.Length}");
            }
        var gm = GrandezaMapa.Por(GrandezaMapa.Mises, rp.Secao);
        var fx = MapaTensoesJanela.Faixa(gm, MapaTensoesJanela.Extremo(gm, rp.Modelos[0], CombinacaoProtensao.Rara).V);
        Assert.Equal(0, fx.Lo);
        var g2 = GrandezaMapa.Por(GrandezaMapa.Sigma2, rp.Secao);
        var f2 = MapaTensoesJanela.Faixa(g2, MapaTensoesJanela.Extremo(g2, rp.Modelos[0], CombinacaoProtensao.Rara).V);
        Assert.Equal(0, f2.Hi); Assert.True(f2.Lo < 0);
        var gs = GrandezaMapa.Por(GrandezaMapa.Sigma, rp.Secao);
        var fs = MapaTensoesJanela.Faixa(gs, MapaTensoesJanela.Extremo(gs, rp.Modelos[0], CombinacaoProtensao.Rara).V);
        Assert.Equal(-fs.Hi, fs.Lo);
    }

    [Fact]
    public void SemCortanteAGrandezaFicaIndisponivel()
    {
        var c = Viga("clareza"); var rp = c.Calculo.Protensao;
        rp.Modelos[0].Contas.Cortantes.Remove(CombinacaoProtensao.Frequente);
        string h = MapaTensoesJanela.VarianteDoPedido(c, 0, (int)CombinacaoProtensao.Frequente, GrandezaMapa.Mises);
        Assert.Contains("indisponível nesta situação", h);
        Assert.DoesNotContain("<svg", h);
        // a tensão normal continua
        Assert.Contains("<svg", MapaTensoesJanela.VarianteDoPedido(c, 0, (int)CombinacaoProtensao.Frequente, GrandezaMapa.Sigma));
    }

    [Fact]
    public void PedidoMapaPeloServico()
    {
        var vigas = ExemplosJanelaViga.Vigas();
        var s = new ServicoJanelaViga(new HospedeiroDemonstracao(vigas));
        ValorJson Pedir(string pedido, Action<ValorJson> mais)
        {
            var m = ValorJson.NovoObjeto().Definir("id", 7).Definir("pedido", pedido).Definir("unidades", "kN");
            mais(m);
            return Json.Ler(s.Receber(Json.Gravar(m, false)));
        }
        string idProt = vigas.First(v => v.Valores.SimNao("Protendida")).Id;
        var viga = Pedir("ler", m => m.Definir("idViga", idProt))["viga"];
        var r = Pedir("mapa", m => m.Definir("viga", viga).Definir("modelo", 0).Definir("situacao", (int)CombinacaoProtensao.Rara).Definir("grandeza", GrandezaMapa.Tau));
        Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
        Assert.Contains($"data-var=\"0|{(int)CombinacaoProtensao.Rara}|tau\"", r["html"].Texto);
        var ruim = Pedir("mapa", m => m.Definir("viga", viga).Definir("modelo", 9).Definir("situacao", 4).Definir("grandeza", "tau"));
        Assert.False(ruim["ok"].Booleano);
    }

    /// <summary>
    /// Imagens para o engenheiro: só roda com ARM_NERVURA_SAIDA = pasta. Uma página por grandeza nova (semirrígido, ELS rara, seção perto do
    /// apoio esquerdo, onde o cortante é grande) com a folha de estilo do relatório; o PNG é feito pelo Edge sem cabeça.
    /// </summary>
    [Fact]
    public void GerarMapasParaConferir()
    {
        string saida = Environment.GetEnvironmentVariable("ARM_NERVURA_SAIDA");
        if (string.IsNullOrEmpty(saida)) return;
        Directory.CreateDirectory(saida);
        var c = Viga("clareza"); var rp = c.Calculo.Protensao;
        string css = RelatorioJanelaViga.Estilo();
        int k = rp.Modelos.Count > 1 ? 1 : 0;
        var m = rp.Modelos[k];
        var pior = rp.Modelos.OrderBy(q => q.MRdSobreMSdMin).First();
        var est = RelatorioJanelaViga.Estacoes(pior);
        // a estação do seletor perto do apoio esquerdo, além dele (d do apoio)
        int iSel = MapaTensoesJanela.EstacoesSecao(m, est).Where(i => m.X[i] > m.Xa + 1).OrderBy(i => m.X[i]).First();
        foreach (var id in GrandezaMapa.Ids)
        {
            string h = MapaTensoesJanela.Variante(c, rp, k, CombinacaoProtensao.Rara, id, est, iSel);
            File.WriteAllText(Path.Combine(saida, $"mapa_{id}.html"),
                $"<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><style>{css} body.rel{{padding:14px 18px;max-width:1500px}} .mapa [hidden]{{display:none!important}}</style></head>" +
                $"<body class=\"rel\"><div class=\"mapa\"><h4>Mapa de cores — {System.Net.WebUtility.HtmlEncode(GrandezaMapa.NomeDe(id))}</h4>{h}</div></body></html>", new UTF8Encoding(false));
        }
    }

    // ------------------------------------------------------------------ (5) campos do estribo da nervura na aba ARMADURAS

    [Fact]
    public void CamposDoEstriboDaNervuraNaAbaArmaduras()
    {
        var par = new TemplateVigaPreMoldada().Parametros;
        var capa = ArmadurasJanelaViga.Secoes(par).Single(s => s.Id == "capa");
        var pb = capa.Parametros.Single(p => p.Nome == TemplateVigaPreMoldada.ParNervEstBitola);
        var pe = capa.Parametros.Single(p => p.Nome == TemplateVigaPreMoldada.ParNervEstEsp);
        // definição para a página: aceita vazio, com o significado
        Assert.Equal("= a do estribo da peça", ArmadurasJanelaViga.ParametroJson(pb)["vazio"].Texto);
        Assert.Equal("= os do estribo da peça", ArmadurasJanelaViga.ParametroJson(pe)["vazio"].Texto);
        Assert.Null(ArmadurasJanelaViga.ParametroJson(par.Single(p => p.Nome == "EstEspVao"))["vazio"]);
        // gravar e limpar pela regra da aba
        var v = Estreita("30");
        Assert.Null(ArmadurasJanelaViga.Aplicar(v, pb, "10"));
        Assert.Null(ArmadurasJanelaViga.Aplicar(v, pe, "12,5"));
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        Assert.True(en.BitolaPropria); Assert.Equal(10, en.Bitola); Assert.Equal(12.5, en.Espacamento);
        Assert.Null(ArmadurasJanelaViga.Aplicar(v, pb, ""));
        Assert.Null(ArmadurasJanelaViga.Aplicar(v, pe, " "));
        Assert.Equal("", v[TemplateVigaPreMoldada.ParNervEstBitola]); Assert.Equal("", v[TemplateVigaPreMoldada.ParNervEstEsp]);
        en = TemplateVigaPreMoldada.EstriboNervura(v);
        Assert.False(en.BitolaPropria); Assert.Equal(0, en.Espacamento);
        Assert.Equal(v.Numero("EstBitola"), en.Bitola);
        // número obrigatório continua sem aceitar vazio
        Assert.NotNull(ArmadurasJanelaViga.Aplicar(v, par.Single(p => p.Nome == "EstEspVao"), ""));
        // o cálculo pela janela usa a bitola própria
        var r = CalculoViga.Calcular(Estreita("30", x => { x[TemplateVigaPreMoldada.ParNervEstBitola] = "10"; }), new CargasViga { G = 15, Q = 8 });
        Assert.Contains(r.Memoria.SelectMany(m => m.Linhas), l => l.Contains("com bitola própria øn = 10"));
    }

    private static int CountOf(string s, string t) { int n = 0, i = 0; while ((i = s.IndexOf(t, i, StringComparison.Ordinal)) >= 0) { n++; i += t.Length; } return n; }
}
