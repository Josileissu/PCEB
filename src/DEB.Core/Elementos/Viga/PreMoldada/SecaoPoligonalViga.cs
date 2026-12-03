using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Geometria.Secao;
using DEB.Core.Modelo;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Seção do vão como polígono no template (D57): I com mísulas, calha U, terça T (geradores com parâmetros) ou os vértices digitados. Com
/// uma delas, a planta e a elevação usam a envoltória (b = largura total, h = altura do polígono), as seções desenham o polígono com o
/// padrão de armadura da família (<see cref="PadroesArmaduraSecao"/>) e as peças do padrão vão para a relação do aço. "Do template" =
/// alma b × h com aba e ressalto, como antes (nada muda).
/// </summary>
public sealed partial class TemplateVigaPreMoldada
{
    public const string SecaoDoTemplate = "Do template (alma b × h, aba, ressalto)", SecaoI = "I com mísulas", SecaoU = "Calha U",
        SecaoTerca = "Terça T (pontas cheias)", SecaoPoligono = "Poligonal (vértices)";

    private static IEnumerable<ParametroTemplate> ParametrosSecao() => new[]
    {
        P(G2, "SecaoForma", "Seção: forma", SecaoDoTemplate, tipo: TipoParametro.Opcao, opcoes: new[] { SecaoDoTemplate, SecaoI, SecaoU, SecaoTerca, SecaoPoligono },
          descricao: "D57: \"Do template\" = alma b × h (com aba e ressalto). I, calha U e terça T pelos parâmetros abaixo; poligonal pelos vértices. " +
                     "Com o polígono, b e h passam a ser a largura total e a altura dele, e as seções saem com o padrão de armadura da família."),
        P(G2, "SecaoParametros", "Seção: parâmetros (nome=valor; cm)", "", tipo: TipoParametro.Texto,
          descricao: "I: bw, h, bs, hs, ms, bi, hi, mi. Calha U: b, hE, hD, hf, tTopo, tBase. Terça T: bf, h, hf, hfp, bwTopo, bwBase, biP, cP, tP. Ausentes = padrão."),
        P(G2, "SecaoVertices", "Seção: vértices (x,y; x,y…; cm)", "", tipo: TipoParametro.Texto,
          descricao: "Contorno da seção do vão (x horizontal, y a partir do fundo), só com a forma poligonal."),
    };

    /// <summary>Id da forma da janela pela opção do template (null = do template).</summary>
    public static string FormaDaSecao(string opcao) => opcao switch
    {
        SecaoI => "I", SecaoU => "U", SecaoTerca => "terca", SecaoPoligono => "P", _ => null,
    };

    /// <summary>Opção do template pela forma da janela.</summary>
    public static string OpcaoDaForma(string forma) => forma switch
    {
        "I" => SecaoI, "U" => SecaoU, "terca" => SecaoTerca, "P" => SecaoPoligono, _ => SecaoDoTemplate,
    };

    public static Dictionary<string, double> LerParametrosSecao(string texto)
    {
        var d = new Dictionary<string, double>();
        foreach (var par in (texto ?? "").Split(';'))
        {
            var kv = par.Split('=');
            if (kv.Length == 2 && double.TryParse(kv[1].Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) d[kv[0].Trim()] = x;
        }
        return d;
    }

    public static string GravarParametrosSecao(IEnumerable<KeyValuePair<string, double>> p) => string.Join(";", p.Select(kv => kv.Key + "=" + Fmt.N(kv.Value, "0.###")));

    public static List<(double X, double Y)> LerVertices(string texto)
    {
        var l = new List<(double X, double Y)>();
        foreach (var par in (texto ?? "").Split(';'))
        {
            var q = par.Split(',');
            if (q.Length == 2 && double.TryParse(q[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                double.TryParse(q[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) l.Add((x, y));
        }
        return l;
    }

    public static string GravarVertices(IEnumerable<(double X, double Y)> p) => string.Join(";", p.Select(q => Fmt.N(q.X, "0.###") + "," + Fmt.N(q.Y, "0.###")));

    /// <summary>
    /// Seção do polígono do template em x (terça: a das pontas cheias e da transição; sem x, a do vão); null quando a seção é a do template
    /// (alma b × h) ou os vértices não formam área.
    /// </summary>
    public static SecaoViga SecaoPoligonalEm(ValoresTemplate v, double? x = null)
    {
        string forma = FormaDaSecao(v["SecaoForma"]);
        if (forma == null) return null;
        if (forma == "P")
        {
            var pts = LerVertices(v["SecaoVertices"]);
            if (pts.Count < 3 || Math.Abs(DeslocamentoPoligono.AreaComSinal(pts)) < 1e-6) return null;
            return SecaoViga.Digitada(pts);
        }
        return SecaoViga.DoGerador(forma, LerParametrosSecao(v["SecaoParametros"]), x, v.Numero("L"));
    }

    /// <summary>Contorno com o eixo de simetria (meio da caixa) em x = 0 e o fundo em z = 0 (o da análise e da protensão).</summary>
    public static List<(double Y, double Z)> ContornoCentrado(SecaoViga s)
    {
        double cy = (s.YMin + s.YMax) / 2;
        return s.Contorno.Contorno.Select(p => (p.Y - cy, p.Z)).ToList();
    }

    /// <summary>
    /// Seção da viga como polígono (D57), a do concreto armado: a do polígono do template (gerador ou vértices) ou a alma + aba do template
    /// no meio do vão (ou no meio da aba que não pega o meio).
    /// </summary>
    public static SecaoViga SecaoDaViga(ValoresTemplate v, IReadOnlyList<TipoDente> catalogo = null)
    {
        var sp = SecaoPoligonalEm(v);
        if (sp != null) return sp;
        catalogo ??= CatalogoDentes;
        var lixo = new List<string>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        var e = LerExtremidade(v, true, catalogo, lixo);
        var d = LerExtremidade(v, false, catalogo, lixo);
        var aba = LerAba(v, h, L, e, d, lixo);
        double x = aba.Existe && !aba.Em(L / 2) ? (aba.Ini + aba.Fim) / 2 : L / 2;
        return SecaoViga.DoTemplate(x, b, h, L, e, d, aba);
    }

    /// <summary>Volume da peça com o polígono (m³): a área integrada ao longo da peça (terça: pontas cheias); nos dentes, b × altura do dente.</summary>
    public static double VolumePoligonal(ValoresTemplate v, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d) =>
        Calculo.AnaliseViga.VolumeVariavel(x => SecaoPoligonalEm(v, x)?.Contorno ?? Pecas.SecaoPoligonal.Retangulo(b, h), b, h, L, e, d);

    /// <summary>
    /// Valores para desenhar a viga de seção poligonal: b = largura total e h = altura do polígono (planta e elevação pela envoltória), sem aba
    /// e sem ressalto (o polígono já é a seção). Avisa o que não se combina com ele.
    /// </summary>
    private static ValoresTemplate ValoresDoPoligono(ValoresTemplate v, SecaoViga s, List<string> avisos)
    {
        var p = new ValoresTemplate();
        foreach (var kv in v.Todos) p[kv.Key] = kv.Value;
        p["B"] = Fmt.N(s.B, "0.##"); p["H"] = Fmt.N(s.H, "0.##");
        if (!string.IsNullOrWhiteSpace(v["Aba"]) && v["Aba"] != AbaSem) avisos.Add("Seção poligonal: a aba do template não se aplica (o polígono já é a seção).");
        if (!string.IsNullOrWhiteSpace(v["Ressalto"]) && v["Ressalto"] != RessaltoSem) avisos.Add("Seção poligonal: o ressalto do template não se aplica (o polígono já é a seção).");
        p["Aba"] = AbaSem; p["Ressalto"] = RessaltoSem;
        if ((v["ExtE"] ?? Reta) != Reta || (v["ExtD"] ?? Reta) != Reta)
            avisos.Add("Seção poligonal com dente Gerber: o dente é desenhado com a largura total da seção — conferir (D57: dente em seção poligonal não decidido).");
        return p;
    }

    /// <summary>SEÇÃO X-X da forma do polígono, com as cotas da caixa (largura e altura) e a capa; devolve o y abaixo dela.</summary>
    private static double SecaoFormaPoligono(Ctx c, string id, SecaoViga s, double x0, double yTopo, CapaViga cp, double f = 1)
    {
        double hc = c.hC, esc = c.escC, y = yTopo;
        foreach (var t in c.Linhas($"SEÇÃO {id}-{id}", $"SECTION {id}-{id}")) { c.Texto(t, x0, y, 1.2 * hc); y -= 2 * hc; }
        c.Texto($"ESC 1:{esc:0}", x0, y, 0.8 * hc);
        // f: ampliação da seção na folha (D57: a seção na escala dos cortes; as cotas levam o valor real); a capa (e as cotas dela) em cima
        double sx0 = x0 + 4 * hc, sy1 = y - 5 * hc - FolgaTopoPoligono(c, cp, f), sy0 = sy1 - f * s.H;
        var pts = s.Contorno.Contorno.Select(q => (sx0 + f * (q.Y - s.YMin), sy0 + f * q.Z)).ToList();
        c.R.Contornos.Add(new ContornoTemplate { Vertices = pts, Fechado = true, Layer = "ARM-PILAR-SECAO" });
        string Real(double x) => f == 1 ? "" : Num(x, "0.#");
        c.Cota(sx0, sy0, sx0 + f * s.B, sy0, sx0 + f * s.B / 2, sy0 - 3 * hc, 0, esc, Real(s.B));
        c.Cota(sx0 + f * s.B, sy0, sx0 + f * s.B, sy1, sx0 + f * s.B + 3 * hc, sy0 + f * s.H / 2, Math.PI / 2, esc, Real(s.H));
        // 2º estágio: a capa no topo do polígono, em T/L com a mesa colaborante (D63, item 4 do ajuste de 01/12/2026), e as cotas dela
        CapaNaSecao(c, cp, sx0, sy1, f);
        CotasCapaNaSecao(c, cp, null, sx0, sy1, f);
        return sy0 - 6 * hc;
    }

    /// <summary>Nome da barra longitudinal do template que a barra do padrão representa (indicação na seção e relação do aço).</summary>
    private static string NomeLongDoPadrao(BarraPadrao b, List<LinhaLongViga> longs) => b.Funcao switch
    {
        "Inferior" => longs.FirstOrDefault(l => l.Inferior)?.Nome ?? "longsec",
        "Superior" => longs.FirstOrDefault(l => l.Funcao == FSuperior || l.Funcao == FConstrutiva)?.Nome ?? "longsec",
        "Pele" => longs.FirstOrDefault(l => l.Pele)?.Nome ?? "longsec",
        _ => "longsec",
    };

    /// <summary>
    /// SEÇÃO X-X - ARMADURA do polígono: o contorno, as peças do padrão (estribos, C, U, grampos, perna) em linha de detalhe, as barras em
    /// ponto com a indicação por grupo e as cordoalhas da tabela (centradas no eixo de simetria).
    /// </summary>
    private static void SecaoArmaduraPoligono(Ctx c, string id, SecaoViga s, ArranjoSecaoViga a, double x0, double yTopo, List<LinhaLongViga> longs,
        List<GrupoCordoalhas> cords, double xCorte, double L, ExtremidadeViga e, ExtremidadeViga d, double f = 1, CapaViga cp = null)
    {
        double hc = c.hC, y = yTopo;
        foreach (var t in c.Linhas($"SEÇÃO {id}-{id} - ARMADURA", $"SECTION {id}-{id} - REINFORCEMENT")) { c.Texto(t, x0, y, 1.2 * hc); y -= 2 * hc; }
        c.Texto($"ESC 1:{c.escC:0}", x0, y, 0.8 * hc);
        // a capa do 2º estágio fica acima do polígono (mesma folga da seção de forma, para as duas ficarem na mesma altura)
        double sx0 = x0 + 4 * hc, sy1 = y - 5 * hc - FolgaTopoPoligono(c, cp, f), sy0 = sy1 - f * s.H;
        (double X, double Y) P((double Y, double Z) q) => (sx0 + f * (q.Y - s.YMin), sy0 + f * q.Z);
        c.R.Contornos.Add(new ContornoTemplate { Vertices = s.Contorno.Contorno.Select(P).ToList(), Fechado = true, Layer = "ARM-FORMA" });
        // as peças do padrão sobem na capa (OpcoesPadraoSecao.Capa, D63 item 12)
        CapaNaSecao(c, cp, sx0, sy1, f);
        // as peças pela face do lado do concreto (a cobrimento da face), não pelo eixo
        foreach (var p in a.Pecas)
            c.R.Contornos.Add(new ContornoTemplate { Vertices = (p.Face.Count >= 2 ? p.Face : p.Eixo).Select(P).ToList(), Fechado = p.Fechada, Layer = "ARM-BARRA-DETALHE" });
        // estribo da nervura estreita (D70, item 4 de 03/12/2026): a indicação à esquerda, na altura da nervura (como no template retangular)
        if (a.Pecas.FirstOrDefault(p => p.Id == PadroesArmaduraSecao.IdNervura) is { } pn && pn.Face.Count >= 2)
        {
            var (fy, _) = P((pn.Face.Min(q => q.Y), 0));
            double yr = sy1 + f * (cp != null && cp.ComNervura ? cp.HLaje / 2 : (pn.Face.Max(q => q.Z) - s.H) / 2);
            double xEsq = sx0 + f * Math.Min(0, cp?.XIni ?? 0);
            c.R.Faixas.Add(new FaixaTemplate { Barra = BarraEstriboNervura, Tipo = TipoFaixa.Indicacao, Referencias = { (fy, yr) },
                Posicao = (xEsq - 4 * hc, yr), Escala = c.escC });
        }
        // indicações: a fila de baixo (inferior) embaixo e a de cima em cima, como no retângulo; os grupos espalhados (pele, mesas, paredes)
        // à direita, só com as barras da metade direita (o desenho fica limpo, como a pele do template)
        int kB = 0, kC = 0, kD = 0;
        double yMeio = (s.YMin + s.YMax) / 2;
        foreach (var g in a.Barras.GroupBy(b => NomeLongDoPadrao(b, longs)))
        {
            var lista = g.ToList();
            foreach (var b in lista) { var q = P((b.Y, b.Z)); c.R.Circulos.Add(new CirculoTemplate { X = q.Item1, Y = q.Item2, Raio = f * b.Bitola / 20, Layer = "ARM-BARRA-SECAO" }); }
            bool fila = lista.Max(b => b.Z) - lista.Min(b => b.Z) < 1;
            (double X, double Y) pos;
            List<(double X, double Y)> refs;
            if (fila && lista[0].Z < s.H / 2) { refs = lista.Select(b => P((b.Y, b.Z))).ToList(); pos = (sx0 + f * s.B / 2 + 2 * hc * kB, sy0 - (3 + 2 * kB++) * hc); }
            else if (fila) { refs = lista.Select(b => P((b.Y, b.Z))).ToList(); pos = (sx0 + f * s.B / 2 + 2 * hc * kC, sy1 + (cp != null && cp.Existe ? f * cp.Altura : 0) + (3 + 2 * kC++) * hc); }
            else
            {
                var dir = lista.Where(b => b.Y > yMeio + 1e-6).ToList();
                if (dir.Count == 0) dir = lista;
                refs = dir.Select(b => P((b.Y, b.Z))).ToList();
                pos = (sx0 + f * s.B + 4 * hc, sy0 + f * dir.Average(b => b.Z) - 2 * hc * kD++);
            }
            c.R.Faixas.Add(new FaixaTemplate { Barra = g.Key, Tipo = TipoFaixa.Indicacao, Referencias = refs, Escala = c.escC, Posicao = pos });
        }
        // cordoalhas da tabela no x do corte (centradas no eixo; as que passam no recorte do dente ficam de fora)
        double yc = (s.YMin + s.YMax) / 2;
        foreach (var g in cords)
            foreach (var (_, cx, cy) in g.Cordoalhas)
            {
                bool noDente = e.TemDente && xCorte < e.CompDente || d.TemDente && xCorte > L - d.CompDente;
                if (noDente) continue;
                var q = P((yc + cx, cy));
                c.R.Circulos.Add(new CirculoTemplate { X = q.Item1, Y = q.Item2, Raio = f * g.Bitola / 20, Layer = "ARM-CORDOALHA" });
            }
    }

    /// <summary>
    /// Formas das peças do padrão para a relação do aço, uma por id, em coluna a partir de (x, y): a 1ª é o "estribo" das zonas (com a
    /// multiplicidade nas repetições: o par de C = 2); as outras levam a quantidade = posições dos estribos × peças por seção.
    /// </summary>
    private static List<BarraTemplate> FormasPecasPoligono(ConfiguracaoArmadura cfg, ArranjoSecaoViga a, int posicoes, double escala, string principal = null)
    {
        var r = new List<BarraTemplate>();
        var grupos = a.Pecas.GroupBy(p => p.Id).ToList();
        string idPrincipal = principal ?? grupos.FirstOrDefault()?.Key;
        foreach (var g in grupos)
        {
            var p = g.First();
            int rep = g.Count();
            // estribo da nervura estreita (D70): a barra do template, contada pelas faixas dela (uma vez só: a terça monta o padrão duas vezes)
            bool nerv = g.Key == PadroesArmaduraSecao.IdNervura;
            if (nerv && principal == "-") continue;
            string nome = nerv ? BarraEstriboNervura : g.Key == idPrincipal ? "estribo" : "estribo_" + g.Key;
            var bt = new BarraTemplate { Nome = nome, Bitola = p.Bitola, Aco = p.Aco, Estribo = true, Escala = escala, Quantidade = g.Key == idPrincipal || nerv ? 1 : Math.Max(1, posicoes), Repeticoes = rep };
            if (p.Fechada && p.Ganchos)
            {
                // medida externa: o eixo afastado φ/2 para fora (como o FormaEstribo do retângulo)
                var ext = DeslocamentoPoligono.ParaDentro(p.Eixo, -p.Bitola / 20);
                var f = Estribos.GeradorEstribo.FechadoPadrao(ext.Select(q => (q.Y, q.Z)).ToList(), p.Bitola, p.Aco, cfg.Dobramento, FormatoSegmento.Gancho45);
                bt.Vertices.AddRange(f.Vertices.Select(q => (q.X, q.Y)));
                bt.Formatos.AddRange(f.Formatos);
                foreach (var sb in f.Sobrepostos) bt.Sobrepostos.Add(sb);
                foreach (var cb in f.Cotados) bt.Cotados.Add(cb);
            }
            else if (p.Ganchos && p.Eixo.Count == 2)
            {
                double lg = cfg.Dobramento.ComprimentoGancho(FormatoSegmento.Gancho45, p.Bitola, p.Aco, estribo: true), dd = lg * Math.Sqrt(0.5);
                var (q0, q1) = (p.Eixo[0], p.Eixo[1]);
                double comp = Math.Sqrt((q1.Y - q0.Y) * (q1.Y - q0.Y) + (q1.Z - q0.Z) * (q1.Z - q0.Z)) + p.Bitola / 10;
                // na horizontal, com os ganchos de 135° para dentro (a forma do grampo do pilar)
                bt.Vertices.AddRange(new[] { (q0.Y + dd, q0.Z - dd), (q0.Y, q0.Z), (q0.Y + comp, q0.Z), (q0.Y + comp - dd, q0.Z - dd) });
                bt.Formatos.AddRange(new[] { FormatoSegmento.Gancho45, FormatoSegmento.Linha, FormatoSegmento.Gancho45 });
            }
            else
            {
                // medidas externas (o CAD lê os vértices da forma assim): o comprimento da relação é o da peça (antes ia o eixo e a relação
                // saía menor; correção aprovada pelo engenheiro, 27/11/2026)
                var me = DeslocamentoPoligono.MedidaExterna(p.Eixo, p.Fechada, p.Bitola / 20);
                bt.Vertices.AddRange(me.Select(q => (q.Y, q.Z)));
                for (int i = 0; i + 1 < me.Count; i++) bt.Formatos.Add(FormatoSegmento.Linha);
                if (p.Fechada) { bt.Fechada = true; bt.Formatos.Add(FormatoSegmento.Linha); }
            }
            r.Add(bt);
        }
        return r;
    }

    /// <summary>
    /// Estribo variável (VAR) da transição da terça (D57): a forma é a do estribo no fim da transição (o menor) e a relação do aço leva o
    /// comprimento de cada um (posição a posição, nas duas pontas), com o lado de baixo marcado como variável.
    /// </summary>
    private static BarraTemplate EstriboVarTransicao(ValoresTemplate v, ConfiguracaoArmadura cfg, IEnumerable<double> posicoes, double xFim, double escala)
    {
        var lista = posicoes.ToList();
        if (lista.Count == 0) return null;
        var o = OpcoesPadraoSecao.DoTemplate(v, false, cfg);
        PecaSecao PecaEm(double x) => PadroesArmaduraSecao.Montar(SecaoPoligonalEm(v, x), o).Pecas.FirstOrDefault(p => p.Fechada);
        var base0 = PecaEm(xFim);
        if (base0 == null) return null;
        var bt = FormasPecasPoligono(cfg, new ArranjoSecaoViga { Pecas = { base0 } }, lista.Count, escala, principal: "-")[0];
        bt.Nome = "estribo_transicao";
        // o lado de baixo (o mais baixo e horizontal) varia
        for (int i = 0; i + 1 < bt.Vertices.Count; i++)
        {
            double zmin = bt.Vertices.Min(q => q.Y);
            if (Math.Abs(bt.Vertices[i].Y - zmin) < 1e-6 && Math.Abs(bt.Vertices[i + 1].Y - zmin) < 1e-6) { bt.SegmentosVar.Add(i); break; }
        }
        foreach (double x in lista)
        {
            var p = PecaEm(x);
            if (p == null) continue;
            var (geo, _) = DEB.Core.Calculo.ComprimentoPorEixo.Montar(p.Eixo.Select(q => (q.Y, q.Z, 0.0)).ToList(), true, p.Bitola, p.Aco, true, true, cfg);
            bt.ComprimentosVar.Add(Math.Round(geo.Sum(g => g.Comprimento), 1));
        }
        return bt;
    }

    /// <summary>
    /// Terça T: divide as zonas dos estribos nas divisas da seção cheia (cP + tP/2 de cada ponta). Devolve as zonas novas e os trechos
    /// cheios (onde vai o estribo fechado da ponta; no resto, a perna única).
    /// </summary>
    private static List<ZonaEstriboViga> DividirZonasTerca(List<ZonaEstriboViga> zonas, double xa, double xb, ConfiguracaoArmadura cfg, double cP = 0)
    {
        var r = new List<ZonaEstriboViga>();
        double L = xa + xb;   // xb = L − xa
        foreach (var z in zonas)
        {
            var cortes = new List<double> { z.X1 };
            foreach (var xc in new[] { cP, xa, xb, L - cP }) if (xc > z.X1 + 1 && xc < z.X2 - 1) cortes.Add(xc);
            cortes.Add(z.X2);
            cortes = cortes.Distinct().OrderBy(q => q).ToList();
            for (int i = 0; i + 1 < cortes.Count; i++)
            {
                double m = (cortes[i] + cortes[i + 1]) / 2, dx = Math.Min(m, L - m);
                string nome = dx < cP ? "cheia" : dx < xa ? "transicao" : z.Nome;
                r.Add(new ZonaEstriboViga { Nome = nome, X1 = cortes[i], X2 = cortes[i + 1], Esp = z.Esp, Contada = z.Contada, Ramos = z.Ramos, Barra = z.Barra });
            }
        }
        for (int i = 0; i < r.Count; i++) r[i].Posicionar(i == r.Count - 1, cfg);
        return r;
    }
}
