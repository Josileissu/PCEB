using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Cad.Barra;
using DEB.Cad.Infra;
using DEB.Cad.Relacao;
using DEB.Core.Calculo;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Metalica;
using DEB.Core.Elementos.Metalica.Ligacoes;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Descricao;
using DEB.Core.Modelo;
using DEB.Core.Persistencia;
using DEB.Core.RelacaoAco;

namespace DEB.Cad;

public sealed class Comandos
{
    // ================= ARMBARRA =================

    [Rt.CommandMethod("ARMBARRA")]
    public void ArmBarra() => Executar("ARMBARRA", (doc, ed, db, cfg) =>
    {
        var ucs = ed.CurrentUserCoordinateSystem;
        var pts = new List<Point2d>();
        Point3d ultimoUcs;
        double elevacao;

        // primeiro ponto, com as opções dos valores correntes
        while (true)
        {
            ed.WriteMessage($"\nAtual: {ResumoCorrente(cfg)}");
            var po = new PromptPointOptions("\nPrimeiro ponto da armadura ou");
            AdicionarPalavras(po.Keywords, "Bitola", "Aco", "Quantidade", "Espacamento", "Cobrimento");
            po.Keywords.Add("Escala", "eScala", "eScala"); // atalho S: o E continua sendo do Espacamento
            po.AppendKeywordsToMessage = true;
            var r = ed.GetPoint(po);
            if (r.Status == PromptStatus.Keyword && r.StringResult == "Escala") { PedirEscala(ed, db, cfg); continue; }
            if (r.Status == PromptStatus.Keyword && r.StringResult == "Cobrimento")
            {
                // ponto no cobrimento: clica nas linhas da forma em vez de pontos
                var id = ComandosCobrimento.DesenharPorCobrimento(ed, db, cfg, NovaBarra(cfg));
                if (!id.IsNull) ed.WriteMessage("\nArmadura criada pelo cobrimento. Use ARMRAATUALIZAR para numerar.");
                return;
            }
            if (r.Status == PromptStatus.Keyword) { PedirValorCorrente(ed, cfg, r.StringResult); continue; }
            if (r.Status != PromptStatus.OK) return;
            ultimoUcs = r.Value;
            var w = r.Value.TransformBy(ucs);
            pts.Add(new Point2d(w.X, w.Y));
            elevacao = w.Z;
            break;
        }

        using var tr = db.TransactionManager.StartTransaction();
        Polyline pl = null;
        bool arco = false;
        var historicoUcs = new List<Point3d> { ultimoUcs };

        while (true)
        {
            var po = new PromptPointOptions(arco ? "\nPonto no arco ou" : "\nPróximo ponto ou")
            {
                UseBasePoint = true, BasePoint = ultimoUcs, AllowNone = true, AppendKeywordsToMessage = true,
            };
            if (arco) AdicionarPalavras(po.Keywords, "Linha", "Desfazer");
            else AdicionarPalavras(po.Keywords, "Arco", "Desfazer");
            var r = ed.GetPoint(po);

            if (r.Status == PromptStatus.Keyword)
            {
                if (r.StringResult == "Arco") arco = true;
                else if (r.StringResult == "Linha") arco = false;
                else if (r.StringResult == "Desfazer" && pts.Count > 1)
                {
                    pts.RemoveAt(pts.Count - 1);
                    historicoUcs.RemoveAt(historicoUcs.Count - 1);
                    ultimoUcs = historicoUcs[historicoUcs.Count - 1];
                    pl.RemoveVertexAt(pl.NumberOfVertices - 1);
                    pl.SetBulgeAt(pl.NumberOfVertices - 1, 0);
                    AtualizarTela(tr, ed);
                }
                continue;
            }
            if (r.Status != PromptStatus.OK) break; // Enter ou Esc: termina com o que já foi desenhado

            double bulge = 0;
            Point3d fimUcs = r.Value;
            if (arco)
            {
                var pf = new PromptPointOptions("\nPonto final do arco:") { UseBasePoint = true, BasePoint = r.Value };
                var rf = ed.GetPoint(pf);
                if (rf.Status != PromptStatus.OK) continue;
                var pm = r.Value.TransformBy(ucs);
                var p1 = rf.Value.TransformBy(ucs);
                bulge = GeometriaBarra.BulgeTresPontos(pts[pts.Count - 1], new Point2d(pm.X, pm.Y), new Point2d(p1.X, p1.Y));
                fimUcs = rf.Value;
            }
            var w = fimUcs.TransformBy(ucs);
            var p = new Point2d(w.X, w.Y);
            if (p.GetDistanceTo(pts[pts.Count - 1]) < 1e-9) continue;

            if (pl == null)
            {
                pl = new Polyline { Elevation = elevacao };
                pl.SetDatabaseDefaults(db);
                pl.AddVertexAt(0, pts[0], bulge, 0, 0);
                pl.AddVertexAt(1, p, 0, 0, 0);
                pl.LayerId = Desenho.GarantirLayer(db, tr, cfg.LayerBarra, cfg.CorBarra);
                var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
            }
            else
            {
                pl.SetBulgeAt(pl.NumberOfVertices - 1, bulge);
                pl.AddVertexAt(pl.NumberOfVertices, p, 0, 0, 0);
            }
            pts.Add(p);
            historicoUcs.Add(fimUcs);
            ultimoUcs = fimUcs;
            AtualizarTela(tr, ed);
        }

        if (pl == null || pl.NumberOfVertices < 2)
        {
            // menos de 2 pontos: apaga a pré-visualização e confirma (abortar atrapalha o GstarCAD)
            pl?.Erase();
            tr.Commit();
            return;
        }
        var d = NovaBarra(cfg);
        ServicoBarra.Criar(tr, pl, d, cfg);
        if (ServicoTraspasse.VerificarLimite(tr, pl, cfg))
            ed.WriteMessage("\nA barra passou do comprimento comercial e foi dividida com traspasse.");
        tr.Commit();
        ed.WriteMessage($"\nArmadura criada ({GeometriaBarra.NumeroSegmentos(pl)} segmentos). " +
                        "Use ARMRAATUALIZAR para numerar (barra nova = N0).");
    });

    // ================= ARMCONVERTER =================

    [Rt.CommandMethod("ARMCONVERTER", Rt.CommandFlags.UsePickSet)]
    public void ArmConverter() => Executar("ARMCONVERTER", (doc, ed, db, cfg) =>
    {
        ed.WriteMessage($"\nValores usados: {ResumoCorrente(cfg)}");
        // LINEs soltas também (pedido do usuário, 2026-11-12): as que se encostam ponta com ponta viram UMA barra
        var filtro = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,LINE") });
        var r = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nSelecione as polilinhas/linhas a converter:" }, filtro);
        if (r.Status != PromptStatus.OK) return;
        var ids = r.Value.GetObjectIds();
        List<CadeiaLinhas> cadeias;
        List<Line> linhas;
        double tol = 0.01 / Desenho.CmPorUnidade(db, cfg); // 0,01 cm
        bool estribos = false;
        int ignoradas;
        using (var tr = new TransacaoSegura(db))
        {
            linhas = ids.Select(id => tr.GetObject(id, OpenMode.ForRead)).OfType<Line>().ToList();
            // resto de barra explodida (desenho de antes da D82) converte como linha comum; as linhas que são do plugin, não
            int todas = linhas.Count;
            linhas = linhas.Where(l => !XDataCad.TemDados(l) || ServicoDadosHerdados.Tem(l)).ToList();
            ignoradas = todas - linhas.Count;
            cadeias = JuncaoBarra.Encadear(linhas.Select(l => ((l.StartPoint.X, l.StartPoint.Y), (l.EndPoint.X, l.EndPoint.Y))).ToList(), tol);
            bool algumaFechada = ids.Select(id => tr.GetObject(id, OpenMode.ForRead)).OfType<Polyline>().Any(pl => ServicoEstribo.PoligonoFechado(pl) != null)
                                 || cadeias.Any(c => c.Fechada && !c.Ramificada && c.Pontos.Count >= 3);
            if (algumaFechada)
            {
                var est = PerguntarEstribo(ed);
                if (est == null) return;
                estribos = est.Value;
            }
        }
        int n = 0, ja = 0, e = 0, deLinhas = 0, ramificadas = 0;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var polis = ids.Where(id => id.ObjectClass.DxfName == "LWPOLYLINE").ToList();
            // cadeias de linhas → polilinha nova no lugar das linhas
            foreach (var c in cadeias)
            {
                if (c.Ramificada) { ramificadas++; continue; }
                var l0 = (Line)tr.GetObject(linhas[c.Linhas[0]].ObjectId, OpenMode.ForRead);
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                pl.LayerId = l0.LayerId;
                pl.Elevation = l0.StartPoint.Z;
                for (int k = 0; k < c.Pontos.Count; k++) pl.AddVertexAt(k, new Point2d(c.Pontos[k].X, c.Pontos[k].Y), 0, 0, 0);
                pl.Closed = c.Fechada && c.Pontos.Count >= 3;
                var dono = (BlockTableRecord)tr.GetObject(l0.OwnerId, OpenMode.ForWrite);
                dono.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                foreach (var k in c.Linhas) ((Line)tr.GetObject(linhas[k].ObjectId, OpenMode.ForWrite)).Erase();
                polis.Add(pl.ObjectId);
                deLinhas += c.Linhas.Count;
            }
            foreach (var id in polis)
            {
                var pl = (Polyline)tr.GetObject(id, OpenMode.ForWrite);
                if (XDataCad.TemDados(pl)) { ja++; continue; }
                if (CriarBarra(tr, pl, cfg, estribos && ServicoEstribo.PoligonoFechado(pl) != null)) e++;
                n++;
            }
            tr.Commit();
        }
        ed.WriteMessage($"\n{n} barra(s) convertida(s) em armadura" + (e > 0 ? $" ({e} estribo(s) com ganchos)" : "") +
                        (deLinhas > 0 ? $"; {deLinhas} linha(s) encadeada(s)" : "") +
                        (ja > 0 ? $"; {ja} já era(m) armadura." : "."));
        if (ramificadas > 0)
            ed.WriteMessage($"\n{ramificadas} grupo(s) de linhas ramificado(s) (3 ou mais linhas no mesmo ponto) NÃO foram convertidos: separe o caminho da barra.");
        if (ignoradas > 0)
            ed.WriteMessage($"\n{ignoradas} linha(s) NÃO convertida(s): fazem parte de outro desenho do plugin (chamada de faixa, treliça ou tela).");
    });

    // ================= ARMPOLILINHA =================

    /// <summary>
    /// Barra → polilinha comum (D82; o contrário do ARMCONVERTER): a polilinha fica inteira e no lugar, sem os dados nem as
    /// partes da armadura. Rebatida: solta da barra, que não muda. Linhas/arcos que sobraram de um EXPLODE antigo são limpos.
    /// </summary>
    [Rt.CommandMethod("ARMPOLILINHA", Rt.CommandFlags.UsePickSet)]
    public void ArmPolilinha() => Executar("ARMPOLILINHA", (doc, ed, db, cfg) =>
    {
        var filtro = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,LINE,ARC") });
        var r = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nSelecione as barras a transformar em polilinha comum:" }, filtro);
        if (r.Status != PromptStatus.OK) return;
        var ids = r.Value.GetObjectIds();
        int barras = 0, rebatidas = 0, linhas = 0;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            // rebatidas primeiro: soltar a barra apaga as que ainda estão ligadas a ela
            foreach (var id in ids)
                if (tr.GetObject(id, OpenMode.ForRead) is Polyline reb && ServicoDadosHerdados.SoltarRebatida(tr, reb, cfg)) rebatidas++;
            foreach (var id in ids)
            {
                if (id.IsErased) continue;
                var o = tr.GetObject(id, OpenMode.ForRead);
                if (o is Polyline pl) { if (ServicoDadosHerdados.SoltarBarra(tr, pl)) barras++; }
                else if (ServicoDadosHerdados.Limpar(o)) linhas++;
            }
            tr.Commit();
        }
        int nada = ids.Length - barras - rebatidas - linhas;
        ed.WriteMessage($"\n{barras} barra(s) e {rebatidas} rebatida(s) viraram polilinha comum" +
                        (linhas > 0 ? $"; {linhas} linha(s)/arco(s) de barra explodida limpos" : "") +
                        (nada > 0 ? $"; {nada} objeto(s) não eram armadura." : "."));
    });

    /// <summary>"Polilinha fechada vira estribo com ganchos?" (null = cancelado).</summary>
    internal static bool? PerguntarEstribo(Editor ed)
    {
        var pk = new PromptKeywordOptions("\nPolilinha fechada vira estribo com ganchos (no vértice superior esquerdo)?")
            { AllowNone = true, AppendKeywordsToMessage = true };
        AdicionarPalavras(pk.Keywords, "Sim", "Nao");
        pk.Keywords.Default = "Sim";
        var rk = ed.GetKeywords(pk);
        if (rk.Status != PromptStatus.OK && rk.Status != PromptStatus.None) return null;
        return rk.StringResult != "Nao";
    }

    /// <summary>Converte a polilinha em armadura com os valores correntes; estribo: ganchos no canto. Retorna se virou estribo.</summary>
    internal static bool CriarBarra(Transaction tr, Polyline pl, ConfiguracaoArmadura cfg, bool estribo)
    {
        var d = NovaBarra(cfg);
        d.Estribo = estribo;
        ServicoBarra.Criar(tr, pl, d, cfg);
        if (!estribo) return false;
        var dados = XDataCad.LerBarra(pl);
        if (ServicoEstribo.Converter(tr, pl, dados, cfg) != null) return false;
        ServicoBarra.Atualizar(tr, pl, cfg);
        return true;
    }

    // ================= ARMOFFSET =================

    /// <summary>
    /// Armadura paralela a uma poligonal (aberta ou fechada), afastada dela (ex.: o cobrimento). A poligonal
    /// original fica como está. Fechada: pode virar estribo com ganchos.
    /// </summary>
    [Rt.CommandMethod("ARMOFFSET")]
    public void ArmOffset() => Executar("ARMOFFSET", (doc, ed, db, cfg) =>
    {
        ed.WriteMessage($"\nValores usados: {ResumoCorrente(cfg)}");
        double cpu = Desenho.CmPorUnidade(db, cfg);
        bool? estribo = null;
        int criadas = 0;
        while (true)
        {
            var pe = new PromptEntityOptions("\nSelecione a poligonal (Enter termina):") { AllowNone = true };
            pe.SetRejectMessage("\nSelecione uma polilinha.");
            pe.AddAllowedClass(typeof(Polyline), true);
            var re = ed.GetEntity(pe);
            if (re.Status != PromptStatus.OK) break;

            var dist = PedirReal(ed, "Afastamento da poligonal (cm)", cfg.CobrimentoCorrente > 0 ? cfg.CobrimentoCorrente : 2.5, 0);
            if (dist == null) break;
            if (Math.Abs(cfg.CobrimentoCorrente - dist.Value) > 1e-9) { Plugin.Config.CobrimentoCorrente = dist.Value; Plugin.SalvarConfig(); ConfigDesenho.SincronizarCorrentes(); }

            bool fechada;
            using (var tr = new TransacaoSegura(db))
                fechada = ServicoEstribo.PoligonoFechado((Polyline)tr.GetObject(re.ObjectId, OpenMode.ForRead)) != null;
            var rl = ed.GetPoint(new PromptPointOptions(fechada
                ? "\nClique do lado da armadura (Enter = para dentro):" : "\nClique do lado da armadura:") { AllowNone = fechada });
            if (rl.Status != PromptStatus.OK && !(fechada && rl.Status == PromptStatus.None)) break;
            Point3d? lado = rl.Status == PromptStatus.OK ? rl.Value.TransformBy(ed.CurrentUserCoordinateSystem) : (Point3d?)null;
            if (fechada && estribo == null) { estribo = PerguntarEstribo(ed); if (estribo == null) break; }

            using (var tr = new TransacaoSegura(db))
            {
                var origem = (Polyline)tr.GetObject(re.ObjectId, OpenMode.ForRead);
                var nova = Offset(origem, dist.Value / cpu, lado);
                if (nova == null) { ed.WriteMessage("\nNão foi possível afastar esta poligonal (afastamento grande demais?)."); continue; }
                nova.SetDatabaseDefaults(db);
                nova.LayerId = Desenho.GarantirLayer(db, tr, cfg.LayerBarra, cfg.CorBarra);
                var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                esp.AppendEntity(nova);
                tr.AddNewlyCreatedDBObject(nova, true);
                CriarBarra(tr, nova, cfg, fechada && estribo == true);
                tr.Commit();
                criadas++;
            }
        }
        if (criadas > 0) ed.WriteMessage($"\n{criadas} armadura(s) criada(s) a partir de poligonais.");
    });

    /// <summary>
    /// Curva paralela à <paramref name="pl"/> a <paramref name="d"/> unidades: do lado do ponto clicado ou,
    /// sem ponto (poligonal fechada), para dentro (a de menor área). Só uma polilinha resultante.
    /// </summary>
    internal static Polyline Offset(Polyline pl, double d, Point3d? lado)
    {
        if (d <= 0) return (Polyline)pl.Clone();
        Polyline Uma(double s)
        {
            try
            {
                var c = pl.GetOffsetCurves(s);
                var r = c.Count == 1 ? c[0] as Polyline : null;
                foreach (DBObject o in c) if (!ReferenceEquals(o, r)) o.Dispose();
                return r;
            }
            catch (Rt.Exception) { return null; }
        }
        var a = Uma(d);
        var b = Uma(-d);
        if (a == null || b == null) return a ?? b;
        bool escolheA;
        if (lado.HasValue)
            escolheA = a.GetClosestPointTo(lado.Value, false).DistanceTo(lado.Value) <= b.GetClosestPointTo(lado.Value, false).DistanceTo(lado.Value);
        else
            escolheA = Math.Abs(a.Area) <= Math.Abs(b.Area);
        var fica = escolheA ? a : b;
        (escolheA ? b : a).Dispose();
        return fica;
    }

    // ================= ARMPROP =================

    [Rt.CommandMethod("ARMPROP")]
    public void ArmProp() => Executar("ARMPROP", (doc, ed, db, cfg) =>
    {
        var id = SelecionarBarra(ed, db, "\nSelecione a armadura (barra, descrição ou cota):");
        if (id.IsNull) return;
        while (true)
        {
            using var tr = new TransacaoSegura(db);
            var pl = (Polyline)tr.GetObject(id, OpenMode.ForRead);
            var d = XDataCad.LerBarra(pl);
            var geo = GeometriaBarra.Ler(pl, Desenho.CmPorUnidade(db, cfg));
            ed.WriteMessage($"\n{FormatadorDescricao.Formatar(d, CalculoComprimento.ComprimentoUnitario(geo, cfg, d), cfg).Replace("%%c", "ø")}" +
                            $"  | aço {d.Aco}, repetições {d.Repeticoes}, estribo {SN(d.Estribo)}, corrido {SN(d.Corrido)}, visível {SN(d.Visivel)}");
            var pk = new PromptKeywordOptions("\nAlterar") { AllowNone = true, AppendKeywordsToMessage = true };
            AdicionarPalavras(pk.Keywords, "Bitola", "Aco", "Quantidade", "Espacamento", "Repeticoes", "Estribo", "Corrido", "Visivel", "Descricao", "Sair");
            pk.Keywords.Default = "Sair";
            var rk = ed.GetKeywords(pk);
            if (rk.Status != PromptStatus.OK || rk.StringResult == "Sair") return;

            bool mudou = true;
            switch (rk.StringResult)
            {
                case "Bitola": { var v = PedirBitola(ed, cfg, d.Bitola); if (v == null) mudou = false; else d.Bitola = v.Value; break; }
                case "Aco": { var v = PedirAco(ed, d.Aco); if (v == null) mudou = false; else d.Aco = v; break; }
                case "Quantidade": { var v = PedirInteiro(ed, "Quantidade", d.Quantidade, 1); if (v == null) mudou = false; else d.Quantidade = v.Value; break; }
                case "Espacamento": { var v = PedirReal(ed, "Espaçamento (cm, 0 = não indicar)", d.Espacamento, 0); if (v == null) mudou = false; else d.Espacamento = v.Value; break; }
                case "Repeticoes": { var v = PedirInteiro(ed, "Repetições", d.Repeticoes, 1); if (v == null) mudou = false; else d.Repeticoes = v.Value; break; }
                case "Estribo": d.Estribo = !d.Estribo; break;
                case "Corrido": d.Corrido = !d.Corrido; break;
                case "Visivel": d.Visivel = !d.Visivel; break;
                case "Descricao": { var c = PedirCampos(ed, d.Campos); if (c == null) mudou = false; else d.Campos = c.Value; break; }
            }
            if (!mudou) continue;
            pl.UpgradeOpen();
            XDataCad.Gravar(pl, d);
            ServicoBarra.Atualizar(tr, pl, cfg);
            tr.Commit();
        }
    });

    // ================= ARMEDITSEG =================

    [Rt.CommandMethod("ARMEDITSEG")]
    public void ArmEditSeg() => Executar("ARMEDITSEG", (doc, ed, db, cfg) =>
    {
        var pe = new PromptEntityOptions("\nClique no segmento da armadura (ou na cota dele):");
        pe.SetRejectMessage("\nNão é uma armadura.");
        pe.AddAllowedClass(typeof(Polyline), false);
        pe.AddAllowedClass(typeof(DBText), false);
        var r = ed.GetEntity(pe);
        if (r.Status != PromptStatus.OK) return;

        ObjectId barraId;
        int idx;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var ent = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
            var pl = ServicoBarra.ResolverBarra(tr, r.ObjectId);
            if (pl == null) { ed.WriteMessage("\nNão é uma armadura."); return; }
            barraId = pl.ObjectId;
            if (ent is DBText) idx = XDataCad.LerVinculo(ent).Indice;
            else
            {
                var w = r.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem);
                var perto = pl.GetClosestPointTo(new Point3d(w.X, w.Y, pl.Elevation), false);
                idx = (int)Math.Floor(pl.GetParameterAtPoint(perto) + 1e-9);
                idx = Math.Max(0, Math.Min(GeometriaBarra.NumeroSegmentos(pl) - 1, idx));
            }
            tr.Commit();
        }

        double cpu = Desenho.CmPorUnidade(db, cfg);
        while (true)
        {
            using var tr = new TransacaoSegura(db);
            var pl = (Polyline)tr.GetObject(barraId, OpenMode.ForRead);
            var d = XDataCad.LerBarra(pl);
            var geo = GeometriaBarra.Ler(pl, cpu);
            d.AjustarSegmentos(geo.Count);
            if (idx >= geo.Count) return;
            var s = d.Segmentos[idx];
            bool arco = geo[idx].Tipo == TipoSegmento.Arco;
            ed.WriteMessage($"\nSegmento {idx + 1} de {geo.Count}: {CalculoComprimento.NumeroCompacto(geo[idx].Comprimento)} cm, " +
                            $"{NomeFormato(s.Formato)}{(s.Var ? ", VAR" : "")}{(s.Cotar ? "" : ", sem cota")}");

            var pk = new PromptKeywordOptions("\nAlterar") { AllowNone = true, AppendKeywordsToMessage = true };
            if (!arco) AdicionarPalavras(pk.Keywords, "Comprimento", "Formato");
            AdicionarPalavras(pk.Keywords, "Var", "Cotar", "Proximo", "Sair");
            pk.Keywords.Default = "Sair";
            var rk = ed.GetKeywords(pk);
            if (rk.Status != PromptStatus.OK || rk.StringResult == "Sair") return;

            switch (rk.StringResult)
            {
                case "Proximo": idx = (idx + 1) % geo.Count; continue;
                case "Var": s.Var = !s.Var; break;
                case "Cotar": s.Cotar = !s.Cotar; break;
                case "Comprimento":
                {
                    var v = PedirReal(ed, "Comprimento (cm)", geo[idx].Comprimento, 0.1);
                    if (v == null) continue;
                    var erro = ServicoBarra.AlterarComprimentoSegmento(pl, d, idx, v.Value, cpu);
                    if (erro != null) { ed.WriteMessage("\n" + erro); continue; }
                    break;
                }
                case "Formato":
                {
                    var pf = new PromptKeywordOptions("\nFormato") { AppendKeywordsToMessage = true };
                    AdicionarPalavras(pf.Keywords, "Linha", "G45", "G90", "G180");
                    pf.Keywords.Default = "Linha";
                    var rf = ed.GetKeywords(pf);
                    if (rf.Status != PromptStatus.OK) continue;
                    var f = rf.StringResult switch
                    {
                        "G45" => FormatoSegmento.Gancho45,
                        "G90" => FormatoSegmento.Gancho90,
                        "G180" => FormatoSegmento.Gancho180,
                        _ => FormatoSegmento.Linha,
                    };
                    var erro = ServicoBarra.AlterarFormatoSegmento(pl, d, idx, f, cpu);
                    if (erro != null) { ed.WriteMessage("\n" + erro); continue; }
                    if (Segmento.EhGancho(f))
                        ed.WriteMessage($"\nGancho: {CalculoComprimento.NumeroCompacto(cfg.Dobramento.ComprimentoGancho(f, d.Bitola, d.Aco, d.Estribo))} cm (ponta reta + pino/2 + ø).");
                    break;
                }
            }
            if (!pl.IsWriteEnabled) pl.UpgradeOpen();
            XDataCad.Gravar(pl, d);
            ServicoBarra.Atualizar(tr, pl, cfg);
            tr.Commit();
        }
    });

    // ================= Paleta =================

    [Rt.CommandMethod("ARMCOMANDOS")]
    public void ArmComandos() => Executar("ARMCOMANDOS", (doc, ed, db, cfg) =>
    {
        Paleta.PainelComandos.Alternar();
        Plugin.Config.MostrarComandos = Paleta.PainelComandos.Visivel;
        Plugin.SalvarConfig();
    });

#if GSTARCAD
    [Rt.CommandMethod("ARMRIBBON")]
    public void ArmRibbon() => Executar("ARMRIBBON", (doc, ed, db, cfg) =>
    {
        bool ligar = !Paleta.RibbonCuix.Carregado;
        if (ligar) Paleta.RibbonCuix.Garantir(); else Paleta.RibbonCuix.Remover();
        Plugin.Config.MostrarRibbon = ligar;
        Plugin.SalvarConfig();
        ed.WriteMessage(Paleta.RibbonCuix.Carregado
            ? "\nAba PCEB carregada na ribbon. ARMRIBBON de novo retira.\n"
            : "\nAba PCEB retirada da ribbon; não volta nas próximas aberturas. ARMRIBBON de novo recoloca.\n");
    });
#endif

    [Rt.CommandMethod("ARMPALETA")]
    public void ArmPaleta() => Executar("ARMPALETA", (doc, ed, db, cfg) =>
    {
        Paleta.PaletaArmadura.Alternar();
        Plugin.Config.MostrarPaleta = Paleta.PaletaArmadura.Visivel;
        Plugin.SalvarConfig();
    }, suspender: false);

    /// <summary>
    /// Propriedades rápidas: janela pequena ao lado do cursor para a seleção (como o Quick Properties).
    /// Sem seleção prévia, pede os objetos e os deixa selecionados (a janela acompanha a seleção).
    /// </summary>
    [Rt.CommandMethod("ARMPALETARAPIDA", Rt.CommandFlags.UsePickSet | Rt.CommandFlags.Redraw)]
    public void ArmPaletaRapida() => Executar("ARMPALETARAPIDA", (doc, ed, db, cfg) =>
    {
        var impl = ed.SelectImplied();
        if (impl.Status != PromptStatus.OK || impl.Value == null || impl.Value.Count == 0)
        {
            var r = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nSelecione armaduras, faixas, tabelas ou detalhamentos" });
            if (r.Status != PromptStatus.OK) return;
            ed.SetImpliedSelection(r.Value.GetObjectIds());
        }
        if (!Paleta.PaletaRapida.Mostrar(doc))
            ed.WriteMessage("\nNada do plugin Armadura na seleção.");
        try { CadUtils.SetFocusToDwgView(); } catch (Exception) { }
    }, suspender: false);

    // ================= Relação do aço =================

    [Rt.CommandMethod("ARMRAATUALIZAR")]
    public void ArmRaAtualizar() => Executar("ARMRAATUALIZAR", (doc, ed, db, cfg) =>
    {
        using var tr = db.TransactionManager.StartTransaction();
        // a regra do REGEN (27/11/2026): no editor de bloco ou no REFEDIT, só o bloco em edição
        var r = ServicoRA.AtualizarNoEscopo(db, tr, cfg, "por ARMRAATUALIZAR");
        tr.Commit();
        ed.WriteMessage(r.Feita ? $"\nRelação do aço atualizada{r.Modo}: {r.Barras} barra(s), {r.Posicoes} posição(ões)."
                                : $"\nRelação do aço não atualizada{r.Modo}: feche o bloco e rode de novo.");
    });

    [Rt.CommandMethod("ARMRAINSERIR")]
    public void ArmRaInserir() => Executar("ARMRAINSERIR", (doc, ed, db, cfg) =>
    {
        var op = OpcoesTabelaRA.Padrao(cfg);
        while (true)
        {
            ed.WriteMessage($"\nApresentação: {NomeApresentacao(op.Apresentacao)}; resumo: {NomeResumo(op.Resumo)}; " +
                            $"peso total: {SN(op.MostrarPesoTotal)}; detalhe de dobra: {SN(op.DetalheDobra)}. (Depois, mude pela paleta selecionando a tabela.)");
            var po = new PromptPointOptions("\nCanto superior esquerdo da relação do aço ou") { AppendKeywordsToMessage = true };
            AdicionarPalavras(po.Keywords, "Apresentacao", "Resumo", "PesoTotal", "Dobra");
            var r = ed.GetPoint(po);
            if (r.Status == PromptStatus.Keyword)
            {
                switch (r.StringResult)
                {
                    case "Apresentacao":
                    {
                        var pk = new PromptKeywordOptions("\nApresentação") { AppendKeywordsToMessage = true };
                        AdicionarPalavras(pk.Keywords, "TabelaEResumo", "Tabela", "Resumo");
                        var rk = ed.GetKeywords(pk);
                        if (rk.Status == PromptStatus.OK)
                            op.Apresentacao = rk.StringResult == "Tabela" ? ApresentacaoRA.SomenteTabela
                                : rk.StringResult == "Resumo" ? ApresentacaoRA.SomenteResumo : ApresentacaoRA.TabelaEResumo;
                        break;
                    }
                    case "Resumo":
                    {
                        var pk = new PromptKeywordOptions("\nColunas do resumo") { AppendKeywordsToMessage = true };
                        AdicionarPalavras(pk.Keywords, "Peso", "Barras", "BarrasEPeso");
                        var rk = ed.GetKeywords(pk);
                        if (rk.Status == PromptStatus.OK)
                            op.Resumo = rk.StringResult == "Barras" ? ApresentacaoResumo.Barras
                                : rk.StringResult == "BarrasEPeso" ? ApresentacaoResumo.BarrasEPeso : ApresentacaoResumo.Peso;
                        break;
                    }
                    case "PesoTotal": op.MostrarPesoTotal = !op.MostrarPesoTotal; break;
                    case "Dobra": op.DetalheDobra = !op.DetalheDobra; break;
                }
                continue;
            }
            if (r.Status != PromptStatus.OK) return;
            using var tr = db.TransactionManager.StartTransaction();
            ServicoRA.Inserir(db, tr, r.Value.TransformBy(ed.CurrentUserCoordinateSystem), cfg, op);
            tr.Commit();
            return;
        }
    });

    private static string NomeApresentacao(ApresentacaoRA a) => a switch
    {
        ApresentacaoRA.SomenteTabela => "somente tabela",
        ApresentacaoRA.SomenteResumo => "somente resumo",
        _ => "tabela e resumo",
    };

    private static string NomeResumo(ApresentacaoResumo r) => r switch
    {
        ApresentacaoResumo.Barras => "barras",
        ApresentacaoResumo.BarrasEPeso => "barras e peso",
        _ => "peso (kg)",
    };

    // ================= Configuração =================

    /// <summary>Menu de configurações (janela). A versão de linha de comando é o -ARMCONFIG.</summary>
    [Rt.CommandMethod("ARMCONFIG")]
    public void ArmConfig() => Executar("ARMCONFIG", (doc, ed, db, cfg) =>
    {
        bool doDesenho = ConfigDesenho.TemNoDesenho(db);
        using var f = new Paleta.FormConfiguracao(cfg, doDesenho, Plugin.CaminhoConfig);
        if (CadApp.ShowModalDialog(f) != System.Windows.Forms.DialogResult.OK) return;
        switch (f.Escolha)
        {
            case Paleta.FormConfiguracao.Acao.Salvar:
                if (doDesenho)
                {
                    using var tr = db.TransactionManager.StartTransaction();
                    ConfigDesenho.Gravar(db, tr, f.Editada);
                    tr.Commit();
                }
                else
                {
                    f.Editada.Salvar(Plugin.CaminhoConfig);
                    Plugin.RecarregarConfig();
                }
                AplicarConfiguracao(doc, db);
                ed.WriteMessage(doDesenho ? "\nConfiguração do desenho salva." : "\nConfiguração do usuário salva.");
                break;
            case Paleta.FormConfiguracao.Acao.CopiarParaDesenho:
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    ConfigDesenho.Gravar(db, tr, f.Editada);
                    tr.Commit();
                }
                AplicarConfiguracao(doc, db);
                ed.WriteMessage("\nA configuração foi gravada neste desenho; ele passa a usá-la mesmo em outro computador.");
                break;
            }
            case Paleta.FormConfiguracao.Acao.RemoverDoDesenho:
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    ConfigDesenho.Remover(db, tr);
                    tr.Commit();
                }
                AplicarConfiguracao(doc, db);
                ed.WriteMessage("\nO desenho voltou a usar a configuração do usuário.");
                break;
            }
            case Paleta.FormConfiguracao.Acao.EditarJson:
                string temp = System.IO.Path.Combine(Log.PastaDados, "config_desenho.json");
                if (doDesenho)
                {
                    cfg.Salvar(temp);
                    System.Diagnostics.Process.Start("notepad.exe", "\"" + temp + "\"");
                    ed.WriteMessage("\nEdite, salve e rode -ARMCONFIG → Recarregar para gravar no desenho.");
                }
                else
                {
                    Plugin.SalvarConfig();
                    System.Diagnostics.Process.Start("notepad.exe", "\"" + Plugin.CaminhoConfig + "\"");
                    ed.WriteMessage("\nEdite, salve e rode -ARMCONFIG → Recarregar.");
                }
                break;
        }
    }, suspender: false);

    /// <summary>Depois de mudar a configuração: recalcula barras e tabelas e regenera.</summary>
    private static void AplicarConfiguracao(Document doc, Database db)
    {
        var cfg = ConfigDesenho.Obter(db);
        using (Sincronizador.Suspender(doc))
        using (var tr = db.TransactionManager.StartTransaction())
        {
            if (ServicoRA.TemBarras(db, tr)) ServicoRA.AtualizarNoEscopo(db, tr, cfg, "por ARMCONFIG", logarSempre: false);
            tr.Commit();
        }
        doc.Editor.Regen();
    }

    [Rt.CommandMethod("-ARMCONFIG")]
    public void ArmConfigLinha() => Executar("-ARMCONFIG", (doc, ed, db, cfg) =>
    {
        bool doDesenho = ConfigDesenho.TemNoDesenho(db);
        ed.WriteMessage(doDesenho
            ? "\nEste desenho tem configuração PRÓPRIA (gravada no DWG)."
            : $"\nEste desenho usa a configuração do usuário: {Plugin.CaminhoConfig}");
        var pk = new PromptKeywordOptions("\nConfiguração") { AllowNone = true, AppendKeywordsToMessage = true };
        AdicionarPalavras(pk.Keywords, "Abrir", "Recarregar", "GravarNoDesenho");
        if (doDesenho) AdicionarPalavras(pk.Keywords, "EditarDoDesenho", "RemoverDoDesenho");
        pk.Keywords.Default = "Abrir";
        var r = ed.GetKeywords(pk);
        if (r.Status != PromptStatus.OK) return;
        string temp = System.IO.Path.Combine(Log.PastaDados, "config_desenho.json");
        switch (r.StringResult)
        {
            case "Recarregar":
                Plugin.RecarregarConfig();
                // se a última edição foi da configuração do desenho, grava o arquivo temporário no DWG
                if (doDesenho && System.IO.File.Exists(temp))
                {
                    var cfgDesenho = ConfiguracaoArmadura.Carregar(temp);
                    using var tr = db.TransactionManager.StartTransaction();
                    ConfigDesenho.Gravar(db, tr, cfgDesenho);
                    tr.Commit();
                    System.IO.File.Delete(temp);
                    ed.WriteMessage("\nConfiguração do desenho atualizada.");
                }
                ed.Regen();
                ed.WriteMessage("\nConfiguração recarregada. Rode ARMRAATUALIZAR para aplicar às barras existentes.");
                break;
            case "GravarNoDesenho":
            {
                using var tr = db.TransactionManager.StartTransaction();
                ConfigDesenho.Gravar(db, tr, Plugin.Config);
                tr.Commit();
                ed.WriteMessage("\nA configuração do usuário foi copiada para este desenho; ele passa a usá-la mesmo em outro computador.");
                break;
            }
            case "EditarDoDesenho":
                ConfigDesenho.Obter(db).Salvar(temp);
                System.Diagnostics.Process.Start("notepad.exe", "\"" + temp + "\"");
                ed.WriteMessage("\nEdite, salve e rode ARMCONFIG → Recarregar para gravar no desenho.");
                break;
            case "RemoverDoDesenho":
            {
                using var tr = db.TransactionManager.StartTransaction();
                ConfigDesenho.Remover(db, tr);
                tr.Commit();
                ed.Regen();
                ed.WriteMessage("\nO desenho voltou a usar a configuração do usuário.");
                break;
            }
            default:
                Plugin.SalvarConfig();
                System.Diagnostics.Process.Start("notepad.exe", "\"" + Plugin.CaminhoConfig + "\"");
                ed.WriteMessage("\nEdite, salve e rode ARMCONFIG → Recarregar.");
                break;
        }
    }, suspender: false);

    [Rt.CommandMethod("ARMSOBRE")]
    public void ArmSobre()
    {
        var ed = CadApp.DocumentManager.MdiActiveDocument?.Editor;
        ed?.WriteMessage($"\nArmadura {Plugin.Versao} — detalhamento de armaduras para concreto armado." +
                         "\nO plugin NÃO dimensiona estruturas: só desenha, numera e quantifica." +
                         "\nTodas as decisões de cálculo são do engenheiro responsável." +
                         $"\nConfiguração: {Plugin.CaminhoConfig}\nLogs: {Log.PastaLogs}\n" +
                         (Demo.Ativa ? (Demo.Expirada ? Demo.Mensagem : Demo.TextoRestante) + "\n" : ""));
    }

    // ================= ARMLAYERS =================

    /// <summary>
    /// Padrão de layers (layers.csv): aplica cor, espessura e tipo de linha aos layers do desenho que estão no arquivo
    /// [Abrir] abre o arquivo para editar (pedido do usuário, 2026-10-30).
    /// </summary>
    [Rt.CommandMethod("ARMLAYERS")]
    public void ArmLayers() => Executar("ARMLAYERS", (doc, ed, db, cfg) =>
    {
        Layers.GarantirArquivo();
        ed.WriteMessage($"\nPadrão de layers: {Layers.Caminho}");
        var po = new PromptKeywordOptions("\nAplicar o padrão aos layers deste desenho ou") { AllowNone = true };
        AdicionarPalavras(po.Keywords, "Aplicar", "Abrir");
        po.Keywords.Default = "Aplicar";
        po.AppendKeywordsToMessage = true;
        var r = ed.GetKeywords(po);
        if (r.Status != PromptStatus.OK && r.Status != PromptStatus.None) return;
        if (r.StringResult == "Abrir")
        {
            Arquivos.Abrir(Layers.Caminho);
            return;
        }
        int n = 0;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            foreach (ObjectId id in lt)
            {
                var l = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                var p = Layers.Obter(l.Name);
                if (p == null) continue;
                l.UpgradeOpen();
                Layers.Aplicar(db, tr, l, p);
                n++;
            }
            tr.Commit();
        }
        ed.WriteMessage($"\n{n} layer(s) atualizados pelo padrão.\n");
    });

    // ================= auxiliares =================

    internal static void Executar(string nome, Action<Document, Editor, Database, ConfiguracaoArmadura> acao, bool suspender = true)
    {
        var doc = CadApp.DocumentManager.MdiActiveDocument;
        if (doc == null) return;
        if (Demo.Expirada) { Log.Info($"demonstração expirada: {nome} bloqueado"); doc.Editor.WriteMessage("\n" + Demo.Mensagem + "\n"); return; }
        try
        {
            using (suspender ? Sincronizador.Suspender(doc) : null)
                acao(doc, doc.Editor, doc.Database, ConfigDesenho.Obter(doc.Database));
        }
        catch (Exception ex)
        {
            Log.Erro(nome, ex);
            doc.Editor.WriteMessage($"\n{nome}: erro — {ex.Message} (detalhes em {Log.PastaLogs})");
        }
    }

    private static bool _semFlush;

    /// <summary>Mostra na tela o que ainda está na transação aberta (pré-visualização da barra).</summary>
    private static void AtualizarTela(Transaction tr, Editor ed)
    {
        // GstarCAD 2021 não implementa QueueForGraphicsFlush (eNotImplementedYet): tenta uma vez só
        if (!_semFlush)
        {
            try { tr.TransactionManager.QueueForGraphicsFlush(); }
            catch (Rt.Exception) { _semFlush = true; }
        }
        try { ed.UpdateScreen(); } catch (Rt.Exception) { }
    }

    internal static DadosArmadura NovaBarra(ConfiguracaoArmadura cfg) => new DadosArmadura
    {
        Bitola = cfg.BitolaCorrente,
        Aco = cfg.AcoCorrente,
        Quantidade = Math.Max(1, cfg.QuantidadeCorrente),
        Espacamento = cfg.EspacamentoCorrente,
        Escala = cfg.Escala,
    };

    private static string ResumoCorrente(ConfiguracaoArmadura cfg) =>
        $"ø{cfg.BitolaCorrente.ToString("0.0", CultureInfo.InvariantCulture)} {cfg.AcoCorrente}, quantidade {cfg.QuantidadeCorrente}" +
        (cfg.EspacamentoCorrente > 0 ? $", c/{CalculoComprimento.NumeroCompacto(cfg.EspacamentoCorrente)}" : "") +
        $", escala 1:{CalculoComprimento.NumeroCompacto(cfg.EscalaEfetiva(0))}";

    /// <summary>
    /// Opção Escala do ARMBARRA: escala (1:n) das barras novas. É um valor "do desenho": vai para a configuração gravada no DWG,
    /// se houver; senão para a do usuário. Existe para o desenho poder ser feito todo pela linha de comando (roteiro).
    /// </summary>
    private static void PedirEscala(Editor ed, Database db, ConfiguracaoArmadura cfg)
    {
        var v = PedirReal(ed, "Escala das barras novas 1:n", cfg.EscalaEfetiva(0), 1);
        if (v == null) return;
        using (var tr = new TransacaoSegura(db))
        {
            ConfigDesenho.Alterar(db, tr, c => c.Escala = v.Value);
            tr.Commit();
        }
        cfg.Escala = v.Value;
        ed.WriteMessage($"\nBarras novas na escala 1:{CalculoComprimento.NumeroCompacto(v.Value)}.");
    }

    private static void PedirValorCorrente(Editor ed, ConfiguracaoArmadura cfg, string opcao)
    {
        switch (opcao)
        {
            case "Bitola":
            {
                var v = PedirBitola(ed, cfg, cfg.BitolaCorrente);
                if (v == null) break;
                cfg.BitolaCorrente = v.Value;
                var b = cfg.Barras.Obter(v.Value, cfg.AcoCorrente);
                if (b != null && Core.Tabelas.TabelaBarras.EhCordoalha(b.Aco) != Core.Tabelas.TabelaBarras.EhCordoalha(cfg.AcoCorrente))
                    cfg.AcoCorrente = b.Aco; // ø12.7 → CP-190; voltar para ø10 → CA-50
                break;
            }
            case "Aco": { var v = PedirAco(ed, cfg.AcoCorrente); if (v != null) cfg.AcoCorrente = v; break; }
            case "Quantidade": { var v = PedirInteiro(ed, "Quantidade", cfg.QuantidadeCorrente, 1); if (v != null) cfg.QuantidadeCorrente = v.Value; break; }
            case "Espacamento": { var v = PedirReal(ed, "Espaçamento (cm, 0 = não indicar)", cfg.EspacamentoCorrente, 0); if (v != null) cfg.EspacamentoCorrente = v.Value; break; }
        }
        // valores correntes são sempre do usuário, mesmo quando o desenho tem configuração própria
        var u = Plugin.Config;
        u.BitolaCorrente = cfg.BitolaCorrente;
        u.AcoCorrente = cfg.AcoCorrente;
        u.QuantidadeCorrente = cfg.QuantidadeCorrente;
        u.EspacamentoCorrente = cfg.EspacamentoCorrente;
        ConfigDesenho.SincronizarCorrentes();
        Plugin.SalvarConfig();
    }

    internal static double? PedirBitola(Editor ed, ConfiguracaoArmadura cfg, double atual)
    {
        var ativas = cfg.Barras.Ativas.Select(b => b.Diametro.ToString("0.0", CultureInfo.InvariantCulture)).Distinct();
        ed.WriteMessage($"\nBitolas ativas (mm): {string.Join("  ", ativas)}");
        var v = PedirReal(ed, "Bitola (mm)", atual, 1);
        if (v == null) return null;
        var b = cfg.Barras.Obter(v.Value);
        if (b == null) { ed.WriteMessage("\nBitola fora da tabela de barras (ARMCONFIG)."); return null; }
        if (!b.Ativa) ed.WriteMessage("\nAviso: bitola inativa na configuração.");
        return b.Diametro;
    }

    internal static string PedirAco(Editor ed, string atual)
    {
        var pk = new PromptKeywordOptions("\nAço") { AppendKeywordsToMessage = true, AllowNone = true };
        AdicionarPalavras(pk.Keywords, "CA25", "CA50", "CA60", "CP190");
        pk.Keywords.Default = (atual ?? "CA-50").Replace("-", "");
        var r = ed.GetKeywords(pk);
        if (r.Status != PromptStatus.OK) return null;
        return r.StringResult.Insert(2, "-");
    }

    internal static int? PedirInteiro(Editor ed, string nome, int atual, int minimo)
    {
        var po = new PromptIntegerOptions($"\n{nome}") { DefaultValue = atual, UseDefaultValue = true, LowerLimit = minimo, AllowNone = true };
        var r = ed.GetInteger(po);
        return r.Status == PromptStatus.OK ? r.Value : (int?)null;
    }

    internal static double? PedirReal(Editor ed, string nome, double atual, double minimo)
    {
        var po = new PromptDoubleOptions($"\n{nome}")
        {
            DefaultValue = Math.Round(atual, 4), UseDefaultValue = true, AllowNegative = false, AllowZero = minimo <= 0, AllowNone = true,
        };
        var r = ed.GetDouble(po);
        if (r.Status != PromptStatus.OK) return null;
        if (r.Value < minimo) { ed.WriteMessage($"\nValor mínimo: {minimo}."); return null; }
        return r.Value;
    }

    private static CamposDescricao? PedirCampos(Editor ed, CamposDescricao atual)
    {
        var c = atual;
        while (true)
        {
            string Marca(CamposDescricao f) => c.HasFlag(f) ? "x" : " ";
            ed.WriteMessage($"\nDescrição: [{Marca(CamposDescricao.Quantidade)}] quantidade  [{Marca(CamposDescricao.Numero)}] N  " +
                            $"[{Marca(CamposDescricao.Bitola)}] bitola  [{Marca(CamposDescricao.Espacamento)}] espaçamento  " +
                            $"[{Marca(CamposDescricao.Comprimento)}] comprimento");
            var pk = new PromptKeywordOptions("\nLigar/desligar") { AllowNone = true, AppendKeywordsToMessage = true };
            AdicionarPalavras(pk.Keywords, "Quantidade", "Numero", "Bitola", "Espacamento", "Comprimento", "Ok");
            pk.Keywords.Default = "Ok";
            var r = ed.GetKeywords(pk);
            if (r.Status != PromptStatus.OK) return null;
            switch (r.StringResult)
            {
                case "Ok": return c;
                case "Quantidade": c ^= CamposDescricao.Quantidade; break;
                case "Numero": c ^= CamposDescricao.Numero; break;
                case "Bitola": c ^= CamposDescricao.Bitola; break;
                case "Espacamento": c ^= CamposDescricao.Espacamento; break;
                case "Comprimento": c ^= CamposDescricao.Comprimento; break;
            }
        }
    }

    /// <summary>
    /// Barra selecionada: usa a seleção prévia (pickfirst) se ela for uma única armadura; senão pede.
    /// Os comandos que usam isto precisam de CommandFlags.UsePickSet.
    /// </summary>
    internal static ObjectId SelecionarBarra(Editor ed, Database db, string msg) => SelecionarBarra(ed, db, msg, out _);

    /// <summary>Como acima, devolvendo também o ponto clicado (WCS); nulo quando veio da seleção prévia.</summary>
    internal static ObjectId SelecionarBarra(Editor ed, Database db, string msg, out Point3d? clique)
    {
        clique = null;
        var impl = ed.SelectImplied();
        if (impl.Status == PromptStatus.OK && impl.Value != null)
        {
            ed.SetImpliedSelection(new ObjectId[0]);
            ObjectId unica = ObjectId.Null;
            int quantas = 0;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (var id in impl.Value.GetObjectIds())
                {
                    var pl = ServicoBarra.ResolverBarra(tr, id);
                    if (pl != null && pl.ObjectId != unica) { unica = pl.ObjectId; quantas++; }
                }
                tr.Commit(); // nunca abortar transações (armadilha do GstarCAD)
            }
            if (quantas == 1) return unica;
        }
        while (true)
        {
            var r = ed.GetEntity(new PromptEntityOptions(msg));
            if (r.Status != PromptStatus.OK) return ObjectId.Null;
            ObjectId achada;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                achada = ServicoBarra.ResolverBarra(tr, r.ObjectId)?.ObjectId ?? ObjectId.Null;
                tr.Commit();
            }
            if (!achada.IsNull)
            {
                clique = r.PickedPoint.TransformBy(ed.CurrentUserCoordinateSystem);
                return achada;
            }
            ed.WriteMessage("\nIsto não é uma armadura.");
        }
    }

    internal static void AdicionarPalavras(KeywordCollection kw, params string[] palavras)
    {
        foreach (var p in palavras) kw.Add(p);
    }

    private static string SN(bool v) => v ? "sim" : "não";

    private static string NomeFormato(FormatoSegmento f) => f switch
    {
        FormatoSegmento.Gancho45 => "gancho 45°",
        FormatoSegmento.Gancho90 => "gancho 90°",
        FormatoSegmento.Gancho180 => "gancho 180°",
        FormatoSegmento.Curva => "curva",
        _ => "linha",
    };

    // ================= PERFIL I e CHAPA DE ALMA (prévia no núcleo, D26) =================

    /// <summary>Situação de uma verificação em texto curto para a linha de comando.</summary>
    private static string Situacao(DEB.Core.Normas.Verificacao.SituacaoVerificacao s) =>
        s == DEB.Core.Normas.Verificacao.SituacaoVerificacao.Ok ? "OK"
        : s == DEB.Core.Normas.Verificacao.SituacaoVerificacao.Conferir ? "Conferir" : "NÃO ATENDE";

    /// <summary>Perfil I do catálogo (ou soldado "CVS d x bf x tf x tw") pelo nome digitado; null = cancelado ou não reconhecido.</summary>
    private static PerfilI PedirPerfil(Editor ed, string mensagem, string padrao)
    {
        var r = ed.GetString(new PromptStringOptions($"\n{mensagem} (ex.: W310X38.7, HP250X62, CVS 400x200x9.5x6.3) <{padrao}>") { AllowSpaces = true });
        if (r.Status != PromptStatus.OK) return null;
        string nome = string.IsNullOrWhiteSpace(r.StringResult) ? padrao : r.StringResult;
        var p = PerfilI.Buscar(nome);
        if (p == null) ed.WriteMessage($"\nPerfil \"{nome}\" não reconhecido.");
        return p;
    }

    /// <summary>Aço estrutural pelo nome (lista do núcleo); null = cancelado ou não encontrado.</summary>
    private static AcoEstrutural PedirAcoEstrutural(Editor ed, string mensagem, string padrao)
    {
        ed.WriteMessage($"\nAços: {string.Join(", ", AcoEstrutural.Lista.Select(a => a.Nome))}");
        var r = ed.GetString(new PromptStringOptions($"\n{mensagem} <{padrao}>") { AllowSpaces = true });
        if (r.Status != PromptStatus.OK) return null;
        string nome = string.IsNullOrWhiteSpace(r.StringResult) ? padrao : r.StringResult;
        var a = AcoEstrutural.Buscar(nome);
        if (a == null) ed.WriteMessage($"\nAço \"{nome}\" não encontrado.");
        return a;
    }

    [Rt.CommandMethod("ARMPERFILI")]
    public void ArmPerfilI() => Executar("ARMPERFILI", (doc, ed, db, cfg) =>
    {
        var perfil = PedirPerfil(ed, "Perfil I", "W310X38.7");
        if (perfil == null) return;
        var aco = PedirAcoEstrutural(ed, "Aço do perfil", "A572");
        if (aco == null) return;
        // comprimentos de flambagem e da flambagem lateral (cm); números lidos pelo CAD (vírgula ou ponto, sem depender do Windows)
        double? lx = PedirReal(ed, "Comprimento de flambagem Lx (cm)", 600, 1); if (lx == null) return;
        double? ly = PedirReal(ed, "Comprimento de flambagem Ly (cm)", lx.Value, 1); if (ly == null) return;
        double? lb = PedirReal(ed, "Comprimento destravado Lb (cm)", ly.Value, 1); if (lb == null) return;
        double? cb = PedirReal(ed, "Cb", 1.0, 1); if (cb == null) return;
        var comprimentos = new ComprimentosBarra { Lx = lx.Value, Ly = ly.Value, Lz = ly.Value, Lb = lb.Value, Cb = cb.Value };

        var previa = new PreviaPerfilI(PerfilIModelo.De(perfil, aco, comprimentos));
        foreach (var a in previa.Validar()) ed.WriteMessage($"\nAviso: {a}");
        ed.WriteMessage("\n--- Prévia do perfil I ---");
        ed.WriteMessage($"\nPerfil: {perfil.Nome}   Aço: {aco.Nome}");
        ed.WriteMessage($"\nMassa: {previa.Modelo.Massa():0.0} kg   Volume: {previa.Modelo.Volume():0.000} m³");
        if (previa.Resultado == null) { ed.WriteMessage("\nSem verificações (modelo incompleto para o cálculo)."); return; }
        ed.WriteMessage($"\nVerificações: {previa.Resultado.Verificacoes.Count} — situação geral: {Situacao(previa.Resultado.Situacao)}");
        foreach (var v in previa.Resultado.Verificacoes)
            ed.WriteMessage($"\n  {v.Codigo}: {v.Descricao} = {v.Valor} ({Situacao(v.Situacao)})");
    });

    [Rt.CommandMethod("ARMCHAPAALMA")]
    public void ArmChapaAlma() => Executar("ARMCHAPAALMA", (doc, ed, db, cfg) =>
    {
        var viga = PedirPerfil(ed, "Perfil da viga", "W310X38.7");
        if (viga == null) return;
        var acoViga = PedirAcoEstrutural(ed, "Aço da viga", "A572");
        if (acoViga == null) return;
        var acoChapa = PedirAcoEstrutural(ed, "Aço da chapa", "A36");
        if (acoChapa == null) return;
        ed.WriteMessage($"\nParafusos: {string.Join(", ", TipoParafuso.Lista.Select(p => p.Nome))}");
        var rp = ed.GetString(new PromptStringOptions("\nTipo de parafuso <A325>") { AllowSpaces = true });
        if (rp.Status != PromptStatus.OK) return;
        var parafuso = TipoParafuso.Buscar(string.IsNullOrWhiteSpace(rp.StringResult) ? "A325" : rp.StringResult);

        // valores padrão do núcleo (DadosChapaAlma); números lidos pelo CAD: "9.5" e "9,5" valem 9,5 em qualquer Windows
        var d0 = new DadosChapaAlma();
        double? db_ = PedirReal(ed, "Diâmetro do parafuso db (mm)", d0.Db, 6); if (db_ == null) return;
        int? n = PedirInteiro(ed, "Número de parafusos na fila N", 3, 2); if (n == null) return;
        double? s = PedirReal(ed, "Passo vertical s (mm)", d0.S, 1); if (s == null) return;
        double? tp = PedirReal(ed, "Espessura da chapa tp (mm)", d0.Tp, 1); if (tp == null) return;
        double? ev = PedirReal(ed, "Distância vertical de borda ev (mm)", d0.Ev, 1); if (ev == null) return;
        double? ehc = PedirReal(ed, "Distância horizontal de borda na chapa (mm)", d0.EhChapa, 1); if (ehc == null) return;
        double? ehv = PedirReal(ed, "Distância horizontal de borda na viga (mm)", d0.EhViga, 1); if (ehv == null) return;
        double? a = PedirReal(ed, "Excentricidade a, da solda à fila (mm)", d0.A, 1); if (a == null) return;
        double? perna = PedirReal(ed, "Perna do filete (mm)", d0.Perna, 1); if (perna == null) return;
        double? fw = PedirReal(ed, "Resistência do eletrodo fw (MPa)", d0.Fw, 1); if (fw == null) return;

        var dados = new DadosChapaAlma
        {
            Viga = viga, AcoViga = acoViga, AcoChapa = acoChapa, Parafuso = parafuso,
            Db = db_.Value, N = n.Value, S = s.Value, Tp = tp.Value, Ev = ev.Value, EhChapa = ehc.Value, EhViga = ehv.Value,
            A = a.Value, Perna = perna.Value, Fw = fw.Value,
        };
        // esforços de cálculo da ligação (sem eles as verificações não têm o que conferir)
        double? vd = PedirReal(ed, "Força cortante de cálculo Vd (kN)", 100, 0); if (vd == null) return;
        double? nd = PedirReal(ed, "Força normal de cálculo Nd, em módulo (kN)", 0, 0); if (nd == null) return;
        var previa = new PreviaChapaAlma(ChapaAlmaModelo.De(dados, new[] { ("ELU", vd.Value, nd.Value) }));
        foreach (var x in previa.Validar()) ed.WriteMessage($"\nAviso: {x}");
        ed.WriteMessage("\n--- Prévia da ligação por chapa de alma ---");
        foreach (var linha in previa.Resumo()) ed.WriteMessage("\n" + linha);
        if (previa.Resultado == null || previa.Resultado.Verificacoes.Count == 0)
        {
            ed.WriteMessage("\nSem verificações (modelo incompleto ou sem casos de esforço).");
            return;
        }
        foreach (var v in previa.Resultado.Verificacoes)
            ed.WriteMessage($"\n  {v.Codigo}: {v.Descricao} = {v.Valor} ({Situacao(v.Situacao)})");
    });
}
