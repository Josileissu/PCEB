using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DEB.Cad.Infra;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;

[assembly: Rt.CommandClass(typeof(DEB.Cad.ComandosJanelaViga))]

namespace DEB.Cad;

/// <summary>
/// ARMVIGAJANELA (D56): a janela de análise de viga — a mesma página do Revit, hospedada num WebView2 — com as vigas pré-moldadas do
/// desenho (detalhamentos com os valores guardados no bloco e análises do ARMVIGAANALISE). O cálculo, a folha e o relatório são do
/// núcleo (<see cref="ServicoJanelaViga"/>); o CAD só lê o desenho e aplica o resultado. "Colocar no CAD" guarda o pedido e roda o
/// ARMVIGAJANELAAPLICAR (comando de verdade: lock do documento, transações com commit), pelo caminho que já existe: a análise é
/// refeita no lugar com os valores e as cargas da janela; o detalhamento solto é redesenhado com a armadura proposta.
/// </summary>
public sealed class ComandosJanelaViga
{
    /// <summary>O que a janela mandou aplicar (lido pelo ARMVIGAJANELAAPLICAR).</summary>
    internal static (DadosVigaJanela Dados, CalculoJanelaViga Calculo)? Pendente { get; set; }
    /// <summary>Quantas aplicações terminaram (o teste da janela espera por ela).</summary>
    internal static int Aplicadas { get; private set; }

    [Rt.CommandMethod("ARMVIGAJANELA")]
    public void ArmVigaJanela() => Comandos.Executar("ARMVIGAJANELA", (doc, ed, db, cfg) =>
    {
        try { AbrirJanela(); }
        catch (Exception ex) when (ex is FileNotFoundException || ex is FileLoadException || ex is TypeLoadException || ex is BadImageFormatException)
        {
            // as DLLs do WebView2 não estão ao lado do plugin: o comando avisa e o CAD continua
            Log.Erro("ARMVIGAJANELA", ex);
            ed.WriteMessage("\nA janela de análise de viga precisa das bibliotecas do WebView2 (Microsoft.Web.WebView2.*.dll e WebView2Loader.dll) " +
                            "na pasta do plugin. Reinstale o PCEB. Detalhe no log: " + Log.PastaLogs);
        }
    }, suspender: false);

    // separado para os tipos do WebView2 só serem carregados aqui (a falta da DLL vira a mensagem acima)
    private static void AbrirJanela() => Janela.JanelaViga.Abrir();

    [Rt.CommandMethod("ARMVIGAJANELAAPLICAR")]
    public void ArmVigaJanelaAplicar() => Comandos.Executar("ARMVIGAJANELAAPLICAR", (doc, ed, db, cfg) =>
    {
        var p = Pendente;
        Pendente = null;
        if (p == null) { ed.WriteMessage("\nNada para aplicar: use \"COLOCAR NO CAD\" na janela de análise de viga (ARMVIGAJANELA)."); return; }
        string msg;
        bool ruim = false;
        try { msg = AplicarNoDesenho(ed, db, cfg, p.Value.Dados, p.Value.Calculo); }
        catch (Exception ex)
        {
            Log.Erro("ARMVIGAJANELAAPLICAR", ex);
            msg = "Não foi possível aplicar no desenho: " + ex.Message;
            ruim = true;
        }
        ed.WriteMessage("\n" + msg);
        Aplicadas++;
        try { Janela.JanelaViga.Avisar(msg, ruim, recarregar: !ruim); } catch (Exception ex) { Log.Erro("ARMVIGAJANELAAPLICAR aviso", ex); }
    });

    /// <summary>
    /// Aplica a viga calculada pela janela. Análise ("a:id"): grava os valores, apaga a análise e desenha de novo com as cargas da janela
    /// (as tabelas passam a mostrá-las) — análise, viga armada e memória. Detalhamento ("b:handle"): os dentes calculados vão para o
    /// catálogo (ARMDENTES) e o bloco é redesenhado no lugar com a armadura proposta (o que a folha da janela mostra). Viga nova da
    /// janela: o detalhamento proposto entra no ponto dado.
    /// </summary>
    internal static string AplicarNoDesenho(Editor ed, Database db, ConfiguracaoArmadura cfg, DadosVigaJanela d, CalculoJanelaViga c)
    {
        var avisos = new List<string>();
        if (d.Id.StartsWith("a:", StringComparison.Ordinal))
        {
            string id = d.Id.Substring(2);
            var reg = ComandosAnaliseViga.LerRegistro(db, id) ?? throw new InvalidOperationException("a análise não está mais no desenho.");
            AvisosParametrosNaoGravados(d, avisos);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                ComandosAnaliseViga.GravarRegistro(db, tr, id, d.Valores, reg.Origem, reg.Escala);
                tr.Commit();
            }
            var ids = ComandosAnaliseViga.Entidades(db, id);
            var origem = ComandosAnaliseViga.OrigemAtual(db, ids) ?? reg.Origem;   // a viga pode ter sido movida (03/12/2026)
            ComandosAnaliseViga.Apagar(db, ids);
            ComandosAnaliseViga.Desenhar(ed, db, cfg, id, d.Valores, d.Entrada, origem, reg.Escala);
            return $"Viga {d.Nome}: análise, viga armada e memória refeitas no desenho com os valores e as cargas da janela." + Juntar(avisos);
        }
        GravarDentes(ed, c);
        if (d.Id.StartsWith("b:", StringComparison.Ordinal))
        {
            var bloco = ObjetoDoHandle(db, d.Id.Substring(2));
            if (bloco.IsNull || bloco.IsErased) throw new InvalidOperationException("o detalhamento não está mais no desenho.");
            ComandosAnaliseViga.AtualizarViga(ed, db, cfg, null, bloco, c.Calculo.Proposta);
            return $"Viga {d.Nome}: detalhamento redesenhado no lugar com a armadura proposta pelo cálculo (a folha da janela). " +
                   "As cargas digitadas na janela não ficam no desenho de um detalhamento sem análise (salve o projeto da janela).";
        }
        var pt = ed.GetPoint("\nPonto de inserção do detalhamento da viga (canto superior esquerdo da folha):");
        if (pt.Status != PromptStatus.OK) return "Aplicação cancelada.";
        var t = new TemplateVigaPreMoldada();
        var res = t.Gerar(c.Calculo.Proposta, cfg);
        var todas = new List<ObjectId>();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ComandosTemplate.Desenhar(tr, db, cfg, res, pt.Value.TransformBy(ed.CurrentUserCoordinateSystem), atualizarRA: true, entidades: todas, template: t, valores: c.Calculo.Proposta);
            tr.Commit();
        }
        ComandosAnaliseViga.ArrumarRelacaoENotas(db, cfg, res, todas);
        return $"Viga {d.Nome}: detalhamento \"{res.Detalhamento}\" inserido com a armadura proposta.";
    }

    private static string Juntar(List<string> l) => l.Count == 0 ? "" : " " + string.Join(" ", l);

    /// <summary>
    /// A análise do desenho guarda os valores da viga e as cargas (tabelas), não os coeficientes nem os parâmetros da protensão: quando a
    /// janela usou valores diferentes dos de partida, o desenho fica com os de partida — avisa (decisão pendente: onde guardá-los).
    /// </summary>
    private static void AvisosParametrosNaoGravados(DadosVigaJanela d, List<string> avisos)
    {
        var k0 = new CoeficientesViga(); var p0 = new EntradaProtensao(); var k = d.Coef; var p = d.Protensao;
        if (k.GamaG != k0.GamaG || k.GamaQ != k0.GamaQ || k.Psi1 != k0.Psi1 || k.Psi2 != k0.Psi2)
            avisos.Add("Atenção: γg, γq, ψ1 e ψ2 alterados na janela não ficam na análise do desenho (o ARMVIGAANALISE usa os valores de partida).");
        if (d.Protendida && (p.Umidade != p0.Umidade || p.IdadeProtensaoDias != p0.IdadeProtensaoDias || p.AcomodacaoMm != p0.AcomodacaoMm ||
                             p.ComprimentoPistaM != p0.ComprimentoPistaM || p.Nivel != p0.Nivel || p.CargaConstrucao != p0.CargaConstrucao || p.Escorado != p0.Escorado))
            avisos.Add("Atenção: os parâmetros da protensão alterados na janela (umidade, idade, pista, nível…) não ficam na análise do desenho.");
    }

    /// <summary>Os dentes calculados (tipos novos do catálogo) vão para o catálogo do usuário, como no ARMVIGAANALISE.</summary>
    private static void GravarDentes(Editor ed, CalculoJanelaViga c)
    {
        if (c.Calculo.DentesPropostos.Count == 0) return;
        var cat = TemplateVigaPreMoldada.CatalogoDentes;
        var baseCat = Plugin.Config.Dentes.Concat(cat.Where(t => Plugin.Config.Dentes.All(u => u.Nome != t.Nome))).ToList();
        var novo = c.Calculo.CatalogoComPropostos(baseCat);
        Plugin.Config.Dentes = novo;
        TemplateVigaPreMoldada.CatalogoDentes = novo;
        Plugin.SalvarConfig();
        ed?.WriteMessage($"\nCatálogo de dentes (ARMDENTES): {string.Join(", ", c.Calculo.DentesPropostos.Select(t => t.Nome))} gravado(s).");
    }

    internal static ObjectId ObjetoDoHandle(Database db, string hex)
    {
        try { return db.GetObjectId(false, new Handle(Convert.ToInt64(hex, 16)), 0); }
        catch (Exception) { return ObjectId.Null; }
    }
}

/// <summary>
/// O CAD como hospedeiro da janela (D56): lê as vigas do desenho ativo (análises do ARMVIGAANALISE e detalhamentos de viga com os
/// valores no bloco), aplica pelo ARMVIGAJANELAAPLICAR e abre os diálogos de arquivo. Sem regra de engenharia.
/// </summary>
internal sealed class HospedeiroCad : IHospedeiroJanelaViga, IHospedeiroDentesViga
{
    private readonly IWin32Window _dono;
    public HospedeiroCad(IWin32Window dono) { _dono = dono; }

    public string Nome =>
#if AUTOCAD
        "AutoCAD";
#elif ZWCAD
        "ZWCAD";
#else
        "GstarCAD";
#endif

    public ConfiguracaoArmadura Configuracao
    {
        get
        {
            var doc = CadApp.DocumentManager.MdiActiveDocument;
            return doc != null ? ConfigDesenho.Obter(doc.Database) : Plugin.Config;
        }
    }

    public bool PodeAplicar => true;
    public string RotuloAplicar => "COLOCAR NO CAD";
    public string MotivoSemAplicar => "";

    public List<DadosVigaJanela> Listar(List<string> avisos)
    {
        var l = new List<DadosVigaJanela>();
        var doc = CadApp.DocumentManager.MdiActiveDocument;
        if (doc == null) { avisos.Add("Nenhum desenho aberto: a lista começa vazia (＋ cria uma viga nova)."); return l; }
        var db = doc.Database;
        using (doc.LockDocument())
        {
            // análises do ARMVIGAANALISE: valores do registro e as cargas das tabelas
            foreach (string id in ComandosAnaliseViga.Analises(db))
            {
                var reg = ComandosAnaliseViga.LerRegistro(db, id);
                if (reg == null) continue;
                var erros = new List<string>();
                var ent = ComandosAnaliseViga.EntradaDaAnalise(db, Configuracao, id, erros);
                foreach (var e in erros) avisos.Add($"Análise {reg.Value.Valores["Nome"]}: {e}");
                var d = new DadosVigaJanela { Id = "a:" + id, Origem = "análise no desenho", Valores = reg.Value.Valores, Entrada = ent };
                d.Forma = DadosVigaJanela.FormaDe(d.Valores);
                l.Add(d);
            }
            // detalhamentos soltos (blocos com os valores da viga); os que pertencem a uma análise já estão acima
            var t = new TemplateVigaPreMoldada();
            using var tr = db.TransactionManager.StartTransaction();
            try
            {
                var esp = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
                foreach (ObjectId oid in esp)
                {
                    if (oid.ObjectClass.DxfName != "INSERT") continue;
                    if (!(tr.GetObject(oid, OpenMode.ForRead) is BlockReference br)) continue;
                    using (var rb = br.GetXDataForApplication(ComandosAnaliseViga.App)) if (rb != null) continue;
                    var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                    var g = ValoresNoBloco.Ler(tr, btr);
                    if (g == null || g.Value.TemplateId != t.Id) continue;
                    var d = new DadosVigaJanela { Id = "b:" + XDataCad.Hex(oid), Origem = "detalhamento " + btr.Name, Valores = g.Value.Valores };
                    d.Forma = DadosVigaJanela.FormaDe(d.Valores);
                    l.Add(d);
                }
            }
            finally { tr.Commit(); }
        }
        return l;
    }

    public string Aplicar(DadosVigaJanela dados, CalculoJanelaViga calculo)
    {
        var doc = CadApp.DocumentManager.MdiActiveDocument ?? throw new InvalidOperationException("Nenhum desenho aberto no CAD.");
        ComandosJanelaViga.Pendente = (dados.Copia(), calculo);
        // comando de verdade (lock do documento e transações dele); com outro comando ativo, ESC antes
        string prefixo = string.IsNullOrEmpty(doc.CommandInProgress) ? "" : "\x1B\x1B";
        doc.SendStringToExecute(prefixo + "_ARMVIGAJANELAAPLICAR ", true, false, true);
        return dados.Id.StartsWith("a:", StringComparison.Ordinal) || dados.Id.StartsWith("b:", StringComparison.Ordinal)
            ? $"Aplicando a viga {dados.Nome} no desenho… (resultado na linha de comando)"
            : $"Viga {dados.Nome} nova: indique no desenho o ponto de inserção do detalhamento.";
    }

    /// <summary>O catálogo de dentes editado na janela (D67) fica na configuração do usuário, como o do ARMDENTES.</summary>
    public string GravarDentes(List<TipoDente> catalogo)
    {
        Plugin.Config.Dentes = catalogo;
        TemplateVigaPreMoldada.CatalogoDentes = catalogo;
        Plugin.SalvarConfig();
        return "Catálogo de dentes gravado na configuração do usuário (o mesmo do ARMDENTES).";
    }

    public string SalvarArquivo(string nomeSugerido, string extensao, string conteudo)
    {
        using var f = new SaveFileDialog
        {
            FileName = nomeSugerido, DefaultExt = extensao, AddExtension = true, OverwritePrompt = true,
            Filter = extensao == "html" ? "Relatório HTML (*.html)|*.html" : "Projeto de vigas (*.json)|*.json",
        };
        var doc = CadApp.DocumentManager.MdiActiveDocument;
        string dwg = doc?.Database.Filename ?? "";
        if (dwg.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) && File.Exists(dwg)) f.InitialDirectory = Path.GetDirectoryName(dwg);
        if (f.ShowDialog(_dono) != DialogResult.OK) return null;
        File.WriteAllText(f.FileName, conteudo, new System.Text.UTF8Encoding(false));
        return f.FileName;
    }

    public string AbrirArquivo(string extensao)
    {
        using var f = new OpenFileDialog { Filter = "Projeto de vigas (*.json)|*.json|Todos (*.*)|*.*", CheckFileExists = true };
        return f.ShowDialog(_dono) == DialogResult.OK ? File.ReadAllText(f.FileName, System.Text.Encoding.UTF8) : null;
    }
}
