using System;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Efeito hiperestático da protensão na viga com ligações semirrígidas (NBR 6118, 11.3.3.5).</summary>
public static class HiperestaticoProtensao
{
    /// <summary>
    /// Momento hiperestático (kN·cm) e cortante (kN) da protensão no vão entre xa e xb com molas pelo αR: compatibilidade das rotações
    /// nas pontas sob a curvatura imposta Mp = −P·e (o EI some, pois a mola é definida pelo αR com a mesma rigidez da barra).
    /// pe = P·e em cada estação x (kN·cm).
    /// </summary>
    public static (double[] M, double[] V) Calcular(double[] x, double[] pe, double xa, double xb, double alfaE, double alfaD)
    {
        int n = x.Length;
        var M = new double[n]; var V = new double[n];
        if (alfaE <= 0 && alfaD <= 0) return (M, V);
        double l = xb - xa, IA = 0, IB = 0;
        double Mp(double xx) => -ResultadoProtensao.Valor(x, pe, xx);
        const int K = 400;
        for (int j = 0; j < K; j++)
        {
            double x0 = xa + l * j / K, x1 = xa + l * (j + 1) / K, xm = (x0 + x1) / 2, ksi = (xm - xa) / l, mp = Mp(xm), dx = x1 - x0;
            IA += mp * (1 - ksi) * dx; IB += mp * ksi * dx;
        }
        // [ℓ/(3αA)  ℓ/6 ] [MA]   [−IA]
        // [ℓ/6   ℓ/(3αB)] [MB] = [−IB]   (αR = 0: M = 0; αR = 1: engaste)
        double ma, mb;
        if (alfaE <= 0) { ma = 0; mb = -IB / (l / (3 * alfaD)); }
        else if (alfaD <= 0) { mb = 0; ma = -IA / (l / (3 * alfaE)); }
        else
        {
            double a11 = l / (3 * Math.Min(1, alfaE)), a22 = l / (3 * Math.Min(1, alfaD)), a12 = l / 6, det = a11 * a22 - a12 * a12;
            ma = (-IA * a22 + IB * a12) / det; mb = (-IB * a11 + IA * a12) / det;
        }
        for (int i = 0; i < n; i++)
            if (x[i] >= xa - 1e-6 && x[i] <= xb + 1e-6) { double ksi = (x[i] - xa) / l; M[i] = ma * (1 - ksi) + mb * ksi; V[i] = (mb - ma) / l; }
        return (M, V);
    }
}
