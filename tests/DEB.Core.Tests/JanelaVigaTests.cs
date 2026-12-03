using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Janela de análise de viga (D56): o serviço de mensagens (pedido JSON → resposta JSON) sem navegador, o contrato da viga, a página
/// (recursos presentes, nada externo) e o que foi acrescentado ao resultado da protensão para o relatório.
/// </summary>
[Collection("Pilar")]   // o catálogo de dentes é estático
public class JanelaVigaTests
{
    private static (ServicoJanelaViga Srv, HospedeiroDemonstracao Host) Servico() { var h = new HospedeiroDemonstracao(ExemplosJanelaViga.Vigas()); return (new ServicoJanelaViga(h), h); }

    private static ValorJson Pedir(ServicoJanelaViga s, string pedido, Action<ValorJson> mais = null, string un = "tf")
    {
        var m = ValorJson.NovoObjeto().Definir("id", 7).Definir("pedido", pedido).Definir("unidades", un);
        mais?.Invoke(m);
        var r = Json.Ler(s.Receber(Json.Gravar(m, false)));
        Assert.Equal(pedido, r["pedido"].Texto);
        Assert.Equal(7, r["id"].Numero);
        return r;
    }

    private static ValorJson Viga(ServicoJanelaViga s, string id) => Pedir(s, "ler", m => m.Definir("idViga", id))["viga"];

    private static ValorJson Calcular(ServicoJanelaViga s, ValorJson viga, string un = "tf")
    {
        var r = Pedir(s, "calcular", m => m.Definir("viga", viga), un);
        Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
        return r["resultado"];
    }

    [Fact]
    public void InicioTrazHospedeiroOpcoesUnidadesEVigas()
    {
        var (s, _) = Servico();
        var r = Pedir(s, "inicio");
        Assert.True(r["ok"].Booleano);
        Assert.Equal("demonstração", r["hospedeiro"]["nome"].Texto);
        Assert.False(r["hospedeiro"]["podeAplicar"].Booleano);
        Assert.NotEmpty(r["hospedeiro"]["motivoSemAplicar"].Texto);
        Assert.Equal(8, r["vigas"].Quantidade);   // D57: + I, calha U e terça T; D70: + V8 (nervura do 2º estágio)
        Assert.Contains(r["opcoes"]["formas"].Itens, f => f["id"].Texto == "P");
        // só o automático e a barra funcionam; os outros aparecem desabilitados
        Assert.Equal(new[] { "auto" }, r["opcoes"]["solvers"].Itens.Where(q => q["ativo"].Booleano).Select(q => q["id"].Texto));
        Assert.Equal(new[] { "barra" }, r["opcoes"]["tiposAnalise"].Itens.Where(q => q["ativo"].Booleano).Select(q => q["id"].Texto));
        Assert.Equal("tf", r["unidades"]["forca"]["s"].Texto);
        Assert.Equal("kN", Pedir(s, "inicio", un: "kN")["unidades"]["forca"]["s"].Texto);
    }

    [Fact]
    public void ListarLerEPadraoVoltamOMesmoContrato()
    {
        var (s, _) = Servico();
        var l = Pedir(s, "listar");
        Assert.Equal(new[] { "V1", "V2", "V3", "V4", "V5", "C1", "T1", "V8" }, l["vigas"].Itens.Select(q => q["nome"].Texto));
        Assert.Equal("CP", l["vigas"][1]["tipo"].Texto);
        Assert.Equal("poligonal", l["vigas"][3]["secao"].Texto);
        var v2 = Viga(s, "ex2");
        Assert.Equal("Sim", v2["valores"]["Protendida"].Texto);
        Assert.Equal("L", Viga(s, "ex3")["forma"].Texto);   // a forma é reconhecida pelos valores do template
        var p = Pedir(s, "padrao");
        Assert.Equal("ret", p["viga"]["forma"].Texto);
        var r = Pedir(s, "ler", m => m.Definir("idViga", "nao-existe"));
        Assert.False(r["ok"].Booleano);
        Assert.Contains("não está", r["erro"].Texto);
    }

    [Fact]
    public void ContratoDaVigaIdaEVolta()
    {
        foreach (var v in ExemplosJanelaViga.Vigas())
        {
            string a = Json.Gravar(ContratoJanelaViga.ParaJson(v), false);
            var d = ContratoJanelaViga.DeJson(Json.Ler(a));
            Assert.Equal(a, Json.Gravar(ContratoJanelaViga.ParaJson(d), false));
        }
        var ex = Assert.Throws<FormatException>(() => ContratoJanelaViga.DeJson(Json.Ler("{\"forma\":\"X\"}")));
        Assert.Contains("viga.forma", ex.Message);
        var ex2 = Assert.Throws<FormatException>(() => ContratoJanelaViga.DeJson(Json.Ler("{\"entrada\":{\"vigaCP\":\"três\"}}")));
        Assert.Contains("viga.entrada.vigaCP", ex2.Message);
    }

    [Fact]
    public void CalculaVigaArmadaComFolhaSecoesRelatorioERelacaoDoAco()
    {
        var (s, _) = Servico();
        var res = Calcular(s, Viga(s, "ex1"));
        var resumo = res["resumo"];
        Assert.Contains(resumo["situacao"].Texto, new[] { "OK", "CONFERIR", "NÃO ATENDE" });
        Assert.StartsWith("V1 (30 x 80)", resumo["titulo"].Texto);
        // a folha é o desenho do template (fôrmas, armaduras) e da análise, em SVG
        string svg = res["folha"]["svg"].Texto;
        Assert.StartsWith("<svg", svg);
        Assert.Contains("FÔRMAS EM ELEVAÇÃO", svg);
        Assert.Contains("ARMADURAS EM ELEVAÇÃO", svg);
        Assert.Matches(new Regex(@"\d+ N\d+ ø\d+\.\d"), svg);   // descrição das barras pelo formatador do núcleo
        Assert.Contains("RELAÇÃO DO AÇO", svg);
        Assert.True(res["folha"]["yFim"].Numero > 0);
        // seções da coluna: as letras da folha (dentes e vão)
        var secoes = res["secoes"].Itens.Select(q => q["letra"].Texto).ToList();
        Assert.Contains("A", secoes); Assert.Contains("B", secoes);
        Assert.All(res["secoes"].Itens, q => Assert.Contains("<svg", q["svg"].Texto));
        Assert.Contains(res["secoes"].Itens, q => q["legenda"].Itens.Any(l => l.Texto.StartsWith("Inferior")));
        // na seção do dente, a costura (U horizontal) com as duas pernas: a contagem é par (antes, só a 1ª perna de cada U)
        var cost = res["secoes"].Itens.First(q => q["letra"].Texto == "A")["legenda"].Itens.Select(l => l.Texto).Single(l => l.StartsWith("Costura do dente: "));
        int nCost = int.Parse(cost.Substring("Costura do dente: ".Length).Split(' ')[0], CultureInfo.InvariantCulture);
        Assert.True(nCost >= 2 && nCost % 2 == 0, cost);   // ex1: 3 níveis → 6
        // séries da análise e modelo 3D
        Assert.True(res["diagramas"]["modelos"][0]["md"].Quantidade > 10);
        Assert.True(res["modelo3d"]["barras"].Quantidade > 10);
        Assert.Contains(res["modelo3d"]["barras"].Itens, b => b["f"].Texto == "dente");
        // relatório da viga armada: as cinco abas, verificações com a solicitação e a RA no formato do CAD
        var abas = res["relatorio"]["abas"].Itens.Select(a => a["id"].Texto).ToList();
        Assert.Equal(new[] { "relatorio", "memorial", "verif", "valid", "campos", "consid" }, abas);
        string verif = res["relatorio"]["abas"][2]["html"].Texto;
        Assert.Contains("<th>Solicitação</th>", verif);
        Assert.Contains("data-sit=", verif);
        string rel = res["relatorio"]["abas"][0]["html"].Texto;
        Assert.Contains("RESUMO DO AÇO", rel);
        Assert.Contains("PESO TOTAL", rel);
        Assert.Contains("Equilíbrio vertical", res["relatorio"]["abas"][3]["html"].Texto);
        Assert.Null(res["protensao"]);
    }

    [Fact]
    public void ValidacoesConferemOEquilibrio()
    {
        var c = CalculoJanelaViga.Rodar(ExemplosJanelaViga.Vigas()[0], new ConfiguracaoArmadura());
        var v = RelatorioJanelaViga.Validacoes(c);
        Assert.All(v.Where(q => q.Nome.StartsWith("Equilíbrio")), q => Assert.True(q.Ok == true, q.Detalhe));
    }

    [Fact]
    public void CalculaVigaProtendidaComGruposDiferentesEORelatorioDaProtensao()
    {
        var (s, _) = Servico();
        var res = Calcular(s, Viga(s, "ex2"));
        var abas = res["relatorio"]["abas"].Itens.Select(a => a["id"].Texto).ToList();
        Assert.Equal(new[] { "verif", "memorial", "secao", "perdas", "tensoes", "flexao", "cisalhamento", "fissuras", "flechas", "reacoes", "compl", "detal", "porsecao", "campos", "hipoteses" }, abas);
        string cab = res["relatorio"]["cabecalho"].Texto;
        foreach (var t in new[] { "Não atendidas", "P0 · P∞ no meio", "Perdas totais", "MRd no meio", "MRd/MSd mín.", "VSd/VRd2 máx." }) Assert.Contains(t, cab);
        // séries para os gráficos (tensões e força), em kN e MPa
        var p = res["protensao"];
        Assert.True(p["x"].Quantidade > 50);
        Assert.Equal(p["x"].Quantidade, p["p0"].Quantidade);
        Assert.NotNull(p["tensoes"]["ato"]["topo"]);
        // grupos com isolamentos diferentes: a seção junto ao apoio tem cordoalhas isoladas, a do vão não
        var ponta = res["secoes"].Itens.First(q => q["letra"].Texto == "P");
        Assert.Contains(ponta["legenda"].Itens, l => l.Texto.Contains("isoladas nesta seção"));
        var vao = res["secoes"].Itens.First(q => q["letra"].Texto == "A");
        Assert.Contains(vao["legenda"].Itens, l => l.Texto.Contains("aderentes"));
        Assert.Contains("cdS", vao["svg"].Texto);
        // abas com o conteúdo do resultado da protensão
        string Aba(string id) => res["relatorio"]["abas"].Itens.First(a => a["id"].Texto == id)["html"].Texto;
        Assert.Contains("σp∞", Aba("perdas"));
        Assert.Contains("Vc0", Aba("cisalhamento"));
        Assert.Contains("σpd", Aba("flexao"));
        Assert.Contains("x na seção (cm)", Aba("secao"));
        Assert.Contains("RELAÇÃO DO AÇO", Aba("detal"));
        Assert.Contains("CP-190", Aba("detal"));
        Assert.Contains("Escolhas a confirmar com o engenheiro", Aba("hipoteses"));
        // 3D: cordoalhas azuis com o isolamento de cada uma
        var cords = res["modelo3d"]["cordoalhas"].Itens.ToList();
        Assert.Equal(18, cords.Count);
        Assert.Contains(cords, c => c["isoE"].Numero == 400);
        Assert.Contains("Fretagem", string.Join(" ", res["fretagem"]["textos"].Itens.Select(t => t.Texto)));
        Assert.Contains("cordoalhas", res["protInfo"].Texto);
    }

    [Fact]
    public void SecaoPoligonalEntraNaAnaliseENaProtensaoENaoAplica()
    {
        var (s, _) = Servico();
        var v4 = Viga(s, "ex4");
        var res = Calcular(s, v4);
        var pol = res["poligono"];
        // I com mísulas: área pela fórmula do polígono (12 vértices)
        var pts = ExemplosJanelaViga.Vigas()[3].Poligono;
        double area = Math.Abs(pts.Select((p, i) => p.X * pts[(i + 1) % pts.Count].Y - pts[(i + 1) % pts.Count].X * p.Y).Sum()) / 2;
        Assert.Equal(area, pol["A"].Numero, 6);
        Assert.Equal(80, pol["h"].Numero, 6);
        Assert.Equal(16, pol["bwMin"].Numero, 6);
        // o núcleo normaliza b e h pela seção (a alma e a altura) e avisa que o detalhamento usa a alma
        Assert.Equal("16", res["viga"]["valores"]["B"].Texto);
        Assert.Equal("80", res["viga"]["valores"]["H"].Texto);
        Assert.Contains(res["avisos"].Itens, a => a.Texto.StartsWith("Seção I com mísulas") && a.Texto.Contains("pelo polígono"));
        Assert.Contains("poligonal", res["resumo"]["titulo"].Texto);
        // a análise usa a área do polígono no peso próprio (25 kN/m³)
        var c = CalculoJanelaViga.Rodar(ContratoJanelaViga.DeJson(v4), new ConfiguracaoArmadura());
        Assert.Equal(area / 1e4 * 25, c.Analise.PPViga, 3);
        Assert.Equal(area, c.Calculo.Protensao.Secao.A, 1);
        var r = Pedir(s, "aplicar", m => m.Definir("viga", v4));
        Assert.False(r["ok"].Booleano);
    }

    [Fact]
    public void ErrosVoltamNaRespostaSemExcecao()
    {
        var (s, _) = Servico();
        var r = Json.Ler(s.Receber("{isto não é json"));
        Assert.False(r["ok"].Booleano);
        Assert.Contains("JSON inválido", r["erro"].Texto);
        Assert.False(Pedir(s, "desconhecido")["ok"].Booleano);
        var v = Viga(s, "ex1");
        v["entrada"].Definir("apoioE", 500).Definir("apoioD", 400);
        var c = Pedir(s, "calcular", m => m.Definir("viga", v));
        Assert.False(c["ok"].Booleano);
        Assert.Contains("vão de cálculo", c["erro"].Texto);
        var v2 = Viga(s, "ex1"); v2.Definir("solver", "opensees");
        Assert.Contains("ainda não está disponível", Pedir(s, "calcular", m => m.Definir("viga", v2))["erro"].Texto);
    }

    [Fact]
    public void ExportarESalvarEAbrirProjeto()
    {
        var (s, host) = Servico();
        var v = Viga(s, "ex3");
        var r = Pedir(s, "exportar", m => m.Definir("viga", v).Definir("formato", "html"));
        Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
        Assert.StartsWith("<!doctype html>", host.Salvo);
        Assert.Contains("RELAÇÃO DO AÇO", host.Salvo);
        Assert.DoesNotContain("<script", host.Salvo);
        var pdf = Pedir(s, "exportar", m => m.Definir("viga", v).Definir("formato", "pdf"));
        Assert.Contains("<section", pdf["corpo"].Texto);
        var lista = ValorJson.NovaLista().Adicionar(v).Adicionar(Viga(s, "ex4"));
        Assert.True(Pedir(s, "salvarProjeto", m => m.Definir("vigas", lista))["ok"].Booleano);
        host.ParaAbrir = host.Salvo;
        var ab = Pedir(s, "abrirProjeto");
        Assert.Equal(new[] { "V3", "V4" }, ab["vigas"].Itens.Select(q => q["nome"].Texto));
        Assert.Equal("projeto", ab["vigas"][0]["origem"].Texto);
    }

    [Fact]
    public void ResultadoIgualEmPortuguesEIngles()
    {
        var v = ContratoJanelaViga.ParaJson(ExemplosJanelaViga.Vigas()[1]);
        string Rodar(string cultura)
        {
            var antes = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(cultura);
                var (s, _) = Servico();
                return Json.Gravar(Calcular(s, v)["relatorio"], false);
            }
            finally { CultureInfo.CurrentCulture = antes; }
        }
        string pt = Rodar("pt-BR"), en = Rodar("en-US");
        Assert.Equal(pt, en);
        Assert.Contains(",", pt);   // os textos da janela são em português (vírgula decimal) em qualquer cultura
    }

    [Fact]
    public void PaginaTemOsRecursosESemReferenciaExterna()
    {
        string p = PaginaJanelaViga.Pagina();
        Assert.DoesNotContain("/*__", p);
        Assert.Contains("window.PCEB3D", p);
        Assert.Contains("chrome.webview", p);
        Assert.Contains("id=\"cssRel\"", p);
        Assert.DoesNotContain("<script src", p);
        Assert.DoesNotContain("<link", p);
        Assert.DoesNotContain("@import", p);
        // a única URL é o namespace do SVG
        Assert.DoesNotContain(Regex.Matches(p, @"https?://[^""'\s)]+").Cast<Match>().Select(m => m.Value), u => u != "http://www.w3.org/2000/svg");
        foreach (var id in new[] { "colVigas", "colDados", "folhaWrap", "colSecoes", "colBotoes", "painelInf", "btHtml", "btPdf", "btAplicar", "btSalvar", "btAbrir", "c3gl" })
            Assert.Contains($"id=\"{id}\"", p);
        Assert.NotEmpty(PaginaJanelaViga.EstiloRelatorio());
    }

    [Fact]
    public void PaginaDeDemonstracaoTemAsRespostasDoNucleo()
    {
        string d = PaginaJanelaViga.Demonstracao();
        Assert.Contains("window.PCEB_DEMO = {", d);
        Assert.DoesNotContain("</script>\"", d);
        Assert.Contains("\"resultados\"", d);
        // grava a demonstração para as capturas no navegador (Edge sem cabeça), quando pedido
        string destino = Environment.GetEnvironmentVariable("PCEB_JANELA_DEMO");
        if (!string.IsNullOrEmpty(destino)) File.WriteAllText(destino, d, new System.Text.UTF8Encoding(false));
    }

    [Fact]
    public void ProtensaoGuardaTensaoPorCamadaVc0M0EPosicoes()
    {
        var c = CalculoJanelaViga.Rodar(ExemplosJanelaViga.Vigas()[1], new ConfiguracaoArmadura());
        var rp = c.Calculo.Protensao;
        Assert.Equal(7, rp.Grupos.Count);
        Assert.All(rp.Grupos, g => { Assert.Equal(g.Quantidade, g.PosicoesX.Count); Assert.Equal(g.Quantidade, g.Numeros.Count); });
        Assert.Contains(-2.5, rp.Grupos[0].PosicoesX); Assert.Contains(2.5, rp.Grupos[0].PosicoesX);   // o 1º grupo da fiada fica no meio da grade
        Assert.DoesNotContain(-2.5, rp.Grupos[1].PosicoesX);
        var m = rp.Modelos[0];
        Assert.Equal(rp.Grupos.Count, m.SigmaPdCamadas.Length);
        Assert.All(m.SigmaPdCamadas, s => Assert.Equal(m.X.Length, s.Length));
        // no meio do vão as cordoalhas de baixo estão tracionadas no ELU, perto de fpyd
        Assert.InRange(m.SigmaPdCamadas[0][m.IMeio], 0.8 * rp.Fpyd, 1.2 * rp.Fptk);
        Assert.Equal(m.X.Length, m.Vc0.Length);
        Assert.True(m.Vc0[m.IMeio] > 0);
        Assert.True(m.M0.Max() > 0);
        var s0 = m.NaSecao(m.IMeio);
        Assert.Equal(rp.Grupos.Count, s0.SigmaPdPorGrupo.Length);
        Assert.Equal(m.Vc0[m.IMeio], s0.Vc0);
    }

    [Fact]
    public void FissuracaoPorCamadaNaSecaoCritica()
    {
        // protensão parcial (nível 1): a verificação é a abertura de fissuras, com σs, Acr e ρr por camada de controle
        var v = ExemplosJanelaViga.Vigas()[1];
        v.Protensao.Nivel = 1;
        v.Valores["Cordoalhas"] = "1|2|12.7|0|0|8";
        v.Entrada.LajeSC = new CargaLaje { Valor = 8, VaoInfluencia = 5 };
        var c = CalculoJanelaViga.Rodar(v, new ConfiguracaoArmadura());
        var m = c.Calculo.Protensao.Modelos.First(q => q.FissuraCritica.Count > 0);
        Assert.All(m.FissuraCritica, f => { Assert.True(f.SigmaS > 0); Assert.True(f.Acr > 0); Assert.True(f.Rho > 0); Assert.True(f.Wk >= 0); });
        Assert.Contains(m.FissuraCritica, f => f.Nome.StartsWith("cordoalhas do grupo"));
        Assert.Equal(m.Wk.Where(w => !double.IsNaN(w)).Max(), m.FissuraCritica.Max(f => f.Wk), 6);
    }

    [Fact]
    public void DesenhoSvgNumeraBarrasEMontaARelacaoDoAco()
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        var r = t.Gerar(v, new ConfiguracaoArmadura());
        var d = DesenhoSvg.De(r, new ConfiguracaoArmadura());
        Assert.Equal(r.Barras.Count, d.Numeros.Count);
        Assert.Equal(1, d.Numeros.Min());
        Assert.True(d.Ra.Linhas.Count >= d.Numeros.Distinct().Count() - 1);
        Assert.Contains("ø", d.Corpo);
        Assert.DoesNotContain("%%c", d.Corpo);
        var (x0, y0, x1, y1) = d.Caixa;
        Assert.True(x1 - x0 > v.Numero("L") && y1 > y0);
        // estribos: a quantidade vem das faixas (como o CAD soma as faixas na barra)
        var est = d.Ra.Linhas.First(l => Math.Abs(l.Bitola - v.Numero("EstBitola")) < 1e-9);
        Assert.True(est.Quantidade > 10);
    }
}
