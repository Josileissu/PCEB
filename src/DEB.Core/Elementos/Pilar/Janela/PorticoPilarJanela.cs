using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Mola calculada pelo pórtico para um nível do pilar.</summary>
public sealed class MolaPortico
{
    public string Nivel { get; set; } = "";
    public double Cota { get; set; }
    /// <summary>kN/cm; 0 = sem outro pilar ligado nesse nível na direção.</summary>
    public double Kx { get; set; }
    public double Ky { get; set; }
    public List<string> Pilares { get; } = new List<string>();
}

/// <summary>
/// D46 na janela de pilar (05/12/2026, "pode fazer todos"): as molas dos travamentos de um pilar pelo resto do pórtico — os outros pilares da
/// lista que têm um nível de mesmo nome, ligados ali por vigas articuladas (rígidas à força normal). Cada um é um balanço a partir do topo do
/// cálice, com (EI)sec = 0,8·Eci·Ic (NBR 6118 15.7.3) e o giro da base quando ela é mola; as vigas igualam os deslocamentos dos níveis
/// em comum. A mola de um nível é 1/δ sob força unitária ali, com os outros níveis livres (sem o acoplamento entre os níveis do próprio
/// pilar, que a janela trata como molas independentes). Pilares com base rotulada não travam sozinhos e ficam de fora (aviso). Conta a
/// mão: um só pilar ligado num só nível a uma altura a dá k = 3EI/a³.
/// </summary>
public static class PorticoPilarJanela
{
    private static string Chave(string s) => (s ?? "").Trim().ToLowerInvariant();

    /// <summary>(EI)sec do pilar (kN·cm²) para deslocamento em x (I = h·b³/12) ou em y (I = b·h³/12).</summary>
    public static double EI(DadosPilarJanela d, bool emX)
    {
        double eci = d.AlfaE * 5600 * Math.Sqrt(d.Fck) / 10;   // kN/cm²
        double i = emX ? d.H * Math.Pow(d.B, 3) / 12 : d.B * Math.Pow(d.H, 3) / 12;
        return 0.8 * eci * i;
    }

    /// <summary>Flexibilidade do balanço entre as alturas a e b (cm acima do topo do cálice), com a mola de giro da base.</summary>
    public static double Flexibilidade(double a, double b, double ei, double kGiro)
    {
        double x = Math.Min(a, b), y = Math.Max(a, b);
        return x * x * (3 * y - x) / (6 * ei) + (kGiro > 0 ? a * b / kGiro : 0);
    }

    /// <summary>As molas de cada nível do pilar <paramref name="alvo"/> pelos outros pilares da lista.</summary>
    public static List<MolaPortico> Calcular(IReadOnlyList<DadosPilarJanela> lista, DadosPilarJanela alvo, List<string> avisos)
    {
        var r = new List<MolaPortico>();
        var nomes = alvo.Niveis.Select(n => Chave(n.Nome)).Where(n => n.Length > 0).Distinct().ToList();
        if (nomes.Count == 0) return r;
        var outros = lista.Where(p => !ReferenceEquals(p, alvo) && (string.IsNullOrEmpty(alvo.Id) ? p.Nome != alvo.Nome : p.Id != alvo.Id)).ToList();
        foreach (var emX in new[] { true, false })
        {
            int m = nomes.Count;
            var K = new double[m, m];
            var quem = Enumerable.Range(0, m).Select(_ => new List<string>()).ToList();
            foreach (var p in outros)
            {
                // os níveis do outro pilar com nome de nível do alvo (o primeiro de cada nome), acima do cálice
                var pts = new List<(int I, double Z)>();
                foreach (var n in p.Niveis)
                {
                    int i = nomes.IndexOf(Chave(n.Nome));
                    double z = n.Cota - p.Embutimento;
                    if (i < 0 || z <= 0 || pts.Any(q => q.I == i)) continue;
                    pts.Add((i, z));
                }
                if (pts.Count == 0) continue;
                if (p.Base == BasePilar.Rotula)
                {
                    if (emX) avisos.Add($"{p.Nome}: base rotulada — não trava sozinho, fica de fora das molas do pórtico.");
                    continue;
                }
                double ei = EI(p, emX), kg = p.Base == BasePilar.Mola ? p.KBase : 0;
                var F = new double[pts.Count, pts.Count];
                for (int a = 0; a < pts.Count; a++) for (int b = 0; b < pts.Count; b++) F[a, b] = Flexibilidade(pts[a].Z, pts[b].Z, ei, kg);
                var Kp = Inversa(F);
                for (int a = 0; a < pts.Count; a++)
                {
                    for (int b = 0; b < pts.Count; b++) K[pts[a].I, pts[b].I] += Kp[a, b];
                    if (!quem[pts[a].I].Contains(p.Nome)) quem[pts[a].I].Add(p.Nome);
                }
            }
            // só os níveis com algum pilar ligado entram no sistema
            var ativos = Enumerable.Range(0, m).Where(i => quem[i].Count > 0).ToList();
            double[,] Ka = new double[ativos.Count, ativos.Count];
            for (int a = 0; a < ativos.Count; a++) for (int b = 0; b < ativos.Count; b++) Ka[a, b] = K[ativos[a], ativos[b]];
            var Fa = ativos.Count > 0 ? Inversa(Ka) : new double[0, 0];
            foreach (var n in alvo.Niveis)
            {
                int i = nomes.IndexOf(Chave(n.Nome));
                if (i < 0) continue;
                var mp = r.FirstOrDefault(q => q.Nivel == n.Nome && Math.Abs(q.Cota - n.Cota) < 1e-6);
                if (mp == null) { mp = new MolaPortico { Nivel = n.Nome, Cota = n.Cota }; r.Add(mp); }
                int a = ativos.IndexOf(i);
                double k = a >= 0 && Fa[a, a] > 0 ? 1 / Fa[a, a] : 0;
                if (emX) mp.Kx = k; else mp.Ky = k;
                foreach (var q in quem[i]) if (!mp.Pilares.Contains(q)) mp.Pilares.Add(q);
            }
        }
        return r;
    }

    /// <summary>
    /// Aplica as molas nos níveis do alvo marcados como mola (kx, ky); devolve a mensagem para a janela. Níveis sem outro pilar ligado
    /// ficam como estão (aviso).
    /// </summary>
    public static string Aplicar(IReadOnlyList<DadosPilarJanela> lista, DadosPilarJanela alvo)
    {
        var av = new List<string>();
        var ms = Calcular(lista, alvo, av);
        var partes = new List<string>();
        foreach (var n in alvo.Niveis)
        {
            if (n.TravX != TravamentoPilar.Mola && n.TravY != TravamentoPilar.Mola) continue;
            var mp = ms.FirstOrDefault(q => q.Nivel == n.Nome && Math.Abs(q.Cota - n.Cota) < 1e-6);
            if (mp == null || mp.Pilares.Count == 0) { av.Add($"Nível {n.Nome}: nenhum outro pilar da lista tem um nível com esse nome — mola não calculada."); continue; }
            var txt = new List<string>();
            if (n.TravX == TravamentoPilar.Mola) { n.KX = Math.Round(mp.Kx, 3); txt.Add($"kx = {Fmt.Virgula(mp.Kx, "0.###")}"); }
            if (n.TravY == TravamentoPilar.Mola) { n.KY = Math.Round(mp.Ky, 3); txt.Add($"ky = {Fmt.Virgula(mp.Ky, "0.###")}"); }
            partes.Add($"{n.Nome}: {string.Join(", ", txt)} kN/cm ({string.Join(", ", mp.Pilares)})");
        }
        if (partes.Count == 0 && av.Count == 0) return "Nenhum nível com travamento por mola: marque \"Mola\" no nível que é travado pelo pórtico.";
        return (partes.Count > 0 ? "Molas pelo pórtico (0,8·Eci·Ic, vigas articuladas): " + string.Join("; ", partes) + "." : "")
               + (av.Count > 0 ? " " + string.Join(" ", av) : "");
    }

    private static double[,] Inversa(double[,] a)
    {
        int n = a.GetLength(0);
        var m = new double[n, 2 * n];
        for (int i = 0; i < n; i++) { for (int j = 0; j < n; j++) m[i, j] = a[i, j]; m[i, n + i] = 1; }
        for (int c = 0; c < n; c++)
        {
            int p = c;
            for (int i = c + 1; i < n; i++) if (Math.Abs(m[i, c]) > Math.Abs(m[p, c])) p = i;
            if (Math.Abs(m[p, c]) < 1e-300) throw new InvalidOperationException("Pórtico instável (matriz singular).");
            if (p != c) for (int j = 0; j < 2 * n; j++) { var t = m[c, j]; m[c, j] = m[p, j]; m[p, j] = t; }
            double d = m[c, c];
            for (int j = 0; j < 2 * n; j++) m[c, j] /= d;
            for (int i = 0; i < n; i++)
            {
                if (i == c) continue;
                double f = m[i, c];
                if (f != 0) for (int j = 0; j < 2 * n; j++) m[i, j] -= f * m[c, j];
            }
        }
        var r = new double[n, n];
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) r[i, j] = m[i, n + j];
        return r;
    }
}
