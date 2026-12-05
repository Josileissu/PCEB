using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Autodesk.Revit.DB;
using DEB.Core.Elementos.Pilar.Janela;
using DEB.Core.Motor;
using DEB.Core.Persistencia;
using DEB.Revit.Precast;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DEB.Revit.Pilares
{
    /// <summary>
    /// Janela de análise de pilar no Revit (D75, item 5 de 05/12/2026): a MESMA página do núcleo que o CAD usa (<see cref="PaginaJanelaPilar.Pagina"/>),
    /// num WebView2, com o <see cref="ServicoJanelaPilar"/> respondendo às mensagens. Janela modal dentro do comando (o levantamento lê o
    /// modelo no contexto da API), como a da viga.
    /// </summary>
    internal sealed class JanelaAnalisePilar : Window
    {
        private readonly WebView2 _web = new WebView2();
        private readonly ServicoJanelaPilar _srv;
        public string Erro { get; private set; }

        public JanelaAnalisePilar(ServicoJanelaPilar srv, string titulo)
        {
            _srv = srv;
            Title = "PCEB — Análise de pilar" + (string.IsNullOrEmpty(titulo) ? "" : " · " + titulo);
            Width = 1600; Height = 960; MinWidth = 1000; MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Content = _web;
            Loaded += async (s, e) => await Iniciar();
        }

        private async Task Iniciar()
        {
            try
            {
                string dados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCEB", "WebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, dados);
                await _web.EnsureCoreWebView2Async(env);
                CoreWebView2 w = _web.CoreWebView2;
                w.Settings.AreDevToolsEnabled = false;
                w.Settings.IsStatusBarEnabled = false;
                w.Settings.AreDefaultContextMenusEnabled = false;
                w.WebMessageReceived += (s, e) =>
                {
                    string m = e.TryGetWebMessageAsString() ?? "";
                    Cursor = System.Windows.Input.Cursors.Wait;
                    try { w.PostWebMessageAsString(_srv.Receber(m)); }
                    finally { Cursor = null; }
                };
                w.NavigateToString(PaginaJanelaPilar.Pagina());
            }
            catch (Exception ex)
            {
                Erro = "Não foi possível abrir a janela (WebView2): " + ex.Message;
                Close();
            }
        }
    }

    /// <summary>
    /// O Revit como hospedeiro da janela do pilar: a lista guardada pela janela (arquivo JSON por projeto em %AppData%\PCEB\JanelaPilar,
    /// pelo caminho do .rvt — o modelo não é alterado) mais os pilares do modelo que ainda não estão nela, pelo nome (o levantamento do
    /// "Conferir peças"/exportação para o CAD, <see cref="FolhaPilarJanela.DePeca"/>). Travamentos e cargas ficam para digitar. Aplicar no
    /// modelo não está definido: para armar no Revit, "Pilares pré-moldados".
    /// </summary>
    internal sealed class HospedeiroRevitPilar : IHospedeiroJanelaPilar
    {
        private readonly Document _doc;
        public HospedeiroRevitPilar(Document doc) { _doc = doc; }

        public string Nome => "Revit";
        public bool PodeAplicar => false;
        public string RotuloAplicar => "COLOCAR NO REVIT";
        public string MotivoSemAplicar =>
            "No Revit, aplicar o resultado da janela no modelo ainda não está definido: para armar os pilares no modelo, use \"Pilares pré-moldados\". " +
            "A janela guarda a lista dela (travamentos, cargas, armadura) fora do modelo, por projeto.";

        /// <summary>Arquivo da lista da janela deste projeto (null = projeto ainda não salvo).</summary>
        internal string Arquivo()
        {
            string chave = string.IsNullOrEmpty(_doc?.PathName) ? null : _doc.PathName;
            if (chave == null) return null;
            string h;
            using (var sha = SHA1.Create()) h = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(chave.ToLowerInvariant()))).Replace("-", "").Substring(0, 16);
            string pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PCEB", "JanelaPilar");
            return Path.Combine(pasta, Path.GetFileNameWithoutExtension(chave) + "_" + h + ".json");
        }

        public List<DadosPilarJanela> Listar(List<string> avisos)
        {
            var l = new List<DadosPilarJanela>();
            if (_doc == null || _doc.IsFamilyDocument) { avisos.Add("Abra um projeto do Revit com pilares pré-moldados."); return l; }
            try
            {
                string arq = Arquivo();
                if (arq == null) avisos.Add("Projeto ainda não salvo: a lista da janela não fica guardada.");
                else if (File.Exists(arq))
                {
                    var o = Json.Ler(File.ReadAllText(arq, Encoding.UTF8));
                    if (o["pilares"] != null && o["pilares"].EhLista) foreach (var p in o["pilares"].Itens) l.Add(ContratoJanelaPilar.DeJson(p));
                }
            }
            catch (Exception ex) { avisos.Add("Não foi possível ler a lista guardada da janela: " + ex.Message); }
            try
            {
                var nomes = new HashSet<string>(l.Select(p => (p.Nome ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
                var arqPecas = PrecastExport.Build(_doc);
                var novos = new List<string>();
                foreach (var pc in arqPecas.Pilares)
                {
                    if (!nomes.Add((pc.Marca ?? "").Trim())) continue;
                    var d = FolhaPilarJanela.DePeca(pc, avisos);
                    d.Quantidade = pc.Quantidade;
                    l.Add(d);
                    novos.Add(d.Nome);
                }
                if (novos.Count > 0)
                    avisos.Add($"{novos.Count} pilar(es) do modelo ({string.Join(", ", novos)}): confira os travamentos dos níveis e digite as cargas.");
                if (l.Count == 0) avisos.AddRange(arqPecas.Notas.Take(5));
            }
            catch (Exception ex) { avisos.Add("Não foi possível levantar os pilares do modelo: " + ex.Message); }
            return l;
        }

        public string Guardar(List<DadosPilarJanela> pilares)
        {
            string arq = Arquivo();
            if (arq == null) return null;
            try
            {
                var o = ValorJson.NovoObjeto().Definir("app", "PCEB").Definir("versao", 1).Definir("projeto", Path.GetFileName(_doc.PathName));
                var ps = ValorJson.NovaLista();
                foreach (var p in pilares) ps.Adicionar(ContratoJanelaPilar.ParaJson(p));
                o.Definir("pilares", ps);
                Directory.CreateDirectory(Path.GetDirectoryName(arq));
                File.WriteAllText(arq, Json.Gravar(o, indentado: false), new UTF8Encoding(false));
                return null;
            }
            catch (Exception ex) { return "Não foi possível guardar a lista: " + ex.Message; }
        }

        public string Aplicar(DadosPilarJanela dados, CalculoJanelaPilar calculo) => throw new InvalidOperationException(MotivoSemAplicar);

        public string SalvarArquivo(string nomeSugerido, string extensao, string conteudo)
        {
            var f = new Microsoft.Win32.SaveFileDialog
            {
                FileName = nomeSugerido, DefaultExt = "." + extensao, AddExtension = true, OverwritePrompt = true,
                Filter = extensao == "html" ? "Relatório HTML (*.html)|*.html" : "Projeto de pilares (*.json)|*.json",
            };
            string pasta = string.IsNullOrEmpty(_doc?.PathName) ? null : Path.GetDirectoryName(_doc.PathName);
            if (pasta != null && Directory.Exists(pasta)) f.InitialDirectory = pasta;
            if (f.ShowDialog() != true) return null;
            File.WriteAllText(f.FileName, conteudo, new UTF8Encoding(false));
            return f.FileName;
        }

        public string AbrirArquivo(string extensao)
        {
            var f = new Microsoft.Win32.OpenFileDialog { Filter = "Projeto de pilares (*.json)|*.json|Todos (*.*)|*.*", CheckFileExists = true };
            return f.ShowDialog() == true ? File.ReadAllText(f.FileName, Encoding.UTF8) : null;
        }
    }
}
