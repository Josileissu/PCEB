using System;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 5f (D79, terceira decisão da D73): a negativa da ligação na capa em barras — com a ϕ da continuidade (a mesma da Tabela 1 da
/// NBR 9062, campo ligPhi), n = As,nec/A(ϕ) e o comprimento mínimo dentro da viga, medido da ponta da peça: até onde o Md− acaba + aℓ +
/// ℓb,nec (NBR 6118, 9.4.2.4 e 18.3.2.3.1), com má aderência na capa (9.3.1) e o fck da capa (K53, "conferir"). E o limite da ligação
/// MSd,rig ≤ My,lim = 0,9·As·fyk·d (NBR 9062, 5.1.2.9 b) com a As adotada (K54). A ancoragem do outro lado da ligação (no pilar ou na
/// viga vizinha) e o traspasse sobre o apoio ficam com o detalhe da ligação: o programa não sabe como a negativa atravessa.
/// Armada (K22) e protendida (KP24): as duas propõem a área na capa.
/// </summary>
internal static class PassoNegativaCapa
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        if (c.Capa <= 0 || r.DiagramaNegativo.Count == 0) return;
        var negs = PassoRigidezLigacao.Negativas(c).ToList();
        if (negs.Count == 0) return;
        double phi = Phi(c);
        double fckCapa = c.Cargas.FckCapa > 0 ? c.Cargas.FckCapa : 25;
        double fyk = TabelasNbr.Fyk(c.AcoLongitudinal) / 10;   // kN/cm²
        var regra = new Normas.RegrasTraspasse { Fck = fckCapa, Aderencia = Normas.SituacaoAderencia.Ma };
        double lb = regra.Lb(phi, c.AcoLongitudinal);
        string cont = ContinuidadeNegativa.Normalizar(c.Analise?.LigacaoContinuidade);
        // traspasse sobre o apoio (D79-b): todas as barras emendadas na mesma seção → α0t da Tabela 9.4 com 100 %
        double a0t = Normas.RegrasTraspasse.Alfa0t(100);
        var m5f = new PassoMemoria { Titulo = "5f. Negativa da ligação na capa — barras, comprimento e My,lim (NBR 6118, 9.4.2.4 e 18.3.2.3.1; NBR 9062, 5.1.2.9 b)" };
        m5f.Linhas.Add($"ϕ da continuidade = {N(phi, "0.#")} mm{(c.Analise?.LigacaoPhi > 0 ? "" : " (não informada: 12,5 mm)")}; na capa, má aderência (9.3.1) " +
                       $"com fck da capa = {N(fckCapa, "0")} MPa → lb = {N(lb, "0")} cm. Comprimento medido da ponta da peça, dentro da viga. " +
                       $"Na ligação: {ContinuidadeNegativa.Rotulo(cont)}" + (cont == ContinuidadeNegativa.Traspasse
                           ? $" — a barra avança ℓ0t além da ponta (9.5.2.2; 100 % emendadas, α0t = {N(a0t, "0.0")})."
                           : cont == ContinuidadeNegativa.Luva ? " — emenda por luva na ligação, sem traspasse." : " — a barra passa sobre o apoio até a viga vizinha."));
        foreach (var (lado, asNec, d) in negs)
        {
            var pts = r.DiagramaNegativo.Where(p => lado == "esquerda" ? p.X <= c.L / 2 : p.X > c.L / 2).ToList();
            if (pts.Count == 0) continue;
            var (n, _, asEf) = Adotada(c, asNec);
            double ext = lado == "esquerda" ? FimDoNegativo(c, true) : c.L - FimDoNegativo(c, false);
            double lbNec = AncoragemBarra.LbNecessario(lb, asNec, asEf, phi);
            double compr = Alojamento.ArredondarComprimento(ext + r.Al + lbNec);
            // ℓ0t = α0t·ℓb,nec ≥ ℓ0t,min = máx(0,3·α0t·lb; 15ϕ; 20 cm) (NBR 6118, 9.5.2.2.1)
            double l0t = cont == ContinuidadeNegativa.Traspasse
                ? Alojamento.ArredondarComprimento(Math.Max(a0t * lbNec, Math.Max(0.3 * a0t * lb, Math.Max(15 * phi / 10, 20)))) : 0;
            double mdRig = Math.Abs(pts.Min(p => p.Md));
            double myLim = 0.9 * asEf * fyk * d / 100;   // kN·m
            r.NegativasNaCapaBarras.Add((lado, n, phi, compr, l0t));
            m5f.Linhas.Add($"Ponta {lado}: As,nec = {N(asNec)} cm² → {n} ϕ{N(phi, "0.#")} = {N(asEf)} cm²; o Md− acaba a {N(ext, "0")} cm da ponta; " +
                           $"+ aℓ = {N(r.Al, "0.0")} cm; + ℓb,nec = {N(lb, "0")}·{N(asNec)}/{N(asEf)} = {N(lbNec, "0")} cm (mín. 0,3·lb, 10ϕ e 10 cm) → " +
                           $"≥ {N(compr, "0")} cm dentro da viga" + (l0t > 0
                               ? $"; traspasse ℓ0t = máx({N(a0t, "0.0")}·{N(lbNec, "0")}; 0,3·{N(a0t, "0.0")}·{N(lb, "0")}; 15ϕ; 20) = {N(l0t, "0")} cm além da ponta → barra de {N(compr + l0t, "0")} cm."
                               : "."));
            m5f.Linhas.Add($"Ponta {lado}: My,lim = 0,9·As·fyk·d = 0,9·{N(asEf)}·{N(fyk, "0")}·{N(d, "0.0")} = {N(myLim, "0.0")} kN·m " +
                           $"{(mdRig <= myLim + 1e-9 ? "≥" : "<")} MSd,rig = {N(mdRig, "0.0")} kN·m.");
            var k53 = K("K53", "Negativa", $"Negativa da ponta {lado} na capa: barras e comprimento dentro da viga",
                $"{n} ϕ{N(phi, "0.#")} = {N(asEf)} cm², ≥ {N(compr, "0")} cm" + (l0t > 0 ? $" + ℓ0t {N(l0t, "0")} cm" : ""),
                $"≥ {N(asNec)} cm²; Md− + aℓ + ℓb,nec" + (l0t > 0 ? " + ℓ0t" : ""), true,
                l0t > 0 ? "NBR 6118, 9.4.2.4, 9.5.2.2 e 18.3.2.3.1" : "NBR 6118, 9.4.2.4 e 18.3.2.3.1", SituacaoVerificacao.Conferir,
                $"Detalhe na capa {n} ϕ{N(phi, "0.#")} com pelo menos {N(compr, "0")} cm a partir da ponta da viga (má aderência)" + (
                    cont == ContinuidadeNegativa.Traspasse ? $", avançando {N(l0t, "0")} cm além da ponta para o traspasse com a barra da viga vizinha."
                    : cont == ContinuidadeNegativa.Luva ? ", com a luva na ligação: confira a luva e a ancoragem do outro lado."
                    : ", contínua sobre o apoio até a viga vizinha: confira o comprimento do outro lado."));
            k53.Solicitacao = $"As,nec = {N(asNec)} cm² (ponta {lado}); Md− até {N(ext, "0")} cm da ponta";
            r.Verificacoes.Add(k53);
            var k54 = K("K54", "Negativa", $"Momento da ligação semirrígida, ponta {lado}: MSd,rig ≤ My,lim",
                $"MSd,rig = {N(mdRig, "0.0")} kN·m", $"≤ {N(myLim, "0.0")} kN·m", mdRig > myLim + 1e-9, "NBR 9062, 5.1.2.9 b",
                dica: "Aumente a armadura de continuidade (mais barras ou ϕ maior) ou reduza o αR adotado.");
            k54.Solicitacao = $"Md− = {N(mdRig, "0.0")} kN·m (envoltória, ponta {lado})";
            r.Verificacoes.Add(k54);
        }
        if (m5f.Linhas.Count > 1) r.Memoria.Add(m5f);
    }

    /// <summary>ϕ da negativa na capa (mm): a da continuidade da ligação (ligPhi); sem ela, 12,5.</summary>
    internal static double Phi(ContextoCalculoViga c) => c.Analise?.LigacaoPhi > 0 ? c.Analise.LigacaoPhi : 12.5;

    /// <summary>As barras adotadas na capa para a As,nec: n = As,nec/A(ϕ) (mín. 2) e a As efetiva (cm²). Usadas na K53, K54 e no Rsec da K52.</summary>
    internal static (int N, double Phi, double As) Adotada(ContextoCalculoViga c, double asNec)
    {
        double phi = Phi(c);
        int n = Alojamento.Barras(asNec, A(phi));
        return (n, phi, n * A(phi));
    }

    /// <summary>
    /// Onde o Md− da envoltória acaba (cm, do início da peça): o último ponto negativo da ponta e a interpolação linear até o zero com o
    /// ponto seguinte da envoltória (a malha da análise é grossa: sem isso o fim sai no último ponto negativo).
    /// </summary>
    internal static double FimDoNegativo(ContextoCalculoViga c, bool esquerda)
    {
        var env = (c.Analise?.Envoltoria ?? new System.Collections.Generic.List<PontoEnvoltoria>()).OrderBy(p => p.X).ToList();
        var neg = c.R.DiagramaNegativo.Where(p => esquerda ? p.X <= c.L / 2 : p.X > c.L / 2).ToList();
        if (neg.Count == 0) return esquerda ? 0 : c.L;
        double x1 = esquerda ? neg.Max(p => p.X) : neg.Min(p => p.X);
        double m1 = neg.First(p => p.X == x1).Md;
        var viz = esquerda ? env.Where(p => p.X > x1 + 1e-9 && p.MMin >= 0).Select(p => (double?)p.X).FirstOrDefault()
                           : env.Where(p => p.X < x1 - 1e-9 && p.MMin >= 0).Select(p => (double?)p.X).LastOrDefault();
        if (viz is not double x2) return x1;
        double m2 = env.First(p => p.X == x2).MMin;
        return x1 + (x2 - x1) * (-m1) / (m2 - m1);
    }
}
