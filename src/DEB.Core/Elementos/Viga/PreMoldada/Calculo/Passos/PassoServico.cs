using System;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 9: estados-limite de serviço da viga de concreto armado (NBR 6118, 17.3) — flecha imediata (Branson), por estágios (D57),
/// da peça isolada na montagem (NBR 9062, Tabela 9), diferida (fluência), contraflecha e abertura de fissuras. Na protendida, o
/// serviço é o do cálculo da protensão.
/// </summary>
internal static class PassoServico
{
    /// <summary>Rigidezes e momentos que a flecha e as fissuras compartilham (cm, kN, kN·cm; módulos em MPa).</summary>
    private sealed class Rigidez
    {
        public double Ecs, Es = 210000;
        /// <summary>Ecs em kN/cm².</summary>
        public double EcKn;
        public double D, As;
        public double Ic, Mr;
        /// <summary>Estádio II com αe = Es/Ecs.</summary>
        public double X2, I2;
        /// <summary>Momento da combinação quase permanente e a inércia equivalente de Branson.</summary>
        public double Ma, Ie;
    }

    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        if (c.Protendida)
        {
            r.Memoria.Add(new PassoMemoria
            {
                Titulo = "9. Estados-limite de serviço",
                Linhas =
                {
                    "Viga protendida: tensões em serviço, fissuração e flechas pelo cálculo da protensão (passos P6 e P9; verificações KP14 a KP19, " +
                    "KP28 e KP29).",
                },
            });
            return;
        }
        if (r.Inferior == null) return;
        var m9 = new PassoMemoria { Titulo = "9. Estados-limite de serviço (NBR 6118, 17.3)" };
        var g = FlechaImediata(c);
        if (c.Estagios) FlechaPorEstagios(c, m9, g);
        FlechaTotal(c, m9, g);
        Fissuras(c, m9, g);
        r.Memoria.Add(m9);
    }

    /// <summary>Inércia equivalente de Branson: Ie = (Mr/Ma)³·Ic + [1 − (Mr/Ma)³]·III ≤ Ic (17.3.2.1.1).</summary>
    private static double Branson(double mr, double ma, double ic, double i2)
    {
        double rel = ma > 0 ? Math.Min(1, Math.Pow(mr / ma, 3)) : 1;
        return Math.Min(ic, rel * ic + (1 - rel) * i2);
    }

    /// <summary>Quase permanente na seção da peça: Ecs, Mr, estádio II, Branson e a flecha imediata no meio do vão.</summary>
    private static Rigidez FlechaImediata(ContextoCalculoViga c)
    {
        var r = c.R; var k = c.Coef; var ca = c.SecaoPeca;
        double fck = c.Fck;
        double eci = fck <= 50 ? k.AlfaE * 5600 * Math.Sqrt(fck) : 21500 * k.AlfaE * Math.Pow(fck / 10 + 1.25, 1.0 / 3);
        var g = new Rigidez { D = r.Inferior.D, As = r.Inferior.Area };
        g.Ecs = Math.Min(1, 0.8 + 0.2 * fck / 80) * eci;   // MPa
        var (ic, yt) = ca.Bruta();
        g.Ic = ic;
        // kN·cm (α: 1,5 retangular, 1,2 T, 1,3 I e T invertido; 17.3.1)
        g.Mr = (ca.Retangular ? 1.5 : FatorMr(c.Secao)) * c.Fctm * ic / yt;
        var qp = QuasePermanente(c, c.GTotal);
        g.Ma = qp.Pontos().Max(qp.M);
        (g.X2, g.I2) = ca.EstadioII(g.Es / g.Ecs, g.As, g.D);
        g.Ie = Branson(g.Mr, g.Ma, ic, g.I2);
        g.EcKn = g.Ecs / 10;   // kN/cm²
        r.FlechaImediata = qp.FlechaMeio(g.EcKn * g.Ie);
        return g;
    }

    /// <summary>Estática da combinação quase permanente: g + ψ2·q, com as concentradas (G + ψ2·Q).</summary>
    private static EstaticaViga QuasePermanente(ContextoCalculoViga c, double g) =>
        new EstaticaViga(c.L, c.Xa, c.Xb, (g + c.Coef.Psi2 * c.QTotal) / 100, c.Cargas.Concentradas.Select(p => (p.X, p.G + c.Coef.Psi2 * p.Q)));

    /// <summary>
    /// Estágios (D57): a peça sozinha com as cargas do 1º estágio; o resto (quase permanente) na seção composta com a capa. E a peça
    /// isolada logo depois da montagem, só com o peso próprio (K41).
    /// </summary>
    private static void FlechaPorEstagios(ContextoCalculoViga c, PassoMemoria m9, Rigidez g)
    {
        var r = c.R; var caC = c.SecaoComposta;
        double L = c.L, xa = c.Xa, xb = c.Xb, g1Est = c.GPrimeiroEstagio;
        var q1 = new EstaticaViga(L, xa, xb, g1Est / 100);
        var q2 = QuasePermanente(c, c.GTotal - g1Est);
        double ie1 = Branson(g.Mr, q1.Pontos().Max(q1.M), g.Ic, g.I2);
        var (icC, zgC) = caC.BrutaPerfil();
        double mrC = (caC.Retangular ? 1.5 : c.Secao == null ? 1.2 : FatorMr(c.Secao)) * c.Fctm * icC / zgC;   // capa em T/L sobre a retangular: 1,2
        var (x2C, i2C) = caC.EstadioII(g.Es / g.Ecs, g.As, g.D + c.Capa);
        double ieC = Branson(mrC, g.Ma, icC, i2C);
        double f1 = q1.FlechaMeio(g.EcKn * ie1), f2 = q2.FlechaMeio(g.EcKn * ieC);
        r.FlechaImediata = f1 + f2;
        m9.Linhas.Add($"Estágios (D57): 1º, a peça sozinha com g = {N(g1Est, "0.00")} kN/m → Ie = {N(ie1, "0")} cm⁴, f1 = {N(f1, "0.00")} cm; " +
                      "2º, a composta com a capa " +
                      $"(Ic = {N(icC, "0")} cm⁴, x,II = {N(x2C, "0.0")} cm, Ie = {N(ieC, "0")} cm⁴) com o resto (CP + concentradas + ψ2·SC) → " +
                      $"f2 = {N(f2, "0.00")} cm; imediata = f1 + f2.");
        // peça isolada logo depois da montagem, só com o peso próprio (sem solidarização): NBR 9062:2017, Tabela 9 — ℓ/500
        var qPP = new EstaticaViga(L, xa, xb, r.G1 / 100);
        double iePP = Branson(g.Mr, qPP.Pontos().Max(qPP.M), g.Ic, g.I2);
        double fPP = qPP.FlechaMeio(g.EcKn * iePP), limPP = r.Vao / 500;
        r.FlechaMontagem = fPP;
        m9.Linhas.Add($"Montagem (peça individual sob o peso próprio, sem solidarização): f = {N(fPP, "0.00")} cm ≤ ℓ/500 = {N(limPP, "0.00")} cm " +
                      "(NBR 9062, Tabela 9).");
        r.Verificacoes.Add(K("K41", "Serviço", "Flecha da peça isolada na montagem (peso próprio, sem solidarização)", $"{N(fPP, "0.00")} cm",
            $"≤ ℓ/500 = {N(limPP, "0.00")} cm", fPP > limPP + 1e-9, "NBR 9062, Tabela 9",
            dica: "Aumente a altura da peça ou preveja contraflecha de fabricação (≤ ℓ/300, Tabela 9)."));
    }

    /// <summary>Coeficiente ξ da fluência em função do tempo em meses (17.3.2.1.2).</summary>
    private static double Xi(double t) => t > 70 ? 2 : 0.68 * Math.Pow(0.996, t) * Math.Pow(t, 0.32);

    /// <summary>Flecha diferida (αf), total, limite, contraflecha (13.3) e a verificação K12.</summary>
    private static void FlechaTotal(ContextoCalculoViga c, PassoMemoria m9, Rigidez g)
    {
        var r = c.R; var k = c.Coef; var ca = c.SecaoPeca;
        double asComprimida = c.Capa > 0 ? 0 : Math.Max(c.AsSupPadrao, r.Superior.N * A(r.Superior.Bitola));
        double rho2 = asComprimida / ((ca.Retangular ? c.B : ca.Largura(ca.H)) * g.D);
        double af = (2 - Xi(k.IdadeCarregamentoMeses)) / (1 + 50 * rho2);
        r.FlechaTotal = r.FlechaImediata * (1 + af);
        double lim = r.Vao / k.FlechaLimite, limCf = r.Vao / 350;
        m9.Linhas.Add($"Ecs = αi·Eci = {N(g.Ecs, "0")} MPa; Ic = {N(g.Ic, "0")} cm⁴; " +
                      $"Mr = {(ca.Retangular ? "1,5" : N(FatorMr(c.Secao), "0.0#"))}·fctm·Ic/yt = {N(g.Mr / 100, "0.0")} kN·m (17.3.1).");
        m9.Linhas.Add($"Quase permanente (ψ2 = {N(k.Psi2)}): Ma = {N(g.Ma / 100, "0.0")} kN·m; estádio II: x = {N(g.X2, "0.0")} cm, " +
                      $"III = {N(g.I2, "0")} cm⁴; Branson: Ie = {N(g.Ie, "0")} cm⁴.");
        m9.Linhas.Add($"Flecha imediata = {N(r.FlechaImediata, "0.00")} cm; fluência: αf = Δξ/(1 + 50ρ') = {N(af, "0.00")} " +
                      $"(t0 = {N(k.IdadeCarregamentoMeses, "0.#")} mês) → total = {N(r.FlechaTotal, "0.00")} cm; " +
                      $"limite ℓ/{N(k.FlechaLimite, "0")} = {N(lim, "0.00")} cm.");
        bool passa = r.FlechaTotal <= lim + 1e-9;
        if (!passa && r.FlechaTotal - limCf <= lim + 1e-9)
        {
            r.Contraflecha = Math.Ceiling(Math.Min(limCf, r.FlechaTotal - lim + 0.1) * 2) / 2;   // meio centímetro
            m9.Linhas.Add($"Com contraflecha de {N(r.Contraflecha, "0.#")} cm (≤ ℓ/350 = {N(limCf, "0.00")} cm, 13.3) a flecha fica dentro do limite.");
        }
        r.Verificacoes.Add(K("K12", "Serviço", "Flecha total (imediata + diferida)", $"{N(r.FlechaTotal, "0.00")} cm",
            $"≤ ℓ/{N(k.FlechaLimite, "0")} = {N(lim, "0.00")} cm", !passa, "NBR 6118, 17.3.2.1 e 13.3",
            r.Contraflecha > 0 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende,
            r.Contraflecha > 0 ? $"Atende com contraflecha de {N(r.Contraflecha, "0.#")} cm (proposta na nota da prancha)." : "Aumente a altura da viga."));
    }

    /// <summary>Abertura de fissuras na combinação frequente (17.3.3.2) e a verificação K13.</summary>
    private static void Fissuras(ContextoCalculoViga c, PassoMemoria m9, Rigidez g)
    {
        var r = c.R; var k = c.Coef;
        var fr = new EstaticaViga(c.L, c.Xa, c.Xb, (c.GTotal + k.Psi1 * c.QTotal) / 100, c.Cargas.Concentradas.Select(p => (p.X, p.G + k.Psi1 * p.Q)));
        double mf = fr.Pontos().Max(fr.M);
        double wLim = TabelasNbr.Classe(c.ClasseAgressividade) switch { ClasseAgressividade.I => 0.4, ClasseAgressividade.IV => 0.2, _ => 0.3 };
        if (mf <= g.Mr)
        {
            r.Wk = 0;
            m9.Linhas.Add($"Frequente (ψ1 = {N(k.Psi1)}): Md,ser = {N(mf / 100, "0.0")} kN·m ≤ Mr: a seção não fissura.");
        }
        else
        {
            var (xf, ifs) = c.SecaoPeca.EstadioII(15, g.As, g.D);
            double sig = 15 * mf * (g.D - xf) / ifs * 10;   // MPa
            double phi = r.Inferior.Bitola, pc = phi / 10;
            double acr = Math.Min(c.LarguraFundo / Math.Max(1, r.Inferior.N1), 15 * pc)
                         * Math.Min(c.CobFundo + c.BitolaEstriboCm + pc / 2 + 7.5 * pc, c.H / 2);
            double rr = A(phi) / acr;
            double w1 = phi / (12.5 * 2.25) * sig / g.Es * 3 * sig / (c.Fctm * 10);
            double w2 = phi / (12.5 * 2.25) * sig / g.Es * (4 / rr + 45);
            r.Wk = Math.Min(w1, w2);
            m9.Linhas.Add($"Frequente (ψ1 = {N(k.Psi1)}): Md,ser = {N(mf / 100, "0.0")} kN·m; σs = αe·M·(d − x)/III = {N(sig, "0")} MPa (αe = 15); " +
                          $"ρr = {N(rr * 100, "0.00")} %.");
            m9.Linhas.Add("wk = mín(φ/(12,5η1)·σs/Es·3σs/fctm; φ/(12,5η1)·σs/Es·(4/ρr + 45)) = " +
                          $"mín({N(w1, "0.000")}; {N(w2, "0.000")}) = {N(r.Wk, "0.000")} mm.");
        }
        r.Verificacoes.Add(K("K13", "Serviço", "Abertura de fissuras (combinação frequente)", $"wk = {N(r.Wk, "0.00")} mm",
            $"≤ {N(wLim, "0.0")} mm (Tabela 13.4)", r.Wk > wLim + 1e-9, "NBR 6118, 17.3.3.2",
            dica: "Use mais barras de bitola menor na armadura inferior."));
    }
}
