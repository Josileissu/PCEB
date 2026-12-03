using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Geometria.Secao;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Caracterização do cálculo da viga (01/12/2026, antes da divisão do <see cref="CalculoViga"/> em passos e contas): cada caso roda o
/// cálculo e compara, linha por linha, o resultado inteiro (números públicos, diagramas, memória, verificações, avisos, proposta e a
/// protensão) com a referência gravada em <c>tests/DEB.Core.Tests/Referencias/calculo_&lt;caso&gt;.txt</c>. Uma refatoração não pode
/// mudar nenhuma linha.
///
/// Mudou de propósito (correção de norma, pedido do engenheiro)? Confira as diferenças que o teste mostra e regrave:
///   $env:ARM_ATUALIZAR_REFERENCIAS = "1"; dotnet test tests\DEB.Core.Tests --filter RegressaoCalculoViga
/// e inclua os .txt alterados no commit. O resultado de quem falhou fica em %TEMP%\deb_regressao\calculo_&lt;caso&gt;.txt.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class RegressaoCalculoVigaTests
{
    // ------------------------------------------------------------------ casos

    private static ValoresTemplate Viga(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40";
        ajustar?.Invoke(v);
        return v;
    }

    private static CargasViga Cargas(double g = 10, double q = 5) => new CargasViga { G = g, Q = q, ApoioE = 15, ApoioD = 15 };

    private static ValoresTemplate Capa(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        v["Longitudinais"] = "Inferior|3|16|1|0|0||;Superior|2|10|1|0|0||";
        v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10";
        ajustar?.Invoke(v);
        return v;
    }

    private static ValoresTemplate VigaL(string aba)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "25"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40";
        v["Aba"] = aba; v["AbaLargura"] = "20"; v["AbaAltura"] = "20";
        return v;
    }

    private static ValoresTemplate Viga25x60(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "25"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "35";
        ajustar?.Invoke(v);
        return v;
    }

    private static (ValoresTemplate V, TipoDente[] Cat) V101()
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["Nome"] = "V101"; v["B"] = "19"; v["H"] = "150"; v["L"] = "602"; v["Fck"] = "30"; v["ExtE"] = "DG 75x25"; v["ExtD"] = "DG 75x25";
        v["Aba"] = TemplateVigaPreMoldada.AbaEsq; v["AbaLargura"] = "20"; v["AbaAltura"] = "23.5"; v["AbaAlturaPonta"] = "15"; v["AbaBase"] = "106.5";
        return (v, new[] { new TipoDente { Nome = "DG 75x25", Altura = 75, Comprimento = 25 } });
    }

    private static EntradaAnaliseViga CargasV101(double alfa = 0.2) => new EntradaAnaliseViga
    {
        AlfaRE = alfa, AlfaRD = alfa, VigaCP = 9.9,
        LajePP = { Valor = 5, VaoInfluencia = 5 }, LajeCP = { Valor = 2, VaoInfluencia = 5 }, LajeSC = { Valor = 6, VaoInfluencia = 5 },
    };

    private static ResultadoCalculoViga ComAnalise(ValoresTemplate v, EntradaAnaliseViga ent, IReadOnlyList<TipoDente> cat = null) =>
        CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, AnaliseViga.Rodar(v, ent, null, cat));

    private static ValoresTemplate Poligonal(string forma)
    {
        var v = Capa();
        v["SecaoForma"] = forma; v["SecaoParametros"] = ""; v["L"] = "1000";
        return v;
    }

    private const string DuasFiadas = "1|4|12.7|0|0|14;2|2|12.7|100|100|14";

    private static ValoresTemplate Protendida(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "30"; v["H"] = "70"; v["L"] = "1000"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40"; v["FcjSaque"] = "25";
        v["Protendida"] = "Sim"; v["Cordoalhas"] = DuasFiadas; v["LiberacaoGradual"] = "Sim"; v["ClasseAgressividade"] = "II";
        ajustar?.Invoke(v);
        return v;
    }

    private static EntradaAnaliseViga ProtendidaSemirrigida() =>
        new EntradaAnaliseViga { Rotulado = true, Semirrigido = true, AlfaRE = 0.1, AlfaRD = 0.1, ApoioE = 10, ApoioD = 10, VigaCP = 10, VigaSC = 8 };

    private static ResultadoCalculoViga Janela(string forma, Action<DadosVigaJanela> ajustar = null)
    {
        var d = new DadosVigaJanela { Forma = forma };
        d.Valores["L"] = forma == "terca" ? "1000" : "1200"; d.Valores["ExtE"] = "Reta"; d.Valores["ExtD"] = "Reta";
        d.Entrada.VigaCP = 2; d.Entrada.VigaSC = 2;
        ajustar?.Invoke(d);
        return CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura()).Calculo;
    }

    /// <summary>I com mísulas protendida, 15 m, laje de 5 m (o caso "analise_secao_I_protendida" da regressão visual).</summary>
    private static ResultadoCalculoViga ProtendidaI()
    {
        var d = new DadosVigaJanela { Id = "r1", Origem = "teste", Forma = "I" };
        var v = d.Valores;
        v["Nome"] = "V20"; v["L"] = "1500"; v["Fck"] = "45"; v["FcjSaque"] = "30"; v["EstBitola"] = "8";
        v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        v["CobFundo"] = "3"; v["CobTopo"] = "3"; v["CobLateral"] = "3"; v["CobPontas"] = "3";
        v["Protendida"] = "Sim"; v["Cordoalhas"] = "2|4|12.7|0|0|14;3|4|12.7|200|200|14";
        v["Longitudinais"] = "Superior|5|10|1|0|0||;Pele|5|8|1|0|0||";
        d.Entrada.LajePP = new CargaLaje { Valor = 2.75, VaoInfluencia = 5 };
        d.Entrada.LajeCP = new CargaLaje { Valor = 1.5, VaoInfluencia = 5 };
        d.Entrada.LajeSC = new CargaLaje { Valor = 3, VaoInfluencia = 5 };
        return CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura()).Calculo;
    }

    internal static readonly Dictionary<string, Func<ResultadoCalculoViga>> Rodar = new Dictionary<string, Func<ResultadoCalculoViga>>
    {
        ["retangular_simples"] = () => CalculoViga.Calcular(Viga(), Cargas()),
        ["concentrada_e_sem_alcas"] = () => CalculoViga.Calcular(Viga(v => v["Alcas"] = "Não"),
            new CargasViga { G = 15, Q = 8, Concentradas = { new CargaConcentrada { X = 325, G = 20, Q = 10 } } }),
        ["carga_alta_estribos"] = () => CalculoViga.Calcular(Viga(v => v["H"] = "50"), Cargas(25, 12)),
        ["armadura_dupla"] = () => CalculoViga.Calcular(Viga(v => { v["H"] = "50"; v["L"] = "700"; }), Cargas(30, 15)),
        ["sem_solucao"] = () => CalculoViga.Calcular(Viga(v => { v["H"] = "30"; v["L"] = "900"; }), Cargas(80, 40)),
        ["alta_com_pele"] = () => CalculoViga.Calcular(Viga(v => { v["H"] = "90"; v["B"] = "25"; v["L"] = "1000"; }), Cargas(20, 10)),
        ["dentes_gerber"] = () => CalculoViga.Calcular(Viga(v => { v["H"] = "75"; v["L"] = "700"; v["ExtE"] = "DG 45x25"; v["ExtD"] = "DG 45x25"; }),
            new CargasViga { G = 25, Q = 10 }),
        ["dente_reprova"] = () => CalculoViga.Calcular(Viga(v => { v["H"] = "75"; v["L"] = "700"; v["ExtE"] = "DG 45x25"; v["ExtD"] = "DG 45x25"; }),
            new CargasViga { G = 70, Q = 40 }),
        ["capa_retangular"] = () => CalculoViga.Calcular(Capa(), new CargasViga { G = 15, Q = 8 }),
        ["capa_T"] = () => CalculoViga.Calcular(Capa(v => { v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaLargura"] = "15"; v["AbaAltura"] = "20"; }),
            new CargasViga { G = 15, Q = 8 }),
        ["capa_L"] = () => CalculoViga.Calcular(Capa(v => { v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "15"; v["AbaAltura"] = "20"; }),
            new CargasViga { G = 15, Q = 8 }),
        ["estagios"] = () => CalculoViga.Calcular(Viga25x60(x => { x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "8"; }),
            new CargasViga { G = 20, Q = 10, ApoioE = 15, ApoioD = 15, GLaje = 6, Estagios = true }, secao: SecaoViga.Retangulo(25, 60)),
        ["aba_torcao_um_lado"] = () => CalculoViga.Calcular(VigaL(TemplateVigaPreMoldada.AbaDir),
            new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 }),
        ["aba_torcao_dois_lados"] = () => CalculoViga.Calcular(VigaL(TemplateVigaPreMoldada.AbaDois),
            new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 }),
        ["aba_torcao_alma_estreita"] = () => CalculoViga.Calcular(VigaL(TemplateVigaPreMoldada.AbaDir).Com(v => { v["B"] = "14"; v["H"] = "40"; }),
            new CargasViga { GAba = 60, QAba = 20, ApoioE = 15, ApoioD = 15 }),
        ["consolo_lateral"] = () => ComAnalise(Viga(x =>
        {
            x["B"] = "30"; x["H"] = "70"; x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "25"; x["AbaAltura"] = "40"; x["AbaBase"] = "30";
            x["AbaIni"] = "280"; x["AbaFim"] = "320";
        }), new EntradaAnaliseViga { ApoioE = 15, ApoioD = 15, Pontuais = { new CargaConcentrada { X = 300, G = 120, Q = 40 } } }),
        ["analise_V101_semirrigida"] = () => { var (v, cat) = V101(); return ComAnalise(v, CargasV101(), cat); },
        ["analise_V101_so_rotulado"] = () => { var (v, cat) = V101(); var e = CargasV101(); e.Semirrigido = false; return ComAnalise(v, e, cat); },
        ["analise_V101_com_capa"] = () =>
        {
            var (v, cat) = V101(); v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10";
            return ComAnalise(v, CargasV101(), cat);
        },
        ["analise_capa_interface"] = () => ComAnalise(Viga(x => { x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "10"; }), new EntradaAnaliseViga
        {
            Semirrigido = false, VigaCP = 2, LajeCP = { Valor = 2, VaoInfluencia = 5 }, LajeSC = { Valor = 3, VaoInfluencia = 5 }, FckCapa = 25,
        }),
        ["flexao_obliqua_retangular"] = () => CalculoViga.Calcular(Viga25x60(),
            new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, FlexaoObliqua = true, LateralQ = 6 }, secao: SecaoViga.Retangulo(25, 60)),
        ["flexao_obliqua_L"] = () => CalculoViga.Calcular(Viga25x60(), new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, FlexaoObliqua = true },
            secao: SecaoViga.Digitada(SecaoTransversal.L(25, 60, 15, 20).Contorno().Contorno)),
        ["torcao_secao_L"] = () => CalculoViga.Calcular(Viga25x60(), new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, TorcaoSecao = true },
            secao: SecaoViga.Digitada(SecaoTransversal.L(25, 60, 15, 20).Contorno().Contorno)),
        ["torcao_secao_retangular"] = () => CalculoViga.Calcular(Viga25x60(), new CargasViga { G = 15, Q = 8, ApoioE = 15, ApoioD = 15, TorcaoSecao = true },
            secao: SecaoViga.Retangulo(25, 60)),
        ["secao_T_poligono"] = () => CalculoViga.Calcular(Viga(), new CargasViga { G = 25, Q = 12, ApoioE = 15, ApoioD = 15 }, secao: SecaoViga.T(20, 60, 60, 12)),
        ["secao_I_com_capa"] = () => { var v = Poligonal(TemplateVigaPreMoldada.SecaoI); return CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 }, secao: TemplateVigaPreMoldada.SecaoDaViga(v)); },
        ["calha_U"] = () => { var v = Poligonal(TemplateVigaPreMoldada.SecaoU); return CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 }, secao: TemplateVigaPreMoldada.SecaoDaViga(v)); },
        ["terca_com_capa"] = () => { var v = Poligonal(TemplateVigaPreMoldada.SecaoTerca); return CalculoViga.Calcular(v, new CargasViga { G = 15, Q = 8 }, secao: TemplateVigaPreMoldada.SecaoDaViga(v)); },
        ["janela_I"] = () => Janela("I"),
        ["janela_U"] = () => Janela("U"),
        ["janela_terca"] = () => Janela("terca"),
        ["estribos_4_ramos"] = () =>
        {
            var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
            v["B"] = "40"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta";
            v["Longitudinais"] = "Inferior|5|16|1|0|0||;Superior|2|10|1|0|0||";
            v[TemplateVigaPreMoldada.ParRamosPonta] = "4"; v[TemplateVigaPreMoldada.ParRamosVao] = "4";
            return CalculoViga.Calcular(v, new CargasViga { G = 40, Q = 25, ApoioE = 15, ApoioD = 15 });
        },
        ["estribos_4_ramos_pontas"] = () =>
        {
            var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
            v["B"] = "40"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta";
            v["Longitudinais"] = "Inferior|5|16|1|0|0||;Superior|2|10|1|0|0||";
            v[TemplateVigaPreMoldada.ParRamosPonta] = "4"; v[TemplateVigaPreMoldada.ParRamosVao] = "2";
            return CalculoViga.Calcular(v, new CargasViga { G = 40, Q = 25, ApoioE = 15, ApoioD = 15 });
        },
        ["protendida_biapoiada"] = () => CalculoViga.Calcular(Protendida(), new CargasViga { G = 10, Q = 8 }),
        ["protendida_analise"] = () => { var v = Protendida(); var e = ProtendidaSemirrigida(); return CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(e, v), analise: AnaliseViga.Rodar(v, e)); },
        ["protendida_capa_analise"] = () =>
        {
            var v = Protendida(x => { x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "10"; });
            var e = ProtendidaSemirrigida();
            return CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(e, v), analise: AnaliseViga.Rodar(v, e));
        },
        ["protendida_secao_I"] = ProtendidaI,
        // D70: seção do 2º estágio pelo croqui — nervura b,2ºestágio × h,laje e mesa b1 + b,2º + b2 com e,laje; b2 (mesa à direita) acima do
        // limite da norma (distância à viga vizinha 60 → 0,5·60 = 30 < 45): K51 "conferir"
        ["segundo_estagio_nervura"] = () => CalculoViga.Calcular(Capa(v =>
        {
            v["B"] = "40"; v["SegEstagioCapa"] = "5"; v[TemplateVigaPreMoldada.ParHLaje] = "20"; v[TemplateVigaPreMoldada.ParBNervura] = "30";
            v[TemplateVigaPreMoldada.ParMesaE] = "30"; v[TemplateVigaPreMoldada.ParMesaD] = "45"; v["SegEstagioB2D"] = "60";
        }), new CargasViga { G = 15, Q = 8 }),
        // D70 (03/12/2026): nervura estreita com o estribo próprio (ø8 c/12,5) e torção da aba (K15 com os dois estribos)
        ["segundo_estagio_nervura_torcao"] = () => CalculoViga.Calcular(Capa(v =>
        {
            v["B"] = "40"; v["SegEstagioCapa"] = "5"; v[TemplateVigaPreMoldada.ParHLaje] = "20"; v[TemplateVigaPreMoldada.ParBNervura] = "30";
            v[TemplateVigaPreMoldada.ParNervEstBitola] = "8"; v[TemplateVigaPreMoldada.ParNervEstEsp] = "12.5";
            v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "15"; v["AbaAltura"] = "20";
        }), new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 }),
        ["protendida_segundo_estagio_nervura"] = () => CalculoViga.Calcular(Protendida(x =>
        {
            x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "5"; x[TemplateVigaPreMoldada.ParHLaje] = "15"; x[TemplateVigaPreMoldada.ParMesaE] = "40";
        }), new CargasViga { G = 10, Q = 8 }),
    };

    public static IEnumerable<object[]> Casos() => Rodar.Keys.Select(c => new object[] { c });

    [Theory]
    [MemberData(nameof(Casos))]
    public void CalculoIgualAReferencia(string caso)
    {
        var atual = Canonico(Rodar[caso]());
        string arq = Path.Combine(PastaReferencias(), "calculo_" + caso + ".txt");
        bool atualizar = Environment.GetEnvironmentVariable("ARM_ATUALIZAR_REFERENCIAS") == "1";
        if (atualizar || !File.Exists(arq))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(arq));
            File.WriteAllLines(arq, atual, new UTF8Encoding(false));
            Assert.True(atualizar, $"Referência de \"{caso}\" não existia e foi criada em {arq}: confira e rode de novo.");
            return;
        }
        var esperado = File.ReadAllLines(arq, Encoding.UTF8);
        if (esperado.SequenceEqual(atual)) return;

        string pasta = Path.Combine(Path.GetTempPath(), "deb_regressao");
        Directory.CreateDirectory(pasta);
        File.WriteAllLines(Path.Combine(pasta, "calculo_" + caso + ".txt"), atual, new UTF8Encoding(false));
        int i = 0;
        while (i < esperado.Length && i < atual.Count && esperado[i] == atual[i]) i++;
        Assert.Fail($"O cálculo de \"{caso}\" mudou ({esperado.Length} → {atual.Count} linhas); primeira diferença na linha {i + 1}:\n" +
                    $"  referência: {(i < esperado.Length ? Curto(esperado[i]) : "(fim)")}\n" +
                    $"  agora:      {(i < atual.Count ? Curto(atual[i]) : "(fim)")}\n" +
                    $"Resultado de agora: {Path.Combine(pasta, "calculo_" + caso + ".txt")}\n" +
                    "Se a mudança é de propósito: ARM_ATUALIZAR_REFERENCIAS=1 e rode de novo (ver o comentário da classe).");
    }

    [Fact]
    public void CasosCobremOsPassos()
    {
        // os casos passam pelos passos todos do cálculo (se um caso deixar de cobrir o que devia, o teste avisa)
        var todos = Rodar.Values.Select(f => f()).ToList();
        var titulos = todos.SelectMany(r => r.Memoria).Select(m => m.Titulo.Split(' ')[0]).Distinct().ToList();
        foreach (var t in new[] { "1.", "2.", "3.", "3b.", "4.", "5.", "5b.", "5c.", "5d.", "6.", "7.", "8.", "9.", "10.", "11.", "13." })
            Assert.Contains(t, titulos);
        var cods = todos.SelectMany(r => r.Verificacoes).Select(x => x.Codigo).Distinct().ToList();
        foreach (var c in new[] { "K1", "K3", "K9", "K12", "K13", "K14", "K22", "K24", "K30", "K33", "K36", "K40", "K41", "K47", "K48", "K49", "K50", "KP27", "KP33" })
            Assert.Contains(c, cods);
        Assert.Equal(Normas.Verificacao.SituacaoVerificacao.Conferir, Rodar["armadura_dupla"]().Verificacoes.Single(x => x.Codigo == "K3").Situacao);
        Assert.Contains(todos, r => r.Verificacoes.Any(x => x.Codigo == "K1" && x.Situacao == Normas.Verificacao.SituacaoVerificacao.NaoAtende));
        Assert.Contains(todos, r => r.Verificacoes.Any(x => x.Grupo.Contains("Dente") && x.Situacao == Normas.Verificacao.SituacaoVerificacao.NaoAtende));
    }

    private static string Curto(string s) => s.Length <= 300 ? s : s.Substring(0, 300) + "…";

    /// <summary>A pasta das referências no código-fonte (sobe da pasta do teste até achar o PCEB.sln).</summary>
    private static string PastaReferencias()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "PCEB.sln"))) d = d.Parent;
        Assert.True(d != null, "PCEB.sln não encontrado acima de " + AppContext.BaseDirectory);
        return Path.Combine(d.FullName, "tests", "DEB.Core.Tests", "Referencias");
    }

    // ------------------------------------------------------------------ forma canônica

    /// <summary>Número cru em texto estável: cultura invariante, 9 algarismos significativos (sem o ruído do ponto flutuante).</summary>
    private static string N(double x)
    {
        if (double.IsNaN(x)) return "NaN";
        if (double.IsPositiveInfinity(x)) return "+Inf";
        if (double.IsNegativeInfinity(x)) return "-Inf";
        string s = x.ToString("G9", CultureInfo.InvariantCulture);
        return s == "-0" ? "0" : s;
    }

    private static string T(string s) => (s ?? "(null)").Replace("\r", "").Replace("\n", "⏎");

    private static List<string> Canonico(ResultadoCalculoViga r)
    {
        var l = new List<string>();
        Despejar(l, "r", r, new HashSet<object>(ReferenceEqualityComparer.Instance), 0);
        l.Add("ResumoProposta:");
        foreach (var s in r.ResumoProposta()) l.Add("  " + T(s));
        return l;
    }

    /// <summary>Escreve o objeto por reflexão (propriedades e campos públicos, ordenados por nome; listas em ordem; dicionários em ordem).</summary>
    private static void Despejar(List<string> l, string caminho, object o, HashSet<object> vistos, int nivel)
    {
        if (o == null) { l.Add(caminho + " = (null)"); return; }
        var t = o.GetType();
        switch (o)
        {
            case double d: l.Add(caminho + " = " + N(d)); return;
            case float f: l.Add(caminho + " = " + N(f)); return;
            case string s: l.Add(caminho + " = " + T(s)); return;
            case bool b: l.Add(caminho + " = " + (b ? "true" : "false")); return;
            case Enum en: l.Add(caminho + " = " + en); return;
            case Delegate _: return;
            case IFormattable fo when t.IsPrimitive || o is decimal: l.Add(caminho + " = " + fo.ToString(null, CultureInfo.InvariantCulture)); return;
            case ValoresTemplate v:
                foreach (var kv in v.Todos.OrderBy(k => k.Key, StringComparer.Ordinal)) l.Add(caminho + "[" + kv.Key + "] = " + T(kv.Value));
                return;
        }
        if (nivel > 12) { l.Add(caminho + " = (fundo demais)"); return; }
        // a verificação e o passo da memória da protensão entram também nas listas da viga: escritos por inteiro nas duas
        bool repetivel = o is Normas.Verificacao.ResultadoVerificacao || o is PassoMemoria;
        if (!t.IsValueType && !repetivel && !vistos.Add(o)) { l.Add(caminho + " = (já escrito)"); return; }
        if (o is IDictionary dic)
        {
            foreach (DictionaryEntry kv in dic) Despejar(l, caminho + "[" + Convert.ToString(kv.Key, CultureInfo.InvariantCulture) + "]", kv.Value, vistos, nivel + 1);
            return;
        }
        if (o is IEnumerable en2)
        {
            int i = 0;
            foreach (var x in en2) Despejar(l, caminho + "[" + i++ + "]", x, vistos, nivel + 1);
            l.Add(caminho + ".Count = " + i);
            return;
        }
        var membros = new List<(string Nome, Func<object> Ler)>();
        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (p.GetIndexParameters().Length == 0 && p.CanRead) membros.Add((p.Name, () => p.GetValue(o)));
        foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) membros.Add((f.Name, () => f.GetValue(o)));
        foreach (var (nome, ler) in membros.OrderBy(m => m.Nome, StringComparer.Ordinal))
        {
            object val;
            try { val = ler(); }
            catch (TargetInvocationException ex) { l.Add(caminho + "." + nome + " = (erro " + ex.InnerException?.GetType().Name + ")"); continue; }
            Despejar(l, caminho + "." + nome, val, vistos, nivel + 1);
        }
    }

    private sealed class ReferenceEqualityComparer : IEqualityComparer<object>
    {
        public static readonly ReferenceEqualityComparer Instance = new ReferenceEqualityComparer();
        public new bool Equals(object a, object b) => ReferenceEquals(a, b);
        public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
    }
}

internal static class ValoresTemplateTesteExt
{
    public static ValoresTemplate Com(this ValoresTemplate v, Action<ValoresTemplate> ajustar) { ajustar(v); return v; }
}
