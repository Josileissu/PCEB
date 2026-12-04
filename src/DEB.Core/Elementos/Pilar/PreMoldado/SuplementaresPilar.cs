using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Pilar.PreMoldado;

/// <summary>Estribo suplementar contra a flambagem das longitudinais (NBR 6118 18.2.4), escolhido zona a zona.</summary>
public enum TipoSuplementar
{
    /// <summary>Só o estribo externo.</summary>
    Nenhum,
    /// <summary>Padrão antigo do template ("Sim"): um grampo em cada eixo central da seção (x e, se pedido, y).</summary>
    GrampoCentral,
    /// <summary>Grampos (barra reta com ganchos) atravessando a seção nas barras sem proteção.</summary>
    Grampos,
    /// <summary>Estribos internos retangulares, cada um com os cantos em duas barras sem proteção de uma face e nas opostas.</summary>
    EstriboInterno,
    /// <summary>Estribo em losango (girado 45°) pelas barras do meio das quatro faces.</summary>
    Losango,
    /// <summary>Grampo em S ("caranguejo"): como os grampos nas barras, com os ganchos das pontas virados para lados opostos.</summary>
    GrampoS,
}

/// <summary>Um suplementar na seção, pelos centros das barras que ele abraça (cm, coordenadas da seção).</summary>
public sealed class AmarraSuplementar
{
    public TipoSuplementar Tipo { get; set; }
    /// <summary>Grampo: as duas barras das pontas. Poligonal: os cantos, em ordem.</summary>
    public List<(double X, double Y)> Pontos { get; } = new List<(double, double)>();
    public bool Fechada => Pontos.Count > 2;
    /// <summary>Chave da forma (mesma forma = mesma posição na relação do aço).</summary>
    public string Forma
    {
        get
        {
            // grampo: só o comprimento (o da direção x e o da y com a mesma medida são a mesma barra)
            if (!Fechada && Pontos.Count == 2)
                return (Tipo == TipoSuplementar.GrampoS ? "S" : "G") + Math.Round(Math.Sqrt(Math.Pow(Pontos[1].X - Pontos[0].X, 2) + Math.Pow(Pontos[1].Y - Pontos[0].Y, 2)), 1);
            var x0 = Pontos.Min(p => p.X); var y0 = Pontos.Min(p => p.Y);
            return (Fechada ? "P" : Tipo == TipoSuplementar.GrampoS ? "S" : "G") + string.Join(";", Pontos.Select(p => $"{Math.Round(p.X - x0, 1)},{Math.Round(p.Y - y0, 1)}"));
        }
    }
}

/// <summary>Os suplementares de uma seção e o que ainda ficou sem proteção.</summary>
public sealed class ArranjoSuplementar
{
    public TipoSuplementar Tipo { get; set; }
    public List<AmarraSuplementar> Amarras { get; } = new List<AmarraSuplementar>();
    /// <summary>Barras (índices) sem proteção mesmo com os suplementares.</summary>
    public List<int> Desprotegidas { get; } = new List<int>();
    /// <summary>Barras que pedem proteção só com o estribo externo.</summary>
    public int SemSuplementar { get; set; }
    public List<string> Avisos { get; } = new List<string>();
}

/// <summary>
/// D75, etapa 3 (04/12/2026, pedido do engenheiro: "estribos suplementares contra flambagem das barras longitudinais… caso a caso"):
/// a regra da NBR 6118 18.2.4 e a montagem de cada tipo de suplementar. Regra: um estribo poligonal protege as barras dos seus cantos e
/// as que estão nos seus lados a até 20·φt de um canto, se nesse trecho houver no máximo duas (sem contar a do canto; com três ou
/// mais, aquele canto não garante nenhuma — leitura literal do texto, a mais conservadora); o grampo protege as barras
/// que os seus ganchos envolvem. As outras pedem suplementar. Usada pela janela do pilar (verificação e desenho da seção) e pelo
/// template PP-1 (seções, formas e relação do aço) — a mesma regra nos dois (D26).
/// </summary>
public static class SuplementaresPilar
{
    /// <summary>Opções da coluna "Suplementar" das zonas ("Sim" e "Não" são os valores antigos da coluna "Grampos").</summary>
    public static readonly string[] Opcoes = { "Não", "Sim", "Grampos nas barras", "Grampos em S", "Estribo interno", "Losango" };

    public static TipoSuplementar Ler(string s)
    {
        s = (s ?? "").Trim();
        if (s.Equals("Sim", StringComparison.OrdinalIgnoreCase)) return TipoSuplementar.GrampoCentral;
        if (s.StartsWith("Grampo", StringComparison.OrdinalIgnoreCase))
            return s.EndsWith(" S", StringComparison.OrdinalIgnoreCase) || s.IndexOf("caranguejo", StringComparison.OrdinalIgnoreCase) >= 0
                ? TipoSuplementar.GrampoS : TipoSuplementar.Grampos;
        if (s.StartsWith("Caranguejo", StringComparison.OrdinalIgnoreCase)) return TipoSuplementar.GrampoS;
        if (s.StartsWith("Estribo", StringComparison.OrdinalIgnoreCase)) return TipoSuplementar.EstriboInterno;
        if (s.StartsWith("Losango", StringComparison.OrdinalIgnoreCase)) return TipoSuplementar.Losango;
        return TipoSuplementar.Nenhum;
    }

    public static string Texto(TipoSuplementar t) => t switch
    {
        TipoSuplementar.GrampoCentral => "Sim",
        TipoSuplementar.Grampos => "Grampos nas barras",
        TipoSuplementar.GrampoS => "Grampos em S",
        TipoSuplementar.EstriboInterno => "Estribo interno",
        TipoSuplementar.Losango => "Losango",
        _ => "Não",
    };

    private const double Tol = 0.6;   // cm: barra "no" lado de um estribo

    /// <summary>O estribo externo: o retângulo pelos centros das barras extremas.</summary>
    public static AmarraSuplementar Externo(IReadOnlyList<(double X, double Y)> barras)
    {
        double x0 = barras.Min(b => b.X), x1 = barras.Max(b => b.X), y0 = barras.Min(b => b.Y), y1 = barras.Max(b => b.Y);
        var a = new AmarraSuplementar { Tipo = TipoSuplementar.Nenhum };
        a.Pontos.AddRange(new[] { (x0, y0), (x1, y0), (x1, y1), (x0, y1) });
        return a;
    }

    /// <summary>Barras sem proteção contra a flambagem com o estribo externo e os suplementares dados (18.2.4).</summary>
    public static List<int> Desprotegidas(IReadOnlyList<(double X, double Y)> barras, IEnumerable<AmarraSuplementar> amarras, double phiTmm)
    {
        var prot = new bool[barras.Count];
        double lim = 20 * phiTmm / 10 + 1e-6;
        int Em((double X, double Y) p) { for (int i = 0; i < barras.Count; i++) if (Dist(barras[i], p) < Tol) return i; return -1; }
        foreach (var a in amarras)
        {
            foreach (var p in a.Pontos) { int i = Em(p); if (i >= 0) prot[i] = true; }
            if (!a.Fechada) continue;
            for (int k = 0; k < a.Pontos.Count; k++)
            {
                var p = a.Pontos[k]; var q = a.Pontos[(k + 1) % a.Pontos.Count];
                double len = Dist(p, q);
                // barras no lado (fora dos cantos), com a distância a cada canto
                var noLado = new List<(int I, double Dp, double Dq)>();
                for (int i = 0; i < barras.Count; i++)
                {
                    var (t, d) = Projecao(barras[i], p, q);
                    if (d > Tol || t * len < Tol || (1 - t) * len < Tol) continue;
                    noLado.Add((i, t * len, (1 - t) * len));
                }
                // leitura literal: cada canto garante as barras do trecho de 20φt se nele houver no máximo duas
                var deP = noLado.Where(x => x.Dp <= lim).ToList(); var deQ = noLado.Where(x => x.Dq <= lim).ToList();
                if (deP.Count <= 2) foreach (var x in deP) prot[x.I] = true;
                if (deQ.Count <= 2) foreach (var x in deQ) prot[x.I] = true;
            }
        }
        return Enumerable.Range(0, barras.Count).Where(i => !prot[i]).ToList();
    }

    /// <summary>
    /// Monta os suplementares do tipo pedido na seção (barras pelos centros, cm) e confere de novo. O que o tipo não cobre é
    /// completado com grampos, com aviso (o engenheiro decide caso a caso).
    /// </summary>
    public static ArranjoSuplementar Montar(TipoSuplementar tipo, IReadOnlyList<(double X, double Y)> barras, double phiTmm, bool grampoCentralY = true)
    {
        var r = new ArranjoSuplementar { Tipo = tipo };
        if (barras == null || barras.Count < 4) return r;
        var ext = Externo(barras);
        var todas = new List<AmarraSuplementar> { ext };
        var desp = Desprotegidas(barras, todas, phiTmm);
        r.SemSuplementar = desp.Count;
        double x0 = ext.Pontos[0].X, x1 = ext.Pontos[2].X, y0 = ext.Pontos[0].Y, y1 = ext.Pontos[2].Y, xm = (x0 + x1) / 2, ym = (y0 + y1) / 2;
        bool Tem(double x, double y) => barras.Any(b => Math.Abs(b.X - x) < Tol && Math.Abs(b.Y - y) < Tol);
        void Grampo(double ax, double ay, double bx, double by, TipoSuplementar t)
        {
            var g = new AmarraSuplementar { Tipo = t };
            g.Pontos.Add((ax, ay)); g.Pontos.Add((bx, by));
            if (r.Amarras.Any(o => !o.Fechada && o.Pontos.Zip(g.Pontos, Dist).All(d => d < Tol))) return;
            r.Amarras.Add(g);
        }
        void GramposNas(IEnumerable<int> ids, TipoSuplementar tg = TipoSuplementar.Grampos)
        {
            foreach (int i in ids)
            {
                var b = barras[i];
                bool horiz = Math.Abs(b.Y - y0) < Tol || Math.Abs(b.Y - y1) < Tol;
                if (horiz && Tem(b.X, y0) && Tem(b.X, y1)) Grampo(b.X, y0, b.X, y1, tg);
                else if (Tem(x0, b.Y) && Tem(x1, b.Y)) Grampo(x0, b.Y, x1, b.Y, tg);
            }
        }
        switch (tipo)
        {
            case TipoSuplementar.GrampoCentral:
                // como o template sempre desenhou: no eixo central (protege a barra do meio da face, quando há)
                Grampo(xm, y0, xm, y1, tipo);
                if (grampoCentralY) Grampo(x0, ym, x1, ym, tipo);
                break;
            case TipoSuplementar.Grampos:
                GramposNas(desp);
                break;
            case TipoSuplementar.GrampoS:
                GramposNas(desp, TipoSuplementar.GrampoS);
                break;
            case TipoSuplementar.EstriboInterno:
            {
                // faces paralelas a x (y0, y1): as abscissas sem proteção, duas a duas → retângulos de altura total; idem nas outras
                var xs = desp.Select(i => barras[i]).Where(b => Math.Abs(b.Y - y0) < Tol || Math.Abs(b.Y - y1) < Tol)
                    .Select(b => Math.Round(b.X, 2)).Distinct().OrderBy(x => x).ToList();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                    if (Tem(xs[k], y0) && Tem(xs[k + 1], y0) && Tem(xs[k], y1) && Tem(xs[k + 1], y1))
                        r.Amarras.Add(Ret(xs[k], y0, xs[k + 1], y1));
                var ys = desp.Select(i => barras[i]).Where(b => Math.Abs(b.X - x0) < Tol || Math.Abs(b.X - x1) < Tol)
                    .Select(b => Math.Round(b.Y, 2)).Distinct().OrderBy(y => y).ToList();
                for (int k = 0; k + 1 < ys.Count; k += 2)
                    if (Tem(x0, ys[k]) && Tem(x0, ys[k + 1]) && Tem(x1, ys[k]) && Tem(x1, ys[k + 1]))
                        r.Amarras.Add(Ret(x0, ys[k], x1, ys[k + 1]));
                break;
            }
            case TipoSuplementar.Losango:
                if (Tem(xm, y0) && Tem(x1, ym) && Tem(xm, y1) && Tem(x0, ym))
                {
                    var l = new AmarraSuplementar { Tipo = tipo };
                    l.Pontos.AddRange(new[] { (xm, y0), (x1, ym), (xm, y1), (x0, ym) });
                    r.Amarras.Add(l);
                }
                else if (desp.Count > 0) r.Avisos.Add("O losango precisa de uma barra no meio de cada face (número ímpar de barras por face).");
                break;
        }
        // o que o tipo escolhido não cobriu: grampos (com aviso), menos no padrão antigo e no "nenhum", que só avisam
        var resto = Desprotegidas(barras, todas.Concat(r.Amarras), phiTmm);
        if (resto.Count > 0 && (tipo == TipoSuplementar.EstriboInterno || tipo == TipoSuplementar.Losango))
        {
            GramposNas(resto);
            r.Avisos.Add($"{Texto(tipo)}: {resto.Count} barra(s) que ele não alcança ficaram com grampos.");
            resto = Desprotegidas(barras, todas.Concat(r.Amarras), phiTmm);
        }
        r.Desprotegidas.AddRange(resto);
        return r;
    }

    /// <summary>Estribo retangular pelos centros das barras dos cantos.</summary>
    private static AmarraSuplementar Ret(double xa, double ya, double xb, double yb)
    {
        var a = new AmarraSuplementar { Tipo = TipoSuplementar.EstriboInterno };
        a.Pontos.AddRange(new[] { (xa, ya), (xb, ya), (xb, yb), (xa, yb) });
        return a;
    }

    /// <summary>
    /// Contorno do suplementar pelo EIXO da barra dele (cm): o polígono pelos centros das longitudinais afastado para fora de
    /// φℓ/2 + φt/2 (o estribo encosta nas barras); no grampo, as pontas passam o centro das barras de φℓ/2 + φt/2.
    /// </summary>
    public static List<(double X, double Y)> Eixo(AmarraSuplementar a, double phiLmm, double phiTmm)
    {
        double r = phiLmm / 20 + phiTmm / 20;
        if (!a.Fechada)
        {
            var (p, q) = (a.Pontos[0], a.Pontos[1]);
            double len = Dist(p, q), ux = (q.X - p.X) / len, uy = (q.Y - p.Y) / len;
            return new List<(double, double)> { (p.X - ux * r, p.Y - uy * r), (q.X + ux * r, q.Y + uy * r) };
        }
        // polígono convexo, anti-horário: cada lado afastado de r para fora; cantos = interseção dos lados vizinhos
        var pts = a.Pontos.ToList();
        double area = 0;
        for (int i = 0; i < pts.Count; i++) { var p = pts[i]; var q = pts[(i + 1) % pts.Count]; area += p.X * q.Y - q.X * p.Y; }
        if (area < 0) pts.Reverse();
        int n = pts.Count;
        var linhas = new List<((double X, double Y) P, (double X, double Y) D)>();
        for (int i = 0; i < n; i++)
        {
            var p = pts[i]; var q = pts[(i + 1) % n];
            double len = Dist(p, q), dx = (q.X - p.X) / len, dy = (q.Y - p.Y) / len;
            // normal para fora (à direita do sentido anti-horário)
            linhas.Add(((p.X + dy * r, p.Y - dx * r), (dx, dy)));
        }
        var res = new List<(double, double)>();
        for (int i = 0; i < n; i++)
        {
            var (p1, d1) = linhas[(i + n - 1) % n]; var (p2, d2) = linhas[i];
            double den = d1.X * d2.Y - d1.Y * d2.X;
            double t = ((p2.X - p1.X) * d2.Y - (p2.Y - p1.Y) * d2.X) / den;
            res.Add((p1.X + t * d1.X, p1.Y + t * d1.Y));
        }
        return res;
    }

    private static double Dist((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>Parâmetro t ∈ [0, 1] da projeção no segmento pq e a distância ao segmento.</summary>
    private static (double T, double D) Projecao((double X, double Y) a, (double X, double Y) p, (double X, double Y) q)
    {
        double vx = q.X - p.X, vy = q.Y - p.Y, l2 = vx * vx + vy * vy;
        double t = l2 < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((a.X - p.X) * vx + (a.Y - p.Y) * vy) / l2));
        return (t, Dist(a, (p.X + t * vx, p.Y + t * vy)));
    }
}
