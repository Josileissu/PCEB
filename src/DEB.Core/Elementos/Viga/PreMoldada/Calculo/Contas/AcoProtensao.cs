using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Aço de protensão no estado-limite último (NBR 6118, 8.4.5 e 9.4.5). Tensões e módulo na mesma unidade.</summary>
public static class AcoProtensao
{
    /// <summary>Diagrama bilinear de cálculo: elástico até fpyd e daí até fptd no alongamento último epu.</summary>
    public static double Tensao(double eps, double ep, double fpyd, double fptd, double epu = 0.035)
    {
        double epy = fpyd / ep;
        return eps <= epy ? Math.Max(-fpyd, ep * eps) : fpyd + (fptd - fpyd) * (Math.Min(eps, epu) - epy) / (epu - epy);
    }

    /// <summary>
    /// Tensão que a cordoalha pré-tracionada pode mobilizar a uma distância s do início da aderência (9.4.5.3): cresce até σ∞ no
    /// comprimento de transferência ℓbpt, daí até fpyd em ℓbpd = ℓbpt + ℓbp·(fpyd − σ∞)/fpyd; além dele, sem limite (infinito).
    /// </summary>
    public static double TensaoAncorada(double s, double lbpt, double lbp, double sigmaInf, double fpyd)
    {
        double lbpd = lbpt + lbp * Math.Max(0, fpyd - sigmaInf) / fpyd;
        return s <= 0 ? 0 : s < lbpt ? sigmaInf * s / lbpt
             : s < lbpd ? sigmaInf + (fpyd - sigmaInf) * (s - lbpt) / Math.Max(lbpd - lbpt, 0.1) : double.PositiveInfinity;
    }
}
