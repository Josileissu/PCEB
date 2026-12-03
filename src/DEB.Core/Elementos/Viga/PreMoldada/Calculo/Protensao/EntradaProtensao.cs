using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>
/// Parâmetros da protensão por pré-tração que não estão no template da viga. Os valores de partida são os do protótipo da janela de
/// análise (camada de adaptação do motor de referência em JavaScript, fora do Git) e ficam editáveis pelo engenheiro.
/// </summary>
public sealed class EntradaProtensao
{
    /// <summary>Umidade relativa do ambiente (%), para a Tabela 8.1.</summary>
    public double Umidade { get; set; } = 70;
    /// <summary>Idade do concreto na liberação da protensão (dias): relaxação inicial (8.4.8) e t0 da Tabela 8.1.</summary>
    public double IdadeProtensaoDias { get; set; } = 1;
    /// <summary>Acomodação da ancoragem na cabeceira da pista (mm) e comprimento da pista (m): perda = δ·Ep/Lpista.</summary>
    public double AcomodacaoMm { get; set; } = 6;
    public double ComprimentoPistaM { get; set; } = 120;
    /// <summary>fptk (MPa) e Ep (GPa; 8.4.4: 200 GPa na falta de dados do fabricante). CP-190 RB.</summary>
    public double Fptk { get; set; } = 1900;
    public double EpGPa { get; set; } = 200;
    /// <summary>Relaxação baixa (RB); falso = relaxação normal (RN).</summary>
    public bool RelaxacaoBaixa { get; set; } = true;
    /// <summary>Nível de protensão (Tabela 13.4): 1 parcial, 2 limitada, 3 completa; 0 = pela classe de agressividade (pré-tração).</summary>
    public int Nivel { get; set; }
    /// <summary>Tensão admitida na armadura passiva que absorve a tração no ato (17.2.4.3.2 c): 250 MPa (nervurada) ou 150 MPa (lisa).</summary>
    public double SigmaAtoArmaduraMPa { get; set; } = 250;
    /// <summary>Carga de construção na concretagem da capa (kN/m², sobre a largura de influência); só com 2º estágio.</summary>
    public double CargaConstrucao { get; set; } = 1.0;
    /// <summary>Capa concretada com a viga escorada (as cargas da capa vão para a seção composta).</summary>
    public bool Escorado { get; set; }
    /// <summary>Coeficientes da verificação do ato (γp = 1,1, 17.2.4.3.2 a) e da combinação de construção (Tabela 11.1: 1,3 e 1,2).</summary>
    public double GamaPAto { get; set; } = 1.1;
    public double GamaGConstrucao { get; set; } = 1.3;
    public double GamaQConstrucao { get; set; } = 1.2;
    /// <summary>φ e εcs (‰) digitados; null = Tabela 8.1.</summary>
    public double? FluenciaManual { get; set; }
    public double? RetracaoManualPorMil { get; set; }
    /// <summary>Estações ao longo da peça (o motor de referência usa 400).</summary>
    public int Estacoes { get; set; } = 400;
    /// <summary>Seção do vão por vértices (cm: Y horizontal, Z a partir do fundo; D56); null = a do template (alma + aba).</summary>
    public List<(double Y, double Z)> ContornoVao { get; set; }
}

/// <summary>Armadura passiva considerada no cálculo da protensão: área e posição (cm da face), e a bitola (mm) para a fissuração.</summary>
public sealed class PassivaProtensao
{
    /// <summary>Armadura inferior (cm²) e a altura do CG dela a partir do fundo (cm).</summary>
    public double As { get; set; }
    public double YAs { get; set; } = 5;
    /// <summary>Armadura superior (cm²) e a distância do CG dela ao topo da peça pré-moldada (cm).</summary>
    public double AsSup { get; set; }
    public double CsSup { get; set; } = 4;
    public double BitolaMm { get; set; } = 12.5;
}

/// <summary>
/// Esforços característicos numa seção (kN·cm e kN; M positivo traciona a base, V pelas forças à esquerda, para cima +), separados
/// como no motor de referência: g1 = peso próprio da peça; gL = cargas permanentes na peça sozinha (laje, capa); g2 = permanentes
/// depois da capa; q = variável; qc = carga de construção (na peça sozinha).
/// </summary>
public readonly struct EsforcosProtensao
{
    public double Mg1 { get; }
    public double MgL { get; }
    public double Mg2 { get; }
    public double Mq { get; }
    public double Mqc { get; }
    public double Vg1 { get; }
    public double VgL { get; }
    public double Vg2 { get; }
    public double Vq { get; }
    public EsforcosProtensao(double mg1, double mgL, double mg2, double mq, double mqc, double vg1, double vgL, double vg2, double vq)
    { Mg1 = mg1; MgL = mgL; Mg2 = mg2; Mq = mq; Mqc = mqc; Vg1 = vg1; VgL = vgL; Vg2 = vg2; Vq = vq; }
}

/// <summary>Esforços de um modelo de ligação (rotulado ou semirrígido) para o cálculo da protensão.</summary>
public sealed class SolicitacoesProtensao
{
    public string Nome { get; set; } = "";
    /// <summary>Eixos dos apoios (cm da ponta esquerda).</summary>
    public double Xa { get; set; }
    public double Xb { get; set; }
    /// <summary>Fator de restrição αR de cada ponta (0 = rótula, 1 = engaste): os momentos hiperestáticos da protensão.</summary>
    public double AlfaRE { get; set; }
    public double AlfaRD { get; set; }
    /// <summary>Esforços em x; <c>lado</c> &lt; 0 = logo à esquerda, &gt; 0 = logo à direita (cortante nos apoios e nas pontuais).</summary>
    public Func<double, int, EsforcosProtensao> Em { get; set; }
    /// <summary>Largura de influência da laje (cm; 0 = desconhecida): mesa colaborante da capa e carga de construção.</summary>
    public double LarguraInfluencia { get; set; }
    /// <summary>
    /// Momento do peso próprio da peça ainda isostática (kN·cm), sobre os mesmos apoios: é o que vale no ato da protensão, quando
    /// a ligação ainda não existe. Nulo = o Mg1 de <see cref="Em"/> já é o isostático (modelo rotulado, viga biapoiada).
    /// </summary>
    public Func<double, double> Mg1Isostatico { get; set; }

    /// <summary>
    /// Esforços de um modelo da análise da viga (AnaliseViga): o caso PP (viga + laje, ambas uniformes) é repartido entre g1 (peso
    /// próprio) e gL (PP da laje) na proporção das cargas; CP vai para g2 e SC para q; a carga de construção é o PP na escala
    /// qc/PP (mesma estrutura, mesma distribuição).
    /// </summary>
    public static SolicitacoesProtensao DaAnalise(ResultadoAnaliseViga r, ModeloAnaliseViga m, double cargaConstrucaoKNm2)
    {
        double ppTot = r.Linear[CasoViga.PP], li = r.VaoInfluencia;
        double f1 = ppTot > 0 ? r.PPViga / ppTot : 1, fL = ppTot > 0 ? (ppTot - r.PPViga) / ppTot : 0;
        double qcLin = cargaConstrucaoKNm2 * li / 100;   // kN/m
        double fc = ppTot > 0 ? qcLin / ppTot : 0;
        var pp = Ordenar(m.Casos[CasoViga.PP]); var cp = Ordenar(m.Casos[CasoViga.CP]); var sc = Ordenar(m.Casos[CasoViga.SC]);
        // no ato a peça está sozinha na pista: o peso próprio sem a restrição da ligação (só muda no modelo com αR > 0)
        var iso = m.AlfaRE > 0 || m.AlfaRD > 0 ? new EstaticaViga(r.L, r.ApoioE, r.L - r.ApoioD, r.PPViga / 100) : null;
        return new SolicitacoesProtensao
        {
            Mg1Isostatico = iso != null ? iso.M : (Func<double, double>)null,
            Nome = m.Nome, Xa = r.ApoioE, Xb = r.L - r.ApoioD, AlfaRE = m.AlfaRE, AlfaRD = m.AlfaRD, LarguraInfluencia = li,
            Em = (x, lado) =>
            {
                double xl = lado < 0 ? x - 2e-3 : lado > 0 ? x + 2e-3 : x;
                double mpp = Interp(pp, x, p => p.M) * 100, mcp = Interp(cp, x, p => p.M) * 100, msc = Interp(sc, x, p => p.M) * 100;
                double vpp = Interp(pp, xl, p => p.V), vcp = Interp(cp, xl, p => p.V), vsc = Interp(sc, xl, p => p.V);
                return new EsforcosProtensao(f1 * mpp, fL * mpp, mcp, msc, fc * mpp, f1 * vpp, fL * vpp, vcp, vsc);
            },
        };
    }

    /// <summary>
    /// Viga biapoiada pelas cargas digitadas (o cálculo sem a análise, D40): g1 = peso próprio da peça, gL = capa sobre a viga,
    /// g2 = permanentes (com a aba e as concentradas G) e q = variáveis (com a aba e as concentradas Q).
    /// </summary>
    public static SolicitacoesProtensao Biapoiada(double L, double xa, double xb, double g1, double gL, double g2, double q,
        IEnumerable<CargaConcentrada> concentradas, double qcLinear)
    {
        var cs = (concentradas ?? Enumerable.Empty<CargaConcentrada>()).ToList();
        var e1 = new EstaticaViga(L, xa, xb, g1 / 100); var eL = new EstaticaViga(L, xa, xb, gL / 100);
        var e2 = new EstaticaViga(L, xa, xb, g2 / 100, cs.Select(c => (c.X, c.G)));
        var eq = new EstaticaViga(L, xa, xb, q / 100, cs.Select(c => (c.X, c.Q)));
        var ec = new EstaticaViga(L, xa, xb, qcLinear / 100);
        return new SolicitacoesProtensao
        {
            Nome = "Biapoiada", Xa = xa, Xb = xb,
            Em = (x, lado) =>
            {
                double xl = lado < 0 ? x - 1e-6 : x + 1e-6;
                return new EsforcosProtensao(e1.M(x), eL.M(x), e2.M(x), eq.M(x), ec.M(x), e1.V(xl), eL.V(xl), e2.V(xl), eq.V(xl));
            },
        };
    }

    private static List<PontoDiagrama> Ordenar(List<PontoDiagrama> l) => l.OrderBy(p => p.X).ToList();

    private static double Interp(List<PontoDiagrama> l, double x, Func<PontoDiagrama, double> f)
    {
        if (l.Count == 0) return 0;
        if (x <= l[0].X) return f(l[0]);
        if (x >= l[l.Count - 1].X) return f(l[l.Count - 1]);
        int lo = 0, hi = l.Count - 1;
        while (hi - lo > 1) { int md = (lo + hi) / 2; if (l[md].X <= x) lo = md; else hi = md; }
        double dx = l[hi].X - l[lo].X;
        return dx < 1e-12 ? f(l[hi]) : f(l[lo]) + (f(l[hi]) - f(l[lo])) * (x - l[lo].X) / dx;
    }
}
