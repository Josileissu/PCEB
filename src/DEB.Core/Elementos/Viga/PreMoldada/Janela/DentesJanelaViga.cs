using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// O hospedeiro que guarda o catálogo de dentes do usuário (o CAD, na configuração dele). Opcional: sem ela, o catálogo editado na
/// janela vale só até fechar o programa.
/// </summary>
public interface IHospedeiroDentesViga
{
    /// <summary>Grava o catálogo e devolve a mensagem para a página.</summary>
    string GravarDentes(List<TipoDente> catalogo);
}

/// <summary>
/// Janela de dentes Gerber e consolos da viga (D63, item 3; D67): o catálogo de dentes para a página (campos, desenho e verificações
/// de cada ponta), a leitura e a validação do que ela devolve, e a aba/consolo lateral da viga (parâmetros do grupo 10, seção e
/// verificações). A página só mostra e devolve; o desenho e as regras são do núcleo (D26).
/// </summary>
public static class DentesJanelaViga
{
    /// <summary>Um campo do tipo de dente na página.</summary>
    public sealed class Campo
    {
        public string Nome, Rotulo, Grupo, Tipo, Unidade;
        public double Min, Max;
        /// <summary>Campo de armadura: só é editado com "armadura fixa" marcada (senão a análise calcula).</summary>
        public bool Armadura;
        public Func<TipoDente, object> Ler;
        public Action<TipoDente, ValorJson> Gravar;
    }

    private const string GForma = "Forma", GTir = "Tirante", GSusp = "Suspensão", GCost = "Costura", GGer = "Estribos do dente", GGra = "Grampo";

    private static double Num(ValorJson j) => j == null ? 0 : j.Tipo == TipoJson.Numero ? j.Numero
        : double.TryParse((j.Texto ?? "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : double.NaN;

    private static Campo N(string nome, string rotulo, string grupo, string un, double min, double max, Func<TipoDente, double> ler, Action<TipoDente, double> gravar,
        string tipo = "numero") => new Campo
    {
        Nome = nome, Rotulo = rotulo, Grupo = grupo, Tipo = tipo, Unidade = un, Min = min, Max = max, Armadura = grupo != GForma,
        Ler = t => ler(t), Gravar = (t, j) => gravar(t, Num(j)),
    };
    private static Campo I(string nome, string rotulo, string grupo, int max, Func<TipoDente, int> ler, Action<TipoDente, int> gravar) =>
        N(nome, rotulo, grupo, "", 0, max, t => ler(t), (t, x) => gravar(t, double.IsNaN(x) ? -1 : (int)Math.Round(x)), "inteiro");
    private static Campo B(string nome, string rotulo, string grupo, Func<TipoDente, double> ler, Action<TipoDente, double> gravar) =>
        N(nome, rotulo, grupo, "mm", 5, 32, ler, gravar, "bitola");

    /// <summary>Os campos do tipo de dente, na ordem da tela (nome = propriedade de <see cref="TipoDente"/>).</summary>
    public static readonly IReadOnlyList<Campo> Campos = new[]
    {
        N("Altura", "Altura do dente", GForma, "cm", 5, 500, t => t.Altura, (t, x) => t.Altura = x),
        N("Comprimento", "Comprimento do dente", GForma, "cm", 5, 300, t => t.Comprimento, (t, x) => t.Comprimento = x),
        B("TiranteBitola", "Bitola", GTir, t => t.TiranteBitola, (t, x) => t.TiranteBitola = x),
        I("TiranteQtd", "Barras", GTir, 20, t => t.TiranteQtd, (t, x) => t.TiranteQtd = x),
        N("TiranteComp", "Comprimento", GTir, "cm", 10, 1500, t => t.TiranteComp, (t, x) => t.TiranteComp = x),
        B("SuspBitola", "Bitola", GSusp, t => t.SuspBitola, (t, x) => t.SuspBitola = x),
        I("SuspQtd", "Estribos", GSusp, 30, t => t.SuspQtd, (t, x) => t.SuspQtd = x),
        N("SuspEsp", "Espaçamento (sem o trecho d/4)", GSusp, "cm", 2, 50, t => t.SuspEsp, (t, x) => t.SuspEsp = x),
        B("CosturaBitola", "Bitola", GCost, t => t.CosturaBitola, (t, x) => t.CosturaBitola = x),
        I("CosturaQtd", "Níveis (U)", GCost, 12, t => t.CosturaQtd, (t, x) => t.CosturaQtd = x),
        N("CosturaPerna", "Perna", GCost, "cm", 10, 1000, t => t.CosturaPerna, (t, x) => t.CosturaPerna = x),
        B("EstGerberBitola", "Bitola", GGer, t => t.EstGerberBitola, (t, x) => t.EstGerberBitola = x),
        I("EstGerberQtd", "Estribos", GGer, 30, t => t.EstGerberQtd, (t, x) => t.EstGerberQtd = x),
        B("GrampoBitola", "Bitola", GGra, t => t.GrampoBitola, (t, x) => t.GrampoBitola = x),
        I("GrampoQtd", "Grampos (U)", GGra, 20, t => t.GrampoQtd, (t, x) => t.GrampoQtd = x),
        N("GrampoPerna", "Perna", GGra, "cm", 10, 1000, t => t.GrampoPerna, (t, x) => t.GrampoPerna = x),
    };

    private static ValorJson Textos(IEnumerable<string> l) { var a = ValorJson.NovaLista(); foreach (var s in l) a.Adicionar(ValorJson.De(s)); return a; }

    /// <summary>Definição dos campos para a página (as bitolas com as comerciais do intervalo).</summary>
    public static ValorJson CamposJson()
    {
        var l = ValorJson.NovaLista();
        foreach (var c in Campos)
        {
            var o = ValorJson.NovoObjeto().Definir("nome", c.Nome).Definir("rotulo", c.Rotulo).Definir("grupo", c.Grupo).Definir("tipo", c.Tipo)
                .Definir("unidade", c.Unidade).Definir("min", c.Min).Definir("max", c.Max).Definir("armadura", c.Armadura);
            if (c.Tipo == "bitola")
                o.Definir("opcoes", Textos(ArmadurasJanelaViga.BitolasBarra.Where(b => b >= c.Min - 1e-9 && b <= c.Max + 1e-9).Select(b => Fmt.N(b, "0.#"))));
            l.Adicionar(o);
        }
        return l;
    }

    /// <summary>Um tipo de dente para a página: nome, descrição, armadura fixa, os campos (números) e o resumo da armadura.</summary>
    public static ValorJson ParaJson(TipoDente t)
    {
        var o = ValorJson.NovoObjeto().Definir("Nome", t.Nome ?? "").Definir("Descricao", t.Descricao ?? "").Definir("ArmaduraFixa", t.ArmaduraFixa);
        foreach (var c in Campos)
        {
            object x = c.Ler(t);
            if (x is int i) o.Definir(c.Nome, i); else o.Definir(c.Nome, (double)x);
        }
        return o.Definir("resumo", ArmadurasJanelaViga.ResumoDente(t));
    }

    /// <summary>Lê um tipo devolvido pela página; campo ausente fica com o padrão do catálogo. Número inválido vira NaN/−1 (a validação acusa).</summary>
    public static TipoDente DeJson(ValorJson j)
    {
        if (j == null || j.Tipo != TipoJson.Objeto) throw new ArgumentException("Tipo de dente inválido.");
        var t = new TipoDente
        {
            Nome = (j["Nome"]?.Texto ?? "").Trim(), Descricao = (j["Descricao"]?.Texto ?? "").Trim(), ArmaduraFixa = j["ArmaduraFixa"]?.Booleano == true,
        };
        foreach (var c in Campos) if (j.Tem(c.Nome)) c.Gravar(t, j[c.Nome]);
        return t;
    }

    /// <summary>Erros de um tipo (vazio = válido): nome, limites de cada campo, bitolas comerciais.</summary>
    public static List<string> Validar(TipoDente t)
    {
        var e = new List<string>();
        string quem = string.IsNullOrWhiteSpace(t.Nome) ? "Dente sem nome" : t.Nome;
        if (string.IsNullOrWhiteSpace(t.Nome)) e.Add("Há um dente sem nome.");
        else if (t.Nome.Equals(TemplateVigaPreMoldada.Reta, StringComparison.OrdinalIgnoreCase)) e.Add($"\"{TemplateVigaPreMoldada.Reta}\" é a ponta sem dente: use outro nome.");
        foreach (var c in Campos)
        {
            double x = Convert.ToDouble(c.Ler(t), CultureInfo.InvariantCulture);
            string r = $"{quem}: {c.Grupo.ToLowerInvariant()}, {c.Rotulo.ToLowerInvariant()}";
            if (double.IsNaN(x) || x < 0) { e.Add($"{r}: informe um número."); continue; }
            // quantidade zero = sem aquela armadura; com ela, a bitola e as medidas valem
            if (x < c.Min - 1e-9) e.Add($"{r}: o mínimo é {Fmt.Virgula(c.Min, "0.#")}{(c.Unidade.Length > 0 ? " " + c.Unidade : "")}.");
            else if (x > c.Max + 1e-9) e.Add($"{r}: o máximo é {Fmt.Virgula(c.Max, "0.#")}{(c.Unidade.Length > 0 ? " " + c.Unidade : "")}.");
            else if (c.Tipo == "bitola" && !ArmadurasJanelaViga.BitolasBarra.Any(b => Math.Abs(b - x) < 1e-6)) e.Add($"{r}: ø{Fmt.Virgula(x, "0.#")} não é bitola comercial.");
        }
        return e;
    }

    /// <summary>Lê e valida o catálogo inteiro devolvido pela página. Lança <see cref="ArgumentException"/> com os erros.</summary>
    public static List<TipoDente> LerCatalogo(ValorJson lista)
    {
        if (lista == null || !lista.EhLista) throw new ArgumentException("gravarDentes: falta a lista \"catalogo\".");
        var cat = new List<TipoDente>();
        for (int i = 0; i < lista.Quantidade; i++) cat.Add(DeJson(lista[i]));
        var erros = cat.SelectMany(Validar).ToList();
        foreach (var g in cat.Where(t => !string.IsNullOrWhiteSpace(t.Nome)).GroupBy(t => t.Nome, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            erros.Add($"Há {g.Count()} dentes com o nome \"{g.Key}\".");
        if (erros.Count > 0) throw new ArgumentException(string.Join(" ", erros.Distinct().Take(8)));
        return cat;
    }

    /// <summary>O tipo com o desenho dele na ponta de uma viga com os valores <paramref name="v"/>.</summary>
    public static ValorJson Desenhado(TipoDente t, ValoresTemplate v)
    {
        var o = ParaJson(t);
        PorDesenho(o, t, v);
        return o;
    }

    /// <summary>Acrescenta "svg", "legenda" [{cls, texto}] e "avisos" do desenho do dente.</summary>
    public static void PorDesenho(ValorJson o, TipoDente t, ValoresTemplate v)
    {
        var (svg, leg, avisos) = DesenhoDenteSvg.Elevacao(t, v);
        var l = ValorJson.NovaLista();
        foreach (var (cls, texto) in leg) l.Adicionar(ValorJson.NovoObjeto().Definir("cls", cls).Definir("texto", texto));
        o.Definir("svg", svg).Definir("legenda", l).Definir("avisos", Textos(avisos));
    }

    /// <summary>O assunto de uma verificação: o grupo sem o prefixo da origem ("Cálculo — Dente esquerda" → "Dente esquerda").</summary>
    private static string Assunto(ResultadoVerificacao x)
    {
        int i = x.Grupo.IndexOf(" — ", StringComparison.Ordinal);
        return i < 0 ? x.Grupo : x.Grupo.Substring(i + 3);
    }

    private static ValorJson VerificacoesJson(IEnumerable<ResultadoVerificacao> l)
    {
        var a = ValorJson.NovaLista();
        foreach (var x in l)
            a.Adicionar(ValorJson.NovoObjeto().Definir("codigo", x.Codigo).Definir("grupo", x.Grupo).Definir("descricao", x.Descricao)
                .Definir("valor", x.Valor).Definir("limite", x.Limite).Definir("dica", x.Dica ?? "")
                .Definir("sit", x.Situacao == SituacaoVerificacao.Ok ? "ok" : x.Situacao == SituacaoVerificacao.NaoAtende ? "nao" : "conf")
                .Definir("situacao", RespostaJanelaViga.Situacao(x.Situacao)));
        return a;
    }

    /// <summary>
    /// Tudo o que a janela de dentes e consolos mostra de uma viga: o catálogo (com o desenho de cada tipo nesta viga), os dentes que a
    /// análise calculou para as pontas, as pontas, a aba/consolo e as verificações desses assuntos. <paramref name="c"/> = o cálculo da
    /// viga (null quando ela não calcula: a janela abre só com o catálogo, desenhado com os valores <paramref name="valores"/>).
    /// </summary>
    public static void Responder(ValorJson resp, CalculoJanelaViga c, ValoresTemplate valores, IReadOnlyList<TipoDente> catalogo)
    {
        var v = c?.Calculo.Proposta ?? valores;
        var cat = ValorJson.NovaLista();
        foreach (var t in catalogo) cat.Adicionar(Desenhado(t, v));
        resp.Definir("catalogo", cat).Definir("campos", CamposJson());
        resp.Definir("pontas", ValorJson.NovoObjeto().Definir("e", valores["ExtE"]).Definir("d", valores["ExtD"]));
        var calc = ValorJson.NovaLista();
        if (c != null)
            foreach (var t in c.Calculo.DentesPropostos)
            {
                var o = Desenhado(t, v);
                var pontas = new List<string>();
                if (c.Calculo.DenteE == t.Nome) pontas.Add("e");
                if (c.Calculo.DenteD == t.Nome) pontas.Add("d");
                calc.Adicionar(o.Definir("pontas", Textos(pontas)));
            }
        resp.Definir("calculados", calc);
        var ver = c == null ? new List<ResultadoVerificacao>() : RespostaJanelaViga.Verificacoes(c);
        resp.Definir("verificacoes", VerificacoesJson(ver.Where(x => Assunto(x).StartsWith("Dente", StringComparison.Ordinal))));
        resp.Definir("consolo", Consolo(c, valores, ver));
    }

    /// <summary>Parâmetros da aba/consolo que a janela edita: os do grupo 10 menos o lado da aba, que é da forma da seção.</summary>
    public static List<ParametroTemplate> ParametrosConsolo(IReadOnlyList<ParametroTemplate> par = null) =>
        (par ?? new TemplateVigaPreMoldada().Parametros).Where(p => p.Grupo.StartsWith("10.", StringComparison.Ordinal) && p.Nome != "Aba").ToList();

    /// <summary>
    /// Aba ou consolo lateral da viga: parâmetros, situação (aba de laje ou consolo curto, até <see cref="AbaViga.ComprimentoConsolo"/> cm),
    /// a seção no meio dela e as verificações dos grupos "Aba" e "Consolo".
    /// </summary>
    private static ValorJson Consolo(CalculoJanelaViga c, ValoresTemplate valores, List<ResultadoVerificacao> ver)
    {
        var o = ValorJson.NovoObjeto();
        var ps = ValorJson.NovaLista();
        foreach (var p in ParametrosConsolo()) ps.Adicionar(ArmadurasJanelaViga.ParametroJson(p));
        o.Definir("parametros", ps);
        o.Definir("verificacoes", VerificacoesJson(ver.Where(x => Assunto(x) == "Aba" || Assunto(x) == "Consolo")));
        var v = c?.Calculo.Proposta ?? valores;
        var lixo = new List<string>();
        var cat = c?.Catalogo ?? TemplateVigaPreMoldada.CatalogoDentes;
        double h = v.Numero("H"), L = v.Numero("L");
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, TemplateVigaPreMoldada.LerExtremidade(v, true, cat, lixo),
            TemplateVigaPreMoldada.LerExtremidade(v, false, cat, lixo), lixo);
        string F(double x) => Fmt.Virgula(x, "0.#");
        o.Definir("existe", aba.Existe).Definir("curto", aba.Consolo).Definir("mesaT", aba.MesaT);
        o.Definir("resumo", !aba.Existe ? "A viga não tem aba nem consolo lateral: escolha a seção L ou T invertido (cartão da seção) para criar."
            : aba.MesaT ? $"Seção T: a mesa de {F(aba.Largura)} × {F(aba.Altura)} cm de cada lado é armada com o estribo da mesa."
            : $"{(aba.Consolo ? "Consolo lateral (aba curta)" : "Aba de laje")} {(aba.Lados == 2 ? "dos dois lados" : aba.Esquerda ? "à esquerda" : "à direita")}: " +
              $"balanço {F(aba.Largura)} cm, altura {F(aba.Altura)}{(aba.Inclinada ? "/" + F(aba.AltPonta) : "")} cm, de {F(aba.Ini)} a {F(aba.Fim)} cm " +
              $"({F(aba.Comprimento)} cm). " + (aba.Consolo ? "Armado como consolo: estribo fechado (tirante) e suspensão extra na alma."
                  : $"Até {F(AbaViga.ComprimentoConsolo)} cm de comprimento vira consolo lateral de apoio de outra viga."));
        if (c != null && aba.Existe)
        {
            var (svg, leg) = SecoesJanelaViga.Secao(c, (aba.Ini + aba.Fim) / 2);
            o.Definir("svg", svg).Definir("legenda", Textos(leg));
        }
        return o;
    }
}
