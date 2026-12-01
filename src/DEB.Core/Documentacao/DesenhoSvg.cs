using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DEB.Core.Calculo;
using DEB.Core.Configuracao;
using DEB.Core.Descricao;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using DEB.Core.Numeracao;
using DEB.Core.RelacaoAco;

namespace DEB.Core.Documentacao;

/// <summary>
/// O desenho de um <see cref="ResultadoTemplate"/> em SVG (D56, janela de análise de viga): as MESMAS entidades que o CAD desenha
/// (ComandosTemplate.Desenhar) — contornos, círculos, hachuras, textos, cotas, tabelas, barras com a descrição e as cotas dos
/// trechos, faixas e indicações — e a relação do aço montada pelo serviço de RA do núcleo. As regras de texto (descrição, faixa,
/// numeração, comprimento) são as do núcleo (<see cref="FormatadorDescricao"/>, <see cref="TextoFaixa"/>, <see cref="Numerador"/>,
/// <see cref="CalculoComprimento"/>); o que é só do CAD (estilo de cota, posição fina dos textos das faixas) é aproximado.
/// Coordenadas em cm (y para cima, como no template); no SVG o y é invertido. Cada entidade leva uma classe pelo layer
/// (<see cref="Classe"/>): as cores ficam com a folha de estilo da página (tema claro/escuro).
/// </summary>
public sealed class DesenhoSvg
{
    private readonly StringBuilder _sb = new StringBuilder();
    private double _x0 = double.PositiveInfinity, _y0 = double.PositiveInfinity, _x1 = double.NegativeInfinity, _y1 = double.NegativeInfinity;
    private readonly double _dx, _dy;

    /// <summary>Caixa do que foi desenhado, em coordenadas do SVG (cm; y para baixo).</summary>
    public (double X0, double Y0, double X1, double Y1) Caixa => double.IsInfinity(_x0) ? (0, 0, 0, 0) : (_x0, _y0, _x1, _y1);
    /// <summary>Elementos SVG (sem o &lt;svg&gt; de fora).</summary>
    public string Corpo => _sb.ToString();
    /// <summary>Relação do aço das barras do desenho (numeradas do N1, como num detalhamento sozinho no desenho).</summary>
    public ResultadoRA Ra { get; private set; }
    /// <summary>Número (N) de cada barra do resultado, pela ordem de <see cref="ResultadoTemplate.Barras"/>.</summary>
    public List<int> Numeros { get; } = new List<int>();

    private DesenhoSvg(double dx, double dy) { _dx = dx; _dy = dy; }

    private static string F(double v) => (Math.Round(v, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
    private double X(double x) => x + _dx;
    private double Y(double y) => -(y + _dy);
    private void Ext(double sx, double sy) { if (double.IsNaN(sx) || double.IsNaN(sy)) return; _x0 = Math.Min(_x0, sx); _x1 = Math.Max(_x1, sx); _y0 = Math.Min(_y0, sy); _y1 = Math.Max(_y1, sy); }

    /// <summary>Texto seguro para XML (e sem os códigos de símbolo do CAD: %%c → ø, %%d → °, %%p → ±).</summary>
    public static string Esc(string s)
    {
        s = (s ?? "").Replace("%%c", "ø").Replace("%%C", "ø").Replace("%%d", "°").Replace("%%D", "°").Replace("%%p", "±").Replace("%%P", "±");
        var b = new StringBuilder(s.Length + 8);
        foreach (char c in s)
            switch (c)
            {
                case '&': b.Append("&amp;"); break;
                case '<': b.Append("&lt;"); break;
                case '>': b.Append("&gt;"); break;
                case '"': b.Append("&quot;"); break;
                default: if (c >= 0x20 || c == '\n') b.Append(c); break;
            }
        return b.ToString();
    }

    /// <summary>Classe CSS pelo layer do template (forma, oculto, barra, cordoalha, texto, cota, análise…).</summary>
    public static string Classe(string layer)
    {
        string l = (layer ?? "").ToUpperInvariant();
        if (l == "ARM-FORMA" || l == "ARM-PILAR-SECAO") return "cc";
        if (l.Contains("OCULTO") || l == "ARM-FURO-OCULTO") return "oc";
        if (l == "ARM-FURO") return "cc";
        if (l == "ARM-CORDOALHA-ISOLADA") return "cdi";
        if (l.Contains("CORDOALHA")) return "cd";
        if (l == "ARM-ISOLAMENTO") return "iso";
        if (l == "ARM-ALCA") return "alca";
        if (l.Contains("BARRA") || l == "ARM-INSERTO") return "ar";
        if (l.Contains("EIXO") || l.Contains("CORTE")) return "ei";
        if (l.Contains("HACHURA")) return "hach";
        if (l.StartsWith("PCEB_DIAGRAMA_CORTANTE")) return "dv";
        if (l.StartsWith("PCEB_DIAGRAMA_FLETOR")) return "dm";
        if (l.StartsWith("PCEB_DESLOCADA")) return "dd";
        if (l.StartsWith("PCEB_CARGAS")) return "ld";
        if (l.StartsWith("PCEB_SUPORTE")) return "ap";
        if (l.StartsWith("PCEB_SEMI")) return "mola";
        if (l.StartsWith("PCEB_BARRA")) return "bm";
        if (l.StartsWith("PCEB_NÓ") || l.StartsWith("PCEB_NO")) return "bm";
        if (l.StartsWith("PCEB_SE")) return "cc";
        if (l.StartsWith("PCEB_TABELA")) return "tbl";
        if (l == "ARM-CONFERIR") return "tm";
        if (l.Contains("TEXTO") || l.StartsWith("PCEB_TEXTOS") || l.StartsWith("PCEB_MEMORIA")) return "tx";
        return "cc";
    }

    /// <summary>Classe dos textos (cor) pelo layer.</summary>
    private static string ClasseTexto(string layer)
    {
        string c = Classe(layer);
        return c switch { "cd" => "tcd", "cdi" => "tae", "dv" => "tv", "dm" => "tm", "dd" => "td", "ld" => "tl", "tm" => "tm", _ => "" };
    }

    // ------------------------------------------------------------------ primitivas

    private void Linha(double x1, double y1, double x2, double y2, string cls)
    {
        double a = X(x1), b = Y(y1), c = X(x2), d = Y(y2);
        _sb.Append("<line class=\"").Append(cls).Append("\" x1=\"").Append(F(a)).Append("\" y1=\"").Append(F(b))
           .Append("\" x2=\"").Append(F(c)).Append("\" y2=\"").Append(F(d)).Append("\"/>");
        Ext(a, b); Ext(c, d);
    }

    /// <summary>Polilinha com bulges (arcos), como a LWPOLYLINE do CAD.</summary>
    private void Polilinha(IList<(double X, double Y)> v, IList<double> bulges, bool fechada, string cls, bool preenchida = false)
    {
        if (v == null || v.Count < 2) { if (v != null && v.Count == 1) Ext(X(v[0].X), Y(v[0].Y)); return; }
        var d = new StringBuilder();
        d.Append('M').Append(F(X(v[0].X))).Append(' ').Append(F(Y(v[0].Y)));
        int n = fechada ? v.Count : v.Count - 1;
        for (int i = 0; i < n; i++)
        {
            var p = v[i]; var q = v[(i + 1) % v.Count];
            double bu = bulges != null && i < bulges.Count ? bulges[i] : 0;
            Ext(X(p.X), Y(p.Y)); Ext(X(q.X), Y(q.Y));
            if (Math.Abs(bu) < 1e-9) { d.Append(" L").Append(F(X(q.X))).Append(' ').Append(F(Y(q.Y))); continue; }
            double c = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
            if (c < 1e-9) continue;
            double theta = 4 * Math.Atan(Math.Abs(bu)), r = c / (2 * Math.Sin(theta / 2));
            int grande = theta > Math.PI ? 1 : 0;
            // bulge > 0 = anti-horário no CAD (y para cima); com o y invertido no SVG o sentido também inverte
            int sentido = bu > 0 ? 0 : 1;
            d.Append(" A").Append(F(r)).Append(' ').Append(F(r)).Append(" 0 ").Append(grande).Append(' ').Append(sentido).Append(' ')
             .Append(F(X(q.X))).Append(' ').Append(F(Y(q.Y)));
            // a flecha do arco também entra na caixa
            var (mx, my) = MeioArco(p, q, bu);
            Ext(X(mx), Y(my));
        }
        if (fechada) d.Append(" Z");
        _sb.Append("<path class=\"").Append(cls).Append(preenchida ? " sol" : "").Append("\" d=\"").Append(d).Append("\"/>");
    }

    /// <summary>Ponto do meio de um trecho em arco (bulge).</summary>
    private static (double X, double Y) MeioArco((double X, double Y) p, (double X, double Y) q, double bulge)
    {
        double mx = (p.X + q.X) / 2, my = (p.Y + q.Y) / 2, dx = q.X - p.X, dy = q.Y - p.Y, c = Math.Sqrt(dx * dx + dy * dy);
        if (c < 1e-12 || Math.Abs(bulge) < 1e-12) return (mx, my);
        double s = bulge * c / 2;   // flecha (sagitta) com sinal: à esquerda do sentido p→q quando bulge > 0
        return (mx - dy / c * s, my + dx / c * s);
    }

    private void Circulo(double x, double y, double r, string cls)
    {
        double a = X(x), b = Y(y);
        _sb.Append("<circle class=\"").Append(cls).Append("\" cx=\"").Append(F(a)).Append("\" cy=\"").Append(F(b)).Append("\" r=\"").Append(F(r)).Append("\"/>");
        Ext(a - r, b - r); Ext(a + r, b + r);
    }

    /// <summary>
    /// Texto com a altura do CAD (altura das maiúsculas); <paramref name="al"/> 0 esquerda, 1 centro, 2 direita; <paramref name="vert"/>
    /// 0 = ancorado na base, 1 = no meio (MText MiddleCenter), 2 = no topo. Ângulo em rad (anti-horário, como no CAD).
    /// Linhas separadas por "\P" ou quebra de linha viram linhas do SVG.
    /// </summary>
    private void Texto(string s, double x, double y, double h, double ang, int al, string cls, int vert = 0)
    {
        if (string.IsNullOrWhiteSpace(s) || h <= 0) return;
        var linhas = s.Replace("\\P", "\n").Split('\n');
        double fs = h * 1.38, passo = h * 1.6, a = X(x), b = Y(y);
        double deslV = vert == 1 ? (linhas.Length - 1) * passo / 2 - h / 2 : vert == 2 ? -h : 0;   // primeira linha
        string anc = al == 1 ? "middle" : al == 2 ? "end" : "start";
        double graus = -ang * 180 / Math.PI;
        _sb.Append("<text class=\"").Append(cls).Append("\" x=\"").Append(F(a)).Append("\" y=\"").Append(F(b)).Append("\" font-size=\"").Append(F(fs))
           .Append("\" text-anchor=\"").Append(anc).Append('"');
        if (Math.Abs(graus) > 1e-6) _sb.Append(" transform=\"rotate(").Append(F(graus)).Append(' ').Append(F(a)).Append(' ').Append(F(b)).Append(")\"");
        _sb.Append('>');
        double wMax = 0;
        for (int i = 0; i < linhas.Length; i++)
        {
            double dy = i == 0 ? -deslV : passo;
            _sb.Append("<tspan x=\"").Append(F(a)).Append("\" dy=\"").Append(F(dy)).Append("\">").Append(Esc(linhas[i])).Append("</tspan>");
            wMax = Math.Max(wMax, 0.62 * h * linhas[i].Length);
        }
        _sb.Append("</text>");
        // caixa aproximada (girada)
        double x0 = al == 1 ? -wMax / 2 : al == 2 ? -wMax : 0, x1 = x0 + wMax;
        double yTop = -deslV - h, yBot = -deslV + (linhas.Length - 1) * passo + 0.3 * h;
        double ca = Math.Cos(-ang), sa = Math.Sin(-ang);
        foreach (var (px, py) in new[] { (x0, yTop), (x1, yTop), (x0, yBot), (x1, yBot) })
            Ext(a + px * ca - py * sa, b + px * sa + py * ca);
    }

    // ------------------------------------------------------------------ conversão

    /// <summary>
    /// Converte o resultado do template. <paramref name="dx"/>/<paramref name="dy"/> deslocam o desenho (cm, coordenadas do template).
    /// <paramref name="comRa"/>: desenha a relação do aço em <see cref="ResultadoTemplate.PosicaoRA"/> (como o ARMTEMPLATE).
    /// </summary>
    public static DesenhoSvg De(ResultadoTemplate r, ConfiguracaoArmadura cfg = null, double dx = 0, double dy = 0, bool comRa = true)
    {
        cfg ??= new ConfiguracaoArmadura();
        var s = new DesenhoSvg(dx, dy);
        double esc = r.Escala > 0 ? r.Escala : 25;
        double HText(double e) => cfg.AlturaTexto(1, e > 0 ? e : esc);

        foreach (var c in r.Hachuras)
            if (c.Vertices.Count >= 3) s.Polilinha(c.Vertices, null, true, Classe(c.Layer) + " hach" + (string.Equals(c.Padrao, "SOLID", StringComparison.OrdinalIgnoreCase) ? " solida" : ""), true);
        foreach (var c in r.Contornos) s.Polilinha(c.Vertices, c.Bulges, c.Fechado, string.IsNullOrEmpty(c.TipoLinha) ? Classe(c.Layer) : "oc");   // tracejada da própria entidade: como oculto
        foreach (var c in r.Circulos) s.Circulo(c.X, c.Y, c.Raio, Classe(c.Layer));
        // produção e notas (grupos lógicos) saem depois da relação do aço, abaixo dela — como o CAD faz depois de preencher a tabela
        // (ComandosAnaliseViga.PosicionarNotasAbaixoRA; D63, item 15: na janela tudo ficava encavalado na coluna da direita)
        bool Agrupado(string g) => g == ResultadoTemplate.GrupoProducao || g == ResultadoTemplate.GrupoNotas;
        foreach (var t in r.Textos.Where(q => !Agrupado(q.Grupo))) s.Texto(t.Texto, t.X, t.Y, t.Altura, t.Angulo, t.Alinhamento, ("tx " + ClasseTexto(t.Layer)).Trim());
        foreach (var c in r.Cotas) s.Cota(c, HText(c.Escala), cfg);
        foreach (var t in r.Tabelas.Where(q => !Agrupado(q.Grupo))) s.Tabela(t, HText(t.Escala));
        s.Barras(r, cfg, esc);
        double? fundoRa = null;
        if (comRa && r.PosicaoRA.HasValue && s.Ra != null && s.Ra.Linhas.Count > 0)
        {
            var op = OpcoesTabelaRA.Padrao(cfg);
            op.Escala = esc;
            op.NomeNoTitulo = !string.IsNullOrWhiteSpace(r.Detalhamento);
            if (op.NomeNoTitulo) op.Blocos.Add(r.Detalhamento);
            var cont = MontadorTabela.Montar(s.Ra, op, cfg);
            fundoRa = s.TabelaRa(cont, r.PosicaoRA.Value.X, r.PosicaoRA.Value.Y, HText(esc));
        }
        double hRa = HText(esc), yLivre = fundoRa ?? double.NaN;
        foreach (var g in new[] { ResultadoTemplate.GrupoProducao, ResultadoTemplate.GrupoNotas })
        {
            var tx = r.Textos.Where(q => q.Grupo == g).ToList();
            var tb = r.Tabelas.Where(q => q.Grupo == g).ToList();
            if (tx.Count == 0 && tb.Count == 0) continue;
            double topo = tx.Select(q => q.Y + q.Altura).Concat(tb.Select(q => q.Y)).Max();
            double fundo = tx.Select(q => q.Y - 0.4 * q.Altura).Concat(tb.Select(q => q.Y - AlturaTabela(q, HText(q.Escala)))).Min();
            double dg = double.IsNaN(yLivre) ? 0 : (yLivre - 2 * hRa) - topo;
            foreach (var t in tx) s.Texto(t.Texto, t.X, t.Y + dg, t.Altura, t.Angulo, t.Alinhamento, ("tx " + ClasseTexto(t.Layer)).Trim());
            foreach (var t in tb) s.Tabela(t, HText(t.Escala), dg);
            if (!double.IsNaN(yLivre)) yLivre = fundo + dg;
        }
        return s;
    }

    /// <summary>Altura total (cm) de uma tabela do template, título incluído, como a <see cref="Tabela"/> desenha.</summary>
    private static double AlturaTabela(TabelaTemplate t, double h) =>
        new List<string[]> { new[] { t.Titulo } }.Concat(t.Linhas).Sum(l => TabelaTemplate.AlturaLinha(l.Max(c => (c ?? "").Split('\n').Length)) * h);

    private void Cota(CotaTemplate c, double h, ConfiguracaoArmadura cfg)
    {
        double ux = Math.Cos(c.Angulo), uy = Math.Sin(c.Angulo), nx = -uy, ny = ux;
        // projeções na direção medida e posição da linha de cota (pela normal)
        double t1 = c.P1.X * ux + c.P1.Y * uy, t2 = c.P2.X * ux + c.P2.Y * uy, sPos = c.Posicao.X * nx + c.Posicao.Y * ny;
        (double X, double Y) Em(double t) => (t * ux + sPos * nx, t * uy + sPos * ny);
        var a = Em(t1); var b = Em(t2);
        double comp = Math.Abs(t2 - t1);
        // linhas de chamada (do ponto até a linha de cota, com uma pequena folga)
        foreach (var (p, q) in new[] { (c.P1, a), (c.P2, b) })
        {
            double ex = q.X - p.X, ey = q.Y - p.Y, le = Math.Sqrt(ex * ex + ey * ey);
            if (le > 1e-6) Linha(p.X + ex / le * 0.4 * h, p.Y + ey / le * 0.4 * h, q.X + ex / le * 0.6 * h, q.Y + ey / le * 0.6 * h, "ct");
        }
        Linha(a.X, a.Y, b.X, b.Y, "ct");
        double k = 0.45 * h;
        foreach (var p in new[] { a, b }) Linha(p.X - k * (ux - nx), p.Y - k * (uy - ny), p.X + k * (ux - nx), p.Y + k * (uy - ny), "ct");
        string txt = string.IsNullOrEmpty(c.Texto) ? Fmt.Virgula(comp, "0.#") : c.Texto;
        double ang = c.Angulo;
        // texto sempre legível: entre -90° e +90°
        if (Math.Cos(ang) < -1e-9 || (Math.Abs(Math.Cos(ang)) <= 1e-9 && Math.Sin(ang) < 0)) ang += Math.PI;
        var m = ((a.X + b.X) / 2, (a.Y + b.Y) / 2);
        // acima da linha de cota no sentido do texto
        double tnx = -Math.Sin(ang), tny = Math.Cos(ang);
        Texto(txt.Replace("\\X", "\n"), m.Item1 + tnx * 0.5 * h, m.Item2 + tny * 0.5 * h, h, ang, 1, "tc");
    }

    private void Tabela(TabelaTemplate t, double h, double dy = 0)
    {
        int cols = Math.Max(1, t.Linhas.Count == 0 ? 1 : t.Linhas.Max(l => l.Length));
        var larg = Enumerable.Range(0, cols).Select(i => (i < t.Larguras.Count ? t.Larguras[i] : 6) * h).ToList();
        double yTopo = t.Y + dy, w = larg.Sum(), y = yTopo, x0 = t.X;
        var linhas = new List<string[]> { new[] { t.Titulo } }.Concat(t.Linhas).ToList();
        for (int li = 0; li < linhas.Count; li++)
        {
            var l = linhas[li];
            double alt = TabelaTemplate.AlturaLinha(l.Max(c => (c ?? "").Split('\n').Length)) * h;
            Linha(x0, y, x0 + w, y, "tbl");
            if (li == 0)
            {
                int al0 = t.Alinhamentos.Count > 0 && t.Alinhamentos[0] == 0 ? 0 : 1;
                Texto(l[0], al0 == 0 ? x0 + 0.5 * h : x0 + w / 2, y - alt / 2, h, 0, al0, "tx tb", 1);
            }
            else
            {
                double x = x0;
                for (int ci = 0; ci < cols; ci++)
                {
                    int al = ci < t.Alinhamentos.Count ? t.Alinhamentos[ci] : 1;
                    string cel = ci < l.Length ? l[ci] : "";
                    double xt = al == 0 ? x + 0.5 * h : al == 2 ? x + larg[ci] - 0.5 * h : x + larg[ci] / 2;
                    Texto(cel, xt, y - alt / 2, h, 0, al, "tx", 1);
                    x += larg[ci];
                }
            }
            y -= alt;
        }
        Linha(x0, y, x0 + w, y, "tbl");
        Linha(x0, yTopo, x0, y, "tbl"); Linha(x0 + w, yTopo, x0 + w, y, "tbl");
        double xc = x0;
        double yCab = yTopo - TabelaTemplate.AlturaLinha(1) * h;
        for (int ci = 0; ci < cols - 1; ci++) { xc += larg[ci]; Linha(xc, yCab, xc, y, "tbl"); }
    }

    /// <summary>Relação do aço como a tabela do CAD (conteúdo do <see cref="MontadorTabela"/>), canto superior esquerdo em (x, y).</summary>
    private double TabelaRa(ConteudoTabela t, double x0, double y0, double h)
    {
        int cols = t.Colunas;
        // larguras pelo maior texto de cada coluna (o CAD ajusta as colunas da RA ao conteúdo)
        var larg = new double[cols];
        for (int c = 0; c < cols; c++) larg[c] = 4 * h;
        for (int li = 0; li < t.Linhas.Count; li++)
            for (int c = 0; c < cols && c < t.Linhas[li].Length; c++)
            {
                bool mesclada = t.Mesclas.Any(m => m.Linha == li && c >= m.C1 && c <= m.C2 && m.C2 > m.C1);
                if (!mesclada) larg[c] = Math.Max(larg[c], 0.62 * h * (t.Linhas[li][c] ?? "").Length + 1.4 * h);
            }
        double w = larg.Sum(), alt = 2 * h, y = y0;
        for (int li = 0; li < t.Linhas.Count; li++)
        {
            var l = t.Linhas[li];
            Linha(x0, y, x0 + w, y, "tbl");
            var mescla = t.Mesclas.Where(m => m.Linha == li).ToList();
            double x = x0;
            for (int c = 0; c < cols; c++)
            {
                var m = mescla.FirstOrDefault(q => c >= q.C1 && c <= q.C2);
                if (m.C2 > m.C1 && c != m.C1) { x += larg[c]; continue; }
                double wc = m.C2 > m.C1 ? Enumerable.Range(m.C1, m.C2 - m.C1 + 1).Sum(i => larg[i]) : larg[c];
                Texto(c < l.Length ? l[c] : "", x + wc / 2, y - alt / 2, h, 0, 1, "tx", 1);
                if (c > 0) Linha(x, y, x, y - alt, "tbl");
                x += wc;
                if (m.C2 > m.C1) c = m.C2;
            }
            y -= alt;
        }
        Linha(x0, y, x0 + w, y, "tbl");
        Linha(x0, y0, x0, y, "tbl"); Linha(x0 + w, y0, x0 + w, y, "tbl");
        return y;
    }

    // ------------------------------------------------------------------ barras, faixas e relação do aço

    private sealed class BarraLida
    {
        public BarraTemplate B;
        public List<GeoSegmento> Geo;
        public DadosArmadura D;
        public double Comprimento;
        public List<FaixaTemplate> Faixas = new List<FaixaTemplate>();
    }

    /// <summary>Quantidade de uma faixa de distribuição (como o CAD: afastamento inicial 0 e o final do template).</summary>
    private static int QuantidadeFaixa(FaixaTemplate f, ConfiguracaoArmadura cfg)
    {
        double comp = Math.Sqrt(Math.Pow(f.P2.X - f.P1.X, 2) + Math.Pow(f.P2.Y - f.P1.Y, 2));
        if (f.Tipo == TipoFaixa.Ortogonal || f.Tipo == TipoFaixa.CorteCotaOrtogonal)
        {
            var (horiz, _) = OrientacaoOrtogonal(f);
            comp = horiz ? Math.Abs(f.P2.X - f.P1.X) : Math.Abs(f.P2.Y - f.P1.Y);
        }
        double esp = f.Espacamento > 0 ? f.Espacamento : 15;
        return CalculoFaixa.QuantidadeEntre(comp, esp, 0, Math.Max(0, f.AfastamentoFinal), cfg.ModoQuantidadeFaixa);
    }

    /// <summary>Como o DIMLINEAR: horizontal ou vertical conforme o lado da posição (ServicoFaixa.Criar).</summary>
    private static (bool Horizontal, double Comp) OrientacaoOrtogonal(FaixaTemplate f)
    {
        double dx = Math.Abs(f.P2.X - f.P1.X), dy = Math.Abs(f.P2.Y - f.P1.Y);
        bool h = Math.Abs(f.Posicao.Y - (f.P1.Y + f.P2.Y) / 2) * Math.Max(dx, 1e-9) >= Math.Abs(f.Posicao.X - (f.P1.X + f.P2.X) / 2) * Math.Max(dy, 1e-9);
        if (dx < 1e-9) h = false;
        if (dy < 1e-9) h = true;
        return (h, h ? dx : dy);
    }

    /// <summary>Lê as barras como o CAD (geometria, dados, quantidade pelas faixas), numera e monta a RA.</summary>
    private List<BarraLida> LerBarras(ResultadoTemplate r, ConfiguracaoArmadura cfg, double esc)
    {
        var lidas = new List<BarraLida>();
        foreach (var b in r.Barras)
        {
            var (geo, d) = MedidaBarra.Montar(b);
            d.Quantidade = Math.Max(1, b.Quantidade);
            d.Espacamento = b.Espacamento;
            d.Escala = b.Escala > 0 ? b.Escala : esc;
            d.Repeticoes = Math.Max(1, b.Repeticoes);
            d.Corrido = b.Corrido;
            d.QuebrasDescricao = new List<int>(b.Quebras);
            var l = new BarraLida { B = b, Geo = geo, D = d };
            if (!string.IsNullOrEmpty(b.Nome)) l.Faixas.AddRange(r.Faixas.Where(f => f.Barra == b.Nome));
            // faixas de distribuição somam a quantidade (grupo VAR: a lista manda)
            var dist = l.Faixas.Where(f => f.Tipo != TipoFaixa.Indicacao).ToList();
            // faixa com as mesmas repetições da barra: o "nx" é o da barra, não multiplica de novo (DadosFaixa.RepeticoesQueSomam)
            if (dist.Count > 0 && !d.EhVarLista) d.Quantidade = dist.Sum(f => QuantidadeFaixa(f, cfg) * DadosFaixa.RepeticoesQueSomam(f.Repeticoes, d.Repeticoes));
            if (d.Espacamento <= 0) { var fe = dist.FirstOrDefault(f => f.Espacamento > 0); if (fe != null) d.Espacamento = fe.Espacamento; }
            if (d.EhVarLista) d.Quantidade = d.ComprimentosVar.Count;
            l.Comprimento = geo.Count == 0 ? 0 : CalculoComprimento.ComprimentoUnitario(geo, cfg, d);
            lidas.Add(l);
        }
        // numeração global do desenho (barras iguais = mesmo N), a partir do N1
        var itens = lidas.Select((l, i) => new ItemNumeracao
        {
            Chave = i, Aco = l.D.Aco, Bitola = l.D.Bitola, Ordem = i,
            Assinatura = l.Geo.Count == 0 ? "vazia" + i : Numerador.Assinatura(l.D, l.Geo, cfg),
        }).ToList();
        var num = itens.Count == 0 ? new Dictionary<object, int>() : Numerador.NumerarGlobal(itens, 1);
        for (int i = 0; i < lidas.Count; i++) { lidas[i].D.Numero = num.TryGetValue(i, out int n) ? n : i + 1; Numeros.Add(lidas[i].D.Numero); }
        // relação do aço pelo serviço do núcleo (as cordoalhas entram como CP-190; telas não há na viga)
        var itensRa = lidas.Where(l => l.Geo.Count > 0 && !l.D.EhTela).Select(l => new ItemRA
        {
            Numero = l.D.Numero, Aco = l.D.Aco, Bitola = l.D.Bitola, Quantidade = l.D.Quantidade * Math.Max(1, l.D.Repeticoes),
            ComprimentoUnitario = l.Comprimento, Var = l.D.TemVar,
            ComprimentosVar = l.D.EhVarLista ? CalculoComprimento.ComprimentosReaisVar(l.Geo, cfg, l.D) : null,
            Corrido = l.D.Corrido, Elemento = r.Detalhamento ?? "", Forma = l.Geo, Fechada = l.B.Fechada,
        }).ToList();
        Ra = RelacaoDoAco.Calcular(itensRa, cfg);
        return lidas;
    }

    private void Barras(ResultadoTemplate r, ConfiguracaoArmadura cfg, double esc)
    {
        var lidas = LerBarras(r, cfg, esc);
        foreach (var l in lidas)
        {
            var b = l.B;
            string cls = Tabelas.TabelaBarras.EhCordoalha(b.Aco) ? (Classe(b.Layer) == "cdi" ? "cdi" : "cd") : (b.Layer.Length > 0 ? Classe(b.Layer) : "ar");
            if (cls == "cc") cls = "ar";
            Polilinha(b.Vertices, b.Bulges, b.Fechada, cls + " brr");
            if (l.Geo.Count == 0) continue;
            double h = cfg.AlturaTexto(1, l.D.Escala), afast = cfg.AfastamentoTexto(1, l.D.Escala);
            // descrição
            var esps = l.Faixas.Where(f => f.Tipo != TipoFaixa.Indicacao && f.Espacamento > 0).Select(f => Math.Round(f.Espacamento, 3)).Distinct().Count();
            string texto = FormatadorDescricao.Formatar(l.D, l.Comprimento, cfg, esps > 1);
            texto = QuebrasTexto.Aplicar(texto, l.D.QuebrasDescricao);
            var (pos, rot) = b.PosicaoDescricao.HasValue ? (b.PosicaoDescricao.Value, b.RotacaoDescricao) : PosicaoPadraoDescricao(b, h);
            Texto(texto, pos.X, pos.Y, h, rot, 1, "tx tdesc", 1);
            // cotas dos trechos
            var centro = Centro(b.Vertices);
            for (int i = 0; i < l.Geo.Count && i + 1 <= b.Vertices.Count; i++)
            {
                var f = i < b.Formatos.Count ? b.Formatos[i] : FormatoSegmento.Linha;
                bool cotar = !Segmento.EhGancho(f) && !b.Sobrepostos.Contains(i) && !b.SemCotas && (b.Cotados.Count == 0 || b.Cotados.Contains(i));
                if (!cotar || l.Geo[i].Comprimento < 0.05) continue;
                var p = b.Vertices[i]; var q = b.Vertices[(i + 1) % b.Vertices.Count];
                double bu = i < b.Bulges.Count ? b.Bulges[i] : 0;
                var (mx, my) = MeioArco(p, q, bu);
                double dx = q.X - p.X, dy = q.Y - p.Y, len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-9) continue;
                double ux = dx / len, uy = dy / len;
                if (ux < -1e-9 || (Math.Abs(ux) <= 1e-9 && uy < 0)) { ux = -ux; uy = -uy; }
                double nx = -uy, ny = ux;
                bool porCima = (centro.X - mx) * nx + (centro.Y - my) * ny <= 1e-6;
                double s = porCima ? afast : -afast - h;
                string v = CalculoComprimento.TextoCota(l.Geo[i].Comprimento, i < l.D.Segmentos.Count && l.D.Segmentos[i].Var, cfg);
                Texto(v, mx + nx * s, my + ny * s, h, Math.Atan2(uy, ux), 1, "tx tcota");
            }
            foreach (var f in l.Faixas) Faixa(f, l, cfg);
        }
    }

    private static (double X, double Y) Centro(IList<(double X, double Y)> v) =>
        v.Count == 0 ? (0, 0) : ((v.Min(p => p.X) + v.Max(p => p.X)) / 2, (v.Min(p => p.Y) + v.Max(p => p.Y)) / 2);

    /// <summary>Posição padrão da descrição: acima do maior trecho reto, girada com ele (sempre legível).</summary>
    private static ((double X, double Y) Pos, double Rot) PosicaoPadraoDescricao(BarraTemplate b, double h)
    {
        var v = b.Vertices;
        int n = b.Fechada ? v.Count : v.Count - 1, mi = 0; double mx = -1;
        for (int i = 0; i < n; i++)
        {
            var p = v[i]; var q = v[(i + 1) % v.Count];
            double c = Math.Sqrt(Math.Pow(q.X - p.X, 2) + Math.Pow(q.Y - p.Y, 2));
            if (c > mx) { mx = c; mi = i; }
        }
        if (v.Count < 2) return (v.Count == 1 ? v[0] : (0, 0), 0);
        var a = v[mi]; var z = v[(mi + 1) % v.Count];
        double dx = z.X - a.X, dy = z.Y - a.Y, l = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy)), ux = dx / l, uy = dy / l;
        if (ux < -1e-9 || (Math.Abs(ux) <= 1e-9 && uy < 0)) { ux = -ux; uy = -uy; }
        return (((a.X + z.X) / 2 - uy * 1.6 * h, (a.Y + z.Y) / 2 + ux * 1.6 * h), Math.Atan2(uy, ux));
    }

    private void Faixa(FaixaTemplate f, BarraLida l, ConfiguracaoArmadura cfg)
    {
        double esc = f.Escala > 0 ? f.Escala : l.D.Escala;
        double h = cfg.AlturaTexto(1, esc);
        var dados = new DadosFaixa
        {
            Tipo = f.Tipo, Espacamento = f.Espacamento > 0 ? f.Espacamento : 15, Escala = esc, Repeticoes = Math.Max(1, f.Repeticoes),
            MostrarDiametro = f.MostrarDiametro, MostrarComprimento = f.MostrarComprimento, Patamar = f.Patamar,
            Quebras = new List<int>(f.Quebras), LadoTexto = f.LadoTexto, TextoCentrado = f.TextoCentrado, AfastamentoFinal = Math.Max(0, f.AfastamentoFinal),
        };
        if (!f.MostrarEspacamento) dados.EspacamentoNoTexto = false;
        if (f.Tipo != TipoFaixa.Indicacao) dados.Quantidade = QuantidadeFaixa(f, cfg);
        string texto = QuebrasTexto.Aplicar(TextoFaixa.Formatar(dados, l.D, cfg), dados.Quebras);
        string cls = "fx";
        if (dados.TemCota)
        {
            double ux, uy;
            if (f.Tipo == TipoFaixa.Ortogonal || f.Tipo == TipoFaixa.CorteCotaOrtogonal)
            {
                var (hz, _) = OrientacaoOrtogonal(f);
                ux = hz ? 1 : 0; uy = hz ? 0 : 1;
            }
            else
            {
                double dx = f.P2.X - f.P1.X, dy = f.P2.Y - f.P1.Y, ll = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy));
                ux = dx / ll; uy = dy / ll;
                if (ux < -1e-9 || (Math.Abs(ux) <= 1e-9 && uy < 0)) { ux = -ux; uy = -uy; }
            }
            double nx = -uy, ny = ux;
            double t1 = f.P1.X * ux + f.P1.Y * uy, t2 = f.P2.X * ux + f.P2.Y * uy, sPos = f.Posicao.X * nx + f.Posicao.Y * ny;
            (double X, double Y) Em(double t) => (t * ux + sPos * nx, t * uy + sPos * ny);
            var a = Em(t1); var b = Em(t2);
            foreach (var (p, q) in new[] { (f.P1, a), (f.P2, b) })
            {
                double ex = q.X - p.X, ey = q.Y - p.Y, le = Math.Sqrt(ex * ex + ey * ey);
                if (le > 1e-6) Linha(p.X + ex / le * 0.4 * h, p.Y + ey / le * 0.4 * h, q.X + ex / le * 0.6 * h, q.Y + ey / le * 0.6 * h, cls);
            }
            Linha(a.X, a.Y, b.X, b.Y, cls);
            double k = 0.45 * h;
            foreach (var p in new[] { a, b }) Linha(p.X - k * (ux - nx), p.Y - k * (uy - ny), p.X + k * (ux - nx), p.Y + k * (uy - ny), cls);
            double comp = Math.Abs(t2 - t1);
            string compTxt = CalculoComprimento.TextoCota(comp, false, cfg);
            double ang = Math.Atan2(uy, ux), mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
            bool mostrarComp = f.MostrarComprimento;
            switch (f.LadoTexto)
            {
                case LadoTextoFaixa.Acima:
                    Texto(texto + (mostrarComp ? "\n" + compTxt : ""), mx + nx * 0.5 * h, my + ny * 0.5 * h + (mostrarComp ? 1.6 * h : 0) * ny, h, ang, 1, "tx tfx");
                    break;
                case LadoTextoFaixa.Abaixo:
                    Texto(texto + (mostrarComp ? "\n" + compTxt : ""), mx - nx * 1.4 * h, my - ny * 1.4 * h, h, ang, 1, "tx tfx");
                    break;
                default:
                    Texto(texto, mx + nx * 0.5 * h, my + ny * 0.5 * h, h, ang, 1, "tx tfx");
                    if (mostrarComp) Texto(compTxt, mx - nx * 1.4 * h, my - ny * 1.4 * h, h, ang, 1, "tx tfx");
                    break;
            }
            if (dados.TemCorte && dados.Quantidade > 0)
            {
                double r0 = l.D.Bitola / 20.0 * cfg.AmpliacaoCorte, afs = cfg.AfastamentoCorteMm / 10.0 * cfg.EscalaEfetiva(esc) + r0;
                double cx = f.P2.X - f.P1.X, cy = f.P2.Y - f.P1.Y, cl = Math.Sqrt(cx * cx + cy * cy);
                if (cl > 1e-9)
                    foreach (var sp in CalculoFaixa.PosicoesEntre(cl, dados.Quantidade, dados.Espacamento, 0, dados.AfastamentoFinal))
                        Circulo(f.P1.X + cx / cl * sp - cy / cl * afs, f.P1.Y + cy / cl * sp + cx / cl * afs, r0, "ar corte");
            }
            return;
        }
        // chamada / indicação: texto na posição e as linhas até as referências
        bool termina = f.Referencias.Count > 0 && CalculoFaixa.TextoTerminaNoPonto(f.Posicao.X, f.Referencias.Select(q => q.X));
        Texto(texto, f.Posicao.X, f.Posicao.Y, h, 0, termina ? 2 : 0, "tx tfx", 1);
        double wTxt = 0.62 * h * texto.Replace("\\P", "\n").Split('\n').Max(t => t.Length);
        double xAlvo = termina ? f.Posicao.X + 0.3 * h : f.Posicao.X - 0.3 * h;
        if (f.Patamar && f.Referencias.Count > 0)
        {
            double xp = termina ? xAlvo + 2.5 * h : xAlvo - 2.5 * h;
            Linha(xAlvo, f.Posicao.Y, xp, f.Posicao.Y, cls);
            foreach (var q in f.Referencias) Linha(q.X, q.Y, xp, f.Posicao.Y, cls);
        }
        else
            foreach (var q in f.Referencias)
            {
                // a linha chega no lado do texto de onde ela vem
                double xa = q.X < f.Posicao.X - (termina ? wTxt : 0) ? f.Posicao.X - (termina ? wTxt : 0) - 0.3 * h : q.X > f.Posicao.X + (termina ? 0 : wTxt) ? f.Posicao.X + (termina ? 0 : wTxt) + 0.3 * h : xAlvo;
                Linha(q.X, q.Y, xa, f.Posicao.Y, cls);
            }
    }

    // ------------------------------------------------------------------ documento

    /// <summary>
    /// Desenhos um embaixo do outro (com <paramref name="folga"/> cm entre eles), alinhados pelo x do desenho (a ponta esquerda da
    /// viga fica no mesmo x em todos). Devolve o SVG e o y (do SVG) do fim do último, para a página acrescentar os gráficos.
    /// </summary>
    public static (string Svg, double YFim, double X0, double X1) DocumentoEmpilhado(IList<DesenhoSvg> partes, double folga = 60, double margem = 20,
        string classe = "fx folha", double alturaExtra = 0)
    {
        var l = partes.Where(p => p != null && !double.IsInfinity(p._x0)).ToList();
        if (l.Count == 0) return ("<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"" + classe + "\" viewBox=\"0 0 100 100\"></svg>", 0, 0, 100);
        var sb = new StringBuilder();
        double y = l[0].Caixa.Y0, x0 = l.Min(p => p.Caixa.X0), x1 = l.Max(p => p.Caixa.X1);
        var desl = new List<double>();
        foreach (var p in l) { double ty = y - p.Caixa.Y0; desl.Add(ty); y = p.Caixa.Y1 + ty + folga; }
        double yFim = y - folga;
        double vy0 = l[0].Caixa.Y0 - margem, vh = yFim + alturaExtra + margem - vy0;
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"").Append(classe).Append("\" viewBox=\"").Append(F(x0 - margem)).Append(' ').Append(F(vy0)).Append(' ')
          .Append(F(x1 - x0 + 2 * margem)).Append(' ').Append(F(vh)).Append("\" preserveAspectRatio=\"xMidYMin meet\">");
        for (int i = 0; i < l.Count; i++)
            sb.Append("<g data-parte=\"").Append(i).Append("\" transform=\"translate(0 ").Append(F(desl[i])).Append(")\">").Append(l[i].Corpo).Append("</g>");
        sb.Append("</svg>");
        return (sb.ToString(), yFim, x0, x1);
    }

    /// <summary>
    /// Junta desenhos num &lt;svg&gt; com viewBox pela caixa de todos (margem em cm). <paramref name="classe"/> vai no elemento
    /// raiz (a folha de estilo da página dá as cores pelas classes).
    /// </summary>
    public static string Documento(IEnumerable<DesenhoSvg> partes, double margem = 20, string classe = "fx folha", string extra = "")
    {
        var l = partes.Where(p => p != null).ToList();
        double x0 = l.Min(p => p.Caixa.X0) - margem, y0 = l.Min(p => p.Caixa.Y0) - margem, x1 = l.Max(p => p.Caixa.X1) + margem, y1 = l.Max(p => p.Caixa.Y1) + margem;
        var sb = new StringBuilder();
        sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"").Append(classe).Append("\" viewBox=\"").Append(F(x0)).Append(' ').Append(F(y0)).Append(' ')
          .Append(F(x1 - x0)).Append(' ').Append(F(y1 - y0)).Append("\" preserveAspectRatio=\"xMidYMin meet\"").Append(extra).Append('>');
        foreach (var p in l) sb.Append("<g>").Append(p.Corpo).Append("</g>");
        sb.Append("</svg>");
        return sb.ToString();
    }
}
