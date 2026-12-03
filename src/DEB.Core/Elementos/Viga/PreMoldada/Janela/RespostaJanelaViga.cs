using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Resposta do pedido "calcular" (D56): tudo o que a página mostra, já pronto no núcleo — a folha 2D (o desenho do template com a
/// armadura proposta, o mesmo que vai para o CAD, e o desenho da análise do ARMVIGAANALISE) em SVG, as séries dos diagramas e da
/// protensão (a página só desenha os gráficos), as seções com armaduras e cordoalhas, a fretagem, o modelo 3D (as barras do
/// <see cref="Modelo3D.VigaRebarLayout"/>, as do Revit) e o relatório com as abas.
/// </summary>
public static class RespostaJanelaViga
{
    private static string N(double x, string f = "0.##") => Fmt.Virgula(x, f);
    private static double Cm(double ft) => ft * 30.48;

    public static ValorJson Montar(CalculoJanelaViga c, string unidades, ConfiguracaoArmadura cfg)
    {
        cfg ??= new ConfiguracaoArmadura();
        var o = ValorJson.NovoObjeto();
        var calc = c.Calculo; var r = c.Analise; var rp = calc.Protensao;
        o.Definir("viga", ContratoJanelaViga.ParaJson(c.Dados));
        o.Definir("resumo", Resumo(c));
        o.Definir("avisos", Lista(Avisos(c)));

        // ---- folha 2D: o detalhamento proposto e, abaixo dele, o desenho da análise (as entidades que o CAD desenha)
        var u = UnidadesJanela.De(unidades);
        var desFolha = DesenhoSvg.De(c.Folha, cfg);
        var analise = DesenhoAnaliseViga.Gerar(r, c.Dados.Entrada, c.Dados.Valores, u, c.Catalogo, 50, cfg.AlturaTextoMm, calc);
        var desAnalise = DesenhoSvg.De(analise, cfg, comRa: false);
        var (svg, yFim, x0, x1) = DesenhoSvg.DocumentoEmpilhado(new[] { desFolha, desAnalise }, 80);
        var folha = ValorJson.NovoObjeto();
        folha.Definir("svg", svg); folha.Definir("yFim", yFim); folha.Definir("x0", x0); folha.Definir("x1", x1);
        folha.Definir("L", r.L);
        o.Definir("folha", folha);

        o.Definir("diagramas", Diagramas(r));
        if (rp != null && rp.Modelos.Count > 0) o.Definir("protensao", SeriesProtensao(rp));
        o.Definir("secoes", SecoesJanelaViga.Secoes(c));
        o.Definir("fretagem", SecoesJanelaViga.Fretagem(c, u));
        o.Definir("modelo3d", Modelo3D(c));
        o.Definir("relatorio", RelatorioJanelaViga.Abas(c, unidades, cfg, desFolha.Ra));
        o.Definir("proposta", Proposta(calc.Proposta));
        o.Definir("unidades", UnidadesJanela.Json(unidades));
        // cargas lineares (kN/m) para as colunas do formulário: laje (valor × vão de influência), peso próprio da viga e da capa
        var ent = c.Dados.Entrada;
        o.Definir("cargas", ValorJson.NovoObjeto().Definir("lajePP", ent.LajePP.Linear).Definir("lajeCP", ent.LajeCP.Linear).Definir("lajeSC", ent.LajeSC.Linear)
            .Definir("ppViga", r.PPViga).Definir("ppCapa", calc.GCapa).Definir("ppPorTrecho", r.PPPorTrecho)
            .Definir("ppTrechos", r.PPPorTrecho ? "Peso próprio por trecho de seção: " + string.Join("; ", r.Trechos.Select((t, i) => $"{(char)('A' + i)} {t.Secao} = {u.Texto("kN/m", r.PPTrechos[i])}")) : ""));
        if (rp != null && rp.Grupos.Count > 0)
        {
            int nT = rp.Grupos.Sum(g => g.Quantidade);
            double ap = rp.Grupos.Sum(g => g.Ap), pi = rp.Grupos.Sum(g => g.Ap * g.SigmaPi / 10), sMax = rp.Grupos.Max(g => g.SigmaPi);
            o.Definir("protInfo", $"{nT} cordoalhas · Ap = {N(ap, "0.00")} cm² · Pi = {u.Texto("kN", pi, "0.0")} · σpi máx. = {N(sMax, "0")} MPa (lim. 0,77·fptk = {N(0.77 * rp.Fptk, "0")} MPa)");
        }
        if (c.Dados.Poligonal && AnaliseViga.PoligonoValido(c.Dados.ContornoVao()) is { } sp)
        {
            var perfil = PerfilLarguras.DePoligono(sp.Contorno);
            o.Definir("poligono", ValorJson.NovoObjeto().Definir("A", sp.Area).Definir("I", sp.Iy).Definir("yc", sp.CG.Z).Definir("h", sp.H).Definir("bwMin", perfil.BwMin));
        }
        return o;
    }

    private static ValorJson Lista(IEnumerable<string> l) { var a = ValorJson.NovaLista(); foreach (var s in l) a.Adicionar(ValorJson.De(s)); return a; }

    /// <summary>Todas as verificações da viga: as do cálculo (K, KP) e as do detalhamento proposto (V, D, G do template).</summary>
    public static List<ResultadoVerificacao> Verificacoes(CalculoJanelaViga c) =>
        c.Calculo.Verificacoes.Concat(c.Folha.Verificacoes.Where(v => c.Calculo.Verificacoes.All(k => k.Codigo != v.Codigo || k.Descricao != v.Descricao))).ToList();

    public static string Situacao(SituacaoVerificacao s) => s == SituacaoVerificacao.Ok ? "OK" : s == SituacaoVerificacao.NaoAtende ? "NÃO ATENDE" : "CONFERIR";

    /// <summary>Avisos do cálculo, do detalhamento e da análise, sem repetir (os das verificações já estão na tabela delas).</summary>
    public static List<string> Avisos(CalculoJanelaViga c)
    {
        var verif = new HashSet<string>(c.Folha.Verificacoes.Select(v => v.Mensagem));
        return c.Avisos.Concat(c.Analise.Avisos).Concat(c.Calculo.Avisos).Concat(c.Folha.Avisos.Where(a => !verif.Contains(a)))
            .Concat(c.Calculo.Protensao?.Avisos ?? new List<string>()).Distinct().ToList();
    }

    private static ValorJson Resumo(CalculoJanelaViga c)
    {
        var v = c.Dados.Valores; var ver = Verificacoes(c);
        var o = ValorJson.NovoObjeto();
        var geral = ver.Count == 0 ? SituacaoVerificacao.Ok : ver.Max(x => x.Situacao);
        o.Definir("situacao", Situacao(geral));
        o.Definir("nNao", ver.Count(x => x.Situacao == SituacaoVerificacao.NaoAtende));
        o.Definir("nConf", ver.Count(x => x.Situacao == SituacaoVerificacao.Conferir));
        o.Definir("nTotal", ver.Count);
        o.Definir("ms", c.Milissegundos);
        o.Definir("modelos", string.Join(" + ", c.Analise.Modelos.Select(m => m.Nome)));
        double capa = TemplateVigaPreMoldada.Capa(v);
        string forma = DadosVigaJanela.FormasSecao.FirstOrDefault(q => q.Id == c.Dados.Forma).Rotulo ?? "poligonal";
        if (c.Dados.Forma == "P") forma = "poligonal";
        o.Definir("titulo", c.Dados.Poligonal ? $"{c.Dados.Nome} ({forma}, h = {N(v.Numero("H"), "0.#")})"
                                              : $"{c.Dados.Nome} ({N(v.Numero("B"), "0.#")} x {N(v.Numero("H"), "0.#")}{(capa > 0 ? "+" + N(capa, "0.#") : "")})");
        o.Definir("subtitulo", $"{(c.Dados.Protendida ? "Viga protendida — pré-tração" : "Viga de concreto armado")} · {string.Join(" + ", c.Analise.Modelos.Select(m => "modelo " + m.Nome.ToLowerInvariant()))} · C{N(v.Numero("Fck"), "0")} · CAA {v["ClasseAgressividade"]}");
        return o;
    }

    private static ValorJson Arr(IEnumerable<double> xs, string f = "0.####")
    {
        var a = ValorJson.NovaLista();
        foreach (var x in xs) a.Adicionar(double.IsNaN(x) || double.IsInfinity(x) ? ValorJson.Nulo : ValorJson.De(Math.Round(x, 4)));
        return a;
    }

    /// <summary>Séries da análise (cm, kN, kN·m; flechas em cm, para baixo +): por modelo e a envoltória do ELU.</summary>
    private static ValorJson Diagramas(ResultadoAnaliseViga r)
    {
        var o = ValorJson.NovoObjeto();
        o.Definir("L", r.L); o.Definir("xa", r.ApoioE); o.Definir("xb", r.L - r.ApoioD); o.Definir("vao", r.Vao);
        o.Definir("flechaLimite", r.Vao / 250);
        var ms = ValorJson.NovaLista();
        foreach (var m in r.Modelos)
        {
            var q = ValorJson.NovoObjeto();
            q.Definir("nome", m.Nome);
            q.Definir("x", Arr(m.Elu.Select(p => p.X)));
            q.Definir("md", Arr(m.Elu.Select(p => p.M)));
            q.Definir("vd", Arr(m.Elu.Select(p => p.V)));
            q.Definir("flecha", Arr(m.Els.Select(p => p.Flecha)));
            if (m.FlechaTotal.Count == m.Els.Count) q.Definir("flechaTotal", Arr(m.FlechaTotal.Select(p => p.Flecha)));
            var rea = ValorJson.NovaLista();
            foreach (var (lado, sel) in new[] { ("esquerdo", (Func<(double E, double D), double>)(t => t.E)), ("direito", t => t.D) })
            {
                double g = sel(m.Reacoes[CasoViga.PP]) + sel(m.Reacoes[CasoViga.CP]), qq = sel(m.Reacoes[CasoViga.SC]);
                rea.Adicionar(ValorJson.NovoObjeto().Definir("apoio", lado).Definir("g", g).Definir("q", qq));
            }
            q.Definir("reacoes", rea);
            ms.Adicionar(q);
        }
        o.Definir("modelos", ms);
        var env = ValorJson.NovoObjeto();
        env.Definir("x", Arr(r.Envoltoria.Select(p => p.X)));
        env.Definir("mmax", Arr(r.Envoltoria.Select(p => p.MMax))); env.Definir("mmin", Arr(r.Envoltoria.Select(p => p.MMin)));
        env.Definir("vmax", Arr(r.Envoltoria.Select(p => p.VMax))); env.Definir("vmin", Arr(r.Envoltoria.Select(p => p.VMin)));
        o.Definir("envoltoria", env);
        return o;
    }

    /// <summary>Séries da protensão do 1º modelo (força P0/P∞ em kN, tensões em MPa — tração +, flechas em cm) e os limites.</summary>
    private static ValorJson SeriesProtensao(ResultadoProtensao rp)
    {
        var m = rp.Modelos[0];
        int passo = Math.Max(1, m.X.Length / 200);
        IEnumerable<double> Am(double[] a) => a == null ? Enumerable.Empty<double>() : a.Where((_, i) => i % passo == 0 || i == a.Length - 1);
        var o = ValorJson.NovoObjeto();
        o.Definir("modelo", m.Nome);
        o.Definir("x", Arr(Am(m.X)));
        o.Definir("p0", Arr(Am(m.P0))); o.Definir("pinf", Arr(Am(m.PInf)));
        var t = ValorJson.NovoObjeto();
        foreach (var (k, cb) in new[] { ("ato", CombinacaoProtensao.Ato), ("frequente", CombinacaoProtensao.Frequente), ("quasePermanente", CombinacaoProtensao.QuasePermanente), ("rara", CombinacaoProtensao.Rara) })
            if (m.Tensoes.TryGetValue(cb, out var tf))
                t.Definir(k, ValorJson.NovoObjeto().Definir("topo", Arr(Am(tf.Topo))).Definir("base", Arr(Am(tf.Base))));
        o.Definir("tensoes", t);
        o.Definir("limites", ValorJson.NovoObjeto().Definir("atoT", rp.LimiteTracaoAto).Definir("atoC", rp.LimiteCompressaoAto).Definir("fctf", rp.Fctf));
        // flechas: as do modelo que o desenho da análise (δ), o 3D e o relatório mostram (o da KP28), nas mesmas estações
        var mf = rp.ModeloDaFlecha ?? m;
        if (mf.X.Length != m.X.Length) mf = m;
        o.Definir("flechaAto", Arr(Am(mf.FlechaAto))); o.Definir("flechaInf", Arr(Am(mf.FlechaInfinita)));
        o.Definir("modeloFlecha", mf.Nome);
        o.Definir("flechaAtoMeio", mf.FlechaAto[mf.IMeio]); o.Definir("flechaInfMeio", mf.FlechaInfinita[mf.IMeio]);
        o.Definir("iMeio", m.IMeio / passo);
        return o;
    }

    private static ValorJson Proposta(ValoresTemplate v)
    {
        var o = ValorJson.NovoObjeto();
        foreach (var p in new TemplateVigaPreMoldada().Parametros) o.Definir(p.Nome, v[p.Nome]);
        return o;
    }

    // ------------------------------------------------------------------ 3D

    /// <summary>
    /// Barras 3D da seção poligonal (D57), pelo padrão da família: as longitudinais da seção do vão de ponta a ponta (a cobrimento; as que
    /// passam abaixo do fundo de um dente param na face do recorte) e as peças transversais (estribos, C, U, grampos, perna) nas posições
    /// das zonas de estribos do template — na terça, o estribo da ponta cheia até o meio da transição. O resto da elevação da folha vem do
    /// <see cref="Modelo3D.VigaRebarLayout"/> com a largura total da seção (como a folha desenha a poligonal): a armadura dos dentes, as
    /// alças, a barra soldada nas pontas da inferior e o porta-estribo do 2º estágio. Coordenadas da página: x ao longo, y para cima, z na
    /// largura com o eixo de simetria em 0.
    /// </summary>
    private static void BarrasDoPadrao3D(CalculoJanelaViga c, ValorJson bars)
    {
        var v = c.Calculo.Proposta; var cfg = new ConfiguracaoArmadura();
        double L = v.Numero("L"), cobP = v.Numero("CobPontas"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobL = v.Numero("CobLateral"), h = c.Secao.H;
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo);
        ValorJson Pt(double x, double y, double z) => ValorJson.NovaLista().Adicionar(ValorJson.De(Math.Round(x, 2))).Adicionar(ValorJson.De(Math.Round(z, 2))).Adicionar(ValorJson.De(Math.Round(y, 2)));
        void Barra(string f, string papel, double phi, bool fechada, IEnumerable<(double X, double Y, double Z)> pts)
        {
            var l = ValorJson.NovaLista();
            foreach (var (x, y, z) in pts) l.Adicionar(Pt(x, y, z));
            bars.Adicionar(ValorJson.NovoObjeto().Definir("f", f).Definir("papel", papel).Definir("d", phi / 10).Definir("fechada", fechada).Definir("p", l));
        }
        var vao = SecoesJanelaViga.PadraoEm(c, L / 2, cfg);
        double yc = (c.Secao.YMin + c.Secao.YMax) / 2;
        // abaixo do fundo do dente (a cobrimento) a barra para na face do recorte, como no VigaRebarLayout
        (double Ini, double Fim) Trecho(double z) =>
            (e.TemDente && z < h - e.Dente.Altura + cobF ? e.CompDente + cobP : cobP, d.TemDente && z < h - d.Dente.Altura + cobF ? L - d.CompDente - cobP : L - cobP);
        foreach (var b in vao.Barras)
        {
            string f = b.Funcao == "Inferior" ? "inf" : b.Funcao == "Superior" ? "sup" : b.Funcao == "Pele" ? "pele" : "aba";
            var (ini, fim) = Trecho(b.Z);
            if (fim - ini < 10) continue;
            Barra(f, nameof(BarRole.Longitudinal), b.Bitola, false, new[] { (ini, b.Y - yc, b.Z), (fim, b.Y - yc, b.Z) });
        }
        // barra transversal soldada nas pontas da 1ª camada inferior (a da folha), encostada por cima dela
        var inf1 = vao.Barras.Where(b => b.Funcao == "Inferior").ToList();
        if (v.SimNao("InfSoldada") && inf1.Count > 0)
        {
            double z1 = inf1.Min(b => b.Z);
            var cam = inf1.Where(b => b.Z < z1 + 0.5).ToList();
            double phi = cam.Max(b => b.Bitola), zs = z1 + phi / 10;
            var (ini, fim) = Trecho(z1);
            if (fim - ini >= 10)
                foreach (double x in new[] { ini + phi / 20, fim - phi / 20 })
                    Barra("inf", nameof(BarRole.BeamWelded), phi, false, new[] { (x, cam.Min(b => b.Y) - yc, zs), (x, cam.Max(b => b.Y) - yc, zs) });
        }
        // porta-estribo do 2º estágio: no topo do polígono, por dentro do estribo
        int nPorta = TemplateVigaPreMoldada.Capa(v) > 0 ? Math.Max(0, v.Inteiro("PortaEstriboQtd")) : 0;
        var topo = c.Secao.Contorno.Contorno.Where(q => Math.Abs(q.Z - h) < 1e-6).Select(q => q.Y - yc).ToList();
        if (nPorta > 0 && topo.Count >= 2)
        {
            double phiP = v.Numero("PortaEstriboBitola"), t = v.Numero("EstBitola") / 10, rp = phiP / 20;
            double zp = h + TemplateVigaPreMoldada.Capa(v) - cobT - t - rp, ya = topo.Min() + cobL + t + rp, yb = topo.Max() - cobL - t - rp;
            for (int i = 0; i < nPorta; i++)
            {
                double y = nPorta == 1 ? (ya + yb) / 2 : ya + i * (yb - ya) / (nPorta - 1);
                Barra("sup", nameof(BarRole.Longitudinal), phiP, false, new[] { (cobP, y, zp), (L - cobP, y, zp) });
            }
        }
        // dentes (largura total da seção, como a folha; D57: dente em seção poligonal não decidido) e alças
        var vt = new ValoresTemplate();
        foreach (var kv in v.Todos) vt[kv.Key] = kv.Value;
        vt["B"] = Fmt.N(c.Secao.B, "0.##"); vt["H"] = Fmt.N(h, "0.##");
        var extra = global::DEB.Core.Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout.BarrasDosDentes(vt, c.Catalogo)
            .Concat(global::DEB.Core.Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout.Compute(vt, cfg, 0, 0, new List<string>(), c.Catalogo).Where(b => b.Role == BarRole.LiftLoop));
        foreach (var bd in extra)
        {
            string f = Funcao(bd, h, cobF, cobT);
            foreach (var inst in bd.Instances())
                Barra(f, bd.Role.ToString(), bd.DiameterMm, bd.Closed, inst.Select(p => (Cm(p.A), Cm(p.B) - c.Secao.B / 2, Cm(p.C))));
        }
        var zonas = TemplateVigaPreMoldada.ZonasEstribos(v, cfg, L, e, d);
        var cache = new Dictionary<string, ArranjoSecaoViga>();
        foreach (double x in zonas.SelectMany(z => z.Posicoes))
        {
            var s = SecoesJanelaViga.SecaoEm(c, x);
            // a terça só muda de peça no meio da transição: uma chave por peça (vão ou ponta)
            // terça: na ponta e na transição o estribo é o da seção em x (variável); no vão, a perna
            double ench = c.Dados.Forma == "terca" ? s.Parametro("enchimento") : 0;
            string chave = ench >= 1 - 1e-9 ? "ponta" : ench >= 0.5 - 1e-9 ? "x" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) : "vao";
            if (!cache.TryGetValue(chave, out var arr)) cache[chave] = arr = chave == "vao" ? vao : SecoesJanelaViga.PadraoEm(c, x, cfg);
            double ycx = (s.YMin + s.YMax) / 2;
            foreach (var p in arr.Pecas) Barra("est", nameof(BarRole.Stirrup), p.Bitola, p.Fechada, p.Eixo.Select(q => (x, q.Y - ycx, q.Z)));
        }
    }

    /// <summary>Função da barra para as cores do 3D (inferior, superior, pele, estribo, dente, aba, alça).</summary>
    private static string Funcao(BarDef b, double h, double cobF, double cobT)
    {
        switch (b.Role)
        {
            case BarRole.Longitudinal:
            {
                double z = Cm(b.Points.Average(p => p.C));
                return z <= cobF + 6 ? "inf" : z >= h - cobT - 6 ? "sup" : "pele";
            }
            case BarRole.BeamWelded: return "inf";
            case BarRole.Stirrup: case BarRole.CrossTie: return "est";
            case BarRole.LiftLoop: return "alca";
            case BarRole.BeamGerber: case BarRole.BeamHanger: case BarRole.BeamTie: case BarRole.BeamHairpin: case BarRole.BeamStitch: return "dente";
            default: return "aba";
        }
    }

    /// <summary>
    /// Modelo 3D (cm; x ao longo, y para cima, z na largura com a alma centrada em 0): barras da proposta (as do Revit), cordoalhas por
    /// grupo com o isolamento, o concreto por trecho (dentes e vão), a capa e os apoios. A página só monta os tubos.
    /// </summary>
    public static ValorJson Modelo3D(CalculoJanelaViga c)
    {
        var v = c.Calculo.Proposta; var rp = c.Calculo.Protensao;
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo");
        var o = ValorJson.NovoObjeto();
        o.Definir("L", L); o.Definir("b", b); o.Definir("h", h); o.Definir("capa", TemplateVigaPreMoldada.Capa(v));
        // a capa em T/L (D63, item 11): faces na largura do 3D (z = b/2 − x da seção; o lado esquerdo da seção fica em z > 0)
        if (c.Calculo.CapaSecao is { } cp && cp.Existe)
        {
            // seção poligonal: as barras vão com z = y − eixo da caixa (sem espelhar); a capa idem (D63, ajuste de 01/12/2026)
            if (cp.Poligonal && c.Dados.Poligonal && c.Secao != null)
            {
                double bc = c.Secao.B / 2; o.Definir("capaZ0", cp.XIni - bc); o.Definir("capaZ1", cp.XFim - bc);
                if (cp.ComNervura) { o.Definir("capaNz0", cp.XNervIni - bc); o.Definir("capaNz1", cp.XNervFim - bc); }
            }
            else
            {
                o.Definir("capaZ0", b / 2 - cp.XFim); o.Definir("capaZ1", b / 2 - cp.XIni);
                if (cp.ComNervura) { o.Definir("capaNz0", b / 2 - cp.XNervFim); o.Definir("capaNz1", b / 2 - cp.XNervIni); }
            }
            // D70: a nervura do 2º estágio (b,2ºestágio × h,laje) sob a mesa
            if (cp.ComNervura) o.Definir("capaHl", cp.HLaje);
        }
        var bars = ValorJson.NovaLista();
        if (c.Dados.Poligonal && c.Secao != null) BarrasDoPadrao3D(c, bars);
        else
        foreach (var bd in c.Barras3D)
        {
            string f = Funcao(bd, h, cobF, cobT);
            foreach (var inst in bd.Instances())
            {
                var pts = ValorJson.NovaLista();
                foreach (var p in inst) pts.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(Math.Round(Cm(p.A), 2))).Adicionar(ValorJson.De(Math.Round(Cm(p.C), 2))).Adicionar(ValorJson.De(Math.Round(Cm(p.B) - b / 2, 2))));
                bars.Adicionar(ValorJson.NovoObjeto().Definir("f", f).Definir("papel", bd.Role.ToString()).Definir("d", bd.DiameterMm / 10).Definir("fechada", bd.Closed).Definir("p", pts));
            }
        }
        o.Definir("barras", bars);
        var cords = ValorJson.NovaLista();
        if (rp != null)
            foreach (var g in rp.Grupos)
                for (int i = 0; i < g.PosicoesX.Count; i++)
                    cords.Adicionar(ValorJson.NovoObjeto().Definir("grupo", g.Linha).Definir("num", i < g.Numeros.Count ? g.Numeros[i] : i + 1)
                        .Definir("y", g.Y).Definir("z", g.PosicoesX[i]).Definir("d", g.Bitola / 10).Definir("ini", g.Ini).Definir("fim", g.Fim)
                        .Definir("isoE", g.IsolE).Definir("isoD", g.IsolD));
        o.Definir("cordoalhas", cords);
        // concreto: trechos com a seção de cada um (dente, vão); a seção do vão é a do template (ou a alma, na poligonal)
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo);
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, lixo);
        var cortes = new List<double> { 0, L };
        if (e.TemDente) cortes.Add(e.CompDente);
        if (d.TemDente) cortes.Add(L - d.CompDente);
        if (aba.Existe) { cortes.Add(aba.Ini); cortes.Add(aba.Fim); }
        if (c.Dados.Forma == "terca")
        {
            // terça T: ponta cheia e a transição em 4 trechos, nas duas pontas
            double Pr(string k) => c.Dados.SecaoParametros.TryGetValue(k, out var q) ? q : Secoes.SecaoViga.ParametrosGerador("terca").First(z => z.Nome == k).Padrao;
            double cP = Pr("cP"), tP = Pr("tP");
            for (int k = 0; k <= 4; k++) { double xx = cP + tP * k / 4; cortes.Add(xx); cortes.Add(L - xx); }
        }
        cortes = cortes.Where(x => x >= 0 && x <= L).Distinct().OrderBy(x => x).ToList();
        var conc = ValorJson.NovaLista();
        for (int i = 0; i + 1 < cortes.Count; i++)
        {
            double xa = cortes[i], xb = cortes[i + 1];
            if (xb - xa < 1e-3) continue;
            double xm = (xa + xb) / 2;
            bool noDente = e.TemDente && xm < e.CompDente || d.TemDente && xm > L - d.CompDente;
            // no dente da poligonal, a largura total da seção (como a folha, com o aviso do D57)
            double bc = c.Dados.Poligonal && c.Secao != null && noDente ? c.Secao.B : b;
            var cont = c.Dados.Forma == "terca" && !noDente ? TemplateVigaPreMoldada.ContornoCentrado(SecoesJanelaViga.SecaoEm(c, xm)).Select(p => (p.Y + bc / 2, p.Z)).ToList()
                : c.Dados.Poligonal && !noDente ? SecoesJanelaViga.PoligonoCentrado(c.Dados).Select(p => (p.Y + bc / 2, p.Z)).ToList()
                // o contorno do template está nas coordenadas da seção do CAD (lado esquerdo à esquerda, x = b − y do 3D); as barras 3D
                // (VigaRebarLayout, as do Revit) usam y = b − x: sem espelhar, a aba de um lado só ficava do lado oposto ao da armadura
                : AnaliseViga.ContornoSecao(xm, bc, h, L, e, d, aba).Select(p => (bc - p.Item1, p.Item2)).Reverse().ToList();
            var pol = ValorJson.NovaLista();
            foreach (var (y, z) in cont) pol.Adicionar(ValorJson.NovaLista().Adicionar(ValorJson.De(Math.Round(y - bc / 2, 2))).Adicionar(ValorJson.De(Math.Round(z, 2))));
            conc.Adicionar(ValorJson.NovoObjeto().Definir("x0", xa).Definir("x1", xb).Definir("pol", pol));
        }
        o.Definir("concreto", conc);
        var r = c.Analise;
        var aps = ValorJson.NovaLista();
        foreach (var (x, ext) in new[] { (r.ApoioE, e), (r.L - r.ApoioD, d) })
        {
            double w = Math.Max(10, Math.Min(30, ext.TemDente ? ext.CompDente : 20)), xc = Math.Min(Math.Max(x, w / 2), L - w / 2);
            aps.Adicionar(ValorJson.NovoObjeto().Definir("x", xc).Definir("w", w).Definir("y", ext.TemDente ? ext.Recorte(h) : 0));
        }
        o.Definir("apoios", aps);
        // deformada (envoltória do ELS quase permanente com fissuração e fluência; sem ela, a elástica), cm; na protendida, a flecha no
        // tempo infinito do cálculo da protensão (com a contraflecha), a mesma do desenho da análise
        var mod = r.Modelos.OrderByDescending(m => m.FlechaTotal.Count > 0 ? m.FlechaTotal.Max(p => p.Flecha) : m.Els.Max(p => p.Flecha)).First();
        var fl = mod.FlechaTotal.Count > 0 ? mod.FlechaTotal.Select(p => (p.X, p.Flecha)).ToList() : mod.Els.Select(p => (p.X, p.Flecha)).ToList();
        if (rp?.ModeloDaFlecha is { } mp) fl = mp.X.Select((x, i) => (x, mp.FlechaInfinita[i])).ToList();
        o.Definir("deformada", ValorJson.NovoObjeto().Definir("x", Arr(fl.Select(p => p.X))).Definir("d", Arr(fl.Select(p => p.Item2))));
        return o;
    }
}
