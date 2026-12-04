using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>As cargas da ponte rolante no pilar (características, kN), com o impacto vertical já incluído nas reações.</summary>
public sealed class CargasPonte
{
    /// <summary>Reação vertical no pilar com o carro do lado deste pilar (máxima) e do outro lado (mínima concomitante), com o impacto.</summary>
    public double RMax { get; set; }
    public double RMin { get; set; }
    /// <summary>Frenagem transversal (do carro) e longitudinal (da ponte) que chegam a este pilar.</summary>
    public double HT { get; set; }
    public double HL { get; set; }
    /// <summary>Cargas das rodas (kN por roda, sem impacto) e o fator da linha de influência do pilar (soma das ordenadas).</summary>
    public double PMaxRoda { get; set; }
    public double PMinRoda { get; set; }
    public double K { get; set; }
    /// <summary>Direção (x/y) e sinal da face da viga de rolamento; a transversal anda na direção da face, a longitudinal na outra.</summary>
    public char DirT { get; set; }
    public int Sinal { get; set; }
    public char DirL => DirT == 'x' ? 'y' : 'x';
    public List<string> Memoria { get; } = new List<string>();
}

/// <summary>Uma situação da ponte nas combinações: reação máxima ou mínima, e a frenagem que a acompanha (sinal).</summary>
public sealed class SituacaoPonte
{
    public bool Max { get; set; }
    public int SinalT { get; set; }
    public int SinalL { get; set; }
    public string Nome => (Max ? "Rmáx" : "Rmín") + (SinalT != 0 ? $" HT{(SinalT > 0 ? "+" : "−")}" : "") + (SinalL != 0 ? $" HL{(SinalL > 0 ? "+" : "−")}" : "");
}

/// <summary>
/// D75, ponte rolante (04/12/2026; requisito 11.2 e decisão 12.3: "calculada por padrão, ou reações do fabricante"). Uma ponte por pilar,
/// a viga de rolamento numa face (1 = −x … 4 = +y), com a excentricidade do trilho em relação ao eixo do pilar.
/// Cargas pela NBR 8800 anexo B [CONFERIR]: rodas com o carro na aproximação mínima do gancho; impacto vertical (25 % cabine ou controle
/// remoto, 10 % botoeira — editável); transversal = maior de 10 % (Q + carro), 5 % (Q + ponte + carro) e 15 % Q, metade para cada trilho;
/// longitudinal = 10 % das cargas máximas das rodas de um trilho. A viga de rolamento é biapoiada nos pilares (vão = distância entre
/// pilares): a reação no pilar é a linha de influência com as rodas na pior posição. A longitudinal vai toda para o pilar (sem
/// contraventamento longitudinal; critério adotado, a favor da segurança) — desligável.
/// </summary>
public static class PonteRolanteJanela
{
    public const string Nenhuma = "Nenhuma", Calculada = "Calculada", Fabricante = "Fabricante";

    public static bool Ativa(DadosPilarJanela d) => d.Ponte == Calculada || d.Ponte == Fabricante;

    /// <summary>Soma das ordenadas da linha de influência da reação no apoio entre dois vãos biapoiados iguais, com n rodas a "a" cm, na pior posição.</summary>
    public static double FatorInfluencia(int n, double a, double vao)
    {
        n = Math.Max(1, n);
        double melhor = 0;
        for (int j = 0; j < n; j++)
        {
            double k = 0;
            for (int i = 0; i < n; i++) k += Math.Max(0, 1 - Math.Abs((i - j) * a) / vao);
            melhor = Math.Max(melhor, k);
        }
        return melhor;
    }

    /// <summary>As cargas da ponte neste pilar; null sem ponte.</summary>
    public static CargasPonte Cargas(DadosPilarJanela d)
    {
        if (!Ativa(d)) return null;
        var (dir, sg) = ConsolosPilarJanela.Direcao(d.PonteFace);
        var c = new CargasPonte { DirT = dir, Sinal = sg };
        double imp = 1 + Math.Max(0, d.PonteImpacto);
        if (d.Ponte == Fabricante)
        {
            c.K = 1;
            c.RMax = d.PonteRMax * imp; c.RMin = d.PonteRMin * imp; c.HT = d.PonteHT; c.HL = d.PonteLongitudinal ? d.PonteHL : 0;
            c.Memoria.Add($"reações do fabricante: Rmáx {Fmt.Virgula(d.PonteRMax, "0.#")} e Rmín {Fmt.Virgula(d.PonteRMin, "0.#")} kN × (1 + {Fmt.Virgula(d.PonteImpacto, "0.##")}) de impacto");
            return c;
        }
        double q = d.PonteCapacidade, pp = d.PontePeso, pc = d.PonteCarro, lv = d.PonteVao, am = Math.Min(d.PonteAprox, d.PonteVao / 2);
        int n = Math.Max(1, d.PonteRodas);
        c.PMaxRoda = (pp / 2 + (q + pc) * (lv - am) / lv) / n;
        c.PMinRoda = (pp / 2 + (q + pc) * am / lv) / n;
        c.K = FatorInfluencia(n, d.PonteDistRodas, d.PonteVaoViga);
        c.RMax = c.PMaxRoda * c.K * imp;
        c.RMin = c.PMinRoda * c.K * imp;
        double ht = Math.Max(0.10 * (q + pc), Math.Max(0.05 * (q + pp + pc), 0.15 * q));
        c.HT = ht / 2 / n * c.K;
        c.HL = d.PonteLongitudinal ? 0.10 * c.PMaxRoda * n : 0;
        c.Memoria.Add($"rodas: Pmáx = ({Fmt.Virgula(pp, "0.#")}/2 + {Fmt.Virgula(q + pc, "0.#")}·{Fmt.Virgula(lv - am, "0")}/{Fmt.Virgula(lv, "0")})/{n} = {Fmt.Virgula(c.PMaxRoda, "0.0")} kN; " +
                      $"Pmín = {Fmt.Virgula(c.PMinRoda, "0.0")} kN");
        c.Memoria.Add($"linha de influência (viga de rolamento biapoiada, vão {Fmt.Virgula(d.PonteVaoViga, "0")} cm, {n} rodas a {Fmt.Virgula(d.PonteDistRodas, "0")} cm): k = {Fmt.Virgula(c.K, "0.00")}");
        c.Memoria.Add($"impacto vertical {Fmt.Virgula(d.PonteImpacto * 100, "0")} %; transversal total {Fmt.Virgula(ht, "0.0")} kN (maior de 10 % (Q + carro), 5 % (Q + ponte + carro), 15 % Q), metade por trilho");
        if (d.PonteLongitudinal) c.Memoria.Add($"longitudinal = 10 % das rodas de um trilho = {Fmt.Virgula(c.HL, "0.0")} kN, toda neste pilar (critério adotado)");
        return c;
    }

    /// <summary>As situações combinadas: Rmáx com a transversal nos dois sentidos e com a longitudinal nos dois sentidos; Rmín com a transversal.</summary>
    public static List<SituacaoPonte> Situacoes(CargasPonte c)
    {
        var l = new List<SituacaoPonte>();
        if (c == null) return l;
        foreach (int s in new[] { 1, -1 }) l.Add(new SituacaoPonte { Max = true, SinalT = c.HT > 0 ? s : 0 });
        if (c.HL > 0) foreach (int s in new[] { 1, -1 }) l.Add(new SituacaoPonte { Max = true, SinalL = s });
        foreach (int s in new[] { 1, -1 }) l.Add(new SituacaoPonte { Max = false, SinalT = c.HT > 0 ? s : 0 });
        return l.GroupBy(x => x.Nome).Select(g => g.First()).ToList();
    }

    /// <summary>As cargas da ponte na situação, como cargas da janela (características): vertical excêntrica e as frenagens, no topo do trilho.</summary>
    public static List<CargaPilarJanela> CargasDaSituacao(DadosPilarJanela d, CargasPonte c, SituacaoPonte s)
    {
        var l = new List<CargaPilarJanela>();
        if (c == null) return l;
        double r = s == null ? 0 : s.Max ? c.RMax : c.RMin;
        double e = c.Sinal * d.PonteExc;
        double ht = s == null ? 0 : s.SinalT * c.HT, hl = s == null ? 0 : s.SinalL * c.HL;
        l.Add(new CargaPilarJanela
        {
            Nome = "ponte rolante", Cota = d.PonteCota, Caso = CasoCargaPilar.Q, N = r,
            Ex = c.DirT == 'x' ? e : 0, Ey = c.DirT == 'y' ? e : 0,
            Hx = c.DirT == 'x' ? ht : hl, Hy = c.DirT == 'y' ? ht : hl,
        });
        return l;
    }

    public static IEnumerable<string> Validar(DadosPilarJanela d)
    {
        if (!Ativa(d)) yield break;
        if (d.PonteCota <= d.Embutimento || d.PonteCota > d.Comprimento) yield return "Ponte rolante: cota do trilho fora do trecho acima do cálice.";
        if (d.PonteFace < 1 || d.PonteFace > 4) yield return "Ponte rolante: face da viga de rolamento de 1 a 4.";
        if (d.Ponte == Calculada)
        {
            if (d.PonteVao <= 0 || d.PonteVaoViga <= 0) yield return "Ponte rolante: vão da ponte e vão da viga de rolamento devem ser positivos.";
            if (d.PonteRodas < 1) yield return "Ponte rolante: pelo menos 1 roda por lado.";
            if (d.PonteCapacidade < 0 || d.PontePeso < 0 || d.PonteCarro < 0) yield return "Ponte rolante: capacidade e pesos não podem ser negativos.";
        }
    }
}
