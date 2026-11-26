using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Autodesk.Revit.DB;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DEB.Revit.Vigas
{
    /// <summary>
    /// Janela de análise de viga no Revit (D56): a MESMA página do núcleo que o CAD usa (<see cref="PaginaJanelaViga.Pagina"/>), num
    /// WebView2 (o do Revit), com o <see cref="ServicoJanelaViga"/> respondendo às mensagens. Janela modal dentro do comando: o
    /// levantamento das vigas lê o modelo no contexto da API.
    /// </summary>
    internal sealed class JanelaAnaliseViga : Window
    {
        private readonly WebView2 _web = new WebView2();
        private readonly ServicoJanelaViga _srv;
        public string Erro { get; private set; }

        public JanelaAnaliseViga(ServicoJanelaViga srv, string titulo)
        {
            _srv = srv;
            Title = "PCEB — Análise de viga" + (string.IsNullOrEmpty(titulo) ? "" : " · " + titulo);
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
                w.NavigateToString(PaginaJanelaViga.Pagina());
            }
            catch (Exception ex)
            {
                Erro = "Não foi possível abrir a janela (WebView2): " + ex.Message;
                Close();
            }
        }
    }

    /// <summary>
    /// O Revit como hospedeiro da janela (D56): as vigas são os grupos do comando "Vigas pré-moldadas" (D40: o mesmo levantamento,
    /// as cargas dos parâmetros PCEB_ da viga). A aplicação no modelo a partir da janela não está decidida (ver <see cref="MotivoSemAplicar"/>):
    /// o botão fica desabilitado com a explicação.
    /// </summary>
    internal sealed class HospedeiroRevit : IHospedeiroJanelaViga
    {
        private readonly Document _doc;
        public HospedeiroRevit(Document doc) { _doc = doc; }

        public string Nome => "Revit";
        public ConfiguracaoArmadura Configuracao { get; } = new ConfiguracaoArmadura();
        public bool PodeAplicar => false;
        public string RotuloAplicar => "COLOCAR NO REVIT";
        public string MotivoSemAplicar =>
            "No Revit, aplicar o resultado da janela no modelo ainda não está definido: o comando \"Vigas pré-moldadas\" arma pela viga " +
            "biapoiada (D40), e a janela usa outros dados (laje por área e vão de influência, modelos rotulado/semirrígido, coeficientes, " +
            "parâmetros da protensão) que não têm parâmetro no modelo. Para armar no Revit, use \"Vigas pré-moldadas\".";

        public List<DadosVigaJanela> Listar(List<string> avisos)
        {
            var l = new List<DadosVigaJanela>();
            if (_doc == null || _doc.IsFamilyDocument) { avisos.Add("Abra um projeto do Revit com vigas pré-moldadas."); return l; }
            var notas = new List<string>();
            List<GrupoViga> grupos = VigasPreMoldadas.Levantar(_doc, notas);
            foreach (GrupoViga g in grupos.Where(q => q.Base != null))
            {
                var c = g.Cargas;
                var v = g.Base;
                var lixo = new List<string>();
                var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, lixo);
                var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, lixo);
                var aba = TemplateVigaPreMoldada.LerAba(v, v.Numero("H"), v.Numero("L"), e, d, lixo);
                int lados = aba.Existe ? aba.Lados : 1;
                var ent = new EntradaAnaliseViga
                {
                    // D40: viga biapoiada (o semirrígido fica desligado; o engenheiro liga na janela)
                    Rotulado = true, Semirrigido = false,
                    VigaCP = c.G, VigaSC = c.Q, Torcao = c.Torcao, FckCapa = c.FckCapa,
                    // a carga na aba (por lado) volta como laje no total dos lados (vão de influência 1 m): a análise a devolve à aba
                    LajeCP = new CargaLaje { Valor = c.GAba * lados, VaoInfluencia = 1 },
                    LajeSC = new CargaLaje { Valor = c.QAba * lados, VaoInfluencia = 1 },
                    Pontuais = c.Concentradas.ToList(),
                    // apoio 0 no Revit = automático (furo do pino, meio do dente ou 10 cm)
                    ApoioE = c.ApoioE > 0 ? c.ApoioE : CalculoViga.ApoioAutomatico(e),
                    ApoioD = c.ApoioD > 0 ? c.ApoioD : CalculoViga.ApoioAutomatico(d),
                };
                var dv = new DadosVigaJanela { Id = "g:" + g.Marca, Origem = $"modelo do Revit ({g.Quantidade} peça{(g.Quantidade > 1 ? "s" : "")})", Valores = v, Entrada = ent };
                dv.Forma = DadosVigaJanela.FormaDe(v);
                l.Add(dv);
                foreach (string a in g.Avisos) avisos.Add($"{g.Marca}: {a}");
            }
            if (l.Count == 0) avisos.AddRange(notas.Take(5));
            return l;
        }

        public string Aplicar(DadosVigaJanela dados, CalculoJanelaViga calculo) => throw new InvalidOperationException(MotivoSemAplicar);

        public string SalvarArquivo(string nomeSugerido, string extensao, string conteudo)
        {
            var f = new Microsoft.Win32.SaveFileDialog
            {
                FileName = nomeSugerido, DefaultExt = "." + extensao, AddExtension = true, OverwritePrompt = true,
                Filter = extensao == "html" ? "Relatório HTML (*.html)|*.html" : "Projeto de vigas (*.json)|*.json",
            };
            string pasta = string.IsNullOrEmpty(_doc?.PathName) ? null : Path.GetDirectoryName(_doc.PathName);
            if (pasta != null && Directory.Exists(pasta)) f.InitialDirectory = pasta;
            if (f.ShowDialog() != true) return null;
            File.WriteAllText(f.FileName, conteudo, new System.Text.UTF8Encoding(false));
            return f.FileName;
        }

        public string AbrirArquivo(string extensao)
        {
            var f = new Microsoft.Win32.OpenFileDialog { Filter = "Projeto de vigas (*.json)|*.json|Todos (*.*)|*.*", CheckFileExists = true };
            return f.ShowDialog() == true ? File.ReadAllText(f.FileName, System.Text.Encoding.UTF8) : null;
        }
    }
}
