using System;
using DEB.Core.Documentacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Arranjo proposto para a armadura inferior: bitola e barras na 1ª e na 2ª camada.</summary>
public sealed class ArranjoInferior
{
    public double Bitola { get; set; }
    public int N1 { get; set; }
    public int N2 { get; set; }
    public int N => N1 + N2;
    public double Area => AreaInformada ?? N * Math.PI * Bitola * Bitola / 400;
    /// <summary>Altura útil (cm) do arranjo: até o centro de gravidade das barras.</summary>
    public double D { get; set; }
    public string Texto => TextoInformado ?? (N2 > 0 ? $"{N1} + {N2} ø{Fmt.Virgula(Bitola, "0.#")} (2 camadas)" : $"{N1} ø{Fmt.Virgula(Bitola, "0.#")}");
    /// <summary>
    /// Armadura informada (D84): a área (cm²) e o texto das linhas digitadas, que podem misturar bitolas — <see cref="Bitola"/> é então a
    /// maior delas. Null = arranjo proposto (N barras de uma bitola). Internos: a regressão do cálculo lista as propriedades públicas.
    /// </summary>
    internal double? AreaInformada { get; set; }
    internal string TextoInformado { get; set; }
    internal bool Informada => AreaInformada.HasValue;
}
