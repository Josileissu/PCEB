using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Geometria.Secao;

/// <summary>
/// Contorno deslocado para dentro (D57): cada lado anda a sua distância na normal para dentro e os vértices novos são as interseções
/// dos lados deslocados vizinhos (esquina viva). É a linha do eixo do estribo (cobrimento + φt/2) e a linha dos centros das barras
/// (cobrimento + φt + φ/2) num contorno qualquer; o cobrimento é medido na NORMAL à face, como na face inclinada da trapezoidal (D31).
/// Vale para polígonos simples em que o deslocamento não muda a topologia (partes mais finas que o dobro da distância somem: o
/// chamador confere com <see cref="Valido"/>). Coordenadas (Y, Z) em cm.
/// </summary>
public static class DeslocamentoPoligono
{
    /// <summary>Normal para FORA do lado i (polígono em qualquer sentido).</summary>
    public static (double Y, double Z) NormalExterna(IReadOnlyList<(double Y, double Z)> p, int i)
    {
        var a = p[i]; var b = p[(i + 1) % p.Count];
        double ey = b.Y - a.Y, ez = b.Z - a.Z, l = Math.Sqrt(ey * ey + ez * ez);
        if (l < 1e-12) return (0, 0);
        double s = AreaComSinal(p) > 0 ? 1 : -1;   // anti-horário: dentro à esquerda, fora à direita
        return (s * ez / l, -s * ey / l);
    }

    /// <summary>Área com sinal (positiva no sentido anti-horário).</summary>
    public static double AreaComSinal(IReadOnlyList<(double Y, double Z)> p)
    {
        double a = 0;
        for (int i = 0; i < p.Count; i++) { var q = p[i]; var r = p[(i + 1) % p.Count]; a += q.Y * r.Z - r.Y * q.Z; }
        return a / 2;
    }

    /// <summary>Sem pontos repetidos nem vértices no meio de um lado reto.</summary>
    public static List<(double Y, double Z)> Limpar(IEnumerable<(double Y, double Z)> c, double tol = 1e-7)
    {
        var p = new List<(double Y, double Z)>();
        foreach (var q in c)
            if (p.Count == 0 || Math.Abs(q.Y - p[p.Count - 1].Y) > tol || Math.Abs(q.Z - p[p.Count - 1].Z) > tol) p.Add(q);
        if (p.Count > 1 && Math.Abs(p[0].Y - p[p.Count - 1].Y) <= tol && Math.Abs(p[0].Z - p[p.Count - 1].Z) <= tol) p.RemoveAt(p.Count - 1);
        bool mudou = true;
        while (mudou && p.Count > 3)
        {
            mudou = false;
            for (int i = 0; i < p.Count; i++)
            {
                var (u, v, w) = (p[(i + p.Count - 1) % p.Count], p[i], p[(i + 1) % p.Count]);
                double cr = (v.Y - u.Y) * (w.Z - u.Z) - (v.Z - u.Z) * (w.Y - u.Y);
                double len = Math.Sqrt(Math.Pow(w.Y - u.Y, 2) + Math.Pow(w.Z - u.Z, 2));
                if (len > 1e-12 && Math.Abs(cr) / len <= tol) { p.RemoveAt(i); mudou = true; break; }
            }
        }
        return p;
    }

    /// <summary>Contorno deslocado para dentro pela mesma distância em todos os lados.</summary>
    public static List<(double Y, double Z)> ParaDentro(IReadOnlyList<(double Y, double Z)> contorno, double d) =>
        ParaDentro(contorno, _ => d);

    /// <summary>
    /// Contorno deslocado para dentro, com a distância de cada lado dada pela normal externa dele (ex.: cobrimento do fundo para os
    /// lados virados para baixo, do topo para os de cima e lateral para os outros — <see cref="PorFace"/>). Mesmo sentido do original.
    /// </summary>
    public static List<(double Y, double Z)> ParaDentro(IReadOnlyList<(double Y, double Z)> contorno, Func<(double Y, double Z), double> distancia)
    {
        var p = Limpar(contorno);
        int n = p.Count;
        if (n < 3) return new List<(double, double)>();
        var linhas = new List<((double Y, double Z) P, (double Y, double Z) D)>();
        for (int i = 0; i < n; i++)
        {
            var nr = NormalExterna(p, i);
            double d = distancia(nr);
            var a = p[i]; var b = p[(i + 1) % n];
            linhas.Add(((a.Y - nr.Y * d, a.Z - nr.Z * d), (b.Y - a.Y, b.Z - a.Z)));
        }
        var r = new List<(double Y, double Z)>();
        for (int i = 0; i < n; i++)
        {
            var l0 = linhas[(i + n - 1) % n]; var l1 = linhas[i];
            double den = l0.D.Y * l1.D.Z - l0.D.Z * l1.D.Y;
            if (Math.Abs(den) < 1e-12) { r.Add(l1.P); continue; }   // lados paralelos (não acontece depois do Limpar)
            double t = ((l1.P.Y - l0.P.Y) * l1.D.Z - (l1.P.Z - l0.P.Z) * l1.D.Y) / den;
            r.Add((l0.P.Y + t * l0.D.Y, l0.P.Z + t * l0.D.Z));
        }
        return r;
    }

    /// <summary>Distância por face: <paramref name="fundo"/> para a normal virada para baixo, <paramref name="topo"/> para cima, <paramref name="lateral"/> nas outras.</summary>
    public static Func<(double Y, double Z), double> PorFace(double fundo, double topo, double lateral) =>
        n => n.Z < -0.7071 ? fundo : n.Z > 0.7071 ? topo : lateral;

    /// <summary>
    /// O deslocado é válido (mesma quantidade de vértices, mesmo sentido, área positiva e cada lado com o mesmo sentido do original:
    /// nenhum lado "virou")?
    /// </summary>
    public static bool Valido(IReadOnlyList<(double Y, double Z)> original, IReadOnlyList<(double Y, double Z)> deslocado)
    {
        var p = Limpar(original);
        if (deslocado.Count != p.Count || deslocado.Count < 3) return false;
        if (Math.Sign(AreaComSinal(p)) != Math.Sign(AreaComSinal(deslocado)) || Math.Abs(AreaComSinal(deslocado)) < 1e-9) return false;
        for (int i = 0; i < p.Count; i++)
        {
            var a = p[i]; var b = p[(i + 1) % p.Count]; var c = deslocado[i]; var d = deslocado[(i + 1) % p.Count];
            if ((b.Y - a.Y) * (d.Y - c.Y) + (b.Z - a.Z) * (d.Z - c.Z) <= 1e-9) return false;
        }
        return true;
    }

    /// <summary>
    /// Parte do polígono numa faixa: <paramref name="horizontal"/> = entre z = lo e z = hi; senão entre y = lo e y = hi (recorte de
    /// Sutherland–Hodgman pelos dois semiplanos; se a faixa corta o polígono em mais de um pedaço, eles saem ligados por lados de
    /// área nula — use só onde a faixa pega um pedaço).
    /// </summary>
    public static List<(double Y, double Z)> RecortarFaixa(IReadOnlyList<(double Y, double Z)> p, bool horizontal, double lo, double hi)
    {
        double C((double Y, double Z) q) => horizontal ? q.Z : q.Y;
        List<(double Y, double Z)> Corta(List<(double Y, double Z)> entrada, double lim, bool manterAcima)
        {
            var r = new List<(double Y, double Z)>();
            for (int i = 0; i < entrada.Count; i++)
            {
                var a = entrada[i]; var b = entrada[(i + 1) % entrada.Count];
                bool ia = manterAcima ? C(a) >= lim - 1e-9 : C(a) <= lim + 1e-9, ib = manterAcima ? C(b) >= lim - 1e-9 : C(b) <= lim + 1e-9;
                if (ia) r.Add(a);
                if (ia != ib)
                {
                    double t = (lim - C(a)) / (C(b) - C(a));
                    r.Add((a.Y + t * (b.Y - a.Y), a.Z + t * (b.Z - a.Z)));
                }
            }
            return r;
        }
        var s = Corta(p.ToList(), lo, true);
        if (s.Count >= 3) s = Corta(s, hi, false);
        return s.Count >= 3 ? Limpar(s) : new List<(double, double)>();
    }

    /// <summary>Envoltória convexa (cadeia monótona), no sentido anti-horário.</summary>
    public static List<(double Y, double Z)> Envoltoria(IEnumerable<(double Y, double Z)> pts)
    {
        var p = pts.Distinct().OrderBy(q => q.Y).ThenBy(q => q.Z).ToList();
        if (p.Count < 3) return p;
        double Cr((double Y, double Z) o, (double Y, double Z) a, (double Y, double Z) b) => (a.Y - o.Y) * (b.Z - o.Z) - (a.Z - o.Z) * (b.Y - o.Y);
        var h = new List<(double Y, double Z)>();
        foreach (var q in p) { while (h.Count >= 2 && Cr(h[h.Count - 2], h[h.Count - 1], q) <= 1e-12) h.RemoveAt(h.Count - 1); h.Add(q); }
        int t = h.Count + 1;
        for (int i = p.Count - 2; i >= 0; i--) { var q = p[i]; while (h.Count >= t && Cr(h[h.Count - 2], h[h.Count - 1], q) <= 1e-12) h.RemoveAt(h.Count - 1); h.Add(q); }
        h.RemoveAt(h.Count - 1);
        return h;
    }

    /// <summary>Comprimento de uma linha poligonal aberta (ou fechada, somando o lado de volta).</summary>
    public static double Comprimento(IReadOnlyList<(double Y, double Z)> p, bool fechada)
    {
        double s = 0;
        int n = fechada ? p.Count : p.Count - 1;
        for (int i = 0; i < n; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; s += Math.Sqrt((b.Y - a.Y) * (b.Y - a.Y) + (b.Z - a.Z) * (b.Z - a.Z)); }
        return s;
    }

    /// <summary>Ponto dentro do polígono (regra do raio; na borda conta como dentro com tolerância).</summary>
    public static bool Dentro(IReadOnlyList<(double Y, double Z)> p, double y, double z, double tol = 1e-6)
    {
        bool dentro = false;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
        {
            var a = p[i]; var b = p[j];
            if (DistSegmento(a, b, y, z) <= tol) return true;
            if ((a.Z > z) != (b.Z > z) && y < (b.Y - a.Y) * (z - a.Z) / (b.Z - a.Z) + a.Y) dentro = !dentro;
        }
        return dentro;
    }

    /// <summary>Menor distância do ponto ao contorno (cm).</summary>
    public static double DistanciaAoContorno(IReadOnlyList<(double Y, double Z)> p, double y, double z)
    {
        double m = double.MaxValue;
        for (int i = 0; i < p.Count; i++) m = Math.Min(m, DistSegmento(p[i], p[(i + 1) % p.Count], y, z));
        return m;
    }

    private static double DistSegmento((double Y, double Z) a, (double Y, double Z) b, double y, double z)
    {
        double ey = b.Y - a.Y, ez = b.Z - a.Z, l2 = ey * ey + ez * ez;
        double t = l2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, ((y - a.Y) * ey + (z - a.Z) * ez) / l2));
        double qy = a.Y + t * ey - y, qz = a.Z + t * ez - z;
        return Math.Sqrt(qy * qy + qz * qz);
    }
}
