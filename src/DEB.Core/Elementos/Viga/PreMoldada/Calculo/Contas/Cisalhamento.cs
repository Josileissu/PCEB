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

    /// <summary>
    /// Largura da alma para a armadura transversal mínima (17.4.1.1.1: "bw é a largura média da alma, medida ao longo da altura útil da
    /// seção") — a função ÚNICA da viga armada (K6, K15) e da protendida (KP27), decisão do engenheiro de 03/12/2026 ("a largura média").
    /// Média de b(z) entre <paramref name="zBase"/> (a armadura tracionada) e <paramref name="zTopo"/> (o topo da peça), cm do fundo, com as
    /// mesas de fora (largura &gt; 1,5·<paramref name="bMin"/>, a menor largura da alma); sem alma medida, <paramref name="bMin"/>.
    /// </summary>
    public static double LarguraMediaDaAlma(Func<double, double> largura, double zBase, double zTopo, double bMin)
    {
        double soma = 0; int n = 0;
        for (int q = 0; q < 40; q++)
        {
            double w = largura(zBase + (zTopo - zBase) * (q + 0.5) / 40);
            if (w > 0 && w <= 1.5 * bMin) { soma += w; n++; }
        }
        return n > 0 ? soma / n : bMin;
    }

    /// <summary>Estribos pelo cortante: Asw/s = (Vd − Vc)/(0,9·d·fywd), em cm²/cm (zero se o concreto resiste sozinho).</summary>
    public static double AswPorCortante(double vd, double vc, double d, double fywd) => Math.Max(0, vd - vc) / (0.9 * d * fywd);

    /// <summary>
    /// Estribos necessários (cm²/cm) com cortante, torção e suspensão — a regra ÚNICA da viga armada (K6, K15) e da protendida (KP27)
    /// (D73, 03/12/2026): Asw/s = máx(ρsw,mín·bw; Asw,V/s + n·A90/s) + suspensão. A armadura transversal de cortante + torção é a soma das
    /// calculadas separadamente (NBR 6118:2023, 17.7.2.3, o mesmo número e texto da edição de 2014: "A armadura transversal pode ser
    /// calculada pela soma das armaduras calculadas separadamente para VSd e TSd"; o 17.7.2.2 é a compressão das bielas) e o mínimo de 17.4.1.1.1 ("todos os elementos lineares submetidos
    /// a força cortante devem conter armadura transversal mínima… ρsw = Asw/(bw·s·sen α) ≥ 0,2·fctm/fywk") vale para a armadura
    /// transversal TOTAL (leitura usual; o mínimo não se soma à torção). A suspensão da carga indireta (18.3.6) é outra função dos
    /// estribos e entra por fora do mínimo.
    /// </summary>
    public static double EstribosNecessarios(double minimo, double cortante, double torcao, double suspensao) =>
        Math.Max(minimo, cortante + torcao) + suspensao;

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
    public static double AsNoApoio(double al, double d, double vd, double fyd) => AsNoApoio(ForcaNoApoio(al, d, vd), 0, fyd);

    /// <summary>Força a ancorar no apoio: Rst = (aℓ/d)·Vd (kN; 18.3.2.4 b).</summary>
    public static double ForcaNoApoio(double al, double d, double vd) => al / d * vd;

    /// <summary>
    /// Armadura passiva que falta no apoio (cm²) com a força <paramref name="fp"/> (kN) já ancorada pelas cordoalhas aderentes até o eixo do
    /// apoio: máx(0; Rst − Fp)/fyd — a conta única da K8/K16 e da KP31 (D73; NBR 6118, 18.3.2.4 b e 9.4.5).
    /// </summary>
    public static double AsNoApoio(double rst, double fp, double fyd) => Math.Max(0, rst - fp) / fyd;

    /// <summary>
    /// Vc na flexo-compressão e na peça protendida (17.4.2.2 b): Vc = Vc0·(1 + M0/MSd,máx) ≤ 2·Vc0, com M0 o momento que anula a
    /// compressão da borda tracionada por MSd,máx.
    /// </summary>
    public static double VcComProtensao(double vc0, double m0, double msdMax) => Math.Min(2 * vc0, vc0 * (1 + m0 / Math.Max(msdMax, 1e-4)));
}
