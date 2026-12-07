using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 5e: rigidez da ligação negativa (D76; NBR 9062:2017, 5.1.2.3, 5.1.2.10 e Tabela 1). Com o 2º estágio e a tipologia informada, o
/// αR que a negativa proposta na capa dá (Rsec = k·As·Es·d²/Led) é conferido contra o αR adotado no modelo semirrígido (K52). O αR da
/// análise continua dado de entrada (opção (a) da D73-g): o programa não itera.
/// </summary>
internal static class PassoRigidezLigacao
{
    public static void Executar(ContextoCalculoViga c)
    {
        var an = c.Analise;
        var tip = an == null ? null : RigidezLigacaoNegativa.Achar(an.LigacaoTipologia);
        if (tip == null) return;
        var r = c.R;
        var semi = an.Modelos.FirstOrDefault(m => m.AlfaRE > 0 || m.AlfaRD > 0);
        if (semi == null) return;   // só o rotulado: nada a conferir
        if (c.Capa <= 0)
        {
            r.Avisos.Add("Conferência do αR pela ligação (NBR 9062, 5.1.2.10): só para a seção composta com 2º estágio — sem capa, não conferido.");
            return;
        }
        bool comRotulado = an.Modelos.Any(m => m.AlfaRE <= 0 && m.AlfaRD <= 0);
        double eiSec = an.EIsec, lef = an.Vao;
        var m5e = new PassoMemoria { Titulo = "5e. Rigidez da ligação negativa — αR pela armadura da capa (NBR 9062, 5.1.2.10 e Tabela 1)" };
        m5e.Linhas.Add(tip.AlfaRFixo is double af
            ? $"{tip.Rotulo}: αR = {N(af)} direto (atendendo 5.1.2.8)."
            : $"{tip.Rotulo}: k = {N(tip.K)}; Led = {N(tip.NPhi, "0")}·ϕ{(tip.SomaLa ? " + La" : "")} com ϕ = {N(an.LigacaoPhi, "0.#")} mm" +
              (tip.SomaLa ? $" e La = {N(an.LigacaoLa, "0.#")} cm" : "") + $"; Es = {N(RigidezLigacaoNegativa.Es, "0")} kN/cm²; " +
              $"(EI)sec = {N(an.FatorRigidezSecante)}·Eci·Ic = {N(eiSec / 1e6, "0.000")}·10⁶ kN·cm²; Lef = {N(lef, "0")} cm.");
        foreach (var (lado, asNec, d) in Negativas(c))
        {
            // a As das barras adotadas na capa (K53, D79: n ϕ com a ϕ da continuidade), não a As,nec
            var (nBar, phiBar, asCapa) = PassoNegativaCapa.Adotada(c, asNec);
            double alfaAdot = lado == "esquerda" ? semi.AlfaRE : semi.AlfaRD;
            var conta = RigidezLigacaoNegativa.Calcular(tip, asCapa, d, an.LigacaoPhi, an.LigacaoLa, eiSec, lef);
            if (!(conta.AlfaR > 0))
            {
                m5e.Linhas.Add($"Ponta {lado}: sem a conta (As = {N(asCapa)} cm², d = {N(d, "0.0")} cm, Led = {N(conta.Led, "0.0")} cm).");
                continue;
            }
            if (tip.AlfaRFixo == null)
                m5e.Linhas.Add($"Ponta {lado}: As = {nBar} ϕ{N(phiBar, "0.#")} = {N(asCapa)} cm² (adotada na capa, K53; As,nec = {N(asNec)} cm²), d = {N(d, "0.0")} cm, Led = {N(conta.Led, "0.0")} cm → " +
                               $"Rsec = {N(tip.K)}·{N(asCapa)}·{N(RigidezLigacaoNegativa.Es, "0")}·{N(d, "0.0")}²/{N(conta.Led, "0.0")} = " +
                               $"{N(conta.Rsec / 100, "0")} kN·m/rad; αR = [1 + 3·(EI)sec/(Rsec·Lef)]⁻¹ = {N(conta.AlfaR, "0.000")} " +
                               $"(adotado {N(alfaAdot, "0.###")}).");
            bool maisRigida = Excede(conta.AlfaR, alfaAdot), menosRigida = !comRotulado && Falta(conta.AlfaR, alfaAdot);
            string faixa = conta.AlfaR < 0.15 ? " Abaixo de 0,15 a ligação é articulada (5.1.2.9 g)."
                         : conta.AlfaR >= 0.85 ? " A partir de 0,85 a ligação é rígida (5.1.2.6)." : "";
            var k = K("K52", "Negativa", $"Rigidez da ligação negativa, ponta {lado}: αR pela armadura da capa ({tip.Rotulo.Split('—')[0].Trim()})",
                $"αR = {N(conta.AlfaR, "0.000")}", $"{(menosRigida ? "≈" : "≤")} {N(alfaAdot, "0.###")} (adotado)", maisRigida || menosRigida,
                "NBR 9062, 5.1.2.10", maisRigida ? SituacaoVerificacao.NaoAtende : SituacaoVerificacao.Conferir,
                (maisRigida
                    ? $"A ligação com essa armadura é mais rígida que a adotada: o negativo real é maior que o dimensionado. Adote αR = {N(conta.AlfaR, "0.00")} na análise."
                    : $"A ligação é menos rígida que a adotada: o positivo do vão sai maior que o calculado. Ligue o modelo rotulado na envoltória ou adote αR = {N(conta.AlfaR, "0.00")}.") + faixa);
            k.Solicitacao = $"As = {nBar} ϕ{N(phiBar, "0.#")} = {N(asCapa)} cm², d = {N(d, "0.0")} cm (negativa adotada na capa, ponta {lado})";
            r.Verificacoes.Add(k);
            r.AlfaRLigacao.Add((lado, conta.AlfaR));
        }
        m5e.Linhas.Add("A As do Rsec é a das barras adotadas na capa (K53: n ϕ para a As,nec da K22/KP24); o limite MSd,rig ≤ My,lim = 0,9·As·fyk·d (5.1.2.9 b) é conferido na K54.");
        if (m5e.Linhas.Count > 2) r.Memoria.Add(m5e);
    }

    /// <summary>As da negativa proposta na capa e o d, por ponta: armada pela K22 (passo 5b); protendida pela KP24 (pior seção de cada lado).</summary>
    internal static IEnumerable<(string Lado, double As, double D)> Negativas(ContextoCalculoViga c)
    {
        if (!c.Protendida)
        {
            foreach (var q in c.R.NegativasNaCapa) yield return (q.Lado, q.AsNec, q.D);
            yield break;
        }
        var mods = c.ProtensaoFinal?.Modelos.Where(m => m.DNegativaCapa > 0 && m.AsNecNeg != null && m.X != null).ToList();
        if (mods == null || mods.Count == 0) yield break;
        foreach (var (lado, noLado) in new (string, Func<double, bool>)[] { ("esquerda", x => x <= c.L / 2), ("direita", x => x > c.L / 2) })
        {
            double asMax = 0, d = 0;
            foreach (var m in mods)
                for (int i = 0; i < Math.Min(m.X.Length, m.AsNecNeg.Length); i++)
                {
                    double a = m.AsNecNeg[i];
                    if (noLado(m.X[i]) && !double.IsNaN(a) && !double.IsInfinity(a) && a > asMax) { asMax = a; d = m.DNegativaCapa; }
                }
            if (asMax > 0) yield return (lado, asMax, d);
        }
    }
}
