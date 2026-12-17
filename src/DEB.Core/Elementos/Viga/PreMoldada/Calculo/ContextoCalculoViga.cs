using System;
using System.Collections.Generic;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Tudo o que os passos do <see cref="CalculoViga"/> compartilham: as entradas, os valores do template (lidos uma vez aqui), a
/// geometria, os materiais, as seções, as estáticas e os resultados intermediários que um passo deixa para o seguinte.
/// Unidades: cm, kN, kN/cm² (tensões de cálculo), MPa (fck), kN/m (cargas distribuídas), salvo indicação.
/// </summary>
internal sealed class ContextoCalculoViga
{
    // ---------------- entradas ----------------
    public ValoresTemplate V { get; }
    public CargasViga Cargas { get; }
    public CoeficientesViga Coef { get; }
    public IReadOnlyList<TipoDente> Catalogo { get; }
    /// <summary>Análise da viga (D51, CAD); null = biapoiada pelas cargas (o cálculo do Revit, D40).</summary>
    public ResultadoAnaliseViga Analise { get; }
    /// <summary>Parâmetros da protensão (os de partida quando não vieram).</summary>
    public EntradaProtensao EntradaProtensao { get; }
    /// <summary>Seção do vão como polígono (D57); null = a alma b × h do template.</summary>
    public SecaoViga Secao { get; }
    public ResultadoCalculoViga R { get; }

    // ---------------- geometria (cm) ----------------
    public double B { get; }
    public double H { get; }
    public double L { get; }
    public ExtremidadeViga ExtremidadeE { get; }
    public ExtremidadeViga ExtremidadeD { get; }
    public AbaViga Aba { get; }
    public RessaltoViga Ressalto { get; }
    /// <summary>Espessura da capa do 2º estágio (cm; 0 = sem capa, também na calha U).</summary>
    public double Capa { get; }
    /// <summary>Mesa colaborante da capa (D63, item 11) — calculada no passo 1, com o vão de cálculo.</summary>
    public CapaViga CapaSecao { get; set; }
    /// <summary>bf da capa na seção composta (cm).</summary>
    public double LarguraCapa { get; set; }
    /// <summary>Largura do topo da peça (cm): a do polígono de gerador; senão, b.</summary>
    public double LarguraTopo { get; }

    // ---------------- seções ----------------
    /// <summary>Concreto armado da peça (o polígono; sem ele, a alma b × h).</summary>
    public ConcretoArmadoSecao SecaoPeca { get; }
    /// <summary>Concreto armado da seção composta com a capa (sem capa, a própria peça) — passo 1.</summary>
    public ConcretoArmadoSecao SecaoComposta { get; set; }
    public bool DoPoligono { get; }
    /// <summary>Polígono de gerador ou digitado (não T, T invertido, L nem com aba): b e h do template são a alma e a altura dele.</summary>
    public bool DeGerador { get; }

    // ---------------- materiais ----------------
    public double Fck { get; }                // MPa
    public double Fcd { get; }                // kN/cm²
    public string AcoLongitudinal { get; }
    public string AcoEstribo { get; }
    public double Fyd { get; }                // kN/cm²
    public double Fywk { get; }               // MPa
    public double Fywd { get; }               // kN/cm²
    public double Fctm { get; }               // kN/cm²
    public double Fctd { get; }               // kN/cm²
    /// <summary>Peso específico do concreto (kN/m³).</summary>
    public double PesoEspecifico { get; }
    /// <summary>Diâmetro máximo do agregado (mm).</summary>
    public double DiametroAgregado { get; }

    // ---------------- cobrimentos (cm) ----------------
    public double CobFundo { get; }
    public double CobTopo { get; }
    public double CobLateral { get; }
    public double CobPontas { get; }

    // ---------------- valores do template (lidos uma vez) ----------------
    /// <summary>Longitudinais do padrão do template (o mínimo da proposta).</summary>
    public List<LinhaLongViga> Padrao { get; }
    /// <summary>D84: o cálculo verifica as longitudinais digitadas (inferior, superior, pele) em vez de propor outras.</summary>
    public bool ArmaduraInformada { get; }
    /// <summary>Bitola do estribo do padrão (mm).</summary>
    public double BitolaEstriboPadrao { get; }
    /// <summary>A mesma bitola em cm.</summary>
    public double BitolaEstriboCm { get; }
    public bool Protendida { get; }
    public bool Alcas { get; }
    /// <summary>fcj do saque (MPa); sem ele, fck.</summary>
    public double FcjSaque { get; }
    public int PortaEstriboQtd { get; }
    /// <summary>Bitola do porta-estribo (mm).</summary>
    public double PortaEstriboBitola { get; }
    /// <summary>Espaçamentos do padrão do escritório (cm): pontas e vão.</summary>
    public double EspPadraoPonta { get; }
    public double EspPadraoVao { get; }
    /// <summary>Zona das pontas do padrão (cm).</summary>
    public double ZonaPadrao { get; }
    /// <summary>Estribo da aba (mm) e espaçamento (cm) do padrão.</summary>
    public double AbaEstriboPadrao { get; }
    public double AbaEspPadrao { get; }
    /// <summary>Apoio com elastômero (neoprene): Hd = 0,16·Fd; sem, 0,5·Fd.</summary>
    public bool Neoprene { get; }
    /// <summary>Comprimento do aparelho de apoio na direção da viga (cm, ≥ 1).</summary>
    public double CompApoio { get; }
    public string NomeViga { get; }
    public string ClasseAgressividade { get; }

    // ---------------- apoios, cargas e estáticas ----------------
    /// <summary>Eixos dos apoios (x, cm da ponta esquerda).</summary>
    public double Xa { get; set; }
    public double Xb { get; set; }
    /// <summary>Volume da peça (m³).</summary>
    public double Volume { get; set; }
    /// <summary>Lados com aba (0 sem aba).</summary>
    public int LadosAba { get; set; }
    /// <summary>Multiplicador da carga da aba nas verticais (os lados; sem aba, 1).</summary>
    public double NAba { get; set; }
    /// <summary>Cargas distribuídas totais (kN/m): permanente e variável.</summary>
    public double GTotal { get; set; }
    public double QTotal { get; set; }
    public List<(double X, double G)> ConcentradasG { get; set; }
    public List<(double X, double Q)> ConcentradasQ { get; set; }
    public EstaticaViga EstaticaG { get; set; }
    public EstaticaViga EstaticaQ { get; set; }
    /// <summary>Estágios de construção ligados (D57) e a viga tem capa.</summary>
    public bool Estagios { get; set; }
    /// <summary>Carga do 1º estágio (kN/m) e a estática dela.</summary>
    public double GPrimeiroEstagio { get; set; }
    public EstaticaViga EstaticaPrimeiroEstagio { get; set; }
    /// <summary>Md do 1º estágio (kN·m).</summary>
    public double MdPrimeiroEstagio { get; set; }

    // ---------------- protensão (D55) ----------------
    public List<SolicitacoesProtensao> SolicitacoesProtensao { get; set; }
    /// <summary>1ª passada, com a passiva do padrão.</summary>
    public ResultadoProtensao ProtensaoPadrao { get; set; }
    /// <summary>2ª passada, com a armadura proposta.</summary>
    public ResultadoProtensao ProtensaoFinal { get; set; }

    // ---------------- flexão ----------------
    public Flexao Material { get; set; }
    /// <summary>Área da superior + construtiva do padrão (cm²).</summary>
    public double AsSupPadrao { get; set; }
    /// <summary>Espaçamento livre horizontal mínimo entre barras (cm, 18.3.2.2).</summary>
    public double EspacamentoLivre { get; set; }
    /// <summary>Largura útil das barras de baixo (cm): a do polígono no fundo.</summary>
    public double LarguraFundo { get; set; }

    // ---------------- torção ----------------
    /// <summary>Td (kN·cm, em módulo) na seção x.</summary>
    public Func<double, double> TdEm { get; set; } = _ => 0;
    public SecaoTorcao SecaoTorcao { get; set; }
    /// <summary>Excentricidade da carga da aba (cm) e do peso da aba (cm), peso da aba (kN/m), torques por metro (kN·cm/m).</summary>
    public double ExcAba { get; set; }
    public double ExcPesoAba { get; set; }
    public double PesoAba { get; set; }
    public double MtG { get; set; }
    public double MtQ { get; set; }
    public bool TorcaoNaMontagem { get; set; }
    /// <summary>Linha da memória da torção da seção (D57); null = torção da aba.</summary>
    public string MemoriaTorcaoSecao { get; set; }

    // ---------------- cisalhamento ----------------
    /// <summary>Altura útil da peça (cm) e com a capa (cm).</summary>
    public double AlturaUtilPeca { get; set; }
    public double AlturaUtil { get; set; }
    public double Alfav2 { get; set; }
    /// <summary>Asw/s mínimo (cm²/cm) e a largura dele, a média da alma ao longo de d (cm; 17.4.1.1.1).</summary>
    public double AswMinimo { get; set; }
    public double BwMinimo { get; set; }
    public int RamosPonta { get; set; }
    public int RamosVao { get; set; }
    /// <summary>
    /// Ramos do estribo da nervura do 2º estágio (D70, 03/12/2026): 2 com a nervura mais estreita que o estribo da peça
    /// (<see cref="TemplateVigaPreMoldada.EstriboNervura"/>), 0 sem ele. Mesma bitola e mesmos espaçamentos do estribo da peça; conta só
    /// na seção composta (fase final), não na fase transitória.
    /// </summary>
    public int RamosNervura { get; set; }
    /// <summary>
    /// O estribo da nervura (D70; null = sem): a bitola e o espaçamento próprios (parâmetros da decisão de 03/12/2026) ou, vazios, os do estribo
    /// da peça escolhidos no passo 5.
    /// </summary>
    public EstriboNervuraViga EstriboNervura { get; set; }
    /// <summary>
    /// Estribo da peça aberto (U): não resiste à torção (só o fechado; NBR 6118, 17.5.1.2 e 18.3.4; D70, 03/12/2026). Com a nervura estreita é
    /// sempre false: o estribo da peça é fechado (D70, 04/12/2026; <see cref="TemplateVigaPreMoldada.EstriboDaPecaAberto"/>). O duplo (D72)
    /// conta como fechado, salvo se <see cref="TemplateVigaPreMoldada.DuploResisteTorcao"/> mudar (<see cref="TemplateVigaPreMoldada.EstriboDaPecaSemTorcao"/>).
    /// </summary>
    public bool EstriboAberto { get; set; }

    /// <summary>Nome do estribo da peça fora da torção, para a memória ("aberto (U)"; "duplo (retorno)" se a decisão da D72 mudar).</summary>
    public string NomeEstriboSemTorcao { get; set; } = "aberto (U)";

    /// <summary>Bitola (mm) do estribo da nervura com o estribo da peça ø<paramref name="phi"/>: a própria ou a dele.</summary>
    public double BitolaNervura(double phi) => EstriboNervura != null && EstriboNervura.BitolaPropria ? EstriboNervura.Bitola : phi;

    /// <summary>Espaçamento (cm) do estribo da nervura com o estribo da peça c/<paramref name="s"/>: o próprio ou o dele.</summary>
    public double EspacamentoNervura(double s) => EstriboNervura != null && EstriboNervura.Espacamento > 0 ? EstriboNervura.Espacamento : s;

    /// <summary>Asw/s do estribo da nervura (cm²/cm, os 2 ramos) com o estribo da peça ø<paramref name="phi"/> c/<paramref name="s"/>; 0 sem ele.</summary>
    public double AswNervura(double phi, double s) =>
        RamosNervura <= 0 ? 0 : RamosNervura * CalculoViga.A(BitolaNervura(phi)) / EspacamentoNervura(s);

    /// <summary>
    /// Peso do estribo da nervura na torção (D70, 03/12/2026): k = Ae,n/Ae — a área envolvida pelo eixo dele, com a altura da seção vazada
    /// da peça, sobre a Ae da peça (NBR 6118, 17.5.1.6: cada estribo fechado resiste T = 2·Ae·A90·fywd/s com a área que envolve); 0 sem ele
    /// ou com os ramos dele fora da parede he da seção vazada (D70, 04/12/2026; <see cref="NervuraNaTorcao"/>).
    /// </summary>
    public double KTorcaoNervura(double phi)
    {
        var p = NervuraNaTorcao(phi);
        return p == null || !p.NaParede ? 0 : p.K;
    }

    /// <summary>
    /// Onde o estribo da nervura fica na seção vazada equivalente da peça (D70, decisão do engenheiro de 04/12/2026: "precisa avaliar o
    /// contorno crítico"): NBR 6118, 17.5.1.4.1 — he = A/u (≥ 2·c1; senão, a alternativa pelos cantos) e as armaduras de torção contidas na
    /// parede; 17.5.1.6 — cada estribo fechado da parede resiste T = 2·Ae·A90·fywd/s. Os ramos verticais do estribo da nervura (centrado na
    /// peça) ficam a dn = (b − (bn − øn))/2 da face (eixo do ramo; bn = largura externa); só contam na torção com dn ≤ he — fora da parede o
    /// estribo está no núcleo, que a seção vazada despreza (continua contando no cortante). null = sem estribo da nervura ou sem torção.
    /// </summary>
    public NervuraTorcao NervuraNaTorcao(double phi)
    {
        var st = SecaoTorcao; var en = EstriboNervura;
        if (RamosNervura <= 0 || en == null || st == null || st.LadoB <= 1e-9) return null;
        double phiN = BitolaNervura(phi) / 10, eixos = Math.Max(0, en.Largura - phiN);
        return new NervuraTorcao
        {
            A = st.A, U = st.U, He = st.He, C1 = st.C1, B = st.B, PelosCantos = st.PelosCantos,
            Largura = en.Largura, Bitola = BitolaNervura(phi), EntreEixos = eixos,
            Dn = Math.Max(0, (st.B - eixos) / 2),
            K = Math.Max(0, Math.Min(1, eixos / st.LadoB)), LadoB = st.LadoB, LadoH = st.LadoH,
        };
    }
    /// <summary>Carga da aba subindo pelos estribos da alma (kN/cm, todos os lados).</summary>
    public double FdAbaPorCm { get; set; }
    /// <summary>Fase transitória do cortante (peça sozinha, capa fresca; passo 5), para conferir os estribos em qualquer x (D74).</summary>
    public Passos.PassoCisalhamento.Transitoria TransitoriaCortante { get; set; }
    /// <summary>Bitola (mm) e espaçamentos (cm) dos estribos propostos no passo 5.</summary>
    public double BitolaEstribo { get; set; }
    public double EspPonta { get; set; }

    public ContextoCalculoViga(ValoresTemplate v, CargasViga cargas, CoeficientesViga k, IReadOnlyList<TipoDente> catalogo,
        ResultadoAnaliseViga analise, EntradaProtensao protensao, SecaoViga secao)
    {
        k ??= new CoeficientesViga();
        cargas ??= new CargasViga();
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        V = v; Cargas = cargas; Coef = k; Catalogo = catalogo; Analise = analise; Secao = secao;
        R = new ResultadoCalculoViga { Cargas = cargas, Coef = k };
        var avisosLeitura = new List<string>();
        B = v.Numero("B"); H = v.Numero("H"); L = v.Numero("L");
        ExtremidadeE = TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, avisosLeitura);
        ExtremidadeD = TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, avisosLeitura);
        Aba = TemplateVigaPreMoldada.LerAba(v, H, L, ExtremidadeE, ExtremidadeD, avisosLeitura);
        Ressalto = TemplateVigaPreMoldada.LerRessalto(v, B, H, avisosLeitura);
        double capa = TemplateVigaPreMoldada.Capa(v);
        // a calha U não leva capa do 2º estágio (D63, 01/12/2026): também a seção digitada na janela reconhecida como calha
        if (TemplateVigaPreMoldada.CapaIgnoradaNaCalha(v) || capa > 0 && secao?.Familia == FamiliaSecaoViga.U)
        { capa = 0; R.Avisos.Add(TemplateVigaPreMoldada.AvisoCalhaSemCapa); }
        Capa = capa;
        // seção do concreto armado (D57): o polígono; sem ele, a alma b × h. Seção de gerador ou digitada: b e h do template são a
        // alma e a altura do polígono; a capa fica sobre a largura do topo dele
        SecaoPeca = secao != null ? new ConcretoArmadoSecao(secao) : ConcretoArmadoSecao.Retangulo(B, H);
        DoPoligono = secao != null && !SecaoPeca.Retangular;
        DeGerador = DoPoligono && secao.Familia != FamiliaSecaoViga.T && secao.Familia != FamiliaSecaoViga.TInvertido
                    && secao.Familia != FamiliaSecaoViga.L && secao.Familia != FamiliaSecaoViga.ComAba;
        LarguraTopo = DeGerador ? SecaoPeca.Largura(SecaoPeca.H) : B;

        Fck = v.Numero("Fck"); Fcd = Fck / k.GamaC / 10;
        AcoLongitudinal = string.IsNullOrWhiteSpace(v["LongAco"]) ? "CA-50" : v["LongAco"];
        AcoEstribo = string.IsNullOrWhiteSpace(v["EstAco"]) ? "CA-50" : v["EstAco"];
        Fyd = TabelasNbr.Fyk(AcoLongitudinal) / k.GamaS / 10; Fywk = TabelasNbr.Fyk(AcoEstribo); Fywd = Math.Min(Fywk / k.GamaS, 435) / 10;
        Fctm = TabelasNbr.Fctm(Fck) / 10; Fctd = 0.7 * Fctm / k.GamaC;
        CobFundo = v.Numero("CobFundo"); CobTopo = v.Numero("CobTopo"); CobLateral = v.Numero("CobLateral"); CobPontas = v.Numero("CobPontas");
        PesoEspecifico = v.Numero("PesoEspecifico") > 0 ? v.Numero("PesoEspecifico") / 100 : 25;   // kgf/m³ → kN/m³ (1 kgf ≈ 1 daN)
        DiametroAgregado = v.Numero("DiamAgregado") > 0 ? v.Numero("DiamAgregado") : 19;
        Padrao = TemplateVigaPreMoldada.LerLongitudinais(v, L, CobPontas, ExtremidadeE, ExtremidadeD, new List<string>());
        ArmaduraInformada = v.SimNao(TemplateVigaPreMoldada.ParLongInformada);
        BitolaEstriboPadrao = v.Numero("EstBitola") > 0 ? v.Numero("EstBitola") : 6.3;
        BitolaEstriboCm = BitolaEstriboPadrao / 10;

        Protendida = v.SimNao("Protendida");
        EntradaProtensao = protensao ?? new EntradaProtensao();
        Alcas = v.SimNao("Alcas");
        FcjSaque = v.Numero("FcjSaque") > 0 ? v.Numero("FcjSaque") : Fck;
        PortaEstriboQtd = v.Inteiro("PortaEstriboQtd");
        PortaEstriboBitola = v.Numero("PortaEstriboBitola");
        SuperiorNaPeca = TemplateVigaPreMoldada.SuperiorNaPeca(v);
        EspPadraoPonta = v.Numero("EstEspPonta") > 0 ? v.Numero("EstEspPonta") : 10;
        EspPadraoVao = v.Numero("EstEspVao") > 0 ? v.Numero("EstEspVao") : 15;
        ZonaPadrao = Math.Max(0, v.Numero("EstZonaPonta"));
        AbaEstriboPadrao = v.Numero("AbaEstBitola") > 0 ? v.Numero("AbaEstBitola") : 8;
        AbaEspPadrao = v.Numero("AbaEstEsp") > 0 ? v.Numero("AbaEstEsp") : 15;
        Neoprene = v.Numero("Neoprene") > 0;
        CompApoio = Math.Max(1, v.Numero("ApoioComp"));
        NomeViga = string.IsNullOrWhiteSpace(v["Nome"]) ? "calculado" : v["Nome"].Trim();
        ClasseAgressividade = v["ClasseAgressividade"];
    }

    /// <summary>D86: a armadura superior está no topo da peça (sem capa, pela opção da viga ou ligada pelo cálculo na protendida).</summary>
    public bool SuperiorNaPeca { get; set; }

    /// <summary>Área do porta-estribo da peça (cm²).</summary>
    public double AsPortaEstribo => Math.Max(0, PortaEstriboQtd) * CalculoViga.A(PortaEstriboBitola);

    /// <summary>Peso da laje (kN/m) que chega à viga antes da solidarização (no eixo ou nas abas, todos os lados).</summary>
    public double PesoLajeAntesDaCapa => Math.Max(0, Cargas.GLaje);

    /// <summary>Estribo de torção por ramo (cm²/cm) na seção x.</summary>
    public double As90Em(double x) => SecaoTorcao == null ? 0 : TorcaoViga.As90PorCm(SecaoTorcao, TdEm(x), Fywd);

    /// <summary>Suspensão da carga da aba (cm²/cm) na seção x: só no trecho da aba.</summary>
    public double SuspensaoAbaEm(double x) => FdAbaPorCm > 0 && Aba.Em(x) ? FdAbaPorCm / Fywd : 0;
}

/// <summary>
/// O estribo da nervura na seção vazada equivalente da peça (D70, 04/12/2026; <see cref="ContextoCalculoViga.NervuraNaTorcao"/>). cm, cm².
/// </summary>
internal sealed class NervuraTorcao
{
    /// <summary>A, u, he = A/u (ou a alternativa pelos cantos), c1 e a largura b da seção da torção da peça.</summary>
    public double A, U, He, C1, B;
    public bool PelosCantos;
    /// <summary>Largura externa do estribo da nervura, bitola (mm) e a distância entre os eixos dos ramos (bn − øn).</summary>
    public double Largura, Bitola, EntreEixos;
    /// <summary>Distância do eixo do ramo à face da peça: dn = (b − (bn − øn))/2.</summary>
    public double Dn;
    /// <summary>Lados de Ae da peça e o peso k = Ae,n/Ae = (bn − øn)/LadoB (a mesma altura).</summary>
    public double LadoB, LadoH, K;
    /// <summary>O eixo do ramo fica dentro da parede de espessura he (17.5.1.4.1): o estribo conta na torção.</summary>
    public bool NaParede => Dn <= He + 1e-9;
    public double AeN => EntreEixos * LadoH;
    public double Ae => LadoB * LadoH;
}
