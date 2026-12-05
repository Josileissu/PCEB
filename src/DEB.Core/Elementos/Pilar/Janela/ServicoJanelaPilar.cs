using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.Calculo;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>
/// O que a janela do pilar pede ao programa hospedeiro (CAD, Revit ou a demonstração): os pilares guardados, a aplicação do resultado e
/// os diálogos de arquivo. O hospedeiro só lê, chama o núcleo e escreve (D26).
/// </summary>
public interface IHospedeiroJanelaPilar
{
    string Nome { get; }
    /// <summary>Os pilares que o hospedeiro tem (do desenho/modelo ou guardados com a janela).</summary>
    List<DadosPilarJanela> Listar(List<string> avisos);
    /// <summary>Guarda a lista da janela no hospedeiro (desenho/modelo); devolve a mensagem para a página ou null se não guarda.</summary>
    string Guardar(List<DadosPilarJanela> pilares);
    bool PodeAplicar { get; }
    string RotuloAplicar { get; }
    string MotivoSemAplicar { get; }
    string Aplicar(DadosPilarJanela dados, CalculoJanelaPilar calculo);
    string SalvarArquivo(string nomeSugerido, string extensao, string conteudo);
    string AbrirArquivo(string extensao);
}

/// <summary>
/// O serviço da janela do pilar (D75): recebe as mensagens JSON da página e responde. Formato igual ao da viga: pedido
/// {"id", "pedido", ...}; resposta {"id", "pedido", "ok", "erro"?, ...}. Pedidos: inicio, padrao, calcular, sugerir, corrigir, molasPortico, guardar,
/// exportar, aplicar, salvarProjeto, abrirProjeto.
/// </summary>
public sealed class ServicoJanelaPilar
{
    private readonly IHospedeiroJanelaPilar _h;
    private readonly Dictionary<string, (string Json, CalculoJanelaPilar C)> _ultimos = new Dictionary<string, (string, CalculoJanelaPilar)>();

    public ServicoJanelaPilar(IHospedeiroJanelaPilar hospedeiro) { _h = hospedeiro ?? throw new ArgumentNullException(nameof(hospedeiro)); }

    public static DadosPilarJanela Padrao()
    {
        var d = new DadosPilarJanela { Id = "", Nome = "P1" };
        d.Niveis.Add(new NivelPilar { Nome = "topo", Cota = d.Comprimento });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga", Cota = d.Comprimento, Caso = CasoCargaPilar.G, N = 100 });
        d.SupCorrente = EstribosPilarJanela.SuplementarMinimo(d, d.PhiT);
        d.Zonas.AddRange(EstribosPilarJanela.Padrao(d));
        return d;
    }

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
            switch (pedido)
            {
                case "inicio":
                {
                    var av = new List<string>();
                    var l = _h.Listar(av);
                    var ps = ValorJson.NovaLista();
                    foreach (var p in l) ps.Adicionar(ContratoJanelaPilar.ParaJson(p));
                    resp.Definir("hospedeiro", _h.Nome).Definir("pilares", ps).Definir("padrao", ContratoJanelaPilar.ParaJson(Padrao()))
                        .Definir("podeAplicar", _h.PodeAplicar).Definir("rotuloAplicar", _h.RotuloAplicar).Definir("motivoSemAplicar", _h.MotivoSemAplicar ?? "");
                    var avs = ValorJson.NovaLista(); foreach (var a in av) avs.Adicionar(ValorJson.De(a));
                    resp.Definir("avisos", avs);
                    // catálogo de consolos (ARMCONSOLOS): nome, duplo e geometria, para a lista e o esquema
                    var cat = ValorJson.NovaLista();
                    foreach (var t in ConsolosPilarJanela.Catalogo)
                        cat.Adicionar(ValorJson.NovoObjeto().Definir("nome", t.Nome).Definir("duplo", t.Duplo).Definir("b", t.B).Definir("a", t.A)
                            .Definir("h", t.H).Definir("h1", Math.Min(t.H1, t.H)).Definir("descricao", t.Descricao ?? ""));
                    resp.Definir("consolos", cat);
                    break;
                }
                case "padrao": resp.Definir("pilar", ContratoJanelaPilar.ParaJson(Padrao())); break;
                case "calcular":
                {
                    var c = Calcular(m["pilar"]);
                    resp.Definir("resultado", RespostaJanelaPilar.Montar(c));
                    break;
                }
                case "sugerir":
                {
                    // armadura sugerida pelo cálculo (etapa 3): parte do cálculo atual (cache) e devolve o pilar com a armadura nova
                    var c0 = Calcular(m["pilar"]);
                    var s = SugestaoArmaduraPilar.Sugerir(c0.Dados, c0);
                    resp.Definir("mensagem", s.Mensagem).Definir("calculos", s.CalculosCompletos).Definir("ms", s.Milissegundos);
                    if (s.Dados != null)
                    {
                        var pj = ContratoJanelaPilar.ParaJson(s.Dados);
                        _ultimos[s.Dados.Id ?? s.Dados.Nome ?? ""] = (pj.ToString(), s.Calculo);
                        resp.Definir("pilar", pj).Definir("resultado", RespostaJanelaPilar.Montar(s.Calculo));
                    }
                    break;
                }
                case "corrigir":
                {
                    // botão "Corrigir" de uma verificação (05/12/2026; o da viga, D66): as estratégias que a resolvem, cada uma com o pilar
                    // já alterado e o cálculo dele (cache, para a página mostrar sem recalcular)
                    var c0 = Calcular(m["pilar"]);
                    string grupo = m["grupo"]?.Texto ?? "", item = m["item"]?.Texto ?? "";
                    var rc = CorrecaoPilar.Propor(c0.Dados, grupo, item, c0);
                    var ps = ValorJson.NovaLista();
                    foreach (var p in rc.Propostas)
                    {
                        var pj = ContratoJanelaPilar.ParaJson(p.Dados);
                        _ultimos[p.Dados.Id ?? p.Dados.Nome ?? ""] = (pj.ToString(), p.Calculo);
                        ps.Adicionar(ValorJson.NovoObjeto().Definir("id", p.Id).Definir("titulo", p.Titulo).Definir("mudanca", p.Mudanca)
                            .Definir("efeito", p.Efeito).Definir("pilar", pj));
                    }
                    resp.Definir("propostas", ps).Definir("mensagem", rc.Mensagem).Definir("calculos", rc.Calculos).Definir("ms", rc.Milissegundos);
                    break;
                }
                case "molasPortico":
                {
                    // D46: as molas dos níveis marcados como mola pelos outros pilares da lista (mesmo nome de nível)
                    var alvo = ContratoJanelaPilar.DeJson(m["pilar"]);
                    string msg = PorticoPilarJanela.Aplicar(Lista(m["pilares"]), alvo);
                    resp.Definir("mensagem", msg).Definir("pilar", ContratoJanelaPilar.ParaJson(alvo));
                    break;
                }
                case "guardar":
                {
                    var l = Lista(m["pilares"]);
                    string msg = _h.Guardar(l);
                    resp.Definir("mensagem", msg ?? "");
                    break;
                }
                case "aplicar":
                {
                    if (!_h.PodeAplicar) throw new InvalidOperationException(_h.MotivoSemAplicar);
                    var c = Calcular(m["pilar"]);
                    resp.Definir("mensagem", _h.Aplicar(c.Dados, c));
                    break;
                }
                case "exportar":
                {
                    string nome = m["nome"]?.Texto ?? "pilar";
                    string ext = m["formato"]?.Texto == "pdf" ? "pdf" : "html";
                    string cam = _h.SalvarArquivo(nome + "." + ext, ext, m["conteudo"]?.Texto ?? "");
                    resp.Definir("caminho", cam);
                    if (cam == null) resp.Definir("cancelado", true);
                    break;
                }
                case "salvarProjeto":
                {
                    var proj = ValorJson.NovoObjeto().Definir("app", "PCEB").Definir("tipo", "projeto-pilares-janela").Definir("versao", 1);
                    var ps = ValorJson.NovaLista();
                    foreach (var p in Lista(m["pilares"])) ps.Adicionar(ContratoJanelaPilar.ParaJson(p));
                    proj.Definir("pilares", ps);
                    string cam = _h.SalvarArquivo("projeto_pilares_pceb.json", "json", Json.Gravar(proj));
                    resp.Definir("caminho", cam);
                    if (cam == null) resp.Definir("cancelado", true);
                    break;
                }
                case "abrirProjeto":
                {
                    string txt = _h.AbrirArquivo("json");
                    if (txt == null) { resp.Definir("cancelado", true); break; }
                    var o = Json.Ler(txt);
                    if (o["tipo"]?.Texto != "projeto-pilares-janela") throw new ArgumentException("O arquivo não é um projeto de pilares da janela do PCEB.");
                    var ps = ValorJson.NovaLista();
                    foreach (var p in Lista(o["pilares"])) ps.Adicionar(ContratoJanelaPilar.ParaJson(p));
                    resp.Definir("pilares", ps);
                    break;
                }
                default: throw new ArgumentException("Pedido desconhecido: " + pedido);
            }
        }
        catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is ErroJson || ex is FormatException)
        {
            Falha(resp, pedido, ex.Message);
        }
        catch (Exception ex)
        {
            Falha(resp, pedido, "Falha inesperada: " + ex.Message);
        }
        return Json.Gravar(resp, indentado: false);
    }

    private static void Falha(ValorJson resp, string pedido, string erro)
    {
        resp.Definir("pedido", pedido).Definir("ok", false).Definir("erro", erro);
    }

    private static List<DadosPilarJanela> Lista(ValorJson v)
    {
        var l = new List<DadosPilarJanela>();
        if (v != null && v.EhLista) foreach (var p in v.Itens) l.Add(ContratoJanelaPilar.DeJson(p));
        return l;
    }

    /// <summary>Calcula (ou reaproveita o último cálculo do mesmo pilar sem mudança).</summary>
    private CalculoJanelaPilar Calcular(ValorJson pilar)
    {
        if (pilar == null || !pilar.EhObjeto) throw new ArgumentException("Pedido sem o pilar.");
        var d = ContratoJanelaPilar.DeJson(pilar);
        string json = ContratoJanelaPilar.ParaJson(d).ToString(), chave = d.Id ?? d.Nome ?? "";
        if (_ultimos.TryGetValue(chave, out var u) && u.Json == json) return u.C;
        var c = CalculoJanelaPilar.Rodar(d);
        _ultimos[chave] = (json, c);
        return c;
    }
}

/// <summary>A resposta do cálculo para a página: resumo, séries ao longo da altura por combinação, envoltória, seções e verificações.</summary>
public static class RespostaJanelaPilar
{
    private static ValorJson Lista(IEnumerable<double> v)
    {
        var l = ValorJson.NovaLista();
        foreach (var x in v) l.Adicionar(double.IsNaN(x) || double.IsInfinity(x) ? ValorJson.Nulo : ValorJson.De(Math.Round(x, 4)));
        return l;
    }

    public static ValorJson Montar(CalculoJanelaPilar c)
    {
        var d = c.Dados;
        var o = ValorJson.NovoObjeto();
        o.Definir("situacao", c.Situacao).Definir("naoAtendidas", c.NaoAtendidas).Definir("ms", c.Milissegundos);
        double asl = d.Secao().As, ac = d.B * d.H;
        int nb = SecaoArmadaPilar.NumeroBarras(d);
        double volume = ac * d.Comprimento / 1e6;
        double kgL = nb * d.PhiL * d.PhiL * 0.00617 * d.Comprimento / 100;
        double perim = 2 * (d.B + d.H - 4 * d.Cobrimento) + 10 * 2 * d.PhiT / 10;
        double kgT = Math.Ceiling(d.Comprimento / d.St) * d.PhiT * d.PhiT * 0.00617 * perim / 100;
        var conv = c.Elu.Where(e => e.R.Convergiu).ToList();
        double ndMax = c.Elu.SelectMany(e => e.R.Secoes).Select(s => s.N).DefaultIfEmpty(0).Max();
        o.Definir("resumo", ValorJson.NovoObjeto()
            .Definir("ndMax", ndMax).Definir("lambdaX", c.LambdaX).Definir("lambdaY", c.LambdaY)
            .Definir("rho", asl / ac * 100).Definir("as", asl).Definir("barras", nb)
            .Definir("aprovMax", c.SecoesCriticas.Select(s => s.Aproveitamento).DefaultIfEmpty(double.NaN).Max())
            .Definir("volume", volume).Definir("peso", volume * d.PesoEspecifico).Definir("acoKg", kgL + kgT)
            .Definir("theta1", c.Theta1).Definir("fluencia", c.ComFluencia).Definir("nsg", c.NSg).Definir("limiteDesl", c.LimiteDesl)
            .Definir("combinacoes", c.Elu.Count).Definir("emEquilibrio", conv.Count));
        // trechos de estribos com os suplementares (eixo da barra, cm na seção) e as barras sem proteção
        var ts = ValorJson.NovaLista();
        double phiMax = d.PhiL;
        foreach (var t in c.Trechos)
        {
            var am = ValorJson.NovaLista();
            foreach (var a in t.Arranjo.Amarras)
            {
                var pl = ValorJson.NovaLista();
                foreach (var (x, y) in PreMoldado.SuplementaresPilar.Eixo(a, phiMax, t.PhiT)) pl.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(Math.Round(x, 3))).Adicionar(ValorJson.De(Math.Round(y, 3))));
                am.Adicionar(pl);
            }
            var bars = EstribosPilarJanela.Barras(d);
            var dp = ValorJson.NovaLista();
            foreach (int i in t.Arranjo.Desprotegidas) dp.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(bars[i].X)).Adicionar(ValorJson.De(bars[i].Y)));
            ts.Adicionar(ValorJson.NovoObjeto().Definir("nome", t.Nome).Definir("y1", t.Y1).Definir("y2", t.Y2).Definir("phiT", t.PhiT).Definir("s", t.S)
                .Definir("sup", PreMoldado.SuplementaresPilar.Texto(t.Suplementar)).Definir("amarras", am).Definir("desprotegidas", dp));
        }
        o.Definir("estribos", ts);
        // consolos: a carga reconhecida por face e o resumo do cálculo
        var cons = ValorJson.NovaLista();
        foreach (var k in c.Consolos)
            cons.Adicionar(ValorJson.NovoObjeto().Definir("indice", k.Indice).Definir("face", k.Carga.Face).Definir("vg", k.Carga.Vg).Definir("vq", k.Carga.Vq)
                .Definir("a", k.Carga.A).Definir("cargas", string.Join(", ", k.Carga.Nomes))
                .Definir("situacao", k.Resultado == null ? "sem carga" : k.Resultado.Verificacoes.Geral.ToString())
                .Definir("classe", k.Resultado?.Classe ?? "").Definir("vd", k.Resultado?.Vd ?? 0));
        o.Definir("consolos", cons);
        // fases transitórias: esquema, diagrama de momento e as verificações de cada uma
        var fs = ValorJson.NovaLista();
        foreach (var f in c.Fases)
        {
            var fv = ValorJson.NovaLista();
            foreach (var v in c.Verificacoes.Where(q => q.Grupo == "Fases transitórias" && q.Item.StartsWith(f.Nome + ":")))
                fv.Adicionar(ValorJson.NovoObjeto().Definir("item", v.Item.Substring(f.Nome.Length + 1).Trim()).Definir("valor", v.Valor).Definir("limite", v.Limite).Definir("sit", v.Situacao));
            fs.Adicionar(ValorJson.NovoObjeto().Definir("nome", f.Nome).Definir("esquema", f.Esquema).Definir("onde", f.Onde).Definir("coef", f.Coef)
                .Definir("braco", f.Braco.ToString()).Definir("apoios", Lista(f.Apoios)).Definir("reacoes", Lista(f.Reacoes))
                .Definir("x", Lista(f.X)).Definir("m", Lista(f.M)).Definir("verif", fv));
        }
        o.Definir("fases", fs);
        // seção para desenho
        var bs = ValorJson.NovaLista();
        foreach (var (y, z) in SecaoArmadaPilar.Barras(d)) bs.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(y)).Adicionar(ValorJson.De(z)));
        o.Definir("barras", bs);
        var cps = ValorJson.NovaLista();
        foreach (var (y, z) in ProtensaoPilarJanela.Posicoes(d)) cps.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(y)).Adicionar(ValorJson.De(z)));
        o.Definir("cordoalhas", cps);
        // cotas dos nós (a partir do pé do pilar)
        var refer = c.Elu.Concat(c.Els).FirstOrDefault(e => e.R.Secoes.Count > 0);
        if (refer != null) o.Definir("x", Lista(refer.R.Secoes.Select(s => s.X + d.Embutimento)));
        var cs = ValorJson.NovaLista();
        foreach (var e in c.Elu.Concat(c.Els).Concat(c.Fogo)) cs.Adicionar(Combinacao(e, d, c.Ponte));
        if (c.Incendio != null) o.Definir("incendio", IncendioJson(c.Incendio, d));
        // ponte rolante: as cargas características (Rmáx com as duas frenagens, para o desenho) e os números
        if (c.Ponte != null)
        {
            var pc = c.Ponte;
            var car = PonteRolanteJanela.CargasDaSituacao(d, pc, new SituacaoPonte { Max = true, SinalT = 1, SinalL = 1 })[0];
            o.Definir("ponte", ValorJson.NovoObjeto().Definir("cota", car.Cota).Definir("n", car.N).Definir("ex", car.Ex).Definir("ey", car.Ey)
                .Definir("hx", car.Hx).Definir("hy", car.Hy).Definir("rMax", pc.RMax).Definir("rMin", pc.RMin).Definir("ht", pc.HT).Definir("hl", pc.HL)
                .Definir("dirT", pc.DirT.ToString()));
        }
        o.Definir("combinacoes", cs);
        var sc = ValorJson.NovaLista();
        foreach (var s in c.SecoesCriticas)
        {
            var cv = ValorJson.NovaLista();
            foreach (var (mx, my) in s.Curva) cv.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(Math.Round(mx, 2))).Adicionar(ValorJson.De(Math.Round(my, 2))));
            sc.Adicionar(ValorJson.NovoObjeto().Definir("nome", s.Nome).Definir("cota", s.Cota).Definir("comb", s.Comb).Definir("nd", s.Nd)
                .Definir("mx", s.Mx).Definir("my", s.My).Definir("aprov", s.Aproveitamento).Definir("curva", cv));
        }
        o.Definir("secoes", sc);
        var vs = ValorJson.NovaLista();
        foreach (var v in c.Verificacoes)
            vs.Adicionar(ValorJson.NovoObjeto().Definir("grupo", v.Grupo).Definir("item", v.Item).Definir("solicitacao", v.Solicitacao)
                .Definir("valor", v.Valor).Definir("limite", v.Limite).Definir("situacao", v.Situacao).Definir("ref", v.Referencia)
                .Definir("corrigivel", v.Situacao != "ok" && CorrecaoPilar.TemCorrecao(v.Grupo, v.Item)));
        o.Definir("verificacoes", vs);
        var av = ValorJson.NovaLista(); foreach (var a in c.Avisos) av.Adicionar(ValorJson.De(a));
        // folha do PP-1 com os dados da janela (etapa 3): a mesma que o "Colocar no CAD" desenha
        try
        {
            var res = FolhaPilarJanela.Gerar(d);
            var (svg, yFim, x0, x1) = DEB.Core.Documentacao.DesenhoSvg.DocumentoEmpilhado(new[] { DEB.Core.Documentacao.DesenhoSvg.De(res) }, 80);
            o.Definir("folha", ValorJson.NovoObjeto().Definir("svg", svg).Definir("yFim", yFim).Definir("x0", x0).Definir("x1", x1));
            foreach (var a in res.Avisos) av.Adicionar(ValorJson.De("Folha: " + a));
        }
        catch (Exception ex) { av.Adicionar(ValorJson.De("Folha do template não gerada: " + ex.Message)); }
        o.Definir("avisos", av);
        return o;
    }

    /// <summary>O incêndio para a aba da janela: campo térmico reamostrado (até 40 × 40), isoterma de 500 °C, barras e o analítico.</summary>
    private static ValorJson IncendioJson(IncendioPilar inc, DadosPilarJanela d)
    {
        var c = inc.Campo;
        int ny = Math.Min(40, c.Ny), nz = Math.Min(40, c.Nz);
        var t = ValorJson.NovaLista();
        for (int j = 0; j < nz; j++)
        {
            var lin = ValorJson.NovaLista();
            for (int i = 0; i < ny; i++) lin.Adicionar(ValorJson.De(Math.Round(c.Em((i + 0.5) * d.B / ny, (j + 0.5) * d.H / nz))));
            t.Adicionar(lin);
        }
        var red = ValorJson.NovaLista();
        foreach (var (y, z) in inc.Reduzida) red.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(Math.Round(y, 2))).Adicionar(ValorJson.De(Math.Round(z, 2))));
        var bs = ValorJson.NovaLista();
        foreach (var b in inc.Barras)
            bs.Adicionar(ValorJson.NovoObjeto().Definir("y", b.Y).Definir("z", b.Z).Definir("theta", Math.Round(b.Theta)).Definir("ks", Math.Round(b.Ks, 3)));
        var a5 = ValorJson.NovaLista(); for (int f = 1; f <= 4; f++) a5.Adicionar(ValorJson.De(inc.A500[f]));
        var mem = ValorJson.NovaLista(); foreach (var m in inc.Memoria) mem.Adicionar(ValorJson.De(m));
        var o = ValorJson.NovoObjeto().Definir("trrf", inc.Trrf).Definir("thetaG", IncendioPilarJanela.Iso834(inc.Trrf)).Definir("ny", ny).Definir("nz", nz)
            .Definir("t", t).Definir("reduzida", red).Definir("area", inc.AreaReduzida).Definir("barras", bs).Definir("a500", a5)
            .Definir("analiticoFora", inc.AnaliticoFora).Definir("memoria", mem);
        if (inc.TrfAnalitico.HasValue) o.Definir("trf", inc.TrfAnalitico.Value);
        return o;
    }

    /// <summary>As cargas da ponte na combinação, já com o fator (lista vazia sem a ponte).</summary>
    private static ValorJson PonteJson(DadosPilarJanela d, CargasPonte ponte, CombinacaoPilar k)
    {
        var l = ValorJson.NovaLista();
        if (ponte == null || k.Ponte == null || k.FP == 0) return l;
        foreach (var c in PonteRolanteJanela.CargasDaSituacao(d, ponte, k.Ponte))
            l.Adicionar(ValorJson.NovoObjeto().Definir("cota", c.Cota).Definir("n", c.N * k.FP).Definir("ex", c.Ex).Definir("ey", c.Ey)
                .Definir("hx", c.Hx * k.FP).Definir("hy", c.Hy * k.FP));
        return l;
    }

    private static ValorJson Combinacao(ResultadoCombinacaoPilar e, DadosPilarJanela d, CargasPonte ponte)
    {
        var r = e.R; var s = r.Secoes;
        var o = ValorJson.NovoObjeto().Definir("nome", e.Comb.Nome).Definir("els", e.Comb.Els).Definir("fogo", e.Comb.Fogo).Definir("convergiu", r.Convergiu)
            .Definir("fator", r.FatorCarga).Definir("falha", r.Falha ?? "").Definir("aprovMax", r.AproveitamentoMax)
            .Definir("fG", e.Comb.FG).Definir("fQ", e.Comb.FQ).Definir("fVx", e.Comb.FVx).Definir("fVy", e.Comb.FVy)
            .Definir("imp", e.Comb.ImpDir.ToString()).Definir("impSinal", e.Comb.ImpSinal)
            .Definir("ponte", PonteJson(d, ponte, e.Comb))
            .Definir("eccX", r.EccY).Definir("eccY", r.EccZ);
        // janela: x ↔ y da seção (V, Vy), y ↔ z da seção (W, Vz); Md,x (em torno de x) = My da seção, Md,y (em torno de y) = Mz da seção
        o.Definir("n", Lista(s.Select(q => q.N)));
        o.Definir("mx1", Lista(s.Select(q => q.My1))).Definir("mx", Lista(s.Select(q => q.MyTot)));
        o.Definir("my1", Lista(s.Select(q => q.Mz1))).Definir("my", Lista(s.Select(q => q.MzTot)));
        o.Definir("vx", Lista(s.Select(q => q.Vy))).Definir("vy", Lista(s.Select(q => q.Vz)));
        o.Definir("dx", Lista(s.Select(q => q.V))).Definir("dy", Lista(s.Select(q => q.W)));
        o.Definir("aprov", Lista(s.Select(q => q.Aproveitamento)));
        o.Definir("epsC", Lista(s.Select(q => q.EpsConcreto * 1000))).Definir("epsS", Lista(s.Select(q => q.EpsAco * 1000)));
        var rs = ValorJson.NovaLista();
        foreach (var a in r.Reacoes)
            rs.Adicionar(ValorJson.NovoObjeto().Definir("nome", a.Nome ?? "").Definir("cota", a.X + d.Embutimento)
                .Definir("rx", a.Ry).Definir("ry", a.Rz).Definir("mx", a.My).Definir("my", a.Mz));
        o.Definir("reacoes", rs);
        return o;
    }
}
