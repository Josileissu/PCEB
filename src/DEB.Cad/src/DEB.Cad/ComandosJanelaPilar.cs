using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using DEB.Cad.Infra;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Elementos.Pilar.Janela;
using DEB.Core.Persistencia;

[assembly: Rt.CommandClass(typeof(DEB.Cad.ComandosJanelaPilar))]

namespace DEB.Cad;

/// <summary>
/// ARMPILARJANELA (D75): a janela de análise de pilar — a mesma página do núcleo, num WebView2 — com os pilares guardados no desenho
/// (dicionário PCEB_JANELA_PILAR). O cálculo é todo do núcleo (<see cref="ServicoJanelaPilar"/>); o CAD só guarda a lista e abre os
/// diálogos de arquivo. "Colocar no CAD" (etapa 3) guarda o pedido e roda o ARMPILARJANELAAPLICAR (comando de verdade: lock do documento,
/// transações com commit), que desenha no ponto indicado a folha do template PP-1 com os dados da janela — a mesma da página.
/// </summary>
public sealed class ComandosJanelaPilar
{
    [Rt.CommandMethod("ARMPILARJANELA")]
    public void ArmPilarJanela() => Comandos.Executar("ARMPILARJANELA", (doc, ed, db, cfg) =>
    {
        try { AbrirJanela(); }
        catch (Exception ex) when (ex is FileNotFoundException || ex is FileLoadException || ex is TypeLoadException || ex is BadImageFormatException)
        {
            Log.Erro("ARMPILARJANELA", ex);
            ed.WriteMessage("\nA janela de análise de pilar precisa das bibliotecas do WebView2 (Microsoft.Web.WebView2.*.dll e WebView2Loader.dll) " +
                            "na pasta do plugin. Reinstale o PCEB. Detalhe no log: " + Log.PastaLogs);
        }
    }, suspender: false);

    private static void AbrirJanela() => Janela.JanelaPilar.Abrir();

    /// <summary>O que a janela mandou aplicar (lido pelo ARMPILARJANELAAPLICAR).</summary>
    internal static DadosPilarJanela Pendente { get; set; }

    [Rt.CommandMethod("ARMPILARJANELAAPLICAR")]
    public void ArmPilarJanelaAplicar() => Comandos.Executar("ARMPILARJANELAAPLICAR", (doc, ed, db, cfg) =>
    {
        var p = Pendente;
        Pendente = null;
        if (p == null) { ed.WriteMessage("\nNada para aplicar: use \"COLOCAR NO CAD\" na janela de análise de pilar (ARMPILARJANELA)."); return; }
        string msg;
        bool ruim = false;
        try
        {
            var pt = ed.GetPoint("\nPonto de inserção do detalhamento do pilar (canto superior esquerdo da folha):");
            msg = pt.Status != PromptStatus.OK ? "Aplicação cancelada."
                : AplicarNoDesenho(ed, db, cfg, p, pt.Value.TransformBy(ed.CurrentUserCoordinateSystem));
        }
        catch (Exception ex)
        {
            Log.Erro("ARMPILARJANELAAPLICAR", ex);
            msg = "Não foi possível aplicar no desenho: " + ex.Message;
            ruim = true;
        }
        ed.WriteMessage("\n" + msg);
        try { Janela.JanelaPilar.Avisar(msg, ruim, recarregar: false); } catch (Exception ex) { Log.Erro("ARMPILARJANELAAPLICAR aviso", ex); }
    });

    /// <summary>Desenha a folha do PP-1 com os dados da janela (<see cref="FolhaPilarJanela"/>) no ponto dado (WCS).</summary>
    internal static string AplicarNoDesenho(Editor ed, Database db, ConfiguracaoArmadura cfg, DadosPilarJanela d, Point3d origem)
    {
        var t = new TemplatePilarPreMoldado();
        var v = FolhaPilarJanela.Valores(d);
        var res = t.Gerar(v, cfg);
        var todas = new List<ObjectId>();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ComandosTemplate.Desenhar(tr, db, cfg, res, origem, atualizarRA: true, entidades: todas, template: t, valores: v);
            tr.Commit();
        }
        ComandosAnaliseViga.ArrumarRelacaoENotas(db, cfg, res, todas);
        foreach (var a in res.Avisos) ed?.WriteMessage("\nAviso: " + a);
        return $"Pilar {d.Nome}: detalhamento \"{res.Detalhamento}\" inserido com a seção, a armadura, os níveis, as zonas de estribos e os consolos da janela " +
               "(insertos, apoios dos consolos e grampos U: ajuste no próprio detalhamento).";
    }
}

/// <summary>Hospedeiro da janela do pilar no CAD: a lista fica num Xrecord do desenho, em JSON (pedaços de 250 caracteres).</summary>
internal sealed class HospedeiroCadPilar : IHospedeiroJanelaPilar
{
    internal const string Dicionario = "PCEB_JANELA_PILAR";
    private const string Chave = "lista";
    private readonly IWin32Window _dono;
    public HospedeiroCadPilar(IWin32Window dono) { _dono = dono; }

    public string Nome =>
#if AUTOCAD
        "AutoCAD";
#elif ZWCAD
        "ZWCAD";
#else
        "GstarCAD";
#endif

    public List<DadosPilarJanela> Listar(List<string> avisos)
    {
        var l = new List<DadosPilarJanela>();
        var doc = CadApp.DocumentManager.MdiActiveDocument;
        if (doc == null) { avisos.Add("Sem desenho aberto: os pilares não ficam guardados."); return l; }
        try
        {
            string json = Ler(doc.Database);
            if (string.IsNullOrEmpty(json)) return l;
            var o = DEB.Core.Persistencia.Json.Ler(json);
            if (o["pilares"] != null && o["pilares"].EhLista) foreach (var p in o["pilares"].Itens) l.Add(ContratoJanelaPilar.DeJson(p));
        }
        catch (Exception ex)
        {
            Log.Erro("ARMPILARJANELA (ler pilares do desenho)", ex);
            avisos.Add("Não foi possível ler os pilares guardados no desenho: " + ex.Message);
        }
        try { l.AddRange(DoDesenho(doc.Database, l, avisos)); }
        catch (Exception ex)
        {
            Log.Erro("ARMPILARJANELA (ler os PP-1 do desenho)", ex);
            avisos.Add("Não foi possível ler os pilares PP-1 detalhados no desenho: " + ex.Message);
        }
        return l;
    }

    /// <summary>
    /// Os pilares PP-1 já detalhados no desenho (blocos com os valores do template guardados, D75): os que ainda não estão na lista da
    /// janela (pelo nome) entram com os dados lidos do template; travamentos e cargas ficam para digitar.
    /// </summary>
    internal static List<DadosPilarJanela> DoDesenho(Database db, List<DadosPilarJanela> jaNaLista, List<string> avisos)
    {
        var r = new List<DadosPilarJanela>();
        var nomes = new HashSet<string>(jaNaLista.Select(p => (p.Nome ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
        var vistos = new HashSet<ObjectId>();
        string idTemplate = new TemplatePilarPreMoldado().Id;
        using var tr = db.TransactionManager.StartTransaction();
        try
        {
            var esp = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
            foreach (ObjectId oid in esp)
            {
                if (oid.ObjectClass.DxfName != "INSERT") continue;
                if (!(tr.GetObject(oid, OpenMode.ForRead) is BlockReference br) || !vistos.Add(br.BlockTableRecord)) continue;
                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                var g = ValoresNoBloco.Ler(tr, btr);
                if (g == null || g.Value.TemplateId != idTemplate) continue;
                var d = FolhaPilarJanela.DeValores(g.Value.Valores, avisos);
                if (!nomes.Add(d.Nome.Trim())) continue;
                d.Id = "b:" + XDataCad.Hex(oid);
                r.Add(d);
            }
        }
        finally { tr.Commit(); }
        if (r.Count > 0)
            avisos.Add($"{r.Count} pilar(es) PP-1 lido(s) do desenho ({string.Join(", ", r.Select(p => p.Nome))}): confira os travamentos dos níveis e digite as cargas.");
        return r;
    }

    public string Guardar(List<DadosPilarJanela> pilares)
    {
        var doc = CadApp.DocumentManager.MdiActiveDocument;
        if (doc == null) return null;
        var o = ValorJson.NovoObjeto().Definir("app", "PCEB").Definir("versao", 1);
        var ps = ValorJson.NovaLista();
        foreach (var p in pilares) ps.Adicionar(ContratoJanelaPilar.ParaJson(p));
        o.Definir("pilares", ps);
        string json = DEB.Core.Persistencia.Json.Gravar(o, indentado: false);
        try
        {
            // janela não modal: o desenho precisa ser travado para gravar
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var nod = (DBDictionary)tr.GetObject(doc.Database.NamedObjectsDictionaryId, OpenMode.ForWrite);
                DBDictionary dic;
                if (nod.Contains(Dicionario)) dic = (DBDictionary)tr.GetObject(nod.GetAt(Dicionario), OpenMode.ForWrite);
                else { dic = new DBDictionary(); nod.SetAt(Dicionario, dic); tr.AddNewlyCreatedDBObject(dic, true); }
                var tvs = new List<TypedValue>();
                for (int i = 0; i < json.Length; i += 250) tvs.Add(new TypedValue((int)DxfCode.Text, json.Substring(i, Math.Min(250, json.Length - i))));
                if (tvs.Count == 0) tvs.Add(new TypedValue((int)DxfCode.Text, ""));
                using var rb = new ResultBuffer(tvs.ToArray());
                if (dic.Contains(Chave)) ((Xrecord)tr.GetObject(dic.GetAt(Chave), OpenMode.ForWrite)).Data = rb;
                else { var xr = new Xrecord { Data = rb }; dic.SetAt(Chave, xr); tr.AddNewlyCreatedDBObject(xr, true); }
                tr.Commit();
            }
            return null;
        }
        catch (Exception ex)
        {
            Log.Erro("ARMPILARJANELA (guardar pilares no desenho)", ex);
            return "Não foi possível guardar os pilares no desenho: " + ex.Message;
        }
    }

    private static string Ler(Database db)
    {
        using var tr = db.TransactionManager.StartTransaction();
        try
        {
            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (!nod.Contains(Dicionario)) return null;
            var dic = (DBDictionary)tr.GetObject(nod.GetAt(Dicionario), OpenMode.ForRead);
            if (!dic.Contains(Chave)) return null;
            var xr = (Xrecord)tr.GetObject(dic.GetAt(Chave), OpenMode.ForRead);
            using var rb = xr.Data;
            if (rb == null) return null;
            var sb = new StringBuilder();
            foreach (var tv in rb.AsArray()) if (tv.TypeCode == (short)DxfCode.Text) sb.Append(Convert.ToString(tv.Value));
            return sb.ToString();
        }
        finally { tr.Commit(); }
    }

    public bool PodeAplicar => true;
    public string RotuloAplicar => "COLOCAR NO CAD";
    public string MotivoSemAplicar => "";

    public string Aplicar(DadosPilarJanela dados, CalculoJanelaPilar calculo)
    {
        var doc = CadApp.DocumentManager.MdiActiveDocument ?? throw new InvalidOperationException("Nenhum desenho aberto no CAD.");
        ComandosJanelaPilar.Pendente = dados.Copia();
        // comando de verdade (lock do documento e transações dele); com outro comando ativo, ESC antes
        string prefixo = string.IsNullOrEmpty(doc.CommandInProgress) ? "" : "\x1B\x1B";
        doc.SendStringToExecute(prefixo + "_ARMPILARJANELAAPLICAR ", true, false, true);
        return $"Pilar {dados.Nome}: indique no desenho o ponto de inserção do detalhamento.";
    }

    public string SalvarArquivo(string nomeSugerido, string extensao, string conteudo)
    {
        using var f = new SaveFileDialog
        {
            FileName = nomeSugerido, DefaultExt = extensao, AddExtension = true, OverwritePrompt = true,
            Filter = extensao == "html" ? "Relatório HTML (*.html)|*.html" : "Projeto de pilares (*.json)|*.json",
        };
        var doc = CadApp.DocumentManager.MdiActiveDocument;
        string dwg = doc?.Database.Filename ?? "";
        if (dwg.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) && File.Exists(dwg)) f.InitialDirectory = Path.GetDirectoryName(dwg);
        if (f.ShowDialog(_dono) != DialogResult.OK) return null;
        File.WriteAllText(f.FileName, conteudo, new UTF8Encoding(false));
        return f.FileName;
    }

    public string AbrirArquivo(string extensao)
    {
        using var f = new OpenFileDialog { Filter = "Projeto de pilares (*.json)|*.json|Todos (*.*)|*.*", CheckFileExists = true };
        return f.ShowDialog(_dono) == DialogResult.OK ? File.ReadAllText(f.FileName, Encoding.UTF8) : null;
    }
}
