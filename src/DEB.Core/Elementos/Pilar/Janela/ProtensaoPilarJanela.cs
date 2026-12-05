using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>A protensão do pilar calculada: força por etapa, perdas, pré-alongamento e comprimentos de transferência.</summary>
public sealed class ProtensaoPilar
{
    public int N { get; set; }
    public double Ap1 { get; set; }
    public double Ap => N * Ap1;
    /// <summary>Tensões (MPa): inicial na pista, depois da acomodação e da relaxação inicial (σ1), no ato (σp0) e no tempo infinito.</summary>
    public double SigmaPi { get; set; }
    public double Sigma1 { get; set; }
    public double SigmaP0 { get; set; }
    public double SigmaInf { get; set; }
    /// <summary>Perdas (MPa): acomodação, relaxação até a liberação, encurtamento elástico, retração, fluência e relaxação.</summary>
    public double PerdaAncoragem { get; set; }
    public double PerdaRelaxIni { get; set; }
    public double PerdaEncurtamento { get; set; }
    public double PerdaRetracao { get; set; }
    public double PerdaFluencia { get; set; }
    public double PerdaRelaxacao { get; set; }
    /// <summary>Forças (kN): na pista, no ato e no tempo infinito.</summary>
    public double Pi => Ap * SigmaPi / 10;
    public double P0 => Ap * SigmaP0 / 10;
    public double PInf => Ap * SigmaInf / 10;
    public double Eps0 { get; set; }
    public double Phi { get; set; }
    public double EcsPorMil { get; set; }
    /// <summary>Comprimentos (cm): transferência (fcj do saque) e ancoragem total no ELU (9.4.5).</summary>
    public double Lbpt { get; set; }
    public double Lbpd { get; set; }
    public double LimiteSigmaPi { get; set; }
    public List<(double Y, double Z)> Posicoes { get; } = new List<(double, double)>();
    public List<string> Memoria { get; } = new List<string>();
}

/// <summary>
/// D75, pilar protendido (04/12/2026; requisito 11.6): pré-tração com cordoalhas aderentes no contorno (por face, como a armadura), a
/// força inicial na pista e as perdas do cálculo da viga protendida (NBR 6118 9.6.3: acomodação na pista, relaxação até a liberação,
/// encurtamento elástico, retração, fluência e relaxação pelo processo simplificado; φ e εcs da Tabela 8.1). Arranjo simétrico: a
/// protensão é centrada (sem momento). No ELU as cordoalhas entram na seção com o pré-alongamento εpnd = σp∞/Ep + σc,p∞/Eci (17.2.2)
/// — flexo-compressão com Ap + As no método geral e na curva de interação. Na desforma, no transporte e no giro, a compressão P0 entra
/// nas tensões. Ancoragem: ℓbpt e ℓbpd (9.4.5) contra o embutimento (a seção do topo do cálice precisa da protensão inteira) e contra a
/// distância das alças às pontas. Aço CP-190 RB, Ep = 200 GPa, liberação com 1 dia, acomodação de 6 mm em pista de 120 m (os de
/// partida da viga).
/// </summary>
public static class ProtensaoPilarJanela
{
    public const string Nenhuma = "Nenhuma", Cordoalhas = "Cordoalhas";
    public const double Fptk = 1900, EpGPa = 200, AcomodacaoMm = 6, PistaM = 120, IdadeDias = 1;

    public static bool Ativa(DadosPilarJanela d) => d.Protensao == Cordoalhas;

    /// <summary>Centros das cordoalhas (cm, origem no canto): nx por face paralela a x, ny por face paralela a y, eixo a "a" das faces.</summary>
    public static List<(double Y, double Z)> Posicoes(DadosPilarJanela d)
    {
        var l = new List<(double, double)>();
        if (!Ativa(d)) return l;
        double a = d.ProtA, y0 = a, y1 = d.B - a, z0 = a, z1 = d.H - a;
        int nx = Math.Max(2, d.ProtNx), ny = Math.Max(2, d.ProtNy);
        for (int i = 0; i < nx; i++) { double y = y0 + (y1 - y0) * i / (nx - 1); l.Add((y, z0)); l.Add((y, z1)); }
        for (int j = 1; j < ny - 1; j++) { double z = z0 + (z1 - z0) * j / (ny - 1); l.Add((y0, z)); l.Add((y1, z)); }
        return l;
    }

    /// <summary>Limite de σpi na pré-tração com relaxação baixa (9.6.1.2.1): mín(0,77·fptk; 0,85·fpyk).</summary>
    public static double LimiteSigmaPi => Math.Min(0.77 * Fptk, 0.85 * 0.9 * Fptk);

    public static ProtensaoPilar Calcular(DadosPilarJanela d)
    {
        if (!Ativa(d)) return null;
        var r = new ProtensaoPilar { Ap1 = TemplateVigaPreMoldada.AreaCordoalha(d.ProtPhi), SigmaPi = d.ProtSigmaPi, LimiteSigmaPi = LimiteSigmaPi };
        r.Posicoes.AddRange(Posicoes(d));
        r.N = r.Posicoes.Count;
        double ep = EpGPa * 1000, fptk = Fptk, fpyd = 0.9 * fptk / d.GamaS;       // MPa
        double ac = d.B * d.H, u = 2 * (d.B + d.H);
        double eci = TabelasProtensao.Eci(d.Fck, d.AlfaE), ecij = TabelasProtensao.EciJ(eci, d.FcjSaque, d.Fck);
        // perdas antes da liberação: acomodação na pista e relaxação até a liberação (8.4.8), como na viga
        r.PerdaAncoragem = AcomodacaoMm * ep / (PistaM * 1000);
        double s1 = r.SigmaPi - r.PerdaAncoragem;
        double psiTj = TabelasProtensao.Psi1000(s1 / fptk, true) / 100 * Math.Pow(Math.Max(1, IdadeDias) / 41.67, 0.15);
        r.PerdaRelaxIni = psiTj * s1;
        r.Sigma1 = s1 - r.PerdaRelaxIni;
        // encurtamento elástico (9.6.3.3.2.1): protensão centrada, um grupo — Δσ = αp·σc pelo sistema da viga (e = 0, sem momento)
        double ap = r.Ap, apj = ep / ecij;
        var dEE = PerdasProtensao.EncurtamentoElastico(new[] { ap }, new[] { r.Sigma1 / 10 }, new[] { 0.0 }, ac, ac * ac / 12, apj, 0);
        r.PerdaEncurtamento = Math.Max(0, dEE[0]) * 10;
        r.SigmaP0 = r.Sigma1 - r.PerdaEncurtamento;
        // progressivas (9.6.3.4.2), com φ e εcs da Tabela 8.1 (espessura fictícia 2Ac/u, liberação com 1 dia)
        double hfic = 2 * ac / u;
        r.Phi = TabelasProtensao.CoeficienteFluencia(d.ProtUmidade, hfic, IdadeDias, d.Fck);
        r.EcsPorMil = TabelasProtensao.RetracaoPorMil(d.ProtUmidade, hfic, IdadeDias);
        double psiInf = Math.Max(0, 2.5 * TabelasProtensao.Psi1000(r.SigmaP0 / fptk, true) / 100 - psiTj);
        double sc = r.P0 / ac;                                   // kN/cm²
        var (ret, flu, rel) = PerdasProtensao.Progressivas(r.SigmaP0 / 10, sc, r.EcsPorMil / 1000, r.Phi, psiInf, ep / eci, 1, ap / ac, ep / 10);
        r.PerdaRetracao = ret * 10; r.PerdaFluencia = flu * 10; r.PerdaRelaxacao = rel * 10;
        r.SigmaInf = r.SigmaP0 - r.PerdaRetracao - r.PerdaFluencia - r.PerdaRelaxacao;
        // pré-alongamento (17.2.2): a cordoalha com o concreto sem tensão
        r.Eps0 = r.SigmaInf / ep + r.PInf / ac * 10 / eci;
        // ancoragem por aderência (9.4.5): fbpd = ηp1·ηp2·fctd, ηp1 = 1,2 (cordoalha de 7 fios), boa aderência
        double fctdJ = 0.7 * TabelasProtensao.Fctm(d.FcjSaque) / d.GamaC, fctd = 0.7 * TabelasProtensao.Fctm(d.Fck) / d.GamaC;
        double lbpJ = 7 * d.ProtPhi / 36 * fpyd / (1.2 * fctdJ) / 10, lbp = 7 * d.ProtPhi / 36 * fpyd / (1.2 * fctd) / 10;
        r.Lbpt = 0.5 * lbpJ * r.SigmaPi / fpyd * (d.ProtLiberacaoGradual ? 1 : 1.25);
        r.Lbpd = r.Lbpt + lbp * Math.Max(0, fpyd - r.SigmaInf) / fpyd;
        string F(double v, string f = "0.#") => Fmt.Virgula(v, f);
        r.Memoria.Add($"{r.N} cordoalhas φ{F(d.ProtPhi, "0.0")} (Ap = {F(r.Ap, "0.00")} cm²), CP-{F(Fptk / 10, "0")} RB, Ep = {F(EpGPa, "0")} GPa");
        r.Memoria.Add($"σpi = {F(r.SigmaPi, "0")} MPa; acomodação {F(r.PerdaAncoragem)}, relaxação até a liberação {F(r.PerdaRelaxIni)}, encurtamento elástico " +
                      $"{F(r.PerdaEncurtamento)} (αp = {F(apj, "0.00")}, fcj = {F(d.FcjSaque, "0")}) → σp0 = {F(r.SigmaP0, "0")} MPa, P0 = {F(r.P0, "0")} kN");
        r.Memoria.Add($"progressivas (φ = {F(r.Phi, "0.00")}, εcs = {F(r.EcsPorMil, "0.00")} ‰, U = {F(d.ProtUmidade, "0")} %, hfic = {F(hfic, "0.#")} cm): retração " +
                      $"{F(r.PerdaRetracao)}, fluência {F(r.PerdaFluencia)}, relaxação {F(r.PerdaRelaxacao)} MPa → σp∞ = {F(r.SigmaInf, "0")} MPa, P∞ = {F(r.PInf, "0")} kN " +
                      $"({F((1 - r.SigmaInf / r.SigmaPi) * 100, "0.#")} % de perdas)");
        r.Memoria.Add($"pré-alongamento εpnd = {F(r.Eps0 * 1000, "0.00")} ‰; ℓbpt = {F(r.Lbpt, "0")} cm (liberação {(d.ProtLiberacaoGradual ? "gradual" : "súbita")}), ℓbpd = {F(r.Lbpd, "0")} cm");
        return r;
    }

    /// <summary>Acrescenta as cordoalhas à seção (o pré-alongamento do tempo infinito).</summary>
    public static void NaSecao(DadosPilarJanela d, Calculo.SecaoArmada s)
    {
        var p = Calcular(d);
        if (p == null) return;
        s.FptkMPa = Fptk; s.Ep = EpGPa * 100;
        foreach (var (y, z) in p.Posicoes) s.Cordoalhas.Add((y, z, p.Ap1, p.Eps0));
    }

    public static List<ItemEmenda> Verificar(DadosPilarJanela d, ProtensaoPilar p, IReadOnlyList<ResultadoCombinacaoPilar> elu = null)
    {
        var r = new List<ItemEmenda>();
        if (p == null) return r;
        string F(double v, string f = "0") => Fmt.Virgula(v, f);
        string mem = string.Join("; ", p.Memoria);
        r.Add(new ItemEmenda
        {
            Item = "Tensão inicial σpi ≤ mín(0,77·fptk; 0,85·fpyk)", Valor = F(p.SigmaPi) + " MPa", Limite = "≤ " + F(p.LimiteSigmaPi, "0.#") + " MPa",
            Situacao = p.SigmaPi <= p.LimiteSigmaPi + 1e-9 ? "ok" : "nao", Referencia = "NBR 6118 9.6.1.2.1", Solicitacao = mem,
        });
        r.Add(new ItemEmenda
        {
            Item = "Força de protensão: no ato e no tempo infinito", Valor = $"P0 = {F(p.P0)} · P∞ = {F(p.PInf)} kN",
            Limite = $"perdas de {F((1 - p.SigmaInf / p.SigmaPi) * 100, "0.#")} %", Situacao = p.SigmaInf > 0 ? "ok" : "nao", Referencia = "NBR 6118 9.6.3", Solicitacao = mem,
        });
        if (d.Embutimento >= p.Lbpd - 1e-9)
            r.Add(new ItemEmenda
            {
                Item = "Ancoragem das cordoalhas até o topo do cálice (ℓbpd)", Valor = F(d.Embutimento) + " cm (embutimento)", Limite = $"≥ ℓbpd = {F(p.Lbpd)} cm",
                Situacao = "ok", Referencia = "NBR 6118 9.4.5 (a seção do topo do cálice conta com a protensão inteira)",
            });
        else
        {
            // a cordoalha não se ancora até o topo do cálice: a seção dele é verificada só com a armadura passiva (sem as cordoalhas)
            var dp = d.Copia(); dp.Protensao = Nenhuma;
            var sp = SecaoArmadaPilar.Retangular(dp);
            double ap = 0; string onde = "";
            foreach (var e in elu ?? Array.Empty<ResultadoCombinacaoPilar>())
            {
                if (e.R.Secoes.Count == 0) continue;
                var s = e.R.Secoes[0];
                double a = Calculo.FlexoCompressaoObliqua.Aproveitamento(sp, s.N, s.MyTot, s.MzTot);
                if (a > ap) { ap = a; onde = e.Comb.Nome; }
            }
            r.Add(new ItemEmenda
            {
                Item = $"Topo do cálice dentro de ℓbpd = {F(p.Lbpd)} cm: Md/MRd só com a armadura passiva", Valor = Fmt.Virgula(ap, "0.00"), Limite = "≤ 1,00",
                Situacao = ap <= 1 + 1e-9 ? "ok" : "nao", Referencia = "NBR 6118 9.4.5 (cordoalha sem ancoragem completa: desprezada, critério adotado)",
                Solicitacao = $"embutimento {F(d.Embutimento)} cm < ℓbpd; {onde}",
            });
        }
        double alca = d.AlcaPct / 100 * d.Comprimento;
        r.Add(new ItemEmenda
        {
            Item = "Transferência antes das alças (ℓbpt)", Valor = F(alca) + " cm da ponta à alça", Limite = $"≥ ℓbpt = {F(p.Lbpt)} cm",
            Situacao = alca >= p.Lbpt - 1e-9 ? "ok" : "conf", Referencia = "NBR 6118 9.4.5.2 (a desforma considera P0 inteira)",
        });
        return r;
    }

    public static IEnumerable<string> Validar(DadosPilarJanela d)
    {
        if (!Ativa(d)) yield break;
        if (d.ProtNx < 2 || d.ProtNy < 2) yield return "Protensão: pelo menos 2 cordoalhas por face.";
        if (d.ProtPhi <= 0 || d.ProtSigmaPi <= 0) yield return "Protensão: bitola e σpi devem ser positivos.";
        if (2 * d.ProtA >= Math.Min(d.B, d.H)) yield return "Protensão: as cordoalhas não cabem na seção.";
        if (d.ProtUmidade < 40 || d.ProtUmidade > 90) yield return "Protensão: umidade entre 40 % e 90 % (Tabela 8.1).";
        if (EmendaPilarJanela.Ativa(d)) yield return "Protensão com emenda ainda não: escolha uma das duas.";
    }
}
