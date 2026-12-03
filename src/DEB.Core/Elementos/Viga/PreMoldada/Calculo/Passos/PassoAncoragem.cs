using System;
using System.Linq;
using DEB.Core.Documentacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 6: armadura inferior no apoio (pontas retas, NBR 6118, 18.3.2.4); no dente, a força vai ao tirante e à suspensão. Na protendida
/// (D73, 03/12/2026) a força a ancorar desconta a parcela das cordoalhas aderentes até o eixo do apoio — a mesma conta da KP31
/// (<see cref="Cisalhamento.AsNoApoio(double, double, double)"/>), com os números do modelo de ligação que pede mais; a verificação é a KP31
/// (a K8 não sai, para não haver dois resultados do mesmo fenômeno).
/// </summary>
internal static class PassoAncoragem
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        if (r.Inferior == null) return;
        double dV = c.AlturaUtil, fyd = c.Fyd;
        var m6 = new PassoMemoria { Titulo = "6. Armadura inferior no apoio (NBR 6118, 18.3.2.4)" };
        foreach (var (x, vd, lado, esq) in new[] { (c.ExtremidadeE, r.VdE, "esquerda", true), (c.ExtremidadeD, r.VdD, "direita", false) })
        {
            if (x.TemDente) { m6.Linhas.Add($"Ponta {lado}: dente Gerber — a força no apoio vai para o tirante e a suspensão (item 7)."); continue; }
            var p = Protendida(c, esq);
            if (p.HasValue)
            {
                var q = p.Value;
                m6.Linhas.Add($"Ponta {lado} (protendida, modelo {q.Modelo}): Rst = (aℓ/d)·Vd = {N(q.Rst, "0.0")} kN; as cordoalhas aderentes ancoram até o " +
                              $"eixo do apoio Fp = {N(q.Fp, "0.0")} kN (9.4.5) → As,apoio ≥ máx(0; Rst − Fp)/fyd = {N(q.AsFalta)} cm²; " +
                              $"chegam {N(r.Inferior.Area)} cm² (toda a inferior). Verificação: KP31 (a mesma conta).");
                continue;
            }
            double al = Cisalhamento.Decalagem(vd, r.Vc, dV);
            double asApoio = Cisalhamento.AsNoApoio(al, dV, vd, fyd);
            m6.Linhas.Add($"Ponta {lado}: aℓ = {N(al, "0.0")} cm; As,apoio ≥ (aℓ/d)·Vd/fyd = {N(asApoio)} cm²; " +
                          $"chegam {N(r.Inferior.Area)} cm² (toda a inferior).");
            r.Verificacoes.Add(K("K8", "Ancoragem", $"Armadura inferior no apoio ({lado})", $"{VL(r.Inferior.Area, asApoio).V} cm²", $"≥ {VL(r.Inferior.Area, asApoio).L} cm²",
                Falta(r.Inferior.Area, asApoio), "NBR 6118, 18.3.2.4"));
        }
        r.Memoria.Add(m6);
    }

    /// <summary>
    /// Na protendida: a força a ancorar no apoio e a parcela das cordoalhas (kN) e a passiva que falta (cm²) na ponta
    /// <paramref name="esq"/>, no modelo de ligação que pede mais (os números da KP31). null sem protensão.
    /// </summary>
    internal static (double Rst, double Fp, double AsFalta, string Modelo)? Protendida(ContextoCalculoViga c, bool esq)
    {
        var rp = c.ProtensaoFinal ?? c.ProtensaoPadrao;
        if (!c.Protendida || rp == null || rp.Modelos.Count == 0) return null;
        var m = rp.Modelos.OrderByDescending(q => (esq ? q.AncoragemE : q.AncoragemD).AsFalta).First();
        var a = esq ? m.AncoragemE : m.AncoragemD;
        return (a.Rst, a.Fp, a.AsFalta, m.Nome);
    }
}
