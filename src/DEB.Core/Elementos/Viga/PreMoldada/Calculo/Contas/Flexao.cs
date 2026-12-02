using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Flexão simples de seção retangular no ELU (NBR 6118, 17.2.2: diagrama retangular; armadura dupla além de x/d limite).</summary>
public sealed class Flexao
{
    public double Fck { get; }
    public double Fcd { get; }   // kN/cm²
    public double Fyd { get; }   // kN/cm²
    public double Lambda { get; }
    public double AlfaC { get; }
    public double XdLim { get; }

    public Flexao(double fck, double fcd, double fyd)
    {
        Fck = fck; Fcd = fcd; Fyd = fyd;
        Lambda = fck <= 50 ? 0.8 : 0.8 - (fck - 50) / 400;
        AlfaC = fck <= 50 ? 0.85 : 0.85 * (1 - (fck - 50) / 200);
        XdLim = fck <= 50 ? 0.45 : 0.35;
    }

    /// <summary>Armadura para o momento <paramref name="md"/> (kN·cm): As tracionada, As' comprimida (cm²) e a linha neutra.</summary>
    public (double As, double AsCompr, double X, double XsobreD) Armadura(double md, double b, double d, double dLinha)
    {
        if (md <= 0 || d <= 0) return (0, 0, 0, 0);
        double xl = XdLim * d;
        double mlim = AlfaC * Fcd * b * Lambda * xl * (d - Lambda * xl / 2);
        if (md <= mlim)
        {
            double x = d / Lambda * (1 - Math.Sqrt(Math.Max(0, 1 - 2 * md / (AlfaC * Fcd * b * d * d))));
            return (md / (Fyd * (d - Lambda * x / 2)), 0, x, x / d);
        }
        double asl = (md - mlim) / (Fyd * Math.Max(1, d - dLinha));
        return (mlim / (Fyd * (d - Lambda * xl / 2)) + asl, asl, xl, XdLim);
    }
}
