using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Cad.Infra;
using DEB.Core.Elementos.Pilar.Janela;

[assembly: Rt.CommandClass(typeof(DEB.Cad.Testes.AutoTesteJanelaPilar))]

namespace DEB.Cad.Testes;

/// <summary>
/// Autoteste da janela de análise de pilar (D75), numa instância NOVA do CAD: o hospedeiro guarda e relê a lista de pilares no desenho
/// (dicionário PCEB_JANELA_PILAR), o serviço calcula os exemplos e a janela WebView2 abre — as capturas ficam com
/// ARM_JANELA_PILAR_ACOES (ex.: cap=inicio;pilar=2;cap=p2;3d;cap=3d;fim). Relatório: %AppData%\PCEB\DEB.Cad\logs\autoteste.txt.
/// </summary>
public sealed class AutoTesteJanelaPilar
{
    private static readonly StringBuilder Rel = new StringBuilder();
    private static int _ok, _falhas;

    private static void Checar(bool cond, string descricao)
    {
        if (cond) _ok++; else _falhas++;
        Rel.AppendLine((cond ? "[OK]    " : "[FALHA] ") + descricao);
    }

    private static void Gravar(string fase)
    {
        Directory.CreateDirectory(Log.PastaLogs);
        File.WriteAllText(Path.Combine(Log.PastaLogs, "autoteste.txt"),
            $"Autoteste da janela de pilar {DateTime.Now:yyyy-MM-dd HH:mm:ss} ({fase}) — {_ok} ok, {_falhas} falha(s)\r\n" + Rel, Encoding.UTF8);
    }

    [Rt.CommandMethod("ARMTESTEJANELAPILAR")]
    public void Janela() => Comandos.Executar("ARMTESTEJANELAPILAR", (doc, ed, db, cfg) =>
    {
        if (AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEJANELAPILAR") != null) return;
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEJANELAPILAR", true);
        Rel.Clear(); _ok = _falhas = 0;
        var host = new HospedeiroCadPilar(null);
        var av = new List<string>();
        Checar(host.Listar(av).Count == 0, "desenho novo sem pilares guardados");
        string msg = host.Guardar(ExemplosJanelaPilar.Pilares());
        Checar(msg == null, "guardar a lista no desenho" + (msg == null ? "" : ": " + msg));
        var lidos = host.Listar(av);
        Checar(lidos.Count == 2 && lidos[0].Nome == "P1" && lidos[1].Niveis.Count == 2 && lidos[1].Niveis[0].KX == 30,
            $"lista relida do desenho: {string.Join(", ", lidos.Select(p => p.Nome))}");
        var srv = new ServicoJanelaPilar(host);
        var r = DEB.Core.Persistencia.Json.Ler(srv.Receber("{\"id\":1,\"pedido\":\"inicio\"}"));
        Checar(r["ok"]?.Booleano == true && r["pilares"].Quantidade == 2, "serviço: início com os 2 pilares do desenho");
        var c = CalculoJanelaPilar.Rodar(lidos[0]);
        Checar(c.Elu.Count > 0 && c.Elu.All(e => e.R.Convergiu), $"cálculo do P1 no CAD: {c.Elu.Count} ELU em equilíbrio, {c.Milissegundos} ms, {c.Situacao}");
        // "Colocar no CAD" sem o prompt do ponto: a folha do PP-1 com os dados do P1 entra longe da origem
        try
        {
            int antes = Contar(db);
            string m = ComandosJanelaPilar.AplicarNoDesenho(ed, db, cfg, lidos[0], new Point3d(100000, 0, 0));
            int depois = Contar(db);
            Checar(depois > antes + 50, $"Colocar no CAD: {depois - antes} entidades/blocos novos — {m}");
        }
        catch (Exception ex) { Checar(false, "Colocar no CAD: " + ex.Message); }
        Checar(host.PodeAplicar, "botão COLOCAR NO CAD habilitado");
        // ler o PP-1 do desenho: o detalhamento que acabou de entrar volta para a janela (fora da lista, pelo nome)
        try
        {
            var avPP = new List<string>();
            var doDes = HospedeiroCadPilar.DoDesenho(db, new List<DadosPilarJanela>(), avPP);
            var p1 = doDes.FirstOrDefault(q => q.Nome == "P1");
            Checar(p1 != null && p1.B == 50 && p1.Nx == lidos[0].Nx && p1.PhiL == lidos[0].PhiL && p1.Comprimento == lidos[0].Comprimento,
                $"PP-1 do desenho lido para a janela: {string.Join(", ", doDes.Select(q => $"{q.Nome} {q.B}×{q.H} {SecaoArmadaPilar.NumeroBarras(q)} φ{q.PhiL}"))}");
            Checar(HospedeiroCadPilar.DoDesenho(db, lidos, avPP).Count == 0, "PP-1 do desenho que já está na lista não se repete");
        }
        catch (Exception ex) { Checar(false, "ler PP-1 do desenho: " + ex.Message); }
        // armadura sugerida pelo cálculo, pelo serviço (o mesmo caminho do botão)
        var sg = DEB.Core.Persistencia.Json.Ler(srv.Receber("{\"id\":2,\"pedido\":\"sugerir\",\"pilar\":" + ContratoJanelaPilar.ParaJson(lidos[1]) + "}"));
        Checar(sg["ok"]?.Booleano == true && sg["pilar"] != null && sg["resultado"] != null, "sugerir armadura do P2: " + (sg["mensagem"]?.Texto ?? sg["erro"]?.Texto));
        // emenda e protensão (D75): o P1 emendado e o P1 protendido calculados pelo serviço, e guardados para a janela mostrar
        var pe = ExemplosJanelaPilar.Galpao(); pe.Id = pe.Nome = "P1E"; pe.Emenda = EmendaPilarJanela.Chapas; pe.EmendaCota = 600;
        var cobE = pe.Niveis.First(n => n.Nome == "cobertura"); cobE.Ligacao = LigacoesPilarJanela.Chumbador; cobE.LigAs = 6.28;
        var pp = ExemplosJanelaPilar.Galpao(); pp.Id = pp.Nome = "P1P"; pp.Protensao = ProtensaoPilarJanela.Cordoalhas;
        foreach (var (px, grupo, chave) in new[] { (pe, "Emenda", "x"), (pp, "Protensão", "cordoalhas") })
        {
            var rc = DEB.Core.Persistencia.Json.Ler(srv.Receber("{\"id\":3,\"pedido\":\"calcular\",\"pilar\":" + ContratoJanelaPilar.ParaJson(px) + "}"));
            var res = rc["resultado"];
            var vs = res?["verificacoes"]?.Itens.Where(v => v["grupo"]?.Texto == grupo).ToList() ?? new List<DEB.Core.Persistencia.ValorJson>();
            Checar(rc["ok"]?.Booleano == true && vs.Count >= 4 && res[chave] != null && res[chave].Quantidade > 0,
                $"{px.Nome}: {vs.Count} verificações de {grupo} — " + string.Join("; ", vs.Select(v => $"{v["item"]?.Texto} {v["valor"]?.Texto} [{v["situacao"]?.Texto}]")));
        }
        msg = host.Guardar(new List<DadosPilarJanela> { lidos[0], lidos[1], pe, pp });
        Checar(msg == null && host.Listar(av).Count == 4, "lista com o P1 emendado e o P1 protendido guardada no desenho");
        Gravar("antes da janela");
        try { DEB.Cad.Janela.JanelaPilar.Abrir(); Checar(true, "janela aberta"); }
        catch (Exception ex) { Checar(false, "janela: " + ex.Message); }
        Gravar("janela aberta");
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ARM_JANELA_PILAR_ACOES")))
            doc.SendStringToExecute("_ARMTESTEJANELAPILARFIM ", true, false, true);
    }, suspender: false);

    private static int Contar(Database db)
    {
        using var tr = db.TransactionManager.StartTransaction();
        var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
        int n = 0;
        foreach (ObjectId id in ms)
        {
            n++;
            if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                n += ((BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead)).Cast<ObjectId>().Count();
        }
        tr.Commit();
        return n;
    }

    [Rt.CommandMethod("ARMTESTEJANELAPILARFIM")]
    public void Fim() => Comandos.Executar("ARMTESTEJANELAPILARFIM", (doc, ed, db, cfg) =>
    {
        if (AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEJANELAPILARFIM") != null) return;
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEJANELAPILARFIM", true);
        string pasta = Environment.GetEnvironmentVariable("ARM_JANELA_CAPTURA") ?? Log.PastaLogs;
        string acoes = Environment.GetEnvironmentVariable("ARM_JANELA_PILAR_ACOES") ?? "";
        foreach (var passo in acoes.Split(';').Select(p => p.Trim()).Where(p => p.StartsWith("cap=", StringComparison.Ordinal)))
        {
            string arq = Path.Combine(pasta, "janela_pilar_" + passo.Substring(4) + ".png");
            Checar(File.Exists(arq) && new FileInfo(arq).Length > 20000, "captura da janela: " + Path.GetFileName(arq));
        }
        Gravar("fim");
        Log.Info($"autoteste: ARMTESTEJANELAPILAR fim ({_ok} ok, {_falhas} falha(s))");
        doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
    }, suspender: false);
}
