using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>
/// A página da janela de análise de pilar (D75): HTML, CSS e JavaScript como recursos incorporados do núcleo, o mesmo conjunto para o CAD
/// e o Revit. <see cref="Pagina"/> é a página do hospedeiro; <see cref="Demonstracao"/>, a página com os exemplos já calculados.
/// </summary>
public static class PaginaJanelaPilar
{
    private static string Recurso(string nome)
    {
        using Stream s = typeof(PaginaJanelaPilar).GetTypeInfo().Assembly.GetManifestResourceStream(nome)
            ?? throw new InvalidOperationException("Recurso da janela não encontrado: " + nome);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public static string Html() => Recurso("DEB.Core.JanelaPilar.html");
    public static string ScriptInterface() => Recurso("DEB.Core.JanelaPilar.js");
    public static string Script3D() => Recurso("DEB.Core.JanelaPilar3D.js");

    public static string Pagina() => Montar("");

    private static string Montar(string demo)
    {
        string h = Html();
        foreach (var (k, v) in new[] { ("/*__DEMO__*/", demo), ("/*__3D__*/", Script3D()), ("/*__UI__*/", ScriptInterface()) })
        {
            if (h.IndexOf(k, StringComparison.Ordinal) < 0) throw new InvalidOperationException("Página sem o marcador " + k);
            if (v.IndexOf("</script", StringComparison.OrdinalIgnoreCase) >= 0) throw new InvalidOperationException("Trecho com </script>: " + k);
            h = h.Replace(k, v);
        }
        return h;
    }

    /// <summary>Página de demonstração: os pilares de exemplo calculados pelo núcleo, gravados em window.PCEB_DEMO (editar não recalcula).</summary>
    public static string Demonstracao(IEnumerable<DadosPilarJanela> pilares = null)
    {
        var host = new HospedeiroDemonstracaoPilar((pilares ?? ExemplosJanelaPilar.Pilares()).ToList());
        var srv = new ServicoJanelaPilar(host);
        var ini = Json.Ler(srv.Receber("{\"id\":1,\"pedido\":\"inicio\"}"));
        var ent = ValorJson.NovoObjeto();
        var res = ValorJson.NovoObjeto();
        foreach (var p in ini["pilares"].Itens)
        {
            var pedido = ValorJson.NovoObjeto().Definir("id", 2).Definir("pedido", "calcular").Definir("pilar", p);
            var r = Json.Ler(srv.Receber(Json.Gravar(pedido, false)));
            if (r["ok"]?.Booleano != true) continue;
            ent.Definir(p["id"].Texto, p);
            res.Definir(p["id"].Texto, r["resultado"]);
        }
        var demo = ValorJson.NovoObjeto().Definir("inicio", ini).Definir("entradas", ent).Definir("resultados", res);
        return Montar("window.PCEB_DEMO = " + Json.Gravar(demo, false).Replace("</", @"<\/") + ";");
    }
}

/// <summary>Hospedeiro da demonstração e dos testes: lista fixa, sem desenho para aplicar e sem diálogos.</summary>
public sealed class HospedeiroDemonstracaoPilar : IHospedeiroJanelaPilar
{
    private List<DadosPilarJanela> _pilares;
    public HospedeiroDemonstracaoPilar(List<DadosPilarJanela> pilares) { _pilares = pilares; }
    public string Nome => "demonstração";
    public List<DadosPilarJanela> Listar(List<string> avisos) => _pilares.Select(p => p.Copia()).ToList();
    public string Guardar(List<DadosPilarJanela> pilares) { _pilares = pilares.Select(p => p.Copia()).ToList(); return null; }
    public bool PodeAplicar => false;
    public string RotuloAplicar => "COLOCAR NO CAD";
    public string MotivoSemAplicar => "O detalhamento e o “Colocar no CAD” do pilar vêm na próxima etapa.";
    public string Aplicar(DadosPilarJanela dados, CalculoJanelaPilar calculo) => throw new InvalidOperationException(MotivoSemAplicar);
    public string Salvo { get; private set; }
    public string ParaAbrir { get; set; }
    public string SalvarArquivo(string nomeSugerido, string extensao, string conteudo) { Salvo = conteudo; return Path.Combine(Path.GetTempPath(), nomeSugerido); }
    public string AbrirArquivo(string extensao) => ParaAbrir;
}
