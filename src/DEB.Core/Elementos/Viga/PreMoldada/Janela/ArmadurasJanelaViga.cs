using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DEB.Core.Motor;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Aba ARMADURAS da janela de análise de viga (D63, item 2): reúne, em seções recolhíveis, todos os parâmetros de armadura do template
/// da viga pré-moldada. A lista sai das definições dos parâmetros (grupo, tipo, opções, unidade, mín./máx., descrição), sem cópia à
/// mão: parâmetro novo num grupo de armadura (ou com bitola, estribo, longitudinal… no nome) aparece sozinho. A página edita os
/// mesmos <c>viga.valores</c> que os cartões do formulário, e o cálculo segue pelo pedido "calcular" de sempre.
/// </summary>
public static class ArmadurasJanelaViga
{
    /// <summary>Grupos do template que são só armadura (prefixo do nome do grupo): cobrimentos, alças, longitudinal, estribos, aberturas.</summary>
    public static readonly string[] GruposInteiros = { "04.", "05.", "07.", "08.", "13." };

    /// <summary>Nos grupos mistos (aba, ressalto, 2º estágio, extremidades, protensão), o parâmetro é de armadura pelo nome.</summary>
    private static readonly Regex NomeArmadura = new Regex(@"Est[A-Z]|Long|Bitola|Grampo|Susp|PortaEstribo|SupNaPeca|LigCapa|Cordoalhas|Ramos|Soldad", RegexOptions.CultureInvariant);

    /// <summary>Ordem das seções na aba (prefixo do grupo) e o título de cada uma; grupo novo vai para o fim com o próprio nome.</summary>
    private static readonly (string Prefixo, string Id, string Titulo, string Se)[] Ordem =
    {
        ("07.", "long", "Armadura longitudinal (inferior, superior, pele, construtiva, negativa) e barras soldadas", ""),
        ("08.", "est", "Estribos da alma", ""),
        ("14.", "capa", "Porta-estribo e estribo da nervura (2º estágio)", "valores.SegEstagio==Sim"),
        ("10.", "aba", "Aba / consolo", "valores.Aba!=" + TemplateVigaPreMoldada.AbaSem),
        ("11.", "ress", "Ressalto e ligação com a capa", "valores.Ressalto!=" + TemplateVigaPreMoldada.RessaltoSem),
        ("03.", "dentes", "Dentes Gerber e cantoneira inferior (grampos)", ""),
        ("13.", "abert", "Aberturas na alma", ""),
        ("05.", "alcas", "Alças de içamento", "valores.Alcas==Sim"),
        ("09.", "prot", "Protensão (cordoalhas)", "valores.Protendida==Sim"),
        ("04.", "cob", "Cobrimentos", ""),
    };

    /// <summary>
    /// Parâmetros de fora dos grupos de armadura que a aba mostra junto, com a seção: o dente Gerber de cada ponta (a armadura dele vem
    /// do catálogo) e o a/c ≤ 0,45, que reduz o cobrimento mínimo (NBR 9062).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Extras = new Dictionary<string, string>
    {
        ["ExtE"] = "dentes", ["ExtD"] = "dentes", ["AguaCimento045"] = "cob",
    };

    /// <summary>Bitolas comerciais de barra (NBR 7480) e de cordoalha (NBR 7483) oferecidas nos parâmetros do tipo bitola.</summary>
    public static readonly double[] BitolasBarra = { 5, 6.3, 8, 10, 12.5, 16, 20, 22, 25, 32 };
    public static readonly double[] BitolasCordoalha = { 9.5, 12.7, 15.2 };

    /// <summary>O parâmetro é de armadura (entra na aba)?</summary>
    public static bool EhArmadura(ParametroTemplate p) =>
        GruposInteiros.Any(g => p.Grupo.StartsWith(g, StringComparison.Ordinal)) || p.Tipo == TipoParametro.Bitola || NomeArmadura.IsMatch(p.Nome);

    /// <summary>Seções da aba: (id, título, condição, parâmetros), na ordem da tela.</summary>
    public static List<(string Id, string Titulo, string Se, List<ParametroTemplate> Parametros)> Secoes(IReadOnlyList<ParametroTemplate> par = null)
    {
        par ??= new TemplateVigaPreMoldada().Parametros;
        var lista = par.Where(EhArmadura).ToList();
        var r = new List<(string, string, string, List<ParametroTemplate>)>();
        foreach (var (pre, id, tit, se) in Ordem)
        {
            var ps = par.Where(p => Extras.TryGetValue(p.Nome, out var sec) ? sec == id : EhArmadura(p) && p.Grupo.StartsWith(pre, StringComparison.Ordinal)).ToList();
            if (ps.Count > 0) r.Add((id, tit, se, ps));
        }
        // grupos que não estão na ordem (parâmetro de armadura num grupo novo): no fim, com o nome do grupo
        lista = lista.Where(p => !Extras.ContainsKey(p.Nome)).ToList();
        foreach (var g in lista.Select(p => p.Grupo).Distinct().Where(g => !Ordem.Any(o => g.StartsWith(o.Prefixo, StringComparison.Ordinal))))
            r.Add(("g" + r.Count, g, "", lista.Where(p => p.Grupo == g).ToList()));
        return r;
    }

    /// <summary>Opções de um parâmetro do tipo bitola: as comerciais entre o mínimo e o máximo (cordoalha nas alças).</summary>
    public static List<string> OpcoesBitola(ParametroTemplate p)
    {
        bool cord = p.Nome == "AlcaBitola" || p.Rotulo.IndexOf("cordoalha", StringComparison.OrdinalIgnoreCase) >= 0;
        return (cord ? BitolasCordoalha : BitolasBarra).Where(b => b >= p.Minimo - 1e-9 && b <= p.Maximo + 1e-9).Select(b => Fmt.N(b, "0.#")).ToList();
    }

    private static string Tipo(TipoParametro t) => t switch
    {
        TipoParametro.Numero => "numero", TipoParametro.Inteiro => "inteiro", TipoParametro.Texto => "texto", TipoParametro.Opcao => "opcao",
        TipoParametro.Bitola => "bitola", TipoParametro.SimNao => "simnao", _ => "tabela",
    };

    private static ValorJson Textos(IEnumerable<string> l) { var a = ValorJson.NovaLista(); foreach (var s in l) a.Adicionar(ValorJson.De(s)); return a; }

    /// <summary>Definição de um parâmetro para a página (o que ela precisa para montar o campo e validar).</summary>
    public static ValorJson ParametroJson(ParametroTemplate p)
    {
        var o = ValorJson.NovoObjeto()
            .Definir("nome", p.Nome).Definir("rotulo", p.Rotulo).Definir("grupo", p.Grupo).Definir("tipo", Tipo(p.Tipo))
            .Definir("unidade", p.Unidade ?? "").Definir("descricao", p.Descricao ?? "").Definir("padrao", p.Padrao ?? "");
        string vazio = TextoVazio(p);
        if (vazio != null) o.Definir("vazio", vazio);
        if (!double.IsInfinity(p.Minimo)) o.Definir("min", p.Minimo);
        if (!double.IsInfinity(p.Maximo)) o.Definir("max", p.Maximo);
        if (p.Tipo == TipoParametro.Opcao) o.Definir("opcoes", Textos(p.Opcoes));
        if (p.Tipo == TipoParametro.Bitola) o.Definir("opcoes", Textos(OpcoesBitola(p)));
        if (p.Tipo == TipoParametro.Tabela)
        {
            o.Definir("nomeItem", p.NomeItem ?? "linha");
            var cs = ValorJson.NovaLista();
            foreach (var c in p.Colunas)
            {
                var q = ValorJson.NovoObjeto().Definir("nome", c.Nome).Definir("rotulo", c.Rotulo).Definir("tipo", Tipo(c.Tipo)).Definir("padrao", c.Padrao ?? "")
                    .Definir("largura", c.Largura);
                if (c.Tipo == TipoParametro.Opcao) q.Definir("opcoes", Textos(c.Opcoes));
                cs.Adicionar(q);
            }
            o.Definir("colunas", cs);
        }
        return o;
    }

    /// <summary>
    /// Número ou bitola de padrão vazio (D70: estribo da nervura, b,2ºestágio, mesas): o campo aceita vazio, que tem significado próprio. Devolve
    /// o texto do vazio para a página — o que vem depois de "vazio = " no rótulo ("a do estribo da peça") ou "vazio" — ou null (não aceita).
    /// </summary>
    public static string TextoVazio(ParametroTemplate p)
    {
        if (!string.IsNullOrEmpty(p.Padrao) || !(p.Tipo == TipoParametro.Numero || p.Tipo == TipoParametro.Inteiro || p.Tipo == TipoParametro.Bitola)) return null;
        var m = Regex.Match(p.Rotulo ?? "", @"\(vazio\s*=\s*([^)]*)\)");
        return m.Success ? "= " + m.Groups[1].Value.Trim() : "vazio";
    }

    /// <summary>A aba inteira para a página: [{id, titulo, se, parametros: [...]}] e, à parte, a armadura dos dentes do catálogo (só leitura).</summary>
    public static ValorJson Json(IReadOnlyList<ParametroTemplate> par = null, IReadOnlyList<TipoDente> catalogo = null)
    {
        var o = ValorJson.NovoObjeto();
        var secs = ValorJson.NovaLista();
        foreach (var (id, tit, se, ps) in Secoes(par))
        {
            var l = ValorJson.NovaLista();
            foreach (var p in ps) l.Adicionar(ParametroJson(p));
            secs.Adicionar(ValorJson.NovoObjeto().Definir("id", id).Definir("titulo", tit).Definir("se", se).Definir("parametros", l));
        }
        o.Definir("secoes", secs);
        // a armadura do dente (tirante, suspensão, costura, grampo, estribos Gerber) é do catálogo de dentes, não da viga (D63, item 3)
        var dts = ValorJson.NovaLista();
        foreach (var t in catalogo ?? TemplateVigaPreMoldada.CatalogoDentes) dts.Adicionar(ValorJson.NovoObjeto().Definir("nome", t.Nome).Definir("armadura", ResumoDente(t)));
        o.Definir("dentes", dts);
        return o;
    }

    /// <summary>Armadura de um dente do catálogo em uma linha ("tirante 3 ø16 C=200 · suspensão 5 ø10 c/5 · …").</summary>
    public static string ResumoDente(TipoDente t)
    {
        string N(double x) => Fmt.N(x, "0.#");
        return string.Join(" · ", new[]
        {
            $"{t.Resumo} cm",
            $"tirante {t.TiranteQtd} ø{N(t.TiranteBitola)} C={N(t.TiranteComp)}",
            $"suspensão {t.SuspQtd} ø{N(t.SuspBitola)} c/{N(t.SuspEsp)}",
            $"estribos do dente {t.EstGerberQtd} ø{N(t.EstGerberBitola)}",
            $"grampo {t.GrampoQtd} ø{N(t.GrampoBitola)} perna {N(t.GrampoPerna)}",
            $"costura {t.CosturaQtd} ø{N(t.CosturaBitola)} perna {N(t.CosturaPerna)}",
        });
    }

    /// <summary>
    /// O que a aba grava num valor (a mesma regra da página): número em texto invariante (vírgula aceita), conferido contra o mínimo e o
    /// máximo e, no inteiro, sem casas; opção só da lista; sim/não. Devolve o erro (null = gravou em <paramref name="v"/>).
    /// </summary>
    public static string Aplicar(ValoresTemplate v, ParametroTemplate p, string texto)
    {
        string s = (texto ?? "").Trim();
        switch (p.Tipo)
        {
            case TipoParametro.Numero:
            case TipoParametro.Inteiro:
            case TipoParametro.Bitola:
            {
                // padrão vazio (D70): o vazio vale (= o estribo da peça, automático…)
                if (s.Length == 0 && TextoVazio(p) != null) { v[p.Nome] = ""; return null; }
                if (!double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double x)) return $"{p.Rotulo}: informe um número.";
                if (p.Tipo == TipoParametro.Inteiro && Math.Abs(x - Math.Round(x)) > 1e-9) return $"{p.Rotulo}: informe um número inteiro.";
                if (x < p.Minimo - 1e-9) return $"{p.Rotulo}: o mínimo é {Fmt.N(p.Minimo, "0.###")}.";
                if (x > p.Maximo + 1e-9) return $"{p.Rotulo}: o máximo é {Fmt.N(p.Maximo, "0.###")}.";
                v[p.Nome] = Fmt.N(x, "0.######");
                return null;
            }
            case TipoParametro.Opcao:
                if (p.Opcoes.Count > 0 && !p.Opcoes.Contains(s)) return $"{p.Rotulo}: escolha uma das opções.";
                v[p.Nome] = s; return null;
            case TipoParametro.SimNao:
                v[p.Nome] = s == "Sim" || s == "1" || s.Equals("true", StringComparison.OrdinalIgnoreCase) ? "Sim" : "Não"; return null;
            default:
                v[p.Nome] = texto ?? ""; return null;
        }
    }
}
