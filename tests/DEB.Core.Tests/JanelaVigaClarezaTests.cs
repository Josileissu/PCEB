using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Clareza da janela de análise de viga (D71, 03/12/2026): cores das tabelas iguais às verificações, linhas de conta do passo a passo que
/// fecham com o número impresso e o mapa de cores da tensão normal com os mesmos valores da aba Tensões ELS.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class JanelaVigaClarezaTests
{
    /// <summary>
    /// Viga protendida de exemplo, ligação semirrígida e 2º estágio (capa de 5 cm), com itens que não atendem e itens de atenção — a das
    /// imagens para o engenheiro.
    /// </summary>
    public static DadosVigaJanela VigaExemplo()
    {
        var d = new DadosVigaJanela { Id = "clareza", Origem = "exemplo" };
        var v = d.Valores;
        v["Nome"] = "VP1"; v["B"] = "40"; v["H"] = "90"; v["L"] = "1400"; v["Fck"] = "45"; v["FcjSaque"] = "25";
        v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        v["CobFundo"] = "3"; v["CobTopo"] = "3"; v["CobLateral"] = "3"; v["CobPontas"] = "3";
        v["Protendida"] = "Sim"; v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "5";
        v["Cordoalhas"] = "1|4|12.7|0|0|14;1|2|12.7|200|200|14;2|4|12.7|0|0|14;2|2|12.7|300|300|14;3|2|12.7|0|0|14;3|2|12.7|400|400|14;17|2|12.7|0|0|10";
        v["Longitudinais"] = "Superior|2|12.5|1|0|0||;Pele|3|10|1|0|0||";
        double K(double kgf) => kgf * 9.80665 / 1000;
        d.Entrada.LajePP = new CargaLaje { Valor = K(280), VaoInfluencia = 5 };
        d.Entrada.LajeCP = new CargaLaje { Valor = K(150), VaoInfluencia = 5 };
        d.Entrada.LajeSC = new CargaLaje { Valor = K(300), VaoInfluencia = 5 };
        d.Entrada.FckCapa = 30;
        d.Entrada.Rotulado = true; d.Entrada.Semirrigido = true; d.Entrada.AlfaRE = 0.3; d.Entrada.AlfaRD = 0.3;
        return d;
    }

    private static CalculoJanelaViga Rodar(DadosVigaJanela d) => CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura());

    /// <summary>
    /// Imagens para o engenheiro: só roda com ARM_JANELA_ABAS = pasta de saída. Grava, para a viga de exemplo, o HTML de cada aba da
    /// protensão (folha de estilo do relatório, passo a passo aberto) e um resumo das verificações; o PNG é feito pelo Edge sem cabeça.
    /// </summary>
    [Fact]
    public void GerarAbasParaConferir()
    {
        string saida = Environment.GetEnvironmentVariable("ARM_JANELA_ABAS");
        if (string.IsNullOrEmpty(saida)) return;
        Directory.CreateDirectory(saida);
        var c = Rodar(VigaExemplo());
        var abas = RelatorioJanelaViga.Abas(c, "kN", new ConfiguracaoArmadura(), null);
        string css = RelatorioJanelaViga.Estilo();
        foreach (var a in abas["abas"].Itens)
        {
            string html = $"<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><style>{css} body.rel{{padding:14px 18px;max-width:1560px}}</style></head>" +
                          $"<body class=\"rel\"><h2>{a["titulo"].Texto}</h2>{abas["cabecalho"].Texto}{RelatorioJanelaViga.ParaExportar(a["html"].Texto)}</body></html>";
            File.WriteAllText(Path.Combine(saida, "aba_" + a["id"].Texto + ".html"), html, new UTF8Encoding(false));
        }
        // o mapa de cores noutra situação (semirrígido, quase permanente, perto do apoio direito): o mesmo HTML da janela, com o seletor
        // trocado por um roteiro igual ao da página
        string ps = abas["abas"].Itens.First(a => a["id"].Texto == "porsecao")["html"].Texto;
        string roteiro = "<script>(function(){const box=document.querySelector('.mapa');const S=(k,v)=>{const s=box.querySelector(`select[data-mapa=\"${k}\"]`);s.value=v;};" +
            "S('m','1');S('c','6');const sx=box.querySelector('select[data-mapa=\"x\"]');sx.value=sx.options[sx.options.length-2].value;" +
            "const m='1',c='6',xi=sx.value;box.querySelectorAll('.mapavar').forEach(d=>{const on=d.dataset.var===`${m}|${c}`;d.hidden=!on;if(!on)return;" +
            "d.querySelectorAll('.mapasec').forEach(q=>{q.hidden=q.dataset.x!==xi;});d.querySelectorAll('[data-xm]').forEach(q=>{if(q.getAttribute('data-xm')===xi)q.removeAttribute('hidden');else q.setAttribute('hidden','');});});})();</script>";
        string so = ps.Substring(ps.IndexOf("<div class=\"mapa\">", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(saida, "mapa_semirrigido_qp.html"),
            $"<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><style>{css} body.rel{{padding:14px 18px;max-width:1560px}}</style></head><body class=\"rel\">{so}{roteiro}</body></html>",
            new UTF8Encoding(false));
        var sb = new StringBuilder();
        foreach (var v in c.Calculo.Verificacoes) sb.AppendLine($"{v.Codigo}\t{v.Selo}\t{(double.IsNaN(v.Uso) ? "" : (v.Uso * 100).ToString("0", CultureInfo.InvariantCulture) + " %")}\t{v.Descricao}\t{v.Valor}\t{v.Limite}");
        File.WriteAllText(Path.Combine(saida, "verificacoes.txt"), sb.ToString(), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(saida, "relatorio.html"), RelatorioJanelaViga.Documento(c, "kN", new ConfiguracaoArmadura(), "teste"), new UTF8Encoding(false));
    }

    /// <summary>As vigas protendidas que os testes percorrem: a de exemplo e as protendidas da demonstração.</summary>
    public static IEnumerable<object[]> Protendidas() =>
        new[] { "clareza" }.Concat(ExemplosJanelaViga.Vigas().Where(v => v.Valores.SimNao("Protendida")).Select(v => v.Id)).Select(id => new object[] { id });

    private static CalculoJanelaViga Viga(string id) =>
        Rodar(id == "clareza" ? VigaExemplo() : ExemplosJanelaViga.Vigas().First(v => v.Id == id));

    private static readonly string[] CodigosTensao = { "KP3", "KP4", "KP5", "KP6", "KP9", "KP10", "KP11", "KP12", "KP14", "KP15", "KP16", "KP17", "KP18" };

    /// <summary>O item da verificação de um limite: mesmo código, mesma fibra e (no serviço) a mesma combinação na descrição.</summary>
    private static bool Corresponde(ItemVerificacao it, LimiteTensao l)
    {
        if (it.Codigo != l.Codigo) return false;
        string fib = l.Fibra == FibraTensao.Topo ? "topo da viga" : l.Fibra == FibraTensao.Base ? "base da viga" : "topo da capa";
        if (!it.Descricao.Contains(fib)) return false;
        if (new[] { "KP14", "KP15", "KP16", "KP17", "KP18" }.Contains(l.Codigo))
        {
            var cb = l.Combinacoes[0];
            string nome = cb == CombinacaoProtensao.Rara ? "(rara)" : cb == CombinacaoProtensao.Frequente ? "(frequente)" : "(quase permanente)";
            if (!it.Descricao.Contains(nome)) return false;
        }
        return true;
    }

    [Theory]
    [MemberData(nameof(Protendidas))]
    public void CorDasTensoesIgualAVerificacao(string id)
    {
        var c = Viga(id); var rp = c.Calculo.Protensao;
        Assert.NotNull(rp);
        foreach (var m in rp.Modelos)
        {
            var itens = m.Itens.Where(q => CodigosTensao.Contains(q.Codigo)).ToList();
            Assert.Equal(itens.Count, m.LimitesTensao.Count);   // um limite para cada verificação de tensão
            foreach (var l in m.LimitesTensao)
            {
                var it = itens.Single(q => Corresponde(q, l));
                var (cb, i, v) = PassoAPassoProtensao.Governante(m, l);
                // o valor que a tabela pinta é o da verificação; a cor vermelha ⇔ não atende
                Assert.Equal(it.Valor, v, 9);
                Assert.Equal(it.Ok == false, l.Classe(v) == ClasseLimite.NaoAtende);
                // as células da tabela: alguma célula das combinações do limite fica vermelha ⇔ a verificação não atende
                bool algumaVermelha = l.Combinacoes.Where(m.Tensoes.ContainsKey).Any(q =>
                {
                    var t = m.Tensoes[q]; var a = l.Fibra == FibraTensao.Topo ? t.Topo : l.Fibra == FibraTensao.Base ? t.Base : t.TopoCapa;
                    var vals = a.Where(x => !double.IsNaN(x)).ToList();
                    return vals.Count > 0 && l.Classe(l.Tracao ? vals.Max() : vals.Min()) == ClasseLimite.NaoAtende;
                });
                Assert.Equal(it.Ok == false, algumaVermelha);
                // atenção (laranja) = atende com uso ≥ 90 %
                if (it.Ok == true) Assert.Equal(it.Uso >= CriterioLimite.LimiarAtencao - 1e-12, l.Classe(v) == ClasseLimite.Atencao);
            }
        }
        // no HTML da aba: há célula vermelha ⇔ alguma verificação de tensão não atende
        string html = Aba(c, "tensoes");
        bool falha = rp.Verificacoes.Any(v => CodigosTensao.Contains(v.Codigo) && v.Situacao == SituacaoVerificacao.NaoAtende);
        Assert.Equal(falha, html.Contains("\"n c-nao\""));
    }

    private static string Aba(CalculoJanelaViga c, string id) =>
        RelatorioJanelaViga.Abas(c, "kN", new ConfiguracaoArmadura(), null)["abas"].Itens.First(a => a["id"].Texto == id)["html"].Texto;

    [Fact]
    public void ExemploTemVermelhoELaranjaNasAbas()
    {
        var c = Rodar(VigaExemplo());
        Assert.Contains("\"n c-nao\"", Aba(c, "tensoes"));
        Assert.Contains("\"n c-conf\"", Aba(c, "tensoes"));
        Assert.Contains("\"n c-conf\"", Aba(c, "perdas"));
        Assert.Contains("\"n c-nao\"", Aba(c, "flexao"));
        // a coluna "Uso" das verificações usa a mesma classe
        var verif = Aba(c, "verif");
        Assert.Contains(">Uso</th>", verif);
        Assert.Contains("\"n c-conf\"", verif);
        Assert.Contains("Códigos:", verif);
        Assert.Contains("MEMORIAL", string.Join(",", RelatorioJanelaViga.Abas(c, "kN", new ConfiguracaoArmadura(), null)["abas"].Itens.Select(a => a["titulo"].Texto)));
    }

    [Theory]
    [MemberData(nameof(Protendidas))]
    public void LinhasDeContaFecham(string id)
    {
        var c = Viga(id); var rp = c.Calculo.Protensao; int n = 0;
        foreach (var m in rp.Modelos)
            foreach (var b in PassoAPassoProtensao.Todos(rp, m, c.Dados.Coef.GamaG, c.Dados.Coef.GamaQ))
                foreach (var l in b.Linhas.Where(q => q.Avaliar != null))
                {
                    n++;
                    double exato = l.Reavaliar(false);
                    Assert.True(Math.Abs(exato - l.Resultado) <= 1e-6 * Math.Max(1, Math.Abs(l.Resultado)),
                        $"{m.Nome}, {b.Titulo}: {l.Texto} — a fórmula dá {exato}");
                    // com os termos como impressos: a diferença cabe no arredondamento (propagado pelas derivadas) e na casa do resultado
                    double imp = l.Reavaliar(true), tol = MeiaCasa(l.Formato);
                    foreach (var t in l.Termos)
                    {
                        double h = Math.Max(1e-7, Math.Abs(t.Valor) * 1e-7), v0 = t.Valor;
                        t.Valor = v0 + h; double fp = l.Reavaliar(false); t.Valor = v0 - h; double fm = l.Reavaliar(false); t.Valor = v0;
                        tol += Math.Abs((fp - fm) / (2 * h)) * MeiaCasa(t.Formato);
                    }
                    Assert.True(Math.Abs(imp - l.Resultado) <= 1.01 * tol + 1e-9, $"{m.Nome}, {b.Titulo}: {l.Texto} — com os termos impressos dá {imp} (tolerância {tol})");
                }
        Assert.True(n > 30, "poucas linhas de conta: " + n);
    }

    private static double MeiaCasa(string f)
    {
        int i = f.IndexOf('.');
        return 0.5 * Math.Pow(10, -(i < 0 ? 0 : f.Length - i - 1));
    }

    [Theory]
    [MemberData(nameof(Protendidas))]
    public void MapaDeCoresComAsTensoesDaAba(string id)
    {
        var c = Viga(id); var rp = c.Calculo.Protensao;
        foreach (var m in rp.Modelos)
        {
            double hTot = m.SecaoFinal?.H ?? rp.Secao.H;
            var g = GrandezaMapa.TensaoNormal(rp.Secao.H, hTot);
            foreach (var cb in MapaTensoesJanela.Situacoes.Where(m.Tensoes.ContainsKey))
            {
                var t = m.Tensoes[cb];
                for (int i = 0; i < m.X.Length; i += 7)
                {
                    var d = g.Valores(m, cb, i);
                    Assert.Equal(t.Base[i], d.Valor(0), 9);
                    Assert.Equal(t.Topo[i], d.Trechos[0].V1, 9);
                    if (t.TopoCapa != null && !double.IsNaN(t.TopoCapa[i]) && hTot > rp.Secao.H)
                    {
                        Assert.Equal(t.TopoCapa[i], d.Valor(hTot), 9);
                        // na interface, a capa: nL × (a parcela da seção composta no topo da peça)
                        var p = m.Contas.Parcelas[cb][i];
                        Assert.Equal(m.SecaoFinal.NL * p.McTopo, d.Trechos[1].V0, 9);
                    }
                }
            }
        }
        // o SVG da seção padrão traz os valores das fibras extremas como na aba de tensões
        var m0 = rp.Modelos.OrderBy(q => q.MRdSobreMSdMin).First();
        string html = Aba(c, "porsecao");
        var tf = m0.Tensoes[rp.Modelos.Any(q => q.Tensoes.ContainsKey(CombinacaoProtensao.Frequente)) ? CombinacaoProtensao.Frequente : CombinacaoProtensao.Ato];
        Assert.Contains($"base: {LinhaConta.Num(tf.Base[m0.IMeio], "0.##")}", html);
        Assert.Contains($"topo da peça: {LinhaConta.Num(tf.Topo[m0.IMeio], "0.##")}", html);
        Assert.Contains("data-mapa=\"c\"", html);
    }

    [Fact]
    public void PassoAPassoNaMemoriaSemJargao()
    {
        var c = Rodar(VigaExemplo());
        var linhas = c.Calculo.Memoria.SelectMany(p => p.Linhas.Prepend(p.Titulo)).ToList();
        Assert.Contains(linhas, l => l.Contains("Δσcc = αp·σc,p0g·φ/den ="));
        Assert.Contains(linhas, l => l.Contains("MRd = ΣF·d − Cc·zc/100 ="));
        Assert.Contains(linhas, l => l.Contains("Vc = mín(Vc0·(1 + M0/MSd,máx); 2·Vc0) ="));
        Assert.DoesNotContain(linhas, l => l.Contains("motor"));
        Assert.DoesNotContain(linhas, l => Regex.IsMatch(l, @"\bD\d\d\b"));
    }
}
