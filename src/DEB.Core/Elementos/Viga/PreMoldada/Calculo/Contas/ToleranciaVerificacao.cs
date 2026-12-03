using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// A tolerância ÚNICA das verificações da viga, K (concreto armado) e KP (protensão) — D73, 03/12/2026: antes cada uma tinha a sua (+0,05 MPa,
/// −0,01 cm², 1e−9, 1e−6, estrita…) e saía "3,48 MPa ≤ 3,48 MPa → NÃO ATENDE". Regra: o valor atende se não passar do limite por mais de
/// <see cref="Relativa"/> (0,1 %) do próprio limite; com limite zero (descompressão, ELS-D), 0,1 % da escala dada (a resistência à tração
/// na flexão). Os textos das verificações no limite saem com as casas que decidem (<see cref="Textos"/>).
/// </summary>
public static class ToleranciaVerificacao
{
    /// <summary>Folga relativa aceita sobre o limite (0,1 %).</summary>
    public const double Relativa = 0.001;

    /// <summary>A folga absoluta no limite: 0,1 % de |limite|; com limite zero, 0,1 % de |escala| (sem escala, nenhuma).</summary>
    public static double Absoluta(double limite, double escala = double.NaN) =>
        Relativa * (Math.Abs(limite) > 1e-12 ? Math.Abs(limite) : double.IsNaN(escala) ? 0 : Math.Abs(escala));

    /// <summary>
    /// O valor atende ao limite: <paramref name="maximo"/> = limite superior (valor ≤ limite), senão inferior (valor ≥ limite). NaN não
    /// atende; infinito só atende do lado certo.
    /// </summary>
    public static bool Atende(double valor, double limite, bool maximo, double escala = double.NaN)
    {
        if (double.IsNaN(valor) || double.IsNaN(limite)) return false;
        double tol = double.IsInfinity(limite) ? 0 : Absoluta(limite, escala);
        return maximo ? valor <= limite + tol : valor >= limite - tol;
    }

    /// <summary>Passa do limite superior (≤): não atende.</summary>
    public static bool Excede(double valor, double limite, double escala = double.NaN) => !Atende(valor, limite, true, escala);

    /// <summary>Fica abaixo do limite inferior (≥): não atende.</summary>
    public static bool Falta(double valor, double limite, double escala = double.NaN) => !Atende(valor, limite, false, escala);

    /// <summary>
    /// O valor e o limite em texto (pt-BR) no formato <paramref name="fmt"/>; se saírem iguais e não forem iguais de fato, com mais casas
    /// (até 4 a mais), até que a diferença apareça — "3,4851 ≤ 3,48" em vez de "3,48 ≤ 3,48".
    /// </summary>
    public static (string Valor, string Limite) Textos(double valor, double limite, string fmt = "0.##")
    {
        string tv = Fmt.Virgula(valor, fmt), tl = Fmt.Virgula(limite, fmt);
        if (tv != tl || valor == limite || double.IsNaN(valor) || double.IsNaN(limite) || double.IsInfinity(valor) || double.IsInfinity(limite))
            return (tv, tl);
        int p = fmt.IndexOf('.'), casas = p < 0 ? 0 : fmt.Length - p - 1;
        for (int i = 1; i <= 4; i++)
        {
            string f = "0." + new string('0', casas + i);
            string a = Fmt.Virgula(valor, f), b = Fmt.Virgula(limite, f);
            if (a != b) return (a, b);
        }
        return (tv, tl);
    }
}
