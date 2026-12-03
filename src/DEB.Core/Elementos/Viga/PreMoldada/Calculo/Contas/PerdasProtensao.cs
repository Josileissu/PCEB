using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Perdas da força de protensão na pré-tração (NBR 6118, 9.6.3): encurtamento elástico na liberação e perdas progressivas pelo
/// processo simplificado. Unidades coerentes (kN, cm, kN/cm²); compressão no concreto positiva.
/// </summary>
public static class PerdasProtensao
{
    /// <summary>
    /// Encurtamento elástico (9.6.3.3.2.1) por grupo de cordoalhas: Δσg = αp·σc,g, com σc,g na altura do grupo pela força de TODOS os
    /// grupos depois das perdas deles e pelo momento do peso próprio mg — um sistema linear com uma incógnita por grupo.
    /// af = área aderente de cada grupo; sigma1 = tensão antes da liberação; e = excentricidade (abaixo do centro de gravidade = +).
    /// </summary>
    public static double[] EncurtamentoElastico(double[] af, double[] sigma1, double[] e, double a, double i, double alfaP, double mg)
    {
        int ng = af.Length;
        var mat = new double[ng, ng]; var rhs = new double[ng];
        for (int g = 0; g < ng; g++)
        {
            double soma = 0;
            for (int j = 0; j < ng; j++)
            {
                double kk = 1 / a + e[j] * e[g] / i;
                mat[g, j] = (g == j ? 1 : 0) + alfaP * af[j] * kk;
                soma += af[j] * sigma1[j] * kk;
            }
            rhs[g] = alfaP * (soma - mg * e[g] / i);
        }
        return Resolver(mat, rhs);
    }

    /// <summary>
    /// Perdas progressivas (9.6.3.4.2): retração, fluência e relaxação de um grupo com tensão inicial sigmaP0 e concreto com sigmaC na
    /// altura dele. ecs = retração (valor absoluto), phi = fluência, psi = relaxação até o tempo infinito (fração), alfaP = Ep/Eci28,
    /// eta = 1 + e²·Ac/Ic e rhoP = Ap/Ac (resultante e armadura total).
    /// </summary>
    public static (double Retracao, double Fluencia, double Relaxacao) Progressivas(double sigmaP0, double sigmaC, double ecs, double phi,
        double psi, double alfaP, double eta, double rhoP, double ep)
    {
        var (chi, den) = Termos(phi, psi, alfaP, eta, rhoP);
        return (ecs * ep / den, alfaP * sigmaC * phi / den, sigmaP0 * chi / den);
    }

    /// <summary>
    /// Termos das perdas progressivas (9.6.3.4.2): χ = −ln(1 − ψ) (ψ limitado a 0,5) e o denominador (1 + χ) + (1 + 0,5φ)·αp·η·ρp —
    /// a conta de <see cref="Progressivas"/>, exposta para a memória passo a passo (D71).
    /// </summary>
    public static (double Chi, double Den) Termos(double phi, double psi, double alfaP, double eta, double rhoP)
    {
        double chi = -Math.Log(1 - Math.Min(psi, 0.5));
        double den = (1 + chi) + (1 + 0.5 * phi) * alfaP * eta * rhoP;
        return (chi, den);
    }

    // Eliminação de Gauss com pivoteamento parcial (sistema pequeno: um por grupo de cordoalhas).
    private static double[] Resolver(double[,] a, double[] b)
    {
        int n = b.Length;
        var m = (double[,])a.Clone(); var r = (double[])b.Clone();
        for (int c = 0; c < n; c++)
        {
            int p = c; for (int i = c + 1; i < n; i++) if (Math.Abs(m[i, c]) > Math.Abs(m[p, c])) p = i;
            if (p != c) { for (int j = 0; j < n; j++) { double t = m[c, j]; m[c, j] = m[p, j]; m[p, j] = t; } double tr = r[c]; r[c] = r[p]; r[p] = tr; }
            double piv = m[c, c];
            if (Math.Abs(piv) < 1e-30) continue;
            for (int i = c + 1; i < n; i++)
            {
                double f = m[i, c] / piv; if (f == 0) continue;
                for (int j = c; j < n; j++) m[i, j] -= f * m[c, j];
                r[i] -= f * r[c];
            }
        }
        var x = new double[n];
        for (int i = n - 1; i >= 0; i--)
        {
            double s = r[i]; for (int j = i + 1; j < n; j++) s -= m[i, j] * x[j];
            x[i] = Math.Abs(m[i, i]) < 1e-30 ? 0 : s / m[i, i];
        }
        return x;
    }
}
