using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DEB.Core.Motor;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Correções da análise crítica do cálculo da viga pré-moldada (D73, 03/12/2026): uma regra só para os estribos (K6 × KP27), ancoragem no
/// apoio com dente e cordoalhas (K8, K16 × KP31), tolerância única das verificações, aviso do peso da laje antes da capa, Vc com o MSd
/// máximo do semitramo e dicas por fibra.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class VigaAnaliseCriticaTests
{
    private static ValoresTemplate Protendida(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "30"; v["H"] = "70"; v["L"] = "1000"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40"; v["FcjSaque"] = "25";
        v["Protendida"] = "Sim"; v["Cordoalhas"] = "1|4|12.7|0|0|14;2|2|12.7|100|100|14"; v["LiberacaoGradual"] = "Sim"; v["ClasseAgressividade"] = "II";
        ajustar?.Invoke(v);
        return v;
    }

    /// <summary>Números de um texto em pt-BR ("4,21") na ordem.</summary>
    private static double[] Numeros(string s) =>
        Regex.Matches(s, @"-?\d+(?:,\d+)?").Cast<Match>().Select(m => double.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture)).ToArray();

    // ------------------------------------------------------------------ item 1: estribos, uma regra só

    [Fact]
    public void Estribos_RegraUnica_MinimoNoTotal()
    {
        // os números do exemplo da análise crítica: mínimo 4,21, cortante 0, torção 2 × 1,90, suspensão 2,19 → 6,40 (e não 10,20)
        Assert.Equal(6.40, Cisalhamento.EstribosNecessarios(4.21, 0, 3.80, 2.19), 6);
        Assert.Equal(4.21 + 2.19, Cisalhamento.EstribosNecessarios(4.21, 1.0, 2.0, 2.19), 6);
        Assert.Equal(7.0, Cisalhamento.EstribosNecessarios(4.21, 3.0, 4.0, 0), 6);
    }

    [Fact]
    public void KP27_MesmaRegraDoK6_ComOsRamosDaZona()
    {
        // protendida com aba de um lado (torção de equilíbrio e suspensão) e 4 ramos nas pontas
        var v = Protendida(x =>
        {
            x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "20"; x["AbaAltura"] = "20";
            x[TemplateVigaPreMoldada.ParRamosPonta] = "4"; x[TemplateVigaPreMoldada.ParRamosVao] = "2";
        });
        var r = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 8, GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 });
        var kp27 = r.Verificacoes.Single(q => q.Codigo == "KP27");
        // "≥ nec cm²/m = máx(mínimo A; cortante B + torção n·A90 C) + suspensão D": nec = máx(A; B + C) + D (não A + C + D)
        var lim = Numeros(kp27.Limite);
        Assert.Contains("máx(mínimo", kp27.Limite);
        Assert.Contains("torção", kp27.Limite);
        Assert.Contains("suspensão", kp27.Limite);
        double nec = lim[0], a = lim[1], b = lim[2], n = lim[3], c = lim[5], d = lim[6];
        Assert.Equal(Math.Max(a, b + c) + d, nec, 1);
        // os ramos da zona: na ponta, os 4 da proposta (antes eram sempre 2)
        var x0 = Numeros(kp27.Valor)[1];
        bool naPonta = x0 <= r.XZonaE || x0 >= r.XZonaD;
        Assert.Contains($"{(naPonta ? 4 : 2)} ramos", kp27.Valor);
        Assert.Equal(naPonta ? 4 : 2, n);
    }
}
