using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Cad.Infra;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;
using DEB.Core.Persistencia;

[assembly: Rt.CommandClass(typeof(DEB.Cad.Testes.AutoTesteJanela))]

namespace DEB.Cad.Testes;

/// <summary>
/// Autoteste da janela de análise de viga (D56), numa instância NOVA do CAD: desenha um detalhamento de viga (valores no bloco) e uma
/// análise (ARMVIGAANALISE), confere a lista de vigas do hospedeiro, o cálculo pelo serviço do núcleo e a aplicação no desenho (análise
/// refeita com a carga nova; detalhamento redesenhado com a armadura proposta) e abre a janela WebView2 — as capturas e o clique em
/// "COLOCAR NO CAD" ficam com ARM_JANELA_ACOES (JanelaViga). O config.json do usuário é guardado e devolvido (os dentes calculados vão
/// para o catálogo). Relatório: %AppData%\PCEB\DEB.Cad\logs\autoteste_janela.txt.
/// </summary>
public sealed class AutoTesteJanela
{
    private static readonly StringBuilder Rel = new StringBuilder();
    private static int _ok, _falhas;
    private static string _configGuardado;
    private static int _aplicadasAntes;

    private static void Checar(bool cond, string descricao)
    {
        if (cond) _ok++; else _falhas++;
        Rel.AppendLine((cond ? "[OK]    " : "[FALHA] ") + descricao);
    }

    private static void Gravar(string fase)
    {
        Directory.CreateDirectory(Log.PastaLogs);
        File.WriteAllText(Path.Combine(Log.PastaLogs, "autoteste_janela.txt"),
            $"Autoteste da janela de viga {DateTime.Now:yyyy-MM-dd HH:mm:ss} ({fase}) — {_ok} ok, {_falhas} falha(s)\r\n" + Rel, Encoding.UTF8);
    }

    [Rt.CommandMethod("ARMTESTEJANELAVIGA")]
    public void Janela() => Comandos.Executar("ARMTESTEJANELAVIGA", (doc, ed, db, cfg) =>
    {
        // no autoteste o plugin pode estar carregado duas vezes (NETLOAD do roteiro + carregador): roda uma vez só por processo
        if (AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEJANELAVIGA") != null) return;
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEJANELAVIGA", true);
        Rel.Clear(); _ok = _falhas = 0;
        // o config.json do usuário volta no fim (ARMTESTEJANELAFIM): a aplicação grava os dentes calculados no catálogo
        _configGuardado = File.Exists(Plugin.CaminhoConfig) ? File.ReadAllText(Plugin.CaminhoConfig, Encoding.UTF8) : null;
        var t = new TemplateVigaPreMoldada();
        // 1) detalhamento solto com os valores no bloco (a V144 com dentes)
        var v1 = new ValoresTemplate(t.Parametros);
        v1["Nome"] = "VJ1"; v1["L"] = "600"; v1["H"] = "70";
        var r1 = t.Gerar(v1, cfg);
        using (var tr = db.TransactionManager.StartTransaction())
        {
            ComandosTemplate.Desenhar(tr, db, cfg, r1, new Point3d(12000, -5000, 0), atualizarRA: true, template: t, valores: v1);
            tr.Commit();
        }
        // 2) análise (ARMVIGAANALISE) de uma viga reta com carga de laje
        var v2 = new ValoresTemplate(t.Parametros);
        foreach (var (k, val) in new[] { ("Nome", "VJ2"), ("B", "25"), ("H", "60"), ("L", "500"), ("ExtE", TemplateVigaPreMoldada.Reta), ("ExtD", TemplateVigaPreMoldada.Reta) }) v2[k] = val;
        var ent = new EntradaAnaliseViga { LajeCP = new CargaLaje { Valor = 2, VaoInfluencia = 4 }, LajeSC = new CargaLaje { Valor = 3, VaoInfluencia = 4 }, VigaCP = 1 };
        string idA = Guid.NewGuid().ToString("N");
        ComandosAnaliseViga.Desenhar(ed, db, cfg, idA, v2, ent, new Point3d(12000, -20000, 0), 50);

        // 3) o hospedeiro lê as duas vigas (a viga armada da análise não aparece de novo como detalhamento)
        var host = new HospedeiroCad(null);
        var avisos = new List<string>();
        var lidas = host.Listar(avisos);
        Checar(lidas.Count == 2, $"lista de vigas do desenho: {lidas.Count} ({string.Join(", ", lidas.Select(q => q.Nome + " " + q.Id.Substring(0, 2)))})");
        var dA = lidas.FirstOrDefault(q => q.Id == "a:" + idA);
        var dB = lidas.FirstOrDefault(q => q.Id.StartsWith("b:"));
        // as tabelas ficam nas unidades da configuração do desenho (tf, kgf…): a ida e volta arredonda
        Checar(dA != null && Math.Abs(dA.Entrada.LajeSC.Linear - 12) < 1e-3 && Math.Abs(dA.Entrada.VigaCP - 1) < 1e-3,
            $"análise: cargas lidas das tabelas (SC laje 3 × 4 = 12 kN/m: {dA?.Entrada.LajeSC.Linear}; CP viga 1: {dA?.Entrada.VigaCP})");
        Checar(dB != null && dB.Nome == "VJ1" && dB.Valores["L"] == "600", "detalhamento: valores lidos do bloco (VJ1, L = 600)");

        // 4) o serviço do núcleo responde como na janela
        var srv = new ServicoJanelaViga(host);
        var ini = DEB.Core.Persistencia.Json.Ler(srv.Receber("{\"id\":1,\"pedido\":\"inicio\",\"unidades\":\"tf\"}"));
        Checar(ini["ok"].Booleano && ini["vigas"].Quantidade == 2 && ini["hospedeiro"]["podeAplicar"].Booleano, "serviço: início com as 2 vigas e a aplicação habilitada");
        foreach (var it in ini["vigas"].Itens)
        {
            var pedido = ValorJson.NovoObjeto().Definir("id", 2).Definir("pedido", "calcular").Definir("viga", it["viga"]);
            var rc = DEB.Core.Persistencia.Json.Ler(srv.Receber(DEB.Core.Persistencia.Json.Gravar(pedido, false)));
            Checar(rc["ok"].Booleano && rc["resultado"]["folha"]["svg"].Texto.Contains("ARMADURAS EM ELEVAÇÃO"),
                $"serviço: cálculo de {it["nome"].Texto} com a folha do template ({(rc["ok"].Booleano ? rc["resultado"]["resumo"]["situacao"].Texto : rc["erro"].Texto)})");
        }

        // 5) aplicação direta (o mesmo caminho do ARMVIGAJANELAAPLICAR)
        if (dA != null)
        {
            dA.Entrada.VigaCP = 7;
            var cA = CalculoJanelaViga.Rodar(dA, cfg);
            string msg = ComandosJanelaViga.AplicarNoDesenho(ed, db, cfg, cA.Dados, cA);
            var lido = ComandosAnaliseViga.EntradaDaAnalise(db, cfg, idA, new List<string>());
            Checar(Math.Abs(lido.VigaCP - 7) < 1e-3, $"aplicar na análise: tabela com a CP nova (lida {lido.VigaCP}) — {msg}");
            Checar(ComandosAnaliseViga.Entidades(db, idA).Count > 10, "aplicar na análise: análise, viga armada e memória redesenhadas");
        }
        if (dB != null)
        {
            var cB = CalculoJanelaViga.Rodar(dB, cfg);
            string msg = ComandosJanelaViga.AplicarNoDesenho(ed, db, cfg, cB.Dados, cB);
            var depois = new HospedeiroCad(null).Listar(new List<string>()).Where(q => q.Id.StartsWith("b:")).ToList();
            var prop = cB.Calculo.Proposta;
            Checar(depois.Count == 1 && depois[0].Id != dB.Id && depois[0].Valores["Longitudinais"] == prop["Longitudinais"] && depois[0].Valores["EstEspVao"] == prop["EstEspVao"],
                $"aplicar no detalhamento: bloco redesenhado no lugar com a armadura proposta ({depois.Count} detalhamento(s); longitudinais " +
                $"{depois.FirstOrDefault()?.Valores["Longitudinais"]} × proposta {prop["Longitudinais"]}) — {msg}");
        }
        Gravar("parte síncrona");
        Log.Info($"autoteste: ARMTESTEJANELAVIGA parte síncrona ({_ok} ok, {_falhas} falha(s))");

        // 6) a janela de verdade (WebView2): capturas e o clique em "COLOCAR NO CAD" pelas ARM_JANELA_ACOES
        _aplicadasAntes = ComandosJanelaViga.Aplicadas;
        ed.ZoomExtensao();
        DEB.Cad.Janela.JanelaViga.Abrir();
    }, suspender: false);

    [Rt.CommandMethod("ARMTESTEJANELAFIM")]
    public void Fim() => Comandos.Executar("ARMTESTEJANELAFIM", (doc, ed, db, cfg) =>
    {
        if (AppDomain.CurrentDomain.GetData("PCEB.ARMTESTEJANELAFIM") != null) return;
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTEJANELAFIM", true);
        Checar(ComandosJanelaViga.Aplicadas > _aplicadasAntes, "janela: \"COLOCAR NO CAD\" rodou o ARMVIGAJANELAAPLICAR");
        string pasta = Environment.GetEnvironmentVariable("ARM_JANELA_CAPTURA") ?? Log.PastaLogs;
        foreach (var nome in new[] { "inicio", "protensao", "3d", "aplicada" })
        {
            string arq = Path.Combine(pasta, "janela_viga_" + nome + ".png");
            if ((Environment.GetEnvironmentVariable("ARM_JANELA_ACOES") ?? "").Contains("cap=" + nome))
                Checar(File.Exists(arq) && new FileInfo(arq).Length > 20000, "captura da janela: " + Path.GetFileName(arq));
        }
        // devolve o config.json do usuário
        try
        {
            if (_configGuardado != null) File.WriteAllText(Plugin.CaminhoConfig, _configGuardado, new UTF8Encoding(false));
            Checar(_configGuardado == null || File.ReadAllText(Plugin.CaminhoConfig, Encoding.UTF8) == _configGuardado, "config.json do usuário devolvido");
        }
        catch (Exception ex) { Checar(false, "config.json do usuário devolvido: " + ex.Message); }
        Gravar("fim");
        Log.Info($"autoteste: ARMTESTEJANELAVIGA fim ({_ok} ok, {_falhas} falha(s))");
        var saida = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        if (!string.IsNullOrEmpty(saida))
        {
            try { db.SaveAs(Path.Combine(Path.GetDirectoryName(saida), "autoteste_janela.dwg"), DwgVersion.Current); }
            catch (Exception ex) { Log.Erro("ARMTESTEJANELAFIM salvar", ex); }
            // imagem do desenho depois da aplicação (o PNGOUT só sem diálogo, com FILEDIA = 0; o valor do perfil volta antes de fechar)
            object filedia = CadApp.GetSystemVariable("FILEDIA");
            CadApp.SetSystemVariable("FILEDIA", 0);
            string png = Path.Combine(Path.GetDirectoryName(saida), "autoteste_janela_desenho.png");
            try { File.Delete(png); } catch (Exception) { }
            doc.SendStringToExecute("_.ZOOM _E\n", true, false, true);
            doc.SendStringToExecute($"_.PNGOUT {png}\n\n", true, false, true);
            doc.SendStringToExecute($"FILEDIA {Convert.ToInt32(filedia ?? 1)}\n", true, false, true);
            doc.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
        }
    }, suspender: false);
}
