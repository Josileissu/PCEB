using System;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>
/// Tabelas e leis de material da protensão (NBR 6118:2023), portadas do motor de referência em JavaScript (fora do Git):
/// Tabela 8.1 (φ e εcs), Tabela 8.3 (ψ1000 das cordoalhas), módulos, fctm e a lei parábola-retângulo do concreto.
/// As tensões dos materiais entram em MPa e saem na unidade pedida (o cálculo usa kN/cm² = 10 MPa).
/// </summary>
public static class TabelasProtensao
{
    // NBR 6118:2023 — Tabela 8.1: φ(t∞,t0) e |εcs(t∞,t0)| (‰). Linhas: U = 40, 55, 75, 90 %; em cada uma, t0 = 5, 30, 60 dias;
    // em cada t0, a espessura fictícia 20 e 60 cm.
    private static readonly double[] TabU = { 40, 55, 75, 90 }, TabH = { 20, 60 }, TabT0 = { 5, 30, 60 };
    private static readonly double[][][] Phi =
    {
        new[] { new[] { 4.6, 3.8 }, new[] { 3.4, 3.0 }, new[] { 2.9, 2.7 } },
        new[] { new[] { 3.9, 3.3 }, new[] { 2.9, 2.6 }, new[] { 2.5, 2.3 } },
        new[] { new[] { 2.8, 2.4 }, new[] { 2.2, 2.0 }, new[] { 1.9, 1.8 } },
        new[] { new[] { 2.0, 1.9 }, new[] { 1.6, 1.5 }, new[] { 1.4, 1.4 } },
    };
    private static readonly double[][][] PhiAltaResistencia =
    {
        new[] { new[] { 2.7, 2.4 }, new[] { 2.0, 1.8 }, new[] { 1.7, 1.6 } },
        new[] { new[] { 2.4, 2.1 }, new[] { 1.7, 1.6 }, new[] { 1.5, 1.4 } },
        new[] { new[] { 1.9, 1.8 }, new[] { 1.4, 1.3 }, new[] { 1.2, 1.2 } },
        new[] { new[] { 1.6, 1.5 }, new[] { 1.1, 1.1 }, new[] { 1.0, 1.0 } },
    };
    private static readonly double[][][] Ecs =
    {
        new[] { new[] { 0.53, 0.47 }, new[] { 0.44, 0.45 }, new[] { 0.39, 0.43 } },
        new[] { new[] { 0.48, 0.43 }, new[] { 0.41, 0.41 }, new[] { 0.36, 0.40 } },
        new[] { new[] { 0.36, 0.32 }, new[] { 0.33, 0.31 }, new[] { 0.30, 0.31 } },
        new[] { new[] { 0.18, 0.15 }, new[] { 0.17, 0.15 }, new[] { 0.17, 0.15 } },
    };

    /// <summary>Interpolação linear com os extremos constantes (como no motor de referência).</summary>
    public static double Interpolar(double[] xs, double[] ys, double x)
    {
        if (x <= xs[0]) return ys[0];
        if (x >= xs[xs.Length - 1]) return ys[ys.Length - 1];
        for (int i = 1; i < xs.Length; i++)
            if (x <= xs[i]) return ys[i - 1] + (x - xs[i - 1]) / (xs[i] - xs[i - 1]) * (ys[i] - ys[i - 1]);
        return ys[ys.Length - 1];
    }

    private static double Tabela(double[][][] t, double u, double hcm, double t0)
    {
        var porU = new double[TabU.Length];
        for (int k = 0; k < TabU.Length; k++)
        {
            var porT = new double[TabT0.Length];
            for (int j = 0; j < TabT0.Length; j++) porT[j] = Interpolar(TabH, t[k][j], hcm);
            porU[k] = Interpolar(TabT0, porT, t0);
        }
        return Interpolar(TabU, porU, u);
    }

    /// <summary>Coeficiente de fluência φ(t∞,t0) da Tabela 8.1 (C20 a C45 e C50 a C90, interpolado entre 45 e 50 MPa).</summary>
    public static double CoeficienteFluencia(double umidade, double espessuraFicticiaCm, double t0Dias, double fck)
    {
        double a = Tabela(Phi, umidade, espessuraFicticiaCm, t0Dias), b = Tabela(PhiAltaResistencia, umidade, espessuraFicticiaCm, t0Dias);
        if (fck <= 45) return a;
        if (fck >= 50) return b;
        return a + (b - a) * (fck - 45) / 5;
    }

    /// <summary>Retração |εcs(t∞,t0)| da Tabela 8.1 (‰).</summary>
    public static double RetracaoPorMil(double umidade, double espessuraFicticiaCm, double t0Dias) => Tabela(Ecs, umidade, espessuraFicticiaCm, t0Dias);

    /// <summary>ψ1000 (%) das cordoalhas, Tabela 8.3 (relaxação normal RN ou baixa RB), pela razão σ/fptk; acima de 0,8, extrapolado.</summary>
    public static double Psi1000(double razao, bool relaxacaoBaixa)
    {
        double[] r = { 0.5, 0.6, 0.7, 0.8 };
        double[] v = relaxacaoBaixa ? new[] { 0, 1.3, 2.5, 3.5 } : new[] { 0, 3.5, 7.0, 12.0 };
        if (razao <= 0.5) return 0;
        if (razao >= 0.8) return v[3] + (razao - 0.8) / 0.1 * (v[3] - v[2]);
        return Interpolar(r, v, razao);
    }

    /// <summary>Módulo tangente inicial Eci (MPa, 8.2.8).</summary>
    public static double Eci(double fck, double alfaE) =>
        fck <= 50 ? alfaE * 5600 * Math.Sqrt(fck) : 21500 * alfaE * Math.Pow(fck / 10 + 1.25, 1.0 / 3);

    /// <summary>αi = 0,8 + 0,2·fck/80 ≤ 1 (8.2.8): Ecs = αi·Eci.</summary>
    public static double AlfaI(double fck) => Math.Min(1, 0.8 + 0.2 * fck / 80);

    /// <summary>Eci(t) na data da protensão (12.3.3, expoente 0,5 até C45 e 0,3 a partir de C50; razão limitada a 1,5).</summary>
    public static double EciJ(double eci, double fckj, double fck) =>
        eci * Math.Pow(Math.Min(fckj / fck, 1.5), fck <= 45 ? 0.5 : fck >= 50 ? 0.3 : 0.5 - 0.2 * (fck - 45) / 5);

    /// <summary>fctm (MPa, 8.2.5) — o do núcleo.</summary>
    public static double Fctm(double fck) => TabelasNbr.Fctm(fck);
}

/// <summary>Lei parábola-retângulo do concreto (NBR 6118, 8.2.10.1), tensão de compressão positiva na unidade de <see cref="Fcd"/>.</summary>
public sealed class LeiConcreto
{
    public double Fcd { get; }
    public double Ec2 { get; }
    public double Ecu { get; }
    public double N { get; }

    /// <param name="fck">MPa.</param>
    /// <param name="gamaC">γc.</param>
    /// <param name="escala">Conversão de MPa para a unidade do cálculo (0,1 = kN/cm²).</param>
    public LeiConcreto(double fck, double gamaC, double escala = 0.1)
    {
        Fcd = fck / gamaC * escala;
        if (fck <= 50) { Ec2 = 0.002; Ecu = 0.0035; N = 2; }
        else
        {
            Ec2 = (2 + 0.085 * Math.Pow(fck - 50, 0.53)) / 1000;
            Ecu = (2.6 + 35 * Math.Pow((90 - fck) / 100, 4)) / 1000;
            N = 1.4 + 23.4 * Math.Pow((90 - fck) / 100, 4);
        }
    }

    public double Sigma(double e) => e <= 0 ? 0 : e < Ec2 ? 0.85 * Fcd * (1 - Math.Pow(1 - e / Ec2, N)) : 0.85 * Fcd;
}
