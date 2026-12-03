using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DEB.Core.Analise.Objetos;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Seções transversais e fretagem da janela (D56), desenhadas no núcleo em SVG a partir das MESMAS barras do 3D e do Revit
/// (<see cref="Modelo3D.VigaRebarLayout"/>) e das cordoalhas do cálculo (<see cref="ResultadoProtensao.Grupos"/>, com a posição de cada
/// uma): a seção corta as barras que passam no x dela; os estribos são o mais próximo do corte.
/// </summary>
public static class SecoesJanelaViga
{
    private static string F(double v) => (Math.Round(v, 2) + 0.0).ToString("0.##", CultureInfo.InvariantCulture);
    private static string N(double x, string f = "0.#") => Fmt.Virgula(x, f);
    private static double Cm(double ft) => ft * 30.48;

    /// <summary>Contorno poligonal do vão com o CG no eixo vertical (Y = 0) e o fundo em Z = 0 (cm).</summary>
    public static List<(double Y, double Z)> PoligonoCentrado(DadosVigaJanela d)
    {
        var s = AnaliseViga.PoligonoValido(d.ContornoVao());
        if (s == null) return new List<(double, double)>();
        double cy = s.CG.Y;
        return s.Contorno.Select(p => (p.Y - cy, p.Z)).ToList();
    }

    /// <summary>Seções da coluna: as do template (letras iguais às marcas da folha) e, numa ponta reta, uma junto ao apoio.</summary>
    public static List<(string Letra, double X, string Titulo)> Posicoes(CalculoJanelaViga c)
    {
        var v = c.Calculo.Proposta;
        double h = v.Numero("H"), L = v.Numero("L");
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo);
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, lixo);
        // as mesmas da folha (D63, item 5: com ramos diferentes nas pontas, uma a mais na zona da ponta esquerda)
        var l = TemplateVigaPreMoldada.CortesDaFolha(v, e, d, L, aba, poligonal: c.Dados.Poligonal)
            .Select(q => (q.Id, q.X, $"SEÇÃO {q.Id}-{q.Id}")).ToList();
        if (!e.TemDente)
        {
            double xs = Math.Max(Math.Max(c.Analise.ApoioE, v.Numero("CobPontas") + 5), 10);
            l.Insert(0, ("P", xs, "SEÇÃO JUNTO AO APOIO ESQUERDO"));
        }
        return l;
    }

    public static ValorJson Secoes(CalculoJanelaViga c)
    {
        var a = ValorJson.NovaLista();
        foreach (var (letra, x, titulo) in Posicoes(c))
        {
            var (svg, leg) = Secao(c, x);
            var o = ValorJson.NovoObjeto().Definir("letra", letra).Definir("x", x).Definir("titulo", titulo).Definir("svg", svg);
            var l = ValorJson.NovaLista(); foreach (var s in leg) l.Adicionar(ValorJson.De(s));
            o.Definir("legenda", l);
            a.Adicionar(o);
        }
        return a;
    }

    /// <summary>Instâncias das barras 3D em cm (x ao longo, y na largura a partir da face esquerda da alma, z do fundo).</summary>
    private static IEnumerable<(BarDef Bar, List<(double X, double Y, double Z)> Pts)> Instancias(CalculoJanelaViga c) =>
        c.Barras3D.SelectMany(b => b.Instances().Select(i => (b, i.Select(p => (Cm(p.A), Cm(p.B), Cm(p.C))).ToList())));

    private static string Tipo(BarDef b, double h, double cobF, double cobT)
    {
        if (b.Role == BarRole.Longitudinal || b.Role == BarRole.BeamWelded)
        {
            double z = Cm(b.Points.Average(p => p.C));
            return z <= cobF + 6 ? "Inferior" : z >= h - cobT - 6 ? "Superior" : "Pele";
        }
        return b.Role switch
        {
            BarRole.BeamTie => "Tirante do dente", BarRole.BeamHairpin => "Grampo", BarRole.BeamStitch => "Costura do dente",
            BarRole.LiftLoop => "Alça", BarRole.BeamLedgeBar => "Aba", BarRole.BeamUpstandBar => "Ressalto", BarRole.BeamTopping => "Ligação com a capa",
            _ => "Outras",
        };
    }

    private static bool Plano(List<(double X, double Y, double Z)> p) => p.Count >= 3 && p.Max(q => q.X) - p.Min(q => q.X) < 1.0;

    /// <summary>A seção do polígono em x (terça T: a das pontas cheias e da transição; as outras: a do vão).</summary>
    public static SecaoViga SecaoEm(CalculoJanelaViga c, double x) =>
        c.Dados.Forma == "terca" ? SecaoViga.DoGerador("terca", c.Dados.SecaoParametros, x, c.Dados.Valores.Numero("L")) : c.Secao;

    /// <summary>O padrão de armadura da seção em x com a armadura da proposta (D57).</summary>
    public static ArranjoSecaoViga PadraoEm(CalculoJanelaViga c, double x, Configuracao.ConfiguracaoArmadura cfg = null) =>
        PadroesArmaduraSecao.Montar(SecaoEm(c, x), OpcoesPadraoSecao.DoTemplate(c.Calculo.Proposta, false, cfg));

    /// <summary>
    /// Desenho da seção do polígono com o padrão de armadura (D57): contorno, peças (estribos, C, U, grampos, perna), barras, cordoalhas
    /// (as do cálculo, com o eixo de simetria em y = 0; isolada vazada com X) e as cotas da caixa. Coordenadas: as da seção, centradas no
    /// eixo de simetria.
    /// </summary>
    public static (string Svg, List<string> Legenda) SvgPadrao(SecaoViga s, ArranjoSecaoViga a, double capa = 0,
        IEnumerable<(double Y, double Z, double Raio, bool Isolada, int Numero)> cordoalhas = null, CapaViga cp = null)
    {
        var sb = new StringBuilder();
        double yc = (s.YMin + s.YMax) / 2, topo = s.H + capa;
        double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
        double SX(double y) => y - yc;
        double SY(double z) => topo - z;
        void Ext(double p, double q) { x0 = Math.Min(x0, p); x1 = Math.Max(x1, p); y0 = Math.Min(y0, q); y1 = Math.Max(y1, q); }
        void Pol(IEnumerable<(double Y, double Z)> pts, string cls, bool fechado)
        {
            var l = pts.ToList(); if (l.Count < 2) return;
            sb.Append(fechado ? "<polygon" : "<polyline").Append(" class=\"").Append(cls).Append("\" points=\"")
              .Append(string.Join(" ", l.Select(p => F(SX(p.Y)) + "," + F(SY(p.Z))))).Append("\"/>");
            foreach (var p in l) Ext(SX(p.Y), SY(p.Z));
        }
        void Circ(double y, double z, double r, string cls) { sb.Append($"<circle class=\"{cls}\" cx=\"{F(SX(y))}\" cy=\"{F(SY(z))}\" r=\"{F(r)}\"/>"); Ext(SX(y) - r, SY(z) - r); Ext(SX(y) + r, SY(z) + r); }
        void Lin(double ya, double za, double yb, double zb, string cls) { sb.Append($"<line class=\"{cls}\" x1=\"{F(SX(ya))}\" y1=\"{F(SY(za))}\" x2=\"{F(SX(yb))}\" y2=\"{F(SY(zb))}\"/>"); Ext(SX(ya), SY(za)); Ext(SX(yb), SY(zb)); }
        void Txt(double y, double z, string t, double hh, string cls = "", int al = 0)
        {
            string anc = al == 1 ? "middle" : al == 2 ? "end" : "start";
            sb.Append($"<text class=\"{cls}\" x=\"{F(SX(y))}\" y=\"{F(SY(z))}\" font-size=\"{F(hh * 1.3)}\" text-anchor=\"{anc}\">{DesenhoSvg.Esc(t)}</text>");
            double w = 0.6 * hh * t.Length, xa = al == 1 ? SX(y) - w / 2 : al == 2 ? SX(y) - w : SX(y);
            Ext(xa, SY(z) - hh); Ext(xa + w, SY(z) + 0.3 * hh);
        }
        var cont = s.Contorno.Contorno;
        Pol(cont, "cc", true);
        if (cp != null && cp.Existe)
        {
            // a capa no topo do polígono em T/L com a mesa colaborante (D63, ajuste de 01/12/2026), a mesma da folha e do cálculo
            Pol(cp.Contorno(s.YMin, s.H).Select(q => (q.X, q.Y)), "oc", false);
            CotasCapa(cp, s.YMin, s.H, s.YMin, Lin, Txt);   // D70: b1 | b,2ºestágio | b2, bf, h,laje e e,laje
        }
        else if (capa > 0)
        {
            var topoPts = cont.Where(p => Math.Abs(p.Z - s.H) < 1e-6).Select(p => p.Y).ToList();
            if (topoPts.Count >= 2) Pol(new[] { (topoPts.Min(), s.H), (topoPts.Min(), s.H + capa), (topoPts.Max(), s.H + capa), (topoPts.Max(), s.H) }, "oc", false);
        }
        foreach (var p in a.Pecas)
        {
            Pol(p.Face.Count >= 2 ? p.Face : p.Eixo, "ae2", p.Fechada);   // pela face do lado do concreto, não pelo eixo
            // grampos e perna única: a linha entre as barras que amarram (os ganchos de 135° aparecem na forma da relação do aço)
        }
        foreach (var b in a.Barras) Circ(b.Y, b.Z, Math.Max(b.Bitola / 20, 0.45), "arS");
        int nCord = 0, nIso = 0;
        foreach (var (cy, cz, rr, iso, num) in cordoalhas ?? Enumerable.Empty<(double, double, double, bool, int)>())
        {
            nCord++;
            if (iso) { nIso++; Circ(cy, cz, rr * 1.6, "cdM"); Circ(cy, cz, rr, "cdI"); Lin(cy - rr * 0.7, cz - rr * 0.7, cy + rr * 0.7, cz + rr * 0.7, "cdIx"); Lin(cy - rr * 0.7, cz + rr * 0.7, cy + rr * 0.7, cz - rr * 0.7, "cdIx"); }
            else Circ(cy, cz, rr, "cdS");
            if (num > 0) Txt(cy + rr * 0.5, cz + rr + 0.35, num.ToString(CultureInfo.InvariantCulture), 0.8, "tnum", 1);
        }
        foreach (var (cy, cz) in a.Cordoalhas) { nCord++; Circ(cy, cz, 0.635, "cdS"); }
        // cotas da caixa: largura embaixo, altura à esquerda
        double bot = 0, yL = s.YMin, yR = s.YMax;
        Lin(yL, bot - 4, yR, bot - 4, "ct"); foreach (var yy in new[] { yL, yR }) Lin(yy - 0.6, bot - 4.6, yy + 0.6, bot - 3.4, "ct");
        Txt((yL + yR) / 2, bot - 3.3, N(yR - yL), 2.0, "tc", 1);
        double xv = yL - 4.5;
        Lin(xv, 0, xv, s.H, "ct"); foreach (var zz in new[] { 0.0, s.H }) Lin(xv - 0.6, zz - 0.6, xv + 0.6, zz + 0.6, "ct");
        double cxx = SX(xv) - 0.9, cyy = SY(s.H / 2);
        sb.Append($"<text class=\"tc\" x=\"{F(cxx)}\" y=\"{F(cyy)}\" font-size=\"{F(2.6)}\" text-anchor=\"middle\" transform=\"rotate(-90 {F(cxx)} {F(cyy)})\">{DesenhoSvg.Esc(N(s.H))}</text>");
        Ext(cxx - 2.6, cyy - 4); Ext(cxx + 0.5, cyy + 4);
        // legenda
        var leg = new List<string> { $"Seção: {s.Descricao}", $"Padrão: {a.Padrao}" };
        foreach (var g in a.Pecas.GroupBy(p => p.Id))
        {
            var p0 = g.First();
            leg.Add($"{Primeira(p0.Nome)}: {(g.Count() > 1 ? g.Count() + " × " : "")}ø{Fmt.N(p0.Bitola, "0.0")}, C = {N(p0.Comprimento)} cm");
        }
        foreach (var g in a.Barras.GroupBy(b => b.Funcao))
            leg.Add($"{g.Key}: " + string.Join(" + ", g.GroupBy(b => b.Bitola).OrderByDescending(q => q.Key).Select(q => $"{q.Count()} ø{Fmt.N(q.Key, "0.0")}")));
        if (nCord > 0) leg.Add($"Cordoalhas: {nCord}" + (nIso > 0 ? $" ({nIso} isoladas nesta seção)" : ""));
        leg.AddRange(a.Avisos);
        double pad = 3;
        string svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgsec fx\" viewBox=\"{F(x0 - pad)} {F(y0 - pad)} {F(x1 - x0 + 2 * pad)} {F(y1 - y0 + 2 * pad)}\" preserveAspectRatio=\"xMidYMin meet\">{sb}</svg>";
        return (svg, leg);
    }

    /// <summary>
    /// Cotas do 2º estágio na seção da janela (D70, pedido do engenheiro de 03/12/2026; antes só o rótulo "CAPA bf = …"): b1 | b,2ºestágio |
    /// b2 numa cadeia acima da mesa e bf numa segunda linha; h,laje e e,laje numa cadeia vertical à esquerda de tudo, com os nomes do croqui
    /// (sem nervura, só e,laje). <paramref name="x0"/> = y da seção em que a capa tem x = 0; <paramref name="zTopo"/> = topo da peça;
    /// <paramref name="yEsqPeca"/> = a face mais à esquerda da peça (a cadeia vertical fica fora dela e da capa).
    /// </summary>
    private static void CotasCapa(CapaViga cp, double x0, double zTopo, double yEsqPeca, Action<double, double, double, double, string> lin,
        Action<double, double, string, double, string, int> txt)
    {
        if (cp == null || !cp.Existe) return;
        const double hh = 2.0;
        double zc = zTopo + cp.Altura, xn0 = x0 + cp.XNervIni, xn1 = x0 + cp.XNervFim;
        // o nome junto da medida quando cabe no trecho; senão, só a medida
        string Rot(string nome, double w) { string t = $"{nome} = {N(w)}"; return 0.62 * hh * t.Length <= w - 1 ? t : N(w); }
        void CotaH(double ya, double yb, double z, string t)
        {
            lin(ya, z, yb, z, "ct");
            foreach (var yy in new[] { ya, yb }) { lin(yy - 0.6, z - 0.6, yy + 0.6, z + 0.6, "ct"); lin(yy, zc + 0.6, yy, z + 0.8, "ct"); }
            txt((ya + yb) / 2, z + 0.7, t, hh, "tc", 1);
        }
        // cadeia de cima: balanço | nervura (sem ela, o topo da peça) | balanço
        double xa = x0 + cp.XIni, xb = x0 + cp.XFim;
        var xs = new List<double> { xa, xb };
        if (cp.B1E > 1e-6 || cp.ComNervura) xs.Add(xn0);
        if (cp.B1D > 1e-6 || cp.ComNervura) xs.Add(xn1);
        xs = xs.Select(x => Math.Round(x, 6)).Distinct().OrderBy(x => x).ToList();
        double z1 = zc + 3.5;
        for (int i = 0; i + 1 < xs.Count; i++)
        {
            double a = xs[i], b = xs[i + 1], w = b - a;
            string nome = Math.Abs(a - xn0) < 1e-6 && Math.Abs(b - xn1) < 1e-6 ? (cp.ComNervura ? "b,2º" : "bw")
                        : b <= xn0 + 1e-6 ? "b1" : a >= xn1 - 1e-6 ? "b2" : "";
            CotaH(a, b, z1, nome.Length > 0 ? Rot(nome, w) : N(w));
        }
        if (cp.TemMesa)
        {
            double f0 = cp.B1E > 1e-6 ? xa : xn0, f1 = cp.B1D > 1e-6 ? xb : xn1;
            CotaH(f0, f1, z1 + 4, "bf = " + N(cp.Bf));
        }
        // cadeia vertical à esquerda: h,laje (a nervura) e e,laje (a mesa), os nomes na horizontal à esquerda da linha
        double xv = Math.Min(Math.Min(xa, xn0), yEsqPeca) - 4.5;
        var trechos = new List<(double Za, double Zb, string Nome)>();
        if (cp.ComNervura) trechos.Add((zTopo, zTopo + cp.HLaje, "h,laje"));
        trechos.Add((zTopo + cp.HLaje, zc, "e,laje"));
        double zUlt = double.NegativeInfinity;
        foreach (var (za, zb, nome) in trechos)
        {
            lin(xv, za, xv, zb, "ct");
            foreach (var zz in new[] { za, zb }) lin(xv - 0.6, zz - 0.6, xv + 0.6, zz + 0.6, "ct");
            double zt = Math.Max((za + zb) / 2 - 0.7, zUlt + 2.8);
            txt(xv - 1, zt, $"{nome} = {N(zb - za)}", hh, "tc", 2);
            zUlt = zt;
        }
    }

    private static string Primeira(string s) => string.IsNullOrEmpty(s) ? s : s.Substring(0, 1) + s.Substring(1).ToLowerInvariant();

    /// <summary>Uma seção em x: contorno, estribo mais próximo, barras que passam, cordoalhas (aderente cheia; isolada vazada com X).</summary>
    public static (string Svg, List<string> Legenda) Secao(CalculoJanelaViga c, double x)
    {
        {
            var v0 = c.Calculo.Proposta; double L0 = v0.Numero("L");
            var lx = new List<string>();
            var e0 = TemplateVigaPreMoldada.LerExtremidade(v0, true, c.Catalogo, lx);
            var d0 = TemplateVigaPreMoldada.LerExtremidade(v0, false, c.Catalogo, lx);
            bool noDente0 = e0.TemDente && x < e0.CompDente || d0.TemDente && x > L0 - d0.CompDente;
            if (c.Dados.Poligonal && c.Secao != null && !noDente0)
            {
                // seção do polígono (D57): o padrão de armadura da família, as cordoalhas do cálculo
                var sx = SecaoEm(c, x);
                var arr = PadraoEm(c, x);
                double yc = (sx.YMin + sx.YMax) / 2;
                var cds = new List<(double, double, double, bool, int)>();
                var rp0 = c.Calculo.Protensao;
                if (rp0 != null)
                    foreach (var g in rp0.Grupos)
                    {
                        if (x < g.Ini - 1e-6 || x > g.Fim + 1e-6) continue;
                        bool iso = x < g.Ini + g.IsolE - 1e-6 || x > g.Fim - g.IsolD + 1e-6;
                        for (int i = 0; i < g.PosicoesX.Count; i++) cds.Add((yc + g.PosicoesX[i], g.Y, g.Bitola / 20, iso, i < g.Numeros.Count ? g.Numeros[i] : 0));
                    }
                var cpP = c.Calculo.CapaSecao is { Poligonal: true } cq ? cq : TemplateVigaPreMoldada.CapaPoligono(v0, c.Secao, L0, e0, d0);
                return SvgPadrao(sx, arr, TemplateVigaPreMoldada.Capa(v0), cds, cpP);
            }
        }
        var v = c.Calculo.Proposta; var rp = c.Calculo.Protensao;
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo");
        double capa = TemplateVigaPreMoldada.Capa(v);
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo);
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, lixo);
        bool noDente = e.TemDente && x < e.CompDente || d.TemDente && x > L - d.CompDente;
        // contorno com a alma de 0 a b (o do template); a poligonal com o CG no meio da alma
        var cont = c.Dados.Poligonal && !noDente ? PoligonoCentrado(c.Dados).Select(p => (p.Y + b / 2, p.Z)).ToList()
                                                : AnaliseViga.ContornoSecao(x, b, h, L, e, d, aba);
        var sb = new StringBuilder();
        double x0 = double.PositiveInfinity, y0 = double.PositiveInfinity, x1 = double.NegativeInfinity, y1 = double.NegativeInfinity;
        double topo = h + capa;
        double SX(double y) => y - b / 2;
        double SY(double z) => topo - z;
        void Ext(double a, double bb) { x0 = Math.Min(x0, a); x1 = Math.Max(x1, a); y0 = Math.Min(y0, bb); y1 = Math.Max(y1, bb); }
        void Pol(IEnumerable<(double Y, double Z)> pts, string cls, bool fechado)
        {
            var l = pts.ToList(); if (l.Count < 2) return;
            sb.Append(fechado ? "<polygon" : "<polyline").Append(" class=\"").Append(cls).Append("\" points=\"")
              .Append(string.Join(" ", l.Select(p => F(SX(p.Y)) + "," + F(SY(p.Z))))).Append("\"/>");
            foreach (var p in l) Ext(SX(p.Y), SY(p.Z));
        }
        void Circ(double y, double z, double r, string cls) { sb.Append($"<circle class=\"{cls}\" cx=\"{F(SX(y))}\" cy=\"{F(SY(z))}\" r=\"{F(r)}\"/>"); Ext(SX(y) - r, SY(z) - r); Ext(SX(y) + r, SY(z) + r); }
        void Lin(double ya, double za, double yb, double zb, string cls) { sb.Append($"<line class=\"{cls}\" x1=\"{F(SX(ya))}\" y1=\"{F(SY(za))}\" x2=\"{F(SX(yb))}\" y2=\"{F(SY(zb))}\"/>"); Ext(SX(ya), SY(za)); Ext(SX(yb), SY(zb)); }
        double fT = Math.Max(2.3, Math.Min(4.2, Math.Max(h, b) / 26));
        void Txt(double y, double z, string t, double hh, string cls = "", int al = 0)
        {
            string anc = al == 1 ? "middle" : al == 2 ? "end" : "start";
            sb.Append($"<text class=\"{cls}\" x=\"{F(SX(y))}\" y=\"{F(SY(z))}\" font-size=\"{F(hh * 1.3)}\" text-anchor=\"{anc}\">{DesenhoSvg.Esc(t)}</text>");
            double w = 0.6 * hh * t.Length, xa = al == 1 ? SX(y) - w / 2 : al == 2 ? SX(y) - w : SX(y);
            Ext(xa, SY(z) - hh); Ext(xa + w, SY(z) + 0.3 * hh);
        }

        Pol(cont, "cc", true);
        if (capa > 0)
        {
            // a capa do 2º estágio em T/L com a mesa colaborante (D63, item 11), a mesma da folha; também no dente
            var cp = c.Calculo.CapaSecao ?? TemplateVigaPreMoldada.LerCapa(v, b, L, e, d, aba, TemplateVigaPreMoldada.LerRessalto(v, b, h, null));
            Pol(cp.Contorno(0, h), "oc", false);
            CotasCapa(cp, 0, h, cont.Min(p => p.Item1), Lin, Txt);   // D70: b1 | b,2ºestágio | b2, bf, h,laje e e,laje
        }

        // barras: estribos (o mais próximo do corte, por tipo) e as que atravessam o plano
        var legendas = new Dictionary<string, Dictionary<double, int>>();
        void Conta(string t, double phi) { if (!legendas.TryGetValue(t, out var m)) legendas[t] = m = new Dictionary<double, int>(); m[phi] = (m.TryGetValue(phi, out int n) ? n : 0) + 1; }
        var planos = new Dictionary<BarRole, (double Dist, List<(double X, double Y, double Z)> Pts, BarDef Bar)>();
        // os outros estribos da mesma posição (4/6 ramos = estribos iguais sobrepostos, D63, item 5)
        var mesmos = new Dictionary<BarRole, List<(List<(double X, double Y, double Z)> Pts, BarDef Bar)>>();
        foreach (var (bar, pts) in Instancias(c))
        {
            if (Plano(pts))
            {
                if (bar.Role == BarRole.LiftLoop) continue;
                double xp = pts.Average(p => p.X), dist = Math.Abs(xp - x);
                double lim = Math.Max(15, Cm(bar.Spacing) > 0 ? Cm(bar.Spacing) : 15);
                if (dist > lim) continue;
                if (!planos.TryGetValue(bar.Role, out var atual) || dist < atual.Dist - 0.05)
                {
                    planos[bar.Role] = (dist, pts, bar);
                    mesmos[bar.Role] = new List<(List<(double X, double Y, double Z)>, BarDef)>();
                }
                else if (Math.Abs(dist - atual.Dist) <= 0.05 && Math.Abs(pts.Average(p => p.X) - atual.Pts.Average(p => p.X)) <= 0.05)
                    mesmos[bar.Role].Add((pts, bar));
                continue;
            }
            // todos os pontos em que a barra corta o plano: o U horizontal (grampo, costura) aparece com as duas pernas (pedido do
            // engenheiro, 27/11/2026: antes só a 1ª perna); o vértice comum a dois trechos conta uma vez
            var cortes = new List<(double Y, double Z)>();
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var p = pts[i]; var q = pts[i + 1];
                double lo = Math.Min(p.X, q.X), hi = Math.Max(p.X, q.X);
                if (hi - lo < 1e-6 || x < lo - 1e-6 || x > hi + 1e-6) continue;
                double t = (x - p.X) / (q.X - p.X);
                // a seção olha a viga como a do CAD (lado esquerdo = y maior do 3D à esquerda): y da seção = b − y do 3D
                double yy = b - (p.Y + t * (q.Y - p.Y)), zz = p.Z + t * (q.Z - p.Z);
                if (cortes.Any(k => Math.Abs(k.Y - yy) < 0.05 && Math.Abs(k.Z - zz) < 0.05)) continue;
                cortes.Add((yy, zz));
                Circ(yy, zz, Math.Max(bar.DiameterMm / 20, 0.45), "arS");
                Conta(Tipo(bar, h, cobF, cobT), bar.DiameterMm);
            }
        }
        foreach (var kv in planos)
        {
            // pela face do lado do concreto (a cobrimento da face), não pelo eixo do 3D
            double cobMax = Math.Max(cobF, Math.Max(cobT, v.Numero("CobLateral")));
            foreach (var (pts, bar) in new[] { (kv.Value.Pts, kv.Value.Bar) }.Concat(mesmos.TryGetValue(kv.Key, out var ms) ? ms : new List<(List<(double X, double Y, double Z)>, BarDef)>()))
                Pol(Geometria.Secao.DeslocamentoPoligono.FaceDaBarra(pts.Select(p => (b - p.Y, p.Z)).ToList(), bar.Closed, bar.DiameterMm / 20, cont, cobMax),
                    "ae2", bar.Closed);
        }
        var est = planos.TryGetValue(BarRole.Stirrup, out var pe) ? pe.Bar : null;

        // cordoalhas
        int nCord = 0, nIso = 0;
        if (rp != null && !noDente)
        {
            var fiadas = new HashSet<int>();
            double yMin = cont.Min(p => p.Item1);
            foreach (var g in rp.Grupos)
            {
                if (x < g.Ini - 1e-6 || x > g.Fim + 1e-6) continue;
                bool iso = x < g.Ini + g.IsolE - 1e-6 || x > g.Fim - g.IsolD + 1e-6;
                double rr = g.Bitola / 20;
                for (int i = 0; i < g.PosicoesX.Count; i++)
                {
                    double yy = b / 2 + g.PosicoesX[i], zz = g.Y;
                    nCord++;
                    if (iso)
                    {
                        nIso++;
                        Circ(yy, zz, rr * 1.6, "cdM"); Circ(yy, zz, rr, "cdI");
                        Lin(yy - rr * 0.7, zz - rr * 0.7, yy + rr * 0.7, zz + rr * 0.7, "cdIx"); Lin(yy - rr * 0.7, zz + rr * 0.7, yy + rr * 0.7, zz - rr * 0.7, "cdIx");
                    }
                    else Circ(yy, zz, rr, "cdS");
                    if (i < g.Numeros.Count) Txt(yy + rr * 0.5, zz + rr + 0.35, g.Numeros[i].ToString(CultureInfo.InvariantCulture), 0.8, "tnum", 1);
                }
                if (fiadas.Add(g.Fiada)) Txt(Math.Min(0, yMin) - 1.2, g.Y - 0.6, g.Fiada.ToString(CultureInfo.InvariantCulture), 1.6, "tx2", 2);
            }
        }

        // cotas: largura embaixo e altura à esquerda
        double bot = cont.Min(p => p.Item2), yL = cont.Min(p => p.Item1), yR = cont.Max(p => p.Item1);
        void CotaH(double ya, double yb, double z, string t) { Lin(ya, z, yb, z, "ct"); foreach (var yy in new[] { ya, yb }) Lin(yy - 0.6, z - 0.6, yy + 0.6, z + 0.6, "ct"); Txt((ya + yb) / 2, z + 0.7, t, 2.0, "tc", 1); }
        void CotaV(double za, double zb, double y, string t)
        {
            Lin(y, za, y, zb, "ct"); foreach (var zz in new[] { za, zb }) Lin(y - 0.6, zz - 0.6, y + 0.6, zz + 0.6, "ct");
            double cx = SX(y) - 0.9, cy = SY((za + zb) / 2);
            sb.Append($"<text class=\"tc\" x=\"{F(cx)}\" y=\"{F(cy)}\" font-size=\"{F(2.6)}\" text-anchor=\"middle\" transform=\"rotate(-90 {F(cx)} {F(cy)})\">{DesenhoSvg.Esc(t)}</text>");
            Ext(cx - 2.6, cy - 4); Ext(cx + 0.5, cy + 4);
        }
        CotaH(0, b, bot - 4, N(b));
        if (yR - yL > b + 0.5) CotaH(yL, yR, bot - 8, N(yR - yL));
        CotaV(bot, h, Math.Min(0, yL) - 4.5, N(h - bot));

        // legenda (texto embaixo da seção)
        var leg = new List<string>();
        foreach (var t in new[] { "Inferior", "Superior", "Pele", "Tirante do dente", "Grampo", "Costura do dente", "Aba", "Ressalto", "Ligação com a capa", "Outras" })
            if (legendas.TryGetValue(t, out var m))
                leg.Add($"{t}: " + string.Join(" + ", m.OrderByDescending(q => q.Key).Select(q => $"{q.Value} ø{Fmt.N(q.Key, "0.0")}")));
        if (est != null) leg.Add($"Estribo: ø{Fmt.N(est.DiameterMm, "0.0")}" + (est.Spacing > 0 ? $" c/{N(Cm(est.Spacing))}" : ""));
        if (planos.ContainsKey(BarRole.BeamGerber)) leg.Add($"Estribos do dente: ø{Fmt.N(planos[BarRole.BeamGerber].Bar.DiameterMm, "0.0")}");
        if (planos.ContainsKey(BarRole.BeamHanger)) leg.Add($"Suspensão do dente: ø{Fmt.N(planos[BarRole.BeamHanger].Bar.DiameterMm, "0.0")}");
        if (nCord > 0) leg.Add($"Cordoalhas: {nCord}" + (nIso > 0 ? $" ({nIso} isoladas nesta seção)" : " aderentes"));
        if (c.Dados.Poligonal && !noDente) leg.Add("Seção poligonal: barras passivas pela alma b × h (arranjo na seção medida a decidir, D31).");

        double pad = 3;
        string svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgsec fx\" viewBox=\"{F(x0 - pad)} {F(y0 - pad)} {F(x1 - x0 + 2 * pad)} {F(y1 - y0 + 2 * pad)}\" preserveAspectRatio=\"xMidYMin meet\">{sb}</svg>";
        return (svg, leg);
    }

    /// <summary>
    /// Fretagem e ponta (coluna das seções): a ponta esquerda em elevação com as barras (projeção das barras 3D), as cordoalhas e a
    /// zona h/4; os textos da fretagem (NBR 6118 21.2.3) e do dente saem do cálculo.
    /// </summary>
    public static ValorJson Fretagem(CalculoJanelaViga c, UnidadesAnalise u)
    {
        var v = c.Calculo.Proposta; var rp = c.Calculo.Protensao; var calc = c.Calculo;
        double h = v.Numero("H"), L = v.Numero("L");
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, lixo);
        double Lv = Math.Min(L / 2, Math.Max(Math.Max(1.4 * h, 60), e.TemDente ? e.CompDente + 45 : 0));
        var sb = new StringBuilder();
        double SY(double z) => h - z;
        string P(double xx, double z) => F(xx) + "," + F(SY(z));
        // contorno da ponta
        var pts = e.TemDente
            ? new List<(double, double)> { (Lv, h), (0, h), (0, e.Recorte(h)), (e.CompDente, e.Recorte(h)), (e.CompDente, 0), (Lv, 0) }
            : new List<(double, double)> { (Lv, h), (0, h), (0, 0), (Lv, 0) };
        sb.Append("<polyline class=\"cc\" points=\"").Append(string.Join(" ", pts.Select(q => P(q.Item1, q.Item2)))).Append("\"/>");
        sb.Append($"<line class=\"ei\" x1=\"{F(Lv)}\" y1=\"{F(-2)}\" x2=\"{F(Lv)}\" y2=\"{F(h + 2)}\"/>");
        // barras projetadas (A, C), recortadas em Lv
        foreach (var (bar, ip) in Instancias(c))
        {
            if (bar.Role == BarRole.LiftLoop) continue;
            var seg = new List<(double X, double Z)>();
            void Fecha() { if (seg.Count >= 2) sb.Append("<polyline class=\"").Append(Plano(ip) ? "ae" : "ar2").Append("\" points=\"").Append(string.Join(" ", seg.Select(q => P(q.X, q.Z)))).Append("\"/>"); seg.Clear(); }
            var l = ip.ToList(); if (bar.Closed && l.Count > 2) l.Add(l[0]);
            for (int i = 0; i < l.Count; i++)
            {
                var p = l[i];
                if (p.X <= Lv + 1e-6) { seg.Add((p.X, p.Z)); continue; }
                if (i > 0 && l[i - 1].X < Lv) { var q = l[i - 1]; double t = (Lv - q.X) / (p.X - q.X); seg.Add((Lv, q.Z + t * (p.Z - q.Z))); }
                Fecha();
            }
            Fecha();
        }
        var txt = new List<string>();
        if (rp != null && rp.Grupos.Count > 0)
        {
            foreach (var g in rp.Grupos)
            {
                double a = g.Ini, z = g.Fim;
                if (a > Lv) continue;
                sb.Append($"<line class=\"cd\" x1=\"{F(Math.Max(a, g.Ini + g.IsolE))}\" y1=\"{F(SY(g.Y))}\" x2=\"{F(Math.Min(z, Lv))}\" y2=\"{F(SY(g.Y))}\"/>");
                if (g.IsolE > 0) sb.Append($"<line class=\"iso\" x1=\"{F(a)}\" y1=\"{F(SY(g.Y))}\" x2=\"{F(Math.Min(a + g.IsolE, Lv))}\" y2=\"{F(SY(g.Y))}\"/>");
            }
            double zf = rp.ZonaFretagem;
            sb.Append($"<line class=\"ct\" x1=\"0\" y1=\"{F(h + 5)}\" x2=\"{F(zf)}\" y2=\"{F(h + 5)}\"/>");
            sb.Append($"<text class=\"tc\" x=\"{F(zf / 2)}\" y=\"{F(h + 4.2)}\" font-size=\"3.2\" text-anchor=\"middle\">h/4 = {N(zf, "0")}</text>");
            txt.Add($"Fretagem de introdução da protensão (NBR 6118, 21.2.3): As = 0,04·Pi/fs com fs = 140 MPa e Pi = Σ n·Ap·σ1 = {u.Texto("kN", rp.ForcaFretagem, "0.0")} (todas as cordoalhas, em cada ponta).");
            txt.Add($"As = {N(rp.AsFretagem, "0.00")} cm² em estribos fechados nos primeiros h/4 = {N(rp.ZonaFretagem, "0")} cm de cada ponta, além dos estribos de cisalhamento.");
            var cords = TemplateVigaPreMoldada.LerCordoalhas(v, new List<string>());
            var fr = TemplateVigaPreMoldada.Fretagem(cords, h, L, e, TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo), v.Numero("FcjSaque"), v.SimNao("LiberacaoGradual"));
            if (fr.Lbpt > 0) txt.Add($"Detalhamento: estribos das pontas até o fim da transferência das cordoalhas aderentes (ℓbpt = {N(fr.Lbpt, "0")} cm; esquerda até {N(fr.E, "0")} cm, direita até {N(fr.D, "0")} cm da ponta, NBR 6118 9.4.5.2).");
        }
        else txt.Add("Viga armada sem protensão: a fretagem de introdução da protensão não se aplica.");
        foreach (var l in calc.ResumoProposta().Where(s => s.StartsWith("Dente", StringComparison.Ordinal))) txt.Add(l + " (NBR 9062, 7.3 e 7.4).");
        if (!e.TemDente && !TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo).TemDente) txt.Add("Sem dentes Gerber: não há armadura de suspensão de dente.");
        string titulo = rp != null && rp.Grupos.Count > 0 ? "PONTA DA VIGA (as duas pontas são simétricas na fretagem)" : e.TemDente ? "DENTE GERBER — PONTA ESQUERDA" : "PONTA ESQUERDA";
        sb.Append($"<text class=\"tx2\" x=\"0\" y=\"-3\" font-size=\"3.4\">{DesenhoSvg.Esc(titulo)}</text>");
        string svg = $"<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"svgsec fx\" viewBox=\"{F(-4)} {F(-8)} {F(Lv + 10)} {F(h + 18)}\" preserveAspectRatio=\"xMidYMin meet\">{sb}</svg>";
        var o = ValorJson.NovoObjeto().Definir("svg", svg);
        var lt = ValorJson.NovaLista(); foreach (var s in txt) lt.Adicionar(ValorJson.De(u.ConverterTexto(s)));
        o.Definir("textos", lt);
        return o;
    }
}
