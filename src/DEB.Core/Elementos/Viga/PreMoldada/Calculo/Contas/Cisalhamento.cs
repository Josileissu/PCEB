using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Cisalhamento no ELU com estribos verticais, modelo I (NBR 6118, 17.4.2.2), e o que sai dele: decalagem do diagrama de momentos e
/// armadura no apoio (18.3.2.4). Só contas: kN, cm, kN/cm² (o que estiver em MPa vem dito).
/// </summary>
public static class Cisalhamento
{
    /// <summary>αv2 = 1 − fck/250 (fck em MPa).</summary>
    public static double Alfav2(double fck) => 1 - fck / 250;

    /// <summary>Compressão das bielas: VRd2 = 0,27·αv2·fcd·bw·d (kN).</summary>
    public static double VRd2(double alfav2, double fcd, double bw, double d) => 0.27 * alfav2 * fcd * bw * d;

    /// <summary>Parcela do concreto na flexão simples: Vc = Vc0 = 0,6·fctd·bw·d (kN; 17.4.2.2 b).</summary>
    public static double Vc0(double fctd, double bw, double d) => 0.6 * fctd * bw * d;

    /// <summary>Taxa mínima de estribos: ρsw,mín = 0,2·fctm/fywk (17.4.1.1.1), com fctm em kN/cm² e fywk em MPa.</summary>
    public static double TaxaMinima(double fctm, double fywk) => 0.2 * fctm * 10 / fywk;

    /// <summary>Estribos pelo cortante: Asw/s = (Vd − Vc)/(0,9·d·fywd), em cm²/cm (zero se o concreto resiste sozinho).</summary>
    public static double AswPorCortante(double vd, double vc, double d, double fywd) => Math.Max(0, vd - vc) / (0.9 * d * fywd);

    /// <summary>Vd &gt; 0,67·VRd2: vale o espaçamento máximo mais apertado (18.3.3.2).</summary>
    public static bool EspacamentoRigoroso(double vd, double vrd2) => vd > 0.67 * vrd2;

    /// <summary>Espaçamento máximo dos estribos (18.3.3.2): 0,6·d ≤ 30 cm; com Vd &gt; 0,67·VRd2, 0,3·d ≤ 20 cm.</summary>
    public static double EspacamentoMaximo(double vd, double vrd2, double d) =>
        EspacamentoRigoroso(vd, vrd2) ? Math.Min(0.3 * d, 20) : Math.Min(0.6 * d, 30);

    /// <summary>Cortante resistente com os estribos: VRd3 = Vc + (Asw/s)·0,9·d·fywd (kN), com Asw/s em cm²/cm.</summary>
    public static double VRd3(double vc, double aswPorCm, double d, double fywd) => vc + aswPorCm * 0.9 * d * fywd;

    /// <summary>Decalagem do diagrama de momentos: aℓ = d·Vd/(2·(Vd − Vc)), entre 0,5·d e d (17.4.2.2 c); d se Vd ≤ Vc.</summary>
    public static double Decalagem(double vd, double vc, double d) =>
        vd > vc + 1e-9 ? Math.Min(d, Math.Max(0.5 * d, d * vd / (2 * (vd - vc)))) : d;

    /// <summary>Armadura que chega ao apoio: As ≥ (aℓ/d)·Vd/fyd (cm²; 18.3.2.4).</summary>
    public static double AsNoApoio(double al, double d, double vd, double fyd) => al / d * vd / fyd;

    /// <summary>
    /// Vc na flexo-compressão e na peça protendida (17.4.2.2 b): Vc = Vc0·(1 + M0/MSd,máx) ≤ 2·Vc0, com M0 o momento que anula a
    /// compressão da borda tracionada por MSd,máx.
    /// </summary>
    public static double VcComProtensao(double vc0, double m0, double msdMax) => Math.Min(2 * vc0, vc0 * (1 + m0 / Math.Max(msdMax, 1e-4)));
}
