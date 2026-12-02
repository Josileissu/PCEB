using System;
using System.Linq;
using DEB.Core.Documentacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 2: esforços de cálculo (ELU, combinação normal) — diagrama de Md e Vd, Md máximo, Vd nos apoios e Md do 1º estágio.</summary>
internal static class PassoEsforcos
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R; var k = c.Coef; var eg = c.EstaticaG; var eq = c.EstaticaQ; var analise = c.Analise;
        double xa = c.Xa, xb = c.Xb;
        double Md(double x) => (k.GamaG * eg.M(x) + k.GamaQ * eq.M(x)) / 100;          // kN·m
        double Vd(double x) => k.GamaG * eg.V(x) + k.GamaQ * eq.V(x);                   // kN
        if (analise == null)
        {
            foreach (double x in eg.Pontos().Concat(eq.Pontos()).Distinct().OrderBy(x => x))
                r.Diagrama.Add((x, Md(x), Vd(x)));
        }
        else
        {
            // envoltória da análise (D51): o maior Md positivo e o Vd de maior módulo em cada x; o negativo à parte
            foreach (var p in analise.Envoltoria.Where(p => p.X >= xa - 1e-6 && p.X <= xb + 1e-6))
                r.Diagrama.Add((p.X, p.MMax, Math.Abs(p.VMax) >= Math.Abs(p.VMin) ? p.VMax : p.VMin));
            foreach (var p in analise.Envoltoria.Where(p => p.MMin < -1e-6)) r.DiagramaNegativo.Add((p.X, p.MMin));
            r.MdMin = r.DiagramaNegativo.Count > 0 ? r.DiagramaNegativo.Min(p => p.Md) : 0;
        }
        var max = r.Diagrama.OrderByDescending(p => p.Md).First();
        r.MdMax = max.Md; r.XMdMax = max.X;
        r.VdE = analise == null ? Math.Abs(Vd(xa + 1e-6)) : r.Diagrama.Where(p => p.X <= (xa + xb) / 2).Max(p => Math.Abs(p.Vd));
        r.VdD = analise == null ? Math.Abs(Vd(xb - 1e-6)) : r.Diagrama.Where(p => p.X >= (xa + xb) / 2).Max(p => Math.Abs(p.Vd));
        var eg1 = c.EstaticaPrimeiroEstagio;
        c.MdPrimeiroEstagio = k.GamaG * r.Diagrama.Max(p => eg1.M(p.X)) / 100;   // 1º estágio
        Memoria(c);
    }

    private static void Memoria(ContextoCalculoViga c)
    {
        var r = c.R; var k = c.Coef; var cargas = c.Cargas;
        double MdG1 = c.MdPrimeiroEstagio, g1Est = c.GPrimeiroEstagio;
        var m2 = new PassoMemoria { Titulo = "2. Esforços de cálculo (ELU, combinação normal: Fd = γg·G + γq·Q)" };
        m2.Linhas.Add($"γg = {N(k.GamaG)}; γq = {N(k.GamaQ)} (NBR 6118, Tabela 11.1).");
        if (c.Analise != null)
            m2.Linhas.Add($"Esforços da análise da viga (envoltória de: {r.ModelosAnalise}); Md,mín = {N(r.MdMin, "0.0")} kN·m (negativo das ligações).");
        m2.Linhas.Add($"Md,máx = {N(r.MdMax, "0.0")} kN·m em x = {N(r.XMdMax, "0")} cm" +
                      (cargas.Concentradas.Count == 0 && c.Analise == null
                          ? $" (= (γg·g + γq·q)·ℓ²/8 = ({N(k.GamaG * c.GTotal, "0.00")} + {N(k.GamaQ * c.QTotal, "0.00")})·{N(r.Vao / 100, "0.00")}²/8)"
                          : "") + ".");
        m2.Linhas.Add($"Vd junto aos apoios: esquerdo {N(r.VdE, "0.0")} kN; direito {N(r.VdD, "0.0")} kN " +
                      "(no eixo do apoio, sem a redução de 17.4.1.2.1, a favor da segurança).");
        if (c.Capa > 0 && !c.Estagios) m2.Linhas.Add($"1º estágio (peça sozinha, todas as permanentes): Md,1 = {N(MdG1, "0.0")} kN·m.");
        if (c.Estagios)
            m2.Linhas.Add($"Estágios de construção (D57; NBR 9062, 11.3 a): a peça sozinha, sem solidarização com a capa, " +
                          $"recebe g = PP {N(r.G1, "0.00")} + capa {N(r.GCapa, "0.00")} + laje " +
                          $"{N(g1Est - r.G1 - r.GCapa, "0.00")} = {N(g1Est, "0.00")} kN/m → Md,1 = {N(MdG1, "0.0")} kN·m na seção da peça; " +
                          "o resto (CP, SC e as concentradas) na seção composta.");
        else if (cargas.Estagios)
            r.Avisos.Add("Estágios de construção ligados, mas a viga não tem capa de 2º estágio: a seção é a mesma nos dois estágios.");
        r.Memoria.Add(m2);
    }
}
