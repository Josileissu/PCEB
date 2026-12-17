using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>
/// Um grupo de cordoalhas no cálculo (uma linha da tabela "Cordoalhas" do template): bitola, força e isolamento próprios em cada ponta.
/// Comprimentos em cm, tensões em MPa, forças em kN.
/// </summary>
public sealed class GrupoProtensao
{
    public int Linha { get; set; }
    public int Fiada { get; set; }
    public int Quantidade { get; set; }
    public double Bitola { get; set; }
    /// <summary>Área de uma cordoalha e do grupo (cm²).</summary>
    public double Ap1 { get; set; }
    public double Ap => Quantidade * Ap1;
    /// <summary>Altura do grupo a partir do fundo (cm).</summary>
    public double Y { get; set; }
    /// <summary>Força por cordoalha digitada (tf) e a tensão inicial σpi = F/Ap1 (MPa; 1 tf = 10 kN).</summary>
    public double ForcaTf { get; set; }
    public double SigmaPi { get; set; }
    /// <summary>Fiada em zona de má aderência (9.3.1): ηp2 = 0,7 nos comprimentos de ancoragem e de transferência.</summary>
    public bool MaAderencia { get; set; }
    /// <summary>Isolamento (mangueira) em cada ponta e o trecho da cordoalha (cortada na face do recorte do dente).</summary>
    public double IsolE { get; set; }
    public double IsolD { get; set; }
    public double Ini { get; set; }
    public double Fim { get; set; }
    /// <summary>Posição horizontal de cada cordoalha do grupo na seção (cm a partir do eixo vertical da alma) e o número dela.</summary>
    public List<double> PosicoesX { get; set; } = new List<double>();
    public List<int> Numeros { get; set; } = new List<int>();
    /// <summary>ℓbp com fctd na protensão e aos 28 dias, e ℓbpt (9.4.5; × 1,25 se a liberação não for gradual).</summary>
    public double LbpJ { get; set; }
    public double Lbp28 { get; set; }
    public double Lbpt { get; set; }
    /// <summary>Perdas imediatas independentes de x (MPa): acomodação na pista e relaxação até a liberação; σ depois delas.</summary>
    public double PerdaAncoragem { get; set; }
    public double PerdaRelaxacaoInicial { get; set; }
    public double Sigma1 { get; set; }
    public double PsiTj { get; set; }
    /// <summary>Para o passo a passo (D71): σ depois da acomodação (MPa), ψ1000 nessa tensão (fração) e o fator da idade (t/41,67)^0,15.</summary>
    internal double SigmaAposAcomodacao, Psi1000Inicial, FatorIdade;
    /// <summary>Fim da transferência, a partir da ponta esquerda: começo da aderência + ℓbpt (cm).</summary>
    public double FimTransfE => Ini + IsolE + Lbpt;
    /// <summary>Início da transferência pela direita: fim da aderência − ℓbpt (cm).</summary>
    public double FimTransfD => Fim - IsolD - Lbpt;

    /// <summary>Fração da força transferida em x (0 a 1): rampa linear em ℓbpt a partir do fim do isolamento de cada ponta.</summary>
    public double Fator(double x)
    {
        if (x < Ini - 1e-9 || x > Fim + 1e-9) return 0;
        double e = (x - Ini - IsolE) / Lbpt, d = (Fim - IsolD - x) / Lbpt;
        return Math.Max(0, Math.Min(1, Math.Min(e, d)));
    }

    /// <summary>Comprimento aderente disponível em x até a ponta mais próxima da aderência (cm).</summary>
    public double Aderente(double x) => Math.Min(x - Ini - IsolE, Fim - IsolD - x);
}

/// <summary>Força e tensão de um grupo ao longo da viga (um valor por estação), com as perdas.</summary>
public sealed class SerieGrupo
{
    public int Linha { get; set; }
    public double[] Fator { get; set; }
    /// <summary>Força (kN) logo antes da liberação (σ1·Ap·fator), depois das perdas imediatas (P0) e no tempo infinito (P∞).</summary>
    public double[] Pi { get; set; }
    public double[] P0 { get; set; }
    public double[] PInf { get; set; }
    /// <summary>Tensão na cordoalha (MPa) depois das perdas imediatas e no tempo infinito.</summary>
    public double[] Sigma0 { get; set; }
    public double[] SigmaInf { get; set; }
    /// <summary>Perdas dependentes de x (MPa): encurtamento elástico, retração, fluência e relaxação.</summary>
    public double[] PerdaEncurtamento { get; set; }
    public double[] PerdaRetracao { get; set; }
    public double[] PerdaFluencia { get; set; }
    public double[] PerdaRelaxacao { get; set; }

    /// <summary>Termos das perdas deste grupo para o passo a passo (D71; fora da referência da regressão).</summary>
    internal ContasPerdasGrupo Contas { get; set; }
}

/// <summary>
/// Termos intermediários das perdas de um grupo ao longo da viga (D71), guardados pela própria conta: excentricidade eg (cm), área
/// aderente (cm²), Δσ do encurtamento pelo sistema de todos os grupos e σc,p0g (MPa), ψ1000 e ψ∞ (fração), χ e o denominador.
/// </summary>
internal sealed class ContasPerdasGrupo
{
    public double Ey;
    public double[] Af, EncurtamentoSistema, SigmaCp0g, Psi1000Inf, PsiInf, Chi, Den;
}

/// <summary>
/// Termos comuns de um modelo para o passo a passo (D71): seção pré-moldada (cm), P·e no ato e no tempo infinito (kN·cm), Mg1 (kN·cm),
/// η por estação, ρp, αp (liberação e 28 dias), Ep e fptk (MPa), φ e εcs (‰).
/// </summary>
internal sealed class ContasModeloProtensao
{
    public double A, I, Yc, Ws, Wi, RhoP, ApTot, AlfaPj, AlfaP28, Ep, Fptk, PhiF, EcsPorMil;
    public double[] Pe0, PeInf, Mg1, Eta;
    /// <summary>Parcelas das tensões por combinação e estação (as mesmas contas que deram as tensões).</summary>
    public Dictionary<CombinacaoProtensao, ParcelasTensao[]> Parcelas = new Dictionary<CombinacaoProtensao, ParcelasTensao[]>();
    /// <summary>Estado último de flexão (camadas) nas estações resolvidas; MRd das outras é interpolado entre elas.</summary>
    public Dictionary<int, DetalheFlexao> Flexao = new Dictionary<int, DetalheFlexao>();
    /// <summary>Passo das estações com o estado último resolvido (as outras interpolam).</summary>
    public int PassoFlexao;
    /// <summary>Cortante por estação: largura média da alma (cm), σ de descompressão (kN/cm²), borda (true = topo, negativo domina),
    /// MSd usado no Vc (kN·cm), Asw/s pelo cortante e o mínimo (cm²/cm), fctd e fcd (kN/cm²), αv2, ρsw,mín e fywd (kN/cm²).</summary>
    public double[] BwMedio, SigmaDescomp, MSdVc, AswCortante, AswMinimo;
    /// <summary>Coeficientes (γg, γq, γp do hiperestático) da combinação que dá o MSd positivo em cada estação.</summary>
    public (double G, double Q, double H)[] CombinacaoMSd;
    public bool[] NegativoDomina;
    public double Fctd, Fcd, Alfav2, RhoSwMin, Fywd, W0Base, W0Topo, AlturaTotal;
    public bool Usa08h;
    /// <summary>
    /// Cortante característico de cada situação das tensões, por estágio (D71, mapa de cores do cisalhamento, 04/12/2026): o que atua na
    /// peça sozinha e o que atua na seção composta, com as mesmas cargas e a mesma sequência das tensões normais.
    /// </summary>
    public Dictionary<CombinacaoProtensao, CortantesEstagio> Cortantes = new Dictionary<CombinacaoProtensao, CortantesEstagio>();
}

/// <summary>
/// Cortante característico (kN, forças à esquerda, para cima +) de uma situação em cada estação, separado por estágio como as tensões
/// normais: <see cref="Peca"/> na peça sozinha (peso próprio, laje, construção, hiperestático da protensão) e <see cref="Composta"/> na seção
/// composta (permanentes depois da capa e a variável). Nas estações com salto (apoio, carga concentrada) vale o lado de maior |V|
/// (<see cref="Lado"/>: −1 logo à esquerda, +1 logo à direita). As cordoalhas são retas (pré-tração): a protensão não tem componente
/// vertical — o cortante dela é só o do hiperestático (ligação semirrígida).
/// </summary>
internal sealed class CortantesEstagio
{
    public double[] Peca, Composta;
    public int[] Lado;
    /// <summary>Parte do hiperestático da protensão em <see cref="Peca"/> (kN).</summary>
    public double[] Hiperestatico;
    /// <summary>Descrição das cargas de cada estágio (para a aba).</summary>
    public string TextoPeca = "", TextoComposta = "";
}

/// <summary>
/// Parcelas da tensão normal numa estação e combinação (D71), saídas da mesma conta que guardou a tensão: na peça
/// σ = −P/A ± P·e/W ∓ M/W e, na seção composta, ∓ Mc/Wc (Mc = momento que atua depois da capa); MPa, tração +.
/// </summary>
internal sealed class ParcelasTensao
{
    /// <summary>P (kN) e o nome dele (γp·P0, P0, P∞), P·e (kN·cm), momento na peça M e na seção composta Mc (kN·cm; NaN sem seção composta).</summary>
    public string NomeP = "";
    public double P, Pe, M, Mc = double.NaN;
    /// <summary>Componentes do momento na peça e na composta, com o nome (kN·cm).</summary>
    public List<(string Nome, double Valor)> TermosM = new List<(string, double)>(), TermosMc = new List<(string, double)>();
    /// <summary>Parcelas em MPa: −P/A, P·e/Ws, −P·e/Wi, −M/Ws, M/Wi, −Mc/WsB, Mc/WiB, −nL·Mc/WsL (topo da capa) e −nL·Mc/WsB (base da capa).</summary>
    public double PA, PeTopo, PeBase, MTopo, MBase, McTopo, McBase, McCapa, McBaseCapa;
    /// <summary>Tensões (MPa) guardadas pela conta: topo e base da peça, topo e base da capa (NaN sem capa ou capa sem tensão).</summary>
    public double Topo, Base, Capa = double.NaN, BaseCapa = double.NaN;
}

/// <summary>Estado último de flexão de uma estação resolvida (D71): linha neutra, curvatura, camadas e a resultante do concreto.</summary>
internal sealed class DetalheFlexao
{
    public double X, Kappa, Ecu, DMax, X23, Htop, MRd, Cc, Mc, DEff;
    public bool Dominio2;
    public List<CamadaFlexao> Camadas = new List<CamadaFlexao>();
}

/// <summary>Uma camada no estado último: área (cm²), profundidade d (cm), pré-alongamento, deformação da flexão, tensão (kN/cm²) e o
/// limite de ancoragem (kN/cm², cordoalha).</summary>
internal sealed class CamadaFlexao
{
    public string Nome = "";
    public bool Protensao;
    public double A, D, EpsPre, EpsFlexao, Sigma, Cap;
}

/// <summary>Combinações das tensões normais (sentido: tração +).</summary>
public enum CombinacaoProtensao { Ato, ConcretagemInicio, ConcretagemInfinito, Permanente, Rara, Frequente, QuasePermanente }

/// <summary>Tensões nas fibras (MPa, tração +): topo e base da viga e topo da capa (null sem capa).</summary>
public sealed class TensoesFibras
{
    public double[] Topo { get; set; }
    public double[] Base { get; set; }
    public double[] TopoCapa { get; set; }
}

/// <summary>Resultado da protensão num modelo de ligação: tudo o que a janela desenha, ao longo das estações <see cref="X"/> (cm).</summary>
public sealed class ProtensaoModelo
{
    public string Nome { get; set; } = "";
    public double Xa { get; set; }
    public double Xb { get; set; }
    public double[] X { get; set; }
    public int IMeio { get; set; }
    public List<SerieGrupo> Grupos { get; } = new List<SerieGrupo>();
    /// <summary>Totais (kN): força antes da liberação, P0 e P∞, e a excentricidade da resultante de P∞ (cm, abaixo do CG +).</summary>
    public double[] Pi { get; set; }
    public double[] P0 { get; set; }
    public double[] PInf { get; set; }
    public double[] Excentricidade { get; set; }
    /// <summary>Momento hiperestático da protensão (kN·m) depois da ligação: o da variação de P·e pelas perdas progressivas (zero no rotulado).</summary>
    public double[] MhInf { get; set; }
    public Dictionary<CombinacaoProtensao, TensoesFibras> Tensoes { get; } = new Dictionary<CombinacaoProtensao, TensoesFibras>();
    /// <summary>ELU de flexão (kN·m): solicitante positivo e negativo (envoltória) e resistentes.</summary>
    public double[] MSd { get; set; }
    public double[] MSdNeg { get; set; }
    public double[] MRd { get; set; }
    public double[] MRdNeg { get; set; }
    /// <summary>Armadura passiva inferior necessária no ELU (cm²) e a superior do momento negativo (cm²; null sem negativo).</summary>
    public double[] AsNec { get; set; }
    public double[] AsNecNeg { get; set; }
    /// <summary>
    /// D83: a parcela do Md,mín na <see cref="AsNec"/> (cm², em todas as seções do vão) e a armadura de compressão — a superior da peça — para o
    /// x/d do momento positivo não passar do limite (cm²; infinito = a seção não serve); a de compressão que entrou no MRd (0 = armadura simples).
    /// </summary>
    public double[] AsNecMdMin { get; set; }
    public double[] AsCompNec { get; set; }
    public double AsCompConsiderada { get; set; }
    /// <summary>D83: o maior x/d do vão e onde (cm); o MRd da seção de menor MRd do vão, a do Md,mín (kN·m), e onde (cm).</summary>
    public double XdMax { get; set; }
    public double XXdMax { get; set; }
    public double MRdNoMdMin { get; set; }
    public double XMdMin { get; set; }
    /// <summary>
    /// Com capa (D73): altura útil da negativa da ligação, do fundo da peça à armadura da capa (cm); a <see cref="AsNecNeg"/> é a dessa
    /// armadura. 0 sem capa (a negativa é a superior da peça).
    /// </summary>
    public double DNegativaCapa { get; set; }
    /// <summary>
    /// D73, complemento f: o momento negativo (kN·m, ≤ 0) do trecho de apoio (da ponta ao eixo do apoio) desprezado nas verificações do negativo
    /// — 0 quando não há, ou quando há ligação semirrígida ou balanço de verdade (aí as verificações saem).
    /// </summary>
    public double MdNegApoioDesprezado { get; set; }
    /// <summary>Armadura para a tração no ato (cm²), no topo e na base.</summary>
    public double[] AsAtoTopo { get; set; }
    public double[] AsAtoBase { get; set; }
    /// <summary>Cisalhamento (kN, cm, cm²/m).</summary>
    public double[] VSd { get; set; }
    public double[] VRd2 { get; set; }
    public double[] Vc { get; set; }
    public double[] Asw { get; set; }
    public double[] AlturaUtil { get; set; }
    public double[] Bw { get; set; }
    /// <summary>Flechas (cm, para baixo +): no ato, imediata e no tempo infinito (quase permanente) e da carga variável.</summary>
    public double[] FlechaAto { get; set; }
    public double[] FlechaImediata { get; set; }
    public double[] FlechaInfinita { get; set; }
    public double[] FlechaVariavel { get; set; }
    /// <summary>Abertura de fissuras (mm; NaN onde não foi calculada).</summary>
    public double[] Wk { get; set; }
    /// <summary>Largura colaborante da capa neste modelo (cm; 0 = sem capa).</summary>
    public double LarguraColaborante { get; set; }
    /// <summary>A capa deste modelo (mesa colaborante do desenho: lados, b1, a e a conta; null = sem capa).</summary>
    public CapaViga Capa { get; set; }
    /// <summary>Compressão na capa no estado último (kN) na seção do maior MSd (0 sem capa), onde (cm) e esse MSd (kN·m).</summary>
    public double ForcaCapaElu { get; set; }
    public double XForcaCapaElu { get; set; }
    public double MSdCapaElu { get; set; }
    /// <summary>No meio do vão: MRd (kN·m), x/d, σpd da camada mais baixa (MPa) e o Md,mín (kN·m).</summary>
    public double MRdMeio { get; set; }
    public double XdMeio { get; set; }
    public double SigmaPdMeio { get; set; }
    public double MdMin { get; set; }
    /// <summary>Força de tração no apoio a ancorar (kN), a parcela das cordoalhas aderentes e a armadura passiva que falta (cm²).</summary>
    public (double Rst, double Fp, double AsFalta) AncoragemE { get; set; }
    public (double Rst, double Fp, double AsFalta) AncoragemD { get; set; }
    /// <summary>Seção final deste modelo (com a capa homogeneizada; sem capa, a pré-moldada).</summary>
    public SecaoComposta SecaoFinal { get; set; }
    /// <summary>ELU por seção: x/d, altura útil efetiva das camadas tracionadas (cm) e σpd da camada mais baixa (MPa).</summary>
    public double[] Xd { get; set; }
    public double[] DEfetiva { get; set; }
    public double[] SigmaPd { get; set; }
    /// <summary>ELU por seção: tensão de cada grupo de cordoalhas no estado último ([grupo][estação], MPa) e a da armadura passiva
    /// inferior (MPa; NaN sem passiva).</summary>
    public double[][] SigmaPdCamadas { get; set; }
    public double[] SigmaSdPassiva { get; set; }
    /// <summary>Cisalhamento por seção: Vc0 = 0,6·fctd·bw·d (kN) e o momento de descompressão M0 (kN·m), 17.4.2.2 b.</summary>
    public double[] Vc0 { get; set; }
    public double[] M0 { get; set; }
    /// <summary>Abertura de fissuras na seção crítica (17.3.3.2): σs, Acr, ρr e wk de cada camada de controle.</summary>
    public List<FissuraCamada> FissuraCritica { get; set; } = new List<FissuraCamada>();
    /// <summary>MRd no meio do vão só com as cordoalhas (As = 0), kN·m (o <see cref="MRdMeio"/> é com Ap + As).</summary>
    public double MRdMeioSoAp { get; set; }
    /// <summary>Menor MRd/MSd (seções com MSd &gt; 0) e onde; maior VSd/VRd2 e onde (x em cm).</summary>
    public double MRdSobreMSdMin { get; set; }
    public double XMRdSobreMSdMin { get; set; }
    public double VSdSobreVRd2Max { get; set; }
    public double XVSdSobreVRd2Max { get; set; }
    /// <summary>
    /// Trecho do cisalhamento da viga (cm, D73): das faces dos recortes dos dentes (sem dente, as pontas); dentro do dente vale o cálculo do
    /// dente. KP26, KP27 e a pior seção do P8 ficam neste trecho.
    /// </summary>
    public double XIniCortante { get; set; }
    public double XFimCortante { get; set; }
    /// <summary>Concretagem da capa (sem escoramento): MSd e MRd da seção pré-moldada (kN·m); null sem capa.</summary>
    public double[] MSdConstrucao { get; set; }
    public double[] MRdConstrucao { get; set; }
    /// <summary>Esforços característicos nas estações (kN·m): g1, gL (na peça sozinha), g2, q e construção.</summary>
    public double[] Mg1 { get; set; }
    public double[] MgL { get; set; }
    public double[] Mg2 { get; set; }
    public double[] Mq { get; set; }
    /// <summary>Reações características nos apoios (kN): permanente (g1 + gL + g2), variável, hiperestático da protensão (P∞) e a de cálculo máxima.</summary>
    public (double G, double Q, double Hiper, double Rd) ReacaoE { get; set; }
    public (double G, double Q, double Hiper, double Rd) ReacaoD { get; set; }
    /// <summary>Perda total (%) de Pi a P∞ no meio do vão.</summary>
    public double PerdaTotalPctMeio { get; set; }

    /// <summary>Todos os valores de uma seção de cálculo (estação <paramref name="i"/>), para a aba "Por seção".</summary>
    public SecaoCalculoProtensao NaSecao(int i) => new SecaoCalculoProtensao
    {
        X = X[i], P0 = P0[i], PInf = PInf[i], Excentricidade = Excentricidade[i],
        P0PorGrupo = Grupos.Select(g => g.P0[i]).ToArray(), PInfPorGrupo = Grupos.Select(g => g.PInf[i]).ToArray(),
        Tensoes = Tensoes.ToDictionary(kv => kv.Key, kv => (kv.Value.Topo[i], kv.Value.Base[i], kv.Value.TopoCapa?[i] ?? double.NaN)),
        Mg1 = Mg1[i], MgL = MgL[i], Mg2 = Mg2[i], Mq = Mq[i], MhInf = MhInf[i],
        MSd = MSd[i], MRd = MRd[i], MSdNeg = MSdNeg[i], MRdNeg = MRdNeg?[i] ?? double.NaN, Xd = Xd[i], AsNec = AsNec[i],
        VSd = VSd[i], VRd2 = VRd2[i], Vc = Vc[i], Asw = Asw[i], D = AlturaUtil[i], Bw = Bw[i],
        Wk = Wk[i], FlechaAto = FlechaAto[i], FlechaInfinita = FlechaInfinita[i], FlechaVariavel = FlechaVariavel[i],
        SigmaPdPorGrupo = SigmaPdCamadas?.Select(g => g[i]).ToArray() ?? new double[0], SigmaSdPassiva = SigmaSdPassiva?[i] ?? double.NaN,
        Vc0 = Vc0?[i] ?? double.NaN, M0 = M0?[i] ?? double.NaN,
    };

    internal List<ItemVerificacao> Itens { get; } = new List<ItemVerificacao>();

    /// <summary>Termos das contas deste modelo para o passo a passo (D71; fora da referência da regressão).</summary>
    internal ContasModeloProtensao Contas { get; set; }

    /// <summary>Limites de tensão das verificações KP deste modelo (os mesmos que decidem as verificações e colorem as tabelas, D71).</summary>
    internal List<LimiteTensao> LimitesTensao { get; } = new List<LimiteTensao>();
}

/// <summary>Uma camada de controle da fissuração (grupo de cordoalhas ou passiva) na seção crítica: σs (MPa), Acr (cm²), ρr e wk (mm).</summary>
public sealed class FissuraCamada
{
    public string Nome { get; set; } = "";
    public double X { get; set; }
    public double SigmaS { get; set; }
    public double Acr { get; set; }
    public double Rho { get; set; }
    public double Wk { get; set; }
    /// <summary>Calculada para o momento negativo (fibra de cima tracionada).</summary>
    public bool Negativo { get; set; }
    /// <summary>Termos de wk para o passo a passo (D71): φ (mm), η1, Es (MPa), fctm (MPa) e as duas expressões de 17.3.3.2 (mm).</summary>
    internal double Phi, Eta1, Es, Fctm, Wk1, Wk2;
}

/// <summary>Valores de uma seção de cálculo (kN, kN·m, cm, MPa, cm²; Asw em cm²/m; wk em mm).</summary>
public sealed class SecaoCalculoProtensao
{
    public double X, P0, PInf, Excentricidade;
    public double[] P0PorGrupo, PInfPorGrupo;
    public Dictionary<CombinacaoProtensao, (double Topo, double Base, double TopoCapa)> Tensoes;
    public double Mg1, MgL, Mg2, Mq, MhInf, MSd, MRd, MSdNeg, MRdNeg, Xd, AsNec, VSd, VRd2, Vc, Asw, D, Bw, Wk, FlechaAto, FlechaInfinita, FlechaVariavel;
    /// <summary>Tensão de cada grupo de cordoalhas e da passiva no ELU (MPa); Vc0 (kN) e M0 (kN·m) do cisalhamento.</summary>
    public double[] SigmaPdPorGrupo;
    public double SigmaSdPassiva, Vc0, M0;
}

/// <summary>Resultado do cálculo da protensão (todos os modelos de ligação), no formato do núcleo.</summary>
public sealed class ResultadoProtensao
{
    public List<GrupoProtensao> Grupos { get; } = new List<GrupoProtensao>();
    public List<ProtensaoModelo> Modelos { get; } = new List<ProtensaoModelo>();
    /// <summary>
    /// O modelo das flechas que a viga protendida mostra (desenho da análise, janela, 3D e relatório): o da verificação KP28 — a maior
    /// |flecha no tempo infinito| entre os apoios. null sem modelo com flechas.
    /// </summary>
    public ProtensaoModelo ModeloDaFlecha =>
        Modelos.Where(m => m.X != null && m.FlechaAto != null && m.FlechaInfinita != null && m.X.Length > 0).OrderByDescending(MaiorFlechaNoVao).FirstOrDefault();

    private static double MaiorFlechaNoVao(ProtensaoModelo m)
    {
        double f = 0;
        for (int i = 0; i < m.X.Length; i++)
            if (m.X[i] >= m.Xa - 1e-6 && m.X[i] <= m.Xb + 1e-6) f = Math.Max(f, Math.Abs(m.FlechaInfinita[i]));
        return f;
    }
    public ListaVerificacoes Verificacoes { get; } = new ListaVerificacoes();
    public List<PassoMemoria> Memoria { get; } = new List<PassoMemoria>();
    public List<string> Avisos { get; } = new List<string>();

    // materiais (MPa) e seção (cm)
    public double Fck { get; set; }
    public double Fckj { get; set; }
    public double Eci { get; set; }
    public double Ecij { get; set; }
    public double Ecs { get; set; }
    public double Ep { get; set; }
    public double Fptk { get; set; }
    public double Fpyd { get; set; }
    public int Nivel { get; set; }
    /// <summary>true = nível escolhido na viga (ou digitado num projeto antigo da janela); false = pela classe de agressividade.</summary>
    public bool NivelEscolhido { get; set; }
    public PerfilLarguras Secao { get; set; }
    public double Capa { get; set; }
    /// <summary>φ(t∞,t0), εcs (‰) e a espessura fictícia (cm) das perdas progressivas.</summary>
    public double Fluencia { get; set; }
    public double RetracaoPorMil { get; set; }
    public double EspessuraFicticia { get; set; }

    /// <summary>Envoltória dos modelos (cm²): armadura passiva inferior do ELU (com o Md,mín e a construção), da tração no ato e da negativa.</summary>
    public double AsPassivaNec { get; set; }
    public double AsAtoBase { get; set; }
    public double AsAtoTopo { get; set; }
    public double AsNegNec { get; set; }
    /// <summary>D83: armadura de compressão (superior da peça) para a ductilidade do momento positivo (cm²; 0 = não precisa).</summary>
    public double AsCompNec { get; set; }
    /// <summary>Fretagem em cada ponta (cm² e a zona, cm): As = 0,04·Pi/fs, em h/4.</summary>
    public double AsFretagem { get; set; }
    public double ZonaFretagem { get; set; }
    public double ForcaFretagem { get; set; }

    /// <summary>Limites das tensões (MPa, tração +): no ato, fct,f do serviço e as compressões.</summary>
    public double LimiteTracaoAto { get; set; }
    public double LimiteCompressaoAto { get; set; }
    public double Fctf { get; set; }
    public double LimiteCompressaoQP => -0.45 * Fck;
    public double LimiteCompressaoFrequente => -0.6 * Fck;
    /// <summary>Hipóteses adotadas (o passo P11 da memória), para a seção "Hipóteses e referências".</summary>
    public List<string> Hipoteses { get; } = new List<string>();

    /// <summary>Armadura passiva usada nas verificações.</summary>
    public PassivaProtensao Passiva { get; set; }

    /// <summary>Dados de entrada da protensão (pista, acomodação, idade, relaxação), para o passo a passo (D71).</summary>
    internal EntradaProtensao Entrada { get; set; }

    /// <summary>Asw/s necessário (cm²/m) em x, o maior dos modelos.</summary>
    public double AswNec(double x) => Modelos.Count == 0 ? 0 : Modelos.Max(m => Valor(m.X, m.Asw, x));

    /// <summary>
    /// Asw/s (cm²/cm) pelo cortante (Vc com M0) e o mínimo ρsw·bw,méd do modelo em x — as parcelas que a regra única dos estribos
    /// (<see cref="Cisalhamento.EstribosNecessarios"/>, D73) junta com a torção e a suspensão, na KP27 e no campo de tensões (D74). Sem os
    /// termos guardados, o Asw do modelo como cortante.
    /// </summary>
    internal static (double Cortante, double Minimo) AswParcelasDe(ProtensaoModelo m, double x) =>
        m.Contas?.AswCortante != null ? (Valor(m.X, m.Contas.AswCortante, x), Valor(m.X, m.Contas.AswMinimo, x)) : (Valor(m.X, m.Asw, x) / 100, 0.0);

    /// <summary>Valor de uma série nas estações (interpolação linear em x).</summary>
    public static double Valor(double[] xs, double[] ys, double x)
    {
        if (x <= xs[0]) return ys[0];
        if (x >= xs[xs.Length - 1]) return ys[ys.Length - 1];
        int i = 1; while (i < xs.Length - 1 && xs[i] < x) i++;
        double d = xs[i] - xs[i - 1];
        return d > 0 ? ys[i - 1] + (ys[i] - ys[i - 1]) * (x - xs[i - 1]) / d : ys[i];
    }
}

/// <summary>Verificação numérica antes de formatar: a pior entre os modelos vira o <see cref="ResultadoVerificacao"/>.</summary>
internal sealed class ItemVerificacao
{
    public string Codigo = "", Grupo = "", Descricao = "", Unidade = "", Sentido = "≤", Referencia = "", Dica = "", Solicitacao = "", Modelo = "";
    public double Valor, Limite, X = double.NaN;
    /// <summary>true = atende; false = não atende; null = só conferir.</summary>
    public bool? Ok;
    public string Formato = "0.00";
    /// <summary>Uso mostrado nas tabelas (D71) quando a <see cref="Utilizacao"/> não serve (limite zero da descompressão); NaN = a dela.</summary>
    public double UsoExibido = double.NaN;

    /// <summary>Uso (valor/limite) para as cores das tabelas e a coluna "Uso" das verificações (D71); NaN sem valor ou limite.</summary>
    public double Uso => !double.IsNaN(UsoExibido) ? UsoExibido
        : double.IsNaN(Valor) || double.IsInfinity(Valor) || double.IsNaN(Limite) || double.IsInfinity(Limite) ? double.NaN : Utilizacao;

    public double Utilizacao
    {
        get
        {
            if (double.IsNaN(Valor) || double.IsInfinity(Valor) || double.IsNaN(Limite)) return Ok == false ? 9 : 0;
            if (Sentido == "≥") return Limite < 0 ? Valor / Limite : Valor > 0 ? Limite / Valor : Limite > 0 ? 9 : 0;
            if (Limite > 0) return Valor / Limite;
            if (Limite < 0) return Limite / Valor;
            return Valor > 0.005 ? 1 + Valor : 0;
        }
    }
}
