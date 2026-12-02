using System;
using DEB.Core.Documentacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 6: armadura inferior no apoio (pontas retas, NBR 6118, 18.3.2.4); no dente, a força vai ao tirante e à suspensão.</summary>
internal static class PassoAncoragem
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        if (r.Inferior == null) return;
        double dV = c.AlturaUtil, fyd = c.Fyd;
        var m6 = new PassoMemoria { Titulo = "6. Armadura inferior no apoio (NBR 6118, 18.3.2.4)" };
        foreach (var (x, vd, lado) in new[] { (c.ExtremidadeE, r.VdE, "esquerda"), (c.ExtremidadeD, r.VdD, "direita") })
        {
            if (x.TemDente) { m6.Linhas.Add($"Ponta {lado}: dente Gerber — a força no apoio vai para o tirante e a suspensão (item 7)."); continue; }
            double al = Cisalhamento.Decalagem(vd, r.Vc, dV);
            double asApoio = Cisalhamento.AsNoApoio(al, dV, vd, fyd);
            m6.Linhas.Add($"Ponta {lado}: aℓ = {N(al, "0.0")} cm; As,apoio ≥ (aℓ/d)·Vd/fyd = {N(asApoio)} cm²; " +
                          $"chegam {N(r.Inferior.Area)} cm² (toda a inferior).");
            r.Verificacoes.Add(K("K8", "Ancoragem", $"Armadura inferior no apoio ({lado})", $"{N(r.Inferior.Area)} cm²", $"≥ {N(asApoio)} cm²",
                r.Inferior.Area < asApoio - 1e-9, "NBR 6118, 18.3.2.4"));
        }
        r.Memoria.Add(m6);
    }
}
