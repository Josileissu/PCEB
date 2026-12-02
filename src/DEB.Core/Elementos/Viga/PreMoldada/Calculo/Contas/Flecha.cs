using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Flecha da viga de concreto armado (NBR 6118, 8.2.8, 17.3.1, 17.3.2.1 e 13.3): módulos, fissuração, Branson e fluência.</summary>
public static class Flecha
{
    /// <summary>Módulo de elasticidade inicial Eci (MPa), com o αE do agregado (8.2.8).</summary>
    public static double Eci(double fck, double alfaE) =>
        fck <= 50 ? alfaE * 5600 * Math.Sqrt(fck) : 21500 * alfaE * Math.Pow(fck / 10 + 1.25, 1.0 / 3);

    /// <summary>Módulo secante Ecs = αi·Eci, αi = 0,8 + 0,2·fck/80 ≤ 1 (MPa).</summary>
    public static double Ecs(double fck, double eci) => Math.Min(1, 0.8 + 0.2 * fck / 80) * eci;

    /// <summary>
    /// Momento de fissuração Mr = α·fct·Ic/yt (17.3.1), α = 1,5 na retangular, 1,2 no T e 1,3 no I e no T invertido. Sai na unidade de
    /// fct·Ic/yt (kN·cm com fct em kN/cm²).
    /// </summary>
    public static double MomentoFissuracao(double alfa, double fct, double ic, double yt) => alfa * fct * ic / yt;

    /// <summary>Inércia equivalente de Branson: Ie = (Mr/Ma)³·Ic + [1 − (Mr/Ma)³]·III ≤ Ic (17.3.2.1.1).</summary>
    public static double Branson(double mr, double ma, double ic, double i2)
    {
        double rel = ma > 0 ? Math.Min(1, Math.Pow(mr / ma, 3)) : 1;
        return Math.Min(ic, rel * ic + (1 - rel) * i2);
    }

    /// <summary>Coeficiente ξ da fluência em função do tempo em meses (17.3.2.1.2).</summary>
    public static double Xi(double meses) => meses > 70 ? 2 : 0.68 * Math.Pow(0.996, meses) * Math.Pow(meses, 0.32);

    /// <summary>Fator da flecha diferida: αf = Δξ/(1 + 50·ρ'), com Δξ = ξ(∞) − ξ(t0) e ρ' a taxa da armadura comprimida.</summary>
    public static double AlfaF(double idadeCarregamentoMeses, double rhoLinha) => (2 - Xi(idadeCarregamentoMeses)) / (1 + 50 * rhoLinha);

    /// <summary>Contraflecha (cm, de meio em meio centímetro) que traz a flecha total para o limite, sem passar do teto dela (13.3).</summary>
    public static double Contraflecha(double flechaTotal, double limite, double tetoContraflecha) =>
        Math.Ceiling(Math.Min(tetoContraflecha, flechaTotal - limite + 0.1) * 2) / 2;

    /// <summary>
    /// Flecha (para baixo +) pela integração dupla da curvatura kap (1/cm) nas estações x (cm), corrigida para zero nos apoios ia e ib.
    /// </summary>
    public static double[] PorCurvatura(double[] x, double[] kap, int ia, int ib)
    {
        int n = x.Length;
        var th = new double[n]; var a = new double[n];
        for (int i = 1; i < n; i++) { double dx = x[i] - x[i - 1]; th[i] = th[i - 1] - 0.5 * (kap[i] + kap[i - 1]) * dx; a[i] = a[i - 1] + 0.5 * (th[i] + th[i - 1]) * dx; }
        double a1 = a[ia], a2 = a[ib], x1 = x[ia], x2 = x[ib];
        for (int i = 0; i < n; i++) a[i] -= a1 + (a2 - a1) * (x[i] - x1) / (x2 - x1);
        return a;
    }
}
