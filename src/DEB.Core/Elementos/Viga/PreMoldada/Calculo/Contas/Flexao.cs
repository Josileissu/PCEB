using System;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Flexão de seção retangular no ELU (NBR 6118, 17.2.2: diagrama retangular): simples até o x/d limite (14.6.4.3) e, além dele, com
/// armadura dupla. As seções T, I, L e poligonais integram o bloco comprimido em <see cref="ConcretoArmadoSecao"/>, com este material.
/// </summary>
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

    /// <summary>Armadura mínima de flexão: ρmín·Ac (cm²; Tabela 17.3), com fck em MPa.</summary>
    public static double AsMinima(double fck, double ac) => TabelasNbr.RhoMinVigaPct(fck) / 100 * ac;

    /// <summary>Armadura máxima: 4 % da área de concreto (17.3.5.2.4).</summary>
    public static double AsMaxima(double ac) => 0.04 * ac;

    /// <summary>Armadura para o momento <paramref name="md"/> (kN·cm): As tracionada, As' comprimida (cm²) e a linha neutra.</summary>
    public (double As, double AsCompr, double X, double XsobreD) Armadura(double md, double b, double d, double dLinha)
    {
        if (md <= 0 || d <= 0) return (0, 0, 0, 0);
        return md <= MomentoLimite(b, d) ? Simples(md, b, d) : Dupla(md, b, d, dLinha);
    }

    /// <summary>Maior momento (kN·cm) que a seção leva só com a armadura tracionada: a linha neutra no x/d limite.</summary>
    public double MomentoLimite(double b, double d)
    {
        double xl = XdLim * d;
        return AlfaC * Fcd * b * Lambda * xl * (d - Lambda * xl / 2);
    }

    /// <summary>Linha neutra da flexão simples: x = (d/λ)·[1 − √(1 − 2·Md/(αc·fcd·b·d²))] (cm).</summary>
    public double LinhaNeutra(double md, double b, double d) => d / Lambda * (1 - Math.Sqrt(Math.Max(0, 1 - 2 * md / (AlfaC * Fcd * b * d * d))));

    /// <summary>Flexão simples (armadura simples): As = Md/(fyd·(d − λx/2)).</summary>
    public (double As, double AsCompr, double X, double XsobreD) Simples(double md, double b, double d)
    {
        double x = LinhaNeutra(md, b, d);
        return (md / (Fyd * (d - Lambda * x / 2)), 0, x, x / d);
    }

    /// <summary>
    /// Armadura dupla: a linha neutra fica no limite, a seção leva o momento limite e o que sobra vai ao binário das armaduras —
    /// As' = (Md − Mlim)/(fyd·(d − d')), somada também à tracionada.
    /// </summary>
    public (double As, double AsCompr, double X, double XsobreD) Dupla(double md, double b, double d, double dLinha)
    {
        double xl = XdLim * d, mlim = MomentoLimite(b, d);
        double asl = (md - mlim) / (Fyd * Math.Max(1, d - dLinha));
        return (mlim / (Fyd * (d - Lambda * xl / 2)) + asl, asl, xl, XdLim);
    }

    /// <summary>Momento resistente (kN·cm) só com a armadura tracionada As, a linha neutra limitada ao x/d de ductilidade.</summary>
    public double MRd(double As, double b, double d) => EstadoResistente(As, b, d).MRd;

    /// <summary>
    /// O estado último do <see cref="MRd"/> (as mesmas contas; D74, campos de tensões): linha neutra x, profundidade do bloco λx, área dele
    /// (b·λx), distância do centroide à borda (λx/2), força no bloco Rcc = mín(As·fyd; αc·fcd·b·λx), braço z = d − λx/2, MRd = Rcc·z e a
    /// tensão do bloco αc·fcd (kN, cm, kN/cm²).
    /// </summary>
    public EstadoUltimoFlexao EstadoResistente(double As, double b, double d)
    {
        double x = Math.Min(As * Fyd / (AlfaC * Fcd * b * Lambda), XdLim * d);
        double rcc = Math.Min(As * Fyd, AlfaC * Fcd * b * Lambda * x), z = d - Lambda * x / 2;
        return new EstadoUltimoFlexao { X = x, Bloco = Lambda * x, ABloco = b * Lambda * x, T = Lambda * x / 2, Rcc = rcc, Z = z, MRd = rcc * z, TensaoBloco = AlfaC * Fcd };
    }
}

/// <summary>
/// Estado último de flexão de uma seção de concreto armado com a armadura tracionada As (D74): o que dá o MRd — linha neutra X, profundidade
/// do bloco comprimido (λx), área dele, distância do centroide do bloco à borda comprimida (T), força no bloco Rcc (= a do tirante), braço Z,
/// MRd = Rcc·Z e a tensão do bloco (αc·fcd, × 0,9 quando a largura diminui para a borda). kN, cm, kN/cm², kN·cm.
/// </summary>
public sealed class EstadoUltimoFlexao
{
    public double X, Bloco, ABloco, T, Rcc, Z, MRd, TensaoBloco;
}
