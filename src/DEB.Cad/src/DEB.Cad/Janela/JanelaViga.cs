using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using DEB.Cad.Infra;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Persistencia;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DEB.Cad.Janela;

/// <summary>
/// Janela de análise de viga no CAD (D56): um formulário não modal com o WebView2, a página do núcleo
/// (<see cref="PaginaJanelaViga.Pagina"/>) e o <see cref="ServicoJanelaViga"/> respondendo às mensagens dela. Uma janela por vez.
/// Dados do WebView2 em %LocalAppData%\PCEB\DEB.Cad\WebView2 (nunca ao lado da DLL). Sem o runtime do WebView2, o comando avisa e
/// não abre. Testes (autoteste, sem mouse): ARM_JANELA_CAPTURA = pasta das imagens; ARM_JANELA_ACOES = passos separados por ";"
/// (viga=N, aba=id, 3d, 2d, cap=nome, aplicar, fechar, fim, cmd=COMANDO).
/// </summary>
internal sealed class JanelaViga : Form
{
    private static JanelaViga _aberta;
    private static bool _carregadorDefinido;
    private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
    private readonly ServicoJanelaViga _srv;
    private bool _pronta;

    public static string PastaDados => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCEB", "DEB.Cad", "WebView2");

    /// <summary>Abre a janela (ou traz para a frente a que já está aberta e relê as vigas).</summary>
    public static void Abrir()
    {
        if (_aberta != null && !_aberta.IsDisposed)
        {
            if (_aberta.WindowState == FormWindowState.Minimized) _aberta.WindowState = FormWindowState.Normal;
            _aberta.Activate();
            _aberta.Postar("{\"pedido\":\"recarregar\"}");
            return;
        }
        // o carregador nativo do WebView2 fica ao lado da DLL do plugin (a cópia em run\<data>\ que o carregador faz); vale para o
        // processo e tem de vir antes de qualquer outra chamada do WebView2 (uma vez só)
        if (!_carregadorDefinido)
        {
            _carregadorDefinido = true;
            try { CoreWebView2Environment.SetLoaderDllFolderPath(Path.GetDirectoryName(typeof(JanelaViga).Assembly.Location)); }
            catch (Exception ex) { Log.Info("JanelaViga: SetLoaderDllFolderPath — " + ex.Message); }
        }
        string versao = null;
        try { versao = CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { }
        catch (Exception ex) { Log.Erro("ARMVIGAJANELA (versão do WebView2)", ex); }
        if (string.IsNullOrEmpty(versao))
        {
            MessageBox.Show("A janela de análise de viga usa o Microsoft Edge WebView2 Runtime, que não foi encontrado neste computador.\n\n" +
                            "Instale o \"WebView2 Runtime\" (Evergreen) da Microsoft e rode ARMVIGAJANELA de novo. O resto do PCEB continua funcionando.",
                            "PCEB — Análise de viga", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _aberta = new JanelaViga();
        // sem dono (D63, item 10): com o CAD como dono, o Windows deixa a janela sempre por cima dele; assim ela vai para trás quando
        // o foco volta ao CAD e é reencontrada pela barra de tarefas (ou pelo ARMVIGAJANELA, que a traz para a frente)
        _aberta.Show();
    }

    /// <summary>Mensagem do CAD para a página (depois de aplicar no desenho), com a lista relida.</summary>
    public static void Avisar(string texto, bool ruim, bool recarregar)
    {
        if (_aberta == null || _aberta.IsDisposed || !_aberta._pronta) return;
        var o = ValorJson.NovoObjeto().Definir("pedido", "aviso").Definir("texto", texto).Definir("ruim", ruim);
        _aberta.Postar(DEB.Core.Persistencia.Json.Gravar(o, false));
        if (recarregar) _aberta.Postar("{\"pedido\":\"recarregar\"}");
    }

    private JanelaViga()
    {
        Text = "PCEB — Análise de viga";
        var tela = Screen.PrimaryScreen.WorkingArea;
        Size = new Size(Math.Min(1680, (int)(tela.Width * 0.92)), Math.Min(1000, (int)(tela.Height * 0.92)));
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        Controls.Add(_web);
        _srv = new ServicoJanelaViga(new HospedeiroCad(this));
        Load += async (s, e) => await Iniciar();
        FormClosed += (s, e) => { _aberta = null; _web.Dispose(); };
    }

    private void Postar(string json)
    {
        try { if (_web.CoreWebView2 != null) _web.CoreWebView2.PostWebMessageAsString(json); }
        catch (Exception ex) { Log.Erro("JanelaViga.Postar", ex); }
    }

    private async Task Iniciar()
    {
        try
        {
            Directory.CreateDirectory(PastaDados);
            var env = await CoreWebView2Environment.CreateAsync(null, PastaDados);
            await _web.EnsureCoreWebView2Async(env);
            var w = _web.CoreWebView2;
            w.Settings.AreDevToolsEnabled = false;
            w.Settings.IsStatusBarEnabled = false;
            w.Settings.AreDefaultContextMenusEnabled = false;
            w.Settings.IsZoomControlEnabled = false;
            w.WebMessageReceived += (s, e) =>
            {
                string m;
                try { m = e.TryGetWebMessageAsString(); } catch (Exception) { return; }
                string r;
                Cursor = Cursors.WaitCursor;
                try { r = _srv.Receber(m); }
                catch (Exception ex) { Log.Erro("JanelaViga.Receber", ex); r = "{\"ok\":false,\"erro\":\"Falha inesperada no CAD.\"}"; }
                finally { Cursor = Cursors.Default; }
                w.PostWebMessageAsString(r);
            };
            w.NavigationCompleted += async (s, e) =>
            {
                _pronta = true;
                try { await Testes(); } catch (Exception ex) { Log.Erro("JanelaViga.Testes", ex); }
            };
            w.NavigateToString(PaginaJanelaViga.Pagina());
        }
        catch (Exception ex)
        {
            Log.Erro("ARMVIGAJANELA", ex);
            MessageBox.Show(this, "Não foi possível abrir a janela (WebView2): " + ex.Message, "PCEB — Análise de viga", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Close();
        }
    }

    // ------------------------------------------------------------------ autoteste (variáveis de ambiente; nada de mouse)

    private async Task<string> Script(string js)
    {
        string r = await _web.CoreWebView2.ExecuteScriptAsync(js);
        return r ?? "";
    }

    private async Task EsperarPronta(int ms = 60000)
    {
        for (int t = 0; t < ms; t += 400)
        {
            if ((await Script("document.documentElement.dataset.pronto || ''")).Contains("1")) return;
            await Task.Delay(400);
        }
    }

    private async Task Testes()
    {
        string acoes = Environment.GetEnvironmentVariable("ARM_JANELA_ACOES");
        if (string.IsNullOrWhiteSpace(acoes)) return;
        string pasta = Environment.GetEnvironmentVariable("ARM_JANELA_CAPTURA") ?? Log.PastaLogs;
        Directory.CreateDirectory(pasta);
        await EsperarPronta();
        Log.Info("JanelaViga (teste): página pronta; ações " + acoes);
        foreach (string passo in acoes.Split(';'))
        {
            string p = passo.Trim();
            if (p.StartsWith("viga=", StringComparison.Ordinal))
            {
                await Script($"(document.querySelector('#listaVigas li[data-k=\"{int.Parse(p.Substring(5)) - 1}\"]') || {{click(){{}}}}).click()");
                await Task.Delay(4000);
            }
            else if (p.StartsWith("aba=", StringComparison.Ordinal)) { await Script($"(document.querySelector('[data-aba=\"{p.Substring(4)}\"]') || {{click(){{}}}}).click()"); await Task.Delay(500); }
            else if (p == "3d") { await Script("document.getElementById('bt3d').click()"); await Task.Delay(2500); }
            else if (p == "2d") { await Script("document.getElementById('bt2d').click()"); await Task.Delay(800); }
            else if (p.StartsWith("cap=", StringComparison.Ordinal))
            {
                string arq = Path.Combine(pasta, "janela_viga_" + p.Substring(4) + ".png");
                using (var fs = File.Create(arq)) await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                Log.Info("JanelaViga (teste): captura " + arq);
            }
            else if (p == "aplicar")
            {
                int antes = ComandosJanelaViga.Aplicadas;
                await Script("document.getElementById('btAplicar').click()");
                for (int t = 0; t < 90000 && ComandosJanelaViga.Aplicadas == antes; t += 500) await Task.Delay(500);
                await Task.Delay(3000);
                Log.Info("JanelaViga (teste): aplicado (" + (ComandosJanelaViga.Aplicadas > antes ? "ok" : "sem resposta") + ")");
            }
            else if (p == "fechar") { Close(); return; }
            else if (p.StartsWith("cmd=", StringComparison.Ordinal))
            {
                // fecha e segue o roteiro do teste pelo comando dado
                Close();
                CadApp.DocumentManager.MdiActiveDocument?.SendStringToExecute("_" + p.Substring(4) + " ", true, false, true);
                return;
            }
            else if (p == "fim")
            {
                Close();
                CadApp.DocumentManager.MdiActiveDocument?.SendStringToExecute("_ARMTESTEJANELAFIM ", true, false, true);
                return;
            }
        }
    }
}
