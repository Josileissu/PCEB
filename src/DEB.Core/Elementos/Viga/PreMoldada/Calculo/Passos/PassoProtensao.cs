using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Chamadas ao cálculo da protensão (D55, <see cref="CalculoProtensao"/>): a 1ª passada com a passiva do padrão (antes da flexão), a
/// 2ª com a armadura proposta (depois do içamento) e a junção da memória, das verificações e dos avisos dela no fim.
/// </summary>
internal static class PassoProtensao
{
    /// <summary>Esforços por modelo e o cálculo com a armadura passiva do padrão.</summary>
    public static void PrimeiraPassada(ContextoCalculoViga c)
    {
        if (!c.Protendida) return;
        var r = c.R; var cargas = c.Cargas; var analise = c.Analise; var protensao = c.EntradaProtensao;
        c.SolicitacoesProtensao = analise != null
            ? analise.Modelos.Select(m => SolicitacoesProtensao.DaAnalise(analise, m, protensao.CargaConstrucao)).ToList()
            : new List<SolicitacoesProtensao>
            {
                SolicitacoesProtensao.Biapoiada(c.L, c.Xa, c.Xb, r.G1, r.GCapa, cargas.G + c.NAba * cargas.GAba, cargas.Q + c.NAba * cargas.QAba,
                    cargas.Concentradas, protensao.CargaConstrucao * (c.B + 100) / 100),
            };
        c.ProtensaoPadrao = CalculoProtensao.Calcular(c.V, c.SolicitacoesProtensao,
            PassivaDoPadrao(c.Padrao, c.B, c.H, c.CobFundo, c.CobTopo, c.BitolaEstriboPadrao), cargas.FckCapa, protensao, c.Coef, c.Catalogo);
    }

    /// <summary>Protensão com a armadura proposta (inferior, superior ou porta-estribo); o MRd passa a ser o dela.</summary>
    public static void ComArmaduraProposta(ContextoCalculoViga c)
    {
        if (!c.Protendida) return;
        var r = c.R; var padrao = c.Padrao;
        double h = c.H, capa = c.Capa, phiTcm = c.BitolaEstriboCm;
        double phiIn = r.Inferior?.Bitola ?? padrao.Where(l => l.Inferior).Select(l => l.Bitola).DefaultIfEmpty(12.5).Max();
        double asSupProp = !c.SuperiorNaPeca ? c.AsPortaEstribo : System.Math.Max(c.AsSupPadrao, r.Superior.N * A(r.Superior.Bitola));
        double phiSupP = !c.SuperiorNaPeca ? c.PortaEstriboBitola : r.Superior.Bitola;
        var pas = new PassivaProtensao
        {
            As = r.Inferior?.Area ?? padrao.Where(l => l.Inferior).Sum(l => l.Quantidade * A(l.Bitola)),
            YAs = r.Inferior != null ? h - r.Inferior.D : c.CobFundo + phiTcm + phiIn / 20,
            AsSup = asSupProp, CsSup = c.CobTopo + phiTcm + phiSupP / 20, BitolaMm = phiIn,
        };
        var rp = CalculoProtensao.Calcular(c.V, c.SolicitacoesProtensao, pas, c.Cargas.FckCapa, c.EntradaProtensao, c.Coef, c.Catalogo);
        c.ProtensaoFinal = rp;
        r.Protensao = rp;
        if (rp.Modelos.Count > 0) r.MRd = rp.Modelos.Min(m => m.MRdMeio);
    }

    /// <summary>Memória, verificações e avisos da protensão no fim dos da viga.</summary>
    public static void Juntar(ContextoCalculoViga c)
    {
        var rp = c.ProtensaoFinal;
        if (rp == null) return;
        var r = c.R;
        r.Memoria.AddRange(rp.Memoria);
        r.Verificacoes.AddRange(rp.Verificacoes);
        foreach (var a in rp.Avisos) if (!r.Avisos.Contains(a)) r.Avisos.Add(a);
    }

    /// <summary>Armadura passiva do padrão do template para a 1ª passada da protensão: inferior (CG da 1ª camada) e superior + construtiva.</summary>
    private static PassivaProtensao PassivaDoPadrao(List<LinhaLongViga> padrao, double b, double h, double cobF, double cobT, double phiT)
    {
        var inf = padrao.Where(l => l.Inferior).ToList();
        var sup = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior || l.Funcao == TemplateVigaPreMoldada.FConstrutiva).ToList();
        double phiI = inf.Select(l => l.Bitola).DefaultIfEmpty(12.5).Max(), phiS = sup.Select(l => l.Bitola).DefaultIfEmpty(10).Max();
        return new PassivaProtensao
        {
            // CG da 1ª camada nas posições reais (D63, item 4: bitolas compostas e feixes); a largura não muda o y
            As = inf.Sum(l => l.Quantidade * A(l.Bitola)),
            YAs = TemplateVigaPreMoldada.CgInferior(padrao, h, cobF, cobT, 0, phiT) ?? cobF + phiT / 10 + phiI / 20,
            AsSup = sup.Sum(l => l.Quantidade * A(l.Bitola)), CsSup = cobT + phiT / 10 + phiS / 20, BitolaMm = phiI,
        };
    }
}
