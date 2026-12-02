using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 5b: armadura negativa nas pontas — momento da ligação semirrígida (D51; NBR 6118, 17.2, 17.4.2.2 c e 9.4).</summary>
internal static class PassoNegativa
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        if (r.DiagramaNegativo.Count > 0 && c.Capa <= 0)
        {
            var m5b = new PassoMemoria { Titulo = "5b. Armadura negativa nas pontas — momento da ligação semirrígida (NBR 6118, 17.2, 17.4.2.2 c e 9.4)" };
            foreach (var (lado, noLado) in new (string, Func<double, bool>)[] { ("esquerda", x => x <= c.L / 2), ("direita", x => x > c.L / 2) })
            {
                var pts = r.DiagramaNegativo.Where(p => noLado(p.X)).ToList();
                if (pts.Count == 0) continue;
                Ponta(c, m5b, lado, pts);
            }
            if (m5b.Linhas.Count > 0) r.Memoria.Add(m5b);
        }
        else if (r.DiagramaNegativo.Count > 0 && c.Capa > 0)
            r.Avisos.Add("Momento negativo nas pontas com 2º estágio: a negativa vai no detalhe do capeamento da laje (não entra na peça).");
    }

    private static double PhiSupCanto(ContextoCalculoViga c) =>
        c.Padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Select(l => l.Bitola).DefaultIfEmpty(10).Max();

    /// <summary>As necessária no ponto, com a altura da seção em x (no dente, a do dente); na 2ª camada, d menor.</summary>
    private static double AsEm(ContextoCalculoViga c, double x, double md, double phiMm, int camada)
    {
        var e = c.ExtremidadeE; var d = c.ExtremidadeD;
        double h = c.H, L = c.L, phiTcm = c.BitolaEstriboCm, phiSupCanto = PhiSupCanto(c);
        double hx = e.TemDente && x < e.CompDente ? e.Dente.Altura : d.TemDente && x > L - d.CompDente ? d.Dente.Altura : h;
        double dx = hx - c.CobTopo - phiTcm - phiMm / 20;
        if (camada == 2) dx -= phiSupCanto / 20 + Math.Max(2, Math.Max(phiSupCanto, phiMm) / 10) + phiMm / 20;
        if (!(dx > 0)) return double.MaxValue;
        return hx < h - 1e-6
            ? c.Material.Armadura(Math.Abs(md) * 100, c.B, dx, c.CobFundo + phiTcm + 0.8).As
            : c.SecaoPeca.Armadura(c.Material, Math.Abs(md) * 100, dx, c.CobFundo + phiTcm + 0.8, topo: false).As;
    }

    /// <summary>
    /// Arranjo: na 1ª camada entre as superiores dos cantos; se não couber, na 2ª camada (a largura toda); menor área, bitola não menor
    /// que 10 mm; espaçamento livre ≥ 2 cm, ø e 1,2·dmáx (18.3.2.2).
    /// </summary>
    private static (int N, double Phi, double Nec, int Camada) Arranjo(ContextoCalculoViga c, List<(double X, double Md)> pts)
    {
        var ca = c.SecaoPeca;
        double phiTcm = c.BitolaEstriboCm, ah = c.EspacamentoLivre;
        int nSupCanto = c.Padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Sum(l => l.Quantidade);
        double wUtilT = (ca.Retangular ? c.B : ca.Largura(ca.H - c.CobTopo - phiTcm - 0.5)) - 2 * c.CobLateral - 2 * phiTcm;
        (int N, double Phi, double Nec, int Camada) arr = (0, 0, 0, 0);
        foreach (int camada in new[] { 1, 2 })
        {
            foreach (double phi in BitolasLong.Where(f => f >= 10 - 1e-6))
            {
                double nec = Math.Max(pts.Max(p => AsEm(c, p.X, p.Md, phi, camada)), 0);
                int n = Math.Max(2, (int)Math.Ceiling(nec / A(phi) - 1e-9));
                double pc = phi / 10, ahP = Math.Max(ah, pc);
                int cabem = (int)Math.Floor((wUtilT + ahP) / (pc + ahP) + 1e-9) - (camada == 1 ? nSupCanto : 0);
                if (n > cabem) continue;
                if (arr.N == 0 || n * A(phi) < arr.N * A(arr.Phi) - 1e-9) arr = (n, phi, nec, camada);
            }
            if (arr.N > 0) break;
        }
        return arr;
    }

    private static void Ponta(ContextoCalculoViga c, PassoMemoria m5b, string lado, List<(double X, double Md)> pts)
    {
        var r = c.R;
        double L = c.L, cobP = c.CobPontas, asSupPadrao = c.AsSupPadrao;
        var regra = new Normas.RegrasTraspasse { Fck = c.Fck, Aderencia = Normas.SituacaoAderencia.Ma };
        var arr = Arranjo(c, pts);
        double xPico = pts.OrderBy(p => p.Md).First().X, mdPico = pts.Min(p => p.Md);
        if (arr.N == 0)
        {
            r.Avisos.Add($"Negativa da ponta {lado}: não cabe numa camada (nem entre as superiores, nem na 2ª camada) — aumentar a largura ou reduzir o αR.");
            r.Verificacoes.Add(K("K22", "Negativa", $"Armadura negativa da ponta {lado}", $"Md− = {N(mdPico, "0.0")} kN·m", "numa camada", true, "NBR 6118, 17.2.2"));
            return;
        }
        // ---------------- regra do usuário: se a superior já existente supre arr.Nec, não adiciona negativa nova ----------------
        // asSupPadrao = área da superior/construtiva já no template (decisão do usuário: "não soma com a superior").
        // Se ela resiste ao negativo, só registra K22 OK + memória; nenhuma barra extra (nem ancoragem adicional).
        bool topSuficiente = asSupPadrao >= arr.Nec - 1e-9;
        if (topSuficiente)
        {
            m5b.Linhas.Add($"Ponta {lado}: Md− = {N(mdPico, "0.0")} kN·m em x = {N(xPico, "0")} cm (envoltória: {r.ModelosAnalise}); " +
                           $"As,nec = {N(arr.Nec)} cm² ≤ superior existente {N(asSupPadrao)} cm² → sem negativa adicional (a superior resiste; só ancoragem, se precisar).");
            r.Verificacoes.Add(K("K22", "Negativa", $"Armadura negativa da ponta {lado}", $"{N(asSupPadrao)} cm² (superior existente)", $"≥ {N(arr.Nec)} cm²",
                false, "NBR 6118, 17.2.2"));
            return;
        }
        // comprimento: da ponta (a cobrimento) até onde o negativo acaba, mais a decalagem aℓ e o comprimento de ancoragem lb,nec
        double xZero = lado == "esquerda" ? pts.Max(p => p.X) : pts.Min(p => p.X);
        double lb = regra.Lb(arr.Phi, c.AcoLongitudinal);
        double lbNec = Math.Max(lb * arr.Nec / (arr.N * A(arr.Phi)), Math.Max(0.3 * lb, Math.Max(10 * arr.Phi / 10, 10)));
        double compr = Math.Ceiling(((lado == "esquerda" ? xZero : L - xZero) + r.Al + lbNec - cobP) / 5 - 1e-9) * 5;
        double ini = lado == "esquerda" ? cobP : Math.Max(cobP, L - cobP - compr), fim = lado == "esquerda" ? Math.Min(L - cobP, cobP + compr) : L - cobP;
        r.Negativas.Add((lado, arr.N, arr.Phi, ini, fim, arr.Nec, arr.Camada));
        m5b.Linhas.Add($"Ponta {lado}: Md− = {N(mdPico, "0.0")} kN·m em x = {N(xPico, "0")} cm (envoltória: {r.ModelosAnalise}); As,nec = {N(arr.Nec)} cm² " +
                       $"(d da seção em cada x; no dente, a altura do dente) → {arr.N} ø{N(arr.Phi, "0.#")} = {N(arr.N * A(arr.Phi))} cm², " +
                       (arr.Camada == 1 ? "na 1ª camada, entre as superiores." : "na 2ª camada de cima (entre as superiores não cabe)."));
        m5b.Linhas.Add($"Comprimento: o negativo acaba em x = {N(xZero, "0")} cm; + aℓ = {N(r.Al, "0.0")} cm; + lb,nec = lb·As,nec/As,ef = " +
                       $"{N(lb, "0")}·{N(arr.Nec)}/{N(arr.N * A(arr.Phi))} = {N(lbNec, "0")} cm " +
                       $"(má aderência, 9.3.1; mín. 0,3·lb, 10ø e 10 cm) → barra de {N(ini, "0")} a {N(fim, "0")} cm ({N(fim - ini, "0")} cm). " +
                       "Não soma com a superior (decisão do usuário).");
        r.Verificacoes.Add(K("K22", "Negativa", $"Armadura negativa da ponta {lado}", $"{arr.N} ø{N(arr.Phi, "0.#")} = {N(arr.N * A(arr.Phi))} cm²",
            $"≥ {N(arr.Nec)} cm²", false, "NBR 6118, 17.2.2"));
        r.Verificacoes.Add(K("K23", "Negativa", $"Ancoragem da negativa na ligação (ponta {lado})", "barra até a ponta", "dimensionar a ligação", true, "NBR 9062, 7",
            SituacaoVerificacao.Conferir, "Na ponta a negativa entrega o momento à ligação (solda, chumbador, graute): confira a ancoragem nela."));
    }
}
