using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Core.Configuracao;
using DEB.Core.Motor;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Folhas de templates para tirar dúvidas com o engenheiro (pedido do usuário, 01/12/2026: "guardar isso em algum lugar para quando
/// precisarmos de novo"). Só roda com ARM_FOLHAS = arquivo JSON de casos; quem chama é <c>tools/folhas/folhas.ps1</c>, que ainda
/// converte em PNG, recorta e monta a página. Formato do arquivo:
/// <code>
/// { "titulo": "...", "folhas": [
///   { "nome": "t_grampo", "template": "viga-premoldada", "base": "outra folha (opcional)", "legenda": "texto da página",
///     "valores": { "B": "25", "Aba": "Dois lados (T invertido)", ... },
///     "recortes": [ { "nome": "bb", "caixa": [x0, y0, x1, y1], "legenda": "..." } ] } ] }
/// </code>
/// Valores digitados como texto (o número também é aceito). Saída: &lt;nome&gt;.svg, &lt;nome&gt;.html e avisos em &lt;nome&gt;.txt, ao lado
/// do arquivo de casos (ou em ARM_FOLHAS_SAIDA).
/// </summary>
public class FolhasParaConferirTests
{
    private const string Estilo = "<style>body{background:#fff;margin:0}svg{width:2600px;height:auto}.fx line,.fx polyline,.fx polygon,.fx path,.fx circle" +
        "{vector-effect:non-scaling-stroke;fill:none;stroke:#222;stroke-width:1}.fx text{fill:#000;font-family:Arial}" +
        ".fx .ar,.fx .ar2,.fx .ae2,.fx .brr,.fx .ad{stroke:#d22}.fx .cd{stroke:#22d}.fx .alca{stroke:#22a}</style>";

    [Fact]
    public void GerarFolhasDoArquivo()
    {
        string arq = Environment.GetEnvironmentVariable("ARM_FOLHAS");
        if (string.IsNullOrEmpty(arq)) return;
        string saida = Environment.GetEnvironmentVariable("ARM_FOLHAS_SAIDA");
        if (string.IsNullOrEmpty(saida)) saida = Path.GetDirectoryName(Path.GetFullPath(arq));
        Directory.CreateDirectory(saida);
        var casos = Json.LerArquivo(arq);
        var cfg = new ConfiguracaoArmadura();
        var lidos = new Dictionary<string, (ITemplateArmadura T, ValoresTemplate V)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in casos["folhas"].Itens)
        {
            string nome = f["nome"].Texto;
            ITemplateArmadura t;
            ValoresTemplate v;
            if (f.Tem("base") && lidos.TryGetValue(f["base"].Texto, out var b))
            {
                t = b.T;
                v = new ValoresTemplate(t.Parametros);
                foreach (var p in t.Parametros) v[p.Nome] = b.V[p.Nome];
            }
            else
            {
                string id = f.Tem("template") ? f["template"].Texto : "viga-premoldada";
                // o catálogo é preenchido pelo plugin: aqui os templates saem direto das classes do núcleo
                var todos = typeof(ITemplateArmadura).Assembly.GetTypes()
                    .Where(x => typeof(ITemplateArmadura).IsAssignableFrom(x) && !x.IsAbstract && x.GetConstructor(Type.EmptyTypes) != null)
                    .Select(x => (ITemplateArmadura)Activator.CreateInstance(x)).ToList();
                t = todos.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"Template \"{id}\" não existe ({string.Join(", ", todos.Select(x => x.Id))}).");
                v = new ValoresTemplate(t.Parametros);
            }
            if (f.Tem("valores"))
                foreach (var c in f["valores"].Campos)
                    v[c.Key] = c.Value.Tipo == TipoJson.Numero ? c.Value.Numero.ToString(CultureInfo.InvariantCulture) : c.Value.Texto;
            lidos[nome] = (t, v);
            var r = t.Gerar(v, cfg);
            File.WriteAllText(Path.Combine(saida, nome + ".txt"), string.Join(Environment.NewLine, r.Avisos), new UTF8Encoding(false));
            string svg = Documentacao.DesenhoSvg.Documento(new[] { Documentacao.DesenhoSvg.De(r, cfg) });
            File.WriteAllText(Path.Combine(saida, nome + ".svg"), svg, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(saida, nome + ".html"), "<!doctype html><meta charset=utf-8>" + Estilo + svg, new UTF8Encoding(false));
        }
    }
}
