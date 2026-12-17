using System;
using System.Linq;
using DEB.Core.Documentacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 8: armadura de pele (NBR 6118, 17.3.5.2.3) — só acima de 60 cm; sem ela, a pele do padrão.</summary>
internal static class PassoPele
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R; var ca = c.SecaoPeca;
        double h = c.H, phiTcm = c.BitolaEstriboCm;
        r.Pele = (0, 0);
        var pelePad = c.Padrao.FirstOrDefault(l => l.Pele);
        if (h > ArmaduraPele.AlturaMinima + 1e-9)
        {
            double bAlma = ca.Retangular ? c.B : ca.Secao.LarguraAlma;
            double asFace = ArmaduraPele.AreaPorFace(bAlma, h);   // 0,10 %·Ac,alma por face (na retangular, b·h)
            double hLivre = h - c.CobFundo - c.CobTopo - 2 * phiTcm;
            int nEsp = ArmaduraPele.BarrasPeloEspacamento(hLivre, c.AlturaUtil);
            (int, double) melhorP = (0, 0);
            foreach (double p in BitolasPele)
            {
                int n = Alojamento.Barras(asFace, A(p), nEsp);
                if (melhorP.Item1 == 0 || n * A(p) < melhorP.Item1 * A(melhorP.Item2) - 1e-9) melhorP = (n, p);
            }
            if (pelePad != null && pelePad.Quantidade * A(pelePad.Bitola) >= melhorP.Item1 * A(melhorP.Item2) - 1e-9 && pelePad.Quantidade >= nEsp)
                melhorP = (pelePad.Quantidade, pelePad.Bitola);
            var m8 = new PassoMemoria
            {
                Titulo = "8. Armadura de pele (NBR 6118, 17.3.5.2.3)",
                Linhas =
                {
                    $"h = {N(h, "0.#")} cm > 60 cm: 0,10 %·b·h = {N(asFace)} cm² por face, espaçamento ≤ d/3 e ≤ 20 cm → " +
                    $"{melhorP.Item1} ø{N(melhorP.Item2, "0.#")} por face.",
                },
            };
            if (c.ArmaduraInformada)
            {
                // D84: fica a pele digitada; a regra de detalhe da pele (verificações do desenho) diz se ela basta
                var necessaria = melhorP;
                melhorP = pelePad != null ? (pelePad.Quantidade, pelePad.Bitola) : (0, 0);
                m8.Linhas.Add(melhorP.Item1 > 0
                    ? $"Armadura informada: fica a pele da lista, {melhorP.Item1} ø{N(melhorP.Item2, "0.#")} por face = {N(melhorP.Item1 * A(melhorP.Item2))} cm²."
                    : "Armadura informada: a lista não tem pele.");
                if (melhorP.Item1 * A(melhorP.Item2) < asFace - 1e-9 || melhorP.Item1 < nEsp)
                    r.Avisos.Add($"Pele informada insuficiente: o cálculo pede {necessaria.Item1} ø{N(necessaria.Item2, "0.#")} por face " +
                                 $"({N(asFace)} cm² por face, espaçamento ≤ d/3 e ≤ 20 cm).");
            }
            r.Pele = melhorP;
            r.Memoria.Add(m8);
        }
        else if (pelePad != null) r.Pele = (pelePad.Quantidade, pelePad.Bitola);
    }
}
