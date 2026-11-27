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

    /// <summary>
    /// Linha da barra na seção desenhada pela FACE (pedido do engenheiro, 27/11/2026: "as seções de armadura devem sair da extremidade,
    /// não pelo eixo"): o eixo afastado φ/2, de modo que a linha fique a cobrimento da face (rente ao contorno interno do cobrimento,
    /// como nas pranchas do escritório). É a mesma linha das medidas externas da forma da barra (a regra do CAD: em cada dobra, o lado de
    /// fora). Só o desenho 2D usa: o 3D e o comprimento continuam pelo eixo.
    /// Fechada (estribo): o eixo afastado para fora. Aberta: cada trecho vai para o lado de fora das suas dobras; o trecho sem dobra (ou
    /// com dobras para lados opostos) vai para o lado em que a face do concreto está mais perto, na normal dele (empate — a perna no
    /// meio da alma fina — fica no eixo). Os vértices são as interseções dos trechos deslocados. Ponta livre: se encosta na própria
    /// barra (o chanfro do estribo da I prolongado até o ramo reto), vai até a face daquele trecho; se termina a cobrimento de uma face
    /// (até <paramref name="cobrimento"/> + φ/2 dela), avança φ/2 até ela.
    /// </summary>
    /// <param name="eixo">vértices do eixo (cm)</param>
    /// <param name="meia">φ/2 da barra (cm)</param>
    /// <param name="concreto">contorno do concreto da seção, nas mesmas coordenadas</param>
    /// <param name="cobrimento">maior cobrimento da seção (cm), para reconhecer a ponta livre que termina junto de uma face</param>
    public static List<(double Y, double Z)> FaceDaBarra(IReadOnlyList<(double Y, double Z)> eixo, bool fechada, double meia,
        IReadOnlyList<(double Y, double Z)> concreto, double cobrimento)
    {
        var e = new List<(double Y, double Z)>();
        foreach (var q in eixo ?? new List<(double Y, double Z)>())
            if (e.Count == 0 || Math.Abs(q.Y - e[e.Count - 1].Y) > 1e-9 || Math.Abs(q.Z - e[e.Count - 1].Z) > 1e-9) e.Add(q);
        if (e.Count < 2 || meia <= 0) return e;
        if (fechada && e.Count >= 3 && Math.Abs(AreaComSinal(e)) > 1e-9) return ParaDentro(e, -meia);
        int ns = e.Count - 1;
        var u = new List<(double Y, double Z)>();
        for (int i = 0; i < ns; i++)
        {
            double dy = e[i + 1].Y - e[i].Y, dz = e[i + 1].Z - e[i].Z, l = Math.Sqrt(dy * dy + dz * dz);
            u.Add((dy / l, dz / l));
        }
        // lado de fora da dobra no vértice i (1..ns-1): +1 = à esquerda do sentido, −1 = à direita, 0 = sem dobra
        int Fora(int i)
        {
            double cr = u[i - 1].Y * u[i].Z - u[i - 1].Z * u[i].Y;
            return Math.Abs(cr) < 1e-6 ? 0 : cr > 0 ? -1 : 1;   // virou à esquerda: o lado de fora é a direita
        }
        var lados = new double[ns];
        for (int i = 0; i < ns; i++)
        {
            int a = i > 0 ? Fora(i) : 0, b = i + 1 < ns ? Fora(i + 1) : 0;
            if (a != 0 && b != 0 && a != b) a = b = 0;   // dobras para lados opostos: decide a face mais perto
            lados[i] = a != 0 ? a : b != 0 ? b : LadoDaFace(concreto, e[i], e[i + 1], u[i]);
        }
        var linhas = new List<((double Y, double Z) P, (double Y, double Z) D)>();
        for (int i = 0; i < ns; i++)
        {
            (double Y, double Z) nl = (-u[i].Z, u[i].Y);   // normal à esquerda do sentido do trecho
            linhas.Add(((e[i].Y + nl.Y * lados[i] * meia, e[i].Z + nl.Z * lados[i] * meia), u[i]));
        }
        (double Y, double Z)? Cruza(((double Y, double Z) P, (double Y, double Z) D) l0, ((double Y, double Z) P, (double Y, double Z) D) l1)
        {
            double den = l0.D.Y * l1.D.Z - l0.D.Z * l1.D.Y;
            if (Math.Abs(den) < 1e-9) return null;   // trechos alinhados
            double t = ((l1.P.Y - l0.P.Y) * l1.D.Z - (l1.P.Z - l0.P.Z) * l1.D.Y) / den;
            return (l0.P.Y + t * l0.D.Y, l0.P.Z + t * l0.D.Z);
        }
        // ponta livre: na própria barra (até a face daquele trecho) ou a cobrimento de uma face (avança φ/2)
        (double Y, double Z) Ponta((double Y, double Z) p, int seg, (double Y, double Z) eixoP, (double Y, double Z) sentido)
        {
            for (int j = 0; j < ns; j++)
                if (Math.Abs(j - seg) > 1 && DistSegmento(e[j], e[j + 1], eixoP.Y, eixoP.Z) < 1e-4 && Cruza(linhas[seg], linhas[j]) is { } q) return q;
            if (concreto == null || concreto.Count < 3) return p;
            double dist = Raio(concreto, eixoP, sentido);
            return dist <= cobrimento + meia + 0.05 ? (p.Y + sentido.Y * meia, p.Z + sentido.Z * meia) : p;
        }
        var r = new List<(double Y, double Z)> { Ponta(linhas[0].P, 0, e[0], (-u[0].Y, -u[0].Z)) };
        for (int i = 1; i < ns; i++)
        {
            // a face troca de lado num vértice quase reto (o S da barra da parede da calha: desce pela face da parede e dobra para dentro
            // no fundo): a interseção iria longe; em vez dela, um degrau de φ no vértice
            var q = Cruza(linhas[i - 1], linhas[i]);
            if (q is { } k && Math.Sqrt(Math.Pow(k.Y - e[i].Y, 2) + Math.Pow(k.Z - e[i].Z, 2)) <= 4 * meia) { r.Add(k); continue; }
            var l0 = linhas[i - 1];
            double c0 = Math.Sqrt(Math.Pow(e[i].Y - e[i - 1].Y, 2) + Math.Pow(e[i].Z - e[i - 1].Z, 2));
            r.Add((l0.P.Y + l0.D.Y * c0, l0.P.Z + l0.D.Z * c0));
            r.Add(linhas[i].P);
        }
        var ul = linhas[ns - 1];
        double comp = Math.Sqrt(Math.Pow(e[ns].Y - e[ns - 1].Y, 2) + Math.Pow(e[ns].Z - e[ns - 1].Z, 2));
        r.Add(Ponta((ul.P.Y + ul.D.Y * comp, ul.P.Z + ul.D.Z * comp), ns - 1, e[ns], ul.D));
        return r.Where((q, i) => i == 0 || Math.Abs(q.Y - r[i - 1].Y) > 1e-9 || Math.Abs(q.Z - r[i - 1].Z) > 1e-9).ToList();
    }

    /// <summary>
    /// Medidas externas de uma barra descrita pelo eixo, para a FORMA da relação do aço (o CAD lê os vértices da forma como medidas
    /// externas): fechada = o eixo afastado φ/2 para fora; aberta = cada vértice dobrado vai para o lado de fora da sua dobra (na
    /// interseção dos dois trechos afastados φ/2) e as pontas acompanham a dobra mais perto. Cada trecho fica com o eixo + (φ/2)·tan(δ/2)
    /// em cada ponta dobrada — a mesma conta de <see cref="Calculo.ComprimentoPorEixo"/> —, então o comprimento da relação é o da peça.
    /// Sem as pontas estendidas nem os degraus de <see cref="FaceDaBarra"/> (que são só do desenho).
    /// </summary>
    public static List<(double Y, double Z)> MedidaExterna(IReadOnlyList<(double Y, double Z)> eixo, bool fechada, double meia)
    {
        var e = new List<(double Y, double Z)>();
        foreach (var q in eixo ?? new List<(double Y, double Z)>())
            if (e.Count == 0 || Math.Abs(q.Y - e[e.Count - 1].Y) > 1e-9 || Math.Abs(q.Z - e[e.Count - 1].Z) > 1e-9) e.Add(q);
        if (e.Count < 2 || meia <= 0) return e;
        if (fechada && e.Count >= 3 && Math.Abs(AreaComSinal(e)) > 1e-9) return ParaDentro(e, -meia);
        int ns = e.Count - 1;
        var u = new List<(double Y, double Z)>();
        for (int i = 0; i < ns; i++)
        {
            double dy = e[i + 1].Y - e[i].Y, dz = e[i + 1].Z - e[i].Z, l = Math.Sqrt(dy * dy + dz * dz);
            u.Add((dy / l, dz / l));
        }
        // lado de fora da dobra em cada vértice interno: +1 = à esquerda do sentido, −1 = à direita, 0 = sem dobra
        var lado = new int[e.Count];
        for (int i = 1; i < ns; i++)
        {
            double cr = u[i - 1].Y * u[i].Z - u[i - 1].Z * u[i].Y;
            lado[i] = Math.Abs(cr) < 1e-9 && u[i - 1].Y * u[i].Y + u[i - 1].Z * u[i].Z > 0 ? 0 : cr > 0 ? -1 : 1;
        }
        (double Y, double Z) Esq((double Y, double Z) d) => (-d.Z, d.Y);
        var r = new List<(double Y, double Z)>();
        for (int i = 0; i <= ns; i++)
        {
            if (i == 0 || i == ns)
            {
                // ponta: do lado da dobra mais perto (a ponta reta acompanha o trecho dela)
                int k = i == 0 ? 1 : ns - 1, passo = i == 0 ? 1 : -1, s = 0;
                for (; k >= 1 && k <= ns - 1 && s == 0; k += passo) s = lado[k];
                var n = Esq(u[i == 0 ? 0 : ns - 1]);
                r.Add((e[i].Y + n.Y * s * meia, e[i].Z + n.Z * s * meia));
                continue;
            }
            int si = lado[i];
            var n0 = Esq(u[i - 1]); var n1 = Esq(u[i]);
            n0 = (n0.Y * si, n0.Z * si); n1 = (n1.Y * si, n1.Z * si);
            double den = 1 + n0.Y * n1.Y + n0.Z * n1.Z;
            r.Add(den < 1e-9 ? e[i] : (e[i].Y + (n0.Y + n1.Y) / den * meia, e[i].Z + (n0.Z + n1.Z) / den * meia));
        }
        return r;
    }

    /// <summary>
    /// Lado (+1 esquerda, −1 direita do sentido <paramref name="u"/>) em que a face do concreto está mais perto do trecho a–b, na normal,
    /// pelos pontos do trecho dentro do concreto; 0 no empate ou sem concreto.
    /// </summary>
    private static double LadoDaFace(IReadOnlyList<(double Y, double Z)> concreto, (double Y, double Z) a, (double Y, double Z) b, (double Y, double Z) u)
    {
        if (concreto == null || concreto.Count < 3) return 0;
        (double Y, double Z) nl = (-u.Z, u.Y);
        double de = double.PositiveInfinity, dd = double.PositiveInfinity;
        for (int k = 1; k <= 9; k++)
        {
            double y = a.Y + (b.Y - a.Y) * k / 10, z = a.Z + (b.Z - a.Z) * k / 10;
            if (!Dentro(concreto, y, z, 1e-6)) continue;
            de = Math.Min(de, Raio(concreto, (y, z), nl));
            dd = Math.Min(dd, Raio(concreto, (y, z), (-nl.Y, -nl.Z)));
        }
        if (double.IsInfinity(de) && double.IsInfinity(dd) || Math.Abs(de - dd) < 1e-3) return 0;
        return de < dd ? 1 : -1;
    }

    /// <summary>Distância de <paramref name="p"/> ao contorno no sentido <paramref name="u"/> (unitário); infinito se não o encontra.</summary>
    private static double Raio(IReadOnlyList<(double Y, double Z)> c, (double Y, double Z) p, (double Y, double Z) u)
    {
        double m = double.PositiveInfinity;
        for (int i = 0; i < c.Count; i++)
        {
            var a = c[i]; var b = c[(i + 1) % c.Count];
            double ey = b.Y - a.Y, ez = b.Z - a.Z, den = u.Y * ez - u.Z * ey;
            if (Math.Abs(den) < 1e-12) continue;
            double wy = a.Y - p.Y, wz = a.Z - p.Z;
            double t = (wy * ez - wz * ey) / den, s = (wy * u.Z - wz * u.Y) / den;
            if (t > 1e-9 && s >= -1e-9 && s <= 1 + 1e-9) m = Math.Min(m, t);
        }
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
