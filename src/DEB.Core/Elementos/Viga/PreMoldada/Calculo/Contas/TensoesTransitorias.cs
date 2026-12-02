using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Tensões de estádio I da peça protendida nas fases transitórias — liberação, içamento, transporte (NBR 6118, 17.2.4.3.2).
/// Unidades: kN, cm, kN/cm²; tração positiva.
/// </summary>
public static class TensoesTransitorias
{
    /// <summary>
    /// Tensões no topo e na base: P = força de protensão (kN), Pe = Σ P·(yc − y) (kN·cm; cordoalha abaixo do centro de gravidade = +)
    /// e M = momento das cargas (kN·cm; tração embaixo = +).
    /// </summary>
    public static (double Topo, double Base) Fibras(double p, double pe, double m, double a, double ws, double wi) =>
        (-p / a + (pe - m) / ws, -p / a - (pe - m) / wi);

    /// <summary>Resultante das trações junto ao topo (kN), com o diagrama linear da base ao topo e a largura da seção em cada altura.</summary>
    public static double TracaoNoTopo(double sigTopo, double sigBase, double h, Func<double, double> largura, int fatias = 80)
    {
        if (sigTopo <= 0) return 0;
        double r = 0;
        for (int q = 0; q < fatias; q++)
        {
            double y = (q + 0.5) * h / fatias, sv = sigBase + (sigTopo - sigBase) * y / h;
            if (sv > 0 && (sigBase <= 0 || y >= h / 2)) r += sv * largura(y) * h / fatias;
        }
        return r;
    }
}
