using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Cad.Infra;
using DEB.Cad.Relacao;
using DEB.Core.Analise.Objetos;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;
using DEB.Core.Persistencia;
using DEB.Core.RelacaoAco;

[assembly: Rt.CommandClass(typeof(DEB.Cad.Testes.AutoTesteVigaPoligonal))]

namespace DEB.Cad.Testes;

/// <summary>
/// Autoteste da viga de seção poligonal (D57/D58/D59) numa instância NOVA do GstarCAD, com as famílias I (mísulas, protendida), calha U
/// (protendida) e terça T (protendida, seção variável, cobrimento como alternativa projetual). Roteiro (.scr): NETLOAD da build,
/// ARMTESTESEMCARREGADOR e ARMTESTEVIGAPOLIGONAL; cada passo põe o seguinte na fila (SendStringToExecute), na ordem:
/// 1) detalhamento pelo template (os casos da regressão visual): entidades, barras do plugin, RA do CAD = RA do núcleo, textos sobrepostos;
/// 2) ARMVIGAANALISE com os exemplos da janela: seções do modelo por trecho, δ da protensão, PP por trecho, releitura das tabelas;
/// 3) leitura de volta (paleta "Viga", hospedeiro e o pedido "ler" da janela) com a forma e os parâmetros da seção;
/// 4) "Colocar no CAD" pelo serviço (o mesmo caminho da página): alteração numa viga existente, viga nova num ponto, seção sem padrão
///    bloqueada; UNDO e reaplicação;
/// 5) ARMRAATUALIZAR, REGEN, QSAVE, REFEDIT e BEDIT no bloco da I;
/// 6) janela WebView2 com capturas, erros no log, PNG de cada família e fim (ARMTESTEFIM).
/// O config.json do usuário é guardado no início e devolvido no fim. Relatório: %AppData%\PCEB\DEB.Cad\logs\autoteste_vigapoligonal.txt.
/// </summary>
public sealed class AutoTesteVigaPoligonal
{
    private static readonly StringBuilder Rel = new StringBuilder();
    private static int _ok, _falhas;
    private static string _configGuardado;
    private static DateTime _inicio;
    private static double _cpu = 1;
    private static ServicoJanelaViga _srv;
    private static double _proximoY, _proximoX;
    /// <summary>Detalhamentos do passo 1: família → nome do bloco.</summary>
    private static readonly Dictionary<string, string> Blocos = new Dictionary<string, string>();
    /// <summary>Análises do passo 2: família → id da análise.</summary>
    private static readonly Dictionary<string, string> Analises = new Dictionary<string, string>();
    /// <summary>Regiões para as imagens (nome → canto inferior, canto superior, em unidades do desenho).</summary>
    private static readonly List<(string Nome, Point3d A, Point3d B)> Regioes = new List<(string, Point3d, Point3d)>();
    private static Point3d _origemI;
    private static Point3d _pontoNova;
    private static int _detAntesNova;

    private const string FamI = "I", FamU = "U", FamT = "terca";

    private static string Arquivo => Path.Combine(Log.PastaLogs, "autoteste_vigapoligonal.txt");

    private static void Checar(bool cond, string descricao)
    {
        if (cond) _ok++; else _falhas++;
        Rel.AppendLine((cond ? "[OK]    " : "[FALHA] ") + descricao);
    }

    private static void Nota(string s) => Rel.AppendLine("        " + s);

    private static void Gravar(string fase)
    {
        Directory.CreateDirectory(Log.PastaLogs);
        File.WriteAllText(Arquivo, $"Autoteste da viga de seção poligonal {DateTime.Now:yyyy-MM-dd HH:mm:ss} ({fase}) — {_ok} ok, {_falhas} falha(s)\r\n" + Rel,
            Encoding.UTF8);
    }

    /// <summary>Cada passo roda uma vez por processo (a DLL pode estar carregada duas vezes).</summary>
    private static bool Primeira(string passo)
    {
        string k = "PCEB.ARMTESTEVP." + passo;
        if (AppDomain.CurrentDomain.GetData(k) != null) return false;
        AppDomain.CurrentDomain.SetData(k, true);
        return true;
    }

    private static void Fila(Document doc, string s) => doc.SendStringToExecute(s, true, false, true);

    private static string Inv(FormattableString s) => FormattableString.Invariant(s);

    private static Point3d Pt(double xcm, double ycm) => new Point3d(xcm / _cpu, ycm / _cpu, 0);

    private static string PtTexto(Point3d p) => Inv($"{p.X:0.###},{p.Y:0.###}");

    // ------------------------------------------------------------------ casos

    /// <summary>Os casos da regressão visual (RegressaoVisualTests: viga_secao_I, viga_calha_U, viga_terca_T).</summary>
    private static ValoresTemplate CasoRegressao(string fam)
    {
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        (string, string)[] kv = fam switch
        {
            FamI => new[] { ("Nome", "V20"), ("L", "1500"), ("ExtE", TemplateVigaPreMoldada.Reta), ("ExtD", TemplateVigaPreMoldada.Reta), ("SecaoForma", TemplateVigaPreMoldada.SecaoI),
                ("SecaoParametros", "bw=12;h=140;bs=40;hs=12;ms=8;bi=40;hi=18;mi=8"), ("EstBitola", "8"), ("Protendida", "Sim"),
                ("Longitudinais", "Inferior|4|12.5|1|0|0||;Superior|5|10|1|0|0||;Pele|5|8|1|0|0||"), ("Cordoalhas", "2|4|12.7|0|0|14;3|4|12.7|200|200|14") },
            FamU => new[] { ("Nome", "C1"), ("L", "1197"), ("ExtE", TemplateVigaPreMoldada.Reta), ("ExtD", TemplateVigaPreMoldada.Reta), ("SecaoForma", TemplateVigaPreMoldada.SecaoU),
                ("SecaoParametros", "b=40;hE=57;hD=40;hf=10;tTopo=5;tBase=8"), ("CobFundo", "1.5"), ("CobTopo", "1.5"), ("CobLateral", "1.5"), ("CobPontas", "1.5"),
                ("EstBitola", "5"), ("EstAco", "CA-60"), ("Protendida", "Sim"), ("Longitudinais", "Inferior|2|10|1|0|0||;Superior|2|10|1|0|0||"), ("Cordoalhas", "1|4|12.7|0|0|14") },
            _ => new[] { ("Nome", "T1"), ("L", "1014"), ("ExtE", TemplateVigaPreMoldada.Reta), ("ExtD", TemplateVigaPreMoldada.Reta), ("SecaoForma", TemplateVigaPreMoldada.SecaoTerca),
                ("SecaoParametros", "bf=21;h=30;hf=6;hfp=3.5;bwTopo=7;bwBase=5;biP=18;cP=20;tP=20"), ("EstBitola", "5"), ("EstAco", "CA-60"), ("Alcas", "Sim"),
                ("Protendida", "Sim"), ("Longitudinais", "Superior|2|5|1|0|0||"), ("Cordoalhas", "1|1|12.7|0|0|14") },
        };
        foreach (var (k, x) in kv) v[k] = x;
        return v;
    }

    /// <summary>Os exemplos da janela (V5 = I, C1 = calha U, T1 = terça com o cobrimento como alternativa projetual), com nomes próprios.</summary>
    private static DadosVigaJanela Exemplo(string fam, string nome)
    {
        var ex = ExemplosJanelaViga.Vigas();
        var d = fam == FamI ? ex[4] : fam == FamU ? ex[5] : ex[6];
        d.Valores["Nome"] = nome;
        d.Id = "";
        return d;
    }

    // ------------------------------------------------------------------ leituras do desenho

    private static BlockTableRecord Definicao(Transaction tr, Database db, string nome)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        return bt.Has(nome) ? (BlockTableRecord)tr.GetObject(bt[nome], OpenMode.ForRead) : null;
    }

    private static ObjectId Insercao(Transaction tr, Database db, string nome)
    {
        var def = Definicao(tr, db, nome);
        if (def == null) return ObjectId.Null;
        foreach (ObjectId id in def.GetBlockReferenceIds(true, false))
            if (!id.IsErased) return id;
        return ObjectId.Null;
    }

    private static Extents3d? Extensao(Transaction tr, IEnumerable<ObjectId> ids)
    {
        Extents3d? e = null;
        foreach (var id in ids)
        {
            if (id.IsNull || id.IsErased) continue;
            try
            {
                var x = ((Entity)tr.GetObject(id, OpenMode.ForRead)).GeometricExtents;
                if (e == null) e = x; else { var y = e.Value; y.AddExtents(x); e = y; }
            }
            catch (Exception) { }
        }
        return e;
    }

    /// <summary>Contagem das entidades da definição do bloco por tipo.</summary>
    private static Dictionary<string, int> Contagem(Transaction tr, BlockTableRecord def)
    {
        var c = new Dictionary<string, int>();
        void Mais(string k) => c[k] = (c.TryGetValue(k, out int n) ? n : 0) + 1;
        foreach (ObjectId id in def)
        {
            var o = tr.GetObject(id, OpenMode.ForRead);
            if (o is Polyline pl) Mais(XDataCad.LerBarra(pl) != null ? "barra" : "polilinha");
            // texto com só o grupo do template (notas, produção: o CAD as empilha abaixo da RA) continua sendo texto da forma
            else if (o is DBText dt) Mais(dt.GetXDataForApplication("ARMADURA_BR") == null || XDataCad.GrupoTemplate(dt) != "" ? "texto" : "texto do plugin");
            else if (o is MText) Mais("mtexto");
            else if (o is Circle) Mais("círculo");
            else if (o is Hatch) Mais("hachura");
            else if (o is Dimension) Mais("cota");
            else if (o is Table) Mais("tabela");
            else if (o is BlockReference) Mais("bloco");
            else Mais(o.GetType().Name);
        }
        return c;
    }

    private static int N(Dictionary<string, int> c, string k) => c.TryGetValue(k, out int n) ? n : 0;

    /// <summary>Textos (DBText e MText) do bloco que se sobrepõem (caixas reais do CAD; a regra da regressão: mais de 25 % da menor).</summary>
    private static List<string> Sobrepostos(Transaction tr, BlockTableRecord def)
    {
        var cx = new List<(string T, Extents3d E)>();
        foreach (ObjectId id in def)
        {
            var o = tr.GetObject(id, OpenMode.ForRead);
            string t = o is DBText d ? d.TextString : o is MText m ? m.Text : null;
            if (string.IsNullOrWhiteSpace(t)) continue;
            try { cx.Add((t, ((Entity)o).GeometricExtents)); } catch (Exception) { }
        }
        var res = new List<string>();
        for (int i = 0; i < cx.Count; i++)
            for (int j = i + 1; j < cx.Count; j++)
            {
                var a = cx[i].E; var b = cx[j].E;
                double ox = Math.Min(a.MaxPoint.X, b.MaxPoint.X) - Math.Max(a.MinPoint.X, b.MinPoint.X);
                double oy = Math.Min(a.MaxPoint.Y, b.MaxPoint.Y) - Math.Max(a.MinPoint.Y, b.MinPoint.Y);
                if (ox <= 0 || oy <= 0) continue;
                double menor = Math.Min((a.MaxPoint.X - a.MinPoint.X) * (a.MaxPoint.Y - a.MinPoint.Y), (b.MaxPoint.X - b.MinPoint.X) * (b.MaxPoint.Y - b.MinPoint.Y));
                if (ox * oy > 0.25 * menor) res.Add($"«{Curto(cx[i].T)}» × «{Curto(cx[j].T)}»");
            }
        return res;
    }

    private static string Curto(string s) { s = s.Replace("\n", "⏎").Replace("\r", ""); return s.Length > 40 ? s.Substring(0, 40) + "…" : s; }

    private static List<string> LinhasRA(ResultadoRA r) =>
        r.Linhas.Select(l => Inv($"{l.Aco} ø{l.Bitola:0.##} q{l.Quantidade} c{l.ComprimentoUnitario:0} t{l.ComprimentoTotal:0.##}{(l.Var ? " VAR" : "")}"))
            .OrderBy(x => x, StringComparer.Ordinal).ToList();

    /// <summary>RA das barras do bloco no CAD × RA do núcleo (DesenhoSvg, as mesmas regras da folha da janela), sem os números.</summary>
    private static void CompararRA(Transaction tr, Database db, ConfiguracaoArmadura cfg, string bloco, ResultadoTemplate nucleo, string rotulo)
    {
        var cad = LinhasRA(ServicoRA.ResultadoDosBlocos(db, tr, cfg, new[] { bloco }));
        var nuc = LinhasRA(DesenhoSvg.De(nucleo, cfg).Ra);
        bool igual = cad.SequenceEqual(nuc);
        Checar(igual, $"{rotulo}: RA do CAD = RA do núcleo ({cad.Count} × {nuc.Count} linha(s))");
        if (!igual)
        {
            foreach (var s in cad.Except(nuc)) Nota("só no CAD:    " + s);
            foreach (var s in nuc.Except(cad)) Nota("só no núcleo: " + s);
        }
        else Nota(string.Join(" | ", cad));
    }

    /// <summary>As tabelas da análise: (título, linhas com as células).</summary>
    private static List<(string Titulo, List<string[]> Linhas)> TabelasDaAnalise(Database db, string id)
    {
        var l = new List<(string, List<string[]>)>();
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var oid in ComandosAnaliseViga.Entidades(db, id))
            if (tr.GetObject(oid, OpenMode.ForRead) is Table t)
            {
                var linhas = new List<string[]>();
                for (int r = 1; r < t.Rows.Count; r++)
                    linhas.Add(Enumerable.Range(0, t.Columns.Count).Select(c => TabelasAnaliseViga.TextoCelula(t.Cells[r, c].TextString)).ToArray());
                l.Add((TabelasAnaliseViga.TextoCelula(t.Cells[0, 0].TextString), linhas));
            }
        tr.Commit();
        return l;
    }

    private static List<string> TextosDaAnalise(Database db, string id)
    {
        var l = new List<string>();
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var oid in ComandosAnaliseViga.Entidades(db, id))
        {
            var o = tr.GetObject(oid, OpenMode.ForRead);
            if (o is DBText d) l.Add(d.TextString); else if (o is MText m) l.Add(m.Text);
        }
        tr.Commit();
        return l;
    }

    private static int SecoesDaAnalise(Database db, string id)
    {
        int n = 0;
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var oid in ComandosAnaliseViga.Entidades(db, id))
            if (tr.GetObject(oid, OpenMode.ForRead) is Polyline pl && pl.Layer == DesenhoAnaliseViga.LSecao) n++;
        tr.Commit();
        return n;
    }

    private static Dictionary<string, double> Par(string s) => TemplateVigaPreMoldada.LerParametrosSecao(s ?? "");

    private static bool MesmosParametros(string a, string b)
    {
        var x = Par(a); var y = Par(b);
        return x.Count == y.Count && x.All(kv => y.TryGetValue(kv.Key, out var w) && Math.Abs(w - kv.Value) < 1e-6);
    }

    private static string Pedido(string pedido, Action<ValorJson> extra = null)
    {
        var o = ValorJson.NovoObjeto().Definir("id", 1).Definir("pedido", pedido).Definir("unidades", "tf");
        extra?.Invoke(o);
        return DEB.Core.Persistencia.Json.Gravar(o, false);
    }

    private static ValorJson Servico(string pedido, Action<ValorJson> extra = null) => DEB.Core.Persistencia.Json.Ler(_srv.Receber(Pedido(pedido, extra)));

    /// <summary>A viga da lista do serviço cuja origem/nome casa.</summary>
    private static ValorJson VigaDaLista(ValorJson lista, Func<ValorJson, bool> filtro)
    {
        foreach (var it in lista.Itens) if (filtro(it)) return it["viga"];
        return null;
    }

    private static int IndiceNaLista(ValorJson lista, Func<ValorJson, bool> filtro)
    {
        int k = 0;
        foreach (var it in lista.Itens) { if (filtro(it)) return k; k++; }
        return -1;
    }

    // ------------------------------------------------------------------ passo 1 a 4 (síncronos) e a 1ª aplicação

    [Rt.CommandMethod("ARMTESTEVIGAPOLIGONAL")]
    public void Inicio() => Comandos.Executar("ARMTESTEVIGAPOLIGONAL", (doc, ed, db, cfg) =>
    {
        if (!Primeira("inicio")) return;
        Rel.Clear(); _ok = _falhas = 0; Blocos.Clear(); Analises.Clear(); Regioes.Clear();
        _inicio = DateTime.Now;
        _configGuardado = File.Exists(Plugin.CaminhoConfig) ? File.ReadAllText(Plugin.CaminhoConfig, Encoding.UTF8) : null;
        _cpu = Desenho.CmPorUnidade(db, cfg);
        Nota($"desenho: {db.Filename}; cm por unidade {_cpu}; numeração {cfg.TipoNumeracao}; plugin {typeof(AutoTesteVigaPoligonal).Assembly.Location}");
        var t = new TemplateVigaPreMoldada();

        // ---- sonda (ARM_VP_SONDA = 1): só a I, os pedidos do CAD registrados e o REFEDIT/BEDIT direto
        bool sonda = Environment.GetEnvironmentVariable("ARM_VP_SONDA") == "1";
        if (sonda)
        {
            void P(string tipo, string msg) { Nota($"{DateTime.Now:HH:mm:ss.fff} pedido {tipo}: «{Curto(msg ?? "")}» (comando '{doc.CommandInProgress}')"); Gravar("sonda"); }
            ed.PromptingForEntity += (s, e) => P("entidade", e.Options.Message);
            ed.PromptingForNestedEntity += (s, e) => P("entidade aninhada", e.Options.Message);
            ed.PromptingForKeyword += (s, e) => P("opção", e.Options.Message);
            ed.PromptingForString += (s, e) => P("texto", e.Options.Message);
            ed.PromptingForSelection += (s, e) => P("seleção", e.Options.MessageForAdding);
            ed.PromptingForPoint += (s, e) => P("ponto", e.Options.Message);
            ed.PromptingForInteger += (s, e) => P("inteiro", e.Options.Message);
            doc.CommandWillStart += (s, e) => { Nota($"{DateTime.Now:HH:mm:ss.fff} início de {e.GlobalCommandName}"); Gravar("sonda"); };
            doc.CommandEnded += (s, e) => { Nota($"{DateTime.Now:HH:mm:ss.fff} fim de {e.GlobalCommandName}"); Gravar("sonda"); };
            doc.CommandCancelled += (s, e) => { Nota($"{DateTime.Now:HH:mm:ss.fff} cancelado {e.GlobalCommandName}"); Gravar("sonda"); };
            Detalhar(db, cfg, t, FamI);
            Gravar("sonda");
            string h;
            using (var tr = db.TransactionManager.StartTransaction()) { h = XDataCad.Hex(Insercao(tr, db, Blocos[FamI])); tr.Commit(); }
            string resp = (Environment.GetEnvironmentVariable("ARM_VP_REFEDIT") ?? "\\n_O\\n_All\\n_N\\n").Replace("\\n", "\n");
            Fila(doc, $"_-REFEDIT (handent \"{h}\")" + resp);
            Fila(doc, "_ARMTESTEVPREF ");
            Fila(doc, "REGEN\n");
            Fila(doc, "_ARMTESTEVPREF2 ");
            Fila(doc, "_REFCLOSE\n_S\n");
            Fila(doc, "_ARMTESTEVP8 ");
            return;
        }

        // ---- 1) detalhamento pelo template (os casos da regressão visual), um abaixo do outro
        _proximoY = 0;
        foreach (var fam in new[] { FamI, FamU, FamT })
        {
            try { Detalhar(db, cfg, t, fam); }
            catch (Exception ex) { Checar(false, $"detalhamento {fam}: exceção {ex.Message}"); Log.Erro("ARMTESTEVIGAPOLIGONAL detalhamento " + fam, ex); }
        }
        Gravar("detalhamentos");

        // ---- 2) ARMVIGAANALISE com os exemplos da janela, lado a lado à direita
        _proximoX = 6000;
        foreach (var (fam, nome) in new[] { (FamI, "AV5"), (FamU, "AC1"), (FamT, "AT1") })
        {
            try { Analisar(ed, db, cfg, fam, nome); }
            catch (Exception ex) { Checar(false, $"análise {fam}: exceção {ex.Message}"); Log.Erro("ARMTESTEVIGAPOLIGONAL análise " + fam, ex); }
        }
        Gravar("análises");

        // ---- 3) leitura de volta: paleta "Viga", hospedeiro e o pedido "ler" da janela
        _srv = new ServicoJanelaViga(new HospedeiroCad(null));
        var ini = Servico("inicio");
        Checar(ini["ok"].Booleano, $"serviço: início ({ini["vigas"]?.Quantidade} viga(s))");
        foreach (var fam in new[] { FamI, FamU, FamT })
        {
            if (!Blocos.TryGetValue(fam, out var bloco)) continue;
            LerDeVolta(db, ini["vigas"], fam, bloco, CasoRegressao(fam), "detalhamento");
        }
        foreach (var fam in new[] { FamI, FamU, FamT })
        {
            if (!Analises.TryGetValue(fam, out var id)) continue;
            var reg = ComandosAnaliseViga.LerRegistro(db, id);
            LerDeVolta(db, ini["vigas"], fam, null, reg?.Valores, "análise", "a:" + id);
        }
        Gravar("leitura");

        // ---- 4a) seção sem padrão: a aplicação fica bloqueada com aviso (e nada vai para a fila)
        var p = new DadosVigaJanela { Forma = "P", Poligono = { (0, 0), (30, 0), (30, 20), (20, 50), (0, 60) } };
        p.Valores["Nome"] = "SP1"; p.Valores["L"] = "600"; p.Valores["ExtE"] = TemplateVigaPreMoldada.Reta; p.Valores["ExtD"] = TemplateVigaPreMoldada.Reta;
        ComandosJanelaViga.Pendente = null;
        var rp = Servico("aplicar", o => o.Definir("viga", ContratoJanelaViga.ParaJson(p)));
        Checar(!rp["ok"].Booleano && (rp["erro"]?.Texto ?? "").Contains("sem padrão") && ComandosJanelaViga.Pendente == null,
            $"seção sem padrão: aplicação bloqueada com aviso («{rp["erro"]?.Texto}»)");
        var rc = Servico("calcular", o => o.Definir("viga", ContratoJanelaViga.ParaJson(p)));
        string avisoSp = rc["ok"].Booleano ? string.Join(" ", rc["resultado"]["avisos"]?.Itens.Select(a => a.Texto) ?? Enumerable.Empty<string>()) : rc["erro"]?.Texto;
        Checar(rc["ok"].Booleano && avisoSp.Contains("bloqueada"), $"seção sem padrão: o cálculo avisa que a aplicação fica bloqueada ({Curto(avisoSp ?? "")}…)");

        // ---- 4b) alteração numa viga existente: a altura da I (h 140 → 150) no detalhamento, pelo serviço (o caminho da página)
        var viga = VigaDaLista(ini["vigas"], it => it["origem"].Texto == "detalhamento " + Blocos[FamI]);
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var br = (BlockReference)tr.GetObject(Insercao(tr, db, Blocos[FamI]), OpenMode.ForRead);
            var g = ValoresNoBloco.Ler(tr, (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead));
            _origemI = br.Position - g.Value.Deslocamento;
            tr.Commit();
        }
        if (viga == null) { Checar(false, "aplicar I: a viga não está na lista do serviço"); Gravar("aplicar"); return; }
        if (viga["secao"] == null) viga.Definir("secao", ValorJson.NovoObjeto());
        viga["secao"].Definir("h", 150.0);
        int antes = ComandosJanelaViga.Aplicadas;
        var ra = Servico("aplicar", o => o.Definir("viga", viga));
        Checar(ra["ok"].Booleano && ComandosJanelaViga.Pendente != null, $"aplicar I (h = 150) pelo serviço: {ra["mensagem"]?.Texto ?? ra["erro"]?.Texto}");
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEVP.aplicadas", antes);
        Gravar("aplicar I");
        Fila(doc, "_ARMTESTEVP2 ");
    }, suspender: false);

    private static void Detalhar(Database db, ConfiguracaoArmadura cfg, TemplateVigaPreMoldada t, string fam)
    {
        var v = CasoRegressao(fam);
        var res = t.Gerar(v, cfg);
        var nucleo = t.Gerar(v, cfg);   // o mesmo resultado, intacto, para comparar (o Desenhar acrescenta avisos e troca o nome)
        string rot = $"detalhamento {fam} ({v["Nome"]})";
        foreach (var a in nucleo.Avisos) Nota($"{rot}: aviso do template — {a}");
        Point3d origem = Pt(0, _proximoY);
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ComandosTemplate.Desenhar(tr, db, cfg, res, origem, atualizarRA: true, template: t, valores: v);
            tr.Commit();
        }
        Blocos[fam] = res.Detalhamento;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var def = Definicao(tr, db, res.Detalhamento);
            var ins = Insercao(tr, db, res.Detalhamento);
            Checar(def != null && !ins.IsNull, $"{rot}: bloco \"{res.Detalhamento}\" com uma inserção");
            if (def == null) { tr.Commit(); return; }
            var c = Contagem(tr, def);
            Nota($"{rot}: no bloco — {string.Join(", ", c.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value))}; " +
                 $"no núcleo — contornos {nucleo.Contornos.Count}, barras {nucleo.Barras.Count}, textos {nucleo.Textos.Count}, cotas {nucleo.Cotas.Count}, " +
                 $"círculos {nucleo.Circulos.Count}, hachuras {nucleo.Hachuras.Count}, faixas {nucleo.Faixas.Count}, tabelas {nucleo.Tabelas.Count}");
            Checar(N(c, "barra") == nucleo.Barras.Count, $"{rot}: barras do plugin (XData ARMADURA_BR) = barras do núcleo ({N(c, "barra")} × {nucleo.Barras.Count})");
            Checar(N(c, "texto") == nucleo.Textos.Count, $"{rot}: textos da forma = núcleo ({N(c, "texto")} × {nucleo.Textos.Count})");
            Checar(N(c, "círculo") == nucleo.Circulos.Count, $"{rot}: círculos (cordoalhas e barras em ponto) = núcleo ({N(c, "círculo")} × {nucleo.Circulos.Count})");
            Checar(N(c, "hachura") == nucleo.Hachuras.Count, $"{rot}: hachuras = núcleo ({N(c, "hachura")} × {nucleo.Hachuras.Count})");
            Checar(N(c, "cota") >= nucleo.Cotas.Count, $"{rot}: cotas da forma no bloco ({N(c, "cota")} ≥ {nucleo.Cotas.Count}; as das barras são do plugin)");
            Checar(N(c, "polilinha") >= nucleo.Contornos.Count, $"{rot}: contornos no bloco ({N(c, "polilinha")} ≥ {nucleo.Contornos.Count}; faixas também são polilinhas)");
            // as barras são reconhecidas pela RA: todas têm número
            var semNumero = def.Cast<ObjectId>().Select(id => tr.GetObject(id, OpenMode.ForRead) as Polyline).Where(pl => pl != null)
                .Select(XDataCad.LerBarra).Where(d => d != null && !d.EhTela && d.Numero <= 0).Count();
            Checar(semNumero == 0, $"{rot}: todas as barras numeradas pela RA ({semNumero} sem número)");
            CompararRA(tr, db, cfg, res.Detalhamento, nucleo, rot);
            if (fam == FamI)
            {
                var est = ServicoRA.ResultadoDosBlocos(db, tr, cfg, new[] { res.Detalhamento }).Linhas.Where(l => Math.Abs(l.Bitola - 8) < 1e-6 && Math.Abs(l.ComprimentoUnitario - 239) < 0.5).ToList();
                Checar(est.Count == 1, $"{rot}: o par de C da I (ø8) com C = 239 na RA do CAD ({est.Count} linha(s))");
            }
            var sob = Sobrepostos(tr, def);
            Checar(sob.Count == 0, $"{rot}: textos sobrepostos no CAD (caixas reais): {sob.Count}" + (sob.Count > 0 ? " — " + string.Join("; ", sob.Take(8)) : ""));
            // tabela da relação do aço parcial preenchida
            var tabs = Desenho.Entidades<Table>(db, tr, incluirBlocos: true).Select(id => (Table)tr.GetObject(id, OpenMode.ForRead))
                .Where(x => ServicoRA.Opcoes(x, cfg) is OpcoesTabelaRA op && op.Blocos.Contains(res.Detalhamento)).ToList();
            Checar(tabs.Count == 1 && tabs[0].Rows.Count > 3, $"{rot}: relação do aço parcial do bloco inserida e preenchida ({tabs.Count} tabela(s), {tabs.FirstOrDefault()?.Rows.Count} linhas)");
            var ext = Extensao(tr, new[] { ins }.Concat(tabs.Select(x => x.ObjectId)));
            if (ext != null)
            {
                Regioes.Add(("detalhamento_" + fam, ext.Value.MinPoint, ext.Value.MaxPoint));
                _proximoY = (ext.Value.MinPoint.Y * _cpu) - 600;
            }
            tr.Commit();
        }
    }

    private static void Analisar(Editor ed, Database db, ConfiguracaoArmadura cfg, string fam, string nome)
    {
        var d = Exemplo(fam, nome);
        var c = CalculoJanelaViga.Rodar(d, cfg);   // normaliza a forma (SecaoForma, SecaoParametros, B, H) como a janela
        var v = c.Dados.Valores;
        var ent = c.Dados.Copia().Entrada;         // como as tabelas do desenho: sem os contornos montados pela janela
        string rot = $"análise {fam} ({nome})";
        string id = Guid.NewGuid().ToString("N");
        var origem = Pt(_proximoX, 0);
        ComandosAnaliseViga.Desenhar(ed, db, cfg, id, v, ent, origem, 50);
        Analises[fam] = id;
        // o núcleo com a mesma entrada (o que o ARMVIGAANALISE desenha)
        var ent2 = c.Dados.Copia().Entrada;
        var r = AnaliseViga.Rodar(v, ent2);
        var cat = TemplateVigaPreMoldada.CatalogoDentes;
        var calc = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent2, v, cat), null, cat, r, secao: TemplateVigaPreMoldada.SecaoDaViga(v, cat));
        var des = DesenhoAnaliseViga.Gerar(r, ent2, v, UnidadesAnalise.DoCad(cfg), null, 50, cfg.AlturaTextoMm, calc);
        int secNucleo = des.Contornos.Count(x => x.Layer == DesenhoAnaliseViga.LSecao);
        int secCad = SecoesDaAnalise(db, id);
        Nota($"{rot}: trechos do modelo {r.Trechos.Count} ({string.Join("; ", r.Trechos.Select(q => Inv($"{q.X0:0.#}–{q.X1:0.#} {q.Secao} A={q.A:0.#}")))}); " +
             $"contornos por trecho {r.ContornosTrechos.Count}; PP por trecho {r.PPPorTrecho} ({string.Join(" / ", r.PPTrechos.Select(q => Inv($"{q:0.###}")))} kN/m)");
        Checar(secCad == secNucleo && secCad > 0, $"{rot}: seções do modelo (layer {DesenhoAnaliseViga.LSecao}) no CAD = núcleo ({secCad} × {secNucleo})");
        if (fam == FamT) Checar(r.ContornosTrechos.Count == 5, $"{rot}: terça com 5 seções no modelo (ponta, transição, vão, transição, ponta): {r.ContornosTrechos.Count}");
        var textos = TextosDaAnalise(db, id);
        Checar(textos.Any(s => s.Contains("flechas da protensão")), $"{rot}: δ com a protensão («δ (mm) — flechas da protensão»)");
        Checar(textos.Any(s => s.Contains("no ato (P0 + PP)")), $"{rot}: legenda da flecha no ato");
        var tabs = TabelasDaAnalise(db, id);
        var tv = tabs.FirstOrDefault(x => x.Titulo.Contains(TabelasAnaliseViga.TViga));
        int ppLinhas = tv.Linhas?.Count(l => l.Length > 0 && l[0].StartsWith("PP,viga ", StringComparison.Ordinal)) ?? 0;
        Nota($"{rot}: tabelas {string.Join(", ", tabs.Select(x => x.Titulo))}; {TabelasAnaliseViga.TViga}: {string.Join(" | ", tv.Linhas?.Select(l => string.Join(" ", l)) ?? new string[0])}");
        if (r.PPPorTrecho) Checar(ppLinhas == r.Trechos.Count, $"{rot}: {TabelasAnaliseViga.TViga} com o PP por trecho ({ppLinhas} linha(s) \"PP,viga A…\" × {r.Trechos.Count} trechos)");
        else Checar(ppLinhas == 0 && tv.Linhas != null && tv.Linhas.Any(l => l[0] == "PP,viga"), $"{rot}: seção constante — {TabelasAnaliseViga.TViga} com o PP,viga único");
        if (fam == FamT) Checar(r.PPPorTrecho, $"{rot}: a terça (seção variável) tem PP por trecho");
        Checar(textos.Any(s => s.StartsWith("PP,viga", StringComparison.Ordinal)), $"{rot}: linha do PP no modelo de análise");
        // viga armada pelo cálculo, abaixo da análise (bloco com a id)
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var blocos = ComandosAnaliseViga.Entidades(db, id).Select(q => tr.GetObject(q, OpenMode.ForRead)).OfType<BlockReference>().Where(b => !(b is Table)).ToList();
            Checar(blocos.Count == 1, $"{rot}: viga armada desenhada ({blocos.Count} bloco(s): {string.Join(", ", blocos.Select(b => ((BlockTableRecord)tr.GetObject(b.BlockTableRecord, OpenMode.ForRead)).Name))})");
            var ext = Extensao(tr, ComandosAnaliseViga.Entidades(db, id));
            if (ext != null)
            {
                Regioes.Add(("analise_" + fam, ext.Value.MinPoint, ext.Value.MaxPoint));
                _proximoX = ext.Value.MaxPoint.X * _cpu + 800;
            }
            tr.Commit();
        }
        // ARMVIGAANALISE de novo (lê as tabelas e redesenha no lugar): mesma entrada, mesmas entidades
        int n0 = ComandosAnaliseViga.Entidades(db, id).Count;
        var erros = new List<string>();
        var lida = ComandosAnaliseViga.EntradaDaAnalise(db, cfg, id, erros);
        Checar(erros.Count == 0 && Math.Abs(lida.VigaCP - ent.VigaCP) < 1e-3 && Math.Abs(lida.LajeSC.Linear - ent.LajeSC.Linear) < 1e-2,
            $"{rot}: tabelas relidas sem erro (CP viga {lida.VigaCP:0.###} × {ent.VigaCP:0.###}; SC laje {lida.LajeSC.Linear:0.###} × {ent.LajeSC.Linear:0.###})" +
            (erros.Count > 0 ? " — " + string.Join("; ", erros) : ""));
        ComandosAnaliseViga.Recalcular(ed, db, cfg, id);
        int n1 = ComandosAnaliseViga.Entidades(db, id).Count;
        Checar(n1 == n0 && SecoesDaAnalise(db, id) == secCad, $"{rot}: recálculo pelas tabelas redesenha no lugar ({n0} → {n1} entidades)");
    }

    /// <summary>A viga lida de volta (paleta "Viga", hospedeiro e o pedido "ler") tem a forma e os parâmetros da seção gravados.</summary>
    private static void LerDeVolta(Database db, ValorJson lista, string fam, string bloco, ValoresTemplate gravados, string tipo, string idA = null)
    {
        string rot = $"leitura {tipo} {fam}" + (bloco != null ? $" ({bloco})" : "");
        if (gravados == null) { Checar(false, rot + ": valores gravados não encontrados"); return; }
        // paleta "Viga": a leitura da seleção (VigaDoObjeto) e as propriedades da grade
        if (bloco != null)
        {
            ObjectId ins;
            using (var tr = db.TransactionManager.StartTransaction()) { ins = Insercao(tr, db, bloco); tr.Commit(); }
            var pal = ComandosAnaliseViga.VigaDoObjeto(db, ins);
            var vp = pal?.Valores;
            Checar(vp != null && vp["SecaoForma"] == gravados["SecaoForma"] && MesmosParametros(vp["SecaoParametros"], gravados["SecaoParametros"]),
                $"{rot}: paleta Viga lê a forma \"{vp?["SecaoForma"]}\" e os parâmetros \"{vp?["SecaoParametros"]}\"");
            if (vp != null)
            {
                var grade = new ParametrosEditaveis(new TemplateVigaPreMoldada(), vp);
                var pd = TypeDescriptor.GetProperties(grade).Find("SecaoParametros", false);
                Checar(pd != null && Convert.ToString(pd.GetValue(grade)) == vp["SecaoParametros"], $"{rot}: grade da paleta com SecaoParametros = \"{pd?.GetValue(grade)}\"");
            }
        }
        // hospedeiro + pedido "ler" da janela
        string id = idA;
        if (id == null) foreach (var it in lista.Itens) if (it["origem"].Texto == "detalhamento " + bloco) id = it["id"].Texto;
        if (id == null) { Checar(false, rot + ": viga não está na lista da janela"); return; }
        var r = Servico("ler", o => o.Definir("idViga", id));
        if (!r["ok"].Booleano) { Checar(false, $"{rot}: ler — {r["erro"]?.Texto}"); return; }
        var viga = r["viga"];
        string forma = viga["forma"].Texto;
        var secao = viga["secao"].Campos.ToDictionary(kv => kv.Key, kv => kv.Value.Numero);
        var esperado = Par(gravados["SecaoParametros"]);
        Checar(forma == fam, $"{rot}: janela (ler) com a forma \"{forma}\" (esperada \"{fam}\")");
        Checar(secao.Count == esperado.Count && esperado.All(kv => secao.TryGetValue(kv.Key, out var w) && Math.Abs(w - kv.Value) < 1e-6),
            $"{rot}: janela (ler) com os parâmetros da seção {{{string.Join(";", secao.Select(kv => Inv($"{kv.Key}={kv.Value}")))}}} × gravados \"{gravados["SecaoParametros"]}\"");
        // o cálculo da viga lida mantém a seção (sem cair nos padrões do gerador)
        try
        {
            var c = CalculoJanelaViga.Rodar(ContratoJanelaViga.DeJson(viga), new HospedeiroCad(null).Configuracao);
            // H do polígono gravado (o "H" guardado no bloco pode ser o padrão do template: a seção poligonal manda)
            string hPoli = DEB.Core.Fmt.N(TemplateVigaPreMoldada.SecaoDaViga(gravados).H, "0.#");
            Checar(MesmosParametros(c.Dados.Valores["SecaoParametros"], gravados["SecaoParametros"]) && c.Dados.Valores["H"] == hPoli,
                $"{rot}: cálculo da viga lida com a mesma seção (\"{c.Dados.Valores["SecaoParametros"]}\", H {c.Dados.Valores["H"]} × {hPoli} do polígono)");
        }
        catch (Exception ex) { Checar(false, $"{rot}: cálculo da viga lida — {ex.Message}"); }
    }

    // ------------------------------------------------------------------ passos encadeados

    /// <summary>Depois da aplicação da I: redesenho no lugar e a leitura de volta da seção nova; aplica na análise da I (cordoalhas).</summary>
    [Rt.CommandMethod("ARMTESTEVP2")]
    public void Passo2() => Comandos.Executar("ARMTESTEVP2", (doc, ed, db, cfg) =>
    {
        if (!Primeira("2")) return;
        int antes = (int)(AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEVP.aplicadas") ?? 0);
        Checar(ComandosJanelaViga.Aplicadas == antes + 1, $"aplicar I: ARMVIGAJANELAAPLICAR rodou ({ComandosJanelaViga.Aplicadas - antes})");
        var lista = new HospedeiroCad(null).Listar(new List<string>());
        var nova = lista.Where(q => q.Id.StartsWith("b:") && q.Nome == "V20").ToList();
        Checar(nova.Count == 1, $"aplicar I: um detalhamento V20 no desenho ({nova.Count})");
        if (nova.Count == 1)
        {
            var v = nova[0].Valores;
            Checar(Par(v["SecaoParametros"]).TryGetValue("h", out var h) && Math.Abs(h - 150) < 1e-6 && v["H"] == "150",
                $"aplicar I: bloco com a seção nova (\"{v["SecaoParametros"]}\", H {v["H"]})");
            using var tr = db.TransactionManager.StartTransaction();
            var br = (BlockReference)tr.GetObject(ComandosJanelaViga.ObjetoDoHandle(db, nova[0].Id.Substring(2)), OpenMode.ForRead);
            var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
            var g = ValoresNoBloco.Ler(tr, btr);
            var o = br.Position - g.Value.Deslocamento;
            Checar(o.DistanceTo(_origemI) < 1e-6, $"aplicar I: redesenhado no lugar (origem {PtTexto(o)} × {PtTexto(_origemI)})");
            Blocos[FamI] = btr.Name;
            var t = new TemplateVigaPreMoldada();
            CompararRA(tr, db, cfg, btr.Name, t.Gerar(v, cfg), "aplicar I");
            var sob = Sobrepostos(tr, btr);
            Checar(sob.Count == 0, $"aplicar I: textos sobrepostos no CAD: {sob.Count}" + (sob.Count > 0 ? " — " + string.Join("; ", sob.Take(8)) : ""));
            var ext = Extensao(tr, new[] { br.ObjectId });
            if (ext != null) Regioes.Add(("detalhamento_I_aplicada", ext.Value.MinPoint, ext.Value.MaxPoint));
            tr.Commit();
            // a viga redesenhada lida de volta pela janela: a altura nova continua
            var ini = Servico("listar");
            LerDeVolta(db, ini["vigas"], FamI, btr.Name, v, "detalhamento depois de aplicar");
        }
        // aplicação na análise da I: o número de cordoalhas (2ª fiada 4 → 2)
        var lst = Servico("listar");
        var viga = VigaDaLista(lst["vigas"], it => it["id"].Texto == "a:" + Analises[FamI]);
        if (viga == null) { Checar(false, "aplicar análise I: a análise não está na lista"); Gravar("passo 2"); return; }
        viga["valores"].Definir("Cordoalhas", "2|4|12.7|0|0|14;3|2|12.7|200|200|14");
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEVP.aplicadas", ComandosJanelaViga.Aplicadas);
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEVP.origemA", ComandosAnaliseViga.LerRegistro(db, Analises[FamI])?.Origem);
        var ra = Servico("aplicar", o => o.Definir("viga", viga));
        Checar(ra["ok"].Booleano, $"aplicar análise I (cordoalhas) pelo serviço: {ra["mensagem"]?.Texto ?? ra["erro"]?.Texto}");
        Gravar("passo 2");
        Fila(doc, "_ARMTESTEVP3 ");
    }, suspender: false);

    /// <summary>Confere a análise refeita; marca o UNDO e aplica uma viga nova (terça) num ponto dado pelo roteiro.</summary>
    [Rt.CommandMethod("ARMTESTEVP3")]
    public void Passo3() => Comandos.Executar("ARMTESTEVP3", (doc, ed, db, cfg) =>
    {
        if (!Primeira("3")) return;
        int antes = (int)(AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEVP.aplicadas") ?? 0);
        var reg = ComandosAnaliseViga.LerRegistro(db, Analises[FamI]);
        var o0 = AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEVP.origemA") as Point3d?;
        Checar(ComandosJanelaViga.Aplicadas == antes + 1 && reg?.Valores["Cordoalhas"] == "2|4|12.7|0|0|14;3|2|12.7|200|200|14",
            $"aplicar análise I: registro com as cordoalhas novas ({reg?.Valores["Cordoalhas"]})");
        Checar(reg != null && o0 != null && reg.Value.Origem.DistanceTo(o0.Value) < 1e-6 && SecoesDaAnalise(db, Analises[FamI]) > 0,
            "aplicar análise I: análise refeita no mesmo lugar, com as seções do polígono");
        var textos = TextosDaAnalise(db, Analises[FamI]);
        Checar(textos.Any(s => s.Contains("flechas da protensão")), "aplicar análise I: δ da protensão depois de aplicar");
        // viga nova no ponto (o roteiro responde ao pedido do ponto)
        _detAntesNova = new HospedeiroCad(null).Listar(new List<string>()).Count(q => q.Id.StartsWith("b:"));
        _pontoNova = Pt(Math.Round(_proximoX + 500), 0);
        var viga = ContratoJanelaViga.ParaJson(Exemplo(FamT, "NT1"));
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEVP.aplicadas", ComandosJanelaViga.Aplicadas);
        Fila(doc, "_.UNDO _M\n");
        var ra = Servico("aplicar", o => o.Definir("viga", viga));
        Checar(ra["ok"].Booleano && (ra["mensagem"]?.Texto ?? "").Contains("ponto"), $"viga nova (terça NT1) pelo serviço: {ra["mensagem"]?.Texto ?? ra["erro"]?.Texto}");
        Fila(doc, PtTexto(_pontoNova) + "\n");
        Gravar("passo 3");
        Fila(doc, "_ARMTESTEVP4 ");
    }, suspender: false);

    private static (DadosVigaJanela D, ObjectId Ref, Point3d Origem)? Nova(Database db)
    {
        var d = new HospedeiroCad(null).Listar(new List<string>()).FirstOrDefault(q => q.Id.StartsWith("b:") && q.Nome == "NT1");
        if (d == null) return null;
        using var tr = db.TransactionManager.StartTransaction();
        var id = ComandosJanelaViga.ObjetoDoHandle(db, d.Id.Substring(2));
        var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
        var g = ValoresNoBloco.Ler(tr, (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead));
        var o = br.Position - g.Value.Deslocamento;
        tr.Commit();
        return (d, id, o);
    }

    /// <summary>Viga nova no ponto; desfaz (UNDO até a marca).</summary>
    [Rt.CommandMethod("ARMTESTEVP4")]
    public void Passo4() => Comandos.Executar("ARMTESTEVP4", (doc, ed, db, cfg) =>
    {
        if (!Primeira("4")) return;
        int antes = (int)(AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEVP.aplicadas") ?? 0);
        var n = Nova(db);
        Checar(ComandosJanelaViga.Aplicadas == antes + 1 && n != null, $"viga nova: ARMVIGAJANELAAPLICAR rodou e o detalhamento NT1 entrou ({(n != null ? "sim" : "não")})");
        if (n != null)
        {
            Checar(n.Value.Origem.DistanceTo(_pontoNova) < 1e-6, $"viga nova: no ponto dado pelo roteiro ({PtTexto(n.Value.Origem)} × {PtTexto(_pontoNova)})");
            Checar(n.Value.D.Forma == FamT && n.Value.D.Valores["SecaoForma"] == TemplateVigaPreMoldada.SecaoTerca && n.Value.D.Valores["CobAlternativa"] == "Sim",
                $"viga nova: forma {n.Value.D.Forma}, seção \"{n.Value.D.Valores["SecaoParametros"]}\", cobrimento alternativo {n.Value.D.Valores["CobAlternativa"]}");
            using var tr = db.TransactionManager.StartTransaction();
            var btr = (BlockTableRecord)tr.GetObject(((BlockReference)tr.GetObject(n.Value.Ref, OpenMode.ForRead)).BlockTableRecord, OpenMode.ForRead);
            var c = Contagem(tr, btr);
            Checar(N(c, "barra") > 0, $"viga nova: barras do plugin no bloco ({N(c, "barra")})");
            var sob = Sobrepostos(tr, btr);
            Checar(sob.Count == 0, $"viga nova: textos sobrepostos no CAD: {sob.Count}" + (sob.Count > 0 ? " — " + string.Join("; ", sob.Take(8)) : ""));
            var ext = Extensao(tr, new[] { n.Value.Ref });
            if (ext != null) Regioes.Add(("detalhamento_nova_terca", ext.Value.MinPoint, ext.Value.MaxPoint));
            tr.Commit();
        }
        Gravar("passo 4");
        Fila(doc, "_.UNDO _B\n");
        Fila(doc, "_ARMTESTEVP5 ");
    }, suspender: false);

    /// <summary>Depois do UNDO: a viga nova saiu e o resto continua legível; reaplica.</summary>
    [Rt.CommandMethod("ARMTESTEVP5")]
    public void Passo5() => Comandos.Executar("ARMTESTEVP5", (doc, ed, db, cfg) =>
    {
        if (!Primeira("5")) return;
        List<DadosVigaJanela> l = null;
        try { l = new HospedeiroCad(null).Listar(new List<string>()); } catch (Exception ex) { Checar(false, "UNDO: listar — " + ex.Message); }
        int det = l?.Count(q => q.Id.StartsWith("b:")) ?? -1;
        Checar(l != null && Nova(db) == null && det == _detAntesNova, $"UNDO: a viga nova saiu ({det} detalhamento(s) × {_detAntesNova} antes)");
        Checar(l != null && l.Count(q => q.Id.StartsWith("a:")) == 3, $"UNDO: as 3 análises continuam ({l?.Count(q => q.Id.StartsWith("a:"))})");
        // reaplica a mesma viga (o serviço reaproveita o cálculo)
        var viga = ContratoJanelaViga.ParaJson(Exemplo(FamT, "NT1"));
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEVP.aplicadas", ComandosJanelaViga.Aplicadas);
        Servico("listar");
        var ra = Servico("aplicar", o => o.Definir("viga", viga));
        Checar(ra["ok"].Booleano, $"reaplicar a viga nova: {ra["mensagem"]?.Texto ?? ra["erro"]?.Texto}");
        Fila(doc, PtTexto(_pontoNova) + "\n");
        Gravar("passo 5");
        Fila(doc, "_ARMTESTEVP6 ");
    }, suspender: false);

    /// <summary>Viga reaplicada; RA, REGEN e QSAVE.</summary>
    [Rt.CommandMethod("ARMTESTEVP6")]
    public void Passo6() => Comandos.Executar("ARMTESTEVP6", (doc, ed, db, cfg) =>
    {
        if (!Primeira("6")) return;
        int antes = (int)(AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEVP.aplicadas") ?? 0);
        var n = Nova(db);
        Checar(ComandosJanelaViga.Aplicadas == antes + 1 && n != null && n.Value.Origem.DistanceTo(_pontoNova) < 1e-6, "reaplicar: viga nova de volta no ponto, sem erro");
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEVP.salvo", File.Exists(db.Filename) ? File.GetLastWriteTime(db.Filename) : DateTime.MinValue);
        Gravar("passo 6");
        Fila(doc, "ARMRAATUALIZAR\n");
        Fila(doc, "REGEN\n");
        Fila(doc, "_.QSAVE\n");
        Fila(doc, "_ARMTESTEVP7 ");
    }, suspender: false);

    /// <summary>Confere a RA depois do ARMRAATUALIZAR/REGEN e o QSAVE; entra no REFEDIT do bloco da I.</summary>
    [Rt.CommandMethod("ARMTESTEVP7")]
    public void Passo7() => Comandos.Executar("ARMTESTEVP7", (doc, ed, db, cfg) =>
    {
        if (!Primeira("7")) return;
        var salvo = AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEVP.salvo") as DateTime? ?? DateTime.MinValue;
        Checar(File.Exists(db.Filename) && File.GetLastWriteTime(db.Filename) > salvo, $"QSAVE gravou {db.Filename}");
        ConferirBlocos(db, cfg, "depois de ARMRAATUALIZAR/REGEN/QSAVE");
        Gravar("passo 7");
        Fila(doc, "_ARMTESTEVPJAN ");
    }, suspender: false);

    /// <summary>Os 3 detalhamentos (e a viga nova): valores no bloco, barras do plugin e RA = núcleo.</summary>
    private static void ConferirBlocos(Database db, ConfiguracaoArmadura cfg, string quando)
    {
        var t = new TemplateVigaPreMoldada();
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var kv in Blocos)
        {
            var def = Definicao(tr, db, kv.Value);
            var g = def == null ? null : ValoresNoBloco.Ler(tr, def);
            Checar(g != null, $"{quando}: {kv.Key} ({kv.Value}) com os valores no bloco");
            if (g == null) continue;
            var c = Contagem(tr, def);
            var nucleo = t.Gerar(g.Value.Valores, cfg);
            Checar(N(c, "barra") == nucleo.Barras.Count, $"{quando}: {kv.Key} com as barras do plugin ({N(c, "barra")} × {nucleo.Barras.Count})");
            CompararRA(tr, db, cfg, kv.Value, nucleo, $"{quando}: {kv.Key}");
        }
        tr.Commit();
    }

    /// <summary>Dentro do REFEDIT: o bloco em edição é reconhecido e as barras dele continuam do plugin.</summary>
    [Rt.CommandMethod("ARMTESTEVPREF")]
    public void PassoRefedit() => Comandos.Executar("ARMTESTEVPREF", (doc, ed, db, cfg) =>
    {
        if (!Primeira("ref")) return;
        using var tr = db.TransactionManager.StartTransaction();
        var modo = EdicaoDeBloco.Detectar(doc, tr);
        Checar(modo != null && modo.Identificado && modo.Bloco == Blocos[FamI],
            $"REFEDIT: bloco em edição reconhecido ({modo?.Descricao ?? "nenhum"}; conteúdo em edição {modo?.Conteudo.Count})");
        int barras = modo?.Conteudo.Count(id => tr.GetObject(id, OpenMode.ForRead) is Polyline pl && XDataCad.LerBarra(pl) != null) ?? 0;
        Checar(barras > 0, $"REFEDIT: barras do plugin nas cópias em edição ({barras}); REFEDITNAME = '{CadApp.GetSystemVariable("REFEDITNAME")}'");
        tr.Commit();
        Gravar("refedit");
    }, suspender: true);

    [Rt.CommandMethod("ARMTESTEVPREF2")]
    public void PassoRefedit2() => Comandos.Executar("ARMTESTEVPREF2", (doc, ed, db, cfg) =>
    {
        if (!Primeira("ref2")) return;
        Checar(true, $"REFEDIT: REGEN dentro do REFEDIT sem erro (REFEDITNAME = '{CadApp.GetSystemVariable("REFEDITNAME")}')");
        Gravar("refedit regen");
    }, suspender: true);

    [Rt.CommandMethod("ARMTESTEVPREF3")]
    public void PassoRefedit3() => Comandos.Executar("ARMTESTEVPREF3", (doc, ed, db, cfg) =>
    {
        if (!Primeira("ref3")) return;
        Checar(true, "REFEDIT: ARMRAATUALIZAR dentro do REFEDIT sem erro");
        Gravar("refedit ra");
    }, suspender: true);

    /// <summary>Depois do REFCLOSE: tudo continua; entra no BEDIT do bloco da I.</summary>
    [Rt.CommandMethod("ARMTESTEVP8")]
    public void Passo8() => Comandos.Executar("ARMTESTEVP8", (doc, ed, db, cfg) =>
    {
        if (!Primeira("8")) return;
        Checar(Convert.ToString(CadApp.GetSystemVariable("REFEDITNAME")) == "", "REFCLOSE: fora do REFEDIT");
        ConferirBlocos(db, cfg, "depois do REFEDIT");
        Gravar("passo 8");
        Fila(doc, $"_-BEDIT\n{Blocos[FamI]}\n");
        Fila(doc, "REGEN\n");
        Fila(doc, "_ARMTESTEVPBED ");
        Fila(doc, "_BSAVE\n");
        Fila(doc, "_BCLOSE\n");
        Fila(doc, "_ARMTESTEVP9 ");
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTEVPBED")]
    public void PassoBedit() => Comandos.Executar("ARMTESTEVPBED", (doc, ed, db, cfg) =>
    {
        if (!Primeira("bed")) return;
        using var tr = db.TransactionManager.StartTransaction();
        var modo = EdicaoDeBloco.Detectar(doc, tr);
        Checar(modo != null && modo.Identificado, $"BEDIT: bloco em edição reconhecido ({modo?.Descricao ?? "nenhum"}; BLOCKEDITOR = {CadApp.GetSystemVariable("BLOCKEDITOR")})");
        tr.Commit();
        Gravar("bedit");
    }, suspender: true);

    /// <summary>Depois do BCLOSE: tudo continua; abre a janela WebView2 com as capturas.</summary>
    [Rt.CommandMethod("ARMTESTEVP9")]
    public void Passo9() => Comandos.Executar("ARMTESTEVP9", (doc, ed, db, cfg) =>
    {
        if (!Primeira("9")) return;
        Checar(Convert.ToInt32(CadApp.GetSystemVariable("BLOCKEDITOR")) == 0, "BCLOSE: fora do editor de bloco");
        ConferirBlocos(db, cfg, "depois do BEDIT");
        Gravar("passo 9");
        Fila(doc, "_ARMTESTEVPFIM ");
    }, suspender: false);

    /// <summary>A janela WebView2 com as capturas (antes do REFEDIT/BEDIT: as imagens ficam mesmo se o CAD cair depois).</summary>
    [Rt.CommandMethod("ARMTESTEVPJAN")]
    public void PassoJanela() => Comandos.Executar("ARMTESTEVPJAN", (doc, ed, db, cfg) =>
    {
        if (!Primeira("jan")) return;
        var lst = Servico("listar");
        int K(Func<ValorJson, bool> f) => IndiceNaLista(lst["vigas"], f) + 1;
        int iI = K(it => it["origem"].Texto == "detalhamento " + Blocos[FamI]), iU = K(it => it["origem"].Texto == "detalhamento " + Blocos[FamU]),
            iT = K(it => it["origem"].Texto == "detalhamento " + Blocos[FamT]), iAT = K(it => it["id"].Texto == "a:" + Analises[FamT]),
            iAI = K(it => it["id"].Texto == "a:" + Analises[FamI]);
        string acoes = $"cap=lista;viga={iI};cap=I;3d;cap=I_3d;2d;viga={iU};cap=U;3d;cap=U_3d;2d;viga={iT};cap=T;3d;cap=T_3d;2d;viga={iAI};cap=analise_I;viga={iAT};cap=analise_T;cmd=ARMTESTEVPIMG";
        Environment.SetEnvironmentVariable("ARM_JANELA_ACOES", acoes);
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ARM_JANELA_CAPTURA")))
            Environment.SetEnvironmentVariable("ARM_JANELA_CAPTURA", Pasta());
        Nota("janela: " + acoes);
        Gravar("janela");
        try { DEB.Cad.Janela.JanelaViga.Abrir(); }
        catch (Exception ex) { Checar(false, "janela WebView2: " + ex.Message); Fila(doc, "_ARMTESTEVPIMG "); }
    }, suspender: false);

    private static string Pasta()
    {
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        return string.IsNullOrEmpty(saida) ? Log.PastaLogs : Path.GetDirectoryName(saida);
    }

    /// <summary>Capturas da janela e o PNG de cada família; depois o REFEDIT do bloco da I.</summary>
    [Rt.CommandMethod("ARMTESTEVPIMG")]
    public void Imagens() => Comandos.Executar("ARMTESTEVPIMG", (doc, ed, db, cfg) =>
    {
        if (!Primeira("img")) return;
        string pasta = Environment.GetEnvironmentVariable("ARM_JANELA_CAPTURA") ?? Pasta();
        foreach (var nome in new[] { "lista", "I", "I_3d", "U", "U_3d", "T", "T_3d", "analise_I", "analise_T" })
        {
            string arq = Path.Combine(pasta, "janela_viga_" + nome + ".png");
            Checar(File.Exists(arq) && new FileInfo(arq).Length > 20000, $"captura da janela: {Path.GetFileName(arq)} ({(File.Exists(arq) ? new FileInfo(arq).Length : 0)} bytes)");
        }
        Gravar("imagens");
        // imagens: cada região (detalhamentos e análises) e o desenho todo; o PNGOUT só sem diálogo (FILEDIA = 0, devolvido no fim)
        object filedia = CadApp.GetSystemVariable("FILEDIA");
        CadApp.SetSystemVariable("FILEDIA", 0);
        foreach (var (nome, a, b) in Regioes)
        {
            string png = Path.Combine(Pasta(), "vigapoligonal_" + nome + ".png");
            try { File.Delete(png); } catch (Exception) { }
            double m = 0.03 * Math.Max(b.X - a.X, b.Y - a.Y);
            Fila(doc, $"_.ZOOM _W {PtTexto(new Point3d(a.X - m, a.Y - m, 0))} {PtTexto(new Point3d(b.X + m, b.Y + m, 0))}\n");
            Fila(doc, $"_.PNGOUT {png}\n\n");
        }
        string todo = Path.Combine(Pasta(), "vigapoligonal_desenho.png");
        try { File.Delete(todo); } catch (Exception) { }
        Fila(doc, "_.ZOOM _E\n");
        Fila(doc, $"_.PNGOUT {todo}\n\n");
        Fila(doc, $"FILEDIA {Convert.ToInt32(filedia ?? 1)}\n");
        string h;
        using (var tr = db.TransactionManager.StartTransaction()) { h = XDataCad.Hex(Insercao(tr, db, Blocos[FamI])); tr.Commit(); }
        // _O explícito: o bloco tem blocos dentro e o padrão do nível é <Next> (com Enter o REFEDIT fica no laço)
        Fila(doc, $"_-REFEDIT (handent \"{h}\")\n_O\n_All\n_N\n");
        Fila(doc, "_ARMTESTEVPREF ");
        Fila(doc, "REGEN\n");
        Fila(doc, "_ARMTESTEVPREF2 ");
        Fila(doc, "ARMRAATUALIZAR\n");
        Fila(doc, "_ARMTESTEVPREF3 ");
        Fila(doc, "_REFCLOSE\n_S\n");
        Fila(doc, "_ARMTESTEVP8 ");
    }, suspender: false);

    /// <summary>Erros no log, config.json devolvido, QSAVE, imagem final e fim.</summary>
    [Rt.CommandMethod("ARMTESTEVPFIM")]
    public void Fim() => Comandos.Executar("ARMTESTEVPFIM", (doc, ed, db, cfg) =>
    {
        if (!Primeira("fim")) return;
        // erros no log desde o início do teste (o log é o mesmo do CAD do usuário: conferir o contexto)
        try
        {
            var erros = new List<string>();
            using (var fs = new FileStream(Log.ArquivoHoje, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8))
            {
                string linha;
                while ((linha = sr.ReadLine()) != null)
                {
                    if (linha.Length < 12 || !TimeSpan.TryParse(linha.Substring(0, 12), System.Globalization.CultureInfo.InvariantCulture, out var hora)) continue;
                    if (hora < _inicio.TimeOfDay.Subtract(TimeSpan.FromSeconds(1))) continue;
                    if (linha.Contains("[ERRO]")) erros.Add(linha.Length > 300 ? linha.Substring(0, 300) : linha);
                }
            }
            Checar(erros.Count == 0, $"log: {erros.Count} erro(s) desde {_inicio:HH:mm:ss}");
            foreach (var e in erros.Take(15)) Nota(e);
        }
        catch (Exception ex) { Checar(false, "log: " + ex.Message); }
        // config.json do usuário
        try
        {
            string agora = File.Exists(Plugin.CaminhoConfig) ? File.ReadAllText(Plugin.CaminhoConfig, Encoding.UTF8) : null;
            if (_configGuardado != null && agora != _configGuardado)
            {
                Nota("config.json mudou durante o teste: devolvido");
                File.WriteAllText(Plugin.CaminhoConfig, _configGuardado, new UTF8Encoding(false));
            }
            Checar(_configGuardado == null || File.ReadAllText(Plugin.CaminhoConfig, Encoding.UTF8) == _configGuardado, "config.json do usuário igual ao do início");
        }
        catch (Exception ex) { Checar(false, "config.json: " + ex.Message); }
        Gravar("fim");
        Log.Info($"autoteste: ARMTESTEVIGAPOLIGONAL fim ({_ok} ok, {_falhas} falha(s))");
        Fila(doc, "_.QSAVE\n");
        object filedia = CadApp.GetSystemVariable("FILEDIA");
        CadApp.SetSystemVariable("FILEDIA", 0);
        string todo = Path.Combine(Pasta(), "vigapoligonal_desenho_final.png");
        try { File.Delete(todo); } catch (Exception) { }
        Fila(doc, "_.ZOOM _E\n");
        Fila(doc, $"_.PNGOUT {todo}\n\n");
        Fila(doc, $"FILEDIA {Convert.ToInt32(filedia ?? 1)}\n");
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA"))) Fila(doc, "ARMTESTEFIM\n");
    }, suspender: false);
}
