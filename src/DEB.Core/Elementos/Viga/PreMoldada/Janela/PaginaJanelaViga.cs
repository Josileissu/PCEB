using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Motor;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// A página da janela de análise de viga (D56): HTML, CSS e JavaScript como recursos incorporados do núcleo, um conjunto só para o CAD
/// e o Revit (WebView2). <see cref="Pagina"/> monta a página do hospedeiro; <see cref="Demonstracao"/> monta a mesma página com as
/// respostas do núcleo gravadas (modo sem hospedeiro, para testes e demonstração).
/// </summary>
public static class PaginaJanelaViga
{
    private static string Recurso(string nome)
    {
        using Stream s = typeof(PaginaJanelaViga).GetTypeInfo().Assembly.GetManifestResourceStream(nome)
                         ?? throw new InvalidOperationException("Recurso da janela não encontrado: " + nome);
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    public static string Html() => Recurso("DEB.Core.JanelaViga.html");
    public static string ScriptInterface() => Recurso("DEB.Core.JanelaViga.js");
    public static string Script3D() => Recurso("DEB.Core.JanelaViga3D.js");

    /// <summary>Folha de estilo do relatório (o bloco &lt;style id="cssRel"&gt; da página), para o HTML exportado.</summary>
    public static string EstiloRelatorio()
    {
        string h = Html();
        int i = h.IndexOf("<style id=\"cssRel\">", StringComparison.Ordinal);
        if (i < 0) return "";
        i += "<style id=\"cssRel\">".Length;
        int j = h.IndexOf("</style>", i, StringComparison.Ordinal);
        // variáveis da folha clara para o documento exportado
        return ":root{--f-bg:#fff}" + h.Substring(i, j - i);
    }

    /// <summary>Página do hospedeiro (CAD ou Revit): sem dados de demonstração.</summary>
    public static string Pagina() => Montar("");

    private static string Montar(string demo)
    {
        string h = Html(), ui = ScriptInterface(), d3 = Script3D();
        foreach (var (k, v) in new[] { ("/*__DEMO__*/", demo), ("/*__3D__*/", d3), ("/*__UI__*/", ui) })
        {
            if (h.IndexOf(k, StringComparison.Ordinal) < 0) throw new InvalidOperationException("Página sem o marcador " + k);
            if (v.IndexOf("</script", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Trecho com </script>: " + k);
            h = h.Replace(k, v);
        }
        return h;
    }

    /// <summary>
    /// Página de demonstração (sem hospedeiro): as vigas de exemplo calculadas pelo núcleo, nas duas unidades, gravadas em
    /// window.PCEB_DEMO. A página mostra tudo como no CAD; uma viga editada não recalcula (precisa do núcleo).
    /// </summary>
    public static string Demonstracao(IEnumerable<DadosVigaJanela> vigas = null, ConfiguracaoArmadura cfg = null)
    {
        var host = new HospedeiroDemonstracao((vigas ?? ExemplosJanelaViga.Vigas()).ToList(), cfg);
        var srv = new ServicoJanelaViga(host);
        var demo = ValorJson.NovoObjeto();
        var ini = ValorJson.NovoObjeto();
        var res = ValorJson.NovoObjeto();
        var sit = ValorJson.NovoObjeto();
        var dentes = ValorJson.NovoObjeto();
        foreach (string un in new[] { "tf", "kN" })
        {
            var r = Json.Ler(srv.Receber($"{{\"id\":1,\"pedido\":\"inicio\",\"unidades\":\"{un}\"}}"));
            ini.Definir(un, r);
            var tab = ValorJson.NovoObjeto();
            foreach (var it in r["vigas"].Itens)
            {
                var pedido = ValorJson.NovoObjeto().Definir("id", 2).Definir("pedido", "calcular").Definir("unidades", un).Definir("viga", it["viga"]);
                var rc = Json.Ler(srv.Receber(Json.Gravar(pedido, false)));
                if (rc["ok"]?.Booleano == true)
                {
                    tab.Definir(it["id"].Texto, rc["resultado"]);
                    string s = rc["resultado"]["resumo"]["situacao"].Texto;
                    sit.Definir(it["id"].Texto, s == "OK" ? "ok" : s == "NÃO ATENDE" ? "nao" : "conf");
                }
                else sit.Definir(it["id"].Texto, "erro");
                // janela de dentes e consolos (D67): a resposta de cada viga, para a demonstração abrir a janela sem o núcleo
                if (un == "tf")
                    dentes.Definir(it["id"].Texto, Json.Ler(srv.Receber(Json.Gravar(
                        ValorJson.NovoObjeto().Definir("id", 3).Definir("pedido", "dentes").Definir("viga", it["viga"]), false))));
            }
            res.Definir(un, tab);
        }
        demo.Definir("inicio", ini);
        demo.Definir("resultados", res);
        demo.Definir("situacoes", sit);
        demo.Definir("dentes", dentes);
        demo.Definir("padrao", ContratoJanelaViga.ParaJson(ServicoJanelaViga.Padrao()));
        // "</" vira "<\/" (o JSON fica dentro de um <script>)
        return Montar("window.PCEB_DEMO = " + Json.Gravar(demo, false).Replace("</", "<\\/") + ";");
    }
}

/// <summary>Hospedeiro da demonstração e dos testes: uma lista fixa de vigas, sem desenho para aplicar e sem diálogos.</summary>
public sealed class HospedeiroDemonstracao : IHospedeiroJanelaViga
{
    private readonly List<DadosVigaJanela> _vigas;
    public HospedeiroDemonstracao(List<DadosVigaJanela> vigas, ConfiguracaoArmadura cfg = null) { _vigas = vigas; Configuracao = cfg ?? new ConfiguracaoArmadura(); }
    public string Nome => "demonstração";
    public ConfiguracaoArmadura Configuracao { get; }
    public List<DadosVigaJanela> Listar(List<string> avisos) => _vigas.Select(v => v.Copia()).ToList();
    public bool PodeAplicar => false;
    public string RotuloAplicar => "COLOCAR NO CAD";
    public string MotivoSemAplicar => "Demonstração sem desenho aberto: abra a janela pelo comando ARMVIGAJANELA do CAD.";
    public string Aplicar(DadosVigaJanela dados, CalculoJanelaViga calculo) => throw new InvalidOperationException(MotivoSemAplicar);
    /// <summary>Último arquivo "salvo" (os testes conferem o conteúdo).</summary>
    public string Salvo { get; private set; }
    public string ParaAbrir { get; set; }
    public string SalvarArquivo(string nomeSugerido, string extensao, string conteudo) { Salvo = conteudo; return Path.Combine(Path.GetTempPath(), nomeSugerido); }
    public string AbrirArquivo(string extensao) => ParaAbrir;
}

/// <summary>Vigas de exemplo da janela (as mesmas do protótipo aprovado): armada com dentes, protendidas (grupos diferentes, capa) e poligonal.</summary>
public static class ExemplosJanelaViga
{
    private static DadosVigaJanela Base(string id, string nome)
    {
        var d = new DadosVigaJanela { Id = id, Origem = "exemplo" };
        d.Valores["Nome"] = nome;
        return d;
    }

    /// <summary>Cargas de laje dadas em kgf/m² (como no protótipo e nas tabelas do CAD), guardadas em kN/m² (1 kgf = 9,80665 N).</summary>
    private static void Laje(DadosVigaJanela d, double ppKgf, double cpKgf, double scKgf, double vao)
    {
        double K(double kgf) => kgf * 9.80665 / 1000;
        d.Entrada.LajePP = new CargaLaje { Valor = K(ppKgf), VaoInfluencia = vao };
        d.Entrada.LajeCP = new CargaLaje { Valor = K(cpKgf), VaoInfluencia = vao };
        d.Entrada.LajeSC = new CargaLaje { Valor = K(scKgf), VaoInfluencia = vao };
    }

    public static List<DadosVigaJanela> Vigas()
    {
        string dente = TemplateVigaPreMoldada.CatalogoDentes.FirstOrDefault()?.Nome ?? TemplateVigaPreMoldada.Reta;
        // V1: concreto armado com dentes Gerber, laje de 5 m
        var v1 = Base("ex1", "V1");
        v1.Valores["B"] = "30"; v1.Valores["H"] = "80"; v1.Valores["L"] = "800"; v1.Valores["Fck"] = "35";
        v1.Valores["ExtE"] = dente; v1.Valores["ExtD"] = dente;
        Laje(v1, 280, 150, 300, 5);
        v1.Entrada.Semirrigido = false;
        // V2: protendida retangular com capa, grupos com isolamentos diferentes e cordoalhas superiores
        var v2 = Base("ex2", "V2");
        v2.Valores["B"] = "40"; v2.Valores["H"] = "90"; v2.Valores["L"] = "1400"; v2.Valores["Fck"] = "45"; v2.Valores["FcjSaque"] = "30";
        v2.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; v2.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        v2.Valores["CobFundo"] = "3"; v2.Valores["CobTopo"] = "3"; v2.Valores["CobLateral"] = "3"; v2.Valores["CobPontas"] = "3";
        v2.Valores["Protendida"] = "Sim"; v2.Valores["SegEstagio"] = "Sim"; v2.Valores["SegEstagioCapa"] = "5";
        v2.Valores["Cordoalhas"] = "1|4|12.7|0|0|14;1|2|12.7|200|200|14;2|4|12.7|0|0|14;2|2|12.7|300|300|14;3|2|12.7|0|0|14;3|2|12.7|400|400|14;17|2|12.7|0|0|10";
        v2.Valores["Longitudinais"] = "Superior|2|12.5|1|0|0||;Pele|3|10|1|0|0||";
        Laje(v2, 280, 150, 300, 5);
        v2.Entrada.FckCapa = 30;
        // V3: armada em L (aba de laje de um lado, no fundo), carga pontual e torção
        var v3 = Base("ex3", "V3");
        v3.Forma = "L";
        v3.Valores["B"] = "30"; v3.Valores["H"] = "70"; v3.Valores["L"] = "650"; v3.Valores["Fck"] = "35";
        v3.Valores["Aba"] = TemplateVigaPreMoldada.AbaDir; v3.Valores["AbaLargura"] = "15"; v3.Valores["AbaAltura"] = "25";
        v3.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; v3.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        Laje(v3, 280, 100, 300, 4);
        v3.Entrada.Pontuais.Add(new CargaConcentrada { X = 325, G = 3 * 9.80665, Q = 1.5 * 9.80665 });   // 3 tf + 1,5 tf
        v3.Entrada.Torcao = true;
        // V4: seção poligonal (I com mísulas) por vértices, protendida com bitolas e forças diferentes por grupo
        var v4 = Base("ex4", "V4");
        v4.Forma = "P";
        v4.Poligono = new List<(double X, double Y)> { (-20, 0), (20, 0), (20, 15), (8, 25), (8, 63), (25, 68), (25, 80), (-25, 80), (-25, 68), (-8, 63), (-8, 25), (-20, 15) };
        v4.Valores["L"] = "1200"; v4.Valores["Fck"] = "45"; v4.Valores["FcjSaque"] = "30";
        v4.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; v4.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        v4.Valores["CobFundo"] = "3"; v4.Valores["CobTopo"] = "3"; v4.Valores["CobLateral"] = "3"; v4.Valores["CobPontas"] = "3";
        v4.Valores["Protendida"] = "Sim";
        v4.Valores["Cordoalhas"] = "1|4|12.7|0|0|14;1|2|12.7|150|150|14;2|4|12.7|0|0|14;15|2|9.5|0|0|7";
        v4.Valores["Longitudinais"] = "Superior|2|10|1|0|0||";
        Laje(v4, 280, 150, 300, 4);
        // D57: seções pelos geradores — I com mísulas protendida, calha U protendida e terça T protendida (pontas cheias)
        var v5 = Base("ex5", "V5");
        v5.Forma = "I";
        v5.Valores["L"] = "1500"; v5.Valores["Fck"] = "45"; v5.Valores["FcjSaque"] = "30"; v5.Valores["EstBitola"] = "8";
        v5.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; v5.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        v5.Valores["CobFundo"] = "3"; v5.Valores["CobTopo"] = "3"; v5.Valores["CobLateral"] = "3"; v5.Valores["CobPontas"] = "3";
        v5.Valores["Protendida"] = "Sim";
        v5.Valores["Cordoalhas"] = "2|4|12.7|0|0|14;3|4|12.7|200|200|14";
        v5.Valores["Longitudinais"] = "Superior|5|10|1|0|0||;Pele|5|8|1|0|0||";
        Laje(v5, 280, 150, 300, 5);
        var v6 = Base("ex6", "C1");
        v6.Forma = "U";
        v6.Valores["L"] = "1197"; v6.Valores["Fck"] = "40"; v6.Valores["FcjSaque"] = "28"; v6.Valores["EstBitola"] = "5"; v6.Valores["EstAco"] = "CA-60";
        v6.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; v6.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        v6.Valores["CobFundo"] = "1.5"; v6.Valores["CobTopo"] = "1.5"; v6.Valores["CobLateral"] = "1.5"; v6.Valores["CobPontas"] = "1.5";
        v6.Valores["Protendida"] = "Sim"; v6.Valores["Cordoalhas"] = "1|4|12.7|0|0|14"; v6.Valores["Longitudinais"] = "Superior|2|10|1|0|0||";
        v6.Entrada.VigaCP = 1.0; v6.Entrada.VigaSC = 1.0;
        var v7 = Base("ex7", "T1");
        v7.Forma = "terca";
        v7.Valores["L"] = "1014"; v7.Valores["Fck"] = "40"; v7.Valores["FcjSaque"] = "35"; v7.Valores["EstBitola"] = "5"; v7.Valores["EstAco"] = "CA-60";
        v7.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; v7.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        v7.Valores["Protendida"] = "Sim"; v7.Valores["Cordoalhas"] = "1|1|12.7|0|0|14"; v7.Valores["Longitudinais"] = "Superior|2|5|1|0|0||";
        v7.Valores["AguaCimento045"] = "Sim";   // pré-fabricada com fck ≥ 40 e a/c ≤ 0,45: a 2ª redução de cobrimento da NBR 9062 (9.2.1.1.2)
        // D59: 1,5 cm é alternativa projetual do engenheiro (abaixo do mínimo normativo de 2,5 cm): verificação CONFERIR, não NÃO ATENDE
        v7.Valores["CobFundo"] = "1.5"; v7.Valores["CobTopo"] = "1.5"; v7.Valores["CobLateral"] = "1.5"; v7.Valores["CobPontas"] = "1.5";
        v7.Valores["CobAlternativa"] = "Sim";
        v7.Valores["DiamAgregado"] = "9.5";   // brita 0: com 15 mm de cobrimento, dmáx ≤ 1,2 × 15 = 18 mm (NBR 6118, 7.4.7.6)
        v7.Entrada.VigaCP = 0.45; v7.Entrada.VigaSC = 0.6;
        // V8 (D70, 03/12/2026): armada com 2º estágio pelo croqui — nervura b,2ºestágio 25 cm sobre a peça de 40 (mais estreita que o estribo
        // da peça: estribo próprio da nervura, somado no cortante), h,laje 20, e,laje 5 e a mesa automática dos dois lados (sem aba nem ressalto)
        var v8 = Base("ex8", "V8");
        v8.Valores["B"] = "40"; v8.Valores["H"] = "70"; v8.Valores["L"] = "800"; v8.Valores["Fck"] = "35";
        v8.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; v8.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        v8.Valores["SegEstagio"] = "Sim"; v8.Valores["SegEstagioCapa"] = "5";
        v8.Valores[TemplateVigaPreMoldada.ParHLaje] = "20"; v8.Valores[TemplateVigaPreMoldada.ParBNervura] = "25";
        v8.Valores["Longitudinais"] = "Inferior|4|16|1|0|0||;Pele|2|10|1|0|0||";
        Laje(v8, 280, 150, 300, 5);
        v8.Entrada.FckCapa = 25;
        return new List<DadosVigaJanela> { v1, v2, v3, v4, v5, v6, v7, v8 };
    }
}
