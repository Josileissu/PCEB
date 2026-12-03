using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>
/// Seção da viga como perfil de larguras b(y) (y a partir do fundo, cm; trapézios entre os pontos), o mesmo do motor de referência
/// em JavaScript: serve à seção retangular, com aba, e a qualquer polígono (a largura numa altura é a soma dos trechos cheios). Dá
/// área, CG, inércia em torno do eixo horizontal, módulos resistentes e o perímetro (espessura fictícia da Tabela 8.1).
/// </summary>
public sealed class PerfilLarguras
{
    /// <summary>Pontos (y, b) com y crescente; dois pontos na mesma altura marcam um degrau.</summary>
    public List<(double Y, double B)> Pontos { get; }
    public double A { get; }
    /// <summary>CG a partir do fundo (cm).</summary>
    public double Yc { get; }
    public double I { get; }
    public double H { get; }
    /// <summary>Perímetro em contato com o ar (cm): o do polígono.</summary>
    public double U { get; }
    /// <summary>Menor largura não nula (cm).</summary>
    public double BwMin { get; }
    public double Wi => I / Yc;
    public double Ws => I / (H - Yc);

    public PerfilLarguras(List<(double Y, double B)> pontos, double perimetro)
    {
        Pontos = pontos;
        var (a, yc, i) = Propriedades(pontos);
        A = a; Yc = yc; I = i; H = pontos[pontos.Count - 1].Y; U = perimetro;
        BwMin = pontos.Where(p => p.B > 0).Select(p => p.B).DefaultIfEmpty(0).Min();
    }

    /// <summary>Área, CG e inércia de um perfil de larguras (trapézios), como profileProps do motor.</summary>
    public static (double A, double Yc, double I) Propriedades(IList<(double Y, double B)> pts)
    {
        double A = 0, Sy = 0, I0 = 0;
        for (int i = 0; i < pts.Count - 1; i++)
        {
            double y0 = pts[i].Y, b0 = pts[i].B, y1 = pts[i + 1].Y, b1 = pts[i + 1].B, dh = y1 - y0;
            if (dh <= 0) continue;
            double db = b1 - b0;
            A += (b0 + b1) / 2 * dh;
            Sy += dh * (b0 * y0 + db * y0 / 2 + b0 * dh / 2 + db * dh / 3);
            I0 += dh * (b0 * (y0 * y0 + y0 * dh + dh * dh / 3) + db * (y0 * y0 / 2 + 2 * y0 * dh / 3 + dh * dh / 4));
        }
        double yc = Sy / A;
        return (A, yc, I0 - A * yc * yc);
    }

    /// <summary>Largura na altura y (no degrau, a do trecho de baixo).</summary>
    public double Largura(double y)
    {
        for (int i = 0; i < Pontos.Count - 1; i++)
        {
            double y0 = Pontos[i].Y, y1 = Pontos[i + 1].Y;
            if (y1 > y0 && y >= y0 && y <= y1) return Pontos[i].B + (Pontos[i + 1].B - Pontos[i].B) * (y - y0) / (y1 - y0);
        }
        return 0;
    }

    /// <summary>
    /// Perfil de um polígono (contorno com Y na horizontal e Z na vertical, cm; qualquer origem em Z): em cada faixa entre as alturas
    /// dos vértices, a largura a ¼ e a ¾ da faixa define o trapézio (polyToPts do motor).
    /// </summary>
    public static PerfilLarguras DePoligono(IList<(double Y, double Z)> contorno)
    {
        double z0 = contorno.Min(p => p.Z);
        var v = contorno.Select(p => (X: p.Y, Y: p.Z - z0)).ToList();
        var ys = v.Select(q => q.Y).Distinct().OrderBy(q => q).ToList();
        var pts = new List<(double Y, double B)>();
        for (int i = 0; i + 1 < ys.Count; i++)
        {
            double a = ys[i], b = ys[i + 1], dh = b - a;
            if (dh < 1e-9) continue;
            double w1 = LarguraPoligono(v, a + 0.25 * dh), w2 = LarguraPoligono(v, a + 0.75 * dh), dw = (w2 - w1) / 2;
            pts.Add((a, Math.Max(0, w1 - dw)));
            pts.Add((b, Math.Max(0, w2 + dw)));
        }
        double per = 0;
        for (int i = 0; i < v.Count; i++) { var q = v[i]; var r = v[(i + 1) % v.Count]; per += Math.Sqrt((r.X - q.X) * (r.X - q.X) + (r.Y - q.Y) * (r.Y - q.Y)); }
        return new PerfilLarguras(Limpar(pts), per);
    }

    private static double LarguraPoligono(List<(double X, double Y)> v, double y)
    {
        var xs = new List<double>();
        for (int i = 0; i < v.Count; i++)
        {
            var a = v[i]; var b = v[(i + 1) % v.Count];
            if ((a.Y <= y && b.Y > y) || (b.Y <= y && a.Y > y)) xs.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
        }
        xs.Sort();
        double w = 0;
        for (int k = 0; k + 1 < xs.Count; k += 2) w += xs[k + 1] - xs[k];
        return w;
    }

    /// <summary>Tira pontos repetidos seguidos.</summary>
    public static List<(double Y, double B)> Limpar(IEnumerable<(double Y, double B)> pts)
    {
        var o = new List<(double Y, double B)>();
        foreach (var p in pts)
        {
            if (o.Count > 0 && Math.Abs(o[o.Count - 1].Y - p.Y) < 1e-9 && Math.Abs(o[o.Count - 1].B - p.B) < 1e-9) continue;
            o.Add(p);
        }
        return o;
    }
}

/// <summary>
/// Seção final (composta) para as tensões depois da capa: a pré-moldada mais a mesa colaborante de largura <see cref="Bc"/> e altura
/// <see cref="Hc"/>, homogeneizada pela razão dos módulos <see cref="NL"/> = Ecs,capa/Ecs (motor de referência). Sem capa, repete a
/// pré-moldada.
/// </summary>
public sealed class SecaoComposta
{
    public double A { get; private set; }
    public double Yc { get; private set; }
    public double I { get; private set; }
    /// <summary>Altura total (pré-moldada + capa).</summary>
    public double H { get; private set; }
    /// <summary>Largura colaborante (cm; 0 = sem capa).</summary>
    public double Bc { get; private set; }
    public double Hc { get; private set; }
    /// <summary>Nervura do 2º estágio sob a mesa (D70): largura b,2ºestágio e altura h,laje (cm; 0 = a capa assenta na peça).</summary>
    public double Bn { get; private set; }
    public double Hn { get; private set; }
    /// <summary>Altura da pré-moldada (cm): acima dela, o concreto do 2º estágio.</summary>
    public double HPeca { get; private set; }
    public double NL { get; private set; } = 1;
    /// <summary>Módulos da seção composta: base da viga, topo da viga e topo da capa (cm³).</summary>
    public double WiB { get; private set; }
    public double WsB { get; private set; }
    public double WsL { get; private set; }

    public static SecaoComposta Sem(PerfilLarguras s) => new SecaoComposta
    {
        A = s.A, Yc = s.Yc, I = s.I, H = s.H, HPeca = s.H, WiB = s.Wi, WsB = s.Ws, WsL = s.Ws,
    };

    /// <summary>
    /// Largura (sem homogeneizar) do 2º estágio na cota y acima da peça (cm): a nervura até h,laje (D70) e a mesa acima; 0 abaixo da peça.
    /// </summary>
    public double LarguraSegundoEstagio(double y) => y <= HPeca ? 0 : y <= HPeca + Hn + 1e-9 && Hn > 0 ? Bn : Bc;

    public static SecaoComposta Com(PerfilLarguras s, double bc, double hc, double nL) => Com(s, bc, hc, nL, 0, 0);

    /// <summary>
    /// D70: a pré-moldada + a nervura <paramref name="bn"/> × <paramref name="hn"/> (h,laje) + a mesa <paramref name="bc"/> × <paramref name="hc"/>
    /// (e,laje), o 2º estágio homogeneizado por <paramref name="nL"/>. hn = 0 = a seção de antes.
    /// </summary>
    public static SecaoComposta Com(PerfilLarguras s, double bc, double hc, double nL, double bn, double hn)
    {
        var pts = s.Pontos.ToList();
        if (hn > 0) { pts.Add((s.H, nL * bn)); pts.Add((s.H + hn, nL * bn)); }
        pts.Add((s.H + hn, nL * bc));
        pts.Add((s.H + hn + hc, nL * bc));
        var (a, yc, i) = PerfilLarguras.Propriedades(pts);
        double ht = s.H + hn + hc;
        return new SecaoComposta
        {
            A = a, Yc = yc, I = i, H = ht, HPeca = s.H, Bc = bc, Hc = hc, Bn = hn > 0 ? bn : 0, Hn = Math.Max(0, hn), NL = nL,
            WiB = i / yc, WsB = i / (s.H - yc), WsL = i / (ht - yc),
        };
    }
}
