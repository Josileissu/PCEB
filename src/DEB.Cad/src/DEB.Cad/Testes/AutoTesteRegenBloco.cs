using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Cad.Barra;
using DEB.Cad.Infra;
using DEB.Cad.Relacao;
using DEB.Core.Modelo;
using DEB.Core.Persistencia;

[assembly: Rt.CommandClass(typeof(DEB.Cad.Testes.AutoTesteRegenBloco))]

namespace DEB.Cad.Testes;

/// <summary>
/// Atualização da RA dentro do editor de bloco e do REFEDIT (2026-11-27) e linhas de chamada editadas à mão.
/// ARMTESTERBPREP monta: barra solta F (com indicação), detalhamento RB_TESTE (2 barras, 2 inserções), RA geral e RA
/// parcial do RB_TESTE (fora do bloco). ARMTESTERBSUJAR estraga números e células; o roteiro .scr entra no BEDIT ou no
/// REFEDIT, dá REGEN e ARMTESTERBCONF confere que só o bloco em edição foi atualizado. ARMTESTERBINFO só registra o estado.
/// Relatório: %AppData%\PCEB\DEB.Cad\logs\autoteste_regenbloco.txt.
/// </summary>
public sealed class AutoTesteRegenBloco
{
    private static readonly Dictionary<string, string> H = new Dictionary<string, string>();
    private static readonly StringBuilder Rel = new StringBuilder();
    private static int _ok, _falhas;
    internal const string NomeBloco = "RB_TESTE";

    private static string Arquivo => Path.Combine(Log.PastaLogs, "autoteste_regenbloco.txt");

    private static void Checar(bool cond, string descricao)
    {
        if (cond) _ok++; else _falhas++;
        Rel.AppendLine((cond ? "[OK]    " : "[FALHA] ") + descricao);
    }

    private static void Gravar()
    {
        Directory.CreateDirectory(Log.PastaLogs);
        File.WriteAllText(Arquivo, $"Autoteste RA no bloco em edição {DateTime.Now:yyyy-MM-dd HH:mm:ss} — {_ok} ok, {_falhas} falha(s)\r\n" + Rel, Encoding.UTF8);
    }

    private static ObjectId Id(Database db, string h) => XDataCad.IdDoHandle(db, h);

    [Rt.CommandMethod("ARMTESTERBPREP")]
    public void Preparar() => Comandos.Executar("ARMTESTERBPREP", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0; H.Clear();
        if (_infoCarregador != null) Rel.AppendLine(_infoCarregador);
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            Polyline Nova(string nome, double bitola, int qtd, double x0, double y0, double x1, double y1)
            {
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                pl.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(x1, y1), 0, 0, 0);
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = bitola, Quantidade = qtd, Aco = "CA-50" }, cfg);
                H[nome] = XDataCad.Hex(pl.ObjectId);
                return pl;
            }
            var f = Nova("F", 10, 3, 12000, -5000, 12300, -5000);
            // indicação na barra solta: a linha de chamada vai ser editada à mão
            var ind = new DadosFaixa { Tipo = TipoFaixa.Indicacao, Referencias = { (12150, -5000) }, Escala = cfg.EscalaFaixa };
            H["IND"] = XDataCad.Hex(ServicoFaixa.Criar(tr, f, ind, new Point3d(12100, -4900, 0), cfg, true));
            var b1 = Nova("B1", 12.5, 2, 13000, -5000, 13300, -5000);
            var b2 = Nova("B2", 8, 4, 13000, -5100, 13250, -5100);
            // o detalhamento leva as barras e as partes delas (descrição, cotas)
            var ids = new List<ObjectId> { b1.ObjectId, b2.ObjectId };
            foreach (var b in new[] { b1, b2 })
            {
                var d = XDataCad.LerBarra(b);
                if (!string.IsNullOrEmpty(d.HandleDescricao)) ids.Add(Id(db, d.HandleDescricao));
                ids.AddRange(d.Segmentos.Where(s => !string.IsNullOrEmpty(s.HandleCota)).Select(s => Id(db, s.HandleCota)));
            }
            var br = ServicoDetalhamento.Criar(db, tr, ids.Where(i => !i.IsNull).ToArray(), NomeBloco, new DadosDetalhamento());
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var br2 = new BlockReference(new Point3d(14000, -5000, 0), bt[NomeBloco]);
            br2.SetDatabaseDefaults(db);
            esp.AppendEntity(br2);
            tr.AddNewlyCreatedDBObject(br2, true);
            H["INS1"] = XDataCad.Hex(br);
            tr.Commit();
        }
        using (var tr = db.TransactionManager.StartTransaction())
        {
            H["RAG"] = XDataCad.Hex(ServicoRA.Inserir(db, tr, new Point3d(12000, -5300, 0), cfg));
            var parcial = ServicoRA.Inserir(db, tr, new Point3d(13000, -5300, 0), cfg, atualizar: false);
            ServicoRA.Associar(db, tr, parcial, new[] { NomeBloco }, cfg);
            H["RAP"] = XDataCad.Hex(parcial);
            // barras do bloco pelos handles de dentro da definição
            var btr = (BlockTableRecord)tr.GetObject(((BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead))[NomeBloco], OpenMode.ForRead);
            int k = 0;
            foreach (ObjectId id in btr)
                if (tr.GetObject(id, OpenMode.ForRead) is Polyline pl && XDataCad.LerBarra(pl) != null) H["BB" + (++k)] = XDataCad.Hex(id);
            tr.Commit();
        }
        Info("preparado");
        Gravar();
    }, suspender: true);

    /// <summary>
    /// Estraga o número da barra solta, das barras do bloco (na definição e, no BEDIT/REFEDIT, das cópias em edição, pelo GUID) e a 1ª
    /// célula de dados das duas tabelas.
    /// </summary>
    [Rt.CommandMethod("ARMTESTERBSUJAR")]
    public void Sujar() => Comandos.Executar("ARMTESTERBSUJAR", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var ids = H.Keys.Where(k => k == "F" || k.StartsWith("BB")).Select(k => Id(db, H[k])).ToList();
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
            foreach (ObjectId id in esp)
                if (!ids.Contains(id) && tr.GetObject(id, OpenMode.ForRead) is Polyline cp && XDataCad.LerBarra(cp) is DadosArmadura dc && _guids.Contains(dc.Id))
                    ids.Add(id);
            foreach (var id in ids)
            {
                var pl = (Polyline)tr.GetObject(id, OpenMode.ForWrite);
                var d = XDataCad.LerBarra(pl);
                d.Numero = 99;
                XDataCad.Gravar(pl, d);
            }
            foreach (var k in new[] { "RAG", "RAP" })
            {
                var t = (Table)tr.GetObject(Id(db, H[k]), OpenMode.ForWrite);
                t.Cells[2, 0].TextString = "SUJO";
            }
            tr.Commit();
        }
        Rel.AppendLine("        números e células estragados");
        Gravar();
    }, suspender: true);

    /// <summary>ARMTESTERBCONF: depois do REGEN no bloco em edição — bloco atualizado, resto intocado.</summary>
    [Rt.CommandMethod("ARMTESTERBCONF")]
    public void Conferir() => Comandos.Executar("ARMTESTERBCONF", (doc, ed, db, cfg) =>
    {
        Info("conferência");
        using (var tr = db.TransactionManager.StartTransaction())
        {
            int Num(string k) => XDataCad.LerBarra(tr.GetObject(Id(db, H[k]), OpenMode.ForRead)).Numero;
            string Cel(string k) => ((Table)tr.GetObject(Id(db, H[k]), OpenMode.ForRead)).Cells[2, 0].TextString;
            Checar(Num("F") == 99, $"barra solta não foi renumerada (N{Num("F")})");
            // as barras em edição: as do espaço atual com os GUIDs do bloco (cópias do BEDIT/REFEDIT) ou as da própria definição
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
            var nbb = esp.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<Polyline>()
                .Select(XDataCad.LerBarra).Where(d => d != null && _guids.Contains(d.Id)).Select(d => d.Numero).ToList();
            Checar(nbb.Count == 2 && nbb.All(n => n != 99 && n > 0), $"barras do bloco em edição renumeradas ({string.Join(", ", nbb.Select(n => "N" + n))})");
            Checar(Cel("RAG") == "SUJO", $"RA geral não foi tocada ({Cel("RAG")})");
            Checar(Cel("RAP") != "SUJO", $"RA parcial do bloco (fora dele) atualizada ({Cel("RAP")})");
            // o plugin instalado (carregador) não pode estar carregado junto: os comandos dele tratariam o desenho inteiro
            var carregadas = PluginsCarregados();
            Checar(carregadas.Count == 1, $"uma só cópia do plugin carregada ({string.Join("; ", carregadas)})");
            _rap = Celulas((Table)tr.GetObject(Id(db, H["RAP"]), OpenMode.ForRead));
            tr.Commit();
        }
        Gravar();
    }, suspender: true);

    private static HashSet<Guid> GuidsDoBloco(Transaction tr, Database db)
    {
        var btr = (BlockTableRecord)tr.GetObject(((BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead))[NomeBloco], OpenMode.ForRead);
        var r = new HashSet<Guid>();
        foreach (ObjectId id in btr)
            if (tr.GetObject(id, OpenMode.ForRead) is Polyline pl && XDataCad.LerBarra(pl) is DadosArmadura d) r.Add(d.Id);
        return r;
    }
    private static HashSet<Guid> _guids = new HashSet<Guid>();
    private static string _infoCarregador;
    private static string _rap;

    private static string Celulas(Table t)
    {
        var sb = new StringBuilder();
        for (int r = 0; r < t.Rows.Count; r++)
        {
            for (int c = 0; c < t.Columns.Count; c++) sb.Append(t.Cells[r, c].TextString).Append('|');
            sb.Append(" / ");
        }
        return sb.ToString();
    }

    [Rt.CommandMethod("ARMTESTERBGUIDS")]
    public void Guids() => Comandos.Executar("ARMTESTERBGUIDS", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction()) { _guids = GuidsDoBloco(tr, db); tr.Commit(); }
    }, suspender: true);

    /// <summary>ARMTESTERBFECHADO: depois de fechar a edição salvando — o bloco ficou com os números e com os mesmos GUIDs.</summary>
    [Rt.CommandMethod("ARMTESTERBFECHADO")]
    public void Fechado() => Comandos.Executar("ARMTESTERBFECHADO", (doc, ed, db, cfg) =>
    {
        Info("edição fechada");
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var g = GuidsDoBloco(tr, db);
            Checar(g.SetEquals(_guids) && g.Count == 2, $"as barras do bloco mantêm o GUID depois da edição ({g.Count(_guids.Contains)} de {g.Count})");
            var btr = (BlockTableRecord)tr.GetObject(((BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead))[NomeBloco], OpenMode.ForRead);
            var nums = btr.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<Polyline>()
                .Select(XDataCad.LerBarra).Where(d => d != null).Select(d => d.Numero).ToList();
            Checar(nums.Count == 2 && nums.All(n => n != 99 && n > 0), $"o bloco salvo ficou com os números ({string.Join(", ", nums.Select(n => "N" + n))})");
            tr.Commit();
        }
        Gravar();
    }, suspender: true);

    /// <summary>ARMTESTERBFORA: REGEN fora da edição volta a tratar o desenho inteiro.</summary>
    [Rt.CommandMethod("ARMTESTERBFORA")]
    public void Fora() => Comandos.Executar("ARMTESTERBFORA", (doc, ed, db, cfg) =>
    {
        Info("fora da edição");
        using (var tr = db.TransactionManager.StartTransaction())
        {
            int Num(string k) => XDataCad.LerBarra(tr.GetObject(Id(db, H[k]), OpenMode.ForRead)).Numero;
            string Cel(string k) => ((Table)tr.GetObject(Id(db, H[k]), OpenMode.ForRead)).Cells[2, 0].TextString;
            Checar(Num("F") != 99 && Cel("RAG") != "SUJO", $"REGEN fora da edição atualiza o desenho inteiro (F=N{Num("F")}, RA geral {Cel("RAG")})");
            var rap = Celulas((Table)tr.GetObject(Id(db, H["RAP"]), OpenMode.ForRead));
            Checar(_rap != null && rap == _rap, "RA parcial feita na edição = a feita fora dela (quantidades pelas inserções)" + (rap == _rap ? "" : $"\r\n          na edição: {_rap}\r\n          fora:      {rap}"));
            tr.Commit();
        }
        Gravar();
    }, suspender: true);

    // ---------- linhas de chamada editadas à mão ----------

    private static Line LinhaDaIndicacao(Transaction tr, Database db)
    {
        var f = ServicoFaixa.Ler((Entity)tr.GetObject(Id(db, H["IND"]), OpenMode.ForRead));
        return f.Partes.Select(h => Id(db, h)).Where(i => !i.IsNull && !i.IsErased)
            .Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<Line>().FirstOrDefault();
    }

    private static Point3d _ponta, _fimNoTexto;

    /// <summary>ARMTESTERBLINHA: arrasta pelos grips (API) a ponta da seta e a ponta junto ao texto da indicação da barra F.</summary>
    [Rt.CommandMethod("ARMTESTERBLINHA")]
    public void Linha() => Comandos.Executar("ARMTESTERBLINHA", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var ln = LinhaDaIndicacao(tr, db);
            if (ln == null) { Checar(false, "indicação sem linha de chamada"); tr.Commit(); Gravar(); return; }
            ln.UpgradeOpen();
            var grips = new Point3dCollection();
            ln.GetGripPoints(grips, new IntegerCollection(), new IntegerCollection());
            int Grip(Point3d p) { for (int i = 0; i < grips.Count; i++) if (grips[i].DistanceTo(p) < 1e-6) return i; return -1; }
            int gi = Grip(ln.StartPoint), gf = Grip(ln.EndPoint);
            Rel.AppendLine($"        linha: {grips.Count} grips, início {gi}, fim {gf}; de ({ln.StartPoint.X:0.##},{ln.StartPoint.Y:0.##}) a ({ln.EndPoint.X:0.##},{ln.EndPoint.Y:0.##})");
            ln.MoveGripPointsAt(new IntegerCollection(new[] { gi }), new Vector3d(60, 0, 0));   // seta 60 para a direita, ainda na barra
            ln.MoveGripPointsAt(new IntegerCollection(new[] { gf }), new Vector3d(-10, 25, 0)); // ponta junto ao texto
            _ponta = ln.StartPoint; _fimNoTexto = ln.EndPoint;
            Rel.AppendLine($"        editada: de ({_ponta.X:0.##},{_ponta.Y:0.##}) a ({_fimNoTexto.X:0.##},{_fimNoTexto.Y:0.##})");
            tr.Commit();
        }
        Gravar();
    }, suspender: false); // o Sincronizador tem de ver a edição, como a do usuário

    /// <summary>ARMTESTERBLINHA2: a edição sobreviveu (fim do comando, REGEN, ARMRAATUALIZAR); depois move só o texto.</summary>
    [Rt.CommandMethod("ARMTESTERBLINHA2")]
    public void Linha2() => Comandos.Executar("ARMTESTERBLINHA2", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var ln = LinhaDaIndicacao(tr, db);
            var f = ServicoFaixa.Ler((Entity)tr.GetObject(Id(db, H["IND"]), OpenMode.ForRead));
            Checar(ln != null && ln.StartPoint.DistanceTo(_ponta) < 1e-6, $"seta continua onde foi posta após REGEN/ARMRAATUALIZAR ({ln?.StartPoint.X:0.##},{ln?.StartPoint.Y:0.##})");
            Checar(ln != null && ln.EndPoint.DistanceTo(_fimNoTexto) < 1e-6, $"ponta junto ao texto continua onde foi posta ({ln?.EndPoint.X:0.##},{ln?.EndPoint.Y:0.##})");
            Checar(f.Referencias.Count == 1 && Math.Abs(f.Referencias[0].X - _ponta.X) < 1e-6 && f.PontaNoTexto(0) != null,
                $"faixa guardou a referência e a ponta (ref {f.Referencias[0].X:0.##}, pontas {f.PontasNoTexto.Count})");
            var mt = (MText)tr.GetObject(Id(db, H["IND"]), OpenMode.ForWrite);
            mt.TransformBy(Matrix3d.Displacement(new Vector3d(30, 20, 0))); // move só o texto
            tr.Commit();
        }
        Gravar();
    }, suspender: false);

    /// <summary>ARMTESTERBLINHA3: texto movido sozinho — a seta fica, a ponta junto ao texto acompanha o texto.</summary>
    [Rt.CommandMethod("ARMTESTERBLINHA3")]
    public void Linha3() => Comandos.Executar("ARMTESTERBLINHA3", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var ln = LinhaDaIndicacao(tr, db);
            var esperado = _fimNoTexto + new Vector3d(30, 20, 0);
            Checar(ln != null && ln.StartPoint.DistanceTo(_ponta) < 1e-6, $"texto movido: a seta fica ({ln?.StartPoint.X:0.##},{ln?.StartPoint.Y:0.##})");
            Checar(ln != null && ln.EndPoint.DistanceTo(esperado) < 1e-6, $"texto movido: a ponta junto ao texto acompanha ({ln?.EndPoint.X:0.##},{ln?.EndPoint.Y:0.##})");
            tr.Commit();
        }
        Gravar();
    }, suspender: true);

    /// <summary>Locais das cópias do plugin (DEB.GstarCAD, DEB.AutoCAD…) carregadas no processo.</summary>
    private static List<string> PluginsCarregados() => AppDomain.CurrentDomain.GetAssemblies()
        .Where(a => a.GetName().Name == typeof(AutoTesteRegenBloco).Assembly.GetName().Name)
        .Select(a => { try { return a.Location; } catch (Exception) { return "(sem local)"; } }).ToList();

    /// <summary>
    /// ARMTESTESEMCARREGADOR (só na instância de teste, 1º comando do roteiro, logo depois do NETLOAD da build): desliga, neste processo, o
    /// NETLOAD que o carregador instalado faria no 1º momento ocioso — sem ele a instância carregaria também o plugin instalado e os comandos
    /// dele rodariam junto. Nada no disco nem no registro muda. Registra se ainda deu tempo (o carregador pode já ter carregado).
    /// </summary>
    [Rt.CommandMethod("ARMTESTESEMCARREGADOR")]
    public void SemCarregador() => Comandos.Executar("ARMTESTESEMCARREGADOR", (doc, ed, db, cfg) =>
    {
        string r = "carregador não encontrado no processo";
        var tipo = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "DEB.Carregador")
            .Select(a => a.GetType("DEB.Carregador.Carregador")).FirstOrDefault(t => t != null);
        if (tipo != null)
        {
            var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var alvo = tipo.GetField("_alvo", flags);
            var metodo = tipo.GetMethod("AoFicarOcioso", flags);
            string antes = alvo?.GetValue(null) as string;
            alvo?.SetValue(null, null);
            if (metodo != null) CadApp.Idle -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), metodo);
            r = $"carregador desligado neste processo (alvo era {antes ?? "nulo"})";
        }
        _infoCarregador = $"        {r}; plugin carregado de: {string.Join("; ", PluginsCarregados())}";
        Rel.AppendLine(_infoCarregador);
        Gravar();
    }, suspender: true);

    [Rt.CommandMethod("ARMTESTERBINFO")]
    public void InfoCmd() => Comandos.Executar("ARMTESTERBINFO", (doc, ed, db, cfg) => { Info("info"); Gravar(); }, suspender: true);

    /// <summary>ARMTESTERBESPIAO: registra os objetos que não são entidades anexados ao banco (diagnóstico do BEDIT/REFEDIT).</summary>
    [Rt.CommandMethod("ARMTESTERBESPIAO")]
    public void Espiao() => Comandos.Executar("ARMTESTERBESPIAO", (doc, ed, db, cfg) =>
    {
        db.ObjectAppended += (s, e) =>
        {
            try
            {
                var o = e.DBObject;
                if (o is Entity && !(o is BlockReference)) return;
                string extra = "";
                if (o is BlockTableRecord b) extra = $" btr '{b.Name}'";
                Rel.AppendLine($"        anexado {o.GetType().Name} {XDataCad.Hex(o.ObjectId)}{extra}");
            }
            catch (Exception ex) { Rel.AppendLine("        anexado: erro " + ex.Message); }
        };
    }, suspender: true);

    /// <summary>ARMTESTERBREFEDIT: entra no REFEDIT da 1ª inserção do RB_TESTE pela linha de comando (-REFEDIT).</summary>
    [Rt.CommandMethod("ARMTESTERBREFEDIT")]
    public void RefEdit() => Comandos.Executar("ARMTESTERBREFEDIT", (doc, ed, db, cfg) =>
    {
        string resp = Environment.GetEnvironmentVariable("ARM_RB_REFEDIT") ?? "\n_All\n_N\n";
        doc.SendStringToExecute($"_-REFEDIT (handent \"{H["INS1"]}\")" + resp.Replace("\\n", "\n"), true, false, true);
    }, suspender: true);

    private static object Var(string nome)
    {
        try { return CadApp.GetSystemVariable(nome); } catch (Exception ex) { return "erro: " + ex.Message; }
    }

    /// <summary>Registra o modo detectado, o espaço atual e as barras de cada espaço/definição.</summary>
    private static void Info(string titulo)
    {
        var doc = CadApp.DocumentManager.MdiActiveDocument;
        var db = doc.Database;
        Rel.AppendLine($"--- {titulo}: BLOCKEDITOR={Var("BLOCKEDITOR")} REFEDITNAME='{Var("REFEDITNAME")}' XrefEditEnabled={db.XrefEditEnabled}");
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
            Rel.AppendLine($"    espaço atual: '{esp.Name}' layout={esp.IsLayout} anônimo={esp.IsAnonymous} handle={XDataCad.Hex(esp.ObjectId)}");
            try
            {
                var modo = EdicaoDeBloco.Detectar(doc, tr);
                Rel.AppendLine("    modo detectado: " + (modo == null ? "nenhum" : modo.Descricao + $" (conteúdo em edição: {modo.Conteudo.Count}, raízes extras: {modo.RaizesExtras.Count})"));
            }
            catch (Exception ex) { Rel.AppendLine("    modo: erro " + ex.Message); }
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId bid in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                var barras = new List<string>();
                foreach (ObjectId id in btr)
                    if (tr.GetObject(id, OpenMode.ForRead) is Polyline pl && XDataCad.LerBarra(pl) is DadosArmadura d)
                        barras.Add($"{XDataCad.Hex(id)}:N{d.Numero}:{d.Id.ToString().Substring(0, 8)}");
                if (barras.Count > 0 || btr.Name == NomeBloco)
                    Rel.AppendLine($"    '{btr.Name}' ({XDataCad.Hex(bid)}): {string.Join(" ", barras)}");
            }
            tr.Commit();
        }
    }
}
