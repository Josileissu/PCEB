using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Bitolas compostas e feixes nas longitudinais da viga (D63, item 4, pedido do engenheiro: "2ø16 + 1ø12.5 (central), armadura em feixe
/// nos cantos com 2ø10+2ø10"). As linhas da mesma face (inferior ou de cima) e camada dividem UMA fila de posições, uniforme entre os
/// cantos; cada feixe ocupa uma posição. Arranjo simétrico: bitolas maiores nos cantos, aos pares de fora para dentro, a sobra ímpar no
/// centro. Uma linha sozinha fica como antes.
/// </summary>
public sealed partial class TemplateVigaPreMoldada
{
    private static readonly double Raiz3 = Math.Sqrt(3);

    /// <summary>Meia largura do feixe (cm): φ/2 da barra solta; φ do feixe de 2 ou 3 (duas barras lado a lado na base).</summary>
    internal static double MeiaLarguraFeixe(LinhaLongViga l) => l.Bitola / 20 * (l.Feixe >= 2 ? 2 : 1);

    /// <summary>Altura do feixe a partir da face (cm): φ; no triângulo, φ·(1 + √3/2).</summary>
    internal static double AlturaFeixe(LinhaLongViga l) => l.Bitola / 10 * (l.Feixe >= 3 ? 1 + Raiz3 / 2 : 1);

    /// <summary>
    /// Barras de um feixe com o centro da base em (<paramref name="x"/>, <paramref name="yc"/>): 2 lado a lado; 3 em triângulo, a de
    /// cima para dentro da seção (acima da base na inferior, abaixo nas de cima). As barras se tocam.
    /// </summary>
    internal static IEnumerable<(double X, double Y)> BarrasDoFeixe(LinhaLongViga l, double x, double yc)
    {
        double r = l.Bitola / 20;
        if (l.Feixe <= 1) { yield return (x, yc); yield break; }
        yield return (x - r, yc);
        yield return (x + r, yc);
        if (l.Feixe >= 3) yield return (x, yc + (l.Inferior ? 1 : -1) * r * Raiz3);
    }

    /// <summary>
    /// Ordem das posições da fila (da esquerda para a direita) das linhas que a dividem: bitola decrescente — o feixe pelo φn, para ir
    /// aos cantos como no pedido do engenheiro (empate: a ordem da tabela) —, aos pares de fora para dentro; a sobra ímpar vai para o centro. Mais de uma sobra ímpar não fecha simétrico: as sobras
    /// ficam no meio, das maiores para as menores, e <paramref name="simetrico"/> = falso.
    /// </summary>
    public static List<LinhaLongViga> ArranjoSimetrico(IReadOnlyList<LinhaLongViga> linhas, out bool simetrico)
    {
        var itens = linhas.GroupBy(o => o.Linha).Select(g => g.First()).OrderByDescending(o => o.DiametroEquivalente).ToList();   // OrderBy é estável
        int n = itens.Sum(o => o.Posicoes);
        var r = new LinhaLongViga[n];
        int lo = 0, hi = n - 1;
        var sobras = new List<LinhaLongViga>();
        foreach (var it in itens)
        {
            for (int k = 0; k < it.Posicoes / 2; k++) { r[lo++] = it; r[hi--] = it; }
            if (it.Posicoes % 2 == 1) sobras.Add(it);
        }
        simetrico = sobras.Count <= 1;
        foreach (var it in sobras) r[lo++] = it;
        return r.ToList();
    }

    /// <summary>
    /// Centros dos feixes da linha <paramref name="l"/> na fila (x, cm). Sem negativas, a fila é uniforme entre os cantos (a meia largura
    /// de quem fica em cada canto). Nas de cima com negativas (D51): as outras nos cantos e as negativas entre elas — as negativas de
    /// cada ponta ocupam os mesmos lugares; só negativas na 2ª camada = cada linha sozinha, como antes.
    /// </summary>
    internal static List<double> CentrosNaFila(LinhaLongViga l, double b, double cobL, double t, IReadOnlyList<LinhaLongViga> fila)
    {
        IEnumerable<double> Dividir(double a, double z, int n) => n == 1 ? new[] { (a + z) / 2 } : Enumerable.Range(0, n).Select(i => a + i * (z - a) / (n - 1));
        var neg = fila.Where(o => o.Funcao == FNegativa).ToList();
        var outros = fila.Where(o => o.Funcao != FNegativa).ToList();
        if (!l.Inferior && neg.Count > 0 && (l.Camada == 1 || outros.Count > 0))
        {
            var arr = ArranjoSimetrico(outros, out _);
            int nSup = arr.Count, nNeg = neg.Max(o => o.Posicoes);
            // a fila pela meia largura da própria linha nas negativas e pela do canto nas outras (o que já se fazia com uma só bitola)
            double m = l.Funcao == FNegativa || arr.Count == 0 ? MeiaLarguraFeixe(l) : MeiaLarguraFeixe(arr[0]);
            var grade = Dividir(cobL + t + m, b - cobL - t - m, Math.Max(1, nSup + nNeg)).ToList();
            int ladoE = (nSup + 1) / 2;
            var cantos = grade.Take(ladoE).Concat(grade.Skip(ladoE + nNeg)).ToList();
            var meio = grade.Skip(ladoE).Take(nNeg).ToList();
            if (l.Funcao == FNegativa) return meio.Take(l.Posicoes).ToList();
            return Enumerable.Range(0, nSup).Where(k => arr[k].Linha == l.Linha).Select(k => cantos[k]).ToList();
        }
        if (l.Funcao == FNegativa)
        {
            double m = MeiaLarguraFeixe(l);
            return Dividir(cobL + t + m, b - cobL - t - m, l.Posicoes).ToList();
        }
        var ord = ArranjoSimetrico(outros, out _);
        if (ord.Count == 0) return new List<double>();
        var g = Dividir(cobL + t + MeiaLarguraFeixe(ord[0]), b - cobL - t - MeiaLarguraFeixe(ord[ord.Count - 1]), ord.Count).ToList();
        return Enumerable.Range(0, ord.Count).Where(k => ord[k].Linha == l.Linha).Select(k => g[k]).ToList();
    }

    /// <summary>Aviso das filas compostas que não fecham simétricas (mais de uma linha com sobra ímpar de posições).</summary>
    internal static void AvisarComposicao(IReadOnlyList<LinhaLongViga> linhas, List<string> avisos)
    {
        foreach (var g in linhas.Where(o => !o.Pele && o.Funcao != FNegativa).GroupBy(o => (o.Inferior, o.Camada)))
        {
            if (g.Select(o => o.Linha).Distinct().Count() < 2) continue;
            var arr = ArranjoSimetrico(g.ToList(), out bool sim);
            if (sim) continue;
            string face = g.Key.Inferior ? "inferior" : "de cima";
            avisos.Add($"Longitudinais {face}, {g.Key.Camada}ª camada: arranjo não simétrico ({string.Join(", ", arr.Select(o => "ø" + Num(o.Bitola, "0.#")))}) — conferir.");
        }
    }

    /// <summary>
    /// y (cm do fundo) do centro de gravidade das barras inferiores da 1ª camada pelas posições reais (D63, item 4: bitolas compostas e
    /// feixes); null sem inferior. Sem 1ª camada, todas as inferiores.
    /// </summary>
    public static double? CgInferior(IReadOnlyList<LinhaLongViga> longs, double hSec, double cobF, double cobT, double cobL, double phiT)
    {
        var inf = longs.Where(o => o.Inferior).GroupBy(o => o.Linha).Select(g => g.First()).ToList();
        if (inf.Count == 0) return null;
        if (inf.Any(o => o.Camada == 1)) inf = inf.Where(o => o.Camada == 1).ToList();
        double soma = 0, area = 0;
        foreach (var l in inf)
            foreach (var p in PontosNaSecao(l, 100, hSec, cobF, cobT, cobL, phiT, longs))
            {
                double a = l.Bitola * l.Bitola;   // a constante π/400 sai na divisão
                soma += a * p.Y; area += a;
            }
        return area > 0 ? soma / area : (double?)null;
    }
}
