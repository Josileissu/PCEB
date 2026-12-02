using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 13: estabilidade lateral (NBR 9062, 6.1.6) da peça sozinha — manuseio, montagem e, sem laje que trave o topo, serviço.
/// L é o comprimento da peça e bf a largura do topo (zona comprimida no vão); na seção U, a largura total (as duas paredes trabalham juntas).
/// </summary>
internal static class PassoEstabilidadeLateral
{
    public static void Executar(ContextoCalculoViga c)
    {
        var sec = c.SecaoPeca.Secao;
        bool u = sec != null && sec.Familia == FamiliaSecaoViga.U;
        double l = c.L, h = c.H, bf = u ? sec.B : c.LarguraTopo;
        if (!(bf > 0)) return;
        double esb = EstabilidadeLateral.Esbeltez(l, bf), ind = EstabilidadeLateral.Indice(l, h, bf);
        bool falha = !EstabilidadeLateral.Atende(l, h, bf);
        c.R.Memoria.Add(new PassoMemoria
        {
            Titulo = "13. Estabilidade lateral (NBR 9062, 6.1.6)",
            Linhas =
            {
                $"L/bf = {N(l, "0")}/{N(bf, "0.#")} = {N(esb, "0.0")} ≤ 50 e L·h/bf² = {N(l, "0")}·{N(h, "0.#")}/{N(bf, "0.#")}² = {N(ind, "0")} ≤ 500 " +
                $"(peça sozinha, bf = largura {(u ? "total da seção U" : "do topo")}): {(falha ? "não atende — verificar a instabilidade lateral no manuseio e na montagem" : "atende")}.",
            },
        });
        c.R.Verificacoes.Add(K("K48", "Estabilidade lateral", "Estabilidade lateral da peça: L/bf ≤ 50 e L·h/bf² ≤ 500",
            $"{N(esb, "0.0")} e {N(ind, "0")}", "≤ 50 e ≤ 500", falha, "NBR 9062, 6.1.6", SituacaoVerificacao.Conferir,
            "Alargue a mesa comprimida, trave a viga no manuseio e na montagem ou verifique a instabilidade lateral por processo rigoroso."));
    }
}
