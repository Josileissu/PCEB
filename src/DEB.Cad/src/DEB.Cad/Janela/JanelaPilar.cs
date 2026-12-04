using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using DEB.Cad.Infra;
using DEB.Core.Elementos.Pilar.Janela;
using DEB.Core.Persistencia;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DEB.Cad.Janela;

/// <summary>
/// Janela de análise de pilar no CAD (D75), igual à da viga (D56): um formulário não modal com o WebView2, a página do núcleo
/// (<see cref="PaginaJanelaPilar.Pagina"/>) e o <see cref="ServicoJanelaPilar"/> respondendo às mensagens dela. Uma janela por vez.
/// Dados do WebView2 em %LocalAppData%\PCEB\DEB.Cad\WebView2 (nunca ao lado da DLL). Sem o runtime do WebView2, o comando avisa e
/// não abre. Testes (autoteste, sem mouse): ARM_JANELA_CAPTURA = pasta das imagens; ARM_JANELA_ACOES = passos separados por ";"
/// (viga=N, aba=id, 3d, 2d, cap=nome, aplicar, fechar, fim, cmd=COMANDO).
/// </summary>
internal sealed class JanelaPilar : Form
{
    private static JanelaPilar _aberta;
    private static bool _carregadorDefinido;
    private readonly WebView2 _web = new WebView2 { Dock = DockStyle.Fill };
    private readonly ServicoJanelaPilar _srv;
    private bool _pronta;

    public static string PastaDados => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCEB", "DEB.Cad", "WebView2");

    /// <summary>Abre a janela (ou traz para a frente a que já está aberta e relê os pilares).</summary>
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
            try { CoreWebView2Environment.SetLoaderDllFolderPath(Path.GetDirectoryName(typeof(JanelaPilar).Assembly.Location)); }
            catch (Exception ex) { Log.Info("JanelaPilar: SetLoaderDllFolderPath — " + ex.Message); }
        }
        string versao = null;
        try { versao = CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException) { }
        catch (Exception ex) { Log.Erro("ARMPILARJANELA (versão do WebView2)", ex); }
        if (string.IsNullOrEmpty(versao))
        {
            MessageBox.Show("A janela de análise de pilar usa o Microsoft Edge WebView2 Runtime, que não foi encontrado neste computador.\n\n" +
                            "Instale o \"WebView2 Runtime\" (Evergreen) da Microsoft e rode ARMPILARJANELA de novo. O resto do PCEB continua funcionando.",
                            "PCEB — Análise de pilar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _aberta = new JanelaPilar();
        // sem dono (D63, item 10): com o CAD como dono, o Windows deixa a janela sempre por cima dele; assim ela vai para trás quando
        // o foco volta ao CAD e é reencontrada pela barra de tarefas (ou pelo ARMPILARJANELA, que a traz para a frente)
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

    private JanelaPilar()
    {
        Text = "PCEB — Análise de pilar";
        var tela = Screen.PrimaryScreen.WorkingArea;
        Size = new Size(Math.Min(1680, (int)(tela.Width * 0.92)), Math.Min(1000, (int)(tela.Height * 0.92)));
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        Controls.Add(_web);
        _srv = new ServicoJanelaPilar(new HospedeiroCadPilar(this));
        Load += async (s, e) => await Iniciar();
        FormClosed += (s, e) => { _aberta = null; _web.Dispose(); };
    }

    private void Postar(string json)
    {
        try { if (_web.CoreWebView2 != null) _web.CoreWebView2.PostWebMessageAsString(json); }
        catch (Exception ex) { Log.Erro("JanelaPilar.Postar", ex); }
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
                catch (Exception ex) { Log.Erro("JanelaPilar.Receber", ex); r = "{\"ok\":false,\"erro\":\"Falha inesperada no CAD.\"}"; }
                finally { Cursor = Cursors.Default; }
                w.PostWebMessageAsString(r);
            };
            w.NavigationCompleted += async (s, e) =>
            {
                _pronta = true;
                try { await Testes(); } catch (Exception ex) { Log.Erro("JanelaPilar.Testes", ex); }
            };
            w.NavigateToString(PaginaJanelaPilar.Pagina());
        }
        catch (Exception ex)
        {
            Log.Erro("ARMPILARJANELA", ex);
            MessageBox.Show(this, "Não foi possível abrir a janela (WebView2): " + ex.Message, "PCEB — Análise de pilar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
        string acoes = Environment.GetEnvironmentVariable("ARM_JANELA_PILAR_ACOES");
        if (string.IsNullOrWhiteSpace(acoes)) return;
        string pasta = Environment.GetEnvironmentVariable("ARM_JANELA_CAPTURA") ?? Log.PastaLogs;
        Directory.CreateDirectory(pasta);
        await EsperarPronta();
        Log.Info("JanelaPilar (teste): página pronta; ações " + acoes);
        foreach (string passo in acoes.Split(';'))
        {
            string p = passo.Trim();
            if (p.StartsWith("pilar=", StringComparison.Ordinal))
            {
                await Script($"(document.querySelector('.pil[data-i=\"{int.Parse(p.Substring(6)) - 1}\"]') || {{click(){{}}}}).click()");
                await Task.Delay(5000);
            }
            else if (p.StartsWith("aba=", StringComparison.Ordinal)) { await Script($"(document.querySelector('[data-aba=\"{p.Substring(4)}\"]') || {{click(){{}}}}).click()"); await Task.Delay(500); }
            else if (p.StartsWith("comb=", StringComparison.Ordinal)) { await Script($"(function(){{var s=document.getElementById('selComb');s.value='{int.Parse(p.Substring(5))}';s.onchange({{target:s}});}})()"); await Task.Delay(800); }
            else if (p == "sugerir") { await Script("document.getElementById('btSugerir').click()"); await Task.Delay(30000); }
            else if (p == "folha") { await Script("document.getElementById('btPP1').click()"); await Task.Delay(1500); }
            else if (p == "3d") { await Script("document.querySelector('[data-modo=\"3d\"]').click()"); await Task.Delay(2000); }
            else if (p == "2d") { await Script("document.querySelector('[data-modo=\"planos\"]').click()"); await Task.Delay(800); }
            else if (p.StartsWith("cap=", StringComparison.Ordinal))
            {
                string arq = Path.Combine(pasta, "janela_pilar_" + p.Substring(4) + ".png");
                using (var fs = File.Create(arq)) await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
                Log.Info("JanelaPilar (teste): captura " + arq);
            }
            else if (p == "fechar") { Close(); return; }
            else if (p == "fim")
            {
                Close();
                CadApp.DocumentManager.MdiActiveDocument?.SendStringToExecute("_ARMTESTEJANELAPILARFIM ", true, false, true);
                return;
            }
        }
    }
}
