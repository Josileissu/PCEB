using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// O que a janela pede ao programa hospedeiro (CAD ou Revit): as vigas do desenho/modelo, a aplicação do resultado e os diálogos de
/// arquivo. O hospedeiro só lê, chama o núcleo e escreve (D26); nada de regra aqui.
/// </summary>
public interface IHospedeiroJanelaViga
{
    /// <summary>Nome curto do hospedeiro ("CAD", "Revit", "demonstração").</summary>
    string Nome { get; }
    /// <summary>Configuração da armadura do hospedeiro (prefixos, símbolo do diâmetro, alturas de texto, arredondamentos).</summary>
    ConfiguracaoArmadura Configuracao { get; }
    /// <summary>As vigas pré-moldadas do desenho/modelo, com os valores guardados nelas.</summary>
    List<DadosVigaJanela> Listar(List<string> avisos);
    /// <summary>A aplicação do resultado no desenho/modelo existe? Sem ela, o botão fica desabilitado com <see cref="MotivoSemAplicar"/>.</summary>
    bool PodeAplicar { get; }
    /// <summary>Rótulo do botão ("COLOCAR NO CAD", "COLOCAR NO REVIT").</summary>
    string RotuloAplicar { get; }
    string MotivoSemAplicar { get; }
    /// <summary>Aplica a viga calculada (a mesma folha que a janela mostra). Devolve a mensagem para a página.</summary>
    string Aplicar(DadosVigaJanela dados, CalculoJanelaViga calculo);
    /// <summary>Diálogo "salvar como": grava o texto e devolve o caminho (null = cancelado).</summary>
    string SalvarArquivo(string nomeSugerido, string extensao, string conteudo);
    /// <summary>Diálogo "abrir": devolve o texto do arquivo (null = cancelado).</summary>
    string AbrirArquivo(string extensao);
}

/// <summary>Uma viga calculada pela janela: entrada normalizada, análise, cálculo (com a armadura proposta), folha do template e barras 3D.</summary>
public sealed class CalculoJanelaViga
{
    public DadosVigaJanela Dados { get; set; }
    public ResultadoAnaliseViga Analise { get; set; }
    public ResultadoCalculoViga Calculo { get; set; }
    /// <summary>O detalhamento proposto (template com <see cref="ResultadoCalculoViga.Proposta"/>): o que vai para o CAD.</summary>
    public ResultadoTemplate Folha { get; set; }
    /// <summary>Catálogo de dentes com os dentes calculados (o detalhamento usa os nomes novos).</summary>
    public List<TipoDente> Catalogo { get; set; }
    /// <summary>Barras 3D da proposta (pés, sistema local da viga), as mesmas do Revit (<see cref="VigaRebarLayout"/>).</summary>
    public List<BarDef> Barras3D { get; set; }
    /// <summary>Seção do vão como polígono (D57): a do concreto armado e a do padrão de armadura.</summary>
    public SecaoViga Secao { get; set; }
    public List<string> Avisos { get; } = new List<string>();
    public long Milissegundos { get; set; }

    /// <summary>
    /// Roda a viga: forma → análise (rotulado e semirrígido, D51) → cálculo (concreto armado ou protensão, D55) → detalhamento proposto.
    /// Lança <see cref="ArgumentException"/> com os erros de entrada.
    /// </summary>
    public static CalculoJanelaViga Rodar(DadosVigaJanela entrada, ConfiguracaoArmadura cfg)
    {
        cfg ??= new ConfiguracaoArmadura();
        var t0 = Stopwatch.StartNew();
        var c = new CalculoJanelaViga { Dados = entrada.Copia() };
        var d = c.Dados;
        d.AplicarForma(c.Avisos);
        d.PrepararCalculo();
        var erros = ContratoJanelaViga.Validar(d);
        if (erros.Count > 0) throw new ArgumentException(string.Join(" ", erros));
        var cat = TemplateVigaPreMoldada.CatalogoDentes;
        c.Analise = AnaliseViga.Rodar(d.Valores, d.Entrada, d.Coef, cat);
        c.Secao = d.SecaoVao(cat);
        c.Calculo = CalculoViga.Calcular(d.Valores, AnaliseViga.CargasParaCalculo(d.Entrada, d.Valores, cat), d.Coef, cat, c.Analise, d.Protensao, c.Secao);
        c.Catalogo = c.Calculo.CatalogoComPropostos(cat);
        // o detalhamento da proposta usa os dentes calculados (nomes novos do catálogo), como o ARMVIGAANALISE
        var antes = TemplateVigaPreMoldada.CatalogoDentes;
        try
        {
            TemplateVigaPreMoldada.CatalogoDentes = c.Catalogo;
            c.Folha = new TemplateVigaPreMoldada().Gerar(c.Calculo.Proposta, cfg);
            c.Barras3D = VigaRebarLayout.Compute(c.Calculo.Proposta, cfg, 0, 0, new List<string>(), c.Catalogo);
        }
        finally { TemplateVigaPreMoldada.CatalogoDentes = antes; }
        if (d.Poligonal && c.Secao != null)
        {
            var arr = PadroesArmaduraSecao.Montar(c.Secao);
            c.Avisos.Add($"Seção {c.Secao.Descricao}: análise, protensão e concreto armado pelo polígono; detalhamento pelo padrão \"{arr.Padrao}\"" +
                         (arr.TemPadrao ? "." : " — sem padrão para a família: retangular equivalente da alma, e a aplicação no desenho fica bloqueada."));
        }
        t0.Stop();
        c.Milissegundos = t0.ElapsedMilliseconds;
        return c;
    }
}

/// <summary>
/// Serviço da janela de análise de viga (D56): recebe a mensagem JSON da página e devolve a resposta JSON. A página não calcula nada
/// (D26): listas, cálculo, desenho da folha (o mesmo do template que vai para o CAD), relatório e textos saem daqui. O hospedeiro (CAD,
/// Revit ou a demonstração) só repassa as mensagens. Formato: pedido {"id", "pedido", ...}; resposta {"id", "pedido", "ok", "erro"?, ...}.
/// Pedidos: inicio, listar, unidades, ler, padrao, calcular, mapa, corrigir, dentes, desenharDente, gravarDentes, exportar, aplicar, salvarProjeto, abrirProjeto (ver docs/mapa/comandos.md e a D56).
/// </summary>
public sealed class ServicoJanelaViga
{
    private readonly IHospedeiroJanelaViga _h;
    private readonly Dictionary<string, DadosVigaJanela> _lidas = new Dictionary<string, DadosVigaJanela>(StringComparer.Ordinal);
    /// <summary>O último cálculo de cada viga (pela chave do pedido), para exportar e aplicar sem recalcular uma viga que não mudou.</summary>
    private CalculoJanelaViga _ultimo;
    private string _ultimoJson;

    public ServicoJanelaViga(IHospedeiroJanelaViga hospedeiro) { _h = hospedeiro ?? throw new ArgumentNullException(nameof(hospedeiro)); }

    private ConfiguracaoArmadura Cfg => _h.Configuracao ?? new ConfiguracaoArmadura();

    /// <summary>Trata uma mensagem da página. Nunca lança: erro de entrada ou do cálculo volta com "ok": false e a mensagem.</summary>
    public string Receber(string mensagem)
    {
        var resp = ValorJson.NovoObjeto();
        string pedido = "?";
        try
        {
            var m = Json.Ler(mensagem);
            pedido = m["pedido"]?.Texto ?? "?";
            if (m["id"] != null && m["id"].Tipo == TipoJson.Numero) resp.Definir("id", m["id"].Numero);
            resp.Definir("pedido", pedido);
            resp.Definir("ok", true);
            string un = m["unidades"]?.Texto == "kN" ? "kN" : "tf";
            switch (pedido)
            {
                case "inicio": Inicio(resp, un); break;
                case "listar": resp.Definir("vigas", Lista(resp)); break;
                case "unidades": resp.Definir("unidades", UnidadesJanela.Json(un)); break;
                case "ler": resp.Definir("viga", ContratoJanelaViga.ParaJson(Ler(m["idViga"]?.Texto))); break;
                case "padrao": resp.Definir("viga", ContratoJanelaViga.ParaJson(Padrao())); break;
                case "calcular":
                {
                    var c = Calcular(m["viga"]);
                    resp.Definir("resultado", RespostaJanelaViga.Montar(c, un, Cfg));
                    break;
                }
                case "mapa":
                {
                    // D71 (04/12/2026): uma variante do mapa de cores (modelo, situação, grandeza), desenhada aqui; a aba só leva a padrão
                    var c = Calcular(m["viga"]);
                    resp.Definir("html", MapaTensoesJanela.VarianteDoPedido(c, (int)(m["modelo"]?.Numero ?? 0), (int)(m["situacao"]?.Numero ?? 0),
                        m["grandeza"]?.Texto ?? GrandezaMapa.Sigma));
                    break;
                }
                case "corrigir": Corrigir(resp, m); break;
                case "dentes": Dentes(resp, m); break;
                case "desenharDente": DesenharDente(resp, m); break;
                case "gravarDentes": GravarDentes(resp, m); break;
                case "exportar": Exportar(resp, m, un); break;
                case "aplicar":
                {
                    if (!_h.PodeAplicar) throw new ArgumentException(_h.MotivoSemAplicar);
                    var c = Calcular(m["viga"]);
                    // seção poligonal (D57): vai para o desenho quando a família tem padrão de armadura; sem padrão, fica na janela
                    if (c.Dados.Poligonal && c.Secao != null && !PadroesArmaduraSecao.Montar(c.Secao).TemPadrao)
                        throw new ArgumentException($"Seção {c.Secao.Descricao}: sem padrão de armadura para a família — a aplicação no desenho fica para quando o padrão for definido.");
                    resp.Definir("mensagem", _h.Aplicar(c.Dados, c));
                    break;
                }
                case "salvarProjeto":
                {
                    var lista = m["vigas"];
                    if (lista == null || !lista.EhLista) throw new ArgumentException("salvarProjeto: falta a lista \"vigas\".");
                    var proj = ValorJson.NovoObjeto().Definir("app", "PCEB").Definir("tipo", "projeto-vigas-janela").Definir("versao", 1);
                    var vs = ValorJson.NovaLista();
                    for (int i = 0; i < lista.Quantidade; i++) vs.Adicionar(ContratoJanelaViga.ParaJson(ContratoJanelaViga.DeJson(lista[i])));
                    proj.Definir("vigas", vs);
                    string cam = _h.SalvarArquivo("projeto_vigas_pceb.json", "json", Json.Gravar(proj));
                    resp.Definir("caminho", cam);
                    if (cam == null) resp.Definir("cancelado", true);
                    break;
                }
                case "abrirProjeto":
                {
                    string txt = m["conteudo"]?.Texto ?? _h.AbrirArquivo("json");
                    if (txt == null) { resp.Definir("cancelado", true); break; }
                    resp.Definir("vigas", LerProjeto(txt));
                    break;
                }
                default: throw new ArgumentException("Pedido desconhecido: " + pedido);
            }
        }
        catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is KeyNotFoundException || ex is InvalidOperationException)
        {
            Falha(resp, pedido, ex.Message);
        }
        catch (Exception ex)
        {
            // o cálculo nunca derruba o hospedeiro: a página mostra a mensagem e o último cálculo válido
            Falha(resp, pedido, "Falha inesperada: " + ex.Message);
        }
        return Json.Gravar(resp, indentado: false);
    }

    private static void Falha(ValorJson resp, string pedido, string erro)
    {
        if (!resp.Tem("pedido")) resp.Definir("pedido", pedido);
        resp.Definir("ok", false);
        resp.Definir("erro", erro);
    }

    private void Inicio(ValorJson resp, string un)
    {
        var h = ValorJson.NovoObjeto();
        h.Definir("nome", _h.Nome);
        h.Definir("podeAplicar", _h.PodeAplicar);
        h.Definir("rotuloAplicar", _h.RotuloAplicar ?? "COLOCAR NO DESENHO");
        h.Definir("motivoSemAplicar", _h.MotivoSemAplicar ?? "");
        resp.Definir("hospedeiro", h);
        resp.Definir("opcoes", Opcoes());
        resp.Definir("unidades", UnidadesJanela.Json(un));
        resp.Definir("vigas", Lista(resp));
    }

    /// <summary>Listas fechadas da página (todas do núcleo): formas, pontas (catálogo de dentes), bitolas, abas, solvers e tipos de análise.</summary>
    public static ValorJson Opcoes()
    {
        var o = ValorJson.NovoObjeto();
        ValorJson Pares(IEnumerable<(string Id, string Rotulo)> l) { var a = ValorJson.NovaLista(); foreach (var (i, r) in l) a.Adicionar(ValorJson.NovoObjeto().Definir("id", i).Definir("rotulo", r)); return a; }
        ValorJson Textos(IEnumerable<string> l) { var a = ValorJson.NovaLista(); foreach (var s in l) a.Adicionar(ValorJson.De(s)); return a; }
        o.Definir("formas", Pares(DadosVigaJanela.FormasSecao));
        // parâmetros dos geradores de seção (D57): nome, rótulo e padrão (cm)
        var ps = ValorJson.NovoObjeto();
        foreach (var g in SecaoViga.Geradores)
        {
            var l = ValorJson.NovaLista();
            foreach (var p in SecaoViga.ParametrosGerador(g)) l.Adicionar(ValorJson.NovoObjeto().Definir("nome", p.Nome).Definir("rotulo", p.Rotulo).Definir("padrao", p.Padrao));
            ps.Definir(g, l);
        }
        o.Definir("parametrosSecao", ps);
        var par = new TemplateVigaPreMoldada().Parametros;
        foreach (var nome in new[] { "ExtE", "Aba", "ClasseAgressividade", "LongAco", "EstAco", TemplateVigaPreMoldada.ParCapaA })
            o.Definir("op" + nome, Textos(par.First(p => p.Nome == nome).Opcoes.Count > 0 ? par.First(p => p.Nome == nome).Opcoes : new List<string> { "CA-50", "CA-60" }));
        o.Definir("bitolasCordoalha", Textos(new[] { "9.5", "12.7", "15.2" }));
        // D76: tipologias da NBR 9062, Tabela 1, para conferir o αR pela negativa da capa
        var tips = ValorJson.NovaLista();
        foreach (var t in RigidezLigacaoNegativa.Tipologias) tips.Adicionar(ValorJson.NovoObjeto().Definir("id", t.Id).Definir("rotulo", t.Rotulo));
        o.Definir("tipologiasLigacao", tips);
        o.Definir("bitolasEstribo", Textos(CalculoViga.BitolasEst.Select(b => Fmt.N(b, "0.#"))));
        // aba ARMADURAS (D63, item 2): as seções e os campos saem das definições dos parâmetros do template
        o.Definir("armaduras", ArmadurasJanelaViga.Json(par));
        o.Definir("solvers", ValorJson.NovaLista()
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "auto").Definir("rotulo", "Automático (núcleo C#)").Definir("ativo", true))
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "opensees").Definir("rotulo", "OpenSees").Definir("ativo", false))
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "calculix").Definir("rotulo", "CalculiX").Definir("ativo", false))
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "aster").Definir("rotulo", "Code_Aster").Definir("ativo", false))
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "pynite").Definir("rotulo", "PyNite").Definir("ativo", false)));
        o.Definir("tiposAnalise", ValorJson.NovaLista()
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "barra").Definir("rotulo", "Barra / viga").Definir("ativo", true))
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "placa").Definir("rotulo", "Placa / casca").Definir("ativo", false))
            .Adicionar(ValorJson.NovoObjeto().Definir("id", "solido").Definir("rotulo", "Sólidos").Definir("ativo", false)));
        return o;
    }

    private ValorJson Lista(ValorJson resp)
    {
        var avisos = new List<string>();
        List<DadosVigaJanela> vigas;
        try { vigas = _h.Listar(avisos) ?? new List<DadosVigaJanela>(); }
        catch (Exception ex) { vigas = new List<DadosVigaJanela>(); avisos.Add("Não foi possível ler as vigas: " + ex.Message); }
        _lidas.Clear();
        var l = ValorJson.NovaLista();
        int k = 0;
        foreach (var v in vigas)
        {
            if (string.IsNullOrEmpty(v.Id)) v.Id = "v" + (++k);
            // a forma e a seção pelos valores do template; o hospedeiro pode já ter dado a forma (o CAD dá, pela FormaDe) sem os parâmetros
            // da seção nem os vértices — sem eles a seção lida voltava aos padrões do gerador
            if (v.Forma == "ret" && v.Poligono.Count == 0) v.Forma = DadosVigaJanela.FormaDe(v.Valores);
            if (v.Poligonal && v.Poligono.Count == 0 && v.SecaoParametros.Count == 0) v.SincronizarDoTemplate();
            _lidas[v.Id] = v;
            l.Adicionar(ResumoLista(v));
        }
        if (avisos.Count > 0)
        {
            var a = ValorJson.NovaLista();
            foreach (var s in avisos) a.Adicionar(ValorJson.De(s));
            resp.Definir("avisosLista", a);
        }
        return l;
    }

    /// <summary>Linha da coluna VIGAS: nome, tipo (CA/CP), seção e origem.</summary>
    public static ValorJson ResumoLista(DadosVigaJanela v)
    {
        var o = ValorJson.NovoObjeto();
        o.Definir("id", v.Id); o.Definir("nome", v.Nome); o.Definir("origem", v.Origem);
        o.Definir("tipo", v.Protendida ? "CP" : "CA");
        o.Definir("secao", v.Forma == "I" ? "I " + Fmt.Virgula(v.Valores.Numero("H"), "0.#") : v.Forma == "U" ? "calha U" : v.Forma == "terca" ? "terça T"
            : v.Poligonal ? "poligonal" : $"{Fmt.Virgula(v.Valores.Numero("B"), "0.#")}×{Fmt.Virgula(v.Valores.Numero("H"), "0.#")}");
        o.Definir("viga", ContratoJanelaViga.ParaJson(v));
        return o;
    }

    private DadosVigaJanela Ler(string id)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("ler: falta \"idViga\".");
        if (!_lidas.ContainsKey(id)) Lista(ValorJson.NovoObjeto());
        if (!_lidas.TryGetValue(id, out var v)) throw new ArgumentException($"A viga \"{id}\" não está mais no desenho.");
        return v;
    }

    /// <summary>Viga nova da janela: os valores de partida do template (padrão do escritório) e uma carga de laje de exemplo zerada.</summary>
    public static DadosVigaJanela Padrao() => new DadosVigaJanela { Id = "", Origem = "janela" };

    /// <summary>
    /// Botão "Corrigir" de uma verificação (D66): devolve as estratégias que a resolvem, cada uma com a viga já alterada. A página
    /// aplica direto quando há uma só e deixa o engenheiro escolher quando há várias.
    /// </summary>
    private void Corrigir(ValorJson resp, ValorJson m)
    {
        string codigo = m["codigo"]?.Texto ?? "";
        if (codigo.Length == 0) throw new ArgumentException("Falta o código da verificação (\"codigo\").");
        var c = Calcular(m["viga"]);
        var r = CorrecaoViga.Propor(ContratoJanelaViga.DeJson(m["viga"]), codigo, m["descricao"]?.Texto ?? "", Cfg, c);
        var ps = ValorJson.NovaLista();
        foreach (var p in r.Propostas)
            ps.Adicionar(ValorJson.NovoObjeto().Definir("id", p.Id).Definir("titulo", p.Titulo).Definir("mudanca", p.Mudanca)
                .Definir("efeito", p.Efeito).Definir("viga", ContratoJanelaViga.ParaJson(p.Viga)));
        resp.Definir("propostas", ps).Definir("mensagem", r.Mensagem).Definir("dica", r.Dica)
            .Definir("calculos", r.Calculos).Definir("ms", (int)r.Milissegundos);
    }

    /// <summary>
    /// Janela de dentes Gerber e consolos (D67): o catálogo desenhado nesta viga, os dentes calculados, a aba/consolo e as verificações.
    /// Viga que não calcula abre a janela do mesmo jeito (só o catálogo), com o erro em "erroCalculo".
    /// </summary>
    private void Dentes(ValorJson resp, ValorJson m)
    {
        if (m["viga"] == null) throw new ArgumentException("Falta a viga (\"viga\").");
        CalculoJanelaViga c = null;
        try { c = Calcular(m["viga"]); }
        catch (ArgumentException ex) { resp.Definir("erroCalculo", ex.Message); }
        DentesJanelaViga.Responder(resp, c, c?.Dados.Valores ?? ValoresDaViga(m["viga"]), TemplateVigaPreMoldada.CatalogoDentes);
        bool grava = _h is IHospedeiroDentesViga;
        resp.Definir("podeGravar", grava);
        resp.Definir("notaGravar", grava ? "O catálogo fica na configuração do usuário (o mesmo do ARMDENTES)."
            : $"O catálogo alterado vale até fechar o programa ({_h.Nome} não guarda o catálogo de dentes).");
    }

    /// <summary>Os valores do template de uma viga da página, com a forma aplicada (H e B da seção), sem calcular.</summary>
    private static ValoresTemplate ValoresDaViga(ValorJson viga)
    {
        var d = ContratoJanelaViga.DeJson(viga).Copia();
        try { d.AplicarForma(new List<string>()); d.PrepararCalculo(); }
        catch (ArgumentException) { /* seção inválida: desenha com o que a viga tem */ }
        return d.Valores;
    }

    /// <summary>Desenho de um tipo de dente em edição (ainda fora do catálogo) na ponta da viga do pedido.</summary>
    private void DesenharDente(ValorJson resp, ValorJson m)
    {
        if (m["viga"] == null) throw new ArgumentException("Falta a viga (\"viga\").");
        var t = DentesJanelaViga.DeJson(m["tipo"]);
        // o nome ainda pode estar vazio ou repetido enquanto o engenheiro digita: aqui valem só as medidas
        var semNome = t.Clonar(); semNome.Nome = "dente";
        var erros = DentesJanelaViga.Validar(semNome);
        if (erros.Count > 0) throw new ArgumentException(string.Join(" ", erros.Select(e => e.Replace("dente: ", ""))));
        bool igual = _ultimo != null && Json.Gravar(m["viga"], indentado: false) == _ultimoJson;
        DentesJanelaViga.PorDesenho(resp, t, igual ? _ultimo.Calculo.Proposta : ValoresDaViga(m["viga"]));
    }

    /// <summary>
    /// Grava o catálogo de dentes editado na janela: vale daqui em diante para todas as vigas (o próximo cálculo já usa) e, no
    /// hospedeiro que guarda o catálogo (<see cref="IHospedeiroDentesViga"/>), fica na configuração do usuário.
    /// </summary>
    private void GravarDentes(ValorJson resp, ValorJson m)
    {
        var cat = DentesJanelaViga.LerCatalogo(m["catalogo"]);
        TemplateVigaPreMoldada.CatalogoDentes = cat;
        _ultimo = null; _ultimoJson = null;
        string msg = _h is IHospedeiroDentesViga g ? g.GravarDentes(cat)
            : $"Catálogo de dentes alterado até fechar o programa ({_h.Nome} não guarda o catálogo).";
        resp.Definir("opcoes", Opcoes()).Definir("mensagem", msg);
    }

    /// <summary>Calcula a viga do pedido (reaproveita o último cálculo se a viga não mudou).</summary>
    private CalculoJanelaViga Calcular(ValorJson viga)
    {
        if (viga == null) throw new ArgumentException("Falta a viga (\"viga\").");
        string chave = Json.Gravar(viga, indentado: false);
        if (_ultimo != null && chave == _ultimoJson) return _ultimo;
        var c = CalculoJanelaViga.Rodar(ContratoJanelaViga.DeJson(viga), Cfg);
        _ultimo = c; _ultimoJson = chave;
        return c;
    }

    private void Exportar(ValorJson resp, ValorJson m, string un)
    {
        var c = Calcular(m["viga"]);
        string formato = m["formato"]?.Texto ?? "html";
        string html = RelatorioJanelaViga.Documento(c, un, Cfg, _h.Nome);
        string nome = ArquivoSeguro(c.Dados.Nome) + "_relatorio";
        if (formato == "pdf")
        {
            // a página imprime (WebView2: "Salvar como PDF" no diálogo de impressão); o núcleo dá o corpo do relatório
            resp.Definir("corpo", RelatorioJanelaViga.Corpo(c, un, Cfg, _h.Nome));
            resp.Definir("nome", nome + ".pdf");
            return;
        }
        if (m["semDialogo"]?.Booleano == true) { resp.Definir("html", html); resp.Definir("nome", nome + ".html"); return; }
        string cam = _h.SalvarArquivo(nome + ".html", "html", html);
        resp.Definir("caminho", cam);
        if (cam == null) resp.Definir("cancelado", true);
    }

    /// <summary>Lê um projeto salvo pela janela (ou uma lista de vigas) e devolve as vigas para a coluna.</summary>
    public static ValorJson LerProjeto(string texto)
    {
        var o = Json.Ler(texto);
        ValorJson lista = o.EhLista ? o : o["vigas"];
        if (lista == null || !lista.EhLista) throw new ArgumentException("O arquivo não é um projeto de vigas da janela (falta a lista \"vigas\").");
        var l = ValorJson.NovaLista();
        for (int i = 0; i < lista.Quantidade; i++)
        {
            var v = ContratoJanelaViga.DeJson(lista[i]);
            v.Origem = "projeto";
            if (string.IsNullOrEmpty(v.Id)) v.Id = "p" + (i + 1);
            l.Adicionar(ResumoLista(v));
        }
        return l;
    }

    /// <summary>Nome de arquivo sem os caracteres que o Windows não aceita.</summary>
    public static string ArquivoSeguro(string s) =>
        string.Concat((string.IsNullOrWhiteSpace(s) ? "viga" : s.Trim()).Select(ch => "<>:\"/\\|?*".IndexOf(ch) >= 0 || ch < 32 ? '_' : ch));
}
