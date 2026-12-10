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

[assembly: Rt.CommandClass(typeof(DEB.Cad.Testes.AutoTeste))]

namespace DEB.Cad.Testes;

/// <summary>
/// Teste de integração dentro do CAD. ARMTESTE cria barras pela API e enfileira comandos REAIS
/// (ERASE, COPY, MOVE, STRETCH, ARMRAATUALIZAR) para exercitar os eventos; ARMTESTE2 confere.
/// Relatório: %AppData%\PCEB\DEB.Cad\logs\autoteste.txt.
/// Com a variável de ambiente ARM_AUTOTESTE_SAIDA=<arquivo.dwg>, salva o desenho e fecha o CAD.
/// </summary>
public sealed class AutoTeste
{
    private static readonly Dictionary<string, string> H = new Dictionary<string, string>();
    private static readonly Dictionary<string, object> Antes = new Dictionary<string, object>();
    private static readonly StringBuilder Rel = new StringBuilder();
    private static int _ok, _falhas;

    private static string Arquivo => Path.Combine(Log.PastaLogs, "autoteste.txt");

    private static void Checar(bool cond, string descricao)
    {
        if (cond) _ok++; else _falhas++;
        Rel.AppendLine((cond ? "[OK]    " : "[FALHA] ") + descricao);
    }

    private static void Gravar()
    {
        Directory.CreateDirectory(Log.PastaLogs);
        File.WriteAllText(Arquivo, $"Autoteste {DateTime.Now:yyyy-MM-dd HH:mm:ss} — {_ok} ok, {_falhas} falha(s)\r\n" + Rel, Encoding.UTF8);
    }

    [Rt.CommandMethod("ARMTESTE")]
    public void Fase1() => Comandos.Executar("ARMTESTE", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0; H.Clear(); Antes.Clear();
        // modelo em mm de propósito: o plugin desenha em cm independentemente do INSUNITS
        db.Insunits = UnitsValue.Millimeters;

        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            Polyline Nova(string nome, double bitola, int qtd, double espac, params (double x, double y, double b)[] v)
            {
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                for (int i = 0; i < v.Length; i++) pl.AddVertexAt(i, new Point2d(v[i].x, v[i].y), v[i].b, 0, 0);
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = bitola, Quantidade = qtd, Espacamento = espac, Aco = bitola <= 5 ? "CA-60" : "CA-50" }, cfg);
                H[nome] = XDataCad.Hex(pl.ObjectId);
                return pl;
            }

            // A: L 300 + gancho 90° (ø10 → 11.5 cm)
            var a = Nova("A", 10, 4, 0, (0, 0, 0), (300, 0, 0), (300, 50, 0));
            var da = XDataCad.LerBarra(a);
            double g = cfg.Dobramento.ComprimentoGancho(FormatoSegmento.Gancho90, 10, "CA-50", false);
            GeometriaBarra.AlterarComprimento(a, 1, g);
            da.Segmentos[1].Formato = FormatoSegmento.Gancho90;
            da.Segmentos[1].ComprimentoRegistrado = g;
            XDataCad.Gravar(a, da);
            ServicoBarra.Atualizar(tr, a, cfg);
            Checar(Math.Abs(GeometriaBarra.Ler(a, 1)[1].Comprimento - 11.5) < 1e-6, "gancho 90° ø10 CA-50 = 11.5 cm");
            Checar(XDataCad.LerBarra(a).Segmentos[1].Formato == FormatoSegmento.Gancho90, "formato do gancho mantido após atualizar");

            // B: mesma forma de A, espelhada e desenhada ao contrário → deve receber o mesmo N
            var b = Nova("B", 10, 2, 0, (1000, 11.5, 0), (1000, 0, 0), (700, 0, 0));
            var db_ = XDataCad.LerBarra(b);
            db_.Segmentos[0].Formato = FormatoSegmento.Gancho90;
            db_.Segmentos[0].ComprimentoRegistrado = 11.5;
            XDataCad.Gravar(b, db_);
            ServicoBarra.Atualizar(tr, b, cfg);

            // C: reta ø12.5 c/15; D: barra com arco ø8 (CA-50); E: estribo-like ø5 fechado
            Nova("C", 12.5, 2, 15, (0, 100, 0), (500, 100, 0));
            Nova("D", 8, 3, 0, (0, 250, 0), (200, 250, 1), (400, 250, 0));
            var e = Nova("E", 5, 10, 15, (600, 200, 0), (620, 200, 0), (620, 250, 0), (600, 250, 0));
            e.Closed = true;
            ServicoBarra.Atualizar(tr, e, cfg);

            ServicoRA.Inserir(db, tr, new Point3d(0, -60, 0), cfg);
            tr.Commit();
        }

        using (var tr = db.TransactionManager.StartTransaction())
        {
            var dA = Barra(tr, db, "A"); var dB = Barra(tr, db, "B"); var dC = Barra(tr, db, "C");
            var dD = Barra(tr, db, "D"); var dE = Barra(tr, db, "E");
            Checar(dA.Numero > 0 && dA.Numero == dB.Numero, $"A e B (espelhada/invertida) com o mesmo N (A=N{dA.Numero}, B=N{dB.Numero})");
            Checar(new[] { dE.Numero, dD.Numero, dA.Numero, dC.Numero }.SequenceEqual(new[] { 1, 2, 3, 4 }),
                $"numeração por bitola: ø5=N{dE.Numero} ø8=N{dD.Numero} ø10=N{dA.Numero} ø12.5=N{dC.Numero}");
            Checar(!string.IsNullOrEmpty(dA.HandleDescricao), "A tem descrição");
            var cotaA = Ent<DBText>(tr, db, dA.Segmentos[0].HandleCota);
            Checar(dA.Escala == 10 && cotaA != null && Math.Abs(cotaA.Height - 2) < 1e-9,
                $"escala base 1:10 → texto 2 un (escala {dA.Escala}, altura {cotaA?.Height})");
            Checar(dA.Segmentos.All(s => !string.IsNullOrEmpty(s.HandleCota)), "A tem cota em todos os segmentos");
            Checar(dE.Segmentos.Count == 4, "estribo fechado com 4 segmentos");
            Checar(dD.Segmentos[1].Formato == FormatoSegmento.Curva && dD.Segmentos[0].Formato == FormatoSegmento.Linha,
                "segmento em arco marcado como Curva");
            var descA = Ent<MText>(tr, db, dA.HandleDescricao);
            Rel.AppendLine("        descrição A: " + descA?.Contents);
            // comprimento real: 300 + 11,5 = 311,5 − (2·3,5 − 3·π/2 = 2,29) da dobra do gancho = 309,2
            Checar(descA != null && descA.Contents.StartsWith("4 N3 %%c10.0 C=309"), "texto da descrição de A (4 N3 ø10.0 C=309, real)");
            var tabela = Desenho.Entidades<Table>(db, tr).Select(id => (Table)tr.GetObject(id, OpenMode.ForRead)).FirstOrDefault();
            Checar(tabela != null && tabela.Rows.Count >= 2 + 4 + 2 + 4, $"tabela RA criada ({tabela?.Rows.Count} linhas)");

            H["descC"] = dC.HandleDescricao;
            H["descA"] = dA.HandleDescricao;
            Antes["descA.dx"] = dA.DescricaoDx;
            Antes["guidA"] = dA.Id;
            Antes["nA"] = dA.Numero;
            tr.Commit();
        }
        Gravar();

        // comandos reais, executados em sequência depois deste
        string Sel(string h) => $"(handent \"{h}\")";
        doc.SendStringToExecute($"_.ERASE {Sel(H["descC"])}\n\n", true, false, true);
        doc.SendStringToExecute("ARMTESTEMARCA\n", true, false, true);
        doc.SendStringToExecute($"_.MOVE {Sel(H["descA"])}\n\n0,0\n50,0\n", true, false, true);
        doc.SendStringToExecute("ARMTESTEMARCA\n", true, false, true);
        // COPY pode estar em modo múltiplo ou único (COPYMODE do perfil): ESC encerra nos dois casos
        // (um Enter extra repetia o COPY no modo único e engolia o STRETCH seguinte)
        doc.SendStringToExecute($"_.COPY {Sel(H["A"])}\n\n0,0\n0,400\n\x1B\x1B", true, false, true);
        doc.SendStringToExecute("ARMTESTEMARCA\n", true, false, true);
        doc.SendStringToExecute("_.STRETCH _C 690,-5 710,5\n\n0,0\n-30,0\n", true, false, true);
        // ARMBARRA digitado como o usuário: reta, ponto errado desfeito, reta, arco por 3 pontos, Enter
        doc.SendStringToExecute("ARMBARRA\n0,600\n100,600\n999,999\nD\n100,650\nA\n150,700\n200,650\n\n", true, false, true);
        doc.SendStringToExecute("ARMRAATUALIZAR\n", true, false, true);
        doc.SendStringToExecute("ARMTESTE2\n", true, false, true);
    }, suspender: false);

    /// <summary>
    /// Só a paleta com DUAS barras selecionadas: no AutoCAD 2025/2026 (.NET 8) a fusão do PropertyGrid
    /// sumia com quase todas as opções quando o conversor devolvia a coleção com a ordem declarada
    /// (relato do usuário, 2026-11-05). Rode com o desenho vazio: cria duas barras longe do resto.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEPALETA")]
    public void SoPaleta() => Comandos.Executar("ARMTESTEPALETA", (doc, ed, db, cfg) =>
    {
        Log.Info("autoteste: ARMTESTEPALETA inicio");
        Rel.Clear(); _ok = _falhas = 0; H.Clear();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            Polyline Nova(string nome, double y)
            {
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                pl.AddVertexAt(0, new Point2d(12000, y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(12300, y), 0, 0, 0);
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = 10, Quantidade = 2, Aco = "CA-50" }, cfg);
                H[nome] = XDataCad.Hex(pl.ObjectId);
                return pl;
            }
            Nova("A", -5000);
            Nova("B", -5100);
            tr.Commit();
        }

        Paleta.PaletaArmadura.Mostrar();
        System.Windows.Forms.Application.DoEvents();
        var ids = new[] { Id(db, H["A"]), Id(db, H["B"]) };
        doc.Editor.SetImpliedSelection(ids);
        Paleta.PaletaArmadura.Recarregar();
        System.Windows.Forms.Application.DoEvents();
        var mostradas = Paleta.PaletaArmadura.Mostradas;
        var itens = Paleta.PaletaArmadura.ItensVisiveisParaTeste();
        Checar(mostradas.Count == 2, $"paleta: 2 barras lidas ({mostradas.Count})");
        Checar(itens.Contains("Bitola (mm)") && itens.Contains("Aço") && itens.Contains("Quantidade") &&
               itens.Contains("Descrição") && itens.Contains("Mostrar quantidade"),
            $"paleta: com 2 barras, as opções continuam ({itens.Count}: {string.Join(", ", itens)})");
        Checar(!itens.Contains("Segmentos"), "paleta: segmentos não aparecem com 2 barras");
        doc.Editor.SetImpliedSelection(new ObjectId[0]);

        // descrição girada com o maior segmento, também na cópia só da barra (pedido de 2026-11-05)
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            Polyline Inclinada(double x0, double y0, double angGraus)
            {
                double a = angGraus * Math.PI / 180;
                var p0 = new Point2d(x0, y0);
                var p1 = p0 + new Vector2d(Math.Cos(a), Math.Sin(a)) * 300;
                var p2 = p1 + new Vector2d(-Math.Sin(a), Math.Cos(a)) * 40;
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                pl.AddVertexAt(0, p0, 0, 0, 0);
                pl.AddVertexAt(1, p1, 0, 0, 0);
                pl.AddVertexAt(2, p2, 0, 0, 0);
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = 10, Quantidade = 2, Aco = "CA-50" }, cfg);
                return pl;
            }
            double Rot(Polyline pl) => ServicoBarra.Parte<MText>(tr, db, XDataCad.LerBarra(pl).HandleDescricao,
                TipoParte.Descricao, XDataCad.Hex(pl.ObjectId))?.Rotation ?? double.NaN;
            // o AutoCAD normaliza Rotation para [0, 2π): -30° volta como 330° — compara o ângulo módulo 360°
            bool Perto(double rad, double graus)
            {
                double dif = Math.IEEERemainder(rad - graus * Math.PI / 180, 2 * Math.PI);
                return Math.Abs(dif) < 1e-6;
            }

            var i30 = Inclinada(12000, -5400, 30);
            Checar(Perto(Rot(i30), 30), $"descrição girada com o maior segmento (30° → {Rot(i30) * 180 / Math.PI:0.##}°)");
            var i150 = Inclinada(12600, -5400, 150);
            Checar(Perto(Rot(i150), -30), $"segmento a 150°: texto legível a -30° ({Rot(i150) * 180 / Math.PI:0.##}°)");
            var i90 = Inclinada(13000, -5400, 90);
            Checar(Perto(Rot(i90), 90), $"segmento vertical: texto a 90° ({Rot(i90) * 180 / Math.PI:0.##}°)");

            // cópia só da barra (como o COPY sem o texto): o vínculo aponta para a descrição do original,
            // a validação recíproca descarta e a cópia recria a sua — tem de nascer girada também
            var copia = (Polyline)i30.Clone();
            copia.TransformBy(Matrix3d.Displacement(new Vector3d(0, -300, 0)));
            esp.AppendEntity(copia);
            tr.AddNewlyCreatedDBObject(copia, true);
            ServicoBarra.Atualizar(tr, copia, cfg);
            var dCop = XDataCad.LerBarra(copia);
            Checar(dCop.HandleDescricao != XDataCad.LerBarra(i30).HandleDescricao && Perto(Rot(copia), 30),
                $"cópia da barra: descrição própria e girada ({Rot(copia) * 180 / Math.PI:0.##}°)");

            // relato do usuário (2026-11-05): barra vertical com a chamada HORIZONTAL em outra posição —
            // a cópia tem de manter o texto como o do original (horizontal, mesma posição relativa)
            var descV = ServicoBarra.Parte<MText>(tr, db, XDataCad.LerBarra(i90).HandleDescricao,
                TipoParte.Descricao, XDataCad.Hex(i90.ObjectId));
            descV.UpgradeOpen();
            descV.Rotation = 0;
            descV.Location += new Vector3d(-80, 120, 0);
            ServicoBarra.Atualizar(tr, i90, cfg);
            var dV = XDataCad.LerBarra(i90);
            var copiaV = (Polyline)i90.Clone();
            copiaV.TransformBy(Matrix3d.Displacement(new Vector3d(400, 0, 0)));
            esp.AppendEntity(copiaV);
            tr.AddNewlyCreatedDBObject(copiaV, true);
            ServicoBarra.Atualizar(tr, copiaV, cfg);
            var descCopV = ServicoBarra.Parte<MText>(tr, db, XDataCad.LerBarra(copiaV).HandleDescricao,
                TipoParte.Descricao, XDataCad.Hex(copiaV.ObjectId));
            var o0 = copiaV.GetPoint2dAt(0);
            Checar(descCopV != null && descCopV.ObjectId != descV.ObjectId && Perto(descCopV.Rotation, 0)
                   && Math.Abs(descCopV.Location.X - (o0.X + dV.DescricaoDx)) < 1e-6
                   && Math.Abs(descCopV.Location.Y - (o0.Y + dV.DescricaoDy)) < 1e-6,
                $"cópia de barra vertical com chamada horizontal: texto continua horizontal ({Rot(copiaV) * 180 / Math.PI:0.##}°) e no mesmo lugar relativo");

            // original apagado antes da atualização da cópia (sem texto para consultar): vale a rotação guardada
            var copiaV2 = (Polyline)i90.Clone();
            copiaV2.TransformBy(Matrix3d.Displacement(new Vector3d(800, 0, 0)));
            esp.AppendEntity(copiaV2);
            tr.AddNewlyCreatedDBObject(copiaV2, true);
            descV.Erase();
            ServicoBarra.Atualizar(tr, copiaV2, cfg);
            Checar(Perto(Rot(copiaV2), 0), $"cópia sem o texto original: usa a rotação guardada ({Rot(copiaV2) * 180 / Math.PI:0.##}°)");
            tr.Commit();
        }
        Gravar();
        Log.Info($"autoteste: ARMTESTEPALETA fim ({_ok} ok, {_falhas} falha(s))");
        doc.Editor.SetImpliedSelection(new ObjectId[0]);
        Paleta.PaletaArmadura.Recarregar();
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTE2")]
    public void Fase2() => Comandos.Executar("ARMTESTE2", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var barras = Desenho.Entidades<Polyline>(db, tr)
                .Select(id => (Polyline)tr.GetObject(id, OpenMode.ForRead))
                .Select(pl => (pl, d: XDataCad.LerBarra(pl))).Where(x => x.d != null).ToList();
            Checar(Id(db, H["C"]).IsErased, "ERASE da descrição apagou a barra C");
            Checar(Desenho.Entidades<DBText>(db, tr).Select(i => (DBText)tr.GetObject(i, OpenMode.ForRead))
                       .All(t => XDataCad.Tipo(t) != TipoParte.Cota || ServicoBarra.BarraDaParte(tr, t) != null),
                   "nenhuma cota órfã");
            Checar(Desenho.Entidades<MText>(db, tr).Select(i => (MText)tr.GetObject(i, OpenMode.ForRead))
                       .All(t => XDataCad.Tipo(t) != TipoParte.Descricao || ServicoBarra.BarraDaParte(tr, t) != null),
                   "nenhuma descrição órfã");
            Checar(barras.Count == 6, $"6 barras após apagar C, copiar A e desenhar com ARMBARRA ({barras.Count})");

            var desenhada = barras.FirstOrDefault(x => x.pl.NumberOfVertices > 0 && x.pl.GetPoint2dAt(0).GetDistanceTo(new Point2d(0, 600)) < 1e-6);
            Checar(desenhada.pl != null, "ARMBARRA criou a barra digitada");
            if (desenhada.pl != null)
            {
                var geo = GeometriaBarra.Ler(desenhada.pl, 1);
                Rel.AppendLine("        ARMBARRA: " + string.Join(" + ", geo.Select(s => $"{s.Tipo} {s.Comprimento:0.##}")));
                Checar(geo.Count == 3 && Math.Abs(geo[0].Comprimento - 100) < 1e-6 && Math.Abs(geo[1].Comprimento - 50) < 1e-6,
                    "ARMBARRA: 'Desfazer' removeu o ponto errado (100 + 50 + arco)");
                Checar(geo.Count == 3 && geo[2].Tipo == TipoSegmento.Arco && Math.Abs(geo[2].Comprimento - Math.PI * 50) < 1e-6,
                    "ARMBARRA: arco por 3 pontos (meia-volta de raio 50 = 157.08)");
                Checar(desenhada.d.Bitola == cfg.BitolaCorrente && !string.IsNullOrEmpty(desenhada.d.HandleDescricao),
                    "ARMBARRA: bitola corrente e descrição criada");
            }

            var copia = barras.FirstOrDefault(x => XDataCad.Hex(x.pl.ObjectId) != H["A"] && x.pl.NumberOfVertices == 3
                                                   && Math.Abs(x.pl.GetPoint2dAt(0).Y - 400) < 1e-6);
            Checar(copia.pl != null, "COPY criou a cópia de A");
            if (copia.pl != null)
            {
                Checar(copia.d.Id != (Guid)Antes["guidA"], "cópia recebeu GUID novo");
                Checar(!string.IsNullOrEmpty(copia.d.HandleDescricao) && copia.d.HandleDescricao != H["descA"], "cópia tem a sua própria descrição");
                Checar(copia.d.Numero == (int)Antes["nA"], $"cópia igual a A mantém o N (N{copia.d.Numero})");
                var dc = Ent<MText>(tr, db, copia.d.HandleDescricao);
                Checar(dc != null && Math.Abs(dc.Location.Y - (400 + Barra(tr, db, "A").DescricaoDy)) < 1e-6, "descrição da cópia na mesma posição relativa");
            }

            var dA = Barra(tr, db, "A");
            var descA = Ent<MText>(tr, db, H["descA"]);
            Rel.AppendLine($"        descA: handle atual {dA.HandleDescricao} (antes {H["descA"]}), dx {dA.DescricaoDx} (antes {Antes["descA.dx"]}), " +
                           $"local {descA?.Location}");
            Checar(Math.Abs(dA.DescricaoDx - ((double)Antes["descA.dx"] + 50)) < 1e-6, "MOVE da descrição atualizou a posição guardada");
            Checar(!Id(db, H["A"]).IsErased, "mover a descrição não apagou a barra");

            var dB = Barra(tr, db, "B");
            var cotaB = Ent<DBText>(tr, db, dB.Segmentos[1].HandleCota);
            Checar(cotaB?.TextString == "330", $"STRETCH atualizou a cota de B ({cotaB?.TextString})");
            Checar(dB.Segmentos[0].Formato == FormatoSegmento.Gancho90, "gancho de B não esticado continua gancho");
            Checar(dB.Numero != dA.Numero, $"B alterada recebeu outro N (A=N{dA.Numero}, B=N{dB.Numero})");
            tr.Commit();
        }

        TestarPaleta(doc, db, cfg);
        TestarTabela(doc, db, cfg);

        // barra nova (N0) + comando da lista "atualiza a RA antes" → ARMTESTE3 confere a numeração
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var pl = new Polyline();
            pl.SetDatabaseDefaults(db);
            pl.AddVertexAt(0, new Point2d(0, 900), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(180, 900), 0, 0, 0);
            esp.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = 16, Quantidade = 2 }, cfg);
            H["F"] = XDataCad.Hex(pl.ObjectId);

            // G: estribo ø5 fechado 20×50; H: barra ø10 reta — para as faixas
            Polyline Nova(string nome, double bitola, string aco, bool fechada, params (double x, double y)[] v)
            {
                var p = new Polyline();
                p.SetDatabaseDefaults(db);
                for (int i = 0; i < v.Length; i++) p.AddVertexAt(i, new Point2d(v[i].x, v[i].y), 0, 0, 0);
                p.Closed = fechada;
                esp.AppendEntity(p);
                tr.AddNewlyCreatedDBObject(p, true);
                ServicoBarra.Criar(tr, p, new DadosArmadura { Bitola = bitola, Aco = aco, Estribo = fechada, Quantidade = 1 }, cfg);
                H[nome] = XDataCad.Hex(p.ObjectId);
                return p;
            }
            Nova("G", 5, "CA-60", true, (1500, 300), (1520, 300), (1520, 350), (1500, 350));
            Nova("H", 10, "CA-50", false, (0, -400), (150, -400));
            Nova("R", 12.5, "CA-50", false, (3000, 500), (3200, 500), (3200, 550));

            // forma de uma seção 30×60 (linhas simples) para o "ponto no cobrimento"
            foreach (var (a, b) in new[] { ((4000.0, 0.0), (4030.0, 0.0)), ((4000.0, 0.0), (4000.0, 60.0)), ((4030.0, 0.0), (4030.0, 60.0)) })
            {
                var ln = new Line(new Point3d(a.Item1, a.Item2, 0), new Point3d(b.Item1, b.Item2, 0));
                ln.SetDatabaseDefaults(db);
                esp.AppendEntity(ln);
                tr.AddNewlyCreatedDBObject(ln, true);
            }
            tr.Commit();
        }
        cfg.ComandosQueAtualizamRA.Add("ARMTESTEMARCA");
        Gravar();

        // estribo simples pela repetição (opções de teste; as do usuário voltam no fim)
        _estriboDoUsuario = Plugin.Config.UltimoEstribo;
        Plugin.Config.UltimoEstribo = new Core.Estribos.OpcoesEstribo
        {
            Formato = Core.Estribos.FormatoEstribo.Simples, Gancho = FormatoSegmento.Gancho45, Bitola = 5, Aco = "CA-60",
            UsarSecao = true, Cobrimento = 2.5, Espacamento = 15, DimensoesFixas = false,
        };
        doc.SendStringToExecute("ARMESTRIBOREP\n2000,0\n2020,-50\n2100,0\n2200,0\n2200,-300\n2230,-150\n\n\n", true, false, true);

        // faixas digitadas como o usuário, com a barra pré-selecionada (pickfirst)
        string Pre(string h) => $"(sssetfirst nil (ssadd (handent \"{h}\")))\n";
        doc.SendStringToExecute(Pre(H["G"]) + "ARMFAIXAORT\n1000,0\n1400,0\n1200,-30\n15\n\n", true, false, true);
        doc.SendStringToExecute(Pre(H["H"]) + "ARMCORTECOTAORT\n0,-300\n100,-300\n50,-330\n20\n50,-280\n\n", true, false, true);
        doc.SendStringToExecute(Pre(H["H"]) + "ARMCHAMADA\n200,-300\n220,-300\n\n260,-260\n3\n\n", true, false, true);
        doc.SendStringToExecute(Pre(H["H"]) + "ARMINDICACAO\n300,-300\n\n320,-260\n\n", true, false, true);
        // esticar a faixa de G (400 → 300) e copiar a faixa de corte de H (soma mais uma)
        doc.SendStringToExecute("_.STRETCH _C 1390,-10 1410,10\n\n0,0\n-100,0\n", true, false, true);
        doc.SendStringToExecute("_.COPY _C -5,-335 105,-325\n\n0,0\n0,-100\n\x1B\x1B", true, false, true);
        // rebater R para baixo; esticar a rebatida (50 → 80) e depois movê-la (só o deslocamento muda)
        doc.SendStringToExecute(Pre(H["R"]) + "ARMREBATER\n3000,500\n3000,300\n", true, false, true);
        doc.SendStringToExecute("_.STRETCH _C 3195,545 3205,555\n\n0,0\n0,30\n", true, false, true);
        doc.SendStringToExecute("_.MOVE _C 3095,495 3105,505\n\n0,0\n100,0\n", true, false, true);
        // mover a barra: a rebatida fica onde está (pedido do usuário, 19/11/2026)
        doc.SendStringToExecute("_.MOVE _C 2995,295 3005,305\n\n0,0\n0,-50\n", true, false, true);
        // U pelo cobrimento: linha esquerda (lado de dentro), ponto no topo, fundo, direita, ponto no topo
        doc.SendStringToExecute("_.ZOOM _W 3990,-10 4040,70\n", true, false, true);
        doc.SendStringToExecute("ARMBARRA\nCobrimento\n2.5\n4000,40\n4010,40\nPonto\n4005,55\n4015,0\n4030,30\nPonto\n4020,55\n\n",
            true, false, true);
        doc.SendStringToExecute("ARMTESTEMARCA\n", true, false, true);
        doc.SendStringToExecute("ARMTESTE3\n", true, false, true);
    }, suspender: false);

    /// <summary>
    /// Descrição da faixa em cota em texto próprio (D63, item 14): larga = MText com a largura da faixa, comprimento sozinho na cota;
    /// estreita = fora, para o lado, com chamada do meio da faixa; texto e chamada movidos à mão ficam; ARMTEXTOPADRAO volta; lado
    /// forçado; desenho antigo ("descrição\Xcomprimento") vira o formato novo na atualização. Pela API, no mesmo comando.
    /// </summary>
    private static void TestarDescricaoDaFaixaEmCota(Transaction tr, Database db, Core.Configuracao.ConfiguracaoArmadura cfg, double y0,
        Func<bool, (double x, double y)[], Polyline> poli)
    {
        double yb = y0 - 400;
        var bn = poli(false, new[] { (15000.0, yb), (15300.0, yb) });
        ServicoBarra.Criar(tr, bn, new DadosArmadura { Bitola = 6.3, Quantidade = 1, Escala = 25 }, cfg);
        // larga: dentro, com a largura da faixa
        var idL = ServicoFaixa.Criar(tr, bn, new DadosFaixa { Tipo = TipoFaixa.Ortogonal, Espacamento = 10, P1X = 15000, P1Y = yb - 50, P2X = 15300, P2Y = yb - 50 },
            new Point3d(15150, yb - 70, 0), cfg);
        var dimL = (Dimension)tr.GetObject(idL, OpenMode.ForRead);
        var dL = ServicoFaixa.DescricaoDaCota(tr, dimL);
        double hT = dL?.TextHeight ?? 1;
        Rel.AppendLine($"        faixa larga: \"{dL?.Contents}\" largura {dL?.Width:0.##} ({dL?.Attachment}); cota \"{dimL.DimensionText}\"");
        Checar(dL != null && dimL.DimensionText == "\\X300" && dL.Attachment == AttachmentPoint.BottomCenter && Math.Abs(dL.Width - (300 - 0.5 * hT)) < 1e-6
               && dL.Location.Y > yb - 70 && ServicoFaixa.Ler(dimL).Partes.All(h => Ent<Line>(tr, db, h) == null),
            "faixa larga: descrição num MText com a largura da faixa, acima da linha; o comprimento sozinho na cota");
        // estreita (8): fora, à direita (Auto), com chamada do meio da faixa
        var idE = ServicoFaixa.Criar(tr, bn, new DadosFaixa { Tipo = TipoFaixa.Ortogonal, Espacamento = 5, P1X = 15000, P1Y = yb - 150, P2X = 15008, P2Y = yb - 150 },
            new Point3d(15004, yb - 170, 0), cfg);
        var dimE = (Dimension)tr.GetObject(idE, OpenMode.ForRead);
        MText dE() => ServicoFaixa.DescricaoDaCota(tr, dimE);
        Line lE() => ServicoFaixa.Ler(dimE).Partes.Select(h => Ent<Line>(tr, db, h)).FirstOrDefault(l => l != null);
        var meio = new Point3d(15004, yb - 170, 0);
        Rel.AppendLine($"        faixa estreita: \"{dE()?.Contents}\" em {dE()?.Location} ({dE()?.Attachment}, largura {dE()?.Width:0.##}); chamada {lE()?.StartPoint} → {lE()?.EndPoint}");
        Checar(dE() != null && dE().Width == 0 && dE().Attachment == AttachmentPoint.BottomLeft && dE().Location.X > 15008
               && lE() != null && lE().StartPoint.DistanceTo(meio) < 1e-6 && lE().EndPoint.X > 15008 && lE().EndPoint.X < dE().GeometricExtents.MinPoint.X,
            "faixa estreita: descrição fora, à direita, com linha de chamada do meio da faixa até o texto");
        // texto movido à mão (como o Sincronizador registra): fica onde o usuário pôs, e a chamada vai junto
        var t = dE(); t.UpgradeOpen();
        var onde = t.Location + new Vector3d(20, 15, 0);
        t.Location = onde;
        bool reg = ServicoFaixa.RegistrarTextoMovido(tr, t);
        ServicoBarra.Atualizar(tr, bn, cfg);
        Checar(reg && dE().Location.DistanceTo(onde) < 1e-6 && lE().StartPoint.DistanceTo(meio) < 1e-6 && lE().EndPoint.X < dE().GeometricExtents.MinPoint.X
               && lE().EndPoint.Y > yb - 170 + 10, $"descrição movida à mão continua no lugar e a chamada a acompanha ({dE().Location})");
        // ponta da chamada arrastada (do lado da faixa): continua lá
        var ln = lE(); ln.UpgradeOpen();
        var ponta = new Point3d(15002, yb - 170, 0);
        ln.StartPoint = ponta;
        bool regL = ServicoFaixa.RegistrarLinhaEditada(tr, ln);
        ServicoBarra.Atualizar(tr, bn, cfg);
        Checar(regL && lE().StartPoint.DistanceTo(ponta) < 1e-6, $"ponta da chamada arrastada fica onde o usuário pôs ({lE().StartPoint})");
        // ARMTEXTOPADRAO: volta à posição da regra
        ServicoBarra.RestaurarPosicoes(tr, bn, cfg);
        var fE = ServicoFaixa.Ler(dimE);
        Checar(!fE.TextoMovido && !fE.TemInicioChamada && lE().StartPoint.DistanceTo(meio) < 1e-6 && dE().Location.Y < onde.Y - 10,
            "ARMTEXTOPADRAO: descrição e chamada da faixa em cota de volta à posição da regra");
        // lado forçado (paleta "Lado da chamada" = Esquerda)
        fE.LadoChamada = LadoChamadaFaixa.Esquerda;
        dimE.UpgradeOpen();
        XDataCad.Gravar(dimE, fE);
        ServicoBarra.Atualizar(tr, bn, cfg);
        Checar(dE().Attachment == AttachmentPoint.BottomRight && dE().GeometricExtents.MaxPoint.X < 15000 && lE().EndPoint.X < 15000,
            "lado da chamada = Esquerda: descrição à esquerda da faixa");
        // desenho antigo: descrição no texto da cota e sem o MText próprio → a atualização passa ao formato novo
        var velho = dL; velho.UpgradeOpen(); velho.Erase();
        dimL.UpgradeOpen();
        dimL.DimensionText = "31 N1 c/10\\X300";
        ServicoBarra.Atualizar(tr, bn, cfg);
        var dNovo = ServicoFaixa.DescricaoDaCota(tr, dimL);
        Checar(dNovo != null && dNovo.Contents.Contains(" N") && dNovo.Contents.EndsWith("c/10") && dimL.DimensionText == "\\X300",
            $"desenho antigo (\"descrição\\Xcomprimento\" na cota) vira o formato novo na atualização (\"{dNovo?.Contents}\" / \"{dimL.DimensionText}\")");
    }

    private static List<(Entity ent, DadosFaixa f)> Faixas(Transaction tr, Database db, string barra) =>
        Barra(tr, db, barra).Faixas
            .Select(h => Ent<Entity>(tr, db, h)).Where(e => e != null)
            .Select(e => (e, ServicoFaixa.Ler(e))).ToList();

    [Rt.CommandMethod("ARMTESTE3")]
    public void Fase3() => Comandos.Executar("ARMTESTE3", (doc, ed, db, cfg) =>
    {
        cfg.ComandosQueAtualizamRA.Remove("ARMTESTEMARCA");
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var dF = Barra(tr, db, "F");
            Checar(dF.Numero > 0, $"RA atualizada sozinha antes do comando da lista (barra nova virou N{dF.Numero})");

            // G: faixa ortogonal esticada para 300 cm c/15 → 21
            var fg = Faixas(tr, db, "G");
            var dimG = fg.Count == 1 ? fg[0].ent as Dimension : null;
            string descG = dimG == null ? "" : ServicoFaixa.TextoDaFaixa(tr, dimG) ?? "";
            Rel.AppendLine($"        faixa de G: \"{descG}\" / cota \"{dimG?.DimensionText}\" (medida {dimG?.Measurement:0.##})");
            // D63, item 14: a descrição num texto próprio e o comprimento sozinho na cota, abaixo da linha (\X300)
            Checar(dimG != null && descG.StartsWith("21 N") && descG.EndsWith("c/15") && dimG.DimensionText == "\\X300",
                "ARMFAIXAORT + STRETCH: faixa recalculada (300 cm c/15 = 21), descrição em texto próprio e o comprimento na cota");
            // faixa ortogonal nova nasce sem o diâmetro no texto (pedido do usuário, 2026-11-05)
            Checar(dimG != null && !descG.Contains("%%c"), $"ARMFAIXAORT: faixa nova sem o diâmetro ({descG})");
            Checar(Barra(tr, db, "G").Quantidade == 21, $"quantidade do estribo = soma das faixas ({Barra(tr, db, "G").Quantidade})");
            Checar(dimG != null && Math.Abs(dimG.Dimtxt - 2) < 1e-9, $"texto da faixa na escala da barra (2 un; {dimG?.Dimtxt})");

            // H: corte (6) + chamada (3) + indicação (0) + cópia do corte (6) = 15
            var fh = Faixas(tr, db, "H");
            Rel.AppendLine("        faixas de H: " + string.Join("; ", fh.Select(x => $"{x.f.Tipo} q={x.f.Quantidade} partes={x.f.Partes.Count}")));
            var cortes = fh.Where(x => x.f.Tipo == TipoFaixa.CorteCotaOrtogonal).ToList();
            Checar(fh.Count == 4 && cortes.Count == 2, $"H tem 4 faixas, 2 de corte (a copiada entrou) ({fh.Count})");
            bool EhCirculo(string hp) => Ent<Entity>(tr, db, hp) is Entity ep && (ep is Circle || ep is Polyline);
            Checar(cortes.All(c => c.f.Quantidade == 6 && c.f.Partes.Count(EhCirculo) == 6), "corte: 6 barras e 6 círculos em cada faixa");
            Checar(cortes.All(c => c.ent is Dimension dc && ServicoFaixa.DescricaoDaCota(tr, dc) != null), "corte + cota: descrição em texto próprio");
            var circulos = cortes.SelectMany(c => c.f.Partes).Where(EhCirculo).Distinct().Count();
            Checar(circulos == 12, $"a faixa copiada tem os próprios círculos ({circulos} distintos)");
            var circ = Ent<Entity>(tr, db, cortes[0].f.Partes[0]);
            Checar(circ is Polyline && ((Polyline)circ).Closed && circ.Layer == cfg.LayerCorte, "círculo do corte preenchido no layer de corte");
            var cham = fh.FirstOrDefault(x => x.f.Tipo == TipoFaixa.Chamada);
            Checar(cham.ent is MText mt && mt.Contents.StartsWith("3 N") && cham.f.Partes.Count == 2, "chamada: texto \"3 N…\" e 2 linhas");
            var ind = fh.FirstOrDefault(x => x.f.Tipo == TipoFaixa.Indicacao);
            Checar(ind.ent is MText mi && mi.Contents.StartsWith("N") && ind.f.Partes.Count == 1, "indicação: texto \"N…\" e 1 linha");
            Checar(Barra(tr, db, "H").Quantidade == 15, $"quantidade de H = 6 + 3 + 6 (indicação não soma) ({Barra(tr, db, "H").Quantidade})");

            TestarEstribos(tr, db, cfg);

            // rebatida
            var plR = (Polyline)tr.GetObject(Id(db, H["R"]), OpenMode.ForRead);
            var dR = XDataCad.LerBarra(plR);
            var geoR = GeometriaBarra.Ler(plR, 1);
            Rel.AppendLine($"        barra R: início {plR.GetPoint2dAt(0)}, segmentos {string.Join(" + ", geoR.Select(s => s.Comprimento.ToString("0.##")))}");
            Checar(plR.GetPoint2dAt(0).GetDistanceTo(new Point2d(3000, 250)) < 1e-6, "ARMREBATER levou a barra para o destino (e o MOVE, 50 abaixo)");
            Checar(dR.Rebatidas.Count == 1, $"barra lista 1 rebatida ({dR.Rebatidas.Count})");
            var reb = dR.Rebatidas.Count == 1 ? Ent<Polyline>(tr, db, dR.Rebatidas[0]) : null;
            if (reb != null)
            {
                Rel.AppendLine($"        rebatida: início {reb.GetPoint2dAt(0)}");
                Checar(geoR.Count == 2 && Math.Abs(geoR[1].Comprimento - 80) < 1e-6, "esticar a rebatida esticou a barra (50 → 80)");
                Checar(reb.GetPoint2dAt(0).GetDistanceTo(new Point2d(3100, 500)) < 1e-6, "mover a rebatida não moveu a barra e mover a barra não moveu a rebatida");
                var vR = XDataCad.LerVinculo(reb);
                Checar(Math.Abs(vR.Dx - (-100)) < 1e-6 && Math.Abs(vR.Dy - (-250)) < 1e-6, $"deslocamento guardado ({vR.Dx}, {vR.Dy})");
                Checar(!reb.Database.Equals(null) && XDataCad.LerBarra(reb) == null, "rebatida não entra como barra na relação do aço");
                // layer próprio, 0,15 mm, cor da barra (pedido do usuário, 24/11/2026) — e continua lá depois das atualizações
                var layerReb = (LayerTableRecord)tr.GetObject(reb.LayerId, OpenMode.ForRead);
                Checar(reb.Layer == cfg.LayerRebatida && plR.Layer == cfg.LayerBarra, $"rebatida no layer das rebatidas ({reb.Layer})");
                Checar((int)layerReb.LineWeight == 15 && reb.LineWeight == LineWeight.ByLayer, $"layer das rebatidas com 0,15 mm ({layerReb.LineWeight})");
                short CorEfetiva(Entity e) => e.Color.ColorMethod == ColorMethod.ByLayer
                    ? ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).Color.ColorIndex : e.Color.ColorIndex;
                Checar(CorEfetiva(reb) == CorEfetiva(plR), $"rebatida com a cor da barra ({CorEfetiva(reb)} × {CorEfetiva(plR)})");
                H["rebatida"] = dR.Rebatidas[0];
            }
            var descR = Ent<MText>(tr, db, dR.HandleDescricao);
            Checar(descR != null && descR.Location.Y < 400, "a descrição foi junto com a barra");
            // ponto no cobrimento: U 52,5 + 25 + 52,5 dentro da seção 30×60 com cobrimento 2,5
            var u = Desenho.Entidades<Polyline>(db, tr).Select(i => (Polyline)tr.GetObject(i, OpenMode.ForRead))
                .FirstOrDefault(p => XDataCad.LerBarra(p) != null && p.NumberOfVertices > 0
                                     && p.GetPoint2dAt(0).GetDistanceTo(new Point2d(4002.5, 55)) < 1e-6);
            Checar(u != null, "ARMBARRA pelo cobrimento criou a barra");
            if (u != null)
            {
                var gu = GeometriaBarra.Ler(u, 1);
                Rel.AppendLine("        U pelo cobrimento: " + string.Join(" → ", Enumerable.Range(0, u.NumberOfVertices).Select(i => u.GetPoint2dAt(i).ToString())));
                Checar(u.NumberOfVertices == 4 && u.GetPoint2dAt(1).GetDistanceTo(new Point2d(4002.5, 2.5)) < 1e-6
                       && u.GetPoint2dAt(2).GetDistanceTo(new Point2d(4027.5, 2.5)) < 1e-6
                       && u.GetPoint2dAt(3).GetDistanceTo(new Point2d(4027.5, 55)) < 1e-6,
                    "vértices nas interseções das linhas deslocadas (lado de dentro deduzido)");
                // ARMRECOTA: desliga a cota do fundo e pede para restaurar clicando no segmento
                var du = XDataCad.LerBarra(u);
                du.Segmentos[1].Cotar = false;
                u.UpgradeOpen();
                XDataCad.Gravar(u, du);
                using (Sincronizador.Suspender(doc)) ServicoBarra.Atualizar(tr, u, cfg);
                Checar(string.IsNullOrEmpty(XDataCad.LerBarra(u).Segmentos[1].HandleCota), "cota do fundo desligada");
                H["U"] = XDataCad.Hex(u.ObjectId);
            }

            // apaga a barra R (eventos): ARMTESTE4 confere que a rebatida sumiu junto
            plR.UpgradeOpen();
            plR.Erase();

            // apaga a chamada como o usuário (eventos) — ARMTESTE4 confere
            H["chamada"] = XDataCad.Hex(cham.ent.ObjectId);
            H["linhaChamada"] = cham.f.Partes[0];
            cham.ent.UpgradeOpen();
            cham.ent.Erase();

            // apaga só a linha da indicação (eventos): ela não pode voltar na regeneração
            var indL = Faixas(tr, db, "H").FirstOrDefault(x => x.f.Tipo == TipoFaixa.Indicacao);
            if (indL.ent != null && indL.f.Partes.Count == 1)
            {
                H["indicacao"] = XDataCad.Hex(indL.ent.ObjectId);
                var linha = Ent<Entity>(tr, db, indL.f.Partes[0]);
                linha.UpgradeOpen();
                linha.Erase();
            }

            // Enter dado pelo usuário ao editar a descrição de H e o texto de uma faixa de cota (eventos)
            var descH = Ent<MText>(tr, db, Barra(tr, db, "H").HandleDescricao);
            if (descH != null)
            {
                descH.UpgradeOpen();
                var pal = descH.Contents.Split(' ');
                descH.Contents = string.Join(" ", pal.Take(2)) + "\\P" + string.Join(" ", pal.Skip(2));
            }
            var fCota = Faixas(tr, db, "H").FirstOrDefault(x => x.f.TemCota);
            if (fCota.ent is Dimension dimQ && ServicoFaixa.DescricaoDaCota(tr, dimQ) is MText mq)
            {
                // Enter na descrição (texto próprio da faixa em cota, D63 item 14)
                H["faixaQuebra"] = XDataCad.Hex(dimQ.ObjectId);
                mq.UpgradeOpen();
                var pal = mq.Contents.Split(' ');
                mq.Contents = pal[0] + "\\P" + string.Join(" ", pal.Skip(1));
            }
            tr.Commit();
        }
        Gravar();
        doc.SendStringToExecute("_.ZOOM _W 3990,-10 4040,70\n", true, false, true);
        doc.SendStringToExecute("ARMRECOTA\n4015,2.5\n\n", true, false, true);
        doc.SendStringToExecute("ARMTESTE4\n", true, false, true);
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTE4")]
    public void Fase4() => Comandos.Executar("ARMTESTE4", (doc, ed, db, cfg) =>
    {
        if (_estriboDoUsuario != null) Plugin.Config.UltimoEstribo = _estriboDoUsuario;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            Checar(Barra(tr, db, "H").Quantidade == 12, $"apagar a chamada tira 3 da quantidade ({Barra(tr, db, "H").Quantidade})");
            Checar(Id(db, H["linhaChamada"]).IsErased, "apagar a chamada apaga as linhas dela");
            Checar(Faixas(tr, db, "H").Count == 3, "a barra deixou de listar a faixa apagada");
            {
                // Enter na edição: a quebra fica guardada e sobrevive à regeneração
                var dH = Barra(tr, db, "H");
                var plH = (Polyline)tr.GetObject(Id(db, H["H"]), OpenMode.ForWrite);
                using (Sincronizador.Suspender(doc)) ServicoBarra.Atualizar(tr, plH, cfg);
                string cH = Ent<MText>(tr, db, Barra(tr, db, "H").HandleDescricao)?.Contents ?? "";
                Checar(dH.QuebrasDescricao.SequenceEqual(new[] { 2 }) && cH.Split(new[] { "\\P" }, StringSplitOptions.None).Length == 2,
                    $"descrição editada com Enter fica em 2 linhas após regenerar (\"{cH}\")");
                if (H.ContainsKey("faixaQuebra"))
                {
                    var dq = (Dimension)tr.GetObject(Id(db, H["faixaQuebra"]), OpenMode.ForRead);
                    string tq = ServicoFaixa.TextoDaFaixa(tr, dq) ?? "";
                    Checar(ServicoFaixa.Ler(dq).Quebras.SequenceEqual(new[] { 1 }) && tq.Contains("\\P") && !dq.DimensionText.Contains("\\P"),
                        $"descrição da faixa editada com Enter fica em 2 linhas (\"{tq}\"; cota \"{dq.DimensionText}\")");
                }
            }
            if (H.ContainsKey("indicacao"))
            {
                var indE = (Entity)tr.GetObject(Id(db, H["indicacao"]), OpenMode.ForWrite);
                var barH = (Polyline)tr.GetObject(Id(db, H["H"]), OpenMode.ForWrite);
                using (Sincronizador.Suspender(doc)) ServicoBarra.Atualizar(tr, barH, cfg);
                var fi = ServicoFaixa.Ler(indE);
                Checar(fi.Partes.Count == 0 && fi.LinhasApagadas.SequenceEqual(new[] { 0 }),
                    $"linha de chamada apagada não volta na regeneração ({fi.Partes.Count} linha(s))");
                // "Mostrar linha de chamada" = Sim (mesma ação da paleta) recria a linha
                var pf = new Paleta.PropriedadesFaixa(indE.ObjectId, fi, 1);
                Checar(!pf.MostrarLinhas, "paleta: linha apagada aparece como \"Mostrar linha de chamada\" = Não");
                pf.MostrarLinhas = true;
                foreach (var a in pf.Pendentes) a(fi);
                XDataCad.Gravar(indE, fi);
                using (Sincronizador.Suspender(doc)) ServicoBarra.Atualizar(tr, barH, cfg);
                fi = ServicoFaixa.Ler(indE);
                Checar(fi.Partes.Count == 1 && fi.LinhasApagadas.Count == 0, "Sim na linha de chamada recria a linha apagada");

                // campos opcionais do texto da faixa
                var fo = Faixas(tr, db, "H").First(x => x.f.TemCota);
                var fod = fo.f;
                fod.MostrarQuantidade = false; fod.MostrarEspacamento = false;
                fo.ent.UpgradeOpen();
                XDataCad.Gravar(fo.ent, fod);
                using (Sincronizador.Suspender(doc)) ServicoBarra.Atualizar(tr, barH, cfg);
                string txt = ServicoFaixa.TextoDaFaixa(tr, (Dimension)tr.GetObject(fo.ent.ObjectId, OpenMode.ForRead));
                Checar(txt.StartsWith("N") && !txt.Contains("c/"), $"faixa sem quantidade e sem espaçamento: \"{txt}\"");
                fod.MostrarQuantidade = true; fod.MostrarEspacamento = true;
                // repetições da faixa: a barra soma 2× a quantidade dela; o texto fica "2x6 N…" (sem parênteses)
                int antesRep = XDataCad.LerBarra(barH).Quantidade;
                fod.Repeticoes = 2;
                XDataCad.Gravar(fo.ent, fod);
                using (Sincronizador.Suspender(doc)) ServicoBarra.Atualizar(tr, barH, cfg);
                string txtRep = ServicoFaixa.TextoDaFaixa(tr, (Dimension)tr.GetObject(fo.ent.ObjectId, OpenMode.ForRead));
                int depoisRep = XDataCad.LerBarra(barH).Quantidade;
                Checar(depoisRep == antesRep + fod.Quantidade && txtRep.Replace("\\P", " ").StartsWith("2x" + fod.Quantidade + " "),
                    $"faixa com 2 repetições: barra {antesRep} → {depoisRep}, texto \"{txtRep}\"");
                fod.Repeticoes = 1;
                XDataCad.Gravar(fo.ent, fod);
                using (Sincronizador.Suspender(doc)) ServicoBarra.Atualizar(tr, barH, cfg);
            }
            if (H.ContainsKey("rebatida")) Checar(Id(db, H["rebatida"]).IsErased, "apagar a barra apagou a rebatida");
            if (H.ContainsKey("U"))
            {
                var du = Barra(tr, db, "U");
                Checar(du.Segmentos[1].Cotar && !string.IsNullOrEmpty(du.Segmentos[1].HandleCota), "ARMRECOTA restaurou a cota do fundo");
            }
            tr.Commit();
        }

        // ----- fase 3: detalhamento = bloco -----
        TestarDetalhamento(doc, db, cfg);
        Gravar();

        // REGEN recalcula as descrições: deixa a de A desatualizada sem o sincronizador ver
        using (Sincronizador.Suspender(doc))
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var desc = Ent<MText>(tr, db, Barra(tr, db, "A").HandleDescricao);
            if (desc != null) { desc.UpgradeOpen(); desc.Contents = "DESATUALIZADA"; }
            tr.Commit();
        }
        doc.SendStringToExecute("_.REGEN\n", true, false, true);
        doc.SendStringToExecute("ARMTESTEREGEN\n", true, false, true);
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTEREGEN")]
    public void FaseRegen() => Comandos.Executar("ARMTESTEREGEN", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var desc = Ent<MText>(tr, db, Barra(tr, db, "A").HandleDescricao);
            Rel.AppendLine("        descrição de A após REGEN: " + desc?.Contents);
            Checar(desc != null && desc.Contents.Contains("C=") && desc.Contents != "DESATUALIZADA",
                "REGEN recalculou a descrição desatualizada");
            tr.Commit();
        }
        Gravar();
        // RA parcial digitada: seleciona o bloco V1 e insere a tabela
        doc.SendStringToExecute($"ARMRAPARCIAL\n(handent \"{H["refV1"]}\")\n\n5500,-100\n", true, false, true);
        doc.SendStringToExecute("ARMTESTE5\n", true, false, true);
    }, suspender: false);

    /// <summary>Barras + faixa → ARMDETCRIAR (API) → 2ª inserção. Confere a tradução dos vínculos.</summary>
    private static void TestarDetalhamento(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            ObjectId[] selecao;
            using (var tr = db.TransactionManager.StartTransaction())
            using (Sincronizador.Suspender(doc))
            {
                var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                Polyline Nova(string nome, double bitola, params (double x, double y)[] v)
                {
                    var p = new Polyline();
                    p.SetDatabaseDefaults(db);
                    for (int i = 0; i < v.Length; i++) p.AddVertexAt(i, new Point2d(v[i].x, v[i].y), 0, 0, 0);
                    esp.AppendEntity(p);
                    tr.AddNewlyCreatedDBObject(p, true);
                    ServicoBarra.Criar(tr, p, new DadosArmadura { Bitola = bitola, Quantidade = 1 }, cfg);
                    H[nome] = XDataCad.Hex(p.ObjectId);
                    return p;
                }
                var k1 = Nova("K1", 10, (5000, 0), (5300, 0));
                Nova("K2", 8, (5000, 100), (5200, 100), (5200, 140));
                var f = new DadosFaixa { Tipo = TipoFaixa.Chamada, Quantidade = 4 };
                f.Referencias.Add((5100, 0));
                var fidK1 = ServicoFaixa.Criar(tr, k1, f, new Point3d(5150, 40, 0), cfg);
                // a linha de chamada vem da esquerda (5100) para o texto (à direita): termina à ESQUERDA do texto, pouco afastada
                {
                    var mtK = (MText)tr.GetObject(fidK1, OpenMode.ForRead);
                    var ext = mtK.GeometricExtents;
                    var lnK = ServicoFaixa.Ler(mtK).Partes.Select(hp => Ent<Entity>(tr, db, hp)).OfType<Line>().FirstOrDefault();
                    double folga = lnK == null ? -1 : ext.MinPoint.X - lnK.EndPoint.X;
                    Rel.AppendLine(FormattableString.Invariant($"        chamada: ponta da linha a {folga:0.###} do texto (altura {mtK.TextHeight:0.###})"));
                    Checar(lnK != null && folga > 0 && folga < mtK.TextHeight, "chamada: a linha termina um pouco afastada, do lado de onde vem (à esquerda do texto)");
                }

                // tudo o que pertence a K1 e K2 (barras, textos, faixa e linhas)
                var ids = new List<ObjectId>();
                foreach (var nome in new[] { "K1", "K2" })
                {
                    var pl = (Polyline)tr.GetObject(Id(db, H[nome]), OpenMode.ForRead);
                    var d = XDataCad.LerBarra(pl);
                    ids.Add(pl.ObjectId);
                    ids.Add(Id(db, d.HandleDescricao));
                    ids.AddRange(d.Segmentos.Where(s => s.HandleCota != "").Select(s => Id(db, s.HandleCota)));
                    foreach (var hf in d.Faixas)
                    {
                        ids.Add(Id(db, hf));
                        ids.AddRange(ServicoFaixa.Ler(Ent<Entity>(tr, db, hf)).Partes.Select(p => Id(db, p)));
                    }
                }
                selecao = ids.Where(i => !i.IsNull).ToArray();
                tr.Commit();
            }

            using (var tr = db.TransactionManager.StartTransaction())
            using (Sincronizador.Suspender(doc))
            {
                var refId = Relacao.ServicoDetalhamento.Criar(db, tr, selecao, "V1", new DadosDetalhamento { Grupo = "Vigas" });
                H["refV1"] = XDataCad.Hex(refId);
                var br = (BlockReference)tr.GetObject(refId, OpenMode.ForRead);
                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                H["btrV1"] = XDataCad.Hex(btr.ObjectId);

                Checar(Id(db, H["K1"]).IsErased && Id(db, H["K2"]).IsErased, "ARMDETCRIAR: as barras originais saíram do modelo");
                var barras = btr.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<Polyline>()
                    .Where(p => XDataCad.LerBarra(p) != null).ToList();
                Checar(barras.Count == 2, $"o bloco V1 contém as 2 barras ({barras.Count})");
                // os vínculos (1005) foram traduzidos: descrição, cotas e faixa continuam ligados às cópias
                bool vinculos = barras.All(p =>
                {
                    var d = XDataCad.LerBarra(p);
                    var desc = ServicoBarra.Parte<MText>(tr, db, d.HandleDescricao, TipoParte.Descricao, XDataCad.Hex(p.ObjectId));
                    return desc != null && desc.OwnerId == btr.ObjectId;
                });
                Checar(vinculos, "descrições dentro do bloco continuam ligadas às barras (handles 1005 traduzidos)");
                var k1b = barras.FirstOrDefault(p => XDataCad.LerBarra(p).Bitola == 10);
                var dk1 = k1b == null ? null : XDataCad.LerBarra(k1b);
                var faixaB = dk1 != null && dk1.Faixas.Count == 1 ? Ent<Entity>(tr, db, dk1.Faixas[0]) : null;
                Checar(faixaB != null && faixaB.OwnerId == btr.ObjectId && ServicoFaixa.BarraDaFaixa(tr, faixaB)?.ObjectId == k1b.ObjectId,
                    "a faixa foi para dentro do bloco ligada à barra");
                Checar(dk1?.Quantidade == 4, $"quantidade de K1 no bloco = faixa (4) ({dk1?.Quantidade})");
                H["K1b"] = XDataCad.Hex(k1b.ObjectId);
                H["K2b"] = XDataCad.Hex(barras.First(p => p != k1b).ObjectId);
                Checar(Relacao.ServicoDetalhamento.Ler(btr)?.Grupo == "Vigas", "dados do detalhamento gravados no bloco");

                // 2ª inserção do mesmo detalhamento
                var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var br2 = new BlockReference(new Point3d(5000, -300, 0), btr.ObjectId);
                esp.AppendEntity(br2);
                tr.AddNewlyCreatedDBObject(br2, true);
                tr.Commit();
            }
            // a lista de referências do bloco só é atualizada depois do commit
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Id(db, H["btrV1"]), OpenMode.ForRead);
                int n = Relacao.ServicoDetalhamento.Insercoes(tr, btr);
                Checar(n == 2, $"V1 inserido 2 vezes ({n})");
                tr.Commit();
            }
        }
        catch (Exception ex)
        {
            Checar(false, "detalhamento: exceção " + ex);
        }
    }

    /// <summary>Linhas de dados da relação (entre o cabeçalho e o resumo/legenda).</summary>
    private static List<string[]> LinhasRelacao(Table t)
    {
        var r = new List<string[]>();
        for (int i = 2; i < t.Rows.Count; i++)
        {
            string c0 = t.Cells[i, 0].TextString;
            if (c0.StartsWith("RESUMO") || c0.StartsWith("*")) break;
            r.Add(Enumerable.Range(0, t.Columns.Count).Select(c => t.Cells[i, c].TextString).ToArray());
        }
        return r;
    }

    private static Table TabelaParcial(Transaction tr, Database db, Core.Configuracao.ConfiguracaoArmadura cfg, string bloco) =>
        Desenho.Entidades<Table>(db, tr).Select(i => (Table)tr.GetObject(i, OpenMode.ForRead))
            .FirstOrDefault(t => Relacao.ServicoRA.Opcoes(t, cfg)?.Blocos.Contains(bloco, StringComparer.OrdinalIgnoreCase) == true);

    private static void TestarRelacaoParcialEBloqueio(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            using (Sincronizador.Suspender(doc))
            using (var tr = db.TransactionManager.StartTransaction())
            {
                // RA parcial do bloco V1 (inserido 2×): K1 4×2 = 8, K2 1×2 = 2
                var tp = TabelaParcial(tr, db, cfg, "V1");
                Checar(tp != null, "ARMRAPARCIAL criou a tabela parcial de V1");
                if (tp != null)
                {
                    var linhas = LinhasRelacao(tp);
                    Rel.AppendLine("        RA parcial V1: " + string.Join(" | ", linhas.Select(l => string.Join(" ", l))));
                    Checar(linhas.Count == 2 && linhas.Select(l => l[3]).OrderBy(x => x).SequenceEqual(new[] { "2", "8" }),
                        "RA parcial: só as barras de V1, × 2 inserções (8 e 2)");
                    // repetições digitadas na paleta (5 peças com 2 inserções): K1 4×5 = 20, K2 1×5 = 5; 0 volta às inserções
                    var defV1 = (BlockTableRecord)tr.GetObject(((BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead))["V1"], OpenMode.ForWrite);
                    var dV1 = Relacao.ServicoDetalhamento.Ler(defV1);
                    dV1.Repeticoes = 5;
                    Relacao.ServicoDetalhamento.Gravar(db, tr, defV1, dV1);
                    Relacao.ServicoRA.Atualizar(db, tr, cfg);
                    var l5 = LinhasRelacao(tp);
                    Rel.AppendLine("        RA parcial V1 com 5 repetições: " + string.Join(" | ", l5.Select(l => string.Join(" ", l))));
                    dV1.Repeticoes = 0;
                    Relacao.ServicoDetalhamento.Gravar(db, tr, defV1, dV1);
                    Relacao.ServicoRA.Atualizar(db, tr, cfg);
                    var l2 = LinhasRelacao(tp);
                    Checar(l5.Select(l => l[3]).OrderBy(x => x).SequenceEqual(new[] { "20", "5" }) &&
                           l2.Select(l => l[3]).OrderBy(x => x).SequenceEqual(new[] { "2", "8" }),
                        "repetições do detalhamento digitadas (5) valem no lugar das inserções; 0 volta às inserções");
                }

                // numeração Individual: recomeça no detalhamento; coluna ELEMENTO
                cfg.TipoNumeracao = Core.Numeracao.TipoNumeracao.Individual;
                Relacao.ServicoRA.Atualizar(db, tr, cfg);
                var nK1 = XDataCad.LerBarra(tr.GetObject(Id(db, H["K1b"]), OpenMode.ForRead)).Numero;
                var nK2 = XDataCad.LerBarra(tr.GetObject(Id(db, H["K2b"]), OpenMode.ForRead)).Numero;
                Checar(nK2 == 1 && nK1 == 2, $"numeração individual: em V1, ø8 = N1 e ø10 = N2 ({nK2}, {nK1})");
                if (tp != null)
                {
                    var l = LinhasRelacao(tp);
                    Checar(tp.Columns.Count == 7 && tp.Cells[1, 0].TextString == "ELEMENTO" && l.All(x => x[0] == "V1"),
                        "tabela com coluna ELEMENTO (= V1)");
                }
                cfg.TipoNumeracao = Core.Numeracao.TipoNumeracao.Global;
                Relacao.ServicoRA.Atualizar(db, tr, cfg);

                // bloqueio: números fixos; uma barra alterada ganha número novo acima do maior, com *
                var antes = Desenho.Entidades<Polyline>(db, tr, incluirBlocos: true)
                    .Select(i => (Polyline)tr.GetObject(i, OpenMode.ForRead))
                    .Select(p => (p.ObjectId, d: XDataCad.LerBarra(p))).Where(x => x.d != null)
                    .ToDictionary(x => x.ObjectId, x => x.d.Numero);
                int maior = antes.Values.Max();
                Checar(Relacao.ServicoRA.AlternarBloqueio(db, tr, cfg), "ARMRABLOQUEAR liga o bloqueio");
                var plD = (Polyline)tr.GetObject(Id(db, H["D"]), OpenMode.ForWrite);
                var dD = XDataCad.LerBarra(plD);
                dD.Bitola = 12.5;
                XDataCad.Gravar(plD, dD);
                Relacao.ServicoRA.Atualizar(db, tr, cfg);
                var depois = antes.Keys.ToDictionary(k => k, k => XDataCad.LerBarra(tr.GetObject(k, OpenMode.ForRead)).Numero);
                var dD2 = XDataCad.LerBarra(plD);
                Checar(dD2.Numero == maior + 1 && dD2.Nova, $"barra alterada com a RA bloqueada: N{dD2.Numero} (maior era {maior}), destacada");
                Checar(depois.Where(kv => kv.Key != plD.ObjectId).All(kv => kv.Value == antes[kv.Key]), "as demais barras mantiveram o número");
                var tg = Desenho.Entidades<Table>(db, tr).Select(i => (Table)tr.GetObject(i, OpenMode.ForRead))
                    .First(t => Relacao.ServicoRA.Opcoes(t, cfg)?.Parcial == false);
                Checar(LinhasRelacao(tg).Any(x => x[1] == (maior + 1) + "*"), $"tabela marca N{maior + 1}* (nova)");
                Checar(!Relacao.ServicoRA.AlternarBloqueio(db, tr, cfg), "ARMRABLOQUEAR desliga o bloqueio");
                Checar(!XDataCad.LerBarra(plD).Nova && !LinhasRelacao(tg).Any(x => x[1].EndsWith("*")), "desbloqueio limpa os destaques");

                // camadas "3+1": 2 nervuras × 4 barras = 8
                var plF = (Polyline)tr.GetObject(Id(db, H["F"]), OpenMode.ForWrite);
                var dF = XDataCad.LerBarra(plF);
                dF.Camadas = "3+1";
                XDataCad.Gravar(plF, dF);
                ServicoBarra.Atualizar(tr, plF, cfg);
                var descF = Ent<MText>(tr, db, XDataCad.LerBarra(plF).HandleDescricao);
                Checar(XDataCad.LerBarra(plF).QuantidadeTotal() == 8 && descF.Contents.StartsWith("2x(3+1)"),
                    $"camadas 3+1 com 2 nervuras = 8 barras ({descF.Contents})");
                tr.Commit();
            }

            // paleta: detalhamento renomeado e com dados; a RA parcial acompanha o nome novo
            var dets = Paleta.PaletaArmadura.LerDetalhamentos(db, new[] { Id(db, H["refV1"]) });
            Checar(dets.Count == 1 && dets[0].Repeticoes == 2 && dets[0].Grupo == "Vigas", "paleta mostra o detalhamento (2 repetições)");
            dets[0].Nome = "V1A";
            dets[0].Volume = 0.5;
            var erros = Paleta.PaletaArmadura.AplicarDetalhamentos(doc, dets);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Id(db, H["btrV1"]), OpenMode.ForRead);
                Checar(erros.Count == 0 && btr.Name == "V1A" && Relacao.ServicoDetalhamento.Ler(btr).Volume == 0.5,
                    "paleta renomeou o detalhamento e gravou o volume");
                var tp = TabelaParcial(tr, db, cfg, "V1A");
                Checar(tp != null && LinhasRelacao(tp).Count == 2, "RA parcial acompanhou o nome novo do bloco");
                tr.Commit();
            }
            using (var f = new Paleta.FormDetalhamentos(new List<Paleta.LinhaDetalhamento>())) { }
            Checar(true, "grade de detalhamentos monta sem erro");
        }
        catch (Exception ex)
        {
            Checar(false, "RA parcial/bloqueio: exceção " + ex);
        }
    }

    /// <summary>Template só do autoteste: uma barra em L com gancho e um contorno.</summary>
    private sealed class TemplateTeste : Core.Motor.ITemplateArmadura
    {
        public string Id => "teste-l";
        public string Nome => "Teste (L)";
        public Core.Motor.CategoriaElemento Categoria => Core.Motor.CategoriaElemento.Laje;
        public string Descricao => "Só para o autoteste.";
        public IReadOnlyList<Core.Motor.ParametroTemplate> Parametros { get; } = new[]
        {
            new Core.Motor.ParametroTemplate { Nome = "L", Rotulo = "Comprimento", Unidade = "cm", Padrao = "200", Minimo = 10 },
        };
        public Core.Motor.ResultadoTemplate Gerar(Core.Motor.ValoresTemplate v, Core.Configuracao.ConfiguracaoArmadura cfg)
        {
            var r = new Core.Motor.ResultadoTemplate();
            double l = v.Numero("L");
            r.Contornos.Add(new Core.Motor.ContornoTemplate { Vertices = { (0, 0), (l, 0), (l, 20), (0, 20) }, Fechado = true });
            r.Barras.Add(new Core.Motor.BarraTemplate
            {
                Vertices = { (3, 17), (l - 3, 17), (l - 3, 3) }, Formatos = { FormatoSegmento.Linha, FormatoSegmento.Gancho90 },
                Bitola = 10, Aco = "CA-50", Quantidade = 3,
            });
            return r;
        }
    }

    /// <summary>Pedidos de 2026-10-27: estribo de poligonal, offset, escala da faixa, paleta recolhida, tabela, templates, menu.</summary>
    private static void TestarNovidades(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        // toda classe com comandos tem de estar em [assembly: CommandClass] (com a lista, o CAD só registra
        // os comandos das classes listadas — o ARMTEMPLATE ficou de fora na 0.1.9)
        var asm = typeof(AutoTeste).Assembly;
        var listadas = new HashSet<Type>(asm.GetCustomAttributes(typeof(Rt.CommandClassAttribute), false)
            .Cast<Rt.CommandClassAttribute>().Select(a => a.Type));
        var faltando = asm.GetTypes().Where(t => t.GetMethods().Any(m => m.GetCustomAttributes(typeof(Rt.CommandMethodAttribute), false).Length > 0))
            .Where(t => !listadas.Contains(t)).Select(t => t.Name).ToList();
        Checar(faltando.Count == 0, "todas as classes de comandos registradas" + (faltando.Count > 0 ? ": faltam " + string.Join(", ", faltando) : ""));
        Checar(Core.Motor.CatalogoTemplates.Obter("base-reservatorio") != null, "template da base de reservatório registrado no ARMTEMPLATE");
        try
        {
            using (Sincronizador.Suspender(doc))
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                Polyline Poli(bool fechada, params (double x, double y)[] v)
                {
                    var p = new Polyline();
                    p.SetDatabaseDefaults(db);
                    for (int i = 0; i < v.Length; i++) p.AddVertexAt(i, new Point2d(v[i].x, v[i].y), 0, 0, 0);
                    p.Closed = fechada;
                    esp.AppendEntity(p);
                    tr.AddNewlyCreatedDBObject(p, true);
                    return p;
                }

                // tabela parcial: nome do detalhamento no título e coluna ELEMENTO com numeração global
                var tp = TabelaParcial(tr, db, cfg, "V1A");
                if (tp != null)
                {
                    var op = Relacao.ServicoRA.Opcoes(tp, cfg);
                    op.NomeNoTitulo = true;
                    op.ColunaElemento = Core.RelacaoAco.ColunaElemento.Sempre;
                    Relacao.ServicoRA.GravarOpcoes(tp, op);
                    Relacao.ServicoRA.Atualizar(db, tr, cfg);
                    Rel.AppendLine("        título da RA parcial: " + tp.Cells[0, 0].TextString);
                    Checar(tp.Cells[0, 0].TextString.Contains("V1A") && tp.Cells[1, 0].TextString == "ELEMENTO",
                        "RA parcial com o nome do detalhamento no título e coluna ELEMENTO (numeração global)");
                    op.NomeNoTitulo = false;
                    op.ColunaElemento = Core.RelacaoAco.ColunaElemento.Automatica;
                    Relacao.ServicoRA.GravarOpcoes(tp, op);
                    Relacao.ServicoRA.Atualizar(db, tr, cfg);
                    Checar(tp.Cells[1, 0].TextString != "ELEMENTO", "coluna ELEMENTO automática some na numeração global");
                }

                // poligonal fechada → estribo com ganchos no canto superior esquerdo
                const double Y0 = -5000; // longe das barras dos outros testes (procuradas por posição)
                var ret = Poli(true, (12000, Y0), (12060, Y0), (12060, Y0 + 80), (12000, Y0 + 80));
                // o gancho padrão da conversão é o último escolhido no ARMESTRIBO (config do usuário): fixa 90° aqui
                var ganchoUsuario = cfg.UltimoEstribo.Gancho;
                cfg.UltimoEstribo.Gancho = FormatoSegmento.Gancho90;
                try { Checar(Comandos.CriarBarra(tr, ret, cfg, estribo: true), "polilinha fechada convertida em estribo"); }
                finally { cfg.UltimoEstribo.Gancho = ganchoUsuario; }
                var de = XDataCad.LerBarra(ret);
                Rel.AppendLine("        estribo da poligonal: " + string.Join(" ", Enumerable.Range(0, ret.NumberOfVertices).Select(i => ret.GetPoint2dAt(i)).Select(p => FormattableString.Invariant($"({p.X - 12000:0.##}; {p.Y - Y0:0.##})"))));
                Checar(!ret.Closed && ret.NumberOfVertices == 9 && ret.GetPoint2dAt(2).GetDistanceTo(new Point2d(12000, Y0 + 80)) < 1e-6
                       && de.Estribo && ServicoEstribo.ComGanchos(ret, de) && de.Segmentos[0].Formato == FormatoSegmento.Gancho90,
                    "estribo: 9 vértices, ganchos de 90° no canto superior esquerdo");
                bool dentro(Point2d p) => p.X > 12000 && p.X < 12060 && p.Y > Y0 && p.Y < Y0 + 80;
                Checar(dentro(ret.GetPoint2dAt(0)) && dentro(ret.GetPoint2dAt(8)), "ganchos para dentro da poligonal");
                Checar(ServicoEstribo.Converter(tr, ret, de, cfg, gancho: FormatoSegmento.Gancho45) == null
                       && XDataCad.LerBarra(ret).Segmentos[0].Formato == FormatoSegmento.Gancho45, "troca do gancho para 45°");
                de = XDataCad.LerBarra(ret);
                ServicoEstribo.Converter(tr, ret, de, cfg, posicao: Core.Estribos.PosicaoGanchos.SuperiorDireito);
                Checar(ret.GetPoint2dAt(2).GetDistanceTo(new Point2d(12060, Y0 + 80)) < 1e-6 && ServicoEstribo.Posicao(ret) == Core.Estribos.PosicaoGanchos.SuperiorDireito,
                    "ganchos movidos para o canto superior direito");
                ServicoEstribo.Desfazer(tr, ret, XDataCad.LerBarra(ret));
                Checar(ret.Closed && ret.NumberOfVertices == 4, "Estribo = Não volta à poligonal fechada");

                // offset: para dentro (sem ponto) e para fora (ponto clicado)
                var forma = Poli(true, (12100, Y0), (12200, Y0), (12200, Y0 + 50), (12100, Y0 + 50));
                using (var dentroP = Comandos.Offset(forma, 5, null))
                using (var fora = Comandos.Offset(forma, 5, new Point3d(12300, Y0 + 25, 0)))
                    Checar(dentroP != null && fora != null && Math.Abs(Math.Abs(dentroP.Area) - 3600) < 1e-3 && Math.Abs(Math.Abs(fora.Area) - 6600) < 1e-3,
                        $"ARMOFFSET: 90×40 para dentro e 110×60 para fora ({dentroP?.Area:0.#}, {fora?.Area:0.#})");

                // faixa com escala própria (barra 1:50, faixa 1:25)
                var bf = Poli(false, (12400, Y0), (12700, Y0));
                ServicoBarra.Criar(tr, bf, new DadosArmadura { Bitola = 10, Quantidade = 1, Escala = 50 }, cfg);
                var fx = new DadosFaixa { Tipo = TipoFaixa.Ortogonal, Espacamento = 15, Escala = 25, P1X = 12400, P1Y = Y0 - 100, P2X = 12700, P2Y = Y0 - 100 };
                var fid = ServicoFaixa.Criar(tr, bf, fx, new Point3d(12550, Y0 - 120, 0), cfg);
                double cpu = Desenho.CmPorUnidade(db, cfg);
                var dim = (Dimension)tr.GetObject(fid, OpenMode.ForRead);
                var descF = Ent<MText>(tr, db, XDataCad.LerBarra(bf).HandleDescricao);
                Checar(Math.Abs(dim.Dimtxt - cfg.AlturaTexto(cpu, 25)) < 1e-9 && Math.Abs(descF.TextHeight - cfg.AlturaTexto(cpu, 50)) < 1e-9,
                    $"faixa 1:25 (texto {dim.Dimtxt:0.##}) numa barra 1:50 (texto {descF.TextHeight:0.##})");
                H["faixaEscala"] = XDataCad.Hex(fid);
                H["barraEscala"] = XDataCad.Hex(bf.ObjectId);

                TestarDescricaoDaFaixaEmCota(tr, db, cfg, Y0, (fch, vv) => Poli(fch, vv));

                // chamada sem linha de chamada (opção do ARMCHAMADA e da paleta)
                var ch = new DadosFaixa { Tipo = TipoFaixa.Chamada, Quantidade = 2, OcultarLinhas = true, Referencias = { (12500, Y0), (12600, Y0) } };
                var chId = ServicoFaixa.Criar(tr, bf, ch, new Point3d(12650, Y0 + 40, 0), cfg);
                var chEnt = (Entity)tr.GetObject(chId, OpenMode.ForWrite);
                Checar(ServicoFaixa.Ler(chEnt).Partes.Count == 0, "chamada sem linha de chamada: só o texto");
                var chDados = ServicoFaixa.Ler(chEnt);
                chDados.OcultarLinhas = false;
                XDataCad.Gravar(chEnt, chDados);
                ServicoBarra.Atualizar(tr, bf, cfg);
                Checar(ServicoFaixa.Ler(chEnt).Partes.Count == 2, "chamada: linhas de chamada voltam ao religar a opção");

                // template: o CAD desenha o que o template gera
                var tpl = new TemplateTeste();
                Core.Motor.CatalogoTemplates.Registrar(tpl);
                var res = tpl.Gerar(new Core.Motor.ValoresTemplate(tpl.Parametros), cfg);
                var ids = ComandosTemplate.Desenhar(tr, db, cfg, res, new Point3d(13000, Y0, 0));
                var dt = ids.Count == 1 ? XDataCad.LerBarra(tr.GetObject(ids[0], OpenMode.ForRead)) : null;
                Checar(dt != null && dt.Quantidade == 3 && dt.Segmentos[1].Formato == FormatoSegmento.Gancho90,
                    "template desenhado: 1 armadura (3 barras) com gancho");
                Core.Motor.CatalogoTemplates.Remover(tpl.Id);
                tr.Commit();
            }

            // paleta: faixa selecionada mostra as propriedades da faixa
            var faixas = Paleta.PaletaArmadura.LerFaixas(db, new[] { Id(db, H["faixaEscala"]) }, out bool soFaixas);
            Checar(soFaixas && faixas.Count == 1 && Math.Abs(faixas[0].Escala - 25) < 1e-9 && !faixas[0].EscalaDaBarra,
                "paleta: faixa com escala própria 1:25");

            // paleta "invisível" (ocultar automaticamente recolhida) também acompanha a seleção
            // (AutoRollUp/RolledUp não são implementados na API do GstarCAD: oculta a paleta)
            bool estava = Paleta.PaletaArmadura.Visivel;
            Paleta.PaletaArmadura.OcultarParaTeste();
            doc.Editor.SetImpliedSelection(new[] { Id(db, H["barraEscala"]) });
            Paleta.PaletaArmadura.Recarregar();
            var mostradas = Paleta.PaletaArmadura.Mostradas;
            Checar(!Paleta.PaletaArmadura.Visivel && mostradas.Count == 1 && mostradas[0].Id == Id(db, H["barraEscala"]),
                $"paleta oculta/recolhida também acompanha a seleção ({mostradas.Count})");
            doc.Editor.SetImpliedSelection(new ObjectId[0]);
            if (estava) Paleta.PaletaArmadura.Mostrar();

            // janelas novas montam sem erro (e o menu edita uma cópia)
            using (var f = new Paleta.FormConfiguracao(cfg, false, Plugin.CaminhoConfig))
            {
                new Paleta.ConfiguracaoEditavel(f.Editada).EscalaFaixa = 25;
                Checar(f.Editada.EscalaFaixa == 25 && !ReferenceEquals(f.Editada, cfg), "menu de configurações edita uma cópia");
            }
            using (new FormTemplate()) { }
            Checar(true, "janela de templates monta sem erro");
        }
        catch (Exception ex)
        {
            Checar(false, "novidades 2026-10-27: exceção " + ex);
        }
    }

    [Rt.CommandMethod("ARMTESTE5")]
    public void Fase5() => Comandos.Executar("ARMTESTE5", (doc, ed, db, cfg) =>
    {
        TestarRelacaoParcialEBloqueio(doc, db, cfg);
        TestarNovidades(doc, db, cfg);
        TestarReconhecimento(doc, db, cfg);

        // ----- fase 4: cordoalha, traspasse, treliça, tela -----
        TestarCordoalha(doc, db, cfg);
        using (var tr = db.TransactionManager.StartTransaction())
        using (Sincronizador.Suspender(doc))
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            void Nova(string nome, double bitola, double x0, double y, double x1)
            {
                var p = new Polyline();
                p.SetDatabaseDefaults(db);
                p.AddVertexAt(0, new Point2d(x0, y), 0, 0, 0);
                p.AddVertexAt(1, new Point2d(x1, y), 0, 0, 0);
                esp.AppendEntity(p);
                tr.AddNewlyCreatedDBObject(p, true);
                ServicoBarra.Criar(tr, p, new DadosArmadura { Bitola = bitola, Quantidade = 2 }, cfg);
                H[nome] = XDataCad.Hex(p.ObjectId);
            }
            Nova("Z1", 10, 6000, 0, 7500);      // 1500: dividir no ponto 700
            Nova("Z2", 12.5, 6000, 200, 8500);  // 2500: divisão automática (3 peças)
            Nova("Z3", 10, 6000, 1500, 7000);   // 1000: esticada para 1500 com verificação de limite
            tr.Commit();
        }
        // o teste mexe nestes valores do usuário: guarda para restaurar no ARMTESTE6
        _restaurar = (cfg.Traspasse.VerificarComprimentoLimite, Plugin.Config.TrelicaCorrente, Plugin.Config.TelaCorrente);
        cfg.Traspasse.VerificarComprimentoLimite = true;
        string Pre(string h) => $"(sssetfirst nil (ssadd (handent \"{h}\")))\n";
        doc.SendStringToExecute(Pre(H["Z1"]) + "ARMDIVIDIR\n6700,0\n", true, false, true);
        doc.SendStringToExecute(Pre(H["Z2"]) + "ARMDIVIDIR\n\n", true, false, true);
        doc.SendStringToExecute("ARMTRELICA\nModelo\nTR 12645\n6000,500\n6300,500\n", true, false, true);
        doc.SendStringToExecute("ARMTELA\nModelo\nQ-196\n6000,700\n6245,1300\n", true, false, true);
        doc.SendStringToExecute("_.STRETCH _C 6995,1495 7005,1505\n\n0,0\n500,0\n", true, false, true);
        doc.SendStringToExecute("ARMRAATUALIZAR\n", true, false, true);
        // cota movida com o MOVE de verdade (o Sincronizador guarda o deslocamento)
        if (H.TryGetValue("recRetaCota", out var hCota))
        {
            doc.SendStringToExecute($"_.MOVE (handent \"{hCota}\")\n\n0,0\n0,8\n", true, false, true);
        }
        doc.SendStringToExecute("ARMTESTE6\n", true, false, true);
    }, suspender: false);

    private static string _zoomTabela;

    /// <summary>Detalhe de dobra na tabela (paleta), MOVE da tabela e lista de corte e dobra.</summary>
    /// <summary>
    /// ARMRECONHECER (2026-10-29): barras "de outro programa" em layers quaisquer, com o texto ao lado e as
    /// medidas dos trechos; e cotas movidas pelo usuário acompanhando a barra (ARMTEXTOPADRAO desfaz).
    /// </summary>
    private static void TestarReconhecimento(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            var ids = new List<ObjectId>();
            ObjectId idL, idReta, idEst, idSolta;
            using (var tr = db.TransactionManager.StartTransaction())
            using (Sincronizador.Suspender(doc))
            {
                var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                var layer = Desenho.GarantirLayer(db, tr, "PILARES_TERCEIROS", 3);
                ObjectId Add(Entity e) { esp.AppendEntity(e); tr.AddNewlyCreatedDBObject(e, true); ids.Add(e.ObjectId); return e.ObjectId; }
                Polyline Pl(bool fechada, params (double x, double y)[] pts)
                {
                    var p = new Polyline();
                    p.SetDatabaseDefaults(db);
                    for (int i = 0; i < pts.Length; i++) p.AddVertexAt(i, new Point2d(pts[i].x, pts[i].y), 0, 0, 0);
                    p.Closed = fechada;
                    p.LayerId = layer;
                    return p;
                }
                DBText Txt(string s, double x, double y)
                {
                    var t = new DBText { TextString = s, Height = 2, Position = new Point3d(x, y, 0) };
                    t.SetDatabaseDefaults(db);
                    t.LayerId = layer;
                    return t;
                }
                // L como na imagem do usuário: 35 na vertical, 42 na horizontal, texto embaixo
                idL = Add(Pl(false, (20000, -7965), (20000, -8000), (20042, -8000)));
                Add(Txt("35", 19994, -7983));
                Add(Txt("42", 20019, -8004));
                Add(Txt("25 N0 %%c16.0 c/10 C=73", 20005, -8010));
                // barra reta desenhada como LINE (layer 0) com MText
                idReta = Add(new Line(new Point3d(20100, -8000, 0), new Point3d(20400, -8000, 0)));
                var mt = new MText { Contents = "{\\H2;4 N2 %%c10 C=300}", TextHeight = 2, Location = new Point3d(20250, -7997, 0), Attachment = AttachmentPoint.MiddleCenter };
                mt.SetDatabaseDefaults(db);
                Add(mt);
                // retângulo fechado com texto de estribo
                idEst = Add(Pl(true, (20500, -8000), (20520, -8000), (20520, -7960), (20500, -7960)));
                Add(Txt("N3 22 %%c5.0 c/15 C=114", 20495, -8006));
                // polilinha sem texto e texto sem barra
                idSolta = Add(Pl(false, (20700, -8000), (20800, -8000)));
                Add(Txt("10 N9 %%c8.0 C=100", 21000, -9000));
                tr.Commit();
            }

            var res = ComandosReconhecimento.Reconhecer(db, ids, cfg, true, () => true);
            Rel.AppendLine($"        reconhecimento: {res?.Barras.Count} barras, {res?.Estribos} estribo(s), {res?.CotasAproveitadas} cotas, " +
                           $"{res?.CurvasSemTexto.Count} curva(s) sem texto, textos sem barra: {string.Join(" | ", res?.TextosSemBarra ?? new List<string>())}");
            foreach (var a in res?.Avisos ?? new List<string>()) Rel.AppendLine("        aviso: " + a);
            Checar(res != null && res.Barras.Count == 3 && res.Estribos == 1, "reconhecer: 3 barras (L, LINE, estribo)");
            Checar(res != null && res.CurvasSemTexto.Count == 1 && res.CurvasSemTexto[0] == idSolta, "reconhecer: polilinha sem texto fica de fora");
            Checar(res != null && res.TextosSemBarra.Count == 1 && res.TextosSemBarra[0].StartsWith("10 N9"), "reconhecer: texto sem barra informado");
            Checar(res != null && res.CotasAproveitadas == 2, $"reconhecer: medidas 35 e 42 viram cotas ({res?.CotasAproveitadas})");

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(idL, OpenMode.ForRead);
                var d = XDataCad.LerBarra(pl);
                Checar(d != null && d.Bitola == 16 && d.Quantidade == 25 && d.Espacamento == 10 && d.Escala == 10,
                    $"reconhecer: L = 25 ø16 c/10, escala 1:10 pelo texto ({d?.Quantidade} ø{d?.Bitola} c/{d?.Espacamento} 1:{d?.Escala})");
                var desc = Ent<MText>(tr, db, d.HandleDescricao);
                Checar(desc != null && desc.Location.DistanceTo(new Point3d(20005 + 0, -8010, 0)) < 20, $"reconhecer: descrição no lugar do texto ({desc?.Location})");
                var c0 = Ent<DBText>(tr, db, d.Segmentos[0].HandleCota);
                var c1 = Ent<DBText>(tr, db, d.Segmentos[1].HandleCota);
                Checar(c0 != null && c0.TextString == "35" && d.Segmentos[0].CotaMovida && c1 != null && c1.TextString == "42",
                    $"reconhecer: cotas 35/42 no lugar das medidas ({c0?.AlignmentPoint}, {c1?.AlignmentPoint})");
                Checar(pl.Layer == cfg.LayerBarra, $"reconhecer: barra de layer qualquer vai para {cfg.LayerBarra}");
                int restantes = ids.Count(id => !id.IsErased && tr.GetObject(id, OpenMode.ForRead) is DBText or MText);
                Checar(restantes == 1, $"reconhecer: textos originais apagados (sobrou só o sem barra: {restantes})");
                Checar(idReta.IsErased, "reconhecer: LINE trocada por polilinha");
                var reta = res.Barras.Select(id => (Polyline)tr.GetObject(id, OpenMode.ForRead)).Select(p => XDataCad.LerBarra(p)).FirstOrDefault(x => x.Numero == 2);
                Checar(reta != null && reta.Bitola == 10 && reta.Quantidade == 4, "reconhecer: LINE = 4 N2 ø10");
                if (reta != null)
                {
                    var plReta = res.Barras.Select(id => (Polyline)tr.GetObject(id, OpenMode.ForRead)).First(p => XDataCad.LerBarra(p).Numero == 2);
                    H["recReta"] = XDataCad.Hex(plReta.ObjectId);
                    H["recRetaCota"] = reta.Segmentos[0].HandleCota;
                    Antes["recRetaCotaY"] = Ent<DBText>(tr, db, reta.Segmentos[0].HandleCota).AlignmentPoint.Y;
                }
                var est = XDataCad.LerBarra(tr.GetObject(idEst, OpenMode.ForRead));
                Checar(est != null && est.Estribo && est.Bitola == 5 && est.Quantidade == 22 && est.Espacamento == 15, "reconhecer: estribo N3 22 ø5 c/15");
                tr.Commit();
            }

            // cota movida acompanha a barra; ARMTEXTOPADRAO devolve ao padrão
            using (var tr = db.TransactionManager.StartTransaction())
            using (Sincronizador.Suspender(doc))
            {
                var pl = (Polyline)tr.GetObject(idL, OpenMode.ForWrite);
                var d = XDataCad.LerBarra(pl);
                var c1 = Ent<DBText>(tr, db, d.Segmentos[1].HandleCota);
                c1.UpgradeOpen();
                c1.AlignmentPoint = c1.AlignmentPoint + new Vector3d(10, -6, 0); // o usuário arrasta a cota
                c1.AdjustAlignment(db);
                ServicoBarra.RegistrarMovimentoCota(tr, c1, cfg);
                var antes = c1.AlignmentPoint;
                double meioAntes = (pl.GetPoint2dAt(1).X + pl.GetPoint2dAt(2).X) / 2;
                pl.SetPointAt(2, new Point2d(20062, -8000)); // trecho horizontal esticado para 62
                ServicoBarra.Atualizar(tr, pl, cfg);
                double meioDepois = (pl.GetPoint2dAt(1).X + pl.GetPoint2dAt(2).X) / 2;
                var depois = c1.AlignmentPoint;
                Checar(c1.TextString == "62" && Math.Abs(depois.X - antes.X - (meioDepois - meioAntes)) < 1e-6 && Math.Abs(depois.Y - antes.Y) < 1e-6,
                    $"cota movida acompanha o trecho esticado ({antes} → {depois})");
                ServicoBarra.RestaurarPosicoes(tr, pl, cfg);
                d = XDataCad.LerBarra(pl);
                Checar(!d.Segmentos[0].CotaMovida && !d.Segmentos[1].CotaMovida && Math.Abs(c1.AlignmentPoint.X - meioDepois) < 1e-6,
                    $"ARMTEXTOPADRAO: cotas de volta ao meio do trecho ({c1.AlignmentPoint})");
                tr.Commit();
            }
        }
        catch (Exception ex)
        {
            Checar(false, "reconhecimento: exceção " + ex);
        }
    }

    private static void TestarDetalheECorteDobra(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            var tid = Id(db, H["tabelaGlobal"]);
            int colsAntes;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                colsAntes = ((Table)tr.GetObject(tid, OpenMode.ForRead)).Columns.Count;
                tr.Commit();
            }
            var props = Paleta.PaletaArmadura.LerTabelas(db, new[] { tid });
            props[0].DetalheDobra = true;
            Paleta.PaletaArmadura.AplicarTabelas(doc, props);

            Core.RelacaoAco.OpcoesTabelaRA op;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var t = (Table)tr.GetObject(tid, OpenMode.ForRead);
                op = Relacao.ServicoRA.Opcoes(t, cfg);
                int col = t.Columns.Count - 1;
                Checar(t.Columns.Count == colsAntes + 1 && t.Cells[1, col].TextString.Replace("\\P", " ").StartsWith("DETALHE DE DOBRA"),
                    "detalhe de dobra: coluna nova no fim da relação");
                var partes = op.Partes.Select(h => Ent<Entity>(tr, db, h)).Where(e => e != null).ToList();
                var formas = partes.OfType<Polyline>().ToList();
                int linhasRelacao = LinhasRelacao(t).Count;
                Rel.AppendLine($"        detalhe de dobra: {formas.Count} formas, {partes.OfType<DBText>().Count()} medidas, {linhasRelacao} posições");
                Checar(formas.Count >= linhasRelacao - 1 && formas.Count <= linhasRelacao, "uma forma por posição (treliça/tela inclusas quando têm forma)");
                double xCol = t.Position.X + Enumerable.Range(0, col).Sum(c => t.ColumnWidth(c));
                Checar(formas.All(f => f.GeometricExtents.MinPoint.X >= xCol - 1e-6 && f.GeometricExtents.MaxPoint.X <= xCol + t.ColumnWidth(col) + 1e-6),
                    "formas desenhadas dentro da coluna do detalhe");
                // cada forma dentro da célula da SUA linha: a linha da posição N tem o N na coluna "N"
                int colN = t.Columns.Count == 8 ? 2 : 1;
                bool naLinha = true;
                for (int r = 2; r < t.Rows.Count; r++)
                {
                    if (!int.TryParse(t.Cells[r, colN].TextString.TrimEnd('*'), out _)) continue;
                    using var cantos = new Point3dCollection();
                    t.GetCellExtents(r, col, true, cantos);
                    double y0 = cantos.Cast<Point3d>().Min(p => p.Y), y1 = cantos.Cast<Point3d>().Max(p => p.Y);
                    naLinha &= formas.Count(f => f.GeometricExtents.MinPoint.Y >= y0 - 1e-6 && f.GeometricExtents.MaxPoint.Y <= y1 + 1e-6) == 1;
                }
                Checar(naLinha, "cada forma fica dentro da célula da linha da sua posição");
                var ext = t.GeometricExtents;
                _zoomTabela = $"{ext.MinPoint.X - 5:0.##},{ext.MinPoint.Y - 5:0.##} {ext.MaxPoint.X + 5:0.##},{ext.MaxPoint.Y + 5:0.##}".Replace(',', '.').Replace(". ", ", ");
                _zoomTabela = $"{(ext.MinPoint.X - 5).ToString(System.Globalization.CultureInfo.InvariantCulture)},{(ext.MinPoint.Y - 5).ToString(System.Globalization.CultureInfo.InvariantCulture)} " +
                              $"{(ext.MaxPoint.X + 5).ToString(System.Globalization.CultureInfo.InvariantCulture)},{(ext.MaxPoint.Y + 5).ToString(System.Globalization.CultureInfo.InvariantCulture)}";
                tr.Commit();
            }

            // MOVE da tabela: os detalhes acompanham
            using (var tr = db.TransactionManager.StartTransaction())
            using (Sincronizador.Suspender(doc))
            {
                var t = (Table)tr.GetObject(tid, OpenMode.ForWrite);
                var f0 = Ent<Polyline>(tr, db, op.Partes.First(h => Ent<Polyline>(tr, db, h) != null));
                var antes = f0.GetPoint2dAt(0);
                t.TransformBy(Matrix3d.Displacement(new Vector3d(0, -20, 0)));
                Relacao.ServicoRA.AcompanharMovimento(tr, t, cfg);
                Checar(f0.GetPoint2dAt(0).GetDistanceTo(antes + new Vector2d(0, -20)) < 1e-6, "MOVE da tabela leva os detalhes de dobra junto");
                t.TransformBy(Matrix3d.Displacement(new Vector3d(0, 20, 0)));
                Relacao.ServicoRA.AcompanharMovimento(tr, t, cfg);
                tr.Commit();
            }

            // lista de corte e dobra
            var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var r = Relacao.ServicoRA.ResultadoDoDesenho(db, tr, cfg);
                var csv = Core.RelacaoAco.ExportadorCorteDobra.Csv(r, cfg);
                var html = Core.RelacaoAco.ExportadorCorteDobra.Html(r, cfg, "Autoteste");
                int posicoes = r.Linhas.Count(l => !l.EhTrelica);
                Checar(csv.Split('\n').Count(l => l.Trim().Length > 0) == posicoes + 1, $"corte e dobra: {posicoes} posições no CSV");
                Checar(html.Contains("<svg") && html.Contains("CP-190"), "corte e dobra: HTML com desenhos (inclui a cordoalha)");
                if (!string.IsNullOrEmpty(saida))
                {
                    var pasta = Path.GetDirectoryName(saida);
                    File.WriteAllText(Path.Combine(pasta, "autoteste_corte_dobra.csv"), csv, new UTF8Encoding(true));
                    File.WriteAllText(Path.Combine(pasta, "autoteste_corte_dobra.html"), html, new UTF8Encoding(false));
                }
                tr.Commit();
            }
        }
        catch (Exception ex) { Checar(false, "detalhe/corte e dobra: exceção " + ex); }
    }

    private static void TestarCordoalha(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            using var tr = db.TransactionManager.StartTransaction();
            using var s = Sincronizador.Suspender(doc);
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var p = new Polyline();
            p.SetDatabaseDefaults(db);
            p.AddVertexAt(0, new Point2d(6000, -500), 0, 0, 0);
            p.AddVertexAt(1, new Point2d(7500, -500), 0, 0, 0);
            esp.AppendEntity(p);
            tr.AddNewlyCreatedDBObject(p, true);
            ServicoBarra.Criar(tr, p, new DadosArmadura { Bitola = 12.7, Aco = "CP-190", Quantidade = 6 }, cfg);
            H["CP"] = XDataCad.Hex(p.ObjectId);
            var d = XDataCad.LerBarra(p);
            var desc = Ent<MText>(tr, db, d.HandleDescricao);
            Checar(desc != null && desc.Contents.Contains("12.7 CP-190") && desc.Contents.EndsWith("C=1500"),
                $"cordoalha: descrição com o aço ({desc?.Contents})");
            Checar(ServicoBarra.AlterarFormatoSegmento(p, d, 0, FormatoSegmento.Gancho90, 1) != null, "cordoalha: gancho recusado");
            bool semTraspasse = false;
            try { ServicoTraspasse.Traspasse(d, cfg); } catch (InvalidOperationException) { semTraspasse = true; }
            Checar(semTraspasse, "cordoalha: sem traspasse");
            tr.Commit();
        }
        catch (Exception ex) { Checar(false, "cordoalha: exceção " + ex); }
    }

    [Rt.CommandMethod("ARMTESTE6")]
    public void Fase6() => Comandos.Executar("ARMTESTE6", (doc, ed, db, cfg) =>
    {
        cfg.Traspasse.VerificarComprimentoLimite = _restaurar.limite;
        Plugin.Config.TrelicaCorrente = _restaurar.trelica;
        Plugin.Config.TelaCorrente = _restaurar.tela;
        Plugin.SalvarConfig();
        if (H.TryGetValue("recReta", out var hReta))
        {
            using var trc = db.TransactionManager.StartTransaction();
            var pr = (Polyline)trc.GetObject(Id(db, hReta), OpenMode.ForRead);
            var dr = XDataCad.LerBarra(pr);
            var cr = Ent<DBText>(trc, db, dr.Segmentos[0].HandleCota);
            double meio = (pr.GetPoint2dAt(0).X + pr.GetPoint2dAt(1).X) / 2;
            Rel.AppendLine($"        cota movida pelo MOVE: SM={dr.Segmentos[0].CotaMovida} dx={dr.Segmentos[0].CotaDx:0.###} dy={dr.Segmentos[0].CotaDy:0.###}, texto {cr?.TextString} em {cr?.AlignmentPoint}");
            Checar(dr.Segmentos[0].CotaMovida && Math.Abs(Math.Abs(dr.Segmentos[0].CotaDy) - 8) < 1e-6,
                "MOVE da cota: deslocamento guardado pelo Sincronizador");
            Checar(cr != null && cr.TextString == "300" && Math.Abs(cr.AlignmentPoint.X - meio) < 1e-6
                   && Math.Abs(cr.AlignmentPoint.Y - ((double)Antes["recRetaCotaY"] + 8)) < 1e-6,
                "MOVE da cota: continua no meio do trecho, 8 acima do padrão");
            trc.Commit();
        }
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var barras = Desenho.Entidades<Polyline>(db, tr).Select(i => (Polyline)tr.GetObject(i, OpenMode.ForRead))
                .Select(p => (p, d: XDataCad.LerBarra(p))).Where(x => x.d != null).ToList();
            double Comp(Polyline p) => GeometriaBarra.Ler(p, 1).Sum(s => s.Comprimento);
            List<double> Pecas(double y) => barras.Where(x => x.p.GetPoint2dAt(0).X >= 5990 && Math.Abs(x.p.GetPoint2dAt(0).Y - y) < 2)
                .Select(x => Math.Round(Comp(x.p), 2)).OrderBy(c => c).ToList();

            double l10 = cfg.Traspasse.Comprimento(10, "CA-50"), l125 = cfg.Traspasse.Comprimento(12.5, "CA-50");
            var z1 = Pecas(0);
            Rel.AppendLine($"        ARMDIVIDIR no ponto: {string.Join(" + ", z1)} (traspasse {l10})");
            Checar(Id(db, H["Z1"]).IsErased && z1.SequenceEqual(new[] { 700 + l10 / 2, 800 + l10 / 2 }),
                "ARMDIVIDIR no ponto 700: 2 barras sobrepostas no traspasse");
            var z2 = Pecas(200);
            Rel.AppendLine($"        ARMDIVIDIR automático: {string.Join(" + ", z2)} (traspasse {l125})");
            Checar(z2.Count == 3 && z2.All(c => c <= 1200 + 1e-6) && Math.Abs(z2.Sum() - (2500 + 2 * l125)) < 1e-6,
                "ARMDIVIDIR automático: 3 peças de até 12 m, somando 2500 + 2 traspasses");
            var z3 = Pecas(1500);
            Checar(Id(db, H["Z3"]).IsErased && z3.Count == 2 && z3.All(c => c <= 1200), $"verificação de limite: esticada para 1500 virou 2 peças ({string.Join(" + ", z3)})");

            var tre = barras.FirstOrDefault(x => x.d.EhTrelica);
            Checar(tre.p != null && tre.d.Trelica == "TR 12645", "ARMTRELICA com o modelo escolhido");
            if (tre.p != null)
            {
                var partes = tre.d.PartesDesenho.Select(h => Ent<Polyline>(tr, db, h)).Where(e => e != null).ToList();
                Checar(partes.Count == 2 && partes.Any(e => e.NumberOfVertices == 31) && partes.Any(e => Math.Abs(e.GetPoint2dAt(0).Y - 512) < 1e-6),
                    "treliça: banzo superior (H = 12) e sinusoide (31 vértices) gerados");
                var desc = Ent<MText>(tr, db, tre.d.HandleDescricao);
                Rel.AppendLine("        treliça: " + desc?.Contents);
                Checar(desc != null && desc.Contents.Contains("TR 12645") && desc.Contents.EndsWith("C=300"), "descrição da treliça");
            }
            var tela = barras.FirstOrDefault(x => x.d.EhTela);
            Checar(tela.p != null && tela.d.Tela == "Q-196" && tela.d.Numero == 0 && tela.d.PartesDesenho.Count == 1
                   && tela.d.Segmentos.Count(s => !string.IsNullOrEmpty(s.HandleCota)) == 2, "ARMTELA: painel Q-196 sem número, com diagonal e as 2 dimensões cotadas");
            if (tela.p != null)
            {
                var dTela = Ent<MText>(tr, db, tela.d.HandleDescricao);
                double angDiag = Math.Atan2(600, 245);
                Rel.AppendLine($"        tela: \"{dTela?.Contents}\" girada {dTela?.Rotation * 180 / Math.PI:0.#}°");
                Checar(dTela != null && Math.Abs(dTela.Rotation - angDiag) < 1e-6, "tela: texto na diagonal do painel");
                // distribuição do aço: Q-196 c/10 x c/10 em 245 × 600 → 25 fios ao longo do comprimento + 60 transversais
                var pt = (Polyline)tr.GetObject(tela.p.ObjectId, OpenMode.ForWrite);
                var dt = XDataCad.LerBarra(pt);
                dt.TelaDistribuicao = true;
                XDataCad.Gravar(pt, dt);
                ServicoBarra.Atualizar(tr, pt, cfg);
                int partes = XDataCad.LerBarra(pt).PartesDesenho.Count;
                Checar(partes == 1 + 25 + 60, $"tela: distribuição com 25 + 60 fios + diagonal ({partes})");
                dt = XDataCad.LerBarra(pt);
                dt.TelaDistribuicao = false;
                dt.TelaTextoDiagonal = false;
                XDataCad.Gravar(pt, dt);
                ServicoBarra.Atualizar(tr, pt, cfg);
                Checar(XDataCad.LerBarra(pt).PartesDesenho.Count == 1 && Math.Abs(Ent<MText>(tr, db, tela.d.HandleDescricao).Rotation) < 1e-9,
                    "tela: sem distribuição e texto de volta na horizontal");
                // para a imagem do autoteste: distribuição e texto na diagonal
                dt = XDataCad.LerBarra(pt);
                dt.TelaDistribuicao = true;
                dt.TelaTextoDiagonal = true;
                XDataCad.Gravar(pt, dt);
                ServicoBarra.Atualizar(tr, pt, cfg);
            }

            // telas identificadas (padrão do escritório): T1/T2 - 2x Q-92 + dimensões na diagonal interrompida
            {
                var cfgT = cfg.Clonar();
                cfgT.TelaIdentificada = true;
                ObjectId Painel(double x0, double y0, double x1, double y1)
                {
                    var id = ComandosFase4.CriarTela(tr, db, cfgT, new Point2d(x0, y0), new Point2d(x1, y1), "Q-92", 1);
                    var p = (Polyline)tr.GetObject(id, OpenMode.ForWrite);
                    var dd = XDataCad.LerBarra(p);
                    dd.Repeticoes = 2; // 2 camadas
                    dd.Escala = 50;    // planta da laje
                    XDataCad.Gravar(p, dd);
                    return id;
                }
                var t1 = Painel(15000, -8000, 15348, -7755);   // 245 x 348
                var t2 = Painel(15000, -7755, 15348, -7542);   // 213 x 348
                var t3 = Painel(15400, -8000, 15748, -7755);   // igual ao T1
                Relacao.ServicoRA.Atualizar(db, tr, cfgT);
                var d1 = XDataCad.LerBarra(tr.GetObject(t1, OpenMode.ForRead));
                var d2 = XDataCad.LerBarra(tr.GetObject(t2, OpenMode.ForRead));
                var d3 = XDataCad.LerBarra(tr.GetObject(t3, OpenMode.ForRead));
                var x1 = Ent<MText>(tr, db, d1.HandleDescricao);
                var x2 = Ent<MText>(tr, db, d2.HandleDescricao);
                Rel.AppendLine($"        telas identificadas: \"{x1?.Contents}\" / \"{x2?.Contents}\"");
                Checar(d1.NumeroTela == 1 && d2.NumeroTela == 2 && d3.NumeroTela == 1,
                    $"tela identificada: T1, T2 e o painel igual ao T1 também T1 ({d1.NumeroTela}, {d2.NumeroTela}, {d3.NumeroTela})");
                Checar(x1?.Contents == "T1 - 2x Q-92\\P245 x 348" && x2?.Contents == "T2 - 2x Q-92\\P213 x 348",
                    "tela identificada: \"T1 - 2x Q-92\" + \"245 x 348\"");
                Checar(d1.PartesDesenho.Count == 2 && d1.Segmentos.All(s => string.IsNullOrEmpty(s.HandleCota)),
                    $"tela identificada: diagonal interrompida no texto (2 trechos) e sem cotas ({d1.PartesDesenho.Count})");
                var meio = new Point3d(15174, -7877.5, 0);
                Checar(x1 != null && x1.Location.DistanceTo(meio) < 1e-6, "tela identificada: texto centrado na diagonal");
            }

            var tg = Desenho.Entidades<Table>(db, tr).Select(i => (Table)tr.GetObject(i, OpenMode.ForRead))
                .First(t => Relacao.ServicoRA.Opcoes(t, cfg)?.Parcial == false);
            var txt = TextoTabela(tg);
            Checar(txt.Contains("TR 12645|") && txt.Contains("PESO TOTAL TRELIÇAS"), "relação: treliça por modelo e peso total das treliças");
            Checar(txt.Contains("Q-196") && txt.Contains("14.70 m²"), "resumo: tela Q-196 com 14,70 m²");
            Checar(txt.Contains("PESO TOTAL CP-190"), "resumo: peso total da cordoalha CP-190");
            H["tabelaGlobal"] = XDataCad.Hex(tg.ObjectId);
            tr.Commit();
        }
        TestarDetalheECorteDobra(doc, db, cfg);

        // configuração gravada no desenho: prefixo "P" vale só para este DWG
        // configuração gravada no desenho: prefixo "P" vale só para este DWG
        var propria = cfg.Clonar();
        propria.PrefixoPosicao = "P";
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ConfigDesenho.Gravar(db, tr, propria);
            Relacao.ServicoRA.Atualizar(db, tr, ConfigDesenho.Obter(db));
            var desc = Ent<MText>(tr, db, Barra(tr, db, "F").HandleDescricao);
            Checar(desc != null && desc.Contents.Contains(" P"), $"configuração do desenho aplicada ({desc?.Contents})");
            tr.Commit();
        }
        Checar(Plugin.Config.PrefixoPosicao == "N", "configuração do usuário intacta (prefixo N)");
        TestarTemplateBase(doc, db, ConfigDesenho.Obter(db));
        TestarTemplatePilar(doc, db, ConfigDesenho.Obter(db));

        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            db.SaveAs(saida, DwgVersion.Current);
            var lida = ConfigDesenho.LerDeArquivo(saida);
            Checar(lida?.PrefixoPosicao == "P", "configuração do desenho salva no DWG e relida de arquivo");
        }
        Gravar();
        ed.WriteMessage($"\nAutoteste: {_ok} ok, {_falhas} falha(s). Relatório: {Arquivo}");
        if (!string.IsNullOrEmpty(saida))
        {
            doc.SendStringToExecute("_.ZOOM _E\n", true, false, true);
            // imagem para conferência visual (PNGOUT: Enter na seleção = desenho todo).
            // FILEDIA=0 só durante o PNGOUT (senão abre o diálogo); ARMTESTEFIM devolve o valor original.
            _filedia = CadApp.GetSystemVariable("FILEDIA");
            CadApp.SetSystemVariable("FILEDIA", 0);
            // sem aspas: o prompt de arquivo do GstarCAD não as aceita (o caminho não pode ter espaços)
            doc.SendStringToExecute($"_.PNGOUT {Path.ChangeExtension(saida, ".png")}\n\n", true, false, true);
            // detalhe das faixas de H (corte, chamada, indicação, cópia)
            doc.SendStringToExecute("_.ZOOM _W -20,-450 340,-250\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_faixas.png")}\n\n", true, false, true);
            // detalhe do estribo: seção, rebatido e faixa
            doc.SendStringToExecute("_.ZOOM _W 1990,-320 2260,15\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_estribo.png")}\n\n", true, false, true);
            // tabela com detalhe de dobra
            if (_zoomTabela != null)
            {
                doc.SendStringToExecute($"_.ZOOM _W {_zoomTabela}\n", true, false, true);
                doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_tabela_dobra.png")}\n\n", true, false, true);
            }
            // detalhes da fase 4: treliça; traspasse (barras divididas) e tela
            doc.SendStringToExecute("_.ZOOM _W 5985,470 6315,560\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_trelica.png")}\n\n", true, false, true);
            doc.SendStringToExecute("_.ZOOM _W 5980,-40 7600,1340\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_fase4.png")}\n\n", true, false, true);
            // telas identificadas (T1, T2)
            doc.SendStringToExecute("_.ZOOM _W 14980,-8020 15770,-7520\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_telas_T.png")}\n\n", true, false, true);
            // detalhe da barra desenhada pelo cobrimento
            doc.SendStringToExecute("_.ZOOM _W 3985,-15 4045,75\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_cobrimento.png")}\n\n", true, false, true);
            // templates: base circular e retangular
            foreach (var (nome, janela) in _zoomBases)
            {
                doc.SendStringToExecute($"_.ZOOM _W {janela}\n", true, false, true);
                doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_" + nome + ".png")}\n\n", true, false, true);
            }
            // viewport num layout mostrando o detalhe do estribo (barras com as dobras arredondadas pelo Overrule):
            // as retas das barras têm de aparecer também no layout (relato do usuário, 2026-10-30)
            doc.SendStringToExecute("ARMTESTELAYOUT\n", true, false, true);
            doc.SendStringToExecute("_.ZOOM _E\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "autoteste_layout_viewport.png")}\n\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEMODELO\n", true, false, true);
            // EXPLODE de uma 2ª inserção do detalhamento do pilar: as chamadas têm de ficar no lugar (âncoras das faixas)
            if (_pilarExplodir != null)
            {
                // o EXPLODE do GstarCAD pega UM objeto e termina: um Enter só (o 2º repetia o comando e travava o roteiro)
                doc.SendStringToExecute($"_.EXPLODE (handent \"{_pilarExplodir}\")\n", true, false, true);
                doc.SendStringToExecute("ARMTESTEEXPLODIDO\n", true, false, true);
                // como o REFEDIT: tudo deslocado sem mexer no XData (chamadas com patamar; relato de 2026-11-02)
                doc.SendStringToExecute("ARMTESTEMOVERPILAR\n", true, false, true);
                doc.SendStringToExecute("ARMTESTEMOVIDO\n", true, false, true);
            }
            // restaura pela linha de comando (a restauração via API em ARMTESTEFIM nem sempre chega ao registro)
            doc.SendStringToExecute($"FILEDIA {Convert.ToInt32(_filedia ?? 1)}\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);

    private static readonly List<(string nome, string janela)> _zoomBases = new List<(string, string)>();
    private static string _pilarExplodir;
    private static Point3d _pilarExplodirEm;

    /// <summary>Depois do EXPLODE da 2ª inserção do pilar: toda linha de chamada sai de perto do seu texto (região da inserção).</summary>
    [Rt.CommandMethod("ARMTESTEEXPLODIDO")]
    public void Explodido() => Comandos.Executar("ARMTESTEEXPLODIDO", (doc, ed, db, cfg) =>
    {
        using var tr = db.TransactionManager.StartTransaction();
        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        var p = _pilarExplodirEm;
        bool Dentro(Point3d q) => q.X > p.X - 600 && q.X < p.X + 9000 && q.Y > p.Y - 3500 && q.Y < p.Y + 4000;
        int ok = 0, fora = 0;
        foreach (ObjectId id in ms)
        {
            if (!(tr.GetObject(id, OpenMode.ForRead) is Line ln) || XDataCad.Tipo(ln) != TipoParte.Chamada) continue;
            if (!Dentro(ln.EndPoint)) continue; // só as do pilar explodido
            if (Dentro(ln.StartPoint) && ln.Length < 500) ok++; else fora++;
        }
        Rel.AppendLine($"        EXPLODE do pilar: {ok} linhas de chamada no lugar, {fora} fora");
        // diagnóstico: as faixas de texto explodidas apontam barras do modelo ou da definição do bloco?
        int noModelo = 0, noBloco = 0, comAncora = 0, faixasTexto = 0;
        string exemplo = "";
        foreach (ObjectId id in ms)
        {
            if (!(tr.GetObject(id, OpenMode.ForRead) is MText mt) || XDataCad.Tipo(mt) != TipoParte.Faixa || !Dentro(mt.Location)) continue;
            var f = DEB.Cad.Barra.ServicoFaixa.Ler(mt);
            faixasTexto++;
            if (f.TemAncora) comAncora++;
            var bid = XDataCad.IdDoHandle(db, f.HandleBarra);
            if (!bid.IsNull && tr.GetObject(bid, OpenMode.ForRead) is Entity be) { if (be.OwnerId == ms.ObjectId) noModelo++; else noBloco++; }
            if (exemplo.Length == 0 && f.Referencias.Count > 0)
                exemplo = FormattableString.Invariant($"texto ({mt.Location.X:0},{mt.Location.Y:0}) âncora ({f.AncoraX:0},{f.AncoraY:0}) ref ({f.Referencias[0].X:0},{f.Referencias[0].Y:0})");
        }
        Rel.AppendLine($"        faixas de texto explodidas: {faixasTexto} (com âncora {comAncora}); barra no modelo {noModelo}, na definição do bloco {noBloco}; {exemplo}");
        var todas = ms.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<MText>().Where(m => XDataCad.Tipo(m) == TipoParte.Faixa).ToList();
        var foraReg = todas.Where(m => !Dentro(m.Location) && m.Location.Y < -60000).Take(5)
            .Select(m => FormattableString.Invariant($"({m.Location.X - p.X:0},{m.Location.Y - p.Y:0})"));
        Rel.AppendLine($"        faixas de texto no modelo: {todas.Count}; perto do pilar mas fora da região: " + string.Join(" ", foraReg));
        var btP = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        if (btP.Has("P61 TESTE"))
        {
            var def = (BlockTableRecord)tr.GetObject(btP["P61 TESTE"], OpenMode.ForRead);
            var tipos = def.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<Entity>()
                .GroupBy(en => XDataCad.Tipo(en) + ":" + en.GetType().Name).Select(g => $"{g.Key}={g.Count()}");
            Rel.AppendLine("        na definição do bloco: " + string.Join(", ", tipos));
        }
        Checar(ok > 10 && fora == 0, "EXPLODE do detalhamento do pilar: chamadas continuam apontando as barras");
        tr.Commit();
        Gravar(); // roda depois do relatório principal: grava de novo
    });

    private static readonly Vector3d _pilarMovido = new Vector3d(60000, 0, 0);

    /// <summary>Desloca o pilar explodido pela API (sem tocar no XData), como o REFEDIT faz com as cópias do bloco.</summary>
    [Rt.CommandMethod("ARMTESTEMOVERPILAR")]
    public void MoverPilar() => Comandos.Executar("ARMTESTEMOVERPILAR", (doc, ed, db, cfg) =>
    {
        using var tr = db.TransactionManager.StartTransaction();
        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        var p = _pilarExplodirEm;
        var m = Matrix3d.Displacement(_pilarMovido);
        int n = 0;
        foreach (ObjectId id in ms)
        {
            if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
            Extents3d ext;
            try { ext = e.GeometricExtents; } catch { continue; }
            var c = ext.MinPoint + (ext.MaxPoint - ext.MinPoint) * 0.5;
            if (c.X < p.X - 600 || c.X > p.X + 9000 || c.Y < p.Y - 3500 || c.Y > p.Y + 4000) continue;
            e.UpgradeOpen();
            e.TransformBy(m);
            n++;
        }
        Rel.AppendLine($"        pilar explodido deslocado como no REFEDIT: {n} objeto(s)");
        tr.Commit();
    }, suspender: false); // o Sincronizador tem de ver as modificações (como no REFEDIT)

    /// <summary>Depois do deslocamento: as chamadas (com patamar) acompanham e continuam apontando as barras.</summary>
    [Rt.CommandMethod("ARMTESTEMOVIDO")]
    public void Movido() => Comandos.Executar("ARMTESTEMOVIDO", (doc, ed, db, cfg) =>
    {
        using var tr = db.TransactionManager.StartTransaction();
        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        var p = _pilarExplodirEm + _pilarMovido;
        bool Dentro(Point3d q) => q.X > p.X - 600 && q.X < p.X + 9000 && q.Y > p.Y - 3500 && q.Y < p.Y + 4000;
        int ok = 0, fora = 0;
        foreach (ObjectId id in ms)
        {
            if (!(tr.GetObject(id, OpenMode.ForRead) is Line ln) || XDataCad.Tipo(ln) != TipoParte.Chamada) continue;
            if (!Dentro(ln.EndPoint)) continue;
            if (Dentro(ln.StartPoint) && ln.Length < 500) ok++; else fora++;
        }
        Rel.AppendLine($"        pilar deslocado: {ok} linhas de chamada no lugar, {fora} fora");
        Checar(ok > 10 && fora == 0, "pilar deslocado sem o XData (REFEDIT): chamadas com patamar acompanham");
        tr.Commit();
        Gravar();
    });

    /// <summary>Template da base de reservatório (circular com VAR e retangular), desenhado como detalhamento.</summary>
    /// <summary>Template do pilar pré-moldado, etapa 1 (forma): P61 desenhado como detalhamento; PNG para conferir.</summary>
    private static void TestarTemplatePilar(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            var t = new Core.Elementos.Pilar.PreMoldado.TemplatePilarPreMoldado();
            var v = new Core.Motor.ValoresTemplate(t.Parametros);
            v["Nome"] = "P61 TESTE";
            var r = t.Gerar(v, cfg);
            var origem = new Point3d(30000, -70000, 0);
            using (Sincronizador.Suspender(doc))
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var idsArm = ComandosTemplate.Desenhar(tr, db, cfg, r, origem);
                tr.Commit();
                Checar(idsArm.Count == r.Barras.Count, $"pilar: {idsArm.Count} armaduras desenhadas ({r.Barras.Count} no template)");
            }
            foreach (var a in r.Avisos) Rel.AppendLine("        aviso do pilar: " + a);
            // regiões para conferir no PNG: elevação das armaduras (topo e base) e as seções
            var sec1 = r.Textos.FirstOrDefault(x => x.Texto == "SEÇÃO 1-1 - ARMADURA");
            var longX = r.Barras.Where(b => b.Nome.StartsWith("long")).Select(b => b.Vertices[0].X).DefaultIfEmpty(0).Min();
            if (sec1 != null)
                _zoomBases.Add(("pilar_p61_secoes", FormattableString.Invariant(
                    $"{origem.X + sec1.X - 20:0},{origem.Y + sec1.Y - 520:0} {origem.X + sec1.X + 260:0},{origem.Y + sec1.Y + 30:0}")));
            var detCons = r.Textos.FirstOrDefault(x => x.Texto.StartsWith("ARMADURAS console"));
            if (detCons != null)
                _zoomBases.Add(("pilar_p61_consolo", FormattableString.Invariant(
                    $"{origem.X + detCons.X - 20:0},{origem.Y + detCons.Y - 420:0} {origem.X + detCons.X + 760:0},{origem.Y + detCons.Y + 30:0}")));
            var detPad = r.Textos.FirstOrDefault(x => x.Texto == "ALÇA DE IÇAMENTO");
            if (detPad != null)
                _zoomBases.Add(("pilar_p61_detalhes", FormattableString.Invariant(
                    $"{origem.X + detPad.X - 20:0},{origem.Y + detPad.Y - 260:0} {origem.X + detPad.X + 2000:0},{origem.Y + detPad.Y + 30:0}")));
            _zoomBases.Add(("pilar_p61_vistas_alcas", FormattableString.Invariant(
                $"{origem.X + 0:0},{origem.Y + 150:0} {origem.X + 1250:0},{origem.Y + 420:0}")));
            var chaves = r.Textos.FirstOrDefault(x => x.Texto == "DETALHE 01 - CHAVES DE CISALHAMENTO");
            if (chaves != null)
                _zoomBases.Add(("pilar_p61_chaves", FormattableString.Invariant(
                    $"{origem.X + chaves.X - 10:0},{origem.Y + chaves.Y - 60:0} {origem.X + chaves.X + 60:0},{origem.Y + chaves.Y + 5:0}")));
            var corteB = r.Textos.FirstOrDefault(x => x.Texto == "CORTE B-B");
            if (corteB != null)
                _zoomBases.Add(("pilar_p61_corteB", FormattableString.Invariant(
                    $"{origem.X + corteB.X - 30:0},{origem.Y + corteB.Y - 230:0} {origem.X + corteB.X + 260:0},{origem.Y + corteB.Y + 20:0}")));
            _zoomBases.Add(("pilar_p61_vistas_consolo", FormattableString.Invariant(
                $"{origem.X + 150:0},{origem.Y + 470:0} {origem.X + 1250:0},{origem.Y + 720:0}")));
            _zoomBases.Add(("pilar_p61_arm_topo", FormattableString.Invariant(
                $"{origem.X + longX - 60:0},{origem.Y + 1390.5 - 260:0} {origem.X + longX + 360:0},{origem.Y + 1390.5 + 40:0}")));
            _zoomBases.Add(("pilar_p61_arm_emenda", FormattableString.Invariant(
                $"{origem.X + longX - 60:0},{origem.Y + 950:0} {origem.X + longX + 360:0},{origem.Y + 1250:0}")));
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                Checar(bt.Has(r.Detalhamento), $"pilar: detalhamento \"{r.Detalhamento}\" criado");
                var btr = (BlockTableRecord)tr.GetObject(bt[r.Detalhamento], OpenMode.ForRead);
                var ents = btr.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).ToList();
                int dims = ents.OfType<RotatedDimension>().Count(), textos = ents.OfType<DBText>().Count();
                var total = ents.OfType<RotatedDimension>().FirstOrDefault(d => d.DimensionText.StartsWith("COMPRIMENTO TOTAL"));
                Rel.AppendLine($"        pilar P61: {ents.Count} entidades no bloco, {dims} cotas, {textos} textos; total = {total?.Measurement:0.0}");
                Checar(total != null && Math.Abs(total.Measurement - 1390.5) < 1e-6, "pilar: cota do comprimento total = 1390,5");
                // faixas em cota mostram o comprimento abaixo da linha (\X); as dos grampos, ao lado, não
                var faixasCota = ents.OfType<Dimension>().Where(d => XDataCad.Tipo(d) == TipoParte.Faixa).ToList();
                int comComp = faixasCota.Count(d => d.DimensionText.Contains("\\X"));
                Rel.AppendLine($"        faixas em cota: {faixasCota.Count}, com comprimento: {comComp}; ex.: " +
                               faixasCota.Select(d => d.DimensionText).FirstOrDefault(s => s.Contains("\\X")));
                Checar(comComp >= 3 && comComp < faixasCota.Count, "pilar: comprimento nas faixas dos estribos (e não nas dos grampos ao lado)");
                int descricoes = ents.OfType<MText>().Count(m => XDataCad.Tipo(m) == TipoParte.TextoFaixa);
                Checar(descricoes == faixasCota.Count && faixasCota.All(d => !d.DimensionText.Contains(" N")),
                    $"pilar: descrição de cada faixa em cota num texto próprio ({descricoes} de {faixasCota.Count}); a cota só com o comprimento");
                // cotas do template nos estilos do escritório (ESTRUT50 nas vistas, ESTRUT25 nos cortes)
                var estilos = ents.OfType<RotatedDimension>().Where(d => XDataCad.Tipo(d) != TipoParte.Faixa)
                    .Select(d => ((DimStyleTableRecord)tr.GetObject(d.DimensionStyle, OpenMode.ForRead)).Name).Distinct().ToList();
                Rel.AppendLine("        estilos das cotas do pilar: " + string.Join(", ", estilos));
                Checar(estilos.Contains("ESTRUT50") && estilos.Contains("ESTRUT25") && estilos.All(n => n.StartsWith("ESTRUT")),
                    "pilar: cotas nos estilos ESTRUT50/ESTRUT25 do escritório");
                // etiquetas das seções com patamar: linha horizontal (o patamar) entre as linhas de chamada
                int patamares = ents.OfType<MText>().Where(m => XDataCad.Tipo(m) == TipoParte.Faixa)
                    .Count(m => DEB.Cad.Barra.ServicoFaixa.Ler(m) is { } fd && fd.Patamar);
                Checar(patamares > 10, $"pilar: etiquetas das seções e do consolo com patamar ({patamares})");
                var arm = ents.OfType<Polyline>().Select(p => XDataCad.LerBarra(p)).Where(d => d != null).ToList();
                Rel.AppendLine("        pilar: armaduras no bloco: " + string.Join(", ", arm.OrderBy(d => d.Numero).Select(d => FormattableString.Invariant($"N{d.Numero} {d.Quantidade}ø{d.Bitola}"))));
                Checar(arm.Count == r.Barras.Count && arm.All(d => d.Numero > 0), "pilar: armaduras numeradas no detalhamento");
                var est = arm.Where(d => d.Estribo && !d.Segmentos.Any(sg => sg.Formato == FormatoSegmento.Gancho45)).ToList();
                // os do pilar somam as faixas das zonas (ø8: topo 20 + base 26 = 46; ø6,3 corrente); os do consolo têm a quantidade do template
                Checar(est.All(d => d.Quantidade > 0) && est.Any(d => d.Bitola == 8 && d.Quantidade == 46) && est.Any(d => d.Bitola == 6.3 && d.Quantidade > 60),
                    $"pilar: estribos com a quantidade das faixas ({string.Join("/", est.Select(d => d.Quantidade))})");
                var tpP = TabelaParcial(tr, db, cfg, r.Detalhamento);
                var linhasRA = tpP == null ? new List<string[]>() : LinhasRelacao(tpP);
                Rel.AppendLine("        pilar: RA: " + string.Join(" | ", linhasRA.Select(l => string.Join(" ", l))));
                Checar(tpP != null && linhasRA.Count >= 8, "pilar: relação do aço do detalhamento");
                var prod = ents.OfType<Table>().FirstOrDefault(x => x.Cells[0, 0].TextString.TrimStart().StartsWith("INFORMAÇÕES PARA PRODUÇÃO"));
                Rel.AppendLine("        quadro de produção: " + (prod == null ? "(não achado)" : string.Join(" | ", Enumerable.Range(0, prod.Rows.Count).Select(l => prod.Cells[l, 0].TextString + " = " + (prod.Columns.Count > 1 ? prod.Cells[l, 1].TextString : "")))));
                Checar(prod != null && prod.Rows.Count == 7 && prod.Cells[4, 1].TextString.Trim() == "3,523 m³", "pilar: quadro de produção em tabela com o volume calculado");
                if (prod != null)
                {
                    // altura do texto que o CAD DESENHA (tabela explodida em memória), não a pedida: sem o SetTextHeight o GstarCAD
                    // usava a do estilo de tabela e o quadro saía com texto minúsculo (queixa de 03/12/2026)
                    double hEsperada = cfg.AlturaTexto(Desenho.CmPorUnidade(db, cfg), r.Escala);
                    var partes = new DBObjectCollection();
                    prod.Explode(partes);
                    var alturas = partes.Cast<DBObject>().Select(o => o is MText mt ? mt.TextHeight : o is DBText dt ? dt.Height : 0).Where(a => a > 0).ToList();
                    foreach (DBObject o in partes) o.Dispose();
                    Rel.AppendLine(FormattableString.Invariant($"        quadro de produção: altura do texto desenhado {(alturas.Count == 0 ? "(sem textos)" : $"{alturas.Min():0.###}…{alturas.Max():0.###}")}, esperada {hEsperada:0.###}"));
                    Checar(alturas.Count > 0 && alturas.All(a => Math.Abs(a - hEsperada) < 0.02 * hEsperada),
                        "pilar: quadro de produção com a altura de texto da escala (a mesma da relação do aço)");
                }
                var refQ = btr.GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault();
                if (prod != null && !refQ.IsNull)
                {
                    // a tabela está dentro do bloco: desloca pela inserção
                    var ins = ((BlockReference)tr.GetObject(refQ, OpenMode.ForRead)).Position - btr.Origin;
                    var e = prod.GeometricExtents;
                    _zoomBases.Add(("pilar_p61_producao", FormattableString.Invariant(
                        $"{e.MinPoint.X + ins.X - 20:0},{e.MinPoint.Y + ins.Y - 20:0} {e.MaxPoint.X + ins.X + 20:0},{e.MaxPoint.Y + ins.Y + 20:0}")));
                }
                var refId = btr.GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault();
                if (!refId.IsNull)
                {
                    var ext = ((Entity)tr.GetObject(refId, OpenMode.ForRead)).GeometricExtents;
                    _zoomBases.Add(("pilar_p61", FormattableString.Invariant($"{ext.MinPoint.X - 50:0},{ext.MinPoint.Y - 50:0} {ext.MaxPoint.X + 50:0},{ext.MaxPoint.Y + 50:0}")));
                    // topo das vistas e corte A-A ampliados
                    _zoomBases.Add(("pilar_p61_topo", FormattableString.Invariant($"{ext.MinPoint.X - 20:0},{ext.MaxPoint.Y - 700:0} {ext.MaxPoint.X + 20:0},{ext.MaxPoint.Y + 20:0}")));
                    _zoomBases.Add(("pilar_p61_base", FormattableString.Invariant($"{ext.MinPoint.X - 20:0},{origem.Y - 60:0} {origem.X + 1300:0},{origem.Y + 420:0}")));
                }
                tr.Commit();
            }
        }
        catch (Exception ex) { Checar(false, "template do pilar: exceção " + ex); }
        // modelos do template (arquivo do usuário: o roteiro do autoteste guarda e devolve a pasta Templates)
        try
        {
            var t = Core.Motor.CatalogoTemplates.Obter("pilar-premoldado");
            string tmp = Path.Combine(Path.GetTempPath(), "arm_modelos_teste.csv"), tmp2 = Path.Combine(Path.GetTempPath(), "arm_modelos_export.csv");
            File.WriteAllText(tmp, "# template: pilar-premoldado\r\nModelo;Nome;B;H;Consolos\r\nPTESTE;PTESTE;45;55,5;\"CS 20x28,5x25|2|900|5;CS 20x28,5x25|4|900|0\"\r\n", new System.Text.UTF8Encoding(true));
            var msg = ComandosTemplate.Importar(t, tmp, perguntar: false);
            var arq = ModelosTemplates.Obter(t);
            var vt = arq.Valores(t, "PTESTE");
            Rel.AppendLine("        modelos: " + msg.Replace("\n", " / "));
            ComandosTemplate.Exportar(t, tmp2);
            var exp = File.ReadAllText(tmp2);
            bool exportou = exp.Contains("\nPTESTE;PTESTE;") && exp.Contains(";45;55,5;");
            // janela com o modelo escolhido
            using var f = new FormTemplate { StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(-3000, -3000) };
            f.Show();
            f.Selecionar("pilar-premoldado");
            f.Modelos.SelectedItem = f.Modelos.Items.Cast<string>().First(x => x == "PTESTE");
            bool janela = f.Valores["B"] == "45" && f.Valores.Tabela("Consolos").Count == 2;
            var saidaM = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
            SalvarJanela(f, saidaM, "autoteste_janela_template.png");
            f.Close();
            Checar(vt["B"] == "45" && vt["H"] == "55.5" && exportou && janela,
                $"modelos do template: importar, exportar e abrir na janela (B={vt["B"]}, H={vt["H"]}, exportou {exportou}, janela {janela})");
        }
        catch (Exception ex) { Checar(false, "modelos do template: " + ex); }
        // layers criados pelo plugin seguem o layers.csv; nenhum com espessura "padrão" do CAD (pedido de 2026-10-30)
        try
        {
            using var tr = db.TransactionManager.StartTransaction();
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var ruins = new List<string>();
            int vistos = 0;
            foreach (ObjectId id in lt)
            {
                var l = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (!l.Name.StartsWith("ARM-", StringComparison.OrdinalIgnoreCase)) continue;
                vistos++;
                var p = Layers.Obter(l.Name);
                var tipo = ((LinetypeTableRecord)tr.GetObject(l.LinetypeObjectId, OpenMode.ForRead)).Name;
                bool ok = l.LineWeight != LineWeight.ByLineWeightDefault && (p == null ||
                    (l.Color.ColorIndex == p.Cor && (int)l.LineWeight == Core.Configuracao.PadroesLayers.Centesimos(p.EspessuraMm)
                     && (string.IsNullOrEmpty(p.TipoLinha) || string.Equals(tipo, p.TipoLinha, StringComparison.OrdinalIgnoreCase))));
                if (!ok) ruins.Add($"{l.Name} (cor {l.Color.ColorIndex}, {l.LineWeight}, {tipo})");
            }
            Rel.AppendLine($"        layers ARM- no desenho: {vistos}; fora do padrão: " + (ruins.Count == 0 ? "nenhum" : string.Join(", ", ruins)));
            Checar(vistos > 10 && ruins.Count == 0, "layers do plugin com cor, espessura e tipo de linha do layers.csv");
            tr.Commit();
        }
        catch (Exception ex) { Checar(false, "layers: " + ex.Message); }
        // etapa 5: longitudinais e zonas em lista — redução com a altura (emenda entre linhas), feixe e zona do consolo
        try
        {
            var t = new Core.Elementos.Pilar.PreMoldado.TemplatePilarPreMoldado();
            var v = new Core.Motor.ValoresTemplate(t.Parametros);
            v["Nome"] = "P62 REDUCAO";
            v["Longitudinais"] = "Cantos||25|1||;Ao lado dos cantos||20|1||;Faces 2 e 4|2|20|1||700;Faces 2 e 4|1|16|2|600|";
            v["ZonasEstribos"] = "Topo|Topo|0|100|8|5|Sim;Consolo|Base|540|620|10|5|Sim;Base|Base|0|260|8|10|Sim";
            v["Insertos"] = "25CB660|Topo|0|0;CHAPA 20x20|Face 4|300|0;CHAPA 20x20|Face 4|800|0;CHAPA 20x20|Face 4|1100|0";
            var r = t.Gerar(v, cfg);
            var origem = new Point3d(80000, -70000, 0);
            // VISTA 4 com as chapas na face (cotas da base em escada) e o topo com o nome do inserto
            _zoomBases.Add(("pilar_reducao_vista4", FormattableString.Invariant(
                $"{origem.X - 60:0},{origem.Y + 200:0} {origem.X + 1250:0},{origem.Y + 1560:0}")));
            using (Sincronizador.Suspender(doc))
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var ids = ComandosTemplate.Desenhar(tr, db, cfg, r, origem);
                tr.Commit();
                Checar(ids.Count == r.Barras.Count, $"pilar com redução: {ids.Count} armaduras desenhadas ({r.Barras.Count} no template)");
            }
            foreach (var a in r.Avisos) Rel.AppendLine("        aviso do pilar com redução: " + a);
            var secoes = r.Textos.Where(x => x.Texto.StartsWith("SEÇÃO ") && x.Texto.EndsWith(" - ARMADURA")).Select(x => x.Texto.Substring(6, 3)).ToList();
            Rel.AppendLine("        pilar com redução: seções " + string.Join(", ", secoes));
            Checar(secoes.Count >= 4 && r.Cotas.Any(k => Math.Abs(Math.Abs(k.P2.Y - k.P1.Y) - 100) < 1e-6 && Math.Abs(k.P2.X - k.P1.X) < 1e-6),
                "pilar com redução: emenda de 100 cm entre as linhas e uma seção por composição");
            // coluna das faces 2 e 4: ø20 até 700 e ø16 (feixe) a partir de 600
            var x16 = r.Barras.First(b => b.Nome.StartsWith("long") && b.Bitola == 16).Vertices[0].X;
            _zoomBases.Add(("pilar_reducao_emenda", FormattableString.Invariant(
                $"{origem.X + x16 - 40:0},{origem.Y + 520:0} {origem.X + x16 + 160:0},{origem.Y + 780:0}")));
            var s1 = r.Textos.First(x => x.Texto == "SEÇÃO 1-1 - ARMADURA");
            _zoomBases.Add(("pilar_reducao_secoes", FormattableString.Invariant(
                $"{origem.X + s1.X - 10:0},{origem.Y + s1.Y - 105:0} {origem.X + s1.X + 140:0},{origem.Y + s1.Y + 8:0}")));
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var btr = (BlockTableRecord)tr.GetObject(bt[r.Detalhamento], OpenMode.ForRead);
                var arm = btr.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<Polyline>().Select(p => XDataCad.LerBarra(p)).Where(d => d != null).ToList();
                Rel.AppendLine("        pilar com redução: armaduras: " + string.Join(", ", arm.OrderBy(d => d.Numero).Select(d => FormattableString.Invariant($"N{d.Numero} {d.Quantidade}ø{d.Bitola}"))));
                // feixe de 2 ø16 nas faces 2 e 4 (1 por face): 4 barras; estribo ø10 do consolo
                Checar(arm.Any(d => d.Bitola == 16 && d.Quantidade == 4) && arm.Any(d => d.Estribo && d.Bitola == 10 && d.Quantidade > 0),
                    "pilar com redução: feixe de ø16 (4 barras) e estribos da zona do consolo");
                tr.Commit();
            }
            // janela da lista de longitudinais
            var saidaL = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
            using var fl = new Paleta.FormTabela(t.Parametros.First(x => x.Nome == "Longitudinais"), v["Longitudinais"]);
            fl.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            fl.Location = new System.Drawing.Point(-3000, -3000);
            fl.Show();
            SalvarJanela(fl, saidaL, "autoteste_janela_longitudinais.png");
            // trocar para "Cantos" esvazia "barras por face"
            fl.Digitar(2, 0, "Cantos");
            bool vazio = fl.Celula(2, 1) == "";
            fl.Close();
            Checar(vazio, "lista de longitudinais: nos cantos a quantidade por face fica vazia");
        }
        catch (Exception ex) { Checar(false, "pilar com redução: exceção " + ex); }
        // janela da lista de consolos (a mesma do botão "…" do ARMTEMPLATE), salva em PNG para conferir
        try
        {
            var saidaF = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
            var par = new Core.Elementos.Pilar.PreMoldado.TemplatePilarPreMoldado().Parametros.First(x => x.Nome == "Consolos");
            using var f = new Paleta.FormTabela(par, "CD 40x23,5x25|1,3|592.5|0;CS 20x28,5x25|2|900|5");
            f.StartPosition = System.Windows.Forms.FormStartPosition.Manual;
            f.Location = new System.Drawing.Point(-3000, -3000); // fora da tela
            f.Show();
            SalvarJanela(f, saidaF, "autoteste_janela_consolos.png");
            // faces em lista conforme o tipo: duplo já ocupa as duas faces opostas
            bool facesOk = f.Celula(0, 1) == "1 e 3" && f.Celula(1, 1) == "2";
            f.Digitar(1, 0, "CD 40x23,5x25");
            facesOk &= f.Celula(1, 1) == "2 e 4";
            f.Digitar(0, 0, "CS 20x28,5x25");
            facesOk &= f.Celula(0, 1) == "1";
            Rel.AppendLine($"        faces após trocar o tipo: \"{f.Celula(0, 1)}\", \"{f.Celula(1, 1)}\"");
            f.Close();
            Checar(true, "janela da lista de consolos abre");
            Checar(facesOk, "lista de consolos: faces conforme o tipo (duplo = 1 e 3 / 2 e 4)");
        }
        catch (Exception ex) { Checar(false, "janela da lista de consolos: " + ex.Message); }
        // 2ª inserção do mesmo detalhamento, para o EXPLODE no fim do roteiro
        try
        {
            using var tr = db.TransactionManager.StartTransaction();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (bt.Has("P61 TESTE"))
            {
                var ms = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                _pilarExplodirEm = new Point3d(30000, -76000, 0);
                var br = new BlockReference(_pilarExplodirEm, bt["P61 TESTE"]);
                ms.AppendEntity(br);
                tr.AddNewlyCreatedDBObject(br, true);
                _pilarExplodir = br.Handle.ToString();
            }
            tr.Commit();
        }
        catch (Exception ex) { Checar(false, "pilar: 2ª inserção para o EXPLODE: " + ex.Message); }
    }

    private static void TestarTemplateBase(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            var t = new Core.Elementos.Fundacao.BaseReservatorio.TemplateBaseReservatorio();
            foreach (var (forma, origem, nome) in new[]
            {
                (Core.Elementos.Fundacao.BaseReservatorio.TemplateBaseReservatorio.Circular, new Point3d(30000, -20000, 0), "base_circular"),
                (Core.Elementos.Fundacao.BaseReservatorio.TemplateBaseReservatorio.Retangular, new Point3d(30000, -45000, 0), "base_retangular"),
            })
            {
                var v = new Core.Motor.ValoresTemplate(t.Parametros);
                v["Forma"] = forma;
                v["Nome"] = "TESTE " + nome.ToUpperInvariant();
                if (forma == Core.Elementos.Fundacao.BaseReservatorio.TemplateBaseReservatorio.Retangular) { v["Arranjo"] = "Grade"; v["CentralLargura"] = "0"; }
                else { v["CentralLargura"] = "200"; v["Inter"] = "Tela"; v["InterCamadas"] = "2"; }
                var r = t.Gerar(v, cfg);
                ObjectId refId;
                using (Sincronizador.Suspender(doc))
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var ids = ComandosTemplate.Desenhar(tr, db, cfg, r, origem);
                    tr.Commit();
                    Checar(ids.Count == r.Barras.Count, $"template {nome}: {ids.Count} armaduras desenhadas");
                }
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    Checar(bt.Has(r.Detalhamento), $"template {nome}: detalhamento \"{r.Detalhamento}\" criado");
                    var btr = (BlockTableRecord)tr.GetObject(bt[r.Detalhamento], OpenMode.ForRead);
                    var barras = btr.Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<Polyline>()
                        .Select(p => (p, d: XDataCad.LerBarra(p))).Where(x => x.d != null).ToList();
                    var tp = TabelaParcial(tr, db, cfg, r.Detalhamento);
                    var linhas = tp == null ? new List<string[]>() : LinhasRelacao(tp);
                    Rel.AppendLine($"        {nome}: {barras.Count} armaduras no bloco; RA: " + string.Join(" | ", linhas.Select(l => string.Join(" ", l))));
                    Checar(tp != null && linhas.Count >= 4, $"template {nome}: relação do aço parcial com as posições");
                    if (forma == Core.Elementos.Fundacao.BaseReservatorio.TemplateBaseReservatorio.Circular)
                    {
                        var vars = barras.Where(x => x.d.EhVarLista).ToList();
                        Checar(vars.Count >= 4 && vars.All(x => x.d.Quantidade == x.d.ComprimentosVar.Count),
                            $"base circular: {vars.Count} grupos VAR com a quantidade = nº de comprimentos");
                        Checar(linhas.Any(l => l.Contains("VAR")), "base circular: RA com posição VAR");
                        var desc = vars.Select(x => Ent<MText>(tr, db, x.d.HandleDescricao)?.Contents ?? "").FirstOrDefault();
                        Checar(desc != null && desc.Contains("C=VAR"), $"base circular: descrição do grupo VAR ({desc})");
                    }
                    refId = btr.GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault();
                    if (!refId.IsNull)
                    {
                        var ext = ((Entity)tr.GetObject(refId, OpenMode.ForRead)).GeometricExtents;
                        if (tp != null) ext.AddExtents(tp.GeometricExtents);
                        _zoomBases.Add((nome, FormattableString.Invariant($"{ext.MinPoint.X - 50:0},{ext.MinPoint.Y - 50:0} {ext.MaxPoint.X + 50:0},{ext.MaxPoint.Y + 50:0}")));
                    }
                    tr.Commit();
                }
            }
        }
        catch (Exception ex) { Checar(false, "template da base: exceção " + ex); }
    }

    private static string TextoTabela(Table t) =>
        string.Join("|", Enumerable.Range(0, t.Rows.Count).SelectMany(r =>
            Enumerable.Range(0, t.Columns.Count).Select(c => t.Cells[r, c].TextString)));

    /// <summary>Tabela: padrão só com peso; troca de apresentação pela paleta.</summary>
    private static void TestarTabela(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            ObjectId tid;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                tid = Desenho.Entidades<Table>(db, tr).First();
                var txt = TextoTabela((Table)tr.GetObject(tid, OpenMode.ForRead));
                Checar(txt.Contains("PESO (kg)") && !txt.Contains("BARRAS"), "tabela padrão: resumo só com peso, sem BARRAS");
                Checar(txt.Contains("RELAÇÃO DO AÇO") && txt.Contains("PESO TOTAL (kg)"), "tabela padrão: relação + peso total geral");
                tr.Commit();
            }

            var props = Paleta.PaletaArmadura.LerTabelas(db, new[] { tid, Id(db, H["A"]) });
            Checar(props.Count == 1, "paleta reconhece a tabela da relação do aço");
            props[0].Apresentacao = Core.RelacaoAco.ApresentacaoRA.SomenteResumo;
            props[0].Resumo = Core.RelacaoAco.ApresentacaoResumo.BarrasEPeso;
            Paleta.PaletaArmadura.AplicarTabelas(doc, props);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var t = (Table)tr.GetObject(tid, OpenMode.ForRead);
                var txt = TextoTabela(t);
                Rel.AppendLine($"        tabela 'somente resumo, barras e peso': {t.Rows.Count} linhas");
                Checar(t.Cells[0, 0].TextString == "RESUMO DO AÇO" && !txt.Contains("RELAÇÃO DO AÇO"), "paleta: somente resumo");
                Checar(txt.Contains("BARRAS") && txt.Contains("PESO (kg)"), "paleta: resumo com barras e peso");
                tr.Commit();
            }

            // volta para o padrão pedido pelo usuário (para o PNG final)
            props = Paleta.PaletaArmadura.LerTabelas(db, new[] { tid });
            props[0].Apresentacao = Core.RelacaoAco.ApresentacaoRA.TabelaEResumo;
            props[0].Resumo = Core.RelacaoAco.ApresentacaoResumo.Peso;
            Paleta.PaletaArmadura.AplicarTabelas(doc, props);
        }
        catch (Exception ex)
        {
            Checar(false, "tabela: exceção " + ex);
        }
    }

    /// <summary>Paleta: abre, lê a seleção e aplica alterações em uma e em duas barras.</summary>
    private static void TestarPaleta(Document doc, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            Paleta.PaletaArmadura.Mostrar();
            Checar(Paleta.PaletaArmadura.Visivel, "paleta aberta");
            var ids = new[] { Id(db, H["A"]), Id(db, H["B"]) };
            doc.Editor.SetImpliedSelection(ids);
            Paleta.PaletaArmadura.Recarregar();
            Rel.AppendLine($"        paleta com a seleção implícita: {Paleta.PaletaArmadura.Mostradas.Count} barra(s)");
            // .NET 8 (AutoCAD 2025/2026): a fusão do PropertyGrid com várias barras sumia com quase todas
            // as opções (a coleção do conversor levava a ordem declarada para dentro da ordenação por nome)
            var itens = Paleta.PaletaArmadura.ItensVisiveisParaTeste();
            Rel.AppendLine("        paleta com 2 barras, opções: " + string.Join(", ", itens));
            Checar(itens.Contains("Bitola (mm)") && itens.Contains("Aço") && itens.Contains("Quantidade") &&
                   itens.Contains("Descrição") && itens.Contains("Mostrar quantidade"),
                $"paleta: com 2 barras, as opções continuam ({itens.Count})");
            Checar(!itens.Contains("Segmentos"), "paleta: segmentos não aparecem com 2 barras");

            // propriedades rápidas (ARMPALETARAPIDA): mesma seleção, janela flutuante
            Checar(Paleta.PaletaRapida.Mostrar(doc), "paleta rápida: abre com a seleção");
            var rapida = Paleta.PaletaRapida.Atual;
            Checar(rapida != null && rapida.Objetos.OfType<Paleta.PropriedadesBarra>().Count() == 2 && rapida.Text == "Armadura (2)",
                $"paleta rápida: 2 barras, título \"{rapida?.Text}\"");
            var grupos = rapida?.GruposParaTeste ?? new List<(string, bool)>();
            Rel.AppendLine("        paleta rápida, grupos: " + string.Join(", ", grupos.Select(g => g.Item1 + (g.Item2 ? " (aberto)" : ""))));
            Checar(grupos.Count > 1 && grupos[0].Item2 && grupos.Skip(1).All(g => !g.Item2), "paleta rápida: só o 1º grupo aberto");
            var saidaRapida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
            if (rapida != null && !string.IsNullOrEmpty(saidaRapida))
            {
                using var bmp = new System.Drawing.Bitmap(rapida.Width, rapida.Height);
                rapida.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, rapida.Width, rapida.Height));
                bmp.Save(Path.Combine(Path.GetDirectoryName(saidaRapida), "autoteste_paleta_rapida.png"));
            }
            doc.Editor.SetImpliedSelection(new ObjectId[0]);
            rapida?.Recarregar();
            Checar(Paleta.PaletaRapida.Atual == null, "paleta rápida: some quando a seleção fica vazia");
            doc.Editor.SetImpliedSelection(ids);

            // seleção pela descrição também resolve para a barra; barra + descrição contam uma vez
            var duas = Paleta.PaletaArmadura.Ler(db, new[] { ids[0], Id(db, H["descA"]), ids[1] }, out _);
            Checar(duas.Count == 2, $"paleta: A + descrição de A + B = 2 barras ({duas.Count})");

            // alteração em lote: bitola 12.5 nas duas → ganchos recalculados pela norma
            foreach (var p in duas) p.Bitola = 12.5;
            var erros = Paleta.PaletaArmadura.Aplicar(doc, duas);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var a = (Polyline)tr.GetObject(ids[0], OpenMode.ForRead);
                var b = (Polyline)tr.GetObject(ids[1], OpenMode.ForRead);
                double g = cfg.Dobramento.ComprimentoGancho(FormatoSegmento.Gancho90, 12.5, "CA-50", false);
                Checar(erros.Count == 0 && XDataCad.LerBarra(a).Bitola == 12.5 && XDataCad.LerBarra(b).Bitola == 12.5,
                    "paleta: bitola alterada nas duas barras");
                Checar(Math.Abs(GeometriaBarra.Ler(a, 1)[1].Comprimento - g) < 1e-6 && Math.Abs(GeometriaBarra.Ler(b, 1)[0].Comprimento - g) < 1e-6,
                    $"paleta: ganchos recalculados para ø12.5 ({g:0.###} cm)");
                var desc = Ent<MText>(tr, db, XDataCad.LerBarra(a).HandleDescricao);
                Checar(desc != null && desc.Contents.Contains("%%c12.5"), $"paleta: descrição atualizada ({desc?.Contents})");
                tr.Commit();
            }

            // uma barra: segmentos
            var uma = Paleta.PaletaArmadura.Ler(db, new[] { ids[0] }, out _)[0];
            uma.Segmentos.Itens[0].Comprimento = 250;
            uma.Segmentos.Itens[1].Var = true;
            erros = Paleta.PaletaArmadura.Aplicar(doc, new[] { uma });
            var dep = Paleta.PaletaArmadura.Ler(db, new[] { ids[0] }, out _)[0];
            Checar(erros.Count == 0 && Math.Abs(dep.Segmentos.Itens[0].Comprimento - 250) < 1e-6, "paleta: comprimento do segmento 1 = 250");
            Checar(dep.Segmentos.Itens[1].Var && dep.Comprimento.StartsWith("VAR"), $"paleta: VAR no gancho ({dep.Comprimento})");

            // escala da barra pela paleta: 1:25 → textos de 5 un
            dep.Escala = 25;
            Paleta.PaletaArmadura.Aplicar(doc, new[] { dep });
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var d25 = XDataCad.LerBarra(tr.GetObject(ids[0], OpenMode.ForRead));
                var desc25 = Ent<MText>(tr, db, d25.HandleDescricao);
                var cota25 = Ent<DBText>(tr, db, d25.Segmentos[0].HandleCota);
                Checar(d25.Escala == 25 && Math.Abs(desc25.TextHeight - 5) < 1e-9 && Math.Abs(cota25.Height - 5) < 1e-9,
                    $"paleta: escala 1:25 → texto 5 un (descrição {desc25?.TextHeight}, cota {cota25?.Height})");
                tr.Commit();
            }
            dep = Paleta.PaletaArmadura.Ler(db, new[] { ids[0] }, out _)[0];
            Checar(dep.Escala == 25, "paleta mostra a escala 1:25");

            dep.Segmentos.Itens[1].Formato = FormatoSegmento.Linha;
            Paleta.PaletaArmadura.Aplicar(doc, new[] { dep });
            dep = Paleta.PaletaArmadura.Ler(db, new[] { ids[0] }, out _)[0];
            Checar(dep.Segmentos.Itens[1].Formato == FormatoSegmento.Linha, "paleta: formato Gancho → Linha");

            bool recusou = false;
            var d = Paleta.PaletaArmadura.Ler(db, new[] { Id(db, H["D"]) }, out _);
            try { d[0].Segmentos.Itens[1].Comprimento = 10; } catch (ArgumentException) { recusou = true; }
            Checar(recusou, "paleta: comprimento de arco recusado");

            bool recusouQtd = false;
            try { uma.Quantidade = 0; } catch (ArgumentException) { recusouQtd = true; }
            Checar(recusouQtd, "paleta: quantidade 0 recusada");
        }
        catch (Exception ex)
        {
            Checar(false, "paleta: exceção " + ex);
        }
    }

    private static int _marca;
    private static object _filedia;
    private static Core.Estribos.OpcoesEstribo _estriboDoUsuario;
    private static (bool limite, string trelica, string tela) _restaurar = (false, "TR 8644", "Q-138");

    private static void TestarEstribos(Transaction tr, Database db, Core.Configuracao.ConfiguracaoArmadura cfg)
    {
        try
        {
            // ARMESTRIBOREP digitado: seção 20×50, cobrimento 2,5 → estribo 15×45, rebatido em (2100, 0)
            var est = Desenho.Entidades<Polyline>(db, tr).Select(i => (Polyline)tr.GetObject(i, OpenMode.ForRead))
                .Select(p => (p, d: XDataCad.LerBarra(p))).Where(x => x.d != null && x.d.Estribo && x.p.NumberOfVertices == 9)
                .FirstOrDefault(x => Math.Abs(x.p.GetPoint2dAt(2).X - 2100) < 1e-6 && Math.Abs(x.p.GetPoint2dAt(2).Y) < 1e-6);
            Checar(est.p != null, "ARMESTRIBOREP criou o estribo rebatido");
            if (est.p != null)
            {
                var geo = GeometriaBarra.Ler(est.p, 1);
                double g = cfg.Dobramento.ComprimentoGancho(FormatoSegmento.Gancho45, 5, "CA-60", true);
                Rel.AppendLine("        estribo: " + string.Join(" + ", geo.Select(s => s.Comprimento.ToString("0.##") + (s.Sobreposto ? "*" : ""))) + $" (gancho {g:0.###}; * = passagem do canto)");
                Checar(Math.Abs(geo[2].Comprimento - 15) < 1e-6 && Math.Abs(geo[5].Comprimento - 45) < 1e-6
                       && Math.Abs(geo[0].Comprimento - g) < 1e-6 && Math.Abs(geo[7].Comprimento - g) < 1e-6,
                    "estribo 15×45 (seção − 2·cobrimento) com ganchos de estribo pela norma");
                Checar(est.d.Segmentos[0].Formato == FormatoSegmento.Gancho45 && est.d.Segmentos[7].Formato == FormatoSegmento.Gancho45,
                    "ganchos marcados como Gancho 45°");
                Checar(geo[1].Sobreposto && geo[6].Sobreposto && geo.Count(s => s.Sobreposto) == 2,
                    "passagens do canto marcadas como sobrepostas");
                var p0 = est.p.GetPoint2dAt(0);
                var p8 = est.p.GetPoint2dAt(8);
                Checar(p0.GetDistanceTo(p8) > 1, "ganchos do estribo não se sobrepõem");
                Checar(est.d.Quantidade == 21 && est.d.Faixas.Count == 1, $"faixa de estribos 300 c/15 = 21 ({est.d.Quantidade})");
                var desc = Ent<MText>(tr, db, est.d.HandleDescricao);
                Rel.AppendLine("        descrição do estribo: " + desc?.Contents);
                Checar(desc != null && desc.Contents.StartsWith("21 N") && desc.Contents.Contains("c/15") && desc.Contents.EndsWith("C=133"),
                    "descrição do estribo (real: 137,5 − 5 × 0,93 (90°) − 2 × 0,14 (ganchos 135°) = 132,6 → 133)");
                Checar(est.d.Segmentos.Count(s => !string.IsNullOrEmpty(s.HandleCota)) == 2, "estribo cotado só na largura e na altura");
            }
            var secao = Desenho.Entidades<Polyline>(db, tr).Select(i => (Polyline)tr.GetObject(i, OpenMode.ForRead))
                .FirstOrDefault(p => !XDataCad.TemDados(p) && p.NumberOfVertices == 9 && Math.Abs(p.GetPoint2dAt(2).X - 2002.5) < 1e-6);
            Checar(secao != null && Math.Abs(secao.GetPoint2dAt(2).Y - (-2.5)) < 1e-6, "estribo na seção (polilinha simples, descontado o cobrimento)");

            // pente 4 ramos e múltiplo 4 ramos pela API
            var o = new Core.Estribos.OpcoesEstribo { Formato = Core.Estribos.FormatoEstribo.Pente, Ramos = 4, Bitola = 5, Aco = "CA-60" };
            var pente = ComandosEstribo.Criar(tr, db, cfg, o, new Point2d(2500, 0), 30, 50, 0, new Point2d(2600, 0));
            Checar(pente.Count == 2, $"pente: fechado + pente = 2 armaduras ({pente.Count})");
            var dp = XDataCad.LerBarra(tr.GetObject(pente[1], OpenMode.ForRead));
            Checar(dp.Segmentos.Count == 5, $"pente de 4 ramos: 2 pernas internas ({dp.Segmentos.Count} segmentos)");

            o.Formato = Core.Estribos.FormatoEstribo.Multiplo;
            var mult = ComandosEstribo.Criar(tr, db, cfg, o, new Point2d(2800, 0), 30, 50, 0, new Point2d(2900, 0));
            var dm = XDataCad.LerBarra(tr.GetObject(mult[0], OpenMode.ForRead));
            Checar(mult.Count == 1 && dm.Repeticoes == 2, $"múltiplo 4 ramos: 1 armadura com 2 repetições ({mult.Count}, rep {dm.Repeticoes})");

            o.Formato = Core.Estribos.FormatoEstribo.CircularExterno;
            var circ = ComandosEstribo.Criar(tr, db, cfg, o, new Point2d(3100, 0), 40, 40, 40, null);
            var geoC = GeometriaBarra.Ler((Polyline)tr.GetObject(circ[0], OpenMode.ForRead), 1);
            Checar(geoC.Count == 4 && Math.Abs(geoC[1].Comprimento - Math.PI * 20) < 1e-6, "estribo circular: 2 meias-voltas + ganchos");

            using (var f = new Paleta.FormEstribo(new Core.Estribos.OpcoesEstribo(), cfg)) { }
            Checar(true, "diálogo do estribo monta sem erro");
        }
        catch (Exception ex)
        {
            Checar(false, "estribos: exceção " + ex);
        }
    }

    /// <summary>Layout1 com uma viewport do detalhe do estribo (barras com dobras arredondadas).</summary>
    [Rt.CommandMethod("ARMTESTELAYOUT", Rt.CommandFlags.Session)]
    public void LayoutComViewport()
    {
        try
        {
            var doc = CadApp.DocumentManager.MdiActiveDocument;
            CadApp.SetSystemVariable("CTAB", "Layout1");
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var lm = LayoutManager.Current;
                var lay = (Layout)tr.GetObject(lm.GetLayoutId("Layout1"), OpenMode.ForRead);
                var ps = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForWrite);
                var vp = new Viewport { CenterPoint = new Point3d(150, 100, 0), Width = 280, Height = 180 };
                ps.AppendEntity(vp);
                tr.AddNewlyCreatedDBObject(vp, true);
                vp.ViewCenter = new Point2d(2125, -150);
                vp.ViewHeight = 360;
                vp.On = true;
                tr.Commit();
            }
            Log.Info("autoteste: viewport criada no Layout1");
        }
        catch (Exception ex) { Log.Erro("ARMTESTELAYOUT", ex); }
    }

    [Rt.CommandMethod("ARMTESTEMODELO", Rt.CommandFlags.Session)]
    public void VoltarAoModelo()
    {
        try { CadApp.SetSystemVariable("TILEMODE", 1); } catch (Exception ex) { Log.Erro("ARMTESTEMODELO", ex); }
    }

    /// <summary>
    /// Fotos da paleta de propriedades (D80): barra, estribo, faixa e tabela, cada um num PropertyGrid com o tema da
    /// paleta e os grupos abertos, gravadas como paleta_*.png ao lado do DWG de saída; a ordem dos itens vai para o
    /// relatório. Desenho vazio; objetos em y ≈ −7000.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEPALETAFOTO")]
    public void PaletaFoto() => Comandos.Executar("ARMTESTEPALETAFOTO", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0;
        string saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        ObjectId barra, estribo, faixa, tabela;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            Polyline Poli(bool fechada, params (double x, double y)[] pts)
            {
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                for (int i = 0; i < pts.Length; i++) pl.AddVertexAt(i, new Point2d(pts[i].x, pts[i].y), 0, 0, 0);
                pl.Closed = fechada;
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                return pl;
            }
            var b = Poli(false, (12000, -7000), (12000, -6900), (12373, -6900), (12373, -7000));
            ServicoBarra.Criar(tr, b, new DadosArmadura { Bitola = 8, Quantidade = 6, Espacamento = 11, Aco = "CA-50", Escala = 15 }, cfg);
            barra = b.ObjectId;
            var e = Poli(true, (12600, -7000), (12620, -7000), (12620, -6950), (12600, -6950));
            ServicoBarra.Criar(tr, e, new DadosArmadura { Bitola = 5, Quantidade = 20, Espacamento = 15, Aco = "CA-60", Estribo = true, Escala = 25 }, cfg);
            estribo = e.ObjectId;
            faixa = ServicoFaixa.Criar(tr, b, new DadosFaixa { Tipo = TipoFaixa.Ortogonal, Espacamento = 11, P1X = 12000, P1Y = -7100, P2X = 12373, P2Y = -7100 },
                new Point3d(12186, -7120, 0), cfg);
            tabela = ServicoRA.Inserir(db, tr, new Point3d(13000, -7000, 0), cfg);
            tr.Commit();
        }

        void Foto(string nome, object props)
        {
            using var f = new System.Windows.Forms.Form
            {
                Width = 380, Height = 760, ShowInTaskbar = false, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None,
                StartPosition = System.Windows.Forms.FormStartPosition.Manual, Location = new System.Drawing.Point(-3000, -3000),
            };
            var status = new System.Windows.Forms.Label { Dock = System.Windows.Forms.DockStyle.Bottom, Height = 20, Text = nome };
            var grid = new System.Windows.Forms.PropertyGrid
            {
                Dock = System.Windows.Forms.DockStyle.Fill, PropertySort = System.Windows.Forms.PropertySort.Categorized,
                ToolbarVisible = false, HelpVisible = false,
            };
            f.Controls.Add(grid);
            f.Controls.Add(status);
            Paleta.PaletaArmadura.AplicarTema(f, status, grid);
            f.Show();
            grid.SelectedObject = props;
            grid.ExpandAllGridItems();
            System.Windows.Forms.Application.DoEvents();
            var rotulos = new List<string>();
            var topo = grid.SelectedGridItem;
            while (topo?.Parent != null) topo = topo.Parent;
            foreach (System.Windows.Forms.GridItem g in topo.GridItems)
            {
                rotulos.Add("[" + g.Label + "]");
                foreach (System.Windows.Forms.GridItem i in g.GridItems) rotulos.Add(i.Label);
            }
            Checar(rotulos.Count > 2, $"paleta {nome}: {string.Join(" | ", rotulos)}");
            SalvarJanela(f, saida, $"paleta_{nome}.png");
            f.Close();
        }

        Foto("barra", Paleta.PaletaArmadura.Ler(db, new[] { barra }, out _).Single());
        Foto("estribo", Paleta.PaletaArmadura.Ler(db, new[] { estribo }, out _).Single());
        Foto("faixa", Paleta.PaletaArmadura.LerFaixas(db, new[] { faixa }, out _).Single());
        Foto("tabela", Paleta.PaletaArmadura.LerTabelas(db, new[] { tabela }).Single());
        Gravar();
    });

    /// <summary>PNG de uma janela (ao lado do DWG de saída do autoteste), para conferir.</summary>
    private static void SalvarJanela(System.Windows.Forms.Control janela, string saida, string arquivo)
    {
        if (string.IsNullOrEmpty(saida)) return;
        using var bmp = new System.Drawing.Bitmap(janela.Width, janela.Height);
        janela.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, janela.Width, janela.Height));
        bmp.Save(Path.Combine(Path.GetDirectoryName(saida), arquivo));
    }

    /// <summary>
    /// MATCHPROP nativo copiando os dados do plugin (pedido do usuário, 2026-11-05): barra → barra (também clicando
    /// nos textos e com a origem pré-selecionada), faixa → faixa, tabela → tabela, e nada entre tipos diferentes.
    /// Desenho vazio; objetos em y ≈ −6000. Roda os MATCHPROP de verdade e confere em ARMTESTEMATCH2.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEMATCH")]
    public void Match() => Comandos.Executar("ARMTESTEMATCH", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0; H.Clear(); Antes.Clear();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            Polyline Nova(string nome, double x, double y, DadosArmadura d, bool dobrada = false)
            {
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                pl.AddVertexAt(0, new Point2d(x, y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(x + 300, y), 0, 0, 0);
                if (dobrada) pl.AddVertexAt(2, new Point2d(x + 300, y + 50), 0, 0, 0);
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                ServicoBarra.Criar(tr, pl, d, cfg);
                H[nome] = XDataCad.Hex(pl.ObjectId);
                return pl;
            }
            var a = Nova("A", 12000, -6000, new DadosArmadura { Bitola = 16, Aco = "CA-50", Quantidade = 5, Espacamento = 12, Escala = 25 });
            var b = Nova("B", 12000, -6200, new DadosArmadura { Bitola = 8, Aco = "CA-60", Quantidade = 2 }, dobrada: true);
            Nova("C", 12500, -6000, new DadosArmadura { Bitola = 6.3, Aco = "CA-60", Quantidade = 3 });
            Nova("D", 12500, -6200, new DadosArmadura { Bitola = 5, Aco = "CA-60", Quantidade = 1 });
            Nova("E", 12000, -6400, new DadosArmadura { Bitola = 10, Aco = "CA-50", Quantidade = 1 });
            H["descA"] = XDataCad.LerBarra(a).HandleDescricao;
            H["descC"] = XDataCad.LerBarra((Polyline)tr.GetObject(Id(db, H["C"]), OpenMode.ForRead)).HandleDescricao;
            Antes["compB"] = b.Length;
            Antes["vertB"] = b.NumberOfVertices;

            // faixas: F1 (origem) e F2 em barras diferentes; F3 recebe tinta de uma BARRA e não pode mudar
            ObjectId Faixa(Polyline bar, double y, double espac, double escala) => ServicoFaixa.Criar(tr, bar,
                new DadosFaixa { Tipo = TipoFaixa.Ortogonal, Espacamento = espac, Escala = escala,
                                 P1X = bar.GetPoint2dAt(0).X, P1Y = y, P2X = bar.GetPoint2dAt(0).X + 300, P2Y = y },
                new Point3d(bar.GetPoint2dAt(0).X + 150, y - 20, 0), cfg);
            H["F1"] = XDataCad.Hex(Faixa(a, -6080, 10, 25));
            var cBar = (Polyline)tr.GetObject(Id(db, H["C"]), OpenMode.ForRead);
            H["F2"] = XDataCad.Hex(Faixa(cBar, -6080, 20, 0));
            var dBar = (Polyline)tr.GetObject(Id(db, H["D"]), OpenMode.ForRead);
            H["F3"] = XDataCad.Hex(Faixa(dBar, -6280, 30, 0));

            // tabelas: T1 (origem) só tabela 1:50; T2 padrão
            var t1 = ServicoRA.Inserir(db, tr, new Point3d(13200, -6000, 0), cfg,
                new Core.RelacaoAco.OpcoesTabelaRA { Apresentacao = Core.RelacaoAco.ApresentacaoRA.SomenteTabela, Escala = 50, MostrarPesoTotal = false });
            var t2 = ServicoRA.Inserir(db, tr, new Point3d(14200, -6000, 0), cfg);
            H["T1"] = XDataCad.Hex(t1);
            H["T2"] = XDataCad.Hex(t2);
            tr.Commit();
        }
        Gravar();

        string Sel(string h) => $"(handent \"{h}\")";
        // barra → barra e barra → faixa (esta não muda)
        doc.SendStringToExecute($"_.MATCHPROP {Sel(H["A"])}\n{Sel(H["B"])}\n{Sel(H["F3"])}\n\n", true, false, true);
        // clicando nos textos: descrição de A → descrição de C
        doc.SendStringToExecute($"_.MATCHPROP {Sel(H["descA"])}\n{Sel(H["descC"])}\n\n", true, false, true);
        doc.SendStringToExecute($"_.MATCHPROP {Sel(H["F1"])}\n{Sel(H["F2"])}\n\n", true, false, true);
        doc.SendStringToExecute($"_.MATCHPROP {Sel(H["T1"])}\n{Sel(H["T2"])}\n\n", true, false, true);
        // origem pré-selecionada (PICKFIRST): A → D
        doc.SendStringToExecute($"(sssetfirst nil (ssadd {Sel(H["A"])}))\n", true, false, true);
        doc.SendStringToExecute($"_.MATCHPROP {Sel(H["D"])}\n\n", true, false, true);
        // faixas ortogonal e alinhada novas, digitadas como o usuário: nascem sem o diâmetro (pedido de 2026-11-05)
        doc.SendStringToExecute($"(sssetfirst nil (ssadd {Sel(H["E"])}))\nARMFAIXAORT\n12000,-6450\n12300,-6450\n12150,-6480\n15\n\n", true, false, true);
        doc.SendStringToExecute($"(sssetfirst nil (ssadd {Sel(H["E"])}))\nARMFAIXAALI\n12000,-6520\n12300,-6520\n12150,-6550\n15\n\n", true, false, true);
        doc.SendStringToExecute("ARMTESTEMATCH2\n", true, false, true);
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTEMATCH2")]
    public void Match2() => Comandos.Executar("ARMTESTEMATCH2", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            DadosArmadura Bar(string n) => XDataCad.LerBarra(tr.GetObject(Id(db, H[n]), OpenMode.ForRead));
            DadosFaixa Fx(string n) => ServicoFaixa.Ler((Entity)tr.GetObject(Id(db, H[n]), OpenMode.ForRead));
            var a = Bar("A");
            var b = Bar("B");
            var plB = (Polyline)tr.GetObject(Id(db, H["B"]), OpenMode.ForRead);
            Checar(b.Bitola == 16 && b.Aco == "CA-50" && b.Escala == 25 && b.Espacamento == 12,
                $"MATCHPROP barra → barra: ø{b.Bitola} {b.Aco} esc {b.Escala} e{b.Espacamento}");
            Checar(plB.NumberOfVertices == (int)Antes["vertB"] && b.Segmentos.Count == 2 && b.Id != a.Id,
                $"MATCHPROP barra → barra: forma e identidade continuam as dela ({plB.NumberOfVertices} vértices)");
            var descB = Ent<MText>(tr, db, b.HandleDescricao);
            Checar(descB != null && descB.Contents.Contains("16"), $"MATCHPROP: descrição do destino atualizada ({descB?.Contents})");
            Checar(Fx("F3").Espacamento == 30, $"MATCHPROP barra → faixa: a faixa não muda (e{Fx("F3").Espacamento})");
            var c = Bar("C");
            Checar(c.Bitola == 16 && c.Escala == 25, $"MATCHPROP clicando nas descrições: C recebeu ø{c.Bitola} esc {c.Escala}");
            var f2 = Fx("F2");
            Checar(f2.Espacamento == 10 && f2.Escala == 25 && f2.HandleBarra == H["C"],
                $"MATCHPROP faixa → faixa: e{f2.Espacamento} esc {f2.Escala}, continua na barra C");
            var op2 = ServicoRA.Opcoes((Entity)tr.GetObject(Id(db, H["T2"]), OpenMode.ForRead), cfg);
            Checar(op2.Apresentacao == Core.RelacaoAco.ApresentacaoRA.SomenteTabela && op2.Escala == 50 && !op2.MostrarPesoTotal,
                $"MATCHPROP tabela → tabela: {op2.Apresentacao} 1:{op2.Escala}");
            var d = Bar("D");
            Checar(d.Bitola == 16, $"MATCHPROP com a origem pré-selecionada: D recebeu ø{d.Bitola}");
            Checar(Bar("A").Bitola == 16 && Fx("F1").Espacamento == 10, "MATCHPROP: a origem não muda");

            var fe = Bar("E").Faixas.Select(h => tr.GetObject(Id(db, h), OpenMode.ForRead) as Dimension).Where(x => x != null).ToList();
            var tipos = fe.Select(x => ServicoFaixa.Ler(x).Tipo).OrderBy(t => t).ToList();
            Checar(fe.Count == 2 && tipos[0] == TipoFaixa.Ortogonal && tipos[1] == TipoFaixa.Alinhada
                   && fe.All(x => !ServicoFaixa.TextoDaFaixa(tr, x).Contains("%%c") && ServicoFaixa.TextoDaFaixa(tr, x).Contains("c/15")),
                $"ARMFAIXAORT/ARMFAIXAALI: faixas novas sem o diâmetro ({string.Join(" | ", fe.Select(x => ServicoFaixa.TextoDaFaixa(tr, x)))})");
            tr.Commit();
        }
        Gravar();
        Log.Info($"autoteste: ARMTESTEMATCH fim ({_ok} ok, {_falhas} falha(s))");
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA")))
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
    }, suspender: false);

    /// <summary>
    /// Template de bloco sobre estacas (BLOCO B3 do exemplo do usuário, 2026-11-06): desenha como detalhamento com 19
    /// repetições, confere as barras e grava um PNG. Uso: tools\autoteste_autocad.ps1 -Comando ARMTESTEBLOCO.
    /// </summary>
    // Desde 2026-11-07 pelo motor (TemplateBlocoMotor só com a fábrica: não lê perfis/receitas do usuário); confere também
    // a origem do motor gravada no detalhamento.
    [Rt.CommandMethod("ARMTESTEBLOCO")]
    public void Bloco() => Comandos.Executar("ARMTESTEBLOCO", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0;
        var t = new Core.Motor.Fundacoes.TemplateBlocoMotor();
        // B28 (2 estacas, cálice com colarinho: valores padrão) e B15 (triangular), como as folhas do escritório
        var vB28 = new Core.Motor.ValoresTemplate(t.Parametros);
        vB28["Niveis"] = "P106|-11.43;P118|-11.43";
        var vB15 = new Core.Motor.ValoresTemplate(t.Parametros);
        foreach (var (k, val) in new[] { ("Nome", "B15"), ("Arranjo", Core.Elementos.Fundacao.Bloco.TemplateBlocoEstacas.Triangulo), ("EspX", "150"), ("DistFace", "40"),
                     ("DiamEstaca", "50"), ("PilarBx", "40"), ("PilarBy", "40"), ("tParede", "25"), ("hBase", "105"), ("hColar", "30"), ("Lemb", "65"),
                     ("PrincBitola", "12.5"), ("PrincEsp", "11"), ("Pilares", "P23/ P24/ P32/ P33/ P35/ P36") })
            vB15[k] = val;
        // bloco de 1 estaca com arranque (exemplo do usuário, 2026-11-08): 50x50x50, estaca ø30, pilar in loco 14x30
        var t1 = new Core.Motor.Fundacoes.TemplateBlocoMotor(umaEstaca: true);
        var vB1 = new Core.Motor.ValoresTemplate(t1.Parametros);
        foreach (var (k, val) in new[] { ("Nome", "B1"), ("Pilares", "P1"), ("DiamEstaca", "30"), ("DistFace", "25"), ("hBase", "50"),
                     ("PilarBx", "14"), ("PilarBy", "30"), ("Ligacao", Core.Elementos.Fundacao.Bloco.TemplateBlocoEstacas.Arranque), ("Cob", "3"),
                     ("SecBitola", "0"), ("SupBitola", "0"), ("LatBitola", "6.3"), ("LatEsp", "20"), ("EstVBitola", "6.3"), ("EstVEsp", "20"),
                     ("ArrBitola", "10"), ("Escala", "20") })
            vB1[k] = val;
        var casos = new[] { ("BLOCO B28", vB28, new Point3d(12000, -5000, 0)), ("BLOCO B15", vB15, new Point3d(12000, -12000, 0)),
                            ("BLOCO B1", vB1, new Point3d(12000, -19000, 0)) };
        var janelas = new List<(string, double, double, double, double)>();
        foreach (var (nome, v, origem) in casos)
        {
            var r = (nome == "BLOCO B1" ? t1 : t).Gerar(v, cfg);
            var xs = r.Contornos.SelectMany(k => k.Vertices.Select(q => q.X)).Concat(r.Textos.Select(q => q.X)).ToList();
            var ys = r.Contornos.SelectMany(k => k.Vertices.Select(q => q.Y)).Concat(r.Textos.Select(q => q.Y)).ToList();
            janelas.Add((nome, origem.X + xs.Min() - 50, origem.Y + ys.Min() - 50, origem.X + xs.Max() + 450, origem.Y + ys.Max() + 50));
            // imagens de perto: cortes de armadura (os 2 últimos títulos "CORTE") e a planta do cálice (título "CÁLICE")
            var tCortes = r.Textos.Where(q => q.Texto.StartsWith("CORTE")).ToList();
            if (tCortes.Count >= 2)
            {
                var ab = tCortes.Skip(tCortes.Count - 2).ToList();
                double tx0 = ab.Min(q => q.X), tx1 = ab.Max(q => q.X), ty = ab.Max(q => q.Y);
                janelas.Add((nome + " cortes", origem.X + tx0 - 60, origem.Y + ty - 260, origem.X + tx1 + 320, origem.Y + ty + 20));
            }
            var tCal = r.Textos.FirstOrDefault(q => q.Texto.StartsWith("CÁLICE"));
            if (tCal != null) janelas.Add((nome + " calice", origem.X + tCal.X - 30, origem.Y + tCal.Y - 200, origem.X + tCal.X + 330, origem.Y + tCal.Y + 20));
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var ids = ComandosTemplate.Desenhar(tr, db, cfg, r, origem);
                Checar(ids.Count == r.Barras.Count, $"{nome}: {ids.Count} armaduras desenhadas ({r.Barras.Count} no template)");
                var dados = ids.Select(i => XDataCad.LerBarra(tr.GetObject(i, OpenMode.ForRead))).ToList();
                Checar(dados.All(d => d != null), $"{nome}: todas as barras com dados do plugin");
                int iCal = r.Barras.FindIndex(b => b.Nome == "calice_topo");
                if (v["Ligacao"] != Core.Elementos.Fundacao.Bloco.TemplateBlocoEstacas.Arranque)
                    Checar(iCal >= 0 && dados[iCal].Estribo && dados[iCal].Quantidade == 3, $"{nome}: horizontais do topo do cálice ({(iCal >= 0 ? dados[iCal].Quantidade : -1)})");
                else Checar(r.Barras.Any(b => b.Nome == "arranque"), $"{nome}: barras do arranque");
                tr.Commit();
            }
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                Checar(bt.Has(nome), $"{nome}: detalhamento criado");
                if (bt.Has(nome))
                {
                    var det = ServicoDetalhamento.Ler((BlockTableRecord)tr.GetObject(bt[nome], OpenMode.ForRead));
                    var om = Core.Motor.Entrada.OrigemDetalhamento.TentarLer(det?.Motor, out var erroOrigem);
                    Checar(om != null && om.Elemento?.Nome == v["Nome"].Trim(),
                        $"{nome}: origem do motor gravada no detalhamento ({erroOrigem ?? om?.Elemento?.Nome})");
                }
                tr.Commit();
            }
        }
        Gravar();
        Log.Info($"autoteste: ARMTESTEBLOCO fim ({_ok} ok, {_falhas} falha(s))");
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            try { db.SaveAs(Path.Combine(Path.GetDirectoryName(saida), "autoteste_bloco.dwg"), DwgVersion.Current); }
            catch (Exception ex) { Log.Erro("ARMTESTEBLOCO salvar", ex); }
            _filedia = CadApp.GetSystemVariable("FILEDIA");
            CadApp.SetSystemVariable("FILEDIA", 0);
            string N(double x) => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (nome, x0, y0, x1, y1) in janelas)
            {
                doc.SendStringToExecute($"_.ZOOM _W {N(x0)},{N(y0)} {N(x1)},{N(y1)}\n", true, false, true);
                string png = Path.Combine(Path.GetDirectoryName(saida), "autoteste_" + nome.Replace(' ', '_').ToLowerInvariant() + ".png");
                doc.SendStringToExecute($"_.PNGOUT {png}\n\n", true, false, true);
            }
            doc.SendStringToExecute($"FILEDIA {Convert.ToInt32(_filedia ?? 1)}\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);

    /// <summary>
    /// Viga pré-moldada (2026-11-07): desenha a V144 (dentes nas duas pontas) e uma viga de pontas retas, confere o
    /// detalhamento e grava um PNG de cada. Uso: tools\autoteste_autocad.ps1 -Comando ARMTESTEVIGA.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEVIGA")]
    public void Viga() => Comandos.Executar("ARMTESTEVIGA", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0;
        var t = new Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada();
        var v144 = new Core.Motor.ValoresTemplate(t.Parametros);
        v144["Nome"] = "V144"; v144["L"] = "308"; v144["CantE"] = "Sim"; v144["CantD"] = "Sim";
        var vReta = new Core.Motor.ValoresTemplate(t.Parametros);
        foreach (var (k, val) in new[] { ("Nome", "V149"), ("Quantidade", "17"), ("B", "40"), ("H", "95"), ("L", "1150"),
                     ("ExtE", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.Reta), ("ExtD", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.Reta),
                     ("FurosModo", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.FurosDigitados), ("FurosE", "2"), ("FurosD", "2"), ("FuroDiam", "40"), ("FuroDistE", "20"), ("FuroDistD", "20"),
                     // VP-3: protendida como a V148 da GRU 710 (11 ø15,2, isolamento em grupos)
                     ("Protendida", "Sim"), ("Longitudinais", "Superior|2|12.5|1|0|0||;Pele|3|10|1|0|0||"), ("Cordoalhas", "1|5|15.2|0|0|20.5;1|2|15.2|250|250|20.5;2|2|15.2|0|0|20.5;2|2|15.2|120|120|20.5;18|2|12.7|0|0|10") })
            vReta[k] = val;
        // VP-4 (2026-11-09): viga com aba — como a V121 do modelo real (abas dos dois lados rentes ao topo, fundo inclinado, passando
        // pelos dentes) e como a 19×65 (aba elevada de um lado só, o de trás da elevação)
        var vT = new Core.Motor.ValoresTemplate(t.Parametros);
        foreach (var (k, val) in new[] { ("Nome", "V121"), ("B", "30"), ("H", "70"), ("L", "457"), ("Aba", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.AbaDois),
                     ("AbaLargura", "15"), ("AbaAltura", "15"), ("AbaAlturaPonta", "12"), ("AbaBase", "55") })
            vT[k] = val;
        var vL = new Core.Motor.ValoresTemplate(t.Parametros);
        foreach (var (k, val) in new[] { ("Nome", "V4"), ("B", "19"), ("H", "70"), ("L", "295.5"), ("Aba", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.AbaEsq),
                     ("AbaLargura", "20"), ("AbaAltura", "15"), ("AbaAlturaPonta", "12"), ("AbaBase", "37.5") })
            vL[k] = val;
        // ressalto sobre a alma + aba no topo ("aba laje + aba superior" de um modelo real), com a ligação com a capa (2026-11-10)
        var vR = new Core.Motor.ValoresTemplate(t.Parametros);
        foreach (var (k, val) in new[] { ("Nome", "V119"), ("B", "30"), ("H", "50"), ("L", "457"), ("Aba", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.AbaEsq),
                     ("AbaLargura", "15"), ("AbaAltura", "15"), ("AbaAlturaPonta", "12"), ("AbaBase", "35"),
                     ("Ressalto", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.RessaltoDir), ("RessaltoLargura", "13"), ("RessaltoAltura", "27.5") })
            vR[k] = val;
        var casos = new[] { ("V144", v144, new Point3d(12000, -5000, 0)), ("V149", vReta, new Point3d(12000, -12000, 0)),
                            ("V121", vT, new Point3d(12000, -19000, 0)), ("V4", vL, new Point3d(12000, -26000, 0)), ("V119", vR, new Point3d(12000, -33000, 0)) };
        var janelas = new List<(string, double, double, double, double)>();
        foreach (var (nome, v, origem) in casos)
        {
            var r = t.Gerar(v, cfg);
            // a viga com aba sempre avisa da suspensão (e do içamento, com aba de um lado só): esses não contam
            // as verificações normativas ("Não atende (V3): …", "Conferir (G2): …") também saem como avisos e são esperadas
            // nestes casos de desenho; o teste confere só os avisos de leitura e de desenho do template
            var avisos = r.Avisos.Where(a => !a.StartsWith("Aba") && !a.StartsWith("Ressalto e ligação") &&
                                             !a.StartsWith("Não atende (") && !a.StartsWith("Conferir (")).ToList();
            Checar(avisos.Count == 0, $"{nome}: sem avisos de leitura ou desenho ({string.Join(" | ", avisos)})");
            if (v["Aba"] != Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.AbaSem)
            {
                Checar(r.Barras.Any(bb => bb.Nome == "abaestribo") && r.Barras.Any(bb => bb.Nome == "abalong"), $"{nome}: estribo e longitudinais da aba");
                Checar(r.Faixas.Count(f => f.Barra == "abaestribo") == 1 + r.Textos.Count(q => q.Texto.StartsWith("SEÇÃO") && q.Texto.EndsWith("ARMADURA")),
                    $"{nome}: faixa dos estribos da aba e uma indicação em cada seção de armadura");
            }
            var xs = r.Contornos.SelectMany(k => k.Vertices.Select(q => q.X)).Concat(r.Textos.Select(q => q.X)).ToList();
            var ys = r.Contornos.SelectMany(k => k.Vertices.Select(q => q.Y)).Concat(r.Textos.Select(q => q.Y)).ToList();
            janelas.Add((nome, origem.X + xs.Min() - 50, origem.Y + ys.Min() - 50, origem.X + xs.Max() + 450, origem.Y + ys.Max() + 50));
            // de perto: a coluna das seções (títulos "SEÇÃO …")
            var tArm = r.Textos.FirstOrDefault(q => q.Texto == "ARMADURAS EM ELEVAÇÃO");
            if (tArm != null)
            {
                double yMin = r.Barras.SelectMany(bb => bb.Vertices).Where(p => p.X < tArm.X + 2000).Select(p => p.Y).DefaultIfEmpty(tArm.Y - 300).Min();
                janelas.Add((nome + "_armaduras", origem.X + tArm.X - 40, origem.Y + yMin - 60, origem.X + tArm.X + 520, origem.Y + tArm.Y + 15));
            }
            var tCan = r.Textos.Where(q => q.Layer == "ARM-INSERTO").ToList();
            if (tCan.Count > 0)
                janelas.Add((nome + "_ponta", origem.X - 200, origem.Y + tCan.Min(q => q.Y) - 120, origem.X + 160, origem.Y + tCan.Max(q => q.Y) + 30));
            var tNom = r.Textos.FirstOrDefault(q => q.Texto.StartsWith("NOMENCLATURA E POSICIONAMENTO DAS CORDOALHAS"));
            if (tNom != null) janelas.Add((nome + "_nomenclatura", origem.X + tNom.X - 20, origem.Y + tNom.Y - 200, origem.X + tNom.X + 220, origem.Y + tNom.Y + 15));
            var tProt = r.Textos.FirstOrDefault(q => q.Texto.StartsWith("ARMADURAS DE PROTENSÃO"));
            if (tProt != null)
            {
                double yMin = r.Barras.Where(bb => bb.Nome.StartsWith("cord")).SelectMany(bb => bb.Vertices).Select(p => p.Y).DefaultIfEmpty(tProt.Y - 200).Min();
                janelas.Add((nome + "_protensao", origem.X + tProt.X - 20, origem.Y + yMin - 60, origem.X + tProt.X + 520, origem.Y + tProt.Y + 15));
            }
            if (r.ColunaDetalhes is { } colDet)
                janelas.Add((nome + "_detalhes", origem.X + colDet.X - 20, origem.Y + colDet.Y - 700, origem.X + colDet.X + 700, origem.Y + colDet.Y + 20));
            var tSec = r.Textos.Where(q => q.Texto.StartsWith("SEÇÃO")).ToList();
            if (tSec.Count > 0)
                janelas.Add((nome + "_secoes", origem.X + tSec.Min(q => q.X) - 20, origem.Y + tSec.Min(q => q.Y) - 160,
                             origem.X + tSec.Max(q => q.X) + 260, origem.Y + tSec.Max(q => q.Y) + 20));
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var ids = ComandosTemplate.Desenhar(tr, db, cfg, r, origem);
                Checar(ids.Count == r.Barras.Count, $"{nome}: {ids.Count} armaduras desenhadas ({r.Barras.Count} no template)");
                tr.Commit();
            }
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                Checar(bt.Has(nome), $"{nome}: detalhamento criado");
                foreach (var det in r.DetalhesBiblioteca) Checar(bt.Has("DET_" + det), $"{nome}: detalhe típico \"{det}\" inserido da biblioteca");
                tr.Commit();
            }
        }
        Gravar();
        Log.Info($"autoteste: ARMTESTEVIGA fim ({_ok} ok, {_falhas} falha(s))");
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            try { db.SaveAs(Path.Combine(Path.GetDirectoryName(saida), "autoteste_viga.dwg"), DwgVersion.Current); }
            catch (Exception ex) { Log.Erro("ARMTESTEVIGA salvar", ex); }
            _filedia = CadApp.GetSystemVariable("FILEDIA");
            CadApp.SetSystemVariable("FILEDIA", 0);
            string N(double x) => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (nome, x0, y0, x1, y1) in janelas)
            {
                doc.SendStringToExecute($"_.ZOOM _W {N(x0)},{N(y0)} {N(x1)},{N(y1)}\n", true, false, true);
                string png = Path.Combine(Path.GetDirectoryName(saida), "autoteste_viga_" + nome.ToLowerInvariant() + ".png");
                try { File.Delete(png); } catch (Exception ex) { Log.Erro("ARMTESTEVIGA png", ex); } // o PNGOUT não sobrescreve
                doc.SendStringToExecute($"_.PNGOUT {png}\n\n", true, false, true);
            }
            doc.SendStringToExecute($"FILEDIA {Convert.ToInt32(_filedia ?? 1)}\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);

    /// <summary>
    /// Análise da viga no CAD (D51, 25/11/2026): desenha a análise da V101 (19 × 150, dentes 75 × 25, aba de laje), edita células das
    /// tabelas como o engenheiro faria (CP da viga e αR esquerdo), recalcula pelo ARMVIGAANALISE e confere a leitura, o redesenho no
    /// mesmo lugar e o registro da viga no desenho. Uso: tools\autoteste_autocad.ps1 -Comando ARMTESTEANALISEVIGA.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEANALISEVIGA")]
    public void AnaliseViga() => Comandos.Executar("ARMTESTEANALISEVIGA", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0;
        var t = new Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada();
        var catAntes = Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.CatalogoDentes;
        var dentesUsuario = Plugin.Config.Dentes.ToList();   // o ARMVIGAANALISE grava o dente calculado no catálogo: devolver no fim
        try
        {
            var cat = catAntes.ToList();
            if (!cat.Any(d => d.Nome == "DG 75x25")) cat.Add(new Core.Elementos.Viga.PreMoldada.TipoDente { Nome = "DG 75x25", Altura = 75, Comprimento = 25 });
            Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.CatalogoDentes = cat;
            var v = new Core.Motor.ValoresTemplate(t.Parametros);
            foreach (var (k, val) in new[] { ("Nome", "V101"), ("B", "19"), ("H", "150"), ("L", "602"), ("Fck", "30"), ("ExtE", "DG 75x25"), ("ExtD", "DG 75x25"),
                         ("Aba", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.AbaEsq), ("AbaLargura", "20"), ("AbaAltura", "23.5"), ("AbaAlturaPonta", "15"), ("AbaBase", "106.5") })
                v[k] = val;
            var ent = new Core.Elementos.Viga.PreMoldada.Calculo.EntradaAnaliseViga
            {
                VigaCP = 9.9, LajePP = { Valor = 5, VaoInfluencia = 5 }, LajeCP = { Valor = 2, VaoInfluencia = 5 }, LajeSC = { Valor = 6, VaoInfluencia = 5 },
            };
            string id = "teste" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var origem = new Point3d(12000, -5000, 0);
            var ids = ComandosAnaliseViga.Desenhar(ed, db, cfg, id, v, ent, origem, 50);
            Checar(ids.Count > 50, $"análise desenhada: {ids.Count} entidades");
            int marcadas = ComandosAnaliseViga.Entidades(db, id).Count;
            Checar(marcadas > ids.Count + 1, $"todas as entidades marcadas com a id da análise (PCEB_ANALISE), mais o bloco da viga armada e a memória: {marcadas} > {ids.Count} + 1");
            int BlocosV101()
            {
                using var trb = db.TransactionManager.StartTransaction();
                var bt = (BlockTable)trb.GetObject(db.BlockTableId, OpenMode.ForRead);
                int n = 0;
                foreach (ObjectId bid in bt) { var b = (BlockTableRecord)trb.GetObject(bid, OpenMode.ForRead); if (b.Name.StartsWith("V101")) n++; }
                trb.Commit();
                return n;
            }
            Checar(BlocosV101() == 1, "viga armada desenhada como detalhamento \"V101\"");
            // ---- relação do aço da viga: exatamente uma, associada só a V101, no alto da coluna à direita dos cortes
            int Relacoes(string nome)
            {
                using var tr = db.TransactionManager.StartTransaction();
                int n = 0;
                foreach (var oid in Desenho.Entidades<Table>(db, tr))
                {
                    var tab = (Table)tr.GetObject(oid, OpenMode.ForRead);
                    if (ServicoRA.Opcoes(tab, cfg) is { } op && op.Blocos.Any(b => string.Equals(b, nome, StringComparison.OrdinalIgnoreCase))) n++;
                }
                tr.Commit();
                return n;
            }
            (ObjectId Id, Point3d Pos, double Fundo, double Direita, int PrimeiroN) Relacao(string nome)
            {
                using var tr = db.TransactionManager.StartTransaction();
                foreach (var oid in Desenho.Entidades<Table>(db, tr))
                {
                    var tab = (Table)tr.GetObject(oid, OpenMode.ForRead);
                    if (ServicoRA.Opcoes(tab, cfg) is not { } op || !op.Blocos.Any(b => string.Equals(b, nome, StringComparison.OrdinalIgnoreCase))) continue;
                    int.TryParse(tab.Rows.Count > 2 ? tab.Cells[2, 1].TextString : "", out int n);
                    double fundo = tab.Position.Y, direita = tab.Position.X;
                    try { var ext = tab.GeometricExtents; fundo = ext.MinPoint.Y; direita = ext.MaxPoint.X; } catch (Exception) { }
                    return (oid, tab.Position, fundo, direita, n);
                }
                tr.Commit();
                return (ObjectId.Null, Point3d.Origin, 0, 0, 0);
            }
            // Grupos lógicos marcados pelo núcleo no XData (D26): todas as linhas de nota, inclusive recuadas e "NOTES:".
            (double topo, double fundo, int n, double x, double direita)? Grupo(string nome)
            {
                using var tr = db.TransactionManager.StartTransaction();
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                if (!bt.Has("V101")) return null;
                var def = (BlockTableRecord)tr.GetObject(bt["V101"], OpenMode.ForRead);
                var brId = def.GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault(i => !i.IsErased);
                if (brId.IsNull) return null;
                var br = (BlockReference)tr.GetObject(brId, OpenMode.ForRead);
                double topo = double.MinValue, fundo = double.MaxValue, x = double.MaxValue, direita = double.MinValue;
                int n = 0;
                foreach (ObjectId oid in def)
                {
                    var e = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                    if (e == null || XDataCad.GrupoTemplate(e) != nome) continue;
                    var ext = e.GeometricExtents;
                    topo = Math.Max(topo, br.Position.Y + ext.MaxPoint.Y);
                    fundo = Math.Min(fundo, br.Position.Y + ext.MinPoint.Y);
                    x = Math.Min(x, br.Position.X + ext.MinPoint.X);
                    // tabela dentro da definição do bloco: a extensão não é confiável, a largura das colunas é
                    direita = Math.Max(direita, br.Position.X + (e is Table tg ? tg.Position.X + tg.Width : ext.MaxPoint.X));
                    n++;
                }
                tr.Commit();
                return n > 0 ? (topo, fundo, n, x, direita) : null;
            }
            double XMaxCortes()
            {
                using var tr = db.TransactionManager.StartTransaction();
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                if (!bt.Has("V101")) return double.MinValue;
                var def = (BlockTableRecord)tr.GetObject(bt["V101"], OpenMode.ForRead);
                var brId = def.GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault(i => !i.IsErased);
                if (brId.IsNull) return double.MinValue;
                double x = double.MinValue;
                foreach (ObjectId oid in def)
                {
                    var e = (Entity)tr.GetObject(oid, OpenMode.ForRead);
                    if (e.Layer != "ARM-CORTE") continue;
                    try { x = Math.Max(x, ((BlockReference)tr.GetObject(brId, OpenMode.ForRead)).Position.X + e.GeometricExtents.MaxPoint.X); } catch (Exception) { }
                }
                tr.Commit();
                return x;
            }
            double XMinDetalhes()
            {
                using var tr = db.TransactionManager.StartTransaction();
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                if (!bt.Has("V101")) return double.MaxValue;
                var def = (BlockTableRecord)tr.GetObject(bt["V101"], OpenMode.ForRead);
                var br = def.GetBlockReferenceIds(true, false).Cast<ObjectId>().Select(i => tr.GetObject(i, OpenMode.ForRead) as BlockReference)
                    .FirstOrDefault(b => b != null && !b.IsErased);
                double x = double.MaxValue;
                if (br != null)
                    foreach (ObjectId oid in def)
                    {
                        var e = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                        if (e == null || e.Layer != "ARM-DETALHE-TIPICO") continue;
                        try { x = Math.Min(x, br.Position.X + e.GeometricExtents.MinPoint.X); } catch (Exception) { }
                    }
                tr.Commit();
                return x;
            }
            double hAlvo = cfg.AlturaTexto(Desenho.CmPorUnidade(db, cfg), 50);
            var ra1 = Relacao("V101");
            var prod1 = Grupo(Core.Motor.ResultadoTemplate.GrupoProducao);
            var not1 = Grupo(Core.Motor.ResultadoTemplate.GrupoNotas);
            double xDet1 = XMinDetalhes();
            Checar(Relacoes("V101") == 1, "exatamente uma relação do aço associada ao detalhamento \"V101\"");
            Checar(ra1.Id != ObjectId.Null && ra1.Pos.X > XMaxCortes(), $"relação à direita dos cortes (x {ra1.Pos.X:0} > {XMaxCortes():0})");
            Checar(ra1.Id != ObjectId.Null && xDet1 < double.MaxValue && ra1.Pos.X < xDet1,
                $"relação à esquerda dos detalhes típicos (x {ra1.Pos.X:0} < {xDet1:0})");
            double borda1 = Math.Max(ra1.Direita, Math.Max(prod1.HasValue ? prod1.Value.direita : double.MinValue,
                not1.HasValue ? not1.Value.direita : double.MinValue));
            Checar(xDet1 < double.MaxValue && xDet1 >= borda1 + 4 * hAlvo,
                $"detalhes típicos à direita da relação/produção/notas (x {xDet1:0} ≥ borda {borda1:0} + 4h)");
            Checar(prod1.HasValue && prod1.Value.n > 0 && not1.HasValue && not1.Value.n >= 6,
                $"grupos do template marcados no desenho: produção ({prod1?.n}) e todas as notas ({not1?.n})");
            Checar(prod1.HasValue && ra1.Fundo > prod1.Value.topo &&
                Math.Abs((ra1.Fundo - prod1.Value.topo) - 2 * hAlvo) < hAlvo,
                $"resumo → produção com ~2 alturas de texto (fundo da relação {ra1.Fundo:0}, topo da produção {prod1?.topo:0}, h {hAlvo:0.##})");
            Checar(prod1.HasValue && not1.HasValue && prod1.Value.fundo > not1.Value.topo &&
                Math.Abs((prod1.Value.fundo - not1.Value.topo) - 2 * hAlvo) < hAlvo,
                $"produção → todas as notas com ~2 alturas de texto (fundo {prod1?.fundo:0}, topo {not1?.topo:0})");
            Checar(prod1.HasValue && not1.HasValue && prod1.Value.x > XMaxCortes() && not1.Value.x > XMaxCortes(),
                "coluna da produção e das notas à direita dos cortes");
            Checar(ra1.PrimeiroN > 0, $"relação numerada junto com as barras (primeiro N = {ra1.PrimeiroN})");
            // memória de cálculo abaixo da viga armada (pedido do usuário, 25/11/2026)
            double topoMem = double.MinValue, fundoViga = double.MaxValue;
            using (var trm = db.TransactionManager.StartTransaction())
            {
                foreach (var oid in ComandosAnaliseViga.Entidades(db, id))
                {
                    var e = (Entity)trm.GetObject(oid, OpenMode.ForRead);
                    try
                    {
                        if (e.Layer == "PCEB_MEMORIA") topoMem = Math.Max(topoMem, e.GeometricExtents.MaxPoint.Y);
                        else if (e is BlockReference) fundoViga = Math.Min(fundoViga, e.GeometricExtents.MinPoint.Y);
                    }
                    catch (Exception) { }
                }
                trm.Commit();
            }
            Checar(topoMem > double.MinValue && topoMem < fundoViga, $"memória de cálculo abaixo da viga armada (topo da memória {topoMem:0} < fundo da viga {fundoViga:0})");
            Checar(Plugin.Config.Dentes.Any(d => d.Nome.StartsWith("DG 75x25 – V101")), "dente calculado gravado no catálogo (ARMDENTES): " +
                string.Join(", ", Plugin.Config.Dentes.Where(d => d.Nome.Contains("V101")).Select(d => d.Nome)));
            var reg = ComandosAnaliseViga.LerRegistro(db, id);
            Checar(reg != null && reg.Value.Valores["Nome"] == "V101" && reg.Value.Valores["AbaBase"] == "106.5" && reg.Value.Origem.DistanceTo(origem) < 1e-6,
                "registro da viga no desenho (valores do template e origem)");

            // edita as tabelas como o engenheiro: CP,viga = 1500 (na unidade escrita na tabela) e αR esquerdo = 20 (%)
            string unCp = null;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (var oid in ids)
                    if (tr.GetObject(oid, OpenMode.ForWrite) is Table tab)
                    {
                        string tit = tab.Cells[0, 0].TextString;
                        for (int l = 1; l < tab.Rows.Count; l++)
                        {
                            string k = tab.Cells[l, 0].TextString;
                            if (tit == "CARGA DA VIGA" && k == "CP,viga") { tab.Cells[l, 1].TextString = "1500"; unCp = tab.Cells[l, 2].TextString; }
                            if (tit == "PARÂMETROS DA ANÁLISE" && k == Core.Elementos.Viga.PreMoldada.Calculo.TabelasAnaliseViga.PAlfaE) tab.Cells[l, 1].TextString = "20";
                        }
                    }
                tr.Commit();
            }
            Checar(unCp != null, $"tabela CARGA DA VIGA com a linha CP,viga (unidade \"{unCp}\")");
            ComandosAnaliseViga.Recalcular(ed, db, cfg, id);
            var novos = ComandosAnaliseViga.Entidades(db, id);
            Checar(novos.Count > 50 && !novos.Intersect(ids).Any(), $"recalculada: desenho refeito ({novos.Count} entidades novas, as antigas apagadas)");
            string cpLido = null, alfaLido = null, rsec = null;
            double yMin = double.MaxValue;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (var oid in novos)
                {
                    var e = (Entity)tr.GetObject(oid, OpenMode.ForRead);
                    try { yMin = Math.Min(yMin, e.GeometricExtents.MinPoint.Y); } catch (Exception) { }
                    if (e is Table tab)
                        for (int l = 1; l < tab.Rows.Count; l++)
                        {
                            string tit = tab.Cells[0, 0].TextString, k = tab.Cells[l, 0].TextString;
                            if (tit == "CARGA DA VIGA" && k == "CP,viga") cpLido = tab.Cells[l, 1].TextString;
                            if (tit == "PARÂMETROS DA ANÁLISE" && k == Core.Elementos.Viga.PreMoldada.Calculo.TabelasAnaliseViga.PAlfaE) alfaLido = tab.Cells[l, 1].TextString;
                            if (tit == "MODELOS (ENVOLTÓRIA)" && k.StartsWith("Semirr")) rsec = tab.Cells[l, 3].TextString;
                        }
                }
                tr.Commit();
            }
            Checar(cpLido == "1500", $"CP,viga lido da tabela e reescrito: {cpLido}");
            var ra2 = Relacao("V101");
            var prod2 = Grupo(Core.Motor.ResultadoTemplate.GrupoProducao);
            var not2 = Grupo(Core.Motor.ResultadoTemplate.GrupoNotas);
            double xDet2 = XMinDetalhes();
            Checar(Relacoes("V101") == 1, "depois do recálculo continua exatamente uma relação do aço associada a \"V101\"");
            Checar(ra2.Id != ObjectId.Null && ra2.Id != ra1.Id, "relação antiga apagada e refeita no recálculo");
            Checar(ra2.Id != ObjectId.Null && ra2.Pos.X > XMaxCortes() && xDet2 < double.MaxValue && ra2.Pos.X < xDet2,
                $"relação refeita entre os cortes e os detalhes típicos (x {ra2.Pos.X:0})");
            double borda2 = Math.Max(ra2.Direita, Math.Max(prod2.HasValue ? prod2.Value.direita : double.MinValue,
                not2.HasValue ? not2.Value.direita : double.MinValue));
            Checar(xDet2 < double.MaxValue && xDet2 >= borda2 + 4 * hAlvo,
                $"detalhes típicos refeitos à direita da relação/produção/notas (x {xDet2:0} ≥ borda {borda2:0} + 4h)");
            Checar(prod2.HasValue && not2.HasValue && ra2.Fundo > prod2.Value.topo && prod2.Value.fundo > not2.Value.topo,
                $"resumo → produção → todas as notas refeitos nessa ordem ({ra2.Fundo:0} > {prod2?.topo:0} > {not2?.topo:0})");
            Checar(not2.HasValue && not1.HasValue && not2.Value.n == not1.Value.n,
                $"todas as notas refeitas no grupo (inclusive recuadas e \"NOTES:\"): {not2?.n} texto(s)");
            Checar(ra2.PrimeiroN > 0, $"numeração da relação recalculada com as barras (primeiro N = {ra2.PrimeiroN})");
            Checar(alfaLido == "0,2", $"αR esquerdo digitado em % (20) virou 0,2: {alfaLido}");
            Checar(!string.IsNullOrEmpty(rsec), $"tabela dos modelos refeita (Rsec do semirrígido = {rsec})");
            var reg2 = ComandosAnaliseViga.LerRegistro(db, id);
            Checar(reg2 != null && reg2.Value.Origem.DistanceTo(origem) < 1e-6, "redesenhada no mesmo lugar (origem do registro)");
            Checar(BlocosV101() == 1, "viga armada refeita com o mesmo nome (a definição antiga saiu, sem \"V101 (2)\")");

            // ---- edição pela paleta "Viga" numa análise: H de 150 para 160 → tudo recalculado no lugar
            var vEd = ComandosAnaliseViga.LerRegistro(db, id).Value.Valores;
            vEd["H"] = "160";
            // antes, a viga é movida inteira (relato do usuário, 03/12/2026: ao atualizar ela voltava ao ponto da 1ª inserção)
            var mov = new Vector3d(500, -300, 0);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (var oid in ComandosAnaliseViga.Entidades(db, id)) ((Entity)tr.GetObject(oid, OpenMode.ForWrite)).TransformBy(Matrix3d.Displacement(mov));
                tr.Commit();
            }
            ComandosAnaliseViga.AtualizarViga(ed, db, cfg, id, ObjectId.Null, vEd);
            var origemMovida = origem + mov;
            var regMov = ComandosAnaliseViga.LerRegistro(db, id);
            var atual = ComandosAnaliseViga.OrigemAtual(db, ComandosAnaliseViga.Entidades(db, id));
            Checar(regMov != null && regMov.Value.Origem.DistanceTo(origemMovida) < 1e-6 && atual != null && atual.Value.DistanceTo(origemMovida) < 1e-6,
                $"paleta Viga: viga movida é refeita onde está (origem {regMov?.Origem}, bloco {atual}; esperado {origemMovida})");
            Checar(ComandosAnaliseViga.LerRegistro(db, id)?.Valores["H"] == "160", "paleta Viga: H = 160 gravado na análise");
            Checar(BlocosV101() == 1, "paleta Viga: viga armada refeita no lugar, sem bloco duplicado");
            Checar(Relacoes("V101") == 1, "paleta Viga: uma única relação do aço associada a \"V101\" após o recálculo");
            var ra3 = Relacao("V101");
            var prod3 = Grupo(Core.Motor.ResultadoTemplate.GrupoProducao);
            var not3 = Grupo(Core.Motor.ResultadoTemplate.GrupoNotas);
            double xDet3 = XMinDetalhes();
            double borda3 = Math.Max(ra3.Direita, Math.Max(prod3.HasValue ? prod3.Value.direita : double.MinValue,
                not3.HasValue ? not3.Value.direita : double.MinValue));
            Checar(xDet3 < double.MaxValue && xDet3 >= borda3 + 4 * hAlvo,
                $"paleta Viga: detalhes típicos à direita da relação/produção/notas (x {xDet3:0} ≥ borda {borda3:0} + 4h)");

            // ---- detalhamento desenhado como pelo ARMTEMPLATE (valores guardados no bloco) → análise a partir dele
            var vT = new Core.Motor.ValoresTemplate(t.Parametros);
            foreach (var (k, val) in new[] { ("Nome", "V202"), ("B", "20"), ("H", "60"), ("L", "500"), ("ExtE", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.Reta), ("ExtD", Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.Reta) })
                vT[k] = val;
            var resT = t.Gerar(vT, cfg);
            resT.PosicaoRA = null;
            using (var trT = db.TransactionManager.StartTransaction())
            {
                ComandosTemplate.Desenhar(trT, db, cfg, resT, new Point3d(12000, -15000, 0), atualizarRA: false, template: t, valores: vT);
                trT.Commit();
            }
            ObjectId brT = ObjectId.Null;
            using (var trT = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)trT.GetObject(db.BlockTableId, OpenMode.ForRead);
                if (bt.Has(resT.Detalhamento))
                    brT = ((BlockTableRecord)trT.GetObject(bt[resT.Detalhamento], OpenMode.ForRead)).GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault(i => !i.IsErased);
                trT.Commit();
            }
            var lidos = brT.IsNull ? null : ComandosAnaliseViga.ValoresDoDetalhamento(db, brT, out _);
            Checar(lidos != null && lidos["Nome"] == "V202" && lidos["H"] == "60", "valores da viga guardados no bloco do detalhamento e lidos de volta");
            // edição de um detalhamento solto (sem análise): redesenhado no lugar com a seção nova
            if (lidos != null)
            {
                lidos["H"] = "65";
                ComandosAnaliseViga.AtualizarViga(ed, db, cfg, null, brT, lidos);
                ObjectId brT2 = ObjectId.Null;
                using (var trT = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)trT.GetObject(db.BlockTableId, OpenMode.ForRead);
                    if (bt.Has("V202")) brT2 = ((BlockTableRecord)trT.GetObject(bt["V202"], OpenMode.ForRead)).GetBlockReferenceIds(true, false).Cast<ObjectId>().FirstOrDefault(i => !i.IsErased);
                    trT.Commit();
                }
                var lidos2 = brT2.IsNull ? null : ComandosAnaliseViga.ValoresDoDetalhamento(db, brT2, out _);
                Checar(lidos2 != null && lidos2["H"] == "65", "paleta Viga num detalhamento solto: redesenhado com H = 65 (mesmo nome, V202)");
                // análise a partir do detalhamento
                if (!brT2.IsNull)
                {
                    string idT = ComandosAnaliseViga.AnalisarDetalhamento(ed, db, cfg, brT2, lidos2);
                    Checar(brT2.IsErased && ComandosAnaliseViga.Entidades(db, idT).Count > 100 && ComandosAnaliseViga.LerRegistro(db, idT)?.Valores["H"] == "65",
                        "análise a partir do detalhamento: o bloco sai, a análise e a viga armada entram com os valores dele");
                }
            }
            // sem extensão válida (nada desenhado) o ZOOM _W ficaria esperando: vai para a extensão do desenho
            doc.SendStringToExecute("_.ZOOM _E\n", true, false, true);
        }
        catch (Exception ex) { Checar(false, "exceção: " + ex); }
        finally
        {
            Plugin.Config.Dentes = dentesUsuario;
            Plugin.SalvarConfig();
            Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.CatalogoDentes = catAntes;
        }
        Gravar();
        Log.Info($"autoteste: ARMTESTEANALISEVIGA fim ({_ok} ok, {_falhas} falha(s))");
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            try { db.SaveAs(Path.Combine(Path.GetDirectoryName(saida), "autoteste_analise_viga.dwg"), DwgVersion.Current); }
            catch (Exception ex) { Log.Erro("ARMTESTEANALISEVIGA salvar", ex); }
            _filedia = CadApp.GetSystemVariable("FILEDIA");
            CadApp.SetSystemVariable("FILEDIA", 0);
            string png = Path.Combine(Path.GetDirectoryName(saida), "autoteste_analise_viga.png");
            try { File.Delete(png); } catch (Exception ex) { Log.Erro("ARMTESTEANALISEVIGA png", ex); }
            doc.SendStringToExecute($"_.PNGOUT {png}\n\n", true, false, true);
            doc.SendStringToExecute($"FILEDIA {Convert.ToInt32(_filedia ?? 1)}\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);

    /// <summary>
    /// Peças do Revit (2026-11-09): importa um levantamento (ARM_PECAS_ENTRADA = .json exportado pelo DEB.Revit; sem ele, pilares e vigas de
    /// exemplo) e confere um detalhamento por grupo, lado a lado, com as repetições = peças do grupo.
    /// Uso: script NETLOAD + ARMTESTEPECAS numa instância nova, com ARM_AUTOTESTE_SAIDA.
    /// </summary>
    /// <summary>
    /// Unidades (2026-11-10, pedido do usuário): o desenho em METROS e as medidas escritas em MILÍMETROS. Desenha uma barra em L de
    /// 1,50 m + 0,40 m (unidades do CAD = m), confere as cotas ("1500", "400"), o C= e o c/ da descrição em mm, a altura do texto em m e a
    /// relação do aço em mm; depois volta a apresentação para cm e confere "150". Desfaz as unidades no fim (o desenho é de teste).
    /// Uso: tools\autoteste_autocad.ps1 -Comando ARMTESTEUNIDADES.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEUNIDADES")]
    public void Unidades() => Comandos.Executar("ARMTESTEUNIDADES", (doc, ed, db, cfg0) =>
    {
        Rel.Clear(); _ok = _falhas = 0;
        ComandosUnidades.Aplicar(db, Core.Configuracao.UnidadeDesenho.Metro, Core.Configuracao.UnidadeApresentacao.Milimetro);
        var cfg = ConfigDesenho.Obter(db);
        Checar(cfg.UnidadeDesenho == Core.Configuracao.UnidadeDesenho.Metro && cfg.UnidadeApresentacao == Core.Configuracao.UnidadeApresentacao.Milimetro
               && Desenho.CmPorUnidade(db, cfg) == 100, "unidades: o desenho em metro e as medidas em milímetro (1 unidade = 100 cm)");
        Checar(Plugin.Config.UnidadeDesenho != Core.Configuracao.UnidadeDesenho.Metro || Plugin.Config.UnidadeApresentacao != Core.Configuracao.UnidadeApresentacao.Milimetro,
               "unidades: gravadas só no desenho (a configuração do usuário não mudou)");
        Polyline pl;
        using (Sincronizador.Suspender(doc))
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            pl = new Polyline();
            pl.SetDatabaseDefaults(db);
            pl.AddVertexAt(0, new Point2d(120, -50), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(121.5, -50), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(121.5, -49.6), 0, 0, 0);
            esp.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            Comandos.CriarBarra(tr, pl, cfg, estribo: false);   // devolve se virou estribo (aqui, não)
            Checar(XDataCad.LerBarra(pl) != null, "unidades: polilinha de 1,5 m + 0,4 m convertida em barra");
            var d = XDataCad.LerBarra(pl);
            d.Espacamento = 15;
            pl.UpgradeOpen();
            XDataCad.Gravar(pl, d);
            Relacao.ServicoRA.Atualizar(db, tr, cfg);
            d = XDataCad.LerBarra(pl);
            var cotas = d.Segmentos.Select(sg => XDataCad.IdDoHandle(db, sg.HandleCota)).Where(id => !id.IsNull)
                .Select(id => (tr.GetObject(id, OpenMode.ForRead) as DBText)?.TextString ?? "").ToList();
            var idDesc = XDataCad.IdDoHandle(db, d.HandleDescricao);
            var desc = idDesc.IsNull ? null : tr.GetObject(idDesc, OpenMode.ForRead) as Entity;
            string txt = desc is MText m ? m.Contents : desc is DBText t0 ? t0.TextString : "";
            double hTxt = desc is MText m2 ? m2.TextHeight : desc is DBText t1 ? t1.Height : 0;
            Rel.AppendLine("        cotas: " + string.Join(" | ", cotas) + "   descrição: " + txt + FormattableString.Invariant($"   altura do texto: {hTxt:0.###}"));
            Checar(cotas.Contains("1500") && cotas.Contains("400"), "unidades: cotas dos segmentos em mm (1500, 400)");
            Checar(txt.Contains("C=") && !txt.Contains("C=190") && System.Text.RegularExpressions.Regex.IsMatch(txt, @"C=1[89]\d0"), "unidades: C= em mm (cerca de 1900)");
            Checar(!txt.Contains("c/") || txt.Contains("c/150"), "unidades: espaçamento em mm (c/150)");
            Checar(hTxt > 0 && hTxt < 0.1, "unidades: altura do texto na unidade do desenho (metro: centímetros viram centésimos)");
            var idTab = Relacao.ServicoRA.Inserir(db, tr, new Point3d(120, -52, 0), cfg, Core.RelacaoAco.OpcoesTabelaRA.Padrao(cfg));
            var tab = (Table)tr.GetObject(idTab, OpenMode.ForRead);
            bool mm = false;
            for (int c = 0; c < tab.Columns.Count; c++) if ((tab.Cells[1, c].TextString ?? "").Contains("(mm)") && (tab.Cells[1, c].TextString ?? "").StartsWith("UNIT")) mm = true;
            Checar(mm, "unidades: relação do aço com UNIT (mm)");
            tr.Commit();
        }
        // template desenhado no desenho em metros: as cotas do CAD medem em m e escrevem em mm (DIMLFAC = 1000)
        {
            var t = new Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada();
            var v = new Core.Motor.ValoresTemplate(t.Parametros);
            v["Nome"] = "VUN"; v["L"] = "308";
            var r = t.Gerar(v, cfg);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                ComandosTemplate.Desenhar(tr, db, cfg, r, new Point3d(130, -60, 0));
                tr.Commit();
            }
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var btr = bt.Has("VUN") ? (BlockTableRecord)tr.GetObject(bt["VUN"], OpenMode.ForRead) : null;
                var dims = btr == null ? new List<RotatedDimension>() : btr.Cast<ObjectId>().Select(id => tr.GetObject(id, OpenMode.ForRead) as RotatedDimension).Where(x => x != null).ToList();
                var total = dims.FirstOrDefault(x => Math.Abs(x.XLine1Point.DistanceTo(x.XLine2Point) - 3.08) < 1e-6);   // a cota do comprimento (o Measurement já vem com o DIMLFAC)
                var est = total == null ? null : (DimStyleTableRecord)tr.GetObject(total.DimensionStyle, OpenMode.ForRead);
                Rel.AppendLine(FormattableString.Invariant($"        template em metros: {dims.Count} cotas; a de 3,08 m com o estilo {est?.Name} (DIMLFAC {est?.Dimlfac}, DIMDEC {est?.Dimdec}), valor escrito {total?.Measurement}"));
                Checar(est != null && Math.Abs(est.Dimlfac - 1000) < 1e-9 && est.Dimdec == 0 && Math.Abs(total.Measurement - 3080) < 0.5, "unidades: cotas do template medem em metro e escrevem em milímetro (3,08 m → 3080)");
                tr.Commit();
            }
        }
        // a mesma barra com as medidas em cm
        ComandosUnidades.Aplicar(db, Core.Configuracao.UnidadeDesenho.Metro, Core.Configuracao.UnidadeApresentacao.Centimetro);
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var d = XDataCad.LerBarra((Polyline)tr.GetObject(pl.ObjectId, OpenMode.ForRead));
            var cotas = d.Segmentos.Select(sg => XDataCad.IdDoHandle(db, sg.HandleCota)).Where(id => !id.IsNull)
                .Select(id => (tr.GetObject(id, OpenMode.ForRead) as DBText)?.TextString ?? "").ToList();
            Checar(cotas.Contains("150") && cotas.Contains("40"), "unidades: as mesmas cotas em cm (150, 40) depois de trocar a apresentação");
            tr.Commit();
        }
        Gravar();
        Log.Info($"autoteste: ARMTESTEUNIDADES fim ({_ok} ok, {_falhas} falha(s))");
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            try { db.SaveAs(Path.Combine(Path.GetDirectoryName(saida), "autoteste_unidades.dwg"), DwgVersion.Current); }
            catch (Exception ex) { Log.Erro("ARMTESTEUNIDADES salvar", ex); }
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTEPECAS")]
    public void Pecas() => Comandos.Executar("ARMTESTEPECAS", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0;
        var entrada = Environment.GetEnvironmentVariable("ARM_PECAS_ENTRADA");
        Core.Intercambio.ArquivoPecas arq;
        if (!string.IsNullOrEmpty(entrada)) arq = Core.Intercambio.ArquivoPecas.Ler(entrada);
        else
        {
            Core.Intercambio.ConsoloPeca C(int face, double ini, double fim, double topo, double h, double a, double h1) =>
                new Core.Intercambio.ConsoloPeca { Face = face, Inicio = ini, Fim = fim, Base = topo - h, Topo = topo, Balanco = a, AlturaPonta = h1 };
            arq = new Core.Intercambio.ArquivoPecas
            {
                Origem = "exemplo do autoteste", Data = "2026-11-09T00:00:00",
                Pilares =
                {
                    new Core.Intercambio.PilarPeca
                    {
                        Marca = "PX1", B = 50, H = 50, L = 1390.5, CotaBase = -2.9, Embutimento = 100,
                        Elementos = { new Core.Intercambio.ElementoPeca { Id = "1", Marca = "P61" }, new Core.Intercambio.ElementoPeca { Id = "2", Marca = "P62", Giro = 180 } },
                        Niveis = new List<Core.Intercambio.NivelPeca> { new Core.Intercambio.NivelPeca { Nome = "TÉRREO", Cota = 0 } },
                        Consolos = { C(1, 5, 45, 592.5, 23.5, 25, 23.5), C(3, 5, 45, 592.5, 23.5, 25, 23.5) },
                    },
                    new Core.Intercambio.PilarPeca
                    {
                        Marca = "PX2", B = 70, H = 50, L = 900, CotaBase = -1,
                        Elementos = { new Core.Intercambio.ElementoPeca { Id = "3" }, new Core.Intercambio.ElementoPeca { Id = "4" }, new Core.Intercambio.ElementoPeca { Id = "5" } },
                        Consolos = { C(2, 10, 50, 400, 33.5, 25, 23.5) },
                    },
                    new Core.Intercambio.PilarPeca
                    {
                        Marca = "PX3", B = 40, H = 40, L = 600, Elementos = { new Core.Intercambio.ElementoPeca { Id = "6" } },
                        Consolos = { C(4, 0, 40, 300, 40, 35, 40) },   // fora do catálogo: criado na importação, com aviso
                    },
                },
                Vigas =
                {
                    new Core.Intercambio.VigaPeca
                    {
                        Marca = "VX1", B = 20, H = 75, L = 466, DenteE = new Core.Intercambio.DentePeca { Altura = 45, Comprimento = 25 },
                        Elementos = { new Core.Intercambio.ElementoPeca { Id = "7" }, new Core.Intercambio.ElementoPeca { Id = "8", Giro = 180 } },
                    },
                    new Core.Intercambio.VigaPeca { Marca = "VX2", B = 40, H = 50, L = 600, Elementos = { new Core.Intercambio.ElementoPeca { Id = "9" } } },
                    new Core.Intercambio.VigaPeca   // dente fora do catálogo: criado na importação, com aviso
                    {
                        Marca = "VX3", B = 20, H = 50, L = 600, DenteD = new Core.Intercambio.DentePeca { Altura = 30, Comprimento = 20 },
                        Elementos = { new Core.Intercambio.ElementoPeca { Id = "10" } },
                    },
                },
            };
        }

        var origem = new Point3d(12000, -20000, 0);
        // a importação acrescenta aos catálogos do usuário o que falta: o teste devolve os catálogos como estavam (nada é gravado)
        var dentesAntes = Plugin.Config.Dentes.ToList();
        var consolosAntes = Plugin.Config.Consolos.ToList();
        ComandosPecas.Relatorio rel, rel2 = null, rel3 = null;
        int blocosDepois1 = 0, blocosDepois2 = 0, blocosDepois3 = 0;
        string mudada = null;
        int Blocos() { using var t0 = db.TransactionManager.StartTransaction(); int n = ServicoDetalhamento.Todos(db, t0).Count; t0.Commit(); return n; }
        try
        {
            rel = ComandosPecas.Importar(db, cfg, arq, origem);
            blocosDepois1 = Blocos();
            // reimportação (2026-11-10): de novo sem mudar nada = nada é redesenhado
            rel2 = ComandosPecas.Importar(db, cfg, arq, new Point3d(origem.X, origem.Y - 30000, 0));
            blocosDepois2 = Blocos();
            // uma viga muda no modelo (10 cm mais comprida) e o usuário manda substituir: o mesmo nome, no mesmo lugar
            var vm = arq.Vigas.LastOrDefault(v => rel.Grupos.Any(g => g.Marca == v.Marca && g.Detalhamento != null));
            if (vm != null)
            {
                mudada = vm.Marca;
                vm.L += 10;
                if (vm.Aba != null && vm.Aba.Fim > vm.L - 11) vm.Aba.Fim += 10;
                rel3 = ComandosPecas.Importar(db, cfg, arq, new Point3d(origem.X, origem.Y - 60000, 0), m => true);
                blocosDepois3 = Blocos();
                vm.L -= 10;
                if (vm.Aba != null && vm.Aba.Fim > vm.L + 9) vm.Aba.Fim -= 10;
            }
        }
        finally
        {
            Plugin.Config.Dentes = dentesAntes;
            Plugin.Config.Consolos = consolosAntes;
            Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.CatalogoDentes = Plugin.Config.Dentes;
            Core.Elementos.Pilar.PreMoldado.TemplatePilarPreMoldado.Catalogo = Plugin.Config.Consolos;
        }
        foreach (var l in rel.Linhas) Rel.AppendLine("        " + l);
        foreach (var a in rel.Avisos) Rel.AppendLine("        aviso: " + a);
        int nPilares = arq.Pilares.Count;
        var quantidades = arq.Pilares.Select(p => (p.Marca, p.Quantidade)).Concat(arq.Vigas.Select(v => (v.Marca, v.Quantidade))).ToList();
        Checar(rel.Grupos.Count == quantidades.Count, $"peças: um resultado por grupo ({rel.Grupos.Count} de {quantidades.Count})");
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            for (int i = 0; i < rel.Grupos.Count && i < quantidades.Count; i++)
            {
                var nome = rel.Grupos[i].Detalhamento;
                if (nome == null) { Rel.AppendLine($"        {rel.Grupos[i].Marca}: não gerado"); continue; }
                if (!bt.Has(nome)) { Checar(false, $"peças: detalhamento de {rel.Grupos[i].Marca} no desenho"); continue; }
                var det = ServicoDetalhamento.Ler((BlockTableRecord)tr.GetObject(bt[nome], OpenMode.ForRead));
                Checar(det != null && det.Repeticoes == quantidades[i].Quantidade,
                    $"peças: {nome} com {det?.Repeticoes} repetição(ões) = peças do grupo ({quantidades[i].Quantidade})");
            }
            tr.Commit();
        }
        int gerados = rel.Grupos.Count(g => g.Detalhamento != null);
        Checar(rel2 != null && rel2.Mantidos.Count == gerados && blocosDepois2 == blocosDepois1,
            $"peças: importar de novo sem mudança não redesenha nada ({rel2?.Mantidos.Count} de {gerados} mantidos; {blocosDepois1} → {blocosDepois2} detalhamentos)");
        if (mudada != null)
        {
            Checar(rel3 != null && rel3.Substituidos.Count == 1 && rel3.Substituidos[0] == mudada && rel3.Mantidos.Count == gerados - 1 && blocosDepois3 == blocosDepois1,
                $"peças: {mudada} mudou no modelo e foi substituída no lugar, as outras ficaram ({rel3?.Mantidos.Count} mantidas; {blocosDepois3} detalhamentos)");
            using var tr3 = db.TransactionManager.StartTransaction();
            var bt3 = (BlockTable)tr3.GetObject(db.BlockTableId, OpenMode.ForRead);
            string nb = ComandosTemplate.NomeDeBloco(mudada);
            Checar(bt3.Has(nb) && !bt3.Has(nb + " (2)"), $"peças: {mudada} continua com o mesmo nome, sem \"(2)\"");
            if (bt3.Has(nb))
            {
                var b3 = (BlockTableRecord)tr3.GetObject(bt3[nb], OpenMode.ForRead);
                Checar(ServicoDetalhamento.Insercoes(tr3, b3) == 1, $"peças: {mudada} com uma inserção só depois de substituir");
                var reg0 = rel.Grupos.First(g => g.Marca == mudada).Regiao;
                var reg3 = rel3.Grupos.First(g => g.Marca == mudada).Regiao;
                Checar(reg0.HasValue && reg3.HasValue && Math.Abs(reg0.Value.MinPoint.X - reg3.Value.MinPoint.X) < 60 && Math.Abs(reg0.Value.MaxPoint.Y - reg3.Value.MaxPoint.Y) < 60,
                    $"peças: {mudada} nova no lugar da antiga (canto superior esquerdo a menos de 60 cm)");
            }
            tr3.Commit();
        }
        bool LadoALado(IEnumerable<Extents3d> r) { var l = r.ToList(); return l.Zip(l.Skip(1), (a, b) => a.MaxPoint.X < b.MinPoint.X).All(x => x); }
        var regPil = rel.Grupos.Take(nPilares).Where(g => g.Regiao.HasValue).Select(g => g.Regiao.Value).ToList();
        var regVig = rel.Grupos.Skip(nPilares).Where(g => g.Regiao.HasValue).Select(g => g.Regiao.Value).ToList();
        var regs = regPil.Concat(regVig).ToList();
        Checar(LadoALado(regPil) && LadoALado(regVig), "peças: pilares lado a lado e vigas lado a lado, sem sobreposição");
        if (regPil.Count > 0 && regVig.Count > 0)
            Checar(regVig.Max(e => e.MaxPoint.Y) < regPil.Min(e => e.MinPoint.Y), "peças: fila das vigas abaixo da fila dos pilares");
        if (string.IsNullOrEmpty(entrada))
        {
            Checar(rel.Grupos.Count(g => g.Detalhamento != null) == 6, $"peças: 3 pilares e 3 vigas gerados ({rel.Grupos.Count(g => g.Detalhamento != null)})");
            Checar(rel.Avisos.Any(a => a.Contains("CS 40x40x35") && a.Contains("ARMCONSOLOS")), "peças: consolo fora do catálogo criado com aviso (PX3: CS 40x40x35)");
            Checar(rel.Avisos.Any(a => a.Contains("DG 30x20") && a.Contains("ARMDENTES")), "peças: dente fora do catálogo criado com aviso e VX3 gerada (DG 30x20)");
            Checar(rel.CatalogosAlterados && Plugin.Config.Dentes.All(t => t.Nome != "DG 30x20"), "peças: catálogos do usuário devolvidos depois do teste");
            // detalhes típicos da biblioteca de DWGs dependem do computador: não contam; nem o aviso do embutimento da alça, que
            // depende do valor salvo pelo usuário no template (D30: limitado por dentro das longitudinais)
            Checar(!rel.Avisos.Where(a => !a.Contains("não está na biblioteca") &&!a.Contains("Alça: embutimento")).Any(a => a.Contains("PX1") || a.Contains("PX2") || a.Contains("VX1") || a.Contains("VX2")),
                "peças: PX1 (duplo), PX2 (trapezoidal), VX1 (dente) e VX2 (reta) sem avisos");
        }

        // relação do aço do desenho inteiro com a coluna do detalhamento (pedido do usuário, 2026-11-10): o nome só na linha do N1
        // de cada detalhamento, as de baixo em branco e mescladas até o próximo
        Extents3d? regTabela = null;
        Checar(new Core.Configuracao.ConfiguracaoArmadura().ColunaElementoPadrao == Core.RelacaoAco.ColunaElemento.Nunca, "RA: tabela nova nasce com a coluna do detalhamento em \"Nunca\"");
        if (regs.Count > 0)
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var opRa = Core.RelacaoAco.OpcoesTabelaRA.Padrao(cfg);
                opRa.ColunaElemento = Core.RelacaoAco.ColunaElemento.Sempre;
                opRa.Apresentacao = Core.RelacaoAco.ApresentacaoRA.SomenteTabela;
                var pt = new Point3d(regs.Min(e => e.MinPoint.X), regs.Min(e => e.MinPoint.Y) - 1500, 0);
                var idTab = Relacao.ServicoRA.Inserir(db, tr, pt, cfg, opRa);
                var tab = (Table)tr.GetObject(idTab, OpenMode.ForRead);
                var col0 = Enumerable.Range(2, Math.Max(0, tab.Rows.Count - 2)).Select(i => tab.Cells[i, 0].TextString ?? "").ToList();
                var nomes = col0.Where(x => x.Length > 0).ToList();
                Rel.AppendLine("        RA com a coluna: " + string.Join(" | ", col0.Take(14).Select(x => x.Length == 0 ? "·" : x)));
                Checar(col0.Count > 0 && col0[0].Length > 0 && nomes.Distinct().Count() == nomes.Count && col0.Any(x => x.Length == 0),
                    $"RA: nome do detalhamento só na 1ª linha de cada um ({nomes.Count} nomes em {col0.Count} linhas), as outras em branco");
                try { regTabela = tab.GeometricExtents; } catch { }
                tr.Commit();
            }

        Gravar();
        Log.Info($"autoteste: ARMTESTEPECAS fim ({_ok} ok, {_falhas} falha(s))");
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            try { db.SaveAs(Path.Combine(Path.GetDirectoryName(saida), "autoteste_pecas.dwg"), DwgVersion.Current); }
            catch (Exception ex) { Log.Erro("ARMTESTEPECAS salvar", ex); }
            _filedia = CadApp.GetSystemVariable("FILEDIA");
            CadApp.SetSystemVariable("FILEDIA", 0);
            string N(double x) => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            if (regs.Count > 0)
            {
                double x0 = regs.Min(e => e.MinPoint.X), y0 = regs.Min(e => e.MinPoint.Y), x1 = regs.Max(e => e.MaxPoint.X), y1 = regs.Max(e => e.MaxPoint.Y);
                doc.SendStringToExecute($"_.ZOOM _W {N(x0)},{N(y0)} {N(x1)},{N(y1)}\n", true, false, true);
                string png = Path.Combine(Path.GetDirectoryName(saida), "autoteste_pecas.png");
                try { File.Delete(png); } catch (Exception ex) { Log.Erro("ARMTESTEPECAS png", ex); }
                doc.SendStringToExecute($"_.PNGOUT {png}\n\n", true, false, true);
            }
            if (regTabela is { } rt)
            {
                double w = rt.MaxPoint.X - rt.MinPoint.X;
                doc.SendStringToExecute($"_.ZOOM _W {N(rt.MinPoint.X - 20)},{N(rt.MaxPoint.Y - 0.55 * w)} {N(rt.MaxPoint.X + 20)},{N(rt.MaxPoint.Y + 20)}\n", true, false, true);
                string png2 = Path.Combine(Path.GetDirectoryName(saida), "autoteste_pecas_relacao.png");
                try { File.Delete(png2); } catch (Exception ex) { Log.Erro("ARMTESTEPECAS png", ex); }
                doc.SendStringToExecute($"_.PNGOUT {png2}\n\n", true, false, true);
            }
            doc.SendStringToExecute($"FILEDIA {Convert.ToInt32(_filedia ?? 1)}\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);

    /// <summary>
    /// ARMTESTEAFAST: afastamento inicial/final da faixa (2026-11-20). A cota mede a peça inteira (100 cm) e as barras do
    /// corte ficam entre os afastamentos (10 e 10, c/20 = 5 barras em 10, 30, 50, 70, 90); sem afastamento, 6 barras.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEAFAST")]
    public void Afastamento() => Comandos.Executar("ARMTESTEAFAST", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0; H.Clear(); Antes.Clear();
        double cpu = Desenho.CmPorUnidade(db, cfg);
        double x0 = 12000, l = 100 / cpu;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            Polyline Barra(string nome, double y)
            {
                var pl = new Polyline();
                pl.SetDatabaseDefaults(db);
                pl.AddVertexAt(0, new Point2d(x0, y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(x0 + 300 / cpu, y), 0, 0, 0);
                esp.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = 8, Aco = "CA-50", Quantidade = 1, Escala = 25 }, cfg);
                H[nome] = XDataCad.Hex(pl.ObjectId);
                return pl;
            }
            ObjectId Faixa(Polyline bar, double y, double ini, double fim) => ServicoFaixa.Criar(tr, bar,
                new DadosFaixa { Tipo = TipoFaixa.CorteCotaOrtogonal, Espacamento = 20, Escala = 25, AfastamentoInicial = ini, AfastamentoFinal = fim,
                                 P1X = x0, P1Y = y, P2X = x0 + l, P2Y = y },
                new Point3d(x0 + l / 2, y - 30 / cpu, 0), cfg);
            H["F1"] = XDataCad.Hex(Faixa(Barra("A", -5000), -5100 , 10, 10));
            H["F2"] = XDataCad.Hex(Faixa(Barra("B", -5400), -5500, 0, 0));
            H["F3"] = XDataCad.Hex(Faixa(Barra("C", -5800), -5900, 10, 0));
            tr.Commit();
        }
        using (var tr = db.TransactionManager.StartTransaction())
        {
            void Conferir(string nf, string nb, double ini, double fim, int nPiso)
            {
                var ent = (Entity)tr.GetObject(Id(db, H[nf]), OpenMode.ForRead);
                var f = ServicoFaixa.Ler(ent);
                int esperado = CalculoFaixa.QuantidadeEntre(100, 20, ini, fim, cfg.ModoQuantidadeFaixa);
                var xs = f.Partes.Select(h => Ent<Entity>(tr, db, h)).Where(e => e is Circle || e is Polyline)
                    .Select(e => { var ex = e.GeometricExtents; return ((ex.MinPoint.X + ex.MaxPoint.X) / 2 - x0) * cpu; })
                    .OrderBy(v => v).ToList();
                string lista = string.Join(" ", xs.Select(v => v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
                Checar(f.Quantidade == esperado && (cfg.ModoQuantidadeFaixa != ModoQuantidadeFaixa.PisoMaisUm || esperado == nPiso),
                    $"{nf} (afast. {ini}/{fim}): quantidade {f.Quantidade} (esperado {esperado})");
                Checar(xs.Count == f.Quantidade && xs.Count > 1 && Math.Abs(xs[0] - ini) < 1e-6 && Math.Abs(xs[1] - xs[0] - 20) < 1e-6
                       && xs[xs.Count - 1] <= 100 - fim + 1e-6, $"{nf}: barras do corte em {lista}");
                var dim = ent as Dimension;
                string td = dim == null ? "" : ServicoFaixa.TextoDaFaixa(tr, dim) ?? "";
                Checar(dim != null && Math.Abs(dim.Measurement * cpu - 100) < 1e-6 && td.StartsWith(f.Quantidade + " N"),
                    $"{nf}: a cota mede a peça inteira ({dim?.Measurement * cpu:0.#} cm) e o texto é \"{td}\"");
                var b = XDataCad.LerBarra(tr.GetObject(Id(db, H[nb]), OpenMode.ForRead));
                Checar(b.Quantidade == f.Quantidade, $"{nf}: a barra soma a faixa ({b.Quantidade})");
            }
            Conferir("F1", "A", 10, 10, 5);
            Conferir("F2", "B", 0, 0, 6);
            Conferir("F3", "C", 10, 0, 5);
            tr.Commit();
        }
        Gravar();
    }, suspender: false);

    /// <summary>
    /// ARMTESTEINDIC: lado do texto da indicação (2026-11-20). ARMINDICACAO digitado como o usuário: referência à direita do
    /// ponto do texto = o texto termina no ponto (fica à esquerda); referência à esquerda = começa no ponto. ARMTESTEINDIC2 confere.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEINDIC")]
    public void Indic() => Comandos.Executar("ARMTESTEINDIC", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0; H.Clear(); Antes.Clear();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var pl = new Polyline();
            pl.SetDatabaseDefaults(db);
            pl.AddVertexAt(0, new Point2d(12000, -5000), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(12300, -5000), 0, 0, 0);
            esp.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = 8, Aco = "CA-50", Quantidade = 3, Escala = 25 }, cfg);
            H["A"] = XDataCad.Hex(pl.ObjectId);
            tr.Commit();
        }
        string sel = $"(sssetfirst nil (ssadd (handent \"{H["A"]}\")))\n";
        // texto à esquerda/acima, à esquerda/abaixo, à direita/acima e à direita/abaixo da referência
        // o comando repete até o Enter: as 4 indicações saem de uma chamada só
        doc.SendStringToExecute(sel + "ARMINDICACAO\n12150,-5000\n\n12050,-4900\n12150,-5000\n\n12050,-5100\n" +
            "12150,-5000\n\n12250,-4900\n12150,-5000\n\n12250,-5100\n\n", true, false, true);
        doc.SendStringToExecute("ARMTESTEINDIC2\n", true, false, true);
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTEINDIC2")]
    public void Indic2() => Comandos.Executar("ARMTESTEINDIC2", (doc, ed, db, cfg) =>
    {
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var b = XDataCad.LerBarra(tr.GetObject(Id(db, H["A"]), OpenMode.ForRead));
            Checar(b.Faixas.Count == 4, $"4 indicações criadas ({b.Faixas.Count})");
            foreach (var hf in b.Faixas)
            {
                var mt = Ent<MText>(tr, db, hf);
                if (mt == null) { Checar(false, $"indicação {hf}: texto não encontrado"); continue; }
                var f = ServicoFaixa.Ler(mt);
                var ext = mt.GeometricExtents;
                bool refADireita = 12150 > mt.Location.X;
                // o ponto clicado (x = 12050 ou 12250) é a ponta da linha, não o texto
                double xClique = refADireita ? 12050 : 12250;
                var ln = f.Partes.Select(h => Ent<Line>(tr, db, h)).FirstOrDefault(l => l != null);
                // referência à direita: o texto inteiro fica à esquerda do ponto e a linha chega pela direita dele
                bool ok = refADireita
                    ? mt.Attachment == AttachmentPoint.MiddleRight && ext.MaxPoint.X <= mt.Location.X + 1e-6 && ln != null && ln.EndPoint.X > ext.MaxPoint.X
                    : mt.Attachment == AttachmentPoint.MiddleLeft && ext.MinPoint.X >= mt.Location.X - 1e-6 && ln != null && ln.EndPoint.X < ext.MinPoint.X;
                ok = ok && Math.Abs(ln.EndPoint.X - xClique) <= 0.05 * mt.TextHeight;
                Checar(ok, $"texto em ({mt.Location.X:0},{mt.Location.Y:0}), ref. à {(refADireita ? "direita" : "esquerda")}: {mt.Attachment}, " +
                           $"texto de x={ext.MinPoint.X:0.##} a {ext.MaxPoint.X:0.##}, linha termina em x={ln?.EndPoint.X:0.##} (clique {xClique:0}, h={mt.TextHeight:0.##})");
            }
            tr.Commit();
        }
        Gravar();
    }, suspender: false);

    /// <summary>
    /// ARMTESTETITULO: título por tabela (2026-11-20). Duas relações do aço no mesmo desenho: a que tem título próprio mostra o
    /// dela (relação e resumo), a outra continua com o da configuração; o título sobrevive ao ARMRAATUALIZAR.
    /// </summary>
    [Rt.CommandMethod("ARMTESTETITULO")]
    public void TituloTabela() => Comandos.Executar("ARMTESTETITULO", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0; H.Clear(); Antes.Clear();
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var pl = new Polyline();
            pl.SetDatabaseDefaults(db);
            pl.AddVertexAt(0, new Point2d(12000, -5000), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(12300, -5000), 0, 0, 0);
            esp.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            ServicoBarra.Criar(tr, pl, new DadosArmadura { Bitola = 8, Aco = "CA-50", Quantidade = 3, Escala = 25 }, cfg);
            var op = Core.RelacaoAco.OpcoesTabelaRA.Padrao(cfg);
            op.Titulo = "RELAÇÃO DO AÇO - TESTE";
            op.TituloResumo = "RESUMO - TESTE";
            H["T1"] = XDataCad.Hex(ServicoRA.Inserir(db, tr, new Point3d(13200, -5000, 0), cfg, op));
            H["T2"] = XDataCad.Hex(ServicoRA.Inserir(db, tr, new Point3d(14200, -5000, 0), cfg));
            tr.Commit();
        }
        doc.SendStringToExecute("ARMRAATUALIZAR\nARMTESTETITULO2\n", true, false, true);
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTETITULO2")]
    public void TituloTabela2() => Comandos.Executar("ARMTESTETITULO2", (doc, ed, db, cfg) =>
    {
        if (Rel.Length > 0) return; // o Enter final do roteiro repete o comando
        using (var tr = db.TransactionManager.StartTransaction())
        {
            List<string> Celulas(string h)
            {
                var t = Ent<Table>(tr, db, h);
                var r = new List<string>();
                for (int i = 0; t != null && i < t.Rows.Count; i++) r.Add(t.Cells[i, 0].TextString ?? "");
                return r;
            }
            var c1 = Celulas(H["T1"]);
            var c2 = Celulas(H["T2"]);
            Checar(c1.Count > 0 && c1[0] == "RELAÇÃO DO AÇO - TESTE", $"tabela com título próprio: \"{(c1.Count > 0 ? c1[0] : "")}\"");
            Checar(c1.Contains("RESUMO - TESTE") && !c1.Contains(cfg.TituloResumo), "tabela com título próprio: resumo \"RESUMO - TESTE\"");
            Checar(c2.Count > 0 && c2[0] == cfg.TituloRelacao && c2.Contains(cfg.TituloResumo),
                $"tabela sem título próprio: o da configuração (\"{(c2.Count > 0 ? c2[0] : "")}\")");
            var o1 = ServicoRA.Opcoes(Ent<Table>(tr, db, H["T1"]), cfg);
            Checar(o1 != null && o1.Titulo == "RELAÇÃO DO AÇO - TESTE" && o1.TituloResumo == "RESUMO - TESTE", "título gravado na tabela (XData)");
            tr.Commit();
        }
        Gravar();
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTEMARCA")]
    public void Marca() => Log.Info($"autoteste: marca {++_marca}");

    [Rt.CommandMethod("ARMTESTEFIM", Rt.CommandFlags.Session)]
    public void Fim()
    {
        try
        {
            if (_filedia != null) { CadApp.SetSystemVariable("FILEDIA", _filedia); _filedia = null; }
            // o desenho já foi salvo em ARM_AUTOTESTE_SAIDA: descarta sem perguntar e fecha
            foreach (Document d in CadApp.DocumentManager.Cast<Document>().ToList()) d.CloseAndDiscard();
            CadApp.Quit();
        }
        catch (Exception ex) { Log.Erro("ARMTESTEFIM", ex); }
        // desde o teste com layout/viewport o Quit nem sempre fecha a instância (ela ficava aberta até o limite do roteiro,
        // relato do usuário em 2026-11-03): o desenho já foi salvo e o FILEDIA devolvido — encerra a instância de TESTE
        Log.Info("autoteste: fim — encerrando a instância de teste");
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    /// <summary>
    /// Ferramenta (2026-11-08): recorta os detalhes típicos das folhas do escritório em DWGs separados (a biblioteca de
    /// detalhes). ARM_DET_LISTA = arquivo texto com uma linha por detalhe: "nome;origem.dwg;bloco;NOME DO BLOCO" (exporta um
    /// bloco que a folha já tem) ou "nome;origem.dwg;janela;x0;y0;x1;y1" (o que está inteiro na janela do modelo, com o canto
    /// inferior esquerdo levado à origem). ARM_DET_SAIDA = pasta dos DWGs. Depois insere todos lado a lado no desenho
    /// atual (para conferência) e, com ARM_AUTOTESTE_SAIDA, gera o PNG e fecha. As folhas de origem só são lidas.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEDETALHES")]
    public void Detalhes() => Comandos.Executar("ARMTESTEDETALHES", (doc, ed, db, cfg) =>
    {
        Rel.Clear(); _ok = _falhas = 0;
        string lista = Environment.GetEnvironmentVariable("ARM_DET_LISTA"), pasta = Environment.GetEnvironmentVariable("ARM_DET_SAIDA");
        Directory.CreateDirectory(pasta);
        var gerados = new List<string>();
        foreach (var linha in File.ReadAllLines(lista).Where(l => l.Trim().Length > 0 && !l.StartsWith("#")))
        {
            var c = linha.Split(';');
            string nome = c[0].Trim(), destino = Path.Combine(pasta, nome + ".dwg");
            try
            {
                using var origem = new Database(false, true);
                origem.ReadDwgFile(c[1].Trim(), FileOpenMode.OpenForReadAndAllShare, true, "");
                origem.CloseInput(true);
                Database novo;
                if (c[2].Trim() == "bloco")
                {
                    ObjectId btrId;
                    using (var tr = origem.TransactionManager.StartTransaction())
                    {
                        var bt = (BlockTable)tr.GetObject(origem.BlockTableId, OpenMode.ForRead);
                        btrId = bt.Has(c[3].Trim()) ? bt[c[3].Trim()] : ObjectId.Null;
                        tr.Commit();
                    }
                    if (btrId.IsNull) { Checar(false, $"{nome}: bloco \"{c[3]}\" não existe na folha"); continue; }
                    novo = origem.Wblock(btrId);
                }
                else
                {
                    double x0 = double.Parse(c[3], System.Globalization.CultureInfo.InvariantCulture), y0 = double.Parse(c[4], System.Globalization.CultureInfo.InvariantCulture);
                    double x1 = double.Parse(c[5], System.Globalization.CultureInfo.InvariantCulture), y1 = double.Parse(c[6], System.Globalization.CultureInfo.InvariantCulture);
                    // "janela" = espaço do modelo; "janela_papel" = o primeiro layout que tiver algo na janela
                    var ids = new ObjectIdCollection();
                    using (var tr = origem.TransactionManager.StartTransaction())
                    {
                        var espacos = new List<ObjectId>();
                        if (c[2].Trim() == "janela_papel")
                        {
                            var bt = (BlockTable)tr.GetObject(origem.BlockTableId, OpenMode.ForRead);
                            foreach (ObjectId b in bt)
                            {
                                var r = (BlockTableRecord)tr.GetObject(b, OpenMode.ForRead);
                                if (r.IsLayout && b != SymbolUtilityServices.GetBlockModelSpaceId(origem)) espacos.Add(b);
                            }
                        }
                        else espacos.Add(SymbolUtilityServices.GetBlockModelSpaceId(origem));
                        foreach (var esp in espacos)
                        {
                            var ms = (BlockTableRecord)tr.GetObject(esp, OpenMode.ForRead);
                            foreach (ObjectId id in ms)
                            {
                                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e) || e is Viewport) continue;
                                try
                                {
                                    var x = e.GeometricExtents;
                                    if (x.MinPoint.X >= x0 && x.MinPoint.Y >= y0 && x.MaxPoint.X <= x1 && x.MaxPoint.Y <= y1) ids.Add(id);
                                }
                                catch { /* sem extensão */ }
                            }
                            if (ids.Count > 0) break;
                        }
                        tr.Commit();
                    }
                    if (ids.Count == 0) { Checar(false, $"{nome}: nada na janela"); continue; }
                    novo = origem.Wblock(ids, new Point3d(x0, y0, 0));
                }
                using (novo) novo.SaveAs(destino, DwgVersion.Current);
                gerados.Add(destino);
                Checar(File.Exists(destino), $"{nome}: gravado em {destino}");
            }
            catch (Exception ex) { Checar(false, $"{nome}: {ex.Message}"); }
        }
        // conferência: os detalhes lado a lado no desenho atual, com o nome em cima
        double xIns = 0;
        using (var tr = db.TransactionManager.StartTransaction())
        {
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
            foreach (var arq in gerados)
            {
                using var d = new Database(false, true);
                d.ReadDwgFile(arq, FileOpenMode.OpenForReadAndAllShare, true, "");
                d.CloseInput(true);
                var btrId = db.Insert("DET_" + Path.GetFileNameWithoutExtension(arq), d, true);
                var br = new BlockReference(Point3d.Origin, btrId);
                ms.AppendEntity(br); tr.AddNewlyCreatedDBObject(br, true);
                Extents3d ext;
                try { ext = br.GeometricExtents; } catch { ext = new Extents3d(Point3d.Origin, new Point3d(100, 100, 0)); }
                // canto inferior esquerdo da extensão no cursor
                br.TransformBy(Matrix3d.Displacement(new Vector3d(xIns - ext.MinPoint.X, -ext.MinPoint.Y, 0)));
                double w = ext.MaxPoint.X - ext.MinPoint.X, h = ext.MaxPoint.Y - ext.MinPoint.Y;
                var txt = new DBText { TextString = Path.GetFileNameWithoutExtension(arq), Height = Math.Max(2, Math.Max(w, h) / 20), Position = new Point3d(xIns, h + 5, 0) };
                ms.AppendEntity(txt); tr.AddNewlyCreatedDBObject(txt, true);
                xIns += w + Math.Max(40, w / 5);
            }
            tr.Commit();
        }
        Gravar();
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            _filedia = CadApp.GetSystemVariable("FILEDIA");
            CadApp.SetSystemVariable("FILEDIA", 0);
            doc.SendStringToExecute("_.ZOOM _E\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {Path.Combine(Path.GetDirectoryName(saida), "detalhes.png")}\n\n", true, false, true);
            doc.SendStringToExecute($"FILEDIA {Convert.ToInt32(_filedia ?? 1)}\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);

    /// <summary>
    /// Ferramenta de estudo: converte o DWG de ARM_DXF_ENTRADA em DXF (ARM_DXF_SAIDA) num banco lateral — o
    /// desenho de referência do usuário só é lido — e fecha o CAD. Uso: script com NETLOAD + ARMTESTEDXF.
    /// </summary>
    [Rt.CommandMethod("ARMTESTEDXF", Rt.CommandFlags.Session)]
    public void ParaDxf()
    {
        try
        {
            var entrada = Environment.GetEnvironmentVariable("ARM_DXF_ENTRADA");
            var saida = Environment.GetEnvironmentVariable("ARM_DXF_SAIDA");
            using (var db = new Database(false, true))
            {
                db.ReadDwgFile(entrada, FileOpenMode.OpenForReadAndAllShare, true, "");
                db.CloseInput(true);
                db.SalvarDxf(saida, 16);
            }
            Log.Info($"ARMTESTEDXF: {entrada} → {saida}");
        }
        catch (Exception ex) { Log.Erro("ARMTESTEDXF", ex); }
        foreach (Document d in CadApp.DocumentManager.Cast<Document>().ToList()) d.CloseAndDiscard();
        CadApp.Quit();
    }

    private static ObjectId Id(Database db, string h) => XDataCad.IdDoHandle(db, h);

    private static DadosArmadura Barra(Transaction tr, Database db, string nome) =>
        XDataCad.LerBarra(tr.GetObject(Id(db, H[nome]), OpenMode.ForRead, true)) ?? new DadosArmadura { Quantidade = -1 };

    private static T Ent<T>(Transaction tr, Database db, string h) where T : Entity
    {
        var id = Id(db, h);
        return id.IsNull || id.IsErased ? null : tr.GetObject(id, OpenMode.ForRead) as T;
    }
}
