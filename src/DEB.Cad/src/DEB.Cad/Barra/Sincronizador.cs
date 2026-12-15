using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Cad.Infra;
using DEB.Core.Persistencia;

namespace DEB.Cad.Barra;

/// <summary>
/// Faz polilinha + textos se comportarem como uma entidade "armadura".
/// Os eventos do Database só ENFILEIRAM ids; o processamento acontece no fim do comando
/// (CommandEnded), numa transação própria — nunca dentro do callback de notificação.
/// </summary>
internal sealed class Sincronizador
{
    private static readonly Dictionary<Document, Sincronizador> PorDocumento = new Dictionary<Document, Sincronizador>();
    private static readonly HashSet<string> ComandosDeDesfazer =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "U", "UNDO", "REDO", "MREDO", "OOPS" };

    private readonly Document _doc;
    private readonly HashSet<ObjectId> _modificados = new HashSet<ObjectId>();
    private readonly HashSet<ObjectId> _apagados = new HashSet<ObjectId>();
    private readonly HashSet<ObjectId> _anexados = new HashSet<ObjectId>();
    /// <summary>
    /// Transformações dos blocos explodidos no comando atual: as faixas guardam pontos absolutos (no bloco, em coordenadas
    /// do bloco); ao explodir, as entidades voltam ao desenho e os pontos têm de ir junto (antes as chamadas iam para longe).
    /// </summary>
    private readonly List<Matrix3d> _explodidos = new List<Matrix3d>();
    /// <summary>
    /// LINE/ARC que podem ter herdado os dados da barra explodida (D82): as criadas pelo EXPLODE e as copiadas de restos antigos.
    /// O XData é conferido no fim do comando: ao anexar, o CAD ainda pode não o ter copiado.
    /// </summary>
    private readonly HashSet<ObjectId> _linhasSoltas = new HashSet<ObjectId>();
    private string _comando = "";
    private static readonly HashSet<string> ComandosDeExplodir = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "EXPLODE", "XPLODE", "BURST" };
    /// <summary>
    /// Comandos que levam o conteúdo de um bloco para edição e de volta (BEDIT/REFEDIT e os de fechar/salvar). As cópias que
    /// eles criam são a MESMA barra, não uma cópia do usuário: mantêm o GUID (é por ele que o bloco em edição é reconhecido,
    /// ver <see cref="Relacao.EdicaoDeBloco"/>; antes, cada BEDIT/REFEDIT trocava o GUID das barras do bloco).
    /// </summary>
    private static readonly HashSet<string> ComandosDeEdicaoDeBloco = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "BEDIT", "-BEDIT", "BCLOSE", "-BCLOSE", "BSAVE", "BSAVEAS", "REFEDIT", "-REFEDIT", "REFCLOSE", "-REFCLOSE", "REFSET", "-REFSET",
    };
    /// <summary>Objetos anexados por <see cref="ComandosDeEdicaoDeBloco"/> (não ganham GUID novo).</summary>
    private readonly HashSet<ObjectId> _anexadosEdicaoBloco = new HashSet<ObjectId>();
    private int _suspenso;

    // JOIN / PEDIT→Juntar (nome GLOBAL: cobre o "Juntar"/"JUNTAR" das versões traduzidas; pedido de 2026-11-12): o CAD cria
    // uma polilinha NOVA e apaga a armadura (GstarCAD 2021, diagnóstico ARMTESTEJOINLOG). Guardamos as armaduras apagadas e as
    // polilinhas anexadas durante o comando; no fim, a armadura volta (UNERASE) com a geometria juntada e a nova é apagada.
    private static readonly HashSet<string> ComandosDeJuntar = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "JOIN", "PEDIT" };
    private readonly HashSet<ObjectId> _juntarApagadas = new HashSet<ObjectId>();
    private readonly HashSet<ObjectId> _juntarNovas = new HashSet<ObjectId>();

    // MATCHPROP (pedido do usuário, 2026-11-05): o comando nativo só copia layer/cor/estilo; os dados do plugin
    // (barra, faixa, tabela) vão junto por aqui. A origem é o 1º objeto escolhido (ou o pré-selecionado); os destinos
    // são os escolhidos depois e os modificados pelo comando.
    private static readonly HashSet<string> ComandosDeCopiarPropriedades =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "MATCHPROP", "PAINTER" };
    private bool _matchAtivo;
    private bool _matchOrigemPreSelecionada;
    private ObjectId _matchOrigem = ObjectId.Null;
    private readonly List<ObjectId> _matchDestinos = new List<ObjectId>();
    private ObjectId _matchOrigemPendente = ObjectId.Null;
    private List<ObjectId> _matchDestinosPendentes = new List<ObjectId>();

    /// <summary>Log de cada fim de comando (variável de ambiente ARM_LOG_DETALHADO=1).</summary>
    private static readonly bool Detalhado = Environment.GetEnvironmentVariable("ARM_LOG_DETALHADO") == "1";

    private Sincronizador(Document doc) { _doc = doc; }

    public static void Anexar(Document doc)
    {
        if (doc == null || PorDocumento.ContainsKey(doc)) return;
        var s = new Sincronizador(doc);
        PorDocumento[doc] = s;
        var db = doc.Database;
        db.ObjectModified += s.AoModificar;
        db.ObjectErased += s.AoApagar;
        db.ObjectAppended += s.AoAnexar;
        doc.CommandEnded += s.AoTerminarComando;
        doc.CommandCancelled += s.AoTerminarComando;
        doc.CommandFailed += s.AoTerminarComando;
        doc.CommandWillStart += s.AoIniciarComando;
    }

    public static void Desanexar(Document doc)
    {
        if (doc == null || !PorDocumento.TryGetValue(doc, out var s)) return;
        PorDocumento.Remove(doc);
        try
        {
            var db = doc.Database;
            db.ObjectModified -= s.AoModificar;
            db.ObjectErased -= s.AoApagar;
            db.ObjectAppended -= s.AoAnexar;
            doc.CommandEnded -= s.AoTerminarComando;
            doc.CommandCancelled -= s.AoTerminarComando;
            doc.CommandFailed -= s.AoTerminarComando;
            doc.CommandWillStart -= s.AoIniciarComando;
            ConfigDesenho.Esquecer(db);
        }
        catch (Exception ex) { Log.Erro("Desanexar", ex); }
    }

    public static void DesanexarTodos()
    {
        foreach (var d in PorDocumento.Keys.ToList()) Desanexar(d);
    }

    /// <summary>Suspende o enfileiramento enquanto os comandos do próprio plugin editam as barras.</summary>
    public static IDisposable Suspender(Document doc)
    {
        if (doc != null && PorDocumento.TryGetValue(doc, out var s)) { s._suspenso++; return new Retomar(s); }
        return new Retomar(null);
    }

    private sealed class Retomar : IDisposable
    {
        private Sincronizador _s;
        public Retomar(Sincronizador s) { _s = s; }
        public void Dispose() { if (_s != null) { _s._suspenso--; _s = null; } }
    }

    // ---------- eventos (só enfileiram) ----------

    private static bool Interessa(DBObject o) =>
        (o is Polyline || o is MText || o is DBText || o is Dimension || o is Circle || o is Line || o is Table) && XDataCad.TemDados(o);

    private static void Apagar(Entity e)
    {
        if (e.IsErased) return;
        if (!e.IsWriteEnabled) e.UpgradeOpen();
        e.Erase();
    }

    private void AoModificar(object sender, ObjectEventArgs e)
    {
        if (_suspenso > 0) return;
        try { if (Interessa(e.DBObject)) _modificados.Add(e.DBObject.ObjectId); }
        catch (Exception ex) { Log.Erro("AoModificar", ex); }
    }

    private void AoApagar(object sender, ObjectErasedEventArgs e)
    {
        if (_suspenso > 0) return;
        try
        {
            if (e.Erased && e.DBObject is BlockReference br && ComandosDeExplodir.Contains(_comando)) _explodidos.Add(br.BlockTransform);
            if (!Interessa(e.DBObject)) return;
            if (ComandosDeJuntar.Contains(_comando) && e.DBObject is Polyline && XDataCad.Tipo(e.DBObject) == TipoParte.Barra)
            {
                if (e.Erased) _juntarApagadas.Add(e.DBObject.ObjectId);
                else _juntarApagadas.Remove(e.DBObject.ObjectId);
            }
            if (e.Erased) _apagados.Add(e.DBObject.ObjectId);
            else _apagados.Remove(e.DBObject.ObjectId);
        }
        catch (Exception ex) { Log.Erro("AoApagar", ex); }
    }

    private void AoAnexar(object sender, ObjectEventArgs e)
    {
        if (_suspenso > 0) return;
        try
        {
            if (ComandosDeJuntar.Contains(_comando) && e.DBObject is Polyline) _juntarNovas.Add(e.DBObject.ObjectId);
            if ((e.DBObject is Line || e.DBObject is Arc) && (ComandosDeExplodir.Contains(_comando) || ServicoDadosHerdados.Tem(e.DBObject)))
                _linhasSoltas.Add(e.DBObject.ObjectId);
            if (Interessa(e.DBObject))
            {
                _anexados.Add(e.DBObject.ObjectId);
                if (ComandosDeEdicaoDeBloco.Contains(_comando)) _anexadosEdicaoBloco.Add(e.DBObject.ObjectId);
            }
        }
        catch (Exception ex) { Log.Erro("AoAnexar", ex); }
    }

    private void AoTerminarComando(object sender, CommandEventArgs e)
    {
        if (Detalhado)
            Log.Info($"fim de {e.GlobalCommandName}: modificados {_modificados.Count}, apagados {_apagados.Count}, anexados {_anexados.Count}");
        if (_matchAtivo) FinalizarMatch();
        if (ComandosDeDesfazer.Contains(e.GlobalCommandName ?? "")) { Limpar(); return; }
        Processar();
    }

    // ---------- MATCHPROP ----------

    private void IniciarMatch()
    {
        _matchAtivo = true;
        _matchOrigem = ObjectId.Null;
        _matchOrigemPreSelecionada = false;
        _matchDestinos.Clear();
        var ed = _doc.Editor;
        try
        {
            // com PICKFIRST, o objeto pré-selecionado é a origem e o comando não pergunta por ela
            var pre = ed.SelectImplied();
            if (pre.Status == PromptStatus.OK && pre.Value != null && pre.Value.Count == 1)
            {
                _matchOrigem = pre.Value[0].ObjectId;
                _matchOrigemPreSelecionada = true;
            }
        }
        catch (Exception ex) { Log.Erro("MATCHPROP: pré-seleção", ex); }
        ed.PromptForEntityEnding += AoEscolherEntidade;
        ed.PromptForSelectionEnding += AoSelecionar;
    }

    private void FinalizarMatch()
    {
        _matchAtivo = false;
        try
        {
            _doc.Editor.PromptForEntityEnding -= AoEscolherEntidade;
            _doc.Editor.PromptForSelectionEnding -= AoSelecionar;
        }
        catch (Exception ex) { Log.Erro("MATCHPROP: desligar eventos", ex); }
        if (_matchOrigem.IsNull) return;
        // Enter ou ESC no fim: o que já foi pintado fica, então aplica nos dois casos
        _matchOrigemPendente = _matchOrigem;
        _matchDestinosPendentes = _matchDestinos.ToList();
        _matchOrigem = ObjectId.Null;
        _matchDestinos.Clear();
    }

    private void AoEscolherEntidade(object sender, PromptForEntityEndingEventArgs e)
    {
        try
        {
            if (!_matchAtivo || e.Result == null || e.Result.Status != PromptStatus.OK) return;
            var id = e.Result.ObjectId;
            if (_matchOrigem.IsNull) _matchOrigem = id;
            // pré-selecionado e o CAD perguntou mesmo assim: a escolha confirma a origem, não é destino
            else if (_matchOrigemPreSelecionada && _matchDestinos.Count == 0 && id == _matchOrigem) return;
            else _matchDestinos.Add(id);
            _matchOrigemPreSelecionada = false;
        }
        catch (Exception ex) { Log.Erro("MATCHPROP: escolha", ex); }
    }

    private void AoSelecionar(object sender, PromptForSelectionEndingEventArgs e)
    {
        try
        {
            if (!_matchAtivo || e.Selection == null) return;
            foreach (SelectedObject so in e.Selection)
                if (so != null) _matchDestinos.Add(so.ObjectId);
        }
        catch (Exception ex) { Log.Erro("MATCHPROP: seleção", ex); }
    }

    private enum TipoCopia { Nenhum, Barra, Faixa, Tabela }

    /// <summary>O objeto do plugin por trás do que foi clicado (texto ou cota → barra; linha/círculo → faixa).</summary>
    private static (TipoCopia tipo, Entity principal) Classificar(Transaction tr, Entity ent)
    {
        switch (XDataCad.Tipo(ent))
        {
            case TipoParte.Faixa: return (TipoCopia.Faixa, ent);
            case TipoParte.Corte:
            case TipoParte.Chamada:
            case TipoParte.TextoFaixa:
                var f = ServicoFaixa.FaixaDaParte(tr, ent);
                return f == null ? (TipoCopia.Nenhum, null) : (TipoCopia.Faixa, f);
            case TipoParte.Tabela when ent is Table: return (TipoCopia.Tabela, ent);
            case TipoParte.Barra:
            case TipoParte.Descricao:
            case TipoParte.Cota:
            case TipoParte.Rebatida:
            case TipoParte.Desenho:
                var b = ServicoBarra.BarraDe(tr, ent);
                return b == null ? (TipoCopia.Nenhum, null) : (TipoCopia.Barra, b);
            default: return (TipoCopia.Nenhum, null);
        }
    }

    /// <summary>Copia os dados do plugin da origem para os destinos do mesmo tipo (barra, faixa ou tabela).</summary>
    private static int AplicarMatch(Transaction tr, ObjectId origemId, IEnumerable<ObjectId> destinos,
        HashSet<ObjectId> barras, ref bool atualizarRA, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        if (!origemId.IsValid || origemId.IsErased || !(tr.GetObject(origemId, OpenMode.ForRead) is Entity oe)) return 0;
        var (tipo, origem) = Classificar(tr, oe);
        if (tipo == TipoCopia.Nenhum) return 0;
        var feitos = new HashSet<ObjectId> { origem.ObjectId };
        int n = 0;
        foreach (var id in destinos)
        {
            if (!id.IsValid || id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is Entity de)) continue;
            var (td, destino) = Classificar(tr, de);
            if (td != tipo || !feitos.Add(destino.ObjectId)) continue;
            switch (tipo)
            {
                case TipoCopia.Barra:
                {
                    var d = XDataCad.LerBarra(destino);
                    d.CopiarPropriedadesDe(XDataCad.LerBarra(origem));
                    destino.UpgradeOpen();
                    XDataCad.Gravar(destino, d);
                    barras.Add(destino.ObjectId);
                    break;
                }
                case TipoCopia.Faixa:
                {
                    var f = ServicoFaixa.Ler(destino);
                    f.CopiarPropriedadesDe(ServicoFaixa.Ler(origem));
                    destino.UpgradeOpen();
                    XDataCad.Gravar(destino, f);
                    var bar = ServicoFaixa.BarraDaFaixa(tr, destino);
                    if (bar != null) barras.Add(bar.ObjectId);
                    break;
                }
                case TipoCopia.Tabela:
                {
                    var t = (Table)destino;
                    var op = Relacao.ServicoRA.Opcoes(t, cfg);
                    op.CopiarPropriedadesDe(Relacao.ServicoRA.Opcoes(origem, cfg));
                    Relacao.ServicoRA.GravarOpcoes(t, op);
                    atualizarRA = true;
                    break;
                }
            }
            n++;
        }
        return n;
    }

    /// <summary>Antes de plotar, exportar ou salvar: renumera e atualiza as tabelas (seção 2.8).</summary>
    private void AoIniciarComando(object sender, CommandEventArgs e)
    {
        _comando = e.GlobalCommandName ?? "";
        try { if (ComandosDeCopiarPropriedades.Contains(_comando)) IniciarMatch(); }
        catch (Exception ex) { Log.Erro("MATCHPROP: início", ex); }
        try
        {
            // roda no início de TODO comando: decide pela configuração já em memória, sem abrir o DWG
            string nome = e.GlobalCommandName ?? "";
            if (!ConfigDesenho.ObterSemLer(_doc.Database).ComandosQueAtualizamRA
                    .Any(c => string.Equals(c, nome, StringComparison.OrdinalIgnoreCase))) return;
            var cfg = ConfigDesenho.Obter(_doc.Database);
            Processar(); // pendências de comandos anteriores primeiro
            _suspenso++;
            try
            {
                using (_doc.LockDocument())
                using (var tr = _doc.Database.TransactionManager.StartTransaction())
                {
                    // a transação termina SEMPRE com Commit (armadilha do GstarCAD: abortar aqui desliga os eventos do comando seguinte)
                    try { AtualizarRA(tr, nome, cfg); }
                    catch (Exception ex)
                    {
                        Log.Erro("Atualizar RA antes de " + nome, ex);
                        try { _doc.Editor.WriteMessage("\nArmadura: não foi possível atualizar a relação do aço (veja o log)."); } catch { }
                    }
                    tr.Commit();
                }
            }
            finally { _suspenso--; }
        }
        catch (Exception ex)
        {
            Log.Erro("Atualizar RA antes de " + e.GlobalCommandName, ex);
            try { _doc.Editor.WriteMessage("\nArmadura: não foi possível atualizar a relação do aço (veja o log)."); } catch { }
        }
    }

    /// <summary>
    /// RA antes do comando: o desenho inteiro ou, com um bloco em edição (editor de bloco ou REFEDIT), só esse bloco
    /// (pedido do usuário, 27/11/2026: o REGEN dentro do bloco tratava o desenho inteiro).
    /// </summary>
    private void AtualizarRA(Transaction tr, string nome, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        var db = _doc.Database;
        if (!Relacao.ServicoRA.TemBarras(db, tr)) return;
        // a regra (e o log) é a mesma dos comandos que atualizam a RA (ARMRAATUALIZAR…): ServicoRA.AtualizarNoEscopo
        Relacao.ServicoRA.AtualizarNoEscopo(db, tr, cfg, "antes de " + nome);
    }

    private void Limpar()
    {
        _modificados.Clear();
        _apagados.Clear();
        _anexados.Clear();
        _explodidos.Clear();
        _linhasSoltas.Clear();
        _juntarApagadas.Clear();
        _juntarNovas.Clear();
        _anexadosEdicaoBloco.Clear();
    }

    // ---------- processamento ----------

    public void Processar()
    {
        if (_modificados.Count == 0 && _apagados.Count == 0 && _anexados.Count == 0 && _linhasSoltas.Count == 0 && _matchOrigemPendente.IsNull) return;
        var anexados = _anexados.ToList();
        var apagados = _apagados.ToList();
        var modificados = _modificados.ToList();
        var explodidos = _explodidos.ToList();
        var linhasSoltas = _linhasSoltas.ToList();
        var juntarApagadas = _juntarApagadas.ToList();
        var juntarNovas = _juntarNovas.ToList();
        var anexadosEdicaoBloco = new HashSet<ObjectId>(_anexadosEdicaoBloco);
        var matchOrigem = _matchOrigemPendente;
        var matchDestinos = _matchDestinosPendentes.Concat(modificados).ToList();
        _matchOrigemPendente = ObjectId.Null;
        _matchDestinosPendentes = new List<ObjectId>();
        Limpar();

        var cfg = ConfigDesenho.Obter(_doc.Database);
        var relogio = System.Diagnostics.Stopwatch.StartNew();
        _suspenso++;
        try
        {
            using (_doc.LockDocument())
            using (var tr = _doc.Database.TransactionManager.StartTransaction())
            {
                var db = _doc.Database;
                var barras = new HashSet<ObjectId>();
                var rebatidas = new HashSet<ObjectId>();
                bool atualizarRA = false;

                // 0. EXPLODE: as faixas que saíram de um bloco levam os pontos guardados pela transformação do bloco
                if (explodidos.Count > 0) AjustarExplodidas(tr, anexados, explodidos);

                // 0a. EXPLODE de barra/rebatida: as linhas e os arcos que sobram viram geometria comum (D82)
                int limpas = 0;
                foreach (var id in linhasSoltas)
                    if (id.IsValid && !id.IsErased && ServicoDadosHerdados.Limpar(tr.GetObject(id, OpenMode.ForRead))) limpas++;
                if (limpas > 0) Log.Info($"EXPLODE: {limpas} linha(s)/arco(s) de barra explodida viraram geometria comum.");

                // 0b. JOIN / PEDIT→Juntar: a armadura apagada volta com a geometria juntada (antes do caminho de "barra apagada")
                if (juntarApagadas.Count > 0 && juntarNovas.Count > 0) Juntar(tr, db, cfg, juntarApagadas, juntarNovas, apagados, barras);

                // 1. objetos novos: cópias de barra ganham GUID novo; textos copiados sem a barra são órfãos
                if (anexados.Count > 0)
                {
                    var porGuid = IndicePorGuid(db, tr);
                    var novos = new HashSet<ObjectId>(anexados);
                    // faixas copiadas: as referências que a tradução do CAD trocou voltam antes de classificar as partes
                    foreach (var id in anexados)
                        if (id.IsValid && !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Entity fe && XDataCad.Tipo(fe) == TipoParte.Faixa)
                            RepararCopiaDeFaixa(tr, db, fe, novos);
                    foreach (var id in anexados)
                    {
                        if (id.IsErased || !id.IsValid) continue;
                        var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        switch (XDataCad.Tipo(ent))
                        {
                            case TipoParte.Barra when ent is Polyline pl:
                            {
                                var d = XDataCad.LerBarra(pl);
                                bool copia = !anexadosEdicaoBloco.Contains(id) && porGuid.TryGetValue(d.Id, out var mesmos)
                                             && mesmos.Any(o => o != id && (!novos.Contains(o) || o.Handle.Value < id.Handle.Value));
                                if (copia)
                                {
                                    // GUID novo. As referências (1005) já foram traduzidas pelo CAD: o que
                                    // foi copiado junto continua ligado à cópia; o que aponta para as partes
                                    // do original é descartado/recriado pela validação recíproca
                                    d.Id = Guid.NewGuid();
                                    pl.UpgradeOpen();
                                    XDataCad.Gravar(pl, d);
                                }
                                barras.Add(id);
                                break;
                            }
                            case TipoParte.Faixa:
                            {
                                // faixa copiada: passa a ser mais uma faixa da mesma barra (soma na quantidade)
                                var bar = ServicoFaixa.BarraApontada(tr, ent);
                                if (bar == null) { Apagar(ent); break; }
                                var d = XDataCad.LerBarra(bar);
                                string hf = XDataCad.Hex(id);
                                if (!d.Faixas.Contains(hf, StringComparer.OrdinalIgnoreCase))
                                {
                                    d.Faixas.Add(hf);
                                    bar.UpgradeOpen();
                                    XDataCad.Gravar(bar, d);
                                }
                                barras.Add(bar.ObjectId);
                                break;
                            }
                            case TipoParte.Rebatida when ent is Polyline reb:
                            {
                                // rebatida copiada: mais um espelho da mesma barra (o deslocamento é acertado abaixo)
                                var bar = ServicoRebatida.BarraApontada(tr, ent);
                                if (bar == null) { Apagar(ent); break; }
                                var d = XDataCad.LerBarra(bar);
                                string hr = XDataCad.Hex(id);
                                if (!d.Rebatidas.Contains(hr, StringComparer.OrdinalIgnoreCase))
                                {
                                    d.Rebatidas.Add(hr);
                                    bar.UpgradeOpen();
                                    XDataCad.Gravar(bar, d);
                                }
                                rebatidas.Add(id);
                                break;
                            }
                            case TipoParte.Descricao:
                            case TipoParte.Cota:
                                // texto copiado sem a barra: a barra copiada recria os seus
                                if (ServicoBarra.BarraDaParte(tr, ent) == null) Apagar(ent);
                                break;
                            case TipoParte.Corte:
                            case TipoParte.Chamada:
                            case TipoParte.TextoFaixa:
                                // círculo/linha/descrição copiado sem a faixa: a faixa copiada recria os seus
                                if (ServicoFaixa.FaixaDaParte(tr, ent) == null) Apagar(ent);
                                break;
                            case TipoParte.Desenho:
                                // banzo/sinusoide/diagonal/detalhe de dobra copiado sem o dono: o dono recria o seu
                                if (ServicoDesenhoGerado.BarraDaParte(tr, ent) == null && !Relacao.ServicoRA.ParteDeTabelaValida(tr, ent))
                                    Apagar(ent);
                                break;
                            case TipoParte.Tabela:
                                // tabela copiada: preenche (e desenha os detalhes) de novo
                                atualizarRA = true;
                                break;
                        }
                    }
                }

                // 2. apagados: barra leva as partes; descrição leva a barra; cota só desliga "Cotar"
                foreach (var id in apagados)
                {
                    if (!id.IsValid || !id.IsErased) continue;
                    var obj = tr.GetObject(id, OpenMode.ForRead, true) as Entity;
                    if (obj == null) continue;
                    var tipo = XDataCad.Tipo(obj);
                    if (tipo == TipoParte.Barra)
                    {
                        var d = XDataCad.LerBarra(obj);
                        ServicoBarra.ApagarPartes(tr, db, d, XDataCad.Hex(id));
                    }
                    else if (tipo == TipoParte.Faixa)
                    {
                        // faixa apagada: leva as partes; a barra recalcula a quantidade
                        ServicoFaixa.ApagarPartes(tr, obj);
                        var bar = ServicoFaixa.BarraApontada(tr, obj);
                        if (bar != null) barras.Add(bar.ObjectId);
                    }
                    else if (tipo == TipoParte.Tabela && obj is Table tab)
                    {
                        Relacao.ServicoRA.ApagarDetalhes(tr, tab, cfg); // detalhes de dobra vão junto
                    }
                    else if (tipo == TipoParte.Desenho)
                    {
                        // parte do desenho apagada sozinha: a treliça/tela a recria
                        var v = XDataCad.LerVinculo(obj);
                        var bid = XDataCad.IdDoHandle(db, v.HandleBarra);
                        if (!bid.IsNull && !bid.IsErased) barras.Add(bid);
                    }
                    else if (tipo == TipoParte.Rebatida)
                    {
                        var bar = ServicoRebatida.BarraApontada(tr, obj);
                        if (bar != null) barras.Add(bar.ObjectId); // a barra deixa de listá-la
                    }
                    else if (ServicoFaixa.EhParteDeFaixa(tipo))
                    {
                        // círculo (ou descrição da faixa em cota) apagado sozinho: a faixa o recria na próxima atualização.
                        // Linha de chamada apagada: a faixa a esquece até "Mostrar linha de chamada" = Sim
                        var v = XDataCad.LerVinculo(obj);
                        var fid = XDataCad.IdDoHandle(db, v.HandleBarra);
                        if (!fid.IsNull && !fid.IsErased && tr.GetObject(fid, OpenMode.ForRead) is Entity fe)
                        {
                            var fd = ServicoFaixa.Ler(fe);
                            string hl = XDataCad.Hex(id);
                            if (tipo == TipoParte.Chamada && fd != null
                                && fd.Partes.Any(p => string.Equals(p, hl, StringComparison.OrdinalIgnoreCase))
                                && !fd.LinhasApagadas.Contains(v.Indice))
                            {
                                fd.LinhasApagadas.Add(v.Indice);
                                fe.UpgradeOpen();
                                XDataCad.Gravar(fe, fd);
                            }
                            var bar = ServicoFaixa.BarraDaFaixa(tr, fe);
                            if (bar != null) barras.Add(bar.ObjectId);
                        }
                    }
                    else if (tipo == TipoParte.Descricao || tipo == TipoParte.Cota)
                    {
                        var v = XDataCad.LerVinculo(obj);
                        var bid = XDataCad.IdDoHandle(db, v.HandleBarra);
                        if (bid.IsNull || bid.IsErased) continue;
                        if (!(tr.GetObject(bid, OpenMode.ForRead) is Polyline pl)) continue;
                        var d = XDataCad.LerBarra(pl);
                        if (d == null) continue;
                        string h = XDataCad.Hex(id);
                        if (tipo == TipoParte.Descricao && string.Equals(d.HandleDescricao, h, StringComparison.OrdinalIgnoreCase))
                        {
                            ServicoBarra.ApagarComPartes(tr, pl);
                        }
                        else if (tipo == TipoParte.Cota && v.Indice < d.Segmentos.Count
                                 && string.Equals(d.Segmentos[v.Indice].HandleCota, h, StringComparison.OrdinalIgnoreCase))
                        {
                            d.Segmentos[v.Indice].Cotar = false;
                            d.Segmentos[v.Indice].HandleCota = "";
                            pl.UpgradeOpen();
                            XDataCad.Gravar(pl, d);
                            barras.Add(bid);
                        }
                    }
                }

                // MATCHPROP: os dados do plugin da origem vão para os destinos ANTES da atualização (que já usa os novos)
                if (!matchOrigem.IsNull)
                {
                    int copiados = AplicarMatch(tr, matchOrigem, matchDestinos, barras, ref atualizarRA, cfg);
                    if (copiados > 0)
                    {
                        Log.Info($"MATCHPROP: propriedades do plugin copiadas para {copiados} objeto(s).");
                        try { _doc.Editor.WriteMessage($"\nArmadura: propriedades copiadas para {copiados} objeto(s)."); } catch { }
                    }
                }

                // 3. modificados: barra recalcula; descrição movida só atualiza a posição guardada
                foreach (var id in modificados)
                {
                    if (!id.IsValid || id.IsErased) continue;
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                    if (XDataCad.Tipo(ent) == TipoParte.Rebatida) rebatidas.Add(id);
                    if (ent is Table tm && XDataCad.Tipo(tm) == TipoParte.Tabela)
                    {
                        Relacao.ServicoRA.AcompanharMovimento(tr, tm, cfg); // MOVE da tabela leva os detalhes
                        continue;
                    }
                    // texto editado pelo usuário: guarda as quebras de linha (Enter) antes de regenerar
                    GuardarQuebras(tr, ent);
                    // cota movida pelo usuário: o deslocamento fica guardado e acompanha a barra
                    if (ent is DBText cotaMovida && XDataCad.Tipo(ent) == TipoParte.Cota)
                        ServicoBarra.RegistrarMovimentoCota(tr, cotaMovida, cfg);
                    // linha de chamada editada à mão: as pontas ficam onde o usuário pôs (antes voltavam ao lugar calculado)
                    if (ent is Line lnc && XDataCad.Tipo(ent) == TipoParte.Chamada) ServicoFaixa.RegistrarLinhaEditada(tr, lnc);
                    // descrição da faixa em cota movida à mão (dentro ou fora da faixa): a posição fica guardada (D63, item 14)
                    if (ent is MText mtf && XDataCad.Tipo(ent) == TipoParte.TextoFaixa) ServicoFaixa.RegistrarTextoMovido(tr, mtf);
                    // qualquer parte (descrição movida, faixa esticada, chamada movida…) atualiza a barra dona
                    var dona = ServicoBarra.BarraDe(tr, ent);
                    if (dona != null) barras.Add(dona.ObjectId);
                }

                // rebatidas editadas primeiro: a forma delas vai para a barra (ou só o deslocamento muda)
                foreach (var id in rebatidas)
                {
                    if (id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is Polyline reb)) continue;
                    ServicoRebatida.AoModificar(tr, reb);
                    var dona = ServicoRebatida.BarraDaRebatida(tr, reb);
                    if (dona != null) barras.Add(dona.ObjectId);
                }

                foreach (var id in barras)
                {
                    if (id.IsErased) continue;
                    // uma barra que falha (parte apagada no meio do comando, por exemplo) não pode derrubar a atualização das outras
                    try
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is Polyline pl)
                            ServicoBarra.Atualizar(tr, pl, cfg);
                    }
                    catch (System.Exception ex) { Log.Erro("Sincronizador: barra não atualizada", ex); }
                }
                // "verificação de comprimento limite": barra esticada além do comercial é dividida
                foreach (var id in barras)
                    if (!id.IsErased && tr.GetObject(id, OpenMode.ForRead) is Polyline pl)
                        ServicoTraspasse.VerificarLimite(tr, pl, cfg);
                // tabela copiada / propriedades copiadas: no escopo do bloco em edição, se houver (a regra do REGEN)
                if (atualizarRA) Relacao.ServicoRA.AtualizarNoEscopo(db, tr, cfg, "pelo sincronizador (tabela ou propriedades copiadas)", logarSempre: false);
                tr.Commit();
            }
        }
        catch (Exception ex)
        {
            Log.Erro("Sincronizador.Processar", ex);
            try { _doc.Editor.WriteMessage("\nArmadura: erro ao atualizar as barras (veja o log). " + ex.Message); } catch { }
        }
        finally
        {
            _suspenso--;
            // lentidão no uso real fica registrada (checagem de desempenho, 2026-10-30)
            if (relogio.ElapsedMilliseconds > 200 || Detalhado)
                Log.Info($"Sincronizador: {relogio.ElapsedMilliseconds} ms (modificados {modificados.Count}, apagados {apagados.Count}, anexados {anexados.Count})");
        }
    }

    /// <summary>
    /// JOIN / PEDIT→Juntar (pedido do usuário, 2026-11-12). Para cada polilinha nova do comando, procura as armaduras apagadas
    /// cujos vértices estão nela (sentido direto ou inverso). A de maior comprimento real fica: volta (UNERASE) com a geometria
    /// juntada NO SENTIDO DELA, os dados por trecho são realocados (trechos novos = retos, cotados, sem gancho) e a polilinha
    /// nova é apagada — handle, XData, descrição, cotas, faixas e a linha da relação do aço continuam os mesmos. As outras
    /// armaduras juntadas continuam apagadas (o passo seguinte apaga as partes delas) e o usuário é avisado.
    /// </summary>
    private void Juntar(Transaction tr, Database db, Core.Configuracao.ConfiguracaoArmadura cfg, List<ObjectId> antigas,
        List<ObjectId> novas, List<ObjectId> apagados, HashSet<ObjectId> barras)
    {
        double cpu = Desenho.CmPorUnidade(db, cfg);
        const double tol = 1e-4;
        var usadas = new HashSet<ObjectId>();
        foreach (var nid in novas)
        {
            if (!nid.IsValid || nid.IsErased || !(tr.GetObject(nid, OpenMode.ForRead) is Polyline nova)) continue;
            if (nova.Closed) { Log.Info("JOIN: polilinha juntada fechada — armadura não recuperada (não tratado)."); continue; }
            var vn = GeometriaBarra.Vertices(nova);
            var achadas = new List<(ObjectId id, Core.Modelo.DadosArmadura d, Core.Calculo.PosicaoNaJuncao pos, double comp, int nv)>();
            foreach (var aid in antigas)
            {
                if (usadas.Contains(aid) || !aid.IsValid || !aid.IsErased) continue;
                if (!(tr.GetObject(aid, OpenMode.ForRead, true) is Polyline ant) || ant.Closed) continue;
                var d = XDataCad.LerBarra(ant);
                if (d == null) continue;
                var pos = Core.Calculo.JuncaoBarra.Localizar(GeometriaBarra.Vertices(ant), vn, tol);
                if (pos == null) continue;
                double comp = Core.Calculo.CalculoComprimento.ComprimentoUnitario(GeometriaBarra.Ler(ant, cpu), cfg, d);
                achadas.Add((aid, d, pos, comp, ant.NumberOfVertices));
            }
            if (achadas.Count == 0) continue;
            // duas armaduras juntadas: fica a mais longa (decisão do usuário, 2026-11-12)
            var fica = achadas.OrderByDescending(a => a.comp).First();
            var (vertices, antes, depois) = Core.Calculo.JuncaoBarra.NoSentidoDaBarra(vn, fica.pos, fica.nv);
            var pl = (Polyline)tr.GetObject(fica.id, OpenMode.ForWrite, true);
            pl.Erase(false);
            GeometriaBarra.DefinirVertices(pl, vertices);
            fica.d.Segmentos = Core.Calculo.JuncaoBarra.Realocar(fica.d.Segmentos, antes, depois);
            XDataCad.Gravar(pl, fica.d);
            nova.UpgradeOpen();
            nova.Erase();
            apagados.Remove(fica.id);
            barras.Add(fica.id);
            foreach (var a in achadas) usadas.Add(a.id);
            Log.Info($"JOIN: armadura {XDataCad.Hex(fica.id)} recuperada com a geometria juntada ({antes} trecho(s) antes, {depois} depois" +
                     (fica.pos.Invertida ? ", sentido desfeito" : "") + ").");
            if (achadas.Count > 1)
            {
                string saiu = string.Join(", ", achadas.Where(a => a.id != fica.id).Select(a => $"N{a.d.Numero} (C={a.comp.ToString(System.Globalization.CultureInfo.InvariantCulture)})"));
                try { _doc.Editor.WriteMessage($"\nArmadura: junção de {achadas.Count} armaduras — ficou N{fica.d.Numero} (a mais longa, C={fica.comp.ToString(System.Globalization.CultureInfo.InvariantCulture)}); saiu {saiu} (descrição, cotas e faixas dela(s) apagadas)."); } catch { }
                Log.Info($"JOIN: ficou N{fica.d.Numero} ({XDataCad.Hex(fica.id)}), saiu {saiu}.");
            }
        }
    }

    /// <summary>
    /// Faixas de texto vindas de um bloco explodido: escolhe a transformação do bloco que leva a âncora guardada ao texto
    /// (vários blocos explodidos de uma vez) e transforma os pontos. Sem âncora (desenhos antigos), só com um bloco.
    /// </summary>
    private static void AjustarExplodidas(Transaction tr, List<ObjectId> anexados, List<Matrix3d> transformacoes)
    {
        int vistas = 0, ajustadas = 0;
        foreach (var id in anexados)
        {
            if (id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is MText mt) || XDataCad.Tipo(mt) != TipoParte.Faixa) continue;
            var f = ServicoFaixa.Ler(mt);
            if (f == null) continue;
            vistas++;
            Matrix3d? escolhida = null;
            if (f.TemAncora)
            {
                double tol = Math.Max(1e-6, 1e-3 * mt.TextHeight);
                foreach (var m in transformacoes)
                {
                    var p = new Point3d(f.AncoraX, f.AncoraY, 0).TransformBy(m);
                    if (Math.Abs(p.X - mt.Location.X) <= tol && Math.Abs(p.Y - mt.Location.Y) <= tol) { escolhida = m; break; }
                }
            }
            else if (transformacoes.Count == 1) escolhida = transformacoes[0];
            if (escolhida == null) continue;
            mt.UpgradeOpen();
            ServicoFaixa.Transformar(mt, escolhida.Value);
            ajustadas++;
        }
        Log.Info($"EXPLODE: {transformacoes.Count} bloco(s); {ajustadas} de {vistas} faixa(s) de texto com os pontos transformados.");
    }

    /// <summary>
    /// Descrição da barra ou texto da faixa editado (MTEDIT/DDEDIT): as quebras de linha que o usuário deu
    /// passam para os dados, e o texto regenerado as mantém. O restante da edição volta ao texto gerado.
    /// </summary>
    internal static void GuardarQuebras(Transaction tr, Entity ent)
    {
        var tipo = XDataCad.Tipo(ent);
        if (tipo == TipoParte.Descricao && ent is MText mt)
        {
            var pl = ServicoBarra.BarraDaParte(tr, ent) as Polyline;
            var d = pl == null ? null : XDataCad.LerBarra(pl);
            if (d == null || d.EhTela && d.TelaIdentificada) return; // a tela identificada já tem as 2 linhas dela
            var q = Core.Descricao.QuebrasTexto.Ler(mt.Contents);
            if (Core.Descricao.QuebrasTexto.Iguais(q, d.QuebrasDescricao)) return;
            d.QuebrasDescricao = q;
            if (!pl.IsWriteEnabled) pl.UpgradeOpen();
            XDataCad.Gravar(pl, d);
        }
        else if (tipo == TipoParte.Faixa && (ent is MText || ent is Dimension))
        {
            var f = ServicoFaixa.Ler(ent);
            if (f == null) return;
            // faixa em cota: a descrição é um MText próprio (D63, item 14) — a cota só tem o comprimento. Desenho antigo (ainda sem o
            // MText): a descrição é a parte do texto da cota antes do comprimento
            if (ent is Dimension && ServicoFaixa.DescricaoDaCota(tr, ent) != null) return;
            var q = Core.Descricao.QuebrasTexto.Ler(ent is MText m ? m.Contents : Core.Modelo.TextoFaixa.DescricaoAntiga(((Dimension)ent).DimensionText));
            if (Core.Descricao.QuebrasTexto.Iguais(q, f.Quebras)) return;
            f.Quebras = q;
            if (!ent.IsWriteEnabled) ent.UpgradeOpen();
            XDataCad.Gravar(ent, f);
        }
        else if (tipo == TipoParte.TextoFaixa && ent is MText mtf && ServicoFaixa.FaixaDaParte(tr, ent) is Entity faixa)
        {
            // Enter na descrição da faixa em cota: as quebras do usuário (a quebra automática pela largura não entra no texto)
            var f = ServicoFaixa.Ler(faixa);
            if (f == null) return;
            var q = Core.Descricao.QuebrasTexto.Ler(mtf.Contents);
            if (Core.Descricao.QuebrasTexto.Iguais(q, f.Quebras)) return;
            f.Quebras = q;
            if (!faixa.IsWriteEnabled) faixa.UpgradeOpen();
            XDataCad.Gravar(faixa, f);
        }
    }

    /// <summary>
    /// Faixa copiada junto com uma parte dela (COPY da faixa em cota com a sua descrição, D63 item 14): o GstarCAD traduz os 1005
    /// trocados — a faixa copiada fica apontando para a faixa ORIGINAL no lugar da barra, e a parte copiada para a BARRA no lugar
    /// da faixa copiada (visto no autoteste, 2026-12-01). Só a lista de partes vem traduzida certo. Refaz pelo que é confiável:
    /// a barra é a da faixa original (ou a que ficou na parte copiada) e as partes copiadas listadas voltam a apontar para a cópia.
    /// Sem troca (faixa copiada sozinha, barra copiada junto) não muda nada.
    /// </summary>
    private static void RepararCopiaDeFaixa(Transaction tr, Database db, Entity faixa, HashSet<ObjectId> novos)
    {
        var f = ServicoFaixa.Ler(faixa);
        if (f == null) return;
        string hFaixa = XDataCad.Hex(faixa.ObjectId);
        var partesCopiadas = new List<Entity>();
        foreach (var p in f.Partes)
        {
            var pid = XDataCad.IdDoHandle(db, p);
            if (pid.IsNull || pid.IsErased || !novos.Contains(pid) || !(tr.GetObject(pid, OpenMode.ForRead) is Entity pe)) continue;
            var v = XDataCad.LerVinculo(pe);
            if (v != null && ServicoFaixa.EhParteDeFaixa(v.Tipo)) partesCopiadas.Add(pe);
        }
        if (XDataCad.BarraDoHandle(tr, db, f.HandleBarra) == null)
        {
            Polyline barra = null;
            var oid = XDataCad.IdDoHandle(db, f.HandleBarra);
            if (!oid.IsNull && !oid.IsErased && oid != faixa.ObjectId && tr.GetObject(oid, OpenMode.ForRead) is Entity orig
                && XDataCad.Tipo(orig) == TipoParte.Faixa)
                barra = ServicoFaixa.BarraDaFaixa(tr, orig);
            foreach (var pe in partesCopiadas)
            {
                if (barra != null) break;
                barra = XDataCad.BarraDoHandle(tr, db, XDataCad.LerVinculo(pe).HandleBarra);
            }
            if (barra == null) return;   // sem barra: o caminho normal apaga a faixa órfã
            f.HandleBarra = XDataCad.Hex(barra.ObjectId);
            if (!faixa.IsWriteEnabled) faixa.UpgradeOpen();
            XDataCad.Gravar(faixa, f);
            Log.Info($"Cópia de faixa: referência à barra refeita ({hFaixa} → {f.HandleBarra}; tradução de handles do CAD).");
        }
        foreach (var pe in partesCopiadas)
        {
            var v = XDataCad.LerVinculo(pe);
            if (string.Equals(v.HandleBarra, hFaixa, StringComparison.OrdinalIgnoreCase)) continue;
            v.HandleBarra = hFaixa;
            if (!pe.IsWriteEnabled) pe.UpgradeOpen();
            XDataCad.Gravar(pe, v);
        }
    }

    private static Dictionary<Guid, List<ObjectId>> IndicePorGuid(Database db, Transaction tr)
    {
        var r = new Dictionary<Guid, List<ObjectId>>();
        foreach (var id in Desenho.Entidades<Polyline>(db, tr, incluirBlocos: true))
        {
            var pl = (Polyline)tr.GetObject(id, OpenMode.ForRead);
            var d = XDataCad.LerBarra(pl);
            if (d == null) continue;
            if (!r.TryGetValue(d.Id, out var l)) r[d.Id] = l = new List<ObjectId>();
            l.Add(id);
        }
        return r;
    }
}
