using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>
/// Tensão de cisalhamento no estádio I ao longo da altura da seção, por estágio (D71, mapa de cores, decisão do engenheiro de 04/12/2026):
/// τ(z) = V·S(z)/(I·b(z)) — S(z) = momento estático da parte da seção acima da cota z em torno do CG, b(z) = largura real na cota z. O
/// cortante da peça sozinha (<see cref="CortantesEstagio.Peca"/>) atua na seção pré-moldada; o da seção composta, na seção homogeneizada
/// (2º estágio × nL): o fluxo V·S/I é uma força por comprimento e a tensão é ele dividido pela largura REAL (a nervura b,2ºestágio, a mesa
/// bf ou a peça). Por construção ∫τ·b·dz = V em cada estágio. Unidades: cm, kN; τ em kN/cm² (× 10 = MPa).
/// </summary>
public static class TensaoCisalhamento
{
    /// <summary>
    /// Perfil (y, largura homogeneizada) da seção composta: a peça e, acima dela, a nervura (h,laje) e a mesa multiplicadas por nL — os
    /// mesmos pontos de <see cref="SecaoComposta.Com(PerfilLarguras, double, double, double, double, double)"/>. Sem 2º estágio, a peça.
    /// </summary>
    public static List<(double Y, double B)> PerfilComposto(PerfilLarguras s, SecaoComposta c)
    {
        var pts = s.Pontos.ToList();
        if (c == null || c.H <= s.H + 1e-9) return pts;
        if (c.Hn > 0) { pts.Add((s.H, c.NL * c.Bn)); pts.Add((s.H + c.Hn, c.NL * c.Bn)); }
        pts.Add((s.H + c.Hn, c.NL * c.Bc));
        pts.Add((c.H, c.NL * c.Bc));
        return pts;
    }

    /// <summary>Momento estático (cm³) em torno de y = <paramref name="yc"/> da parte do perfil acima de <paramref name="z"/> (larguras lineares
    /// entre os pontos; Simpson, exato para b·(y − yc) de 2º grau).</summary>
    public static double MomentoEstatico(IList<(double Y, double B)> pts, double z, double yc)
    {
        double s = 0;
        for (int i = 0; i < pts.Count - 1; i++)
        {
            double y0 = pts[i].Y, y1 = pts[i + 1].Y;
            if (y1 - y0 <= 1e-12 || y1 <= z) continue;
            double a = Math.Max(y0, z), b0 = pts[i].B, b1 = pts[i + 1].B;
            double B(double y) => b0 + (b1 - b0) * (y - y0) / (y1 - y0);
            double f(double y) => B(y) * (y - yc);
            double m = (a + y1) / 2;
            s += (y1 - a) / 6 * (f(a) + 4 * f(m) + f(y1));
        }
        return s;
    }

    /// <summary>Largura real (cm) na cota z: a da peça até o topo dela, acima a do 2º estágio (nervura e mesa, sem homogeneizar).</summary>
    public static double LarguraReal(PerfilLarguras s, SecaoComposta c, double z) =>
        z <= s.H + 1e-9 ? s.Largura(Math.Max(0, Math.Min(z, s.H))) : c?.LarguraSegundoEstagio(z) ?? 0;

    /// <summary>
    /// Intervalos de altura do mapa (cm, de baixo para cima): entre as alturas dos pontos do perfil da peça (os degraus ficam nas bordas,
    /// onde τ salta), o topo da peça, o topo da nervura e o topo da capa; cada um dividido em partes de até H/<paramref name="partes"/>.
    /// <paramref name="comCapa"/> = false: só a peça (o 2º estágio ainda não trabalha).
    /// </summary>
    public static List<(double Za, double Zb, bool Capa)> Intervalos(PerfilLarguras s, SecaoComposta c, bool comCapa, int partes = 40)
    {
        var zs = s.Pontos.Select(p => p.Y).ToList();
        bool capa = comCapa && c != null && c.H > s.H + 1e-9;
        if (capa) { if (c.Hn > 0) zs.Add(s.H + c.Hn); zs.Add(c.H); }
        zs = zs.Where(z => z >= -1e-9).Select(z => Math.Max(0, z)).Distinct().OrderBy(z => z).ToList();
        double hT = capa ? c.H : s.H, passo = hT / Math.Max(4, partes);
        var r = new List<(double, double, bool)>();
        for (int k = 0; k + 1 < zs.Count; k++)
        {
            double a = zs[k], b = zs[k + 1];
            if (b - a < 1e-6 || a >= hT - 1e-9) continue;
            int q = Math.Max(1, (int)Math.Ceiling((b - a) / passo - 1e-9));
            for (int j = 0; j < q; j++) r.Add((a + (b - a) * j / q, a + (b - a) * (j + 1) / q, a >= s.H - 1e-9));
        }
        return r;
    }

    /// <summary>
    /// τ (kN/cm²) na cota z com os cortantes da peça <paramref name="vPeca"/> e da seção composta <paramref name="vComp"/> (kN). A largura é a
    /// de <paramref name="zLargura"/> (um ponto do mesmo intervalo, para o lado certo dos degraus).
    /// </summary>
    public static double Tau(PerfilLarguras s, SecaoComposta c, List<(double Y, double B)> perfilComposto, double vPeca, double vComp, double z, double zLargura)
    {
        double b = LarguraReal(s, c, zLargura);
        if (b <= 1e-9) return 0;
        double t = 0;
        if (z <= s.H + 1e-9 && Math.Abs(vPeca) > 0) t += vPeca * MomentoEstatico(s.Pontos, z, s.Yc) / (s.I * b);
        if (Math.Abs(vComp) > 0)
        {
            double i2 = c != null && c.H > s.H + 1e-9 ? c.I : s.I, yc2 = c != null && c.H > s.H + 1e-9 ? c.Yc : s.Yc;
            t += vComp * MomentoEstatico(perfilComposto, z, yc2) / (i2 * b);
        }
        return t;
    }
}
