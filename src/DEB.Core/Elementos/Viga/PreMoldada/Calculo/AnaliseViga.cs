using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Analise.Barras;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Pecas;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

// =====================================================================================================================
// Análise da viga pré-moldada no CAD (25/11/2026): modelo de barras da peça (seções do dente, do vão e da aba, as mesmas do
// detalhamento), cargas por caso (PP, CP, SC) da viga e da laje, cargas pontuais e DOIS modelos de ligação — rotulado e
// semirrígido (fator de restrição αR, NBR 9062) — para a envoltória conservadora. Resolve com o SolverBarras do núcleo
// (dentro do programa; a conferência externa é feita com PyNite/OpenSees). Unidades internas: cm, kN.
// =====================================================================================================================

/// <summary>Casos de carga da viga: peso próprio, permanente e sobrecarga (variável).</summary>
public enum CasoViga { PP, CP, SC }

/// <summary>Carga de laje por área sobre a viga: valor (kN/m²) × vão de influência (m, o vão inteiro) = carga linear (kN/m).</summary>
public sealed class CargaLaje
{
    public double Valor { get; set; }
    public double VaoInfluencia { get; set; }
    public double Linear => Valor * VaoInfluencia;
}

/// <summary>Entrada da análise: o que o engenheiro digita (valores característicos, kN e m).</summary>
public sealed class EntradaAnaliseViga
{
    public CargaLaje LajePP { get; set; } = new CargaLaje();
    public CargaLaje LajeCP { get; set; } = new CargaLaje();
    public CargaLaje LajeSC { get; set; } = new CargaLaje();
    /// <summary>Permanente e sobrecarga da própria viga (kN/m); o peso próprio é calculado.</summary>
    public double VigaCP { get; set; }
    public double VigaSC { get; set; }
    /// <summary>Cargas pontuais (x em cm da ponta esquerda): G vai para o caso CP, Q para o SC.</summary>
    public List<CargaConcentrada> Pontuais { get; set; } = new List<CargaConcentrada>();
    /// <summary>Distância da ponta ao eixo do apoio (cm); 0 = na ponta da viga (o desenho do modelo; a favor da segurança).</summary>
    public double ApoioE { get; set; }
    public double ApoioD { get; set; }
    /// <summary>Modelo rotulado (αR = 0) na envoltória.</summary>
    public bool Rotulado { get; set; } = true;
    /// <summary>Modelo semirrígido na envoltória, com o fator de restrição à rotação de cada ponta (0 &lt; αR ≤ 1; 1 = engaste).</summary>
    public bool Semirrigido { get; set; } = true;
    public double AlfaRE { get; set; } = 0.10;
    public double AlfaRD { get; set; } = 0.10;
    /// <summary>
    /// Rigidez secante da viga, (EI)sec = fator·Eci·Ic (NBR 6118, 15.7.3: 0,4 nas vigas com As' ≠ As; 0,5 com As' = As). É a do
    /// αR da NBR 9062 e a das barras no modelo dos esforços.
    /// </summary>
    public double FatorRigidezSecante { get; set; } = 0.4;
    /// <summary>
    /// Tipologia da ligação viga-pilar da NBR 9062:2017, Tabela 1 ("1"…"5", "6B", "6L"; vazio = não conferir) — D76: com o 2º estágio,
    /// o αR que a negativa proposta na capa dá é conferido contra o adotado (K52). Vale para as duas pontas.
    /// </summary>
    public string LigacaoTipologia { get; set; } = "";
    /// <summary>La da Tabela 1 (cm): distância da face do pilar ao centro de giro no apoio da viga (a região da ligação, 5.1.2.10).</summary>
    public double LigacaoLa { get; set; }
    /// <summary>ϕ da Tabela 1 (mm): diâmetro equivalente da negativa, média ponderada das barras dentro e fora do pilar.</summary>
    public double LigacaoPhi { get; set; } = 12.5;
    /// <summary>
    /// Como a negativa da capa passa pela ligação (D79-b, 07/12/2026): "continua" (barra contínua sobre o apoio, padrão), "traspasse"
    /// (emenda por traspasse sobre o apoio: a barra avança ℓ0t além da ponta, NBR 6118 9.5.2.2) ou "luva" (emenda por luva na ligação).
    /// </summary>
    public string LigacaoContinuidade { get; set; } = ContinuidadeNegativa.Continua;
    /// <summary>
    /// Torção de equilíbrio pela laje apoiada na aba (NBR 6118, 17.5.1): ligada, a carga da laje vai para a aba (fora do eixo da
    /// alma) no dimensionamento; desligada, entra no eixo. Não muda a flexão da análise.
    /// </summary>
    public bool Torcao { get; set; } = true;
    /// <summary>fck do concreto da capa (2º estágio, MPa), para a ligação viga–capa (NBR 9062 6.3).</summary>
    public double FckCapa { get; set; } = 25;
    /// <summary>
    /// Seção do vão medida por vértices (D56, janela de análise; cm: Y horizontal, Z a partir do fundo), no lugar da alma + aba do
    /// template: entra na rigidez das barras do vão e no peso próprio. Os dentes continuam pelo template (b × altura do dente).
    /// null = a seção do template.
    /// </summary>
    public List<(double Y, double Z)> ContornoVao { get; set; }
    /// <summary>
    /// Seção variável ao longo da peça (D57, terça T com as pontas cheias): contorno em x (cm, mesmo sistema de <see cref="ContornoVao"/>);
    /// null = a do vão em todo o comprimento. Não vai para o JSON: quem prepara o cálculo (<c>DadosVigaJanela.PrepararCalculo</c>) monta.
    /// </summary>
    public Func<double, List<(double Y, double Z)>> ContornoEm { get; set; }
    /// <summary>
    /// Onde a seção variável muda de trecho (cm; terça T: fim da ponta cheia e fim da transição, nas duas pontas): viram nós do modelo e
    /// divisas dos trechos desenhados. Montado junto com <see cref="ContornoEm"/> (não vai para o JSON).
    /// </summary>
    public List<double> CortesSecao { get; set; }

    // ---- opções da D57 (ligáveis por viga; desligadas = o cálculo de antes)
    /// <summary>Flexão oblíqua (D57): confere o ELU pela integração biaxial do polígono com a linha neutra inclinada (NBR 6118, 17.2).</summary>
    public bool FlexaoObliqua { get; set; }
    /// <summary>Cargas laterais características (kN/m; horizontais, no plano da seção: vento, componente do telhado), para a oblíqua.</summary>
    public double LateralG { get; set; }
    public double LateralQ { get; set; }
    /// <summary>
    /// Torção da seção (D57): as cargas verticais pelo CG com a excentricidade até o centro de torção, calculado pelo polígono
    /// (<see cref="Secoes.SecaoViga.CentroTorcao"/>; decisão do engenheiro, 27/11/2026: não é mais digitada).
    /// </summary>
    public bool TorcaoSecao { get; set; }
    /// <summary>
    /// Estágios de construção no concreto armado (D57): a peça sozinha (sem solidarização com a capa) recebe o peso próprio, a capa e o
    /// peso da laje; a seção composta recebe o resto (CP e SC).
    /// </summary>
    public bool Estagios { get; set; }
}

/// <summary>Ponto dos diagramas: x (cm), momento fletor (kN·m, positivo = tração embaixo), cortante (kN, forças à esquerda, para
/// cima +) e deslocamento vertical (cm, para baixo +).</summary>
public readonly struct PontoDiagrama
{
    public double X { get; }
    public double M { get; }
    public double V { get; }
    public double Flecha { get; }
    public PontoDiagrama(double x, double m, double v, double f) { X = x; M = m; V = v; Flecha = f; }
}

/// <summary>Um modelo de ligação (rotulado ou semirrígido) resolvido: diagramas por caso e das combinações.</summary>
public sealed class ModeloAnaliseViga
{
    public string Nome { get; set; } = "";
    public double AlfaRE { get; set; }
    public double AlfaRD { get; set; }
    /// <summary>Rigidez à rotação das ligações (kN·m/rad); 0 = rótula, infinito = engaste.</summary>
    public double RsecE { get; set; }
    public double RsecD { get; set; }
    public Dictionary<CasoViga, List<PontoDiagrama>> Casos { get; } = new Dictionary<CasoViga, List<PontoDiagrama>>();
    /// <summary>
    /// O caso PP com a viga ainda isostática (sem as molas), nas mesmas estações: é o que a peça protendida recebe antes de a ligação
    /// existir (D69). Nulo no modelo rotulado, em que o PP de <see cref="Casos"/> já é esse.
    /// </summary>
    public List<PontoDiagrama> PPIsostatico { get; set; }
    /// <summary>Reações verticais características por caso (kN): esquerda e direita.</summary>
    public Dictionary<CasoViga, (double E, double D)> Reacoes { get; } = new Dictionary<CasoViga, (double, double)>();
    /// <summary>ELU, combinação normal: γg·(PP + CP) + γq·SC.</summary>
    public List<PontoDiagrama> Elu { get; } = new List<PontoDiagrama>();
    /// <summary>ELS quase permanente: PP + CP + ψ2·SC (flecha elástica imediata: Ecs·Ic, a mesma rigidez das ligações).</summary>
    public List<PontoDiagrama> Els { get; } = new List<PontoDiagrama>();
    /// <summary>Flecha com fissuração (Branson) e fluência (αf), quase permanente: x (cm), δ (cm, para baixo +). Vazia sem armadura inferior.</summary>
    public List<(double X, double Flecha)> FlechaTotal { get; } = new List<(double, double)>();
    /// <summary>Momento do ELS quase permanente (kN·m) e a inércia equivalente de Branson (cm⁴).</summary>
    public double Ma { get; set; }
    public double Ie { get; set; }
}

/// <summary>Envoltória dos modelos no ELU: em cada x, o maior e o menor momento e cortante.</summary>
public readonly struct PontoEnvoltoria
{
    public double X { get; }
    public double MMax { get; }
    public double MMin { get; }
    public double VMax { get; }
    public double VMin { get; }
    public PontoEnvoltoria(double x, double mMax, double mMin, double vMax, double vMin) { X = x; MMax = mMax; MMin = mMin; VMax = vMax; VMin = vMin; }
}

public sealed class ResultadoAnaliseViga
{
    public double L { get; set; }
    public double ApoioE { get; set; }
    public double ApoioD { get; set; }
    public double Vao => L - ApoioE - ApoioD;
    /// <summary>
    /// Peso próprio médio da peça (kN/m), calculado: a média do que o modelo aplica por trecho (<see cref="PPTrechos"/>), igual a
    /// volume × peso específico / L. Na viga prismática é a própria carga uniforme.
    /// </summary>
    public double PPViga { get; set; }
    /// <summary>
    /// Peso próprio da viga aplicado por trecho de seção (kN/m; D59, 27/11/2026): área do trecho × peso específico (+ ressalto, uniforme),
    /// um valor por trecho de <see cref="Trechos"/> (dente, aba, ponta cheia, transição e vão da terça…). Na transição da terça, a média
    /// do trecho (a área varia ao longo dele).
    /// </summary>
    public List<double> PPTrechos { get; } = new List<double>();
    /// <summary>O peso próprio varia entre os trechos (a folha e a memória mostram por trecho).</summary>
    public bool PPPorTrecho => PPTrechos.Count > 1 && PPTrechos.Max() - PPTrechos.Min() > 1e-6;
    /// <summary>Carga linear total por caso (kN/m): viga + laje.</summary>
    public Dictionary<CasoViga, double> Linear { get; } = new Dictionary<CasoViga, double>();
    /// <summary>Trechos de seção do modelo: x inicial, x final e a descrição (dente, vão, com aba…).</summary>
    public List<(double X0, double X1, string Secao, double A, double I)> Trechos { get; } = new List<(double, double, string, double, double)>();
    /// <summary>
    /// Contorno de cada trecho de <see cref="Trechos"/> (y horizontal, z a partir do fundo): o polígono que a análise usou no meio do
    /// trecho — o desenho das seções do modelo sai daqui (D57: o que se desenha é o que se calcula).
    /// </summary>
    public List<List<(double Y, double Z)>> ContornosTrechos { get; } = new List<List<(double Y, double Z)>>();
    /// <summary>Módulos (kN/cm²): Eci, Ecs; (EI)sec da seção do vão (kN·cm²) e o fator usado.</summary>
    public double Eci { get; set; }
    public double Ecs { get; set; }
    public double EIsec { get; set; }
    public double FatorRigidezSecante { get; set; }
    /// <summary>Ligação para a conferência do αR (D76): tipologia da Tabela 1 da NBR 9062, La (cm) e ϕ (mm); vazio = não conferir.</summary>
    public string LigacaoTipologia { get; set; } = "";
    public double LigacaoLa { get; set; }
    public double LigacaoPhi { get; set; }
    public string LigacaoContinuidade { get; set; } = ContinuidadeNegativa.Continua;
    /// <summary>ELS: inércia bruta do vão (cm⁴), momento de fissuração (kN·m), armaduras do template (cm²) e αf.</summary>
    public double Ic { get; set; }
    public double Mr { get; set; }
    public double As { get; set; }
    public double AsLinha { get; set; }
    public double AlfaF { get; set; }
    /// <summary>Maior vão de influência das cargas de laje (cm; 0 = sem laje): largura de influência da viga (mesa colaborante e carga de
    /// construção da protensão).</summary>
    public double VaoInfluencia { get; set; }
    public List<ModeloAnaliseViga> Modelos { get; } = new List<ModeloAnaliseViga>();
    public List<PontoEnvoltoria> Envoltoria { get; } = new List<PontoEnvoltoria>();
    public List<string> Avisos { get; } = new List<string>();

    public double MdMax => Envoltoria.Count == 0 ? 0 : Envoltoria.Max(p => p.MMax);
    public double MdMin => Envoltoria.Count == 0 ? 0 : Envoltoria.Min(p => p.MMin);
    public double VdMax => Envoltoria.Count == 0 ? 0 : Envoltoria.Max(p => Math.Max(Math.Abs(p.VMax), Math.Abs(p.VMin)));
}

public static class AnaliseViga
{
    /// <summary>
    /// Rigidez à rotação da ligação (kN·cm/rad) pelo fator de restrição αR da NBR 9062 (5.1.2.3):
    /// αR = [1 + 3·(EI)sec/(Rsec·Lef)]⁻¹ ⇒ Rsec = 3·(EI)sec/(Lef·(1/αR − 1)). αR = 0: rótula (0); αR = 1: engaste (infinito).
    /// </summary>
    public static double RsecPorAlfaR(double alfaR, double EI, double lef)
    {
        if (alfaR <= 0) return 0;
        if (alfaR >= 1) return double.PositiveInfinity;
        return 3 * EI / (lef * (1 / alfaR - 1));
    }

    /// <summary>
    /// Área (cm²), CG (cm, a partir do fundo da seção) e inércia (cm⁴) da seção da viga em x: alma (do dente ou cheia) + aba. Fonte única
    /// (D57): a integração no contorno de <see cref="ContornoSecao"/>, o mesmo polígono das seções desenhadas e do cálculo.
    /// </summary>
    public static (double A, double Zg, double I, string Nome) Secao(double x, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba)
    {
        bool denteE = e.TemDente && x < e.CompDente - 1e-6, denteD = d.TemDente && x > L - d.CompDente + 1e-6;
        double recorte = denteE ? e.Recorte(h) : denteD ? d.Recorte(h) : 0;
        string nome = denteE || denteD ? $"dente {b:0.#}×{h - recorte:0.#}" : $"{b:0.#}×{h:0.#}";
        if (aba.Em(x) && aba.Base + aba.Altura > recorte + 1e-6) nome += aba.Lados == 2 ? " + 2 abas" : " + aba";
        var s = new SecaoPoligonal { Contorno = ContornoSecao(x, b, h, L, e, d, aba) };
        double zg = s.CG.Z;
        return (s.Area, zg, s.Iy, nome);
    }

    /// <summary>
    /// Cargas do dimensionamento (CalculoViga) pela entrada da análise: CP e SC da viga no eixo; a laje na ABA quando a viga tem aba
    /// de laje (é onde ela apoia; por lado: o total dividido pelos lados), senão no eixo; as pontuais iguais. A opção de torção só liga
    /// e desliga a torção (a aba e a suspensão são dimensionadas sempre). O PP da viga é do cálculo.
    /// </summary>
    public static CargasViga CargasParaCalculo(EntradaAnaliseViga ent, ValoresTemplate v, IReadOnlyList<TipoDente> catalogo = null)
    {
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        double h = v.Numero("H"), L = v.Numero("L");
        var av = new List<string>();
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, av),
            TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, av), av);
        double gLaje = ent.LajePP.Linear + ent.LajeCP.Linear, qLaje = ent.LajeSC.Linear;
        var c = new CargasViga
        {
            G = ent.VigaCP, Q = ent.VigaSC, Concentradas = ent.Pontuais.ToList(), Torcao = ent.Torcao, FckCapa = ent.FckCapa,
            FlexaoObliqua = ent.FlexaoObliqua, LateralG = ent.LateralG, LateralQ = ent.LateralQ, TorcaoSecao = ent.TorcaoSecao,
            Estagios = ent.Estagios, GLaje = ent.LajePP.Linear,
        };
        if (aba.Existe && !aba.Consolo) { c.GAba = gLaje / aba.Lados; c.QAba = qLaje / aba.Lados; }
        else { c.G += gLaje; c.Q += qLaje; }
        return c;
    }

    /// <summary>Contorno da seção em x (y horizontal, z do fundo da viga), alma + aba, para o desenho das seções do modelo.</summary>
    public static List<(double Y, double Z)> ContornoSecao(double x, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba)
    {
        bool denteE = e.TemDente && x < e.CompDente - 1e-6, denteD = d.TemDente && x > L - d.CompDente + 1e-6;
        double rc = denteE ? e.Recorte(h) : denteD ? d.Recorte(h) : 0;
        bool comAba = aba.Em(x) && aba.Base + aba.Altura > rc + 1e-6;
        double z1 = aba.Base + aba.Altura, zc0 = Math.Max(aba.Base, rc), zcp = Math.Max(z1 - aba.AltPonta, rc);
        var c = new List<(double, double)> { (0, rc), (b, rc) };
        if (comAba && aba.Direita) c.AddRange(new[] { (b, zc0), (b + aba.Largura, zcp), (b + aba.Largura, z1), (b, z1) });
        c.Add((b, h)); c.Add((0, h));
        if (comAba && aba.Esquerda) c.AddRange(new[] { (0, z1), (-aba.Largura, z1), (-aba.Largura, zcp), (0, zc0) });
        // sem pontos repetidos (aba rente ao recorte)
        return c.Where((p, i) => i == 0 || Math.Abs(p.Item1 - c[i - 1].Item1) > 1e-6 || Math.Abs(p.Item2 - c[i - 1].Item2) > 1e-6).ToList();
    }

    /// <summary>O contorno digitado, se for um polígono com área (pelo menos 3 vértices); senão null (vale o template).</summary>
    public static SecaoPoligonal PoligonoValido(IList<(double Y, double Z)> contorno)
    {
        if (contorno == null || contorno.Count < 3) return null;
        double z0 = contorno.Min(p => p.Z);
        var s = new SecaoPoligonal { Contorno = contorno.Select(p => (p.Y, p.Z - z0)).ToList() };
        return s.Area > 1e-6 ? s : null;
    }

    /// <summary>
    /// Seção em x com a seção do vão digitada (polígono) no lugar da alma + aba. No dente: sem polígono, a do template; com polígono, a caixa
    /// dele (largura total × altura do dente, sem aba) — como a folha e o 3D desenham o dente na seção poligonal (D57).
    /// </summary>
    public static (double A, double Zg, double I, string Nome) SecaoEm(double x, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba,
        SecaoPoligonal poli)
    {
        bool dente = e.TemDente && x < e.CompDente - 1e-6 || d.TemDente && x > L - d.CompDente + 1e-6;
        if (poli == null) return Secao(x, b, h, L, e, d, aba);
        if (dente) return Secao(x, poli.B, poli.H, L, e, d, new AbaViga());
        return (poli.Area, poli.CG.Z, poli.Iy, "poligonal");
    }

    /// <summary>Contorno que a análise usa em x (o mesmo de <see cref="SecaoEm"/>): o polígono fora dos dentes; no dente e sem polígono, o do template.</summary>
    public static List<(double Y, double Z)> ContornoEm(double x, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba, SecaoPoligonal poli)
    {
        bool dente = e.TemDente && x < e.CompDente - 1e-6 || d.TemDente && x > L - d.CompDente + 1e-6;
        if (poli == null) return ContornoSecao(x, b, h, L, e, d, aba);
        if (dente) return ContornoSecao(x, poli.B, poli.H, L, e, d, new AbaViga());
        return poli.Contorno.ToList();
    }

    /// <summary>
    /// Rótulo curto da seção poligonal num trecho (desenho e memória): família pelo gerador do template quando ele é o mesmo polígono
    /// (terça: ponta cheia, transição ou vão), senão pelo reconhecimento; mais a caixa (largura × altura).
    /// </summary>
    public static string RotuloPoligono(SecaoPoligonal p, Secoes.SecaoViga doTemplate)
    {
        string caixa = $"{Fmt.Virgula(p.B, "0.#")}×{Fmt.Virgula(p.H, "0.#")}";
        Secoes.FamiliaSecaoViga fam; double ench = 0;
        if (doTemplate != null && Math.Abs(doTemplate.Area - p.Area) <= 1e-3 * Math.Max(1, p.Area)) { fam = doTemplate.Familia; ench = doTemplate.Parametro("enchimento"); }
        else
        {
            try { fam = Secoes.SecaoViga.Reconhecer(p).Familia; }
            catch (ArgumentException) { fam = Secoes.FamiliaSecaoViga.Poligonal; }
        }
        switch (fam)
        {
            case Secoes.FamiliaSecaoViga.Retangular: return caixa;
            case Secoes.FamiliaSecaoViga.I: return "I " + caixa;
            case Secoes.FamiliaSecaoViga.U: return "calha U " + caixa;
            case Secoes.FamiliaSecaoViga.T: return "T " + caixa;
            case Secoes.FamiliaSecaoViga.TercaT: return (ench >= 1 - 1e-9 ? "ponta cheia " : ench > 1e-9 ? "transição " : "terça T ") + caixa;
            default: return "poligonal " + caixa;
        }
    }

    /// <summary>Volume (m³) com a seção do vão poligonal: o polígono entre os dentes e, nos dentes, b × altura do dente (b, h = a caixa do polígono).</summary>
    public static double VolumePoligonal(SecaoPoligonal poli, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d) =>
        (poli.Area * (L - e.CompDente - d.CompDente) + b * e.AlturaPonta(h) * e.CompDente + b * d.AlturaPonta(h) * d.CompDente) / 1e6;

    /// <summary>Volume (m³) com a seção variável ao longo da peça (D57): a área integrada entre os dentes (Simpson, 200 trechos) e, nos dentes, b × altura do dente.</summary>
    public static double VolumeVariavel(Func<double, SecaoPoligonal> secaoEm, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d)
    {
        double x0 = e.CompDente, x1 = L - d.CompDente;
        int n = 200;
        double dx = (x1 - x0) / n, s = 0;
        for (int i = 0; i <= n; i++) s += (i == 0 || i == n ? 1 : i % 2 == 1 ? 4 : 2) * secaoEm(x0 + i * dx).Area;
        return (s * dx / 3 + b * e.AlturaPonta(h) * e.CompDente + b * d.AlturaPonta(h) * d.CompDente) / 1e6;
    }

    /// <summary>Começo do aviso do peso da laje antes da capa (a memória das cargas, passo A2, repete o aviso).</summary>
    public const string InicioAvisoPesoLaje = "Peso da laje antes da capa:";

    /// <summary>
    /// Aviso (D73, 03/12/2026; item A1.2 da análise crítica) quando a viga tem 2º estágio (capa), o peso próprio da laje (PP,laje) é zero e há
    /// permanente de laje (CP,laje): a sequência de construção só põe na peça isolada o que vem em PP,laje — CP,laje vai para a seção composta
    /// e para a ligação. Não muda o cálculo. null = sem aviso.
    /// </summary>
    public static string AvisoPesoLajeAntesDaCapa(ValoresTemplate v, EntradaAnaliseViga ent)
    {
        if (v == null || ent == null) return null;
        bool capa = TemplateVigaPreMoldada.Capa(v) > 0 && !TemplateVigaPreMoldada.CapaIgnoradaNaCalha(v);
        if (!capa || Math.Abs(ent.LajePP.Linear) > 1e-9 || !(ent.LajeCP.Linear > 1e-9)) return null;
        return $"{InicioAvisoPesoLaje} a viga tem capa (2º estágio), o peso próprio da laje (PP,laje) está zerado e há carga permanente de laje " +
               $"(CP,laje = {Fmt.Virgula(ent.LajeCP.Linear, "0.##")} kN/m). Pela sequência de construção, CP,laje atua na seção composta e na " +
               "ligação; só PP,laje carrega a peça isolada antes da capa endurecer. Se a CP,laje inclui o peso da laje, ponha esse peso no campo " +
               "PP,laje (deixe em CP,laje só o que vem depois da capa: revestimento, forro, alvenaria).";
    }

    public static ResultadoAnaliseViga Rodar(ValoresTemplate v, EntradaAnaliseViga ent, CoeficientesViga k = null, IReadOnlyList<TipoDente> catalogo = null)
    {
        k ??= new CoeficientesViga();
        ent ??= new EntradaAnaliseViga();
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        var avisos = new List<string>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, avisos);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, avisos);
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, avisos);
        var ress = TemplateVigaPreMoldada.LerRessalto(v, b, h, avisos);
        double gc = v.Numero("PesoEspecifico") > 0 ? v.Numero("PesoEspecifico") / 100 : 25;   // kN/m³
        double fck = v.Numero("Fck");
        var matEls = MaterialBarra.Concreto(fck, k.AlfaE, gc);   // Ecs: flecha
        double eci = (fck <= 50 ? k.AlfaE * 5600 * Math.Sqrt(fck) : 21500 * k.AlfaE * Math.Pow(fck / 10 + 1.25, 1.0 / 3)) / 10;   // kN/cm²
        double fator = ent.FatorRigidezSecante > 0 ? ent.FatorRigidezSecante : 0.4;
        var matSec = new MaterialBarra { E = fator * eci, G = fator * eci / 2.4, Peso = matEls.Peso, Descricao = $"(EI)sec = {fator:0.##}·Eci·Ic" };

        var r = new ResultadoAnaliseViga { L = L, Eci = eci, Ecs = matEls.E, FatorRigidezSecante = fator,
            LigacaoTipologia = ent.LigacaoTipologia ?? "", LigacaoLa = ent.LigacaoLa, LigacaoPhi = ent.LigacaoPhi,
            LigacaoContinuidade = ContinuidadeNegativa.Normalizar(ent.LigacaoContinuidade) };
        // seção poligonal guardada no detalhamento (D57): a do template, quando a entrada não trouxe o contorno
        if (ent.ContornoVao == null && TemplateVigaPreMoldada.SecaoPoligonalEm(v) is { } spT)
        {
            ent.ContornoVao = TemplateVigaPreMoldada.ContornoCentrado(spT);
            if (spT.Familia == Secoes.FamiliaSecaoViga.TercaT)
            {
                ent.ContornoEm = x => TemplateVigaPreMoldada.ContornoCentrado(TemplateVigaPreMoldada.SecaoPoligonalEm(v, x));
                ent.CortesSecao = Secoes.SecaoViga.CortesTercaT(spT.Parametros, L);
            }
        }
        var poli = PoligonoValido(ent.ContornoVao);
        // seção variável (D57): o contorno em cada x; sem ela, o do vão
        Func<double, SecaoPoligonal> poliEm = ent.ContornoEm != null && poli != null ? (x => PoligonoValido(ent.ContornoEm(x)) ?? poli) : (Func<double, SecaoPoligonal>)(_ => poli);
        // rótulo de cada trecho (o polígono do template no mesmo x, se for o mesmo, dá a família)
        string Rotulo(double x, SecaoPoligonal p)
        {
            Secoes.SecaoViga sv = null;
            try { sv = TemplateVigaPreMoldada.SecaoPoligonalEm(v, x); } catch (ArgumentException) { }
            return RotuloPoligono(p, sv);
        }
        r.ApoioE = Math.Max(0, ent.ApoioE);
        r.ApoioD = Math.Max(0, ent.ApoioD);
        double xa = r.ApoioE, xb = L - r.ApoioD;
        if (xb - xa < 1) throw new ArgumentException("Vão de cálculo nulo: confira os apoios.");
        if (ress.VolumeCm3(L) > 0) r.Avisos.Add("Ressalto: entra no peso próprio, não na rigidez do modelo.");
        // D73 (A1.2 da análise crítica): com capa, o peso da laje só entra na peça isolada se vier em PP,laje
        if (AvisoPesoLajeAntesDaCapa(v, ent) is { } avLaje) r.Avisos.Add(avLaje);
        r.Linear[CasoViga.CP] = ent.VigaCP + ent.LajeCP.Linear;
        r.Linear[CasoViga.SC] = ent.VigaSC + ent.LajeSC.Linear;
        r.VaoInfluencia = Math.Max(Math.Max(ent.LajePP.VaoInfluencia, ent.LajeCP.VaoInfluencia), ent.LajeSC.VaoInfluencia) * 100;
        foreach (var p in ent.Pontuais.Where(p => p.X < 0 || p.X > L))
            r.Avisos.Add($"Carga pontual em x = {Fmt.Virgula(p.X, "0.#")} cm fica fora da viga: ignorada.");
        var pontuais = ent.Pontuais.Where(p => p.X >= 0 && p.X <= L).ToList();

        // ---- estações: pontas, apoios, mudanças de seção, cargas pontuais, mais a subdivisão (no máximo L/40 por barra)
        var xs = new List<double> { 0, L, xa, xb };
        if (e.TemDente) xs.Add(e.CompDente);
        if (d.TemDente) xs.Add(L - d.CompDente);
        if (aba.Existe) { xs.Add(aba.Ini); xs.Add(aba.Fim); }
        if (poli != null && ent.ContornoEm != null && ent.CortesSecao != null) xs.AddRange(ent.CortesSecao);   // seção variável: um nó em cada mudança
        xs.AddRange(pontuais.Select(p => p.X));
        xs = xs.Where(x => x >= -1e-6 && x <= L + 1e-6).Select(x => Math.Round(x, 3)).Distinct().OrderBy(x => x).ToList();
        double passo = L / 40;
        var est = new List<double>();
        for (int i = 0; i < xs.Count - 1; i++)
        {
            int n = Math.Max(1, (int)Math.Ceiling((xs[i + 1] - xs[i]) / passo - 1e-9));
            for (int j = 0; j < n; j++) est.Add(xs[i] + (xs[i + 1] - xs[i]) * j / n);
        }
        est.Add(L);
        est = est.Where((x, i) => i == 0 || x - est[i - 1] > 1e-3).ToList();

        // trechos de seção (para o relatório e o desenho do modelo)
        for (int i = 0; i < xs.Count - 1; i++)
        {
            double xm = (xs[i] + xs[i + 1]) / 2;
            var pm = poliEm(xm);
            var s = SecaoEm(xm, b, h, L, e, d, aba, pm);
            string nome = s.Nome == "poligonal" ? Rotulo(xm, pm) : s.Nome;
            if (r.Trechos.Count > 0 && r.Trechos[r.Trechos.Count - 1].Secao == nome)
            { var t = r.Trechos[r.Trechos.Count - 1]; r.Trechos[r.Trechos.Count - 1] = (t.X0, xs[i + 1], t.Secao, t.A, t.I); }
            else r.Trechos.Add((xs[i], xs[i + 1], nome, s.A, s.I));
        }
        // o contorno de cada trecho, no meio dele (o que o desenho das seções do modelo mostra)
        foreach (var t in r.Trechos)
        {
            double xm = (t.X0 + t.X1) / 2;
            r.ContornosTrechos.Add(ContornoEm(xm, b, h, L, e, d, aba, poliEm(xm)));
        }
        // ---- peso próprio por trecho (D59, 27/11/2026): em cada barra, a área da seção dela × peso específico (com o polígono, o dente é a
        // caixa dele, como na rigidez e na folha); a área média da barra por Simpson (exata na transição da terça, onde varia em parábola).
        // O ressalto entra uniforme (não está na seção do modelo). Viga prismática: a mesma carga uniforme de antes (volume × γ / L).
        double ppRess = ress.VolumeCm3(L) / 1e6 * gc / (L / 100);   // kN/m
        double AreaEm(double x) => SecaoEm(x, b, h, L, e, d, aba, poliEm(x)).A;
        double PPEm(double x0, double x1)
        {
            double eps = Math.Min(1e-3, (x1 - x0) / 4), a0 = AreaEm(x0 + eps), am = AreaEm((x0 + x1) / 2), a1 = AreaEm(x1 - eps);
            double a = Math.Abs(a0 - am) < 1e-9 && Math.Abs(a1 - am) < 1e-9 ? am : (a0 + 4 * am + a1) / 6;   // cm²
            return a / 1e4 * gc + ppRess;
        }
        var ppBarras = new List<double>();
        for (int i = 0; i < est.Count - 1; i++) ppBarras.Add(PPEm(est[i], est[i + 1]));
        r.PPViga = ppBarras.Max() - ppBarras.Min() < 1e-12 ? ppBarras[0] : ppBarras.Select((q, i) => q * (est[i + 1] - est[i])).Sum() / L;
        foreach (var t in r.Trechos) r.PPTrechos.Add(PPEm(t.X0, t.X1));
        r.Linear[CasoViga.PP] = r.PPViga + ent.LajePP.Linear;

        var sVao = SecaoEm((xa + xb) / 2, b, h, L, e, d, aba, poliEm((xa + xb) / 2));
        r.Ic = sVao.I;
        r.EIsec = matSec.E * sVao.I;

        // ELS: armadura atual do template (inferior e superior), Mr (17.3.1) e fluência (17.3.2.1.2)
        var longs = TemplateVigaPreMoldada.LerLongitudinais(v, L, v.Numero("CobPontas"), e, d, new List<string>());
        r.As = longs.Where(l => l.Inferior).Sum(l => l.Quantidade * Math.PI * l.Bitola * l.Bitola / 400);
        r.AsLinha = longs.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior || l.Funcao == TemplateVigaPreMoldada.FConstrutiva)
                         .Sum(l => l.Quantidade * Math.PI * l.Bitola * l.Bitola / 400);
        double phiInf = longs.Where(l => l.Inferior).Select(l => l.Bitola).DefaultIfEmpty(0).Max() / 10;
        double phiEst = (v.Numero("EstBitola") > 0 ? v.Numero("EstBitola") : 6.3) / 10;
        // d pelo centro de gravidade das inferiores nas posições reais (D63, item 4: bitolas compostas e feixes)
        double? cgInf = TemplateVigaPreMoldada.CgInferior(longs, h, v.Numero("CobFundo"), v.Numero("CobTopo"), v.Numero("CobLateral"), phiEst * 10);
        double dUtil = cgInf.HasValue ? h - cgInf.Value : h - v.Numero("CobFundo") - phiEst - phiInf / 2;
        double fctm = TabelasNbr.Fctm(fck) / 10;   // kN/cm²
        r.Mr = 1.5 * fctm * sVao.I / sVao.Zg / 100;   // kN·m
        double Xi(double t) => t > 70 ? 2 : 0.68 * Math.Pow(0.996, t) * Math.Pow(t, 0.32);
        r.AlfaF = (2 - Xi(k.IdadeCarregamentoMeses)) / (1 + 50 * (dUtil > 0 ? r.AsLinha / (b * dUtil) : 0));
        if (r.As <= 0) r.Avisos.Add("Sem armadura inferior no template: a flecha com fissuração e fluência não foi calculada.");

        // ---- modelos de ligação
        var modelos = new List<ModeloAnaliseViga>();
        if (ent.Rotulado || !ent.Semirrigido) modelos.Add(new ModeloAnaliseViga { Nome = "Rotulado" });
        if (ent.Semirrigido && (ent.AlfaRE > 0 || ent.AlfaRD > 0))
            modelos.Add(new ModeloAnaliseViga
            {
                Nome = Math.Abs(ent.AlfaRE - ent.AlfaRD) < 1e-9 ? $"Semirrígido (αR = {Fmt.Virgula(ent.AlfaRE, "0.##")})"
                                                                : $"Semirrígido (αR = {Fmt.Virgula(ent.AlfaRE, "0.##")} / {Fmt.Virgula(ent.AlfaRD, "0.##")})",
                AlfaRE = Math.Min(1, ent.AlfaRE), AlfaRD = Math.Min(1, ent.AlfaRD),
            });
        foreach (var mod in modelos)
        {
            double kE = RsecPorAlfaR(mod.AlfaRE, r.EIsec, xb - xa), kD = RsecPorAlfaR(mod.AlfaRD, r.EIsec, xb - xa);
            mod.RsecE = kE / 100; mod.RsecD = kD / 100;   // kN·cm/rad → kN·m/rad
            // esforços com a rigidez secante (a do αR); flecha com Ecs·Ic e a MESMA rigidez das ligações
            Func<double, (double A, double Zg, double I, string Nome)> sec = x => SecaoEm(x, b, h, L, e, d, aba, poliEm(x));
            var esf = Resolver(mod, est, xa, xb, kE, kD, matSec, r, pontuais, sec, ppBarras, ent.LajePP.Linear);
            var fl = Resolver(null, est, xa, xb, kE, kD, matEls, r, pontuais, sec, ppBarras, ent.LajePP.Linear);
            foreach (var c in esf.Keys)
                mod.Casos[c] = esf[c].Select((p, i) => new PontoDiagrama(p.X, p.M, p.V, fl[c][i].Flecha)).ToList();
            if (kE > 0 || kD > 0)
            {
                var iso = Resolver(null, est, xa, xb, 0, 0, matSec, r, pontuais, sec, ppBarras, ent.LajePP.Linear)[CasoViga.PP];
                var isoFl = Resolver(null, est, xa, xb, 0, 0, matEls, r, pontuais, sec, ppBarras, ent.LajePP.Linear)[CasoViga.PP];
                mod.PPIsostatico = iso.Select((p, i) => new PontoDiagrama(p.X, p.M, p.V, isoFl[i].Flecha)).ToList();
            }
            for (int i = 0; i < mod.Casos[CasoViga.PP].Count; i++)
            {
                PontoDiagrama P(CasoViga c) => mod.Casos[c][i];
                var pp = P(CasoViga.PP); var cp = P(CasoViga.CP); var sc = P(CasoViga.SC);
                mod.Elu.Add(new PontoDiagrama(pp.X, k.GamaG * (pp.M + cp.M) + k.GamaQ * sc.M, k.GamaG * (pp.V + cp.V) + k.GamaQ * sc.V,
                                              k.GamaG * (pp.Flecha + cp.Flecha) + k.GamaQ * sc.Flecha));
                mod.Els.Add(new PontoDiagrama(pp.X, pp.M + cp.M + k.Psi2 * sc.M, pp.V + cp.V + k.Psi2 * sc.V, pp.Flecha + cp.Flecha + k.Psi2 * sc.Flecha));
            }
            // flecha com fissuração e fluência: a elástica × Ic/Ie (Branson; estádio II na seção retangular da alma) × (1 + αf)
            if (r.As > 0 && dUtil > 0)
            {
                double ma = mod.Els.Max(p => p.M) * 100, mr = r.Mr * 100, ae = 21000 / r.Ecs, aa = ae * r.As;   // kN·cm
                double x2 = (-aa + Math.Sqrt(aa * aa + 2 * b * aa * dUtil)) / b, i2 = b * x2 * x2 * x2 / 3 + aa * (dUtil - x2) * (dUtil - x2);
                double rel = ma > 0 ? Math.Min(1, Math.Pow(mr / ma, 3)) : 1;
                mod.Ma = ma / 100;
                mod.Ie = Math.Min(r.Ic, rel * r.Ic + (1 - rel) * i2);
                double f = r.Ic / mod.Ie * (1 + r.AlfaF);
                foreach (var p in mod.Els) mod.FlechaTotal.Add((p.X, p.Flecha * f));
            }
            r.Modelos.Add(mod);
        }
        for (int i = 0; i < r.Modelos[0].Elu.Count; i++)
        {
            var pts = r.Modelos.Select(m => m.Elu[i]).ToList();
            r.Envoltoria.Add(new PontoEnvoltoria(pts[0].X, pts.Max(p => p.M), pts.Min(p => p.M), pts.Max(p => p.V), pts.Min(p => p.V)));
        }
        r.Avisos.AddRange(avisos);
        return r;
    }

    // Uma barra por intervalo de estações, ao longo de X (Z para cima); apoio esquerdo fixo, direito móvel; mola de rotação (Ry) nos
    // apoios; os graus fora do plano travados nos apoios. Cargas pontuais nos nós (as estações incluem as posições delas); o peso próprio
// da viga por barra (D59: a área da seção de cada trecho).
    private static Dictionary<CasoViga, List<PontoDiagrama>> Resolver(ModeloAnaliseViga mod, List<double> est, double xa, double xb, double kE, double kD, MaterialBarra mat,
        ResultadoAnaliseViga r, List<CargaConcentrada> pontuais, Func<double, (double A, double Zg, double I, string Nome)> secao, List<double> ppBarras, double ppLaje)
    {
        var m = new ModeloBarras();
        foreach (double x in est) m.NovoNo(x, 0, 0);
        for (int i = 0; i < est.Count - 1; i++)
        {
            var s = secao((est[i] + est[i + 1]) / 2);
            m.Barra(i, i + 1, new SecaoBarra { A = s.A, Iy = s.I, Iz = s.I, J = s.I, Descricao = s.Nome }, mat);
        }
        int No(double x) { int j = 0; double dm = double.MaxValue; for (int i = 0; i < est.Count; i++) if (Math.Abs(est[i] - x) < dm) { dm = Math.Abs(est[i] - x); j = i; } return j; }
        int na = No(xa), nb = No(xb);
        void Apoio(int no, bool ux, double kr)
        {
            var a = m.Apoio(no, new[] { ux, true, true, true, double.IsPositiveInfinity(kr), true });
            if (!double.IsPositiveInfinity(kr)) a.Mola[4] = kr;
        }
        Apoio(na, true, kE);
        Apoio(nb, false, kD);
        foreach (CasoViga c in Enum.GetValues(typeof(CasoViga)))
        {
            var caso = new CasoCarga { Nome = c.ToString(), Natureza = c == CasoViga.SC ? NaturezaCaso.Variavel : NaturezaCaso.Permanente };
            // PP: o da viga por barra (a área da seção de cada trecho) + o da laje; CP e SC uniformes (kN/m → kN/cm)
            for (int i = 0; i < m.Barras.Count; i++)
            {
                double w = (c == CasoViga.PP ? ppBarras[i] + ppLaje : r.Linear[c]) / 100;
                if (Math.Abs(w) > 0) caso.Distribuidas.Add(new CargaDistribuida { Barra = i, Q = new Vetor3(0, 0, -w) });
            }
            foreach (var p in pontuais)
            {
                double f = c == CasoViga.CP ? p.G : c == CasoViga.SC ? p.Q : 0;
                if (Math.Abs(f) > 0) caso.Nodais.Add((No(p.X), new double[] { 0, 0, -f, 0, 0, 0 }));
            }
            m.Casos.Add(caso);
        }
        var solver = new SolverBarras(m);
        var res = solver.Resolver();
        var saida = new Dictionary<CasoViga, List<PontoDiagrama>>();
        foreach (var caso in m.Casos)
        {
            var rc = res[caso.Nome];
            var c = (CasoViga)Enum.Parse(typeof(CasoViga), caso.Nome);
            var l = new List<PontoDiagrama>();
            for (int i = 0; i < est.Count; i++)
            {
                // em cada estação, o esforço da barra que chega nela (a da direita na ponta esquerda)
                int bi = i == 0 ? 0 : i - 1;
                var bar = m.Barras[bi];
                double xl = i == 0 ? 0 : est[i] - est[i - 1];
                var ef = solver.Esforcos(rc, caso, bar, xl);
                double fl = -rc.Deslocamentos[i][2];
                l.Add(new PontoDiagrama(est[i], -ef.My / 100, -ef.Vz, fl));
            }
            // cortante logo à direita de cada estação (o diagrama fica com os dois valores nas descontinuidades)
            saida[c] = ComDescontinuidades(l, est, m, solver, rc, caso);
            if (mod != null) mod.Reacoes[c] = (rc.Reacoes[na][2], rc.Reacoes[nb][2]);
        }
        return saida;
    }

    // Acrescenta, em cada nó interno, o ponto logo à direita (x + 1e-3) com os esforços da barra seguinte: nos apoios (cortante e,
    // com mola, o momento da ligação) e nas cargas pontuais o diagrama mostra o salto; o ponto extra existe em todos os casos, para as listas poderem ser somadas.
    private static List<PontoDiagrama> ComDescontinuidades(List<PontoDiagrama> l, List<double> est, ModeloBarras m, SolverBarras s, ResultadoCaso rc, CasoCarga caso)
    {
        var o = new List<PontoDiagrama>();
        for (int i = 0; i < l.Count; i++)
        {
            o.Add(l[i]);
            if (i > 0 && i < l.Count - 1)
            {
                var ef = s.Esforcos(rc, caso, m.Barras[i], 0);
                o.Add(new PontoDiagrama(est[i] + 1e-3, -ef.My / 100, -ef.Vz, l[i].Flecha));
            }
        }
        return o;
    }
}
