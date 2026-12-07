using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Analise.Objetos;
using DEB.Core.Configuracao.Projeto;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Uma viga na janela de análise (D56): os valores do template da viga pré-moldada (os mesmos do detalhamento no CAD), a entrada da
/// análise (cargas e ligações), os coeficientes, os parâmetros da protensão e, para a seção medida, os vértices do vão.
/// É o que a página edita e o que o hospedeiro lê do desenho/modelo e aplica de volta.
/// </summary>
public sealed class DadosVigaJanela
{
    /// <summary>Identificador dado pelo hospedeiro (handle do bloco, id da análise, marca do grupo); vazio = viga nova da janela.</summary>
    public string Id { get; set; } = "";
    /// <summary>De onde veio (texto para a lista: "detalhamento", "análise", "modelo do Revit", "janela").</summary>
    public string Origem { get; set; } = "janela";
    public ValoresTemplate Valores { get; set; } = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
    /// <summary>
    /// Forma da seção (<see cref="FormasSecao"/>): ret, T, Ti, L, aba (aba livre), os geradores I, U (calha) e terca (terça T) pelos
    /// parâmetros (D57), ou P (poligonal pelos vértices).
    /// </summary>
    public string Forma { get; set; } = "ret";
    /// <summary>Vértices da seção do vão (cm: x horizontal, y a partir do fundo): os digitados (forma "P") ou os do gerador (I, U, terça).</summary>
    public List<(double X, double Y)> Poligono { get; set; } = new List<(double, double)>();
    /// <summary>Parâmetros do gerador da seção (I, U, terça; cm); os ausentes = os padrões de <see cref="SecaoViga.ParametrosGerador"/>.</summary>
    public Dictionary<string, double> SecaoParametros { get; set; } = new Dictionary<string, double>();
    public EntradaAnaliseViga Entrada { get; set; } = new EntradaAnaliseViga();
    public CoeficientesViga Coef { get; set; } = new CoeficientesViga();
    public EntradaProtensao Protensao { get; set; } = new EntradaProtensao();
    /// <summary>Solver escolhido ("auto" = núcleo C#) e o tipo de análise ("barra"). Os outros aparecem desabilitados na página.</summary>
    public string Solver { get; set; } = "auto";
    public string TipoAnalise { get; set; } = "barra";

    public string Nome => string.IsNullOrWhiteSpace(Valores["Nome"]) ? "VIGA" : Valores["Nome"].Trim();
    public bool Protendida => Valores.SimNao("Protendida");
    /// <summary>A seção do vão vem de um polígono (digitado ou de um gerador), e não da alma + aba do template.</summary>
    public bool Poligonal => Forma == "P" || Gerador;
    /// <summary>Forma por gerador com parâmetros (I, calha U, terça T; D57).</summary>
    public bool Gerador => SecaoViga.Geradores.Contains(Forma);

    /// <summary>Formas de seção que a janela oferece (id, rótulo).</summary>
    public static readonly (string Id, string Rotulo)[] FormasSecao =
    {
        ("ret", "Retangular"), ("T", "T (aba no topo, dois lados)"), ("Ti", "T invertido (aba no fundo, dois lados)"),
        ("L", "L (aba de um lado, no fundo)"), ("aba", "Com aba (posição livre)"), ("I", "I com mísulas"), ("U", "Calha U"),
        ("terca", "Terça T (pontas cheias)"), ("P", "Poligonal (vértices do vão)"),
    };

    /// <summary>Forma pelos valores do template (a que a página mostra quando a viga vem do desenho).</summary>
    public static string FormaDe(ValoresTemplate v)
    {
        string fs = TemplateVigaPreMoldada.FormaDaSecao(v["SecaoForma"]);
        if (fs != null) return fs;   // seção poligonal guardada no detalhamento (D57)
        string a = v["Aba"];
        if (string.IsNullOrWhiteSpace(a) || a == TemplateVigaPreMoldada.AbaSem) return "ret";
        double h = v.Numero("H"), alt = v.Numero("AbaAltura"), bas = v.Numero("AbaBase");
        bool ponta = v.Numero("AbaAlturaPonta") <= 0 || Math.Abs(v.Numero("AbaAlturaPonta") - alt) < 1e-6;
        if (a == TemplateVigaPreMoldada.AbaDois && bas <= 1e-6 && ponta) return "Ti";
        if (a == TemplateVigaPreMoldada.AbaDois && Math.Abs(bas + alt - h) < 1e-6 && ponta) return "T";
        if ((a == TemplateVigaPreMoldada.AbaEsq || a == TemplateVigaPreMoldada.AbaDir) && bas <= 1e-6 && ponta) return "L";
        return "aba";
    }

    /// <summary>
    /// Leva a forma escolhida para os valores do template: ret = sem aba; T = aba dos dois lados com o topo no topo da viga; Ti = dos
    /// dois lados no fundo; L = de um lado, no fundo; aba = como digitada. P (poligonal): sem aba, b = a menor largura do polígono
    /// (alma) e h = a altura dele — o detalhamento e o concreto armado usam a alma b × h, a favor da segurança, como na seção com aba.
    /// </summary>
    public void AplicarForma(List<string> avisos = null)
    {
        var v = Valores;
        // a seção vai junto com os valores do template (o detalhamento a desenha e a guarda): D57
        v["SecaoForma"] = TemplateVigaPreMoldada.OpcaoDaForma(Forma);
        v["SecaoParametros"] = Gerador ? TemplateVigaPreMoldada.GravarParametrosSecao(SecaoParametros) : "";
        switch (Forma)
        {
            case "ret": v["Aba"] = TemplateVigaPreMoldada.AbaSem; break;
            case "T":
                v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaAlturaPonta"] = "0";
                v["AbaBase"] = Fmt.N(Math.Max(0, v.Numero("H") - v.Numero("AbaAltura")), "0.##");
                break;
            case "Ti": v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaBase"] = "0"; v["AbaAlturaPonta"] = "0"; break;
            case "L":
                if (v["Aba"] != TemplateVigaPreMoldada.AbaEsq) v["Aba"] = TemplateVigaPreMoldada.AbaDir;
                v["AbaBase"] = "0"; v["AbaAlturaPonta"] = "0";
                break;
            case "I": case "U": case "terca":
            case "P":
            {
                if (Gerador)
                {
                    // o gerador monta os vértices (com o eixo de simetria em x = 0)
                    var g = SecaoViga.DoGerador(Forma, SecaoParametros);
                    double cy = (g.YMin + g.YMax) / 2;
                    Poligono = g.Contorno.Contorno.Select(p => (p.Y - cy, p.Z)).ToList();
                }
                v["Aba"] = TemplateVigaPreMoldada.AbaSem;
                var s = AnaliseViga.PoligonoValido(ContornoVao());
                if (s == null) { avisos?.Add("Seção poligonal sem um contorno válido (pelo menos 3 vértices com área): vale a seção b × h."); break; }
                var perfil = PerfilLarguras.DePoligono(s.Contorno);
                v["SecaoVertices"] = Forma == "P" ? TemplateVigaPreMoldada.GravarVertices(Poligono) : "";
                v["B"] = Fmt.N(Math.Max(10, perfil.BwMin), "0.#");   // b do template ≥ 10 cm (mínimo do parâmetro): o cálculo usa o polígono
                v["H"] = Fmt.N(s.H, "0.#");
                break;
            }
        }
    }

    /// <summary>
    /// Forma, parâmetros e vértices pelos valores do template (a viga lida do desenho): a seção poligonal guardada no detalhamento (D57)
    /// volta para a janela.
    /// </summary>
    public void SincronizarDoTemplate()
    {
        string fs = TemplateVigaPreMoldada.FormaDaSecao(Valores["SecaoForma"]);
        if (fs == null) return;
        Forma = fs;
        SecaoParametros = TemplateVigaPreMoldada.LerParametrosSecao(Valores["SecaoParametros"]);
        if (fs == "P") Poligono = TemplateVigaPreMoldada.LerVertices(Valores["SecaoVertices"]);
    }

    /// <summary>Contorno do vão para o núcleo (Y, Z), com o fundo em Z = 0; null se a forma não é poligonal.</summary>
    public List<(double Y, double Z)> ContornoVao()
    {
        if (!Poligonal || Poligono.Count < 3) return null;
        double y0 = Poligono.Min(p => p.Y);
        return Poligono.Select(p => (p.X, p.Y - y0)).ToList();
    }

    /// <summary>Entrada da análise com a seção poligonal (se houver) e a protensão com o mesmo contorno.</summary>
    public void PrepararCalculo()
    {
        var c = ContornoVao();
        Entrada.ContornoVao = c;
        Protensao.ContornoVao = c;
        // terça T: seção cheia nas pontas e transição até a do vão (D57); o mesmo eixo de simetria do contorno do vão
        if (Forma == "terca")
        {
            var par = SecaoParametros; double L = Valores.Numero("L");
            Entrada.ContornoEm = x =>
            {
                var g = SecaoViga.DoGerador("terca", par, x, L);
                double cy = (g.YMin + g.YMax) / 2;
                return g.Contorno.Contorno.Select(p => (p.Y - cy, p.Z)).ToList();
            };
            Entrada.CortesSecao = SecaoViga.CortesTercaT(par, L);
        }
        else { Entrada.ContornoEm = null; Entrada.CortesSecao = null; }
    }

    /// <summary>
    /// Seção do vão como polígono (D57), a que o cálculo de concreto armado e o padrão de armadura usam: a do gerador, a digitada
    /// (reconhecida) ou a do template (alma + aba no meio do vão; se a aba não pega o meio, no meio dela).
    /// </summary>
    public SecaoViga SecaoVao(IReadOnlyList<TipoDente> catalogo = null)
    {
        if (Gerador) return SecaoViga.DoGerador(Forma, SecaoParametros);
        if (Forma == "P")
        {
            var c = ContornoVao();
            return c == null ? null : SecaoViga.Digitada(c);
        }
        var v = Valores; var lixo = new List<string>();
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, lixo);
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, lixo);
        double x = aba.Existe && !aba.Em(L / 2) ? (aba.Ini + aba.Fim) / 2 : L / 2;
        return SecaoViga.DoTemplate(x, b, h, L, e, d, aba, Forma);
    }

    public DadosVigaJanela Copia() => ContratoJanelaViga.DeJson(ContratoJanelaViga.ParaJson(this));
}

/// <summary>
/// Unidades da janela (D56): o núcleo calcula em kN, m e cm; a página mostra e edita as cargas nas unidades escolhidas. "tf" = tf,
/// tf·m, kgf/m e kgf/m² (como as tabelas do CAD); "kN" = kN, kN·m, kN/m e kN/m². As conversões são as da configuração do projeto
/// (<see cref="UnidadesAnalise"/>, 1 tf = 9,80665 kN). A força das cordoalhas fica em tf por cordoalha (coluna do template).
/// </summary>
public static class UnidadesJanela
{
    public static UnidadesAnalise De(string sistema) => sistema == "kN"
        ? UnidadesAnalise.Escolhidas(new[] { (Grandeza.Forca, "kN"), (Grandeza.Momento, "kN·m"), (Grandeza.CargaLinear, "kN/m"), (Grandeza.CargaSuperficie, "kN/m²") })
        : UnidadesAnalise.Escolhidas(new[] { (Grandeza.Forca, "tf"), (Grandeza.Momento, "tf·m"), (Grandeza.CargaLinear, "kgf/m"), (Grandeza.CargaSuperficie, "kgf/m²") });

    /// <summary>Para a página: {forca, momento, linear, superficie, tensao} → {s: símbolo, f: fator (tela = núcleo × f)}.</summary>
    public static ValorJson Json(string sistema)
    {
        var u = De(sistema);
        var o = ValorJson.NovoObjeto();
        o.Definir("sistema", sistema == "kN" ? "kN" : "tf");
        foreach (var (k, un) in new[] { ("forca", "kN"), ("momento", "kN·m"), ("linear", "kN/m"), ("superficie", "kN/m²"), ("tensao", "MPa") })
        {
            var c = u.Conversao(un).Value;
            var q = ValorJson.NovoObjeto(); q.Definir("s", c.Simbolo); q.Definir("f", c.Fator); o.Definir(k, q);
        }
        return o;
    }
}

/// <summary>
/// Contrato JSON da viga da janela (D56). Números sempre em JSON (ponto decimal); cargas no núcleo em kN, kN/m e kN/m² (a página
/// converte só para mostrar, pelos fatores de <see cref="UnidadesJanela.Json"/>); comprimentos em cm. Os valores do template vão como
/// texto, como no XData do detalhamento.
/// </summary>
public static class ContratoJanelaViga
{
    public static ValorJson ParaJson(DadosVigaJanela d)
    {
        var o = ValorJson.NovoObjeto();
        o.Definir("id", d.Id ?? "");
        o.Definir("origem", d.Origem ?? "");
        o.Definir("nome", d.Nome);
        o.Definir("forma", d.Forma);
        var val = ValorJson.NovoObjeto();
        foreach (var p in new TemplateVigaPreMoldada().Parametros) val.Definir(p.Nome, d.Valores[p.Nome]);
        o.Definir("valores", val);
        var pol = ValorJson.NovaLista();
        foreach (var (x, y) in d.Poligono) pol.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(x)).Adicionar(ValorJson.De(y)));
        o.Definir("poligono", pol);
        var sp = ValorJson.NovoObjeto();
        foreach (var kv in d.SecaoParametros) sp.Definir(kv.Key, kv.Value);
        o.Definir("secao", sp);
        var e = d.Entrada;
        var en = ValorJson.NovoObjeto();
        ValorJson Laje(CargaLaje c) => ValorJson.NovoObjeto().Definir("valor", c.Valor).Definir("vao", c.VaoInfluencia);
        en.Definir("lajePP", Laje(e.LajePP)); en.Definir("lajeCP", Laje(e.LajeCP)); en.Definir("lajeSC", Laje(e.LajeSC));
        en.Definir("vigaCP", e.VigaCP); en.Definir("vigaSC", e.VigaSC);
        var pts = ValorJson.NovaLista();
        foreach (var p in e.Pontuais) pts.Adicionar(ValorJson.NovoObjeto().Definir("x", p.X).Definir("g", p.G).Definir("q", p.Q));
        en.Definir("pontuais", pts);
        en.Definir("apoioE", e.ApoioE); en.Definir("apoioD", e.ApoioD);
        en.Definir("rotulado", e.Rotulado); en.Definir("semirrigido", e.Semirrigido);
        en.Definir("alfaRE", e.AlfaRE); en.Definir("alfaRD", e.AlfaRD); en.Definir("rigidezSecante", e.FatorRigidezSecante);
        en.Definir("ligTipologia", e.LigacaoTipologia ?? ""); en.Definir("ligLa", e.LigacaoLa); en.Definir("ligPhi", e.LigacaoPhi);
        en.Definir("ligContinuidade", ContinuidadeNegativa.Normalizar(e.LigacaoContinuidade));
        en.Definir("torcao", e.Torcao); en.Definir("fckCapa", e.FckCapa);
        en.Definir("obliqua", e.FlexaoObliqua); en.Definir("lateralG", e.LateralG); en.Definir("lateralQ", e.LateralQ);
        en.Definir("torcaoSecao", e.TorcaoSecao); en.Definir("estagios", e.Estagios);
        o.Definir("entrada", en);
        var k = d.Coef;
        o.Definir("coef", ValorJson.NovoObjeto().Definir("gamaG", k.GamaG).Definir("gamaQ", k.GamaQ).Definir("psi1", k.Psi1).Definir("psi2", k.Psi2));
        var p0 = d.Protensao;
        o.Definir("protensao", ValorJson.NovoObjeto()
            .Definir("umidade", p0.Umidade).Definir("idade", p0.IdadeProtensaoDias).Definir("acomodacao", p0.AcomodacaoMm)
            .Definir("pista", p0.ComprimentoPistaM).Definir("nivel", p0.Nivel).Definir("cargaConstrucao", p0.CargaConstrucao)
            .Definir("escorado", p0.Escorado));
        o.Definir("solver", d.Solver); o.Definir("tipoAnalise", d.TipoAnalise);
        return o;
    }

    /// <summary>Lê a viga (campos ausentes = os padrões). Lança <see cref="FormatException"/> com o caminho do campo errado.</summary>
    public static DadosVigaJanela DeJson(ValorJson o)
    {
        LeitorJson.Objeto(o, "viga");
        var d = new DadosVigaJanela
        {
            Id = LeitorJson.Txt(o, "id", "", "viga"), Origem = LeitorJson.Txt(o, "origem", "janela", "viga"),
            Forma = LeitorJson.Txt(o, "forma", "ret", "viga"), Solver = LeitorJson.Txt(o, "solver", "auto", "viga"),
            TipoAnalise = LeitorJson.Txt(o, "tipoAnalise", "barra", "viga"),
        };
        if (DadosVigaJanela.FormasSecao.All(f => f.Id != d.Forma)) throw new FormatException($"viga.forma: \"{d.Forma}\" desconhecida.");
        if (LeitorJson.Presente(o, "valores"))
        {
            var val = LeitorJson.Objeto(o["valores"], "viga.valores");
            foreach (var kv in val.Campos)
                d.Valores[kv.Key] = kv.Value.Tipo == TipoJson.Numero ? Fmt.N(kv.Value.Numero, "0.######") : kv.Value.Tipo == TipoJson.Booleano ? (kv.Value.Booleano ? "Sim" : "Não") : kv.Value.Texto ?? "";
        }
        var pol = LeitorJson.Lista(o, "poligono", "viga");
        if (pol != null)
            for (int i = 0; i < pol.Quantidade; i++)
            {
                var q = pol[i];
                if (!q.EhLista || q.Quantidade < 2) throw new FormatException($"viga.poligono[{i}]: esperado [x, y].");
                d.Poligono.Add((LeitorJson.NumDeValor(q[0], $"viga.poligono[{i}][0]"), LeitorJson.NumDeValor(q[1], $"viga.poligono[{i}][1]")));
            }
        if (LeitorJson.Presente(o, "secao"))
        {
            var sp = LeitorJson.Objeto(o["secao"], "viga.secao");
            foreach (var kv in sp.Campos) d.SecaoParametros[kv.Key] = LeitorJson.NumDeValor(kv.Value, "viga.secao." + kv.Key);
        }
        if (LeitorJson.Presente(o, "entrada"))
        {
            var en = LeitorJson.Objeto(o["entrada"], "viga.entrada");
            const string c = "viga.entrada";
            CargaLaje Laje(string k)
            {
                var l = new CargaLaje();
                if (!LeitorJson.Presente(en, k)) return l;
                var x = LeitorJson.Objeto(en[k], c + "." + k);
                l.Valor = LeitorJson.Num(x, "valor", 0, c + "." + k); l.VaoInfluencia = LeitorJson.Num(x, "vao", 0, c + "." + k);
                return l;
            }
            var e = d.Entrada;
            e.LajePP = Laje("lajePP"); e.LajeCP = Laje("lajeCP"); e.LajeSC = Laje("lajeSC");
            e.VigaCP = LeitorJson.Num(en, "vigaCP", 0, c); e.VigaSC = LeitorJson.Num(en, "vigaSC", 0, c);
            var pts = LeitorJson.Lista(en, "pontuais", c);
            if (pts != null)
                for (int i = 0; i < pts.Quantidade; i++)
                {
                    var q = LeitorJson.Objeto(pts[i], $"{c}.pontuais[{i}]");
                    e.Pontuais.Add(new CargaConcentrada
                    {
                        X = LeitorJson.Num(q, "x", 0, $"{c}.pontuais[{i}]"), G = LeitorJson.Num(q, "g", 0, $"{c}.pontuais[{i}]"), Q = LeitorJson.Num(q, "q", 0, $"{c}.pontuais[{i}]"),
                    });
                }
            e.ApoioE = LeitorJson.Num(en, "apoioE", 0, c); e.ApoioD = LeitorJson.Num(en, "apoioD", 0, c);
            e.Rotulado = LeitorJson.Bool(en, "rotulado", true, c); e.Semirrigido = LeitorJson.Bool(en, "semirrigido", true, c);
            e.AlfaRE = LeitorJson.Num(en, "alfaRE", 0.10, c); e.AlfaRD = LeitorJson.Num(en, "alfaRD", 0.10, c);
            e.FatorRigidezSecante = LeitorJson.Num(en, "rigidezSecante", 0.4, c);
            e.LigacaoTipologia = LeitorJson.Txt(en, "ligTipologia", "", c);
            if (e.LigacaoTipologia != "" && RigidezLigacaoNegativa.Achar(e.LigacaoTipologia) == null)
                throw new FormatException($"{c}.ligTipologia: \"{e.LigacaoTipologia}\" não é tipologia da NBR 9062, Tabela 1 (1 a 5, 6B, 6L).");
            e.LigacaoLa = LeitorJson.Num(en, "ligLa", 0, c); e.LigacaoPhi = LeitorJson.Num(en, "ligPhi", 12.5, c);
            e.LigacaoContinuidade = ContinuidadeNegativa.Normalizar(LeitorJson.Txt(en, "ligContinuidade", ContinuidadeNegativa.Continua, c));
            e.Torcao = LeitorJson.Bool(en, "torcao", true, c); e.FckCapa = LeitorJson.Num(en, "fckCapa", 25, c);
            e.FlexaoObliqua = LeitorJson.Bool(en, "obliqua", false, c); e.LateralG = LeitorJson.Num(en, "lateralG", 0, c); e.LateralQ = LeitorJson.Num(en, "lateralQ", 0, c);
            e.TorcaoSecao = LeitorJson.Bool(en, "torcaoSecao", false, c);
            e.Estagios = LeitorJson.Bool(en, "estagios", false, c);
        }
        if (LeitorJson.Presente(o, "coef"))
        {
            var k = LeitorJson.Objeto(o["coef"], "viga.coef");
            d.Coef.GamaG = LeitorJson.Num(k, "gamaG", 1.4, "viga.coef"); d.Coef.GamaQ = LeitorJson.Num(k, "gamaQ", 1.4, "viga.coef");
            d.Coef.Psi1 = LeitorJson.Num(k, "psi1", 0.4, "viga.coef"); d.Coef.Psi2 = LeitorJson.Num(k, "psi2", 0.3, "viga.coef");
        }
        if (LeitorJson.Presente(o, "protensao"))
        {
            var p = LeitorJson.Objeto(o["protensao"], "viga.protensao");
            const string c = "viga.protensao";
            d.Protensao.Umidade = LeitorJson.Num(p, "umidade", 70, c); d.Protensao.IdadeProtensaoDias = LeitorJson.Num(p, "idade", 1, c);
            d.Protensao.AcomodacaoMm = LeitorJson.Num(p, "acomodacao", 6, c); d.Protensao.ComprimentoPistaM = LeitorJson.Num(p, "pista", 120, c);
            d.Protensao.Nivel = LeitorJson.Int(p, "nivel", 0, c); d.Protensao.CargaConstrucao = LeitorJson.Num(p, "cargaConstrucao", 1.0, c);
            d.Protensao.Escorado = LeitorJson.Bool(p, "escorado", false, c);
        }
        // D63: projeto antigo com o nível digitado na janela e a viga "Pela CAA" → o nível passa para o parâmetro da viga
        if (d.Protensao.Nivel >= 1 && d.Protensao.Nivel <= 3 && !TemplateVigaPreMoldada.NivelProtensao(d.Valores).Escolhido)
            d.Valores["NivelProtensao"] = new TemplateVigaPreMoldada().Parametros.First(x => x.Nome == "NivelProtensao").Opcoes[d.Protensao.Nivel];
        d.Protensao.Nivel = 0;
        return d;
    }

    /// <summary>Confere a entrada antes do cálculo (o que a página deixou passar). Devolve os erros (vazio = ok).</summary>
    public static List<string> Validar(DadosVigaJanela d)
    {
        var erros = CatalogoTemplates.Validar(new TemplateVigaPreMoldada(), d.Valores);
        var e = d.Entrada;
        double L = d.Valores.Numero("L");
        if (e.ApoioE < 0 || e.ApoioD < 0) erros.Add("Apoios: a distância da ponta ao apoio não pode ser negativa.");
        if (e.ApoioE + e.ApoioD >= L - 1) erros.Add("Apoios: o vão de cálculo fica nulo (apoios além do meio da viga).");
        if (e.Semirrigido && (e.AlfaRE < 0 || e.AlfaRE > 1 || e.AlfaRD < 0 || e.AlfaRD > 1)) erros.Add("αR: use um valor entre 0 e 1 (1 = engaste).");
        if (!e.Rotulado && !e.Semirrigido) erros.Add("Parâmetros da análise: ligue ao menos um modelo (rotulado ou semirrígido).");
        if (d.Coef.GamaG <= 0 || d.Coef.GamaQ <= 0) erros.Add("γg e γq têm de ser positivos.");
        if (d.Gerador)
        {
            try { SecaoViga.DoGerador(d.Forma, d.SecaoParametros); }
            catch (ArgumentException ex) { erros.Add(ex.Message); }
        }
        else if (d.Poligonal && AnaliseViga.PoligonoValido(d.ContornoVao()) == null) erros.Add("Seção poligonal: informe pelo menos 3 vértices que formem uma área.");
        if (d.Solver != "auto") erros.Add($"Solver \"{d.Solver}\" ainda não está disponível: use o automático (núcleo C#).");
        if (d.TipoAnalise != "barra") erros.Add($"Tipo de análise \"{d.TipoAnalise}\" ainda não está disponível: use barra/viga.");
        return erros;
    }
}
