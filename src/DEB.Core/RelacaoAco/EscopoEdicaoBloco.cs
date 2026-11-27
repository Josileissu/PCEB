using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.RelacaoAco;

/// <summary>
/// Atualização da RA com um bloco em edição (editor de bloco ou REFEDIT; pedido do usuário, 27/11/2026): só mudam as
/// relações que listam o bloco — a RA parcial dele (ARMRAPARCIAL/ARMRAASSOCIAR ou desenhada dentro dele) e as dos blocos que o
/// contêm. A RA do desenho inteiro (sem blocos) e as de outros blocos ficam como estão até a próxima atualização fora da edição.
/// </summary>
public static class EscopoEdicaoBloco
{
    /// <summary>O bloco em edição e os que o contêm, pelos caminhos de inserção das barras dele (cada caminho = blocos do topo até a barra).</summary>
    public static HashSet<string> Blocos(string bloco, IEnumerable<IEnumerable<string>> caminhos)
    {
        var r = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { bloco };
        foreach (var c in caminhos) r.UnionWith(c);
        return r;
    }

    /// <summary>A tabela com esse escopo (blocos que ela lista; vazio = desenho inteiro) muda com a edição do bloco?</summary>
    public static bool TabelaAfetada(ICollection<string> escopoTabela, ISet<string> blocosEmEdicao) =>
        escopoTabela.Count > 0 && escopoTabela.Any(blocosEmEdicao.Contains);
}
