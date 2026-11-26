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
        var l = TemplateVigaPreMoldada.CortesForma(e, d, L, aba.Existe && !aba.Em(L / 2) ? (aba.Ini + aba.Fim) / 2 : (double?)null)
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

    /// <summary>Uma seção em x: contorno, estribo mais próximo, barras que passam, cordoalhas (aderente cheia; isolada vazada com X).</summary>
    public static (string Svg, List<string> Legenda) Secao(CalculoJanelaViga c, double x)
    {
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
        if (capa > 0 && !noDente)
        {
            double yTop = cont.Where(p => Math.Abs(p.Item2 - h) < 1e-6).Select(p => p.Item1).DefaultIfEmpty(0).Min(), yTop2 = cont.Where(p => Math.Abs(p.Item2 - h) < 1e-6).Select(p => p.Item1).DefaultIfEmpty(b).Max();
            Pol(new[] { (yTop, h), (yTop, h + capa), (yTop2, h + capa), (yTop2, h) }, "oc", false);
            Txt(yTop2 - 0.5, h + capa + 1, "CAPA", fT * 0.7, "tx2", 2);
        }

        // barras: estribos (o mais próximo do corte, por tipo) e as que atravessam o plano
        var legendas = new Dictionary<string, Dictionary<double, int>>();
        void Conta(string t, double phi) { if (!legendas.TryGetValue(t, out var m)) legendas[t] = m = new Dictionary<double, int>(); m[phi] = (m.TryGetValue(phi, out int n) ? n : 0) + 1; }
        var planos = new Dictionary<BarRole, (double Dist, List<(double X, double Y, double Z)> Pts, BarDef Bar)>();
        foreach (var (bar, pts) in Instancias(c))
        {
            if (Plano(pts))
            {
                if (bar.Role == BarRole.LiftLoop) continue;
                double xp = pts.Average(p => p.X), dist = Math.Abs(xp - x);
                double lim = Math.Max(15, Cm(bar.Spacing) > 0 ? Cm(bar.Spacing) : 15);
                if (dist <= lim && (!planos.TryGetValue(bar.Role, out var atual) || dist < atual.Dist)) planos[bar.Role] = (dist, pts, bar);
                continue;
            }
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var p = pts[i]; var q = pts[i + 1];
                double lo = Math.Min(p.X, q.X), hi = Math.Max(p.X, q.X);
                if (hi - lo < 1e-6 || x < lo - 1e-6 || x > hi + 1e-6) continue;
                double t = (x - p.X) / (q.X - p.X);
                double yy = p.Y + t * (q.Y - p.Y), zz = p.Z + t * (q.Z - p.Z);
                Circ(yy, zz, Math.Max(bar.DiameterMm / 20, 0.45), "arS");
                Conta(Tipo(bar, h, cobF, cobT), bar.DiameterMm);
                break;
            }
        }
        foreach (var kv in planos)
        {
            var pts = kv.Value.Pts;
            Pol(pts.Select(p => (p.Y, p.Z)), "ae2", kv.Value.Bar.Closed);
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
