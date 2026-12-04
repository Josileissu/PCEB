using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Cad.Infra;
using DEB.Cad.Relacao;
using DEB.Core.Analise.Objetos;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Motor;

[assembly: Rt.CommandClass(typeof(DEB.Cad.ComandosAnaliseViga))]

namespace DEB.Cad;

/// <summary>
/// ARMVIGAANALISE (D51, 25/11/2026: análise e detalhamento da viga pré-moldada nativos no CAD). Desenha a análise e, abaixo dela,
/// a VIGA ARMADA pelo cálculo (etapa 4: longitudinais, negativas, estribos, aba, dente calculado — o tipo novo do dente vai para o
/// catálogo do ARMDENTES); a cada recálculo os dois são refeitos no mesmo lugar. Sem seleção (Enter / "Nova"):
/// escolhe a viga na janela dos templates (modelo salvo ou valores digitados) e desenha a análise — modelo, seções, tabelas de
/// carga e de parâmetros, envoltória de Vd e Md, flechas — no ponto dado. Selecionando uma tabela de uma análise já desenhada:
/// lê as tabelas (o engenheiro digita as cargas e os parâmetros direto nelas), recalcula e redesenha no mesmo lugar.
/// Cada entidade da análise leva o XData "PCEB_ANALISE" com a id da análise; a viga (valores do template), a origem e a escala
/// ficam num Xrecord do dicionário "PCEB_ANALISE_VIGA". O cálculo e o desenho saem do núcleo (AnaliseViga, DesenhoAnaliseViga).
/// </summary>
public sealed class ComandosAnaliseViga
{
    internal const string App = "PCEB_ANALISE", Dicionario = "PCEB_ANALISE_VIGA";
    private const double EscalaPadrao = 50;

    [Rt.CommandMethod("ARMVIGAANALISE", Rt.CommandFlags.UsePickSet)]
    public void ArmVigaAnalise() => Comandos.Executar("ARMVIGAANALISE", (doc, ed, db, cfg) =>
    {
        var op = new PromptEntityOptions("\nSelecione o detalhamento da viga ou uma tabela da análise, ou [Nova] <Nova>: ") { AllowNone = true };
        op.Keywords.Add("Nova");
        var sel = ed.GetEntity(op);
        if (sel.Status == PromptStatus.OK)
        {
            string id = IdDe(db, sel.ObjectId);
            if (id != null) { Recalcular(ed, db, cfg, id); return; }
            // um detalhamento de viga (bloco): a análise parte dos valores guardados nele (ou do modelo salvo com o nome dele)
            var v0 = ValoresDoDetalhamento(db, sel.ObjectId, out string nomeBloco);
            if (v0 == null)
            {
                ed.WriteMessage(nomeBloco == null ? "\nO objeto não é um detalhamento de viga nem uma análise (ARMVIGAANALISE)."
                    : $"\nO detalhamento \"{nomeBloco}\" não guarda os valores da viga e não há modelo salvo com esse nome: use Nova e escolha os valores.");
                return;
            }
            // sem pedir ponto: a viga armada é refeita no lugar do detalhamento e a análise e a memória vão abaixo dela (pedido do usuário, 30/11/2026)
            AnalisarDetalhamento(ed, db, cfg, sel.ObjectId, v0);
            ed.WriteMessage("\nDigite as cargas nas tabelas e rode ARMVIGAANALISE de novo; os parâmetros da viga ficam na paleta Armadura, aba \"Viga\".");
            return;
        }
        if (sel.Status != PromptStatus.None && sel.Status != PromptStatus.Keyword) return;

        using var f = new FormTemplate();
        f.Selecionar(new TemplateVigaPreMoldada().Id);
        if (CadApp.ShowModalDialog(f) != System.Windows.Forms.DialogResult.OK || f.Escolhido == null) return;
        if (f.Escolhido.Id != new TemplateVigaPreMoldada().Id) { ed.WriteMessage("\nA análise é da viga pré-moldada: escolha o template \"Viga pré-moldada\"."); return; }
        var pt = ed.GetPoint("\nPonto de inserção da viga armada (canto superior esquerdo; a análise e a memória vão abaixo dela):");
        if (pt.Status != PromptStatus.OK) return;
        string nova = Guid.NewGuid().ToString("N");
        Desenhar(ed, db, cfg, nova, f.Valores, new EntradaAnaliseViga(), pt.Value.TransformBy(ed.CurrentUserCoordinateSystem), EscalaPadrao);
        ed.WriteMessage("\nDigite as cargas e os parâmetros nas tabelas e rode ARMVIGAANALISE de novo selecionando uma delas.");
    });

    /// <summary>Lê as tabelas da análise <paramref name="id"/>, apaga o desenho dela e desenha de novo com a entrada lida.</summary>
    internal static void Recalcular(Editor ed, Database db, ConfiguracaoArmadura cfg, string id)
    {
        var dados = LerRegistro(db, id);
        if (dados == null) { ed?.WriteMessage("\nOs dados desta análise não estão no desenho (dicionário PCEB_ANALISE_VIGA)."); return; }
        var erros = new List<string>();
        var ent = EntradaDaAnalise(db, cfg, id, erros);
        foreach (var e in erros) ed?.WriteMessage("\nTabela: " + e);
        var ids = Entidades(db, id);
        // a viga pode ter sido movida depois de desenhada (relato do usuário, 03/12/2026: no "Atualizar viga" ela voltava para o ponto
        // da 1ª inserção): a origem vem do bloco da viga armada como está agora; o ponto gravado só vale se o bloco não existir
        var origem = OrigemAtual(db, ids) ?? dados.Value.Origem;
        Apagar(db, ids);
        Desenhar(ed, db, cfg, id, dados.Value.Valores, ent, origem, dados.Value.Escala);
    }

    /// <summary>
    /// Origem atual da análise: a posição do bloco da viga armada (entre <paramref name="ids"/>) menos o deslocamento gravado nele
    /// (<see cref="ValoresNoBloco"/>); null se a análise não tem viga armada (o cálculo falhou) ou o bloco não traz os valores.
    /// </summary>
    internal static Point3d? OrigemAtual(Database db, IEnumerable<ObjectId> ids)
    {
        using var tr = db.TransactionManager.StartTransaction();
        try
        {
            foreach (var oid in ids)
                if (tr.GetObject(oid, OpenMode.ForRead) is BlockReference br &&
                    ValoresNoBloco.Ler(tr, (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead)) is { } g)
                    return br.Position - g.Deslocamento;
            return null;
        }
        finally { tr.Commit(); }   // leitura: sempre Commit (armadilha do GstarCAD)
    }

    /// <summary>A entrada da análise <paramref name="id"/> lida das tabelas dela no desenho (o que o engenheiro digitou).</summary>
    internal static EntradaAnaliseViga EntradaDaAnalise(Database db, ConfiguracaoArmadura cfg, string id, List<string> erros)
    {
        var tabelas = new List<(string, List<string[]>)>();
        var ids = Entidades(db, id);
        using (var tr = db.TransactionManager.StartTransaction())
        {
            foreach (var oid in ids)
                // a relação do aço da viga também leva PCEB_ANALISE (para sair junto no recálculo), mas não é tabela de carga
                if (tr.GetObject(oid, OpenMode.ForRead) is Table t && ServicoRA.Opcoes(t, cfg) == null)
                {
                    var linhas = new List<string[]>();
                    for (int l = 1; l < t.Rows.Count; l++)
                        linhas.Add(Enumerable.Range(0, t.Columns.Count).Select(c => TabelasAnaliseViga.TextoCelula(t.Cells[l, c].TextString)).ToArray());
                    tabelas.Add((TabelasAnaliseViga.TextoCelula(t.Cells[0, 0].TextString), linhas));
                }
            tr.Commit();
        }
        return TabelasAnaliseViga.Ler(tabelas, erros);
    }

    /// <summary>Ids das análises de viga guardadas no desenho (chaves do dicionário PCEB_ANALISE_VIGA).</summary>
    internal static List<string> Analises(Database db)
    {
        var l = new List<string>();
        using var tr = db.TransactionManager.StartTransaction();
        try
        {
            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (!nod.Contains(Dicionario)) return l;
            var dic = (DBDictionary)tr.GetObject(nod.GetAt(Dicionario), OpenMode.ForRead);
            foreach (DBDictionaryEntry e in dic) l.Add(e.Key);
            return l;
        }
        finally { tr.Commit(); }
    }

    /// <summary>Roda a análise, desenha, marca as entidades e grava o registro (viga, origem, escala).</summary>
    internal static List<ObjectId> Desenhar(Editor ed, Database db, ConfiguracaoArmadura cfg, string id, ValoresTemplate v, EntradaAnaliseViga ent,
        Point3d origem, double escala)
    {
        ResultadoAnaliseViga r;
        try { r = AnaliseViga.Rodar(v, ent); }
        catch (ArgumentException ex) { ed?.WriteMessage("\nAnálise: " + ex.Message); return new List<ObjectId>(); }
        // o dimensionamento sai da mesma análise: a memória (no espaço reservado) e a viga armada vêm do mesmo resultado (D26)
        ResultadoCalculoViga calc = null;
        try
        {
            var cat = TemplateVigaPreMoldada.CatalogoDentes;
            calc = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v, cat), null, cat, r, secao: TemplateVigaPreMoldada.SecaoDaViga(v, cat));   // D57: a seção como polígono
        }
        catch (Exception ex) { Log.Erro("ARMVIGAANALISE cálculo", ex); ed?.WriteMessage("\nDimensionamento: " + ex.Message); }
        var des = DesenhoAnaliseViga.Gerar(r, ent, v, UnidadesAnalise.DoCad(cfg), null, escala, cfg.AlturaTextoMm, calc);
        double cpu = Desenho.CmPorUnidade(db, cfg);
        double folga = 6 * escala / cpu;
        // ---- arranjo (pedido do usuário, 30/11/2026): a viga armada fica na origem (no lugar do detalhamento, quando a análise parte
        //      de um), a análise logo abaixo dela e a memória de cálculo abaixo da análise
        double fundoViga = origem.Y + folga;   // sem viga armada: a análise começa na origem
        if (calc != null)
            try { fundoViga = ArmarViga(ed, db, cfg, id, v, calc, origem); }
            catch (Exception ex)
            {
                Log.Erro("ARMVIGAANALISE detalhamento", ex);
                ed?.WriteMessage("\nNão foi possível desenhar a viga armada: " + ex.Message);
            }
        List<ObjectId> ids;
        double fundoAnalise;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ids = new List<ObjectId>();
            ComandosTemplate.Desenhar(tr, db, cfg, des, origem, atualizarRA: false, entidades: ids);
            GarantirRegApp(db, tr);
            // a altura real da análise (tabelas preenchidas) só se conhece depois de desenhada: desce tudo para o topo ficar abaixo da viga
            var (topo, fundo) = Extensao(tr, ids);
            double dy = topo > double.MinValue ? (fundoViga - folga) - topo : 0;
            var mover = Matrix3d.Displacement(new Vector3d(0, dy, 0));
            foreach (var oid in ids)
            {
                var e = (Entity)tr.GetObject(oid, OpenMode.ForWrite);
                if (Math.Abs(dy) > 1e-9) e.TransformBy(mover);
                using var rb = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App), new TypedValue((int)DxfCode.ExtendedDataAsciiString, id));
                e.XData = rb;
            }
            fundoAnalise = fundo < double.MaxValue ? fundo + dy : fundoViga - folga;
            GravarRegistro(db, tr, id, v, origem, escala);
            tr.Commit();
        }
        // ---- memória de cálculo abaixo da análise, marcada com a id da análise
        try
        {
            var mem = DesenhoAnaliseViga.Memoria(r, ent, calc, v, UnidadesAnalise.DoCad(cfg), escala, cfg.AlturaTextoMm);
            using var tr = db.TransactionManager.StartTransaction();
            var idsMem = new List<ObjectId>();
            ComandosTemplate.Desenhar(tr, db, cfg, mem, new Point3d(origem.X, fundoAnalise - folga, origem.Z), atualizarRA: false, entidades: idsMem);
            foreach (var oid in idsMem)
            {
                var e = (Entity)tr.GetObject(oid, OpenMode.ForWrite);
                using var rb = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App), new TypedValue((int)DxfCode.ExtendedDataAsciiString, id));
                e.XData = rb;
            }
            tr.Commit();
        }
        catch (Exception ex)
        {
            Log.Erro("ARMVIGAANALISE memória", ex);
            ed?.WriteMessage("\nNão foi possível desenhar a memória de cálculo: " + ex.Message);
        }
        if (ed != null)
        {
            var u = UnidadesAnalise.DoCad(cfg);
            ed.WriteMessage($"\nAnálise da viga {v["Nome"]}: Md,máx = {u.Texto("kN·m", r.MdMax)}; Md,mín = {u.Texto("kN·m", r.MdMin)}; " +
                            $"Vd,máx = {u.Texto("kN", r.VdMax)} ({string.Join(" + ", r.Modelos.Select(m => m.Nome))}).");
            foreach (var a in des.Avisos) ed.WriteMessage("\nAviso: " + a);
        }
        return ids;
    }

    /// <summary>Topo e fundo (y, unidades do desenho) das entidades; (MinValue, MaxValue) se nenhuma tem extensão.</summary>
    private static (double Topo, double Fundo) Extensao(Transaction tr, IEnumerable<ObjectId> ids)
    {
        double topo = double.MinValue, fundo = double.MaxValue;
        foreach (var oid in ids)
            if (tr.GetObject(oid, OpenMode.ForRead) is Entity e)
                try { var x = e.GeometricExtents; topo = Math.Max(topo, x.MaxPoint.Y); fundo = Math.Min(fundo, x.MinPoint.Y); } catch (Exception) { }
        return (topo, fundo);
    }

    /// <summary>
    /// Calcula a viga com a envoltória da análise, grava os dentes calculados no catálogo do usuário (ARMDENTES; mesmo nome =
    /// substitui) e desenha o detalhamento da proposta em <paramref name="pt"/>; o bloco do detalhamento leva a id da análise. O de
    /// um desenho anterior da mesma análise já foi apagado com as outras entidades dela (e a definição do bloco sem inserções sai).
    /// </summary>
    /// <returns>O y (unidades do desenho) do fundo da viga armada desenhada, para a memória ir abaixo dela.</returns>
    internal static double ArmarViga(Editor ed, Database db, ConfiguracaoArmadura cfg, string id, ValoresTemplate v, ResultadoCalculoViga calc, Point3d pt)
    {
        double fundo = pt.Y;
        var cat = TemplateVigaPreMoldada.CatalogoDentes;
        if (calc.DentesPropostos.Count > 0)
        {
            // o catálogo do usuário + os tipos que a viga usa (se faltarem) + os calculados
            var baseCat = Plugin.Config.Dentes.Concat(cat.Where(t => Plugin.Config.Dentes.All(u => u.Nome != t.Nome))).ToList();
            var novo = calc.CatalogoComPropostos(baseCat);
            Plugin.Config.Dentes = novo;
            TemplateVigaPreMoldada.CatalogoDentes = novo;
            Plugin.SalvarConfig();
            ed?.WriteMessage($"\nCatálogo de dentes (ARMDENTES): {string.Join(", ", calc.DentesPropostos.Select(t => t.Nome))} gravado(s).");
        }
        var res = new TemplateVigaPreMoldada().Gerar(calc.Proposta, cfg);
        // res.PosicaoRA vem do template: a coluna da relação do aço é definida no núcleo (D26); o CAD só a desenha
        var desenhadas = new List<ObjectId>();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ComandosTemplate.Desenhar(tr, db, cfg, res, pt, atualizarRA: true, entidades: desenhadas,
                template: new TemplateVigaPreMoldada(), valores: calc.Proposta);
            tr.Commit();
        }
        // a referência nova do bloco só aparece em GetBlockReferenceIds depois do commit (armadilha do AGENTS.md): marca noutra transação
        using (var tr = db.TransactionManager.StartTransaction())
        {
            GarantirRegApp(db, tr);
            ObjectId idRA = TabelaRA(tr, desenhadas, cfg, res.Detalhamento);
            if (!idRA.IsNull)
            {
                MarcarAnalise(tr, idRA, id);
                // a relação fica fora do bloco: o fundo da viga armada também é o fundo dela
                try { fundo = Math.Min(fundo, ((Entity)tr.GetObject(idRA, OpenMode.ForRead)).GeometricExtents.MinPoint.Y); } catch (Exception) { }
            }
            if (!string.IsNullOrEmpty(res.Detalhamento))
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                if (bt.Has(res.Detalhamento))
                {
                    var def = (BlockTableRecord)tr.GetObject(bt[res.Detalhamento], OpenMode.ForRead);
                    foreach (ObjectId rid in def.GetBlockReferenceIds(true, false))
                    {
                        if (rid.IsErased) continue;
                        // a altura da relação só é conhecida depois de preenchida no CAD: produção e notas descem para baixo dela
                        PosicionarNotasAbaixoRA(tr, db, cfg, res, idRA, rid);
                        AjustarColunaDetalhes(tr, db, cfg, res, idRA, rid);
                        var br = (Entity)tr.GetObject(rid, OpenMode.ForWrite);
                        try { fundo = Math.Min(fundo, br.GeometricExtents.MinPoint.Y); } catch (Exception) { }
                        using var rb = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App), new TypedValue((int)DxfCode.ExtendedDataAsciiString, id));
                        br.XData = rb;
                    }
                }
            }
            tr.Commit();
        }
        ed?.WriteMessage($"\nViga armada: {string.Join("; ", calc.ResumoProposta())}.");
        foreach (var a in calc.Avisos.Concat(res.Avisos).Distinct()) ed?.WriteMessage("\nAviso: " + a);
        int conferir = calc.Verificacoes.Count(x => x.Situacao != Core.Normas.Verificacao.SituacaoVerificacao.Ok);
        if (conferir > 0) ed?.WriteMessage($"\n{conferir} verificação(ões) para conferir ou que não atendem (memória de cálculo, abaixo da viga).");
        return fundo;
    }

    /// <summary>
    /// Valores de viga pré-moldada de um detalhamento selecionado: os guardados no bloco (ARMTEMPLATE, importação e ARMVIGAANALISE a
    /// partir da 0.1.50) ou, nos antigos, o modelo salvo com o nome do bloco. Null se não é viga ou não há valores.
    /// </summary>
    internal static ValoresTemplate ValoresDoDetalhamento(Database db, ObjectId oid, out string nomeBloco)
    {
        nomeBloco = null;
        using var tr = db.TransactionManager.StartTransaction();
        try
        {
            if (!(tr.GetObject(oid, OpenMode.ForRead) is BlockReference br)) return null;
            var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
            nomeBloco = btr.Name;
            var g = ValoresNoBloco.Ler(tr, btr);
            var t = new TemplateVigaPreMoldada();
            if (g != null) return g.Value.TemplateId == t.Id ? g.Value.Valores : null;
            var arq = ModelosTemplates.Obter(t);
            return arq.Obter(btr.Name) != null ? arq.Valores(t, btr.Name) : null;
        }
        finally { tr.Commit(); }
    }

    /// <summary>
    /// A análise a partir de um detalhamento: a viga armada pelo cálculo é refeita no lugar do bloco (mesma origem) e a análise e a
    /// memória entram abaixo dela, sem pedir ponto (pedido do usuário, 30/11/2026).
    /// </summary>
    internal static string AnalisarDetalhamento(Editor ed, Database db, ConfiguracaoArmadura cfg, ObjectId bloco, ValoresTemplate v)
    {
        string id = Guid.NewGuid().ToString("N");
        string nomeAntigo;
        Point3d origem;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var br = (BlockReference)tr.GetObject(bloco, OpenMode.ForRead);
            nomeAntigo = ServicoRA.NomeBloco(tr, br);
            var g = ValoresNoBloco.Ler(tr, (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead));
            origem = br.Position - (g?.Deslocamento ?? new Vector3d());
            tr.Commit();
        }
        ApagarTabelaRA(db, cfg, nomeAntigo);
        Apagar(db, new[] { bloco });
        Desenhar(ed, db, cfg, id, v, new EntradaAnaliseViga(), origem, EscalaPadrao);
        return id;
    }

    /// <summary>A viga do objeto selecionado para a paleta: (id da análise ou bloco do detalhamento, valores); null se não é viga.</summary>
    internal static (string Analise, ObjectId Bloco, ValoresTemplate Valores)? VigaDoObjeto(Database db, ObjectId oid)
    {
        if (!Legivel(db, oid)) return null;
        string id = IdDe(db, oid);
        if (id != null) { var reg = LerRegistro(db, id); return reg == null ? ((string, ObjectId, ValoresTemplate)?)null : (id, ObjectId.Null, reg.Value.Valores); }
        var v = ValoresDoDetalhamento(db, oid, out _);
        return v == null ? ((string, ObjectId, ValoresTemplate)?)null : (null, oid, v);
    }

    /// <summary>
    /// Atualiza a viga com valores novos (paleta "Viga"): numa análise, grava os valores e recalcula tudo no lugar (análise, viga
    /// armada, memória); num detalhamento solto, redesenha o detalhamento no lugar dele (a origem acompanha o bloco, se foi movido).
    /// </summary>
    internal static void AtualizarViga(Editor ed, Database db, ConfiguracaoArmadura cfg, string analise, ObjectId bloco, ValoresTemplate v)
    {
        var erros = CatalogoTemplates.Validar(new TemplateVigaPreMoldada(), v);
        if (erros.Count > 0) { ed?.WriteMessage("\nValores inválidos: " + string.Join(" ", erros)); return; }
        if (analise != null)
        {
            var reg = LerRegistro(db, analise);
            if (reg == null) { ed?.WriteMessage("\nA análise não está mais no desenho."); return; }
            using (var tr = db.TransactionManager.StartTransaction())
            {
                GravarRegistro(db, tr, analise, v, reg.Value.Origem, reg.Value.Escala);
                tr.Commit();
            }
            Recalcular(ed, db, cfg, analise);
            return;
        }
        if (bloco.IsNull || bloco.IsErased) { ed?.WriteMessage("\nO detalhamento não está mais no desenho."); return; }
        Point3d origem;
        string nomeAntigo;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var br = (BlockReference)tr.GetObject(bloco, OpenMode.ForRead);
            nomeAntigo = ServicoRA.NomeBloco(tr, br);
            var g = ValoresNoBloco.Ler(tr, (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead));
            origem = br.Position - (g?.Deslocamento ?? new Vector3d());
            tr.Commit();
        }
        ApagarTabelaRA(db, cfg, nomeAntigo);
        Apagar(db, new[] { bloco });
        var t = new TemplateVigaPreMoldada();
        var res = t.Gerar(v, cfg);
        var desenhadas = new List<ObjectId>();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ComandosTemplate.Desenhar(tr, db, cfg, res, origem, atualizarRA: true, entidades: desenhadas, template: t, valores: v);
            tr.Commit();
        }
        ArrumarRelacaoENotas(db, cfg, res, desenhadas);
        ed?.WriteMessage($"\nDetalhamento \"{res.Detalhamento}\" atualizado.");
        foreach (var a in res.Avisos) ed?.WriteMessage("\nAviso: " + a);
    }

    /// <summary>ARMVIGAATUALIZAR: aplica os valores editados na paleta "Viga" (o botão "Atualizar viga" chama este comando).</summary>
    [Rt.CommandMethod("ARMVIGAATUALIZAR")]
    public void ArmVigaAtualizar() => Comandos.Executar("ARMVIGAATUALIZAR", (doc, ed, db, cfg) =>
    {
        var p = Paleta.PaletaViga.Pendente;
        Paleta.PaletaViga.Pendente = null;
        if (p == null) { ed.WriteMessage("\nNada para atualizar: edite os parâmetros na paleta Armadura, aba \"Viga\"."); return; }
        AtualizarViga(ed, db, cfg, p.Value.Analise, p.Value.Bloco, p.Value.Valores);
    });

    /// <summary>
    /// ARMVIGACOPIAR (pedido do usuário, 30/11/2026): copia uma viga com outro nome. Numa análise, a cópia é uma análise nova com os
    /// mesmos valores e as cargas lidas das tabelas (viga armada, análise e memória refeitas no ponto escolhido); num detalhamento
    /// solto, o detalhamento é refeito com o nome novo. O original fica como está.
    /// </summary>
    [Rt.CommandMethod("ARMVIGACOPIAR", Rt.CommandFlags.UsePickSet)]
    public void ArmVigaCopiar() => Comandos.Executar("ARMVIGACOPIAR", (doc, ed, db, cfg) =>
    {
        var sel = ed.GetEntity("\nSelecione a viga a copiar (detalhamento ou uma tabela da análise): ");
        if (sel.Status != PromptStatus.OK) return;
        var viga = VigaDoObjeto(db, sel.ObjectId);
        if (viga == null) { ed.WriteMessage("\nO objeto não é um detalhamento de viga nem uma análise (ARMVIGACOPIAR)."); return; }
        var (analise, _, v) = viga.Value;
        string atual = (v["Nome"] ?? "").Trim();
        var ps = ed.GetString(new PromptStringOptions($"\nNome da cópia (a viga atual é \"{atual}\"): ") { AllowSpaces = true });
        if (ps.Status != PromptStatus.OK) return;
        string nome = (ps.StringResult ?? "").Trim();
        if (nome.Length == 0) { ed.WriteMessage("\nNome vazio: nada copiado."); return; }
        if (string.Equals(nome, atual, StringComparison.OrdinalIgnoreCase)) { ed.WriteMessage("\nO nome da cópia tem de ser outro."); return; }
        var pt = ed.GetPoint("\nPonto de inserção da cópia (canto superior esquerdo da viga armada):");
        if (pt.Status != PromptStatus.OK) return;
        var origem = pt.Value.TransformBy(ed.CurrentUserCoordinateSystem);
        v["Nome"] = nome;
        if (analise != null)
        {
            var reg = LerRegistro(db, analise);
            var erros = new List<string>();
            var ent = EntradaDaAnalise(db, cfg, analise, erros);
            foreach (var e in erros) ed.WriteMessage("\nTabela: " + e);
            Desenhar(ed, db, cfg, Guid.NewGuid().ToString("N"), v, ent, origem, reg?.Escala ?? EscalaPadrao);
            ed.WriteMessage($"\nViga \"{atual}\" copiada como \"{nome}\", com a análise e as cargas dela.");
            return;
        }
        var t = new TemplateVigaPreMoldada();
        var res = t.Gerar(v, cfg);
        var desenhadas = new List<ObjectId>();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ComandosTemplate.Desenhar(tr, db, cfg, res, origem, atualizarRA: true, entidades: desenhadas, template: t, valores: v);
            tr.Commit();
        }
        ArrumarRelacaoENotas(db, cfg, res, desenhadas);
        ed.WriteMessage($"\nDetalhamento \"{atual}\" copiado como \"{res.Detalhamento}\".");
        foreach (var a in res.Avisos) ed.WriteMessage("\nAviso: " + a);
    });

    // ------------------------------------------------------------------ relação do aço do detalhamento

    /// <summary>A relação parcial criada pelo template para este detalhamento (null = não foi desenhada).</summary>
    private static ObjectId TabelaRA(Transaction tr, IEnumerable<ObjectId> entidades, ConfiguracaoArmadura cfg, string nome) =>
        entidades.Select(oid => tr.GetObject(oid, OpenMode.ForRead) as Table)
            .FirstOrDefault(t => t != null && ServicoRA.Opcoes(t, cfg) is { } op &&
                op.Blocos.Any(b => string.Equals(b, nome, StringComparison.OrdinalIgnoreCase)))?.ObjectId ?? ObjectId.Null;

    /// <summary>
    /// Depois do commit do desenho de um detalhamento de viga (ARMTEMPLATE, janela, paleta): a relação do aço em cima, produção e
    /// notas abaixo dela e os detalhes típicos à direita. Sem isso as notas ficam onde o template as pôs, acima da relação.
    /// </summary>
    internal static void ArrumarRelacaoENotas(Database db, ConfiguracaoArmadura cfg, ResultadoTemplate res, IEnumerable<ObjectId> desenhadas)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var idRA = TabelaRA(tr, desenhadas, cfg, res.Detalhamento);
        var rid = ReferenciaDeBloco(tr, db, res.Detalhamento);
        PosicionarNotasAbaixoRA(tr, db, cfg, res, idRA, rid);
        AjustarColunaDetalhes(tr, db, cfg, res, idRA, rid);
        tr.Commit();
    }

    private static ObjectId ReferenciaDeBloco(Transaction tr, Database db, string nome)
    {
        if (string.IsNullOrEmpty(nome)) return ObjectId.Null;
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (!bt.Has(nome)) return ObjectId.Null;
        var def = (BlockTableRecord)tr.GetObject(bt[nome], OpenMode.ForRead);
        return def.GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault(oid => !oid.IsErased);
    }

    /// <summary>
    /// O núcleo marca as notas e a produção com grupos lógicos no XData; o CAD mede a altura REAL da relação depois de
    /// preencher a tabela e desloca cada grupo inteiro: produção 2 alturas de texto abaixo da relação, notas 2 alturas
    /// abaixo da produção. Nada de procurar texto por prefixo ou filtrar por X — linhas recuadas e "NOTES:" também vão.
    /// </summary>
    private static void PosicionarNotasAbaixoRA(Transaction tr, Database db, ConfiguracaoArmadura cfg, ResultadoTemplate res,
        ObjectId idRA, ObjectId idBloco)
    {
        if (idRA.IsNull || idBloco.IsNull) return;
        var ra = tr.GetObject(idRA, OpenMode.ForRead) as Table;
        var br = tr.GetObject(idBloco, OpenMode.ForRead) as BlockReference;
        if (ra == null || br == null) return;
        var def = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForWrite);
        double cpu = Desenho.CmPorUnidade(db, cfg);
        double h = cfg.AlturaTexto(cpu, res.Escala > 0 ? res.Escala : cfg.Escala);

        // A tabela da relação do aço fica FORA do bloco; o bloco é inserido na origem do desenho. Medir as entidades
        // dentro da definição dá coordenadas relativas ao bloco; trazer a relação para esse sistema antes de comparar.
        Point3d pRA = new Point3d(ra.Position.X - br.Position.X, ra.Position.Y - br.Position.Y, 0);
        double fundoRA = pRA.Y;
        try { var ext = ra.GeometricExtents; fundoRA = ext.MinPoint.Y - br.Position.Y; } catch (Exception) { }
        if (!(fundoRA < pRA.Y)) fundoRA = pRA.Y - Math.Max(1, ra.Rows.Count) * 2 * h;

        double? xColuna = null;
        foreach (ObjectId oid in def)
        {
            var e = tr.GetObject(oid, OpenMode.ForRead) as Entity;
            if (e != null && XDataCad.GrupoTemplate(e) == ResultadoTemplate.GrupoProducao) { xColuna = e.GeometricExtents.MinPoint.X; break; }
        }
        if (!xColuna.HasValue) return;

        // Move cada grupo de uma vez; o deslocamento vertical depende da altura real da produção já reposicionada.
        double topoAtual = double.MaxValue;
        foreach (ObjectId oid in def)
        {
            var e = tr.GetObject(oid, OpenMode.ForRead) as Entity;
            if (e != null && XDataCad.GrupoTemplate(e) == ResultadoTemplate.GrupoProducao)
                try { topoAtual = Math.Min(topoAtual, e.GeometricExtents.MaxPoint.Y); } catch (Exception) { }
        }
        double dyProd = topoAtual == double.MaxValue ? 0 : (fundoRA - 2 * h) - topoAtual;
        MoverGrupo(tr, def, ResultadoTemplate.GrupoProducao, new Vector3d(pRA.X - xColuna.Value, dyProd, 0));

        double fundoProd = double.MaxValue;
        foreach (ObjectId oid in def)
        {
            var e = tr.GetObject(oid, OpenMode.ForRead) as Entity;
            if (e == null || XDataCad.GrupoTemplate(e) != ResultadoTemplate.GrupoProducao) continue;
            try { fundoProd = Math.Min(fundoProd, e.GeometricExtents.MinPoint.Y); } catch (Exception) { }
        }
        if (fundoProd == double.MaxValue) fundoProd = fundoRA - 2 * h;
        MoverGrupo(tr, def, ResultadoTemplate.GrupoNotas, new Vector3d(0, fundoProd - 2 * h - NotasMaisAltas(tr, def), 0));
    }

    /// <summary>
    /// A coluna dos detalhes típicos começa à direita da MAIOR borda real entre relação/resumo, produção e notas, mais
    /// 5 alturas de texto. As larguras só são conhecidas depois de empilhar e preencher as tabelas no CAD; por isso os
    /// blocos dos detalhes (camada ARM-DETALHE-TIPICO) são deslocados aqui, no recálculo e na paleta.
    /// </summary>
    private static void AjustarColunaDetalhes(Transaction tr, Database db, ConfiguracaoArmadura cfg, ResultadoTemplate res,
        ObjectId idRA, ObjectId idBloco)
    {
        if (idBloco.IsNull) return;
        var br = tr.GetObject(idBloco, OpenMode.ForRead) as BlockReference;
        if (br == null) return;
        var def = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForWrite);
        double cpu = Desenho.CmPorUnidade(db, cfg);
        double h = cfg.AlturaTexto(cpu, res.Escala > 0 ? res.Escala : cfg.Escala);

        double direita = double.MinValue;
        if (!idRA.IsNull && tr.GetObject(idRA, OpenMode.ForRead) is Table ra)
            try { direita = Math.Max(direita, ra.GeometricExtents.MaxPoint.X - br.Position.X); } catch (Exception) { }

        var detalhes = new List<Entity>();
        double esquerdaDetalhes = double.MaxValue;
        foreach (ObjectId oid in def)
        {
            var e = tr.GetObject(oid, OpenMode.ForRead) as Entity;
            if (e == null) continue;
            var g = XDataCad.GrupoTemplate(e);
            if (g == ResultadoTemplate.GrupoProducao || g == ResultadoTemplate.GrupoNotas)
            {
                // tabela dentro da definição do bloco: GeometricExtents não é confiável; a largura das colunas é
                if (e is Table tp) direita = Math.Max(direita, tp.Position.X + tp.Width);
                else try { direita = Math.Max(direita, e.GeometricExtents.MaxPoint.X); } catch (Exception) { }
            }
            if (e.Layer != "ARM-DETALHE-TIPICO") continue;
            detalhes.Add(e);
            try { esquerdaDetalhes = Math.Min(esquerdaDetalhes, e.GeometricExtents.MinPoint.X); } catch (Exception) { }
        }
        if (detalhes.Count == 0 || direita == double.MinValue) return;
        if (esquerdaDetalhes == double.MaxValue)
        {
            var primeiro = detalhes.OfType<BlockReference>().FirstOrDefault();
            if (primeiro == null) return;
            esquerdaDetalhes = primeiro.Position.X;
        }

        double dx = (direita + 5 * h) - esquerdaDetalhes;
        if (Math.Abs(dx) < 1e-9) return;
        var move = Matrix3d.Displacement(new Vector3d(dx, 0, 0));
        foreach (var e in detalhes)
        {
            if (!e.IsWriteEnabled) e.UpgradeOpen();
            e.TransformBy(move);
        }
    }

    private static double NotasMaisAltas(Transaction tr, BlockTableRecord def)
    {
        double y = double.MinValue;
        foreach (ObjectId oid in def)
            if (tr.GetObject(oid, OpenMode.ForRead) is Entity e && XDataCad.GrupoTemplate(e) == ResultadoTemplate.GrupoNotas)
                try { y = Math.Max(y, e.GeometricExtents.MaxPoint.Y); } catch (Exception) { }
        return y == double.MinValue ? 0 : y;
    }

    private static void MoverGrupo(Transaction tr, BlockTableRecord def, string grupo, Vector3d v)
    {
        if (v.IsZeroLength()) return;
        var move = Matrix3d.Displacement(v);
        foreach (ObjectId oid in def)
        {
            var e = tr.GetObject(oid, OpenMode.ForRead) as Entity;
            if (e == null || XDataCad.GrupoTemplate(e) != grupo) continue;
            if (!e.IsWriteEnabled) e.UpgradeOpen();
            e.TransformBy(move);
        }
    }

    /// <summary>Remove a relação parcial gerada para um detalhamento solto antes de redesenhá-lo (paleta "Viga").</summary>
    private static void ApagarTabelaRA(Database db, ConfiguracaoArmadura cfg, string nome)
    {
        if (string.IsNullOrEmpty(nome)) return;
        using var tr = db.TransactionManager.StartTransaction();
        foreach (var oid in Desenho.Entidades<Table>(db, tr))
        {
            var t = (Table)tr.GetObject(oid, OpenMode.ForRead);
            if (ServicoRA.Opcoes(t, cfg) is not { } op || !op.NomeNoTitulo || op.Blocos.Count != 1 ||
                !string.Equals(op.Blocos[0], nome, StringComparison.OrdinalIgnoreCase)) continue;
            ServicoRA.ApagarDetalhes(tr, t, cfg);
            if (!t.IsWriteEnabled) t.UpgradeOpen();
            t.Erase();
        }
        tr.Commit();
    }

    private static void MarcarAnalise(Transaction tr, ObjectId oid, string id)
    {
        if (!(tr.GetObject(oid, OpenMode.ForWrite) is Entity e)) return;
        using var rb = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App), new TypedValue((int)DxfCode.ExtendedDataAsciiString, id));
        e.XData = rb;
    }

    // ------------------------------------------------------------------ marcação e registro no desenho

    /// <summary>
    /// O objeto ainda pode ser lido neste desenho? A seleção implícita (paleta "Viga") pode trazer o id de um objeto já apagado (a análise
    /// redesenhada, um UNDO) ou de outro banco; no GstarCAD o GetObject desse id devolve null em vez de lançar — era o
    /// NullReferenceException do log (PaletaViga.Recarregar → VigaDoObjeto → IdDe, 27/11/2026).
    /// </summary>
    internal static bool Legivel(Database db, ObjectId oid) => !oid.IsNull && oid.IsValid && !oid.IsErased && oid.Database == db;

    /// <summary>Id da análise gravado no XData do objeto; null se o objeto não é de uma análise (sem o XData) ou não pode ser lido.</summary>
    internal static string IdDe(Database db, ObjectId oid)
    {
        if (!Legivel(db, oid)) return null;
        using var tr = db.TransactionManager.StartTransaction();
        try
        {
            var o = tr.GetObject(oid, OpenMode.ForRead, false);
            if (o == null) return null;
            using var rb = o.GetXDataForApplication(App);
            return rb?.AsArray().Where(tv => tv.TypeCode == (short)DxfCode.ExtendedDataAsciiString).Select(tv => tv.Value as string).FirstOrDefault();
        }
        finally { tr.Commit(); }   // leitura: sempre Commit (armadilha do GstarCAD)
    }

    /// <summary>Entidades da análise <paramref name="id"/> no espaço do modelo e nos layouts.</summary>
    internal static List<ObjectId> Entidades(Database db, string id)
    {
        var l = new List<ObjectId>();
        using var tr = db.TransactionManager.StartTransaction();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        foreach (ObjectId btrId in bt)
        {
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (!btr.IsLayout) continue;
            foreach (ObjectId oid in btr)
            {
                var o = tr.GetObject(oid, OpenMode.ForRead);
                using var rb = o.GetXDataForApplication(App);
                if (rb != null && rb.AsArray().Any(tv => tv.TypeCode == (short)DxfCode.ExtendedDataAsciiString && (tv.Value as string) == id)) l.Add(oid);
            }
        }
        tr.Commit();
        return l;
    }

    internal static void Apagar(Database db, IEnumerable<ObjectId> ids)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var defs = new List<ObjectId>();
        foreach (var oid in ids)
        {
            if (oid.IsErased) continue;
            var o = tr.GetObject(oid, OpenMode.ForWrite);
            if (o is BlockReference br) defs.Add(br.BlockTableRecord);
            o.Erase();
        }
        // o detalhamento refeito volta com o mesmo nome: a definição antiga sai se ninguém mais a usa
        foreach (var d in defs.Distinct())
        {
            if (d.IsNull || d.IsErased) continue;
            var btr = (BlockTableRecord)tr.GetObject(d, OpenMode.ForRead, true);
            if (btr.IsLayout || btr.IsErased) continue;
            // inserções que restam (as desta análise já foram apagadas acima)
            bool usada = btr.GetBlockReferenceIds(true, false).Cast<ObjectId>().Any(rid => !rid.IsErased);
            if (!usada) { btr.UpgradeOpen(); btr.Erase(); }
        }
        tr.Commit();
    }

    private static void GarantirRegApp(Database db, Transaction tr)
    {
        var t = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
        if (t.Has(App)) return;
        t.UpgradeOpen();
        var r = new RegAppTableRecord { Name = App };
        t.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    // Xrecord da análise: 10 = origem, 40 = escala; depois, para cada parâmetro do template, 1 = nome e 3 = valor em pedaços de 200
    internal static void GravarRegistro(Database db, Transaction tr, string id, ValoresTemplate v, Point3d origem, double escala)
    {
        var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForWrite);
        DBDictionary dic;
        if (nod.Contains(Dicionario)) dic = (DBDictionary)tr.GetObject(nod.GetAt(Dicionario), OpenMode.ForWrite);
        else { dic = new DBDictionary(); nod.SetAt(Dicionario, dic); tr.AddNewlyCreatedDBObject(dic, true); }
        var tvs = new List<TypedValue> { new TypedValue((int)DxfCode.XCoordinate, origem), new TypedValue((int)DxfCode.Real, escala) };
        tvs.AddRange(ValoresNoBloco.Parametros(v));
        using var rb = new ResultBuffer(tvs.ToArray());
        if (dic.Contains(id)) ((Xrecord)tr.GetObject(dic.GetAt(id), OpenMode.ForWrite)).Data = rb;
        else { var xr = new Xrecord { Data = rb }; dic.SetAt(id, xr); tr.AddNewlyCreatedDBObject(xr, true); }
    }

    internal static (ValoresTemplate Valores, Point3d Origem, double Escala)? LerRegistro(Database db, string id)
    {
        using var tr = db.TransactionManager.StartTransaction();
        try
        {
            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (!nod.Contains(Dicionario)) return null;
            var dic = (DBDictionary)tr.GetObject(nod.GetAt(Dicionario), OpenMode.ForRead);
            if (!dic.Contains(id)) return null;
            var xr = (Xrecord)tr.GetObject(dic.GetAt(id), OpenMode.ForRead);
            using var rb = xr.Data;
            var arr = rb.AsArray();
            var v = ValoresNoBloco.LerParametros(arr, new TemplateVigaPreMoldada().Parametros);
            Point3d origem = arr.Where(t => t.TypeCode == (short)DxfCode.XCoordinate).Select(t => (Point3d)t.Value).FirstOrDefault();
            double escala = arr.Where(t => t.TypeCode == (short)DxfCode.Real).Select(t => Convert.ToDouble(t.Value)).DefaultIfEmpty(EscalaPadrao).First();
            return (v, origem, escala);
        }
        finally { tr.Commit(); }
    }
}
