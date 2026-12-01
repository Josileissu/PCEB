using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;


/// <summary>Arranjo proposto para a armadura inferior: bitola e barras na 1ª e na 2ª camada.</summary>
public sealed class ArranjoInferior
{
    public double Bitola { get; set; }
    public int N1 { get; set; }
    public int N2 { get; set; }
    public int N => N1 + N2;
    public double Area => N * Math.PI * Bitola * Bitola / 400;
    /// <summary>Altura útil (cm) do arranjo: até o centro de gravidade das barras.</summary>
    public double D { get; set; }
    public string Texto => N2 > 0 ? $"{N1} + {N2} ø{Fmt.Virgula(Bitola, "0.#")} (2 camadas)" : $"{N1} ø{Fmt.Virgula(Bitola, "0.#")}";
}

/// <summary>Resultado do cálculo de uma viga (ou da envoltória de um grupo de vigas iguais).</summary>
public sealed class ResultadoCalculoViga
{
    // geometria e cargas
    public double L { get; set; }
    public double ApoioE { get; set; }
    public double ApoioD { get; set; }
    public double Vao => L - ApoioE - ApoioD;
    public double B { get; set; }
    public double H { get; set; }
    public double Capa { get; set; }
    /// <summary>Capa do 2º estágio com a mesa colaborante (D63, item 11; NBR 6118 14.6.2.2): bf, a forma (T, L, retangular) e a conta.</summary>
    public CapaViga CapaSecao { get; set; }
    /// <summary>Largura da capa na seção composta (cm; 0 = sem capa): bf da mesa colaborante.</summary>
    public double LarguraCapa { get; set; }
    /// <summary>Seção do concreto armado (D57): a descrição do polígono (ou "retangular b × h") e se o cálculo integrou o polígono.</summary>
    public string SecaoDescricao { get; set; } = "";
    public bool SecaoPoligonal { get; set; }
    /// <summary>bw do cortante (cm): na retangular, b; no polígono, a menor largura entre a linha neutra e a armadura tracionada.</summary>
    public double Bw { get; set; }
    /// <summary>Profundidade da linha neutra no ELU do Md máximo (cm, a partir do topo; 0 = não calculada).</summary>
    public double XLn { get; set; }
    /// <summary>Flecha imediata da peça isolada na montagem, só com o peso próprio (cm; estágios de construção, NBR 9062 Tabela 9).</summary>
    public double FlechaMontagem { get; set; }
    /// <summary>Flexão oblíqua (D57): |Md|/|MRd| na direção do momento; 0 = não verificada.</summary>
    public double AproveitamentoObliqua { get; set; }
    /// <summary>Peso próprio da peça (kN/m, distribuído no comprimento) e da capa sobre a viga.</summary>
    public double G1 { get; set; }
    public double GCapa { get; set; }
    /// <summary>Vd nos apoios na fase transitória do 2º estágio (peça sozinha: PP + capa fresca + laje), kN (D62).</summary>
    public double VdTransE { get; set; }
    public double VdTransD { get; set; }
    public CargasViga Cargas { get; set; } = new CargasViga();
    public CoeficientesViga Coef { get; set; } = new CoeficientesViga();

    // esforços de cálculo
    public double MdMax { get; set; }        // kN·m
    public double XMdMax { get; set; }       // cm
    /// <summary>Momento negativo de cálculo (kN·m, negativo; 0 = sem negativo) da envoltória da análise (ligação semirrígida, D51).</summary>
    public double MdMin { get; set; }
    /// <summary>Envoltória do momento negativo: x (cm), Md− (kN·m).</summary>
    public List<(double X, double Md)> DiagramaNegativo { get; set; } = new List<(double, double)>();
    /// <summary>Armadura negativa proposta em cada ponta (D51): barras, bitola, trecho (cm da ponta esquerda) e área necessária (cm²).</summary>
    public List<(string Lado, int N, double Bitola, double Ini, double Fim, double AsNec, int Camada)> Negativas { get; } = new List<(string, int, double, double, double, double, int)>();
    /// <summary>Dentes calculados (D51, parte 3): tipos NOVOS para o catálogo ("DG 75x25 – V101") e o tipo de cada ponta na proposta.</summary>
    public List<TipoDente> DentesPropostos { get; } = new List<TipoDente>();
    public string DenteE { get; set; }
    public string DenteD { get; set; }

    /// <summary>Catálogo com os dentes calculados acrescentados (o template acha o tipo da proposta pelo nome); o original não muda.</summary>
    public List<TipoDente> CatalogoComPropostos(IEnumerable<TipoDente> catalogo) =>
        catalogo.Where(t => DentesPropostos.All(n => n.Nome != t.Nome)).Concat(DentesPropostos).ToList();

    /// <summary>Esforços da análise da viga (modelos rotulado/semirrígido e envoltória) no lugar da biapoiada; null = biapoiada.</summary>
    public string ModelosAnalise { get; set; }
    public double VdE { get; set; }          // kN (junto ao apoio)
    public double VdD { get; set; }
    public double RkE_G { get; set; }        // reações características (kN)
    public double RkE_Q { get; set; }
    public double RkD_G { get; set; }
    public double RkD_Q { get; set; }
    /// <summary>Diagrama de cálculo no vão: x (cm), Md (kN·m), Vd (kN).</summary>
    public List<(double X, double Md, double Vd)> Diagrama { get; set; } = new List<(double, double, double)>();

    // armaduras
    public double AsNec { get; set; }
    public double AsMin { get; set; }
    public double AsComprNec { get; set; }
    public double AsSupIcamento { get; set; }
    public ArranjoInferior Inferior { get; set; }
    public (int N, double Bitola) Superior { get; set; }
    public (int NPorFace, double Bitola) Pele { get; set; }
    public double EstBitola { get; set; }
    public double EspPonta { get; set; }
    public double EspVao { get; set; }
    public double ZonaPonta { get; set; }
    /// <summary>Ramos dos estribos usados no cálculo (os escolhidos na viga, D63, item 5): pontas e vão.</summary>
    public int RamosPonta { get; set; } = 2;
    public int RamosVao { get; set; } = 2;
    public double VRd2 { get; set; }
    public double Vc { get; set; }
    public double VdSobreVRd2 => VRd2 > 0 ? Math.Max(VdE, VdD) / VRd2 : 0;
    /// <summary>Momento resistente de cálculo da armadura inferior proposta (kN·m), com a altura útil dela.</summary>
    public double MRd { get; set; }
    /// <summary>Decalagem do diagrama de Md (cm), modelo I: aℓ = d·Vd,máx/(2·(Vd,máx − Vc)), entre 0,5d e d (NBR 6118, 17.4.2.2 c).</summary>
    public double Al { get; set; }
    /// <summary>Cortante resistente com os estribos propostos (kN): VRd3 = Vc + Vsw, nas pontas e no vão.</summary>
    public double VRd3Ponta { get; set; }
    public double VRd3Vao { get; set; }
    /// <summary>Fim da zona das pontas (x, cm da ponta esquerda): à esquerda até <see cref="XZonaE"/>, à direita a partir de <see cref="XZonaD"/>.</summary>
    public double XZonaE { get; set; }
    public double XZonaD { get; set; }

    // torção (NBR 6118, 17.5.1 e 17.7.2; θ = 45°, o mesmo do modelo I do cortante)
    /// <summary>Momento de torção de cálculo junto aos apoios (kN·m); 0 = sem torção (sem carga na aba).</summary>
    public double TdE { get; set; }
    public double TdD { get; set; }
    public double TdMax => Math.Max(TdE, TdD);
    /// <summary>Seção vazada equivalente da alma: espessura he, área Ae e perímetro ue (cm, cm², cm).</summary>
    public double He { get; set; }
    public double Ae { get; set; }
    public double Ue { get; set; }
    /// <summary>Torção máxima resistida pelas bielas (kN·m).</summary>
    public double TRd2 { get; set; }
    /// <summary>Estribo de torção por ramo (cm²/m) e armadura longitudinal de torção por metro de perímetro (cm²/m), no apoio.</summary>
    public double As90 { get; set; }
    public double AslPorM { get; set; }
    /// <summary>Diagrama do momento de torção de cálculo: x (cm), Td (kN·m).</summary>
    public List<(double X, double Td)> DiagramaTorcao { get; set; } = new List<(double, double)>();

    // aba de laje como consolo corrido (D51, parte 2)
    /// <summary>Força de cálculo na aba por metro (kN/m, por lado), a/d, tirante (cm²/m), estribo da aba proposto e suspensão na alma (cm²/m).</summary>
    public double FdAba { get; set; }
    public double AdAba { get; set; }
    public double AsTirAba { get; set; }
    public double AbaEstBitola { get; set; }
    public double AbaEstEsp { get; set; }
    public double AsSuspAba { get; set; }
    /// <summary>Ligação viga–capa (2º estágio, NBR 9062 6.3): tensão de cálculo e resistente na interface (kN/cm²) e As/s que a atravessa (cm²/m).</summary>
    public double TauSd { get; set; }
    public double TauRd { get; set; }
    public double AsInterface { get; set; }
    /// <summary>Consolo lateral para outra viga (aba curta, D51 parte 4): Fd (kN), a/d, tirante (cm²) e suspensão na alma (cm²).</summary>
    public double FdConsolo { get; set; }
    public double AdConsolo { get; set; }
    public double AsTirConsolo { get; set; }
    public double AsSuspConsolo { get; set; }
    /// <summary>Estribos de suspensão extras da alma no trecho do consolo (template: ConsoloSuspQtd).</summary>
    public int ConsoloSuspQtd { get; set; }

    // ELS
    public double FlechaImediata { get; set; }
    public double FlechaTotal { get; set; }
    public double Contraflecha { get; set; }
    public double Wk { get; set; }

    /// <summary>Cálculo da protensão (viga com "Protendida" = Sim, D55): grupos, forças, perdas, tensões, ELU, flechas; null = viga armada.</summary>
    public ResultadoProtensao Protensao { get; set; }

    public ListaVerificacoes Verificacoes { get; } = new ListaVerificacoes();
    public List<PassoMemoria> Memoria { get; } = new List<PassoMemoria>();
    public List<string> Avisos { get; } = new List<string>();
    /// <summary>Valores do template com a armadura proposta (o detalhamento sai deles, no CAD e no Revit).</summary>
    public ValoresTemplate Proposta { get; set; }

    /// <summary>Resumo da armadura proposta, uma linha por item (janela do Revit e relatório).</summary>
    public List<string> ResumoProposta()
    {
        string Nm(double x, string f = "0.#") => Fmt.Virgula(x, f);
        var l = new List<string>();
        if (Inferior != null) l.Add($"Inferior: {Inferior.Texto} ({Nm(Inferior.Area, "0.00")} cm² ≥ {Nm(Math.Max(AsNec, AsMin), "0.00")} cm²)");
        if (Superior.N > 0 && Capa <= 0) l.Add($"Superior: {Superior.N} ø{Nm(Superior.Bitola)}");
        foreach (var ng in Negativas) l.Add($"Negativa ({ng.Lado}): {ng.N} ø{Nm(ng.Bitola)}, de {Nm(ng.Ini, "0")} a {Nm(ng.Fim, "0")} cm");
        if (Pele.NPorFace > 0) l.Add($"Pele: {Pele.NPorFace} ø{Nm(Pele.Bitola)} por face");
        if (EstBitola > 0)
            l.Add(ZonaPonta > 0 ? $"Estribos: ø{Nm(EstBitola)} c/{Nm(EspPonta)} nas pontas ({Nm(ZonaPonta, "0")} cm) e c/{Nm(EspVao)} no vão"
                                : $"Estribos: ø{Nm(EstBitola)} c/{Nm(EspVao)}");
        if (AbaEstBitola > 0) l.Add($"Estribo da aba: ø{Nm(AbaEstBitola)} c/{Nm(AbaEstEsp)}");
        foreach (var t in DentesPropostos)
            l.Add($"Dente {t.Nome}: tirante {t.TiranteQtd} ø{Nm(t.TiranteBitola)} C={Nm(t.TiranteComp, "0")}; suspensão {t.SuspQtd} ø{Nm(t.SuspBitola)}; " +
                  $"costura {t.CosturaQtd} ø{Nm(t.CosturaBitola)} (pernas {Nm(t.CosturaPerna, "0")}); estribos do dente {t.EstGerberQtd} ø{Nm(t.EstGerberBitola)}; grampo {t.GrampoQtd} ø{Nm(t.GrampoBitola)} (pernas {Nm(t.GrampoPerna, "0")})");
        if (Contraflecha > 0) l.Add($"Contraflecha: {Nm(Contraflecha)} cm");
        return l;
    }

    /// <summary>Leva o cálculo para o relatório do grupo (D37): cargas e proposta nos dados, verificações K, memória e diagramas.</summary>
    public void PreencherRelatorio(RelatorioGrupo g)
    {
        string Nm(double x, string f = "0.##") => Fmt.Virgula(x, f);
        void D(string k, string v) => g.Dados.Add(new KeyValuePair<string, string>(k, v));
        D("Vão de cálculo", $"{Nm(Vao, "0.#")} cm (apoios a {Nm(ApoioE, "0.#")} e {Nm(ApoioD, "0.#")} cm das pontas)");
        D("Cargas (características)", $"g1 = {Nm(G1)} kN/m (peso próprio)" + (GCapa > 0 ? $"; capa {Nm(GCapa)} kN/m" : "") +
                                      $"; g2 = {Nm(Cargas.G)} kN/m; q = {Nm(Cargas.Q)} kN/m" +
                                      (Cargas.Concentradas.Count > 0 ? $"; concentradas: {CargasViga.TextoConcentradas(Cargas.Concentradas)}" : ""));
        if (Cargas.GAba > 0 || Cargas.QAba > 0)
            D("Cargas na aba (por lado)", $"g = {Nm(Cargas.GAba)} kN/m; q = {Nm(Cargas.QAba)} kN/m");
        D("Esforços de cálculo", $"Md,máx = {Nm(MdMax, "0.0")} kN·m; Vd = {Nm(VdE, "0.0")} / {Nm(VdD, "0.0")} kN (apoios esquerdo / direito)" +
                                 (TdMax > 0 ? $"; Td = {Nm(TdE, "0.0")} / {Nm(TdD, "0.0")} kN·m" : ""));
        D("Reações características", $"esquerda G {Nm(RkE_G, "0.0")} + Q {Nm(RkE_Q, "0.0")} kN; direita G {Nm(RkD_G, "0.0")} + Q {Nm(RkD_Q, "0.0")} kN");
        D("Armadura proposta", string.Join("; ", ResumoProposta()));
        g.Verificacoes.Juntar(Verificacoes);
        g.Memoria.AddRange(Memoria);
        var vao = Diagrama.Where(p => p.X >= ApoioE - 1e-6 && p.X <= L - ApoioD + 1e-6).ToList();
        g.Diagramas.Add(new DiagramaRelatorio
        {
            Titulo = "Momento fletor de cálculo Md (kN·m)", Unidade = "kN·m", PositivoParaBaixo = true,
            Pontos = vao.Select(p => (p.X, p.Md)).ToList(), Apoios = { ApoioE, L - ApoioD },
        });
        g.Diagramas.Add(new DiagramaRelatorio
        {
            Titulo = "Força cortante de cálculo Vd (kN)", Unidade = "kN",
            Pontos = vao.Select(p => (p.X, p.Vd)).ToList(), Apoios = { ApoioE, L - ApoioD },
        });
        if (TdMax > 0)
            g.Diagramas.Add(new DiagramaRelatorio
            {
                Titulo = "Momento de torção de cálculo Td (kN·m)", Unidade = "kN·m",
                Pontos = DiagramaTorcao.ToList(), Apoios = { ApoioE, L - ApoioD },
            });
        if (Protensao != null && Protensao.Modelos.Count > 0)
        {
            var mp = Protensao.Modelos[0];
            g.Diagramas.Add(new DiagramaRelatorio
            {
                Titulo = "Força de protensão no tempo infinito P∞ (kN)", Unidade = "kN",
                Pontos = mp.X.Select((x, i) => (x, mp.PInf[i])).ToList(), Apoios = { ApoioE, L - ApoioD },
            });
        }
    }
}

/// <summary>
/// Cálculo da viga pré-moldada de concreto armado biapoiada (D40, 22/11/2026), sem protensão: esforços pelas cargas digitadas,
/// ELU de flexão (NBR 6118 17.2) e de cisalhamento (modelo I, 17.4.2.2), armadura mínima (17.3.5.2), pele (17.3.5.2.3), ancoragem no
/// apoio (18.3.2.4), dente Gerber (NBR 9062 7.4, tirante pelo consolo 7.3 e suspensão), içamento (momento negativo nas alças), ELS de
/// flecha (17.3.2.1, Branson + fluência) e de abertura de fissuras (17.3.3.2). Devolve a armadura PROPOSTA nos valores do template
/// (longitudinais, estribos e zonas), a memória de cálculo e as verificações (códigos K) para o relatório (D37).
/// O padrão do escritório (valores de partida) é o mínimo: a proposta não afrouxa espaçamentos nem tira barras do padrão.
/// </summary>
public static class CalculoViga
{
    public static readonly double[] BitolasLong = { 10, 12.5, 16, 20, 25, 32 };
    public static readonly double[] BitolasEst = { 5, 6.3, 8, 10, 12.5 };
    public static readonly double[] BitolasPele = { 8, 10, 12.5 };

    private static string N(double x, string f = "0.##") => Fmt.Virgula(x, f);
    private static double A(double phiMm) => Math.PI * phiMm * phiMm / 400;   // cm²

    /// <summary>Distância da ponta ao eixo do apoio (cm) quando não foi digitada: o furo do pino; sem furo, o meio do dente; ponta reta, 10 cm.</summary>
    public static double ApoioAutomatico(ExtremidadeViga x) =>
        x.Furos > 0 && x.DistFuro > 0 ? x.DistFuro : x.TemDente ? x.CompDente / 2 : 10;

    /// <param name="analise">Análise da viga (D51, CAD): a envoltória dos modelos rotulado e semirrígido dá Md (positivo e negativo), Vd e
    /// as reações; os apoios são os dela. Null = biapoiada pelas cargas (o cálculo do Revit, D40).</param>
    /// <param name="protensao">Parâmetros da protensão (só com "Protendida" = Sim no template); null = os de partida.</param>
    /// <param name="secao">Seção do vão como polígono (D57): o concreto armado integra o polígono em faixas b(z) (flexão, bw do cortante,
    /// estádio II, torção). Null = a alma b × h do template (o cálculo de antes; a retangular dá exatamente os mesmos números).</param>
    public static ResultadoCalculoViga Calcular(ValoresTemplate v, CargasViga cargas, CoeficientesViga k = null, IReadOnlyList<TipoDente> catalogo = null,
        ResultadoAnaliseViga analise = null, EntradaProtensao protensao = null, SecaoViga secao = null)
    {
        k ??= new CoeficientesViga();
        cargas ??= new CargasViga();
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        var r = new ResultadoCalculoViga { Cargas = cargas, Coef = k };
        var avisosLeitura = new List<string>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, avisosLeitura);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, avisosLeitura);
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, avisosLeitura);
        var ress = TemplateVigaPreMoldada.LerRessalto(v, b, h, avisosLeitura);
        double capa = TemplateVigaPreMoldada.Capa(v);
        // a calha U não leva capa do 2º estágio (D63, 01/12/2026): também a seção digitada na janela reconhecida como calha
        if (TemplateVigaPreMoldada.CapaIgnoradaNaCalha(v) || capa > 0 && secao?.Familia == FamiliaSecaoViga.U)
        { capa = 0; r.Avisos.Add(TemplateVigaPreMoldada.AvisoCalhaSemCapa); }
        r.L = L; r.B = b; r.H = h; r.Capa = capa;
        // seção do concreto armado (D57): o polígono; sem ele, a alma b × h. Seção de gerador ou digitada: b e h do template são a alma e a
        // altura do polígono; a capa fica sobre a largura do topo dele
        var ca = secao != null ? new ConcretoArmadoSecao(secao) : ConcretoArmadoSecao.Retangulo(b, h);
        bool doPoligono = secao != null && !ca.Retangular;
        bool deGerador = doPoligono && secao.Familia != FamiliaSecaoViga.T && secao.Familia != FamiliaSecaoViga.TInvertido && secao.Familia != FamiliaSecaoViga.L && secao.Familia != FamiliaSecaoViga.ComAba;
        double bTopo = deGerador ? ca.Largura(ca.H) : b;
        r.SecaoDescricao = secao?.Descricao ?? $"retangular {N(b, "0.#")} × {N(h, "0.#")}";
        r.SecaoPoligonal = doPoligono;

        double fck = v.Numero("Fck"), fcd = fck / k.GamaC / 10;                 // kN/cm²
        string acoL = string.IsNullOrWhiteSpace(v["LongAco"]) ? "CA-50" : v["LongAco"], acoT = string.IsNullOrWhiteSpace(v["EstAco"]) ? "CA-50" : v["EstAco"];
        double fyd = TabelasNbr.Fyk(acoL) / k.GamaS / 10, fywk = TabelasNbr.Fyk(acoT), fywd = Math.Min(fywk / k.GamaS, 435) / 10;
        double fctm = TabelasNbr.Fctm(fck) / 10, fctd = 0.7 * fctm / k.GamaC;   // kN/cm²
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobL = v.Numero("CobLateral"), cobP = v.Numero("CobPontas");
        double gc = v.Numero("PesoEspecifico") > 0 ? v.Numero("PesoEspecifico") / 100 : 25;   // kgf/m³ → kN/m³ (1 kgf ≈ 1 daN)
        double dagg = v.Numero("DiamAgregado") > 0 ? v.Numero("DiamAgregado") : 19;
        var padrao = TemplateVigaPreMoldada.LerLongitudinais(v, L, cobP, e, d, new List<string>());
        double phiT0 = v.Numero("EstBitola") > 0 ? v.Numero("EstBitola") : 6.3;

        // ---------------- 1. geometria, apoios e cargas ----------------
        r.ApoioE = analise != null ? analise.ApoioE : cargas.ApoioE > 0 ? cargas.ApoioE : ApoioAutomatico(e);
        r.ApoioD = analise != null ? analise.ApoioD : cargas.ApoioD > 0 ? cargas.ApoioD : ApoioAutomatico(d);
        // composta com a capa (2º estágio): a mesa colaborante da NBR 6118 (14.6.2.2, D63 item 11) — T com abas de laje dos dois lados,
        // L com laje de um lado (aba ou ressalto), retangular sem laje lateral; a = o vão de cálculo (biapoiada)
        // a = ℓ × o fator da opção da viga; seção poligonal (I, calha, terça, vértices): a capa no topo do polígono (ajuste de 01/12/2026)
        var capaSec = deGerador ? TemplateVigaPreMoldada.CapaPoligono(v, secao, L, e, d, r.Vao) : TemplateVigaPreMoldada.LerCapa(v, b, L, e, d, aba, ress, r.Vao);
        double bCapa = deGerador ? capaSec.Bf : bTopo + capaSec.B1E + capaSec.B1D;
        var caC = capa > 0 ? new ConcretoArmadoSecao(ca.Secao, capa, bCapa) : ca;
        r.CapaSecao = capaSec; r.LarguraCapa = capa > 0 ? bCapa : 0;
        double vol = TemplateVigaPreMoldada.Volume(b, h, L, e, d) + aba.VolumeCm3 / 1e6 + ress.VolumeCm3(L) / 1e6;   // m³
        // com a análise, o peso próprio é o dela (o mesmo volume; com a seção do vão poligonal, o do polígono — D56)
        r.G1 = analise != null ? analise.PPViga : vol * gc / (L / 100);
        r.GCapa = capa > 0 ? bTopo * capa / 1e4 * gc : 0;
        // carga da laje na aba (por lado): entra nas verticais como distribuída no comprimento todo (a favor da segurança quando a
        // aba é parcial) e gera a torção do passo 10
        int ladosAba = aba.Existe ? aba.Lados : 0;
        if (!aba.Existe && (cargas.GAba > 0 || cargas.QAba > 0))
            r.Avisos.Add("Há carga na aba, mas a viga não tem aba no template: a carga entrou como vertical no eixo, sem torção — conferir.");
        double nAba = aba.Existe ? ladosAba : 1;
        double gTot = r.G1 + r.GCapa + cargas.G + nAba * cargas.GAba, qTot = cargas.Q + nAba * cargas.QAba;   // kN/m
        var pg = cargas.Concentradas.Select(p => (p.X, p.G)).ToList();
        var pq = cargas.Concentradas.Select(p => (p.X, p.Q)).ToList();
        double xa = r.ApoioE, xb = L - r.ApoioD;
        var eg = new EstaticaViga(L, xa, xb, gTot / 100, pg);
        var eq = new EstaticaViga(L, xa, xb, qTot / 100, pq);
        // 1º estágio (peça sozinha): todas as permanentes; com os estágios de construção (D57, NBR 9062 11.3 a), só o que chega antes da
        // solidarização com a capa: peso próprio, capa fresca e laje. As concentradas permanentes entram DEPOIS, na seção composta
        // (decisão do engenheiro, 27/11/2026)
        bool estagios = cargas.Estagios && capa > 0;
        double g1Est = estagios ? r.G1 + r.GCapa + nAbaLaje(cargas, aba) : gTot;
        var eg1 = estagios ? new EstaticaViga(L, xa, xb, g1Est / 100) : new EstaticaViga(L, xa, xb, g1Est / 100, pg);
        r.RkE_G = eg.Ra; r.RkD_G = eg.Rb; r.RkE_Q = eq.Ra; r.RkD_Q = eq.Rb;
        if (analise != null)
        {
            // reações da análise: o maior dos modelos, G = PP + CP e Q = SC
            r.RkE_G = analise.Modelos.Max(m => m.Reacoes[CasoViga.PP].E + m.Reacoes[CasoViga.CP].E);
            r.RkD_G = analise.Modelos.Max(m => m.Reacoes[CasoViga.PP].D + m.Reacoes[CasoViga.CP].D);
            r.RkE_Q = analise.Modelos.Max(m => m.Reacoes[CasoViga.SC].E);
            r.RkD_Q = analise.Modelos.Max(m => m.Reacoes[CasoViga.SC].D);
            r.ModelosAnalise = string.Join(" + ", analise.Modelos.Select(m => m.Nome));
        }

        var m1 = new PassoMemoria { Titulo = "1. Geometria, apoios e cargas (valores característicos)" };
        m1.Linhas.Add($"Seção {N(b, "0.#")} × {N(h, "0.#")} cm" + (capa > 0 ? $" + capa de {N(capa, "0.#")} cm (2º estágio)" : "") +
                      (doPoligono ? "" : aba.Existe ? "; seção com aba: o cálculo usa a alma (b × h), a favor da segurança" : "") + $"; comprimento L = {N(L, "0.#")} cm.");
        if (doPoligono)
            m1.Linhas.Add($"Seção como polígono (D57): {secao.Descricao}; A = {N(ca.Ac, "0.#")} cm², CG a {N(secao.CG.Z, "0.0")} cm do fundo, I = {N(secao.Inercia, "0")} cm⁴ " +
                          "(integração no contorno); a flexão integra o bloco comprimido nas larguras b(z) (NBR 6118, 17.2.2).");
        m1.Linhas.Add($"Apoios: {N(r.ApoioE, "0.#")} cm da ponta esquerda e {N(r.ApoioD, "0.#")} cm da direita" +
                      (cargas.ApoioE > 0 || cargas.ApoioD > 0 ? " (digitados)" : " (eixo do pino; sem pino, meio do dente; ponta reta, 10 cm)") +
                      $" → vão de cálculo ℓ = {N(r.Vao, "0.#")} cm.");
        m1.Linhas.Add($"Peso próprio: volume {N(vol, "0.000")} m³ × {N(gc, "0.#")} kN/m³ / {N(L / 100, "0.00")} m = g1 = {N(r.G1, "0.00")} kN/m.");
        if (capa > 0) m1.Linhas.Add($"Capa sobre a viga: {N(b / 100, "0.00")} × {N(capa / 100, "0.00")} m × {N(gc, "0.#")} kN/m³ = {N(r.GCapa, "0.00")} kN/m.");
        if (capa > 0) m1.Linhas.Add(capaSec.Memoria() + (capaSec.TemMesa ? " A capa fora da viga (sobre a laje) é carga da laje (g2), não entra no peso próprio." : ""));
        m1.Linhas.Add($"Permanente adicional (digitada): g2 = {N(cargas.G, "0.00")} kN/m; variável: q = {N(cargas.Q, "0.00")} kN/m.");
        if (cargas.GAba > 0 || cargas.QAba > 0)
            m1.Linhas.Add($"Na aba (por lado{(ladosAba == 2 ? ", dois lados" : "")}): g = {N(cargas.GAba, "0.00")} kN/m, q = {N(cargas.QAba, "0.00")} kN/m → " +
                          $"somadas às verticais: g = {N(nAba * cargas.GAba, "0.00")} e q = {N(nAba * cargas.QAba, "0.00")} kN/m.");
        foreach (var p in cargas.Concentradas)
            m1.Linhas.Add($"Concentrada em x = {N(p.X, "0.#")} cm: G = {N(p.G, "0.##")} kN, Q = {N(p.Q, "0.##")} kN.");
        m1.Linhas.Add($"Reações características: esquerda G = {N(eg.Ra, "0.0")} kN, Q = {N(eq.Ra, "0.0")} kN; direita G = {N(eg.Rb, "0.0")} kN, Q = {N(eq.Rb, "0.0")} kN.");
        r.Memoria.Add(m1);
        if (cargas.Vazia) r.Avisos.Add("Sem cargas digitadas: o cálculo usa só o peso próprio da peça.");
        foreach (var p in cargas.Concentradas.Where(p => p.X < xa || p.X > xb))
            r.Avisos.Add($"Carga concentrada em x = {N(p.X, "0.#")} cm fica fora dos apoios (balanço): conferir.");

        // ---------------- protensão (D55): esforços por modelo e o cálculo com a armadura passiva do padrão ----------------
        bool protendida = v.SimNao("Protendida");
        protensao ??= new EntradaProtensao();
        List<SolicitacoesProtensao> solsProt = null;
        ResultadoProtensao rp0 = null;
        if (protendida)
        {
            solsProt = analise != null
                ? analise.Modelos.Select(m => SolicitacoesProtensao.DaAnalise(analise, m, protensao.CargaConstrucao)).ToList()
                : new List<SolicitacoesProtensao>
                {
                    SolicitacoesProtensao.Biapoiada(L, xa, xb, r.G1, r.GCapa, cargas.G + nAba * cargas.GAba, cargas.Q + nAba * cargas.QAba, cargas.Concentradas,
                        protensao.CargaConstrucao * (b + 100) / 100),
                };
            rp0 = CalculoProtensao.Calcular(v, solsProt, PassivaDoPadrao(padrao, b, h, cobF, cobT, phiT0), cargas.FckCapa, protensao, k, catalogo);
        }

        // ---------------- 2. esforços de cálculo (ELU, combinação normal) ----------------
        double Md(double x) => (k.GamaG * eg.M(x) + k.GamaQ * eq.M(x)) / 100;          // kN·m
        double Vd(double x) => k.GamaG * eg.V(x) + k.GamaQ * eq.V(x);                   // kN
        if (analise == null)
        {
            foreach (double x in eg.Pontos().Concat(eq.Pontos()).Distinct().OrderBy(x => x))
                r.Diagrama.Add((x, Md(x), Vd(x)));
        }
        else
        {
            // envoltória da análise (D51): o maior Md positivo e o Vd de maior módulo em cada x; o negativo à parte
            foreach (var p in analise.Envoltoria.Where(p => p.X >= xa - 1e-6 && p.X <= xb + 1e-6))
                r.Diagrama.Add((p.X, p.MMax, Math.Abs(p.VMax) >= Math.Abs(p.VMin) ? p.VMax : p.VMin));
            foreach (var p in analise.Envoltoria.Where(p => p.MMin < -1e-6)) r.DiagramaNegativo.Add((p.X, p.MMin));
            r.MdMin = r.DiagramaNegativo.Count > 0 ? r.DiagramaNegativo.Min(p => p.Md) : 0;
        }
        var max = r.Diagrama.OrderByDescending(p => p.Md).First();
        r.MdMax = max.Md; r.XMdMax = max.X;
        r.VdE = analise == null ? Math.Abs(Vd(xa + 1e-6)) : r.Diagrama.Where(p => p.X <= (xa + xb) / 2).Max(p => Math.Abs(p.Vd));
        r.VdD = analise == null ? Math.Abs(Vd(xb - 1e-6)) : r.Diagrama.Where(p => p.X >= (xa + xb) / 2).Max(p => Math.Abs(p.Vd));
        double MdG1 = k.GamaG * r.Diagrama.Max(p => eg1.M(p.X)) / 100;   // 1º estágio
        var m2 = new PassoMemoria { Titulo = "2. Esforços de cálculo (ELU, combinação normal: Fd = γg·G + γq·Q)" };
        m2.Linhas.Add($"γg = {N(k.GamaG)}; γq = {N(k.GamaQ)} (NBR 6118, Tabela 11.1).");
        if (analise != null)
            m2.Linhas.Add($"Esforços da análise da viga (envoltória de: {r.ModelosAnalise}); Md,mín = {N(r.MdMin, "0.0")} kN·m (negativo das ligações).");
        m2.Linhas.Add($"Md,máx = {N(r.MdMax, "0.0")} kN·m em x = {N(r.XMdMax, "0")} cm" +
                      (cargas.Concentradas.Count == 0 && analise == null ? $" (= (γg·g + γq·q)·ℓ²/8 = ({N(k.GamaG * gTot, "0.00")} + {N(k.GamaQ * qTot, "0.00")})·{N(r.Vao / 100, "0.00")}²/8)" : "") + ".");
        m2.Linhas.Add($"Vd junto aos apoios: esquerdo {N(r.VdE, "0.0")} kN; direito {N(r.VdD, "0.0")} kN (no eixo do apoio, sem a redução de 17.4.1.2.1, a favor da segurança).");
        if (capa > 0 && !estagios) m2.Linhas.Add($"1º estágio (peça sozinha, todas as permanentes): Md,1 = {N(MdG1, "0.0")} kN·m.");
        if (estagios)
            m2.Linhas.Add($"Estágios de construção (D57; NBR 9062, 11.3 a): a peça sozinha, sem solidarização com a capa, recebe g = PP {N(r.G1, "0.00")} + capa {N(r.GCapa, "0.00")} + laje " +
                          $"{N(g1Est - r.G1 - r.GCapa, "0.00")} = {N(g1Est, "0.00")} kN/m → Md,1 = {N(MdG1, "0.0")} kN·m na seção da peça; o resto (CP, SC e as concentradas) na seção composta.");
        else if (cargas.Estagios) r.Avisos.Add("Estágios de construção ligados, mas a viga não tem capa de 2º estágio: a seção é a mesma nos dois estágios.");
        r.Memoria.Add(m2);

        // ---------------- 3. flexão: armadura inferior ----------------
        var mat = new Flexao(fck, fcd, fyd);
        double phiTcm = phiT0 / 10;
        // viga protendida: a passiva inferior é a que falta ao ELU com as cordoalhas (com o Md,mín e a construção) e à tração no ato
        r.AsMin = protendida ? 0 : TabelasNbr.RhoMinVigaPct(fck) / 100 * ca.Ac;   // ρmín·Ac (Tabela 17.3); na retangular, b·h
        double asSupPadrao = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior || l.Funcao == TemplateVigaPreMoldada.FConstrutiva)
            .Sum(l => l.Quantidade * A(l.Bitola));
        double AsNec(double dd, out double asCompr, out double xd)
        {
            if (rp0 != null) { asCompr = 0; xd = 0; return Math.Max(rp0.AsPassivaNec, rp0.AsAtoBase); }
            var f2 = caC.Armadura(mat, r.MdMax * 100, dd + capa, cobT + phiTcm + 0.8);
            asCompr = f2.AsCompr; xd = f2.XsobreD;
            double a = f2.As;
            if (capa > 0)
            {
                var f1 = ca.Armadura(mat, MdG1 * 100, dd, cobT + phiTcm + 0.8);
                if (f1.As > a) { a = f1.As; asCompr = Math.Max(asCompr, f1.AsCompr); xd = f1.XsobreD; }
            }
            return a;
        }
        ArranjoInferior melhor = null;
        double melhorNota = double.MaxValue, asNecMelhor = 0, asComprMelhor = 0, xdMelhor = 0;
        // largura útil das barras de baixo: a do polígono no fundo (na retangular, b)
        double bFundo = ca.Retangular ? b : Math.Min(ca.Largura(cobF + phiTcm + 0.5), ca.Largura(cobF + phiTcm + 4));
        double ah = Math.Max(2, 1.2 * dagg / 10), wUtil = bFundo - 2 * cobL - 2 * phiTcm;
        double phiPadrao = padrao.Where(l => l.Inferior).Select(l => l.Bitola).DefaultIfEmpty(0).Max();
        foreach (double phi in BitolasLong)
        {
            double pc = phi / 10, ahP = Math.Max(ah, pc);
            int nMax = (int)Math.Floor((wUtil + ahP) / (pc + ahP) + 1e-9);
            if (nMax < 2) continue;
            for (int n = 2; n <= 2 * nMax; n++)
            {
                int n1 = Math.Min(n, nMax), n2 = n - n1;
                if (n2 == 1) { n1 = n - 2; n2 = 2; }   // 2ª camada com pelo menos 2 barras (nos cantos do estribo)
                if (n1 < n2 || n1 < 2) continue;
                double y1 = cobF + phiTcm + pc / 2, y2 = y1 + pc + Math.Max(2, pc);
                double ycg = (n1 * y1 + n2 * y2) / n;
                var arr = new ArranjoInferior { Bitola = phi, N1 = n1, N2 = n2, D = h - ycg };
                double nec = AsNec(arr.D, out double ac, out double xd);
                if (arr.Area < Math.Max(nec, r.AsMin) - 1e-9) continue;
                if (arr.Area > 0.04 * ca.Ac) continue;
                // nota: área (cm²) + penalidade da 2ª camada e do número de barras; bitola menor que a do padrão só se for bem melhor
                double nota = arr.Area * (n2 > 0 ? 1.06 : 1) + 0.25 * n + (phi < phiPadrao - 1e-6 ? 0.5 : 0);
                if (nota < melhorNota - 1e-9) { melhorNota = nota; melhor = arr; asNecMelhor = nec; asComprMelhor = ac; xdMelhor = xd; }
                break;   // mais barras da mesma bitola só pioram a nota
            }
        }
        var m3 = new PassoMemoria { Titulo = "3. Flexão no ELU — armadura inferior (NBR 6118, 17.2.2)" };
        m3.Linhas.Add($"fcd = fck/γc = {N(fck)}/{N(k.GamaC)} = {N(fcd * 10, "0.00")} MPa; fyd = {N(fyd * 10, "0.0")} MPa; λ = {N(mat.Lambda, "0.00")}; αc = {N(mat.AlfaC, "0.00")}; x/d ≤ {N(mat.XdLim)} (14.6.4.3).");
        if (protendida)
            m3.Linhas.Add($"Viga protendida: As,nec = a passiva que falta ao ELU com as cordoalhas (passo P7, com o Md,mín e a construção) = {N(rp0.AsPassivaNec)} cm² " +
                          $"e a da tração no ato na base (P6) = {N(rp0.AsAtoBase)} cm²; o mínimo de concreto armado (Tabela 17.3) não se aplica.");
        else
            m3.Linhas.Add($"As,mín = ρmín·b·h = {N(TabelasNbr.RhoMinVigaPct(fck), "0.000")} % × {N(b, "0.#")} × {N(h, "0.#")} = {N(r.AsMin)} cm² (Tabela 17.3).");
        if (melhor == null)
        {
            r.Avisos.Add("Flexão: nenhum arranjo de até duas camadas resolve a armadura inferior nesta seção — aumentar a altura ou a largura da viga.");
            r.Verificacoes.Add(K("K1", "Flexão", "Armadura inferior de flexão (ELU)", $"Md = {N(r.MdMax, "0.0")} kN·m", "arranjo em até 2 camadas", true,
                "NBR 6118, 17.2.2", dica: "Aumente a seção."));
            m3.Linhas.Add("Nenhum arranjo de barras cabe na seção: aumentar a seção.");
        }
        else if (protendida)
        {
            r.Inferior = melhor; r.AsNec = asNecMelhor;
            m3.Linhas.Add($"Proposta: {melhor.Texto} = {N(melhor.Area)} cm² (espaçamento livre ≥ {N(ah, "0.0#")} cm, 18.3.2.2).");
            r.Verificacoes.Add(K("K1", "Flexão", "Armadura passiva inferior (ELU com a protensão e tração no ato)", $"{melhor.Texto} = {N(melhor.Area)} cm²",
                $"≥ As,nec = {N(asNecMelhor)} cm²", false, "NBR 6118, 17.2.2 e 17.2.4.3.2 c"));
        }
        else
        {
            r.Inferior = melhor; r.AsNec = asNecMelhor; r.AsComprNec = asComprMelhor;
            double dd = melhor.D;
            {
                // MRd da armadura proposta (só a tracionada; a linha neutra limitada ao x/d de ductilidade)
                r.MRd = caC.MRd(mat, melhor.Area, dd + capa) / 100;
            }
            var f = caC.Armadura(mat, r.MdMax * 100, dd + capa, cobT + phiTcm + 0.8);
            r.XLn = f.X;
            m3.Linhas.Add($"d = h − (cobrimento + estribo + CG das barras) = {N(dd, "0.0")} cm" + (capa > 0 ? $" (peça); com a capa, d = {N(dd + capa, "0.0")} cm" : "") + ".");
            if (capaSec.TemMesa)
                m3.Linhas.Add($"Momento positivo no 2º estágio: a mesa colaborante (bf = {N(bCapa, "0.#")} cm, hf = {N(capa, "0.#")} cm, seção {capaSec.Forma}) entra na compressão; " +
                              (mat.Lambda * f.X <= capa + 1e-9 ? $"λx = {N(mat.Lambda * f.X, "0.0")} cm ≤ hf: o bloco comprimido fica na capa." : $"λx = {N(mat.Lambda * f.X, "0.0")} cm > hf: o bloco comprimido desce na alma."));
            if (doPoligono || !caC.Retangular)
                m3.Linhas.Add($"Bloco comprimido integrado {(doPoligono ? "no polígono" : "na seção composta")}: αc·fcd{(caC.FatorBloco(f.X, true) < 1 ? "·0,9 (largura diminui para a borda comprimida, 17.2.2 e)" : "")}·∫b(z)dz em λx, " +
                              $"momento em torno da armadura: x = {N(f.X, "0.0")} cm → x/d = {N(f.XsobreD, "0.000")}" + (f.AsCompr > 0 ? $" > {N(mat.XdLim)}: armadura dupla, As' = {N(f.AsCompr)} cm²" : "") + ".");
            else
            m3.Linhas.Add($"x = (d/λ)·[1 − √(1 − 2·Md/(αc·fcd·b·d²))] = {N(f.X, "0.0")} cm → x/d = {N(f.XsobreD, "0.000")}" +
                          (f.AsCompr > 0 ? $" > {N(mat.XdLim)}: armadura dupla, As' = {N(f.AsCompr)} cm²" : "") + ".");
            m3.Linhas.Add($"As = {(doPoligono || !caC.Retangular ? "Rcc/fyd" : "Md/(fyd·(d − λx/2))")} = {N(f.As)} cm²" + (capa > 0 ? $"; 1º estágio: {N(ca.Armadura(mat, MdG1 * 100, dd, cobT + phiTcm + 0.8).As)} cm²" : "") +
                          $" → As,nec = {N(Math.Max(asNecMelhor, r.AsMin))} cm².");
            m3.Linhas.Add($"Proposta: {melhor.Texto} = {N(melhor.Area)} cm² (espaçamento livre ≥ {N(ah, "0.0#")} cm, 18.3.2.2).");
            r.Verificacoes.Add(K("K1", "Flexão", "Armadura inferior de flexão (ELU)", $"{melhor.Texto} = {N(melhor.Area)} cm²",
                $"≥ As,nec = {N(asNecMelhor)} cm²", false, "NBR 6118, 17.2.2"));
            r.Verificacoes.Add(K("K2", "Flexão", "Armadura mínima de flexão", $"{N(melhor.Area)} cm²", $"≥ As,mín = {N(r.AsMin)} cm²", false, "NBR 6118, 17.3.5.2.1"));
            r.Verificacoes.Add(K("K3", "Flexão", "Ductilidade: posição da linha neutra", $"x/d = {N(xdMelhor, "0.000")}", $"≤ {N(mat.XdLim)}",
                asComprMelhor > 0, "NBR 6118, 14.6.4.3", SituacaoVerificacao.Conferir,
                asComprMelhor > 0 ? $"Com armadura dupla (As' = {N(asComprMelhor)} cm²); prefira aumentar a altura da viga." : ""));
        }
        r.Memoria.Add(m3);
        if (cargas.FlexaoObliqua) FlexaoObliquaViga(r, cargas, k, ca, fck, acoL, cobF, cobT, cobL, phiTcm, padrao, protendida);

        // ---------------- 4. içamento (alças) e armadura superior ----------------
        var m4 = new PassoMemoria { Titulo = "4. Içamento e armadura superior (NBR 9062, 5.3)" };
        double phiSup = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Select(l => l.Bitola).DefaultIfEmpty(10).Max();
        int nSup = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Select(l => l.Quantidade).DefaultIfEmpty(2).Max();
        double asSupNec = r.AsComprNec;
        if (protendida && rp0.AsAtoTopo > 0)
        {
            asSupNec = Math.Max(asSupNec, rp0.AsAtoTopo);
            m4.Linhas.Add($"Viga protendida: tração no topo no ato da protensão pede As,sup = {N(rp0.AsAtoTopo)} cm² (17.2.4.3.2 c, passo P6).");
        }
        if (v.SimNao("Alcas"))
        {
            var xs = TemplateVigaPreMoldada.PosicaoAlcas(v, b, L, e, d);
            double fcj = v.Numero("FcjSaque") > 0 ? v.Numero("FcjSaque") : fck;
            var matJ = new Flexao(fcj, fcj / k.GamaC / 10, fyd);
            var ei = new EstaticaViga(L, Math.Min(xs[0], xs[1]), Math.Max(xs[0], xs[1]), r.G1 / 100 * k.CoefDinamico);
            double mNeg = Math.Max(Math.Abs(ei.M(ei.Xa)), Math.Abs(ei.M(ei.Xb))) * k.GamaG / 100;   // kN·m
            double mPos = Math.Max(0, ei.M((ei.Xa + ei.Xb) / 2)) * k.GamaG / 100;
            double dSup = h - cobT - phiTcm - phiSup / 20;
            var fs = ca.Armadura(matJ, mNeg * 100, dSup, cobF + phiTcm + 0.8, topo: false);   // negativo: compressão no fundo
            r.AsSupIcamento = fs.As;
            asSupNec = Math.Max(asSupNec, fs.As);
            m4.Linhas.Add($"Alças a {N(Math.Min(xs[0], xs[1]), "0")} e {N(Math.Max(xs[0], xs[1]), "0")} cm da ponta esquerda; carga = γg·βdin·g1 = {N(k.GamaG)}·{N(k.CoefDinamico)}·{N(r.G1, "0.00")} kN/m; fcj = {N(fcj)} MPa.");
            m4.Linhas.Add($"Momento negativo nas alças: Md− = {N(mNeg, "0.00")} kN·m → As,sup = {N(fs.As)} cm² (d = {N(dSup, "0.0")} cm). Positivo entre as alças: {N(mPos, "0.00")} kN·m.");
        }
        else m4.Linhas.Add("Viga sem alças no template: içamento não verificado.");
        if (r.AsComprNec > 0) m4.Linhas.Add($"Armadura de compressão da flexão: As' = {N(r.AsComprNec)} cm².");
        r.Superior = (nSup, phiSup);
        if (capa > 0)
        {
            double asPorta = Math.Max(0, v.Inteiro("PortaEstriboQtd")) * A(v.Numero("PortaEstriboBitola"));
            bool falta = asSupNec > asPorta + 1e-9;
            m4.Linhas.Add($"Viga com 2º estágio: a peça leva só o porta-estribo ({N(asPorta)} cm²) — a superior vai no capeamento.");
            r.Verificacoes.Add(K("K4", "Içamento", "Armadura superior da peça no içamento (porta-estribo)", $"{N(asPorta)} cm²", $"≥ {N(asSupNec)} cm²", falta,
                "NBR 9062, 5.3", SituacaoVerificacao.Conferir, falta ? "Aumente o porta-estribo (bitola) ou leve as alças para mais perto das pontas." : ""));
        }
        else
        {
            if (asSupNec > asSupPadrao + 1e-9)
            {
                // menor bitola com 2 (ou 3) barras que resolve
                var opc = BitolasLong.SelectMany(p => new[] { 2, 3 }.Select(n => (n, p))).Where(o => o.n * A(o.p) >= asSupNec)
                    .OrderBy(o => o.n * A(o.p)).ThenBy(o => o.n).FirstOrDefault();
                if (opc.n > 0) r.Superior = opc;
                m4.Linhas.Add($"Superior do padrão ({N(asSupPadrao)} cm²) < {N(asSupNec)} cm² → proposta: {r.Superior.N} ø{N(r.Superior.Bitola, "0.#")} = {N(r.Superior.N * A(r.Superior.Bitola))} cm².");
            }
            else m4.Linhas.Add($"Superior do padrão: {N(asSupPadrao)} cm² ≥ {N(asSupNec)} cm² — mantida.");
            double asSup = Math.Max(asSupPadrao, r.Superior.N * A(r.Superior.Bitola));
            r.Verificacoes.Add(K("K4", "Içamento", "Armadura superior (içamento e compressão)", $"{N(asSup)} cm²", $"≥ {N(asSupNec)} cm²", asSup < asSupNec - 1e-9, "NBR 9062, 5.3"));
        }
        r.Memoria.Add(m4);

        // ---------------- protensão com a armadura proposta (D55) ----------------
        ResultadoProtensao rp = null;
        if (protendida)
        {
            double phiIn = r.Inferior?.Bitola ?? padrao.Where(l => l.Inferior).Select(l => l.Bitola).DefaultIfEmpty(12.5).Max();
            double asSupProp = capa > 0 ? Math.Max(0, v.Inteiro("PortaEstriboQtd")) * A(v.Numero("PortaEstriboBitola"))
                                        : Math.Max(asSupPadrao, r.Superior.N * A(r.Superior.Bitola));
            double phiSupP = capa > 0 ? v.Numero("PortaEstriboBitola") : r.Superior.Bitola;
            var pas = new PassivaProtensao
            {
                As = r.Inferior?.Area ?? padrao.Where(l => l.Inferior).Sum(l => l.Quantidade * A(l.Bitola)),
                YAs = r.Inferior != null ? h - r.Inferior.D : cobF + phiTcm + phiIn / 20,
                AsSup = asSupProp, CsSup = cobT + phiTcm + phiSupP / 20, BitolaMm = phiIn,
            };
            rp = CalculoProtensao.Calcular(v, solsProt, pas, cargas.FckCapa, protensao, k, catalogo);
            r.Protensao = rp;
            if (rp.Modelos.Count > 0) r.MRd = rp.Modelos.Min(m => m.MRdMeio);
        }

        // ---------------- torção: torque da carga na aba e seção vazada equivalente (verificações no passo 10) ----------------
        // Só com carga digitada na aba: a laje fora do eixo da alma é torção de EQUILÍBRIO (17.5.1.2), presa nos dois apoios.
        Func<double, double> tdEm = _ => 0;   // kN·cm, em módulo
        SecaoTorcao st = null;
        double eAba = 0, ePP = 0, gAbaPP = 0, mtG = 0, mtQ = 0;
        bool torcaoNaMontagem = false;
        if (aba.Existe && cargas.Torcao && (cargas.GAba > 0 || cargas.QAba > 0))
        {
            eAba = cargas.ExcAba > 0 ? cargas.ExcAba : b / 2 + aba.Largura / 2;
            double h0 = aba.Altura, h1 = aba.AltPonta, w = aba.Largura;
            gAbaPP = w * (h0 + h1) / 2 / 1e4 * gc;                       // peso da aba (kN/m), por lado
            ePP = b / 2 + w * (h0 + 2 * h1) / (3 * (h0 + h1));          // CG do trapézio da aba até o eixo da alma (cm)
            // torque por metro (kN·cm/m): seção L = a aba toda de um lado; T invertido = equilibrado, salvo a montagem
            // (laje de um lado só, sem sobrecarga) e a sobrecarga de um lado só — vale o pior dos dois
            mtG = ladosAba == 1 ? cargas.GAba * eAba + gAbaPP * ePP : cargas.GAba * eAba;
            mtQ = cargas.QAba * eAba;
            double mtd;
            if (ladosAba == 1) mtd = (k.GamaG * mtG + k.GamaQ * mtQ) / 100;
            else
            {
                double mont = k.GamaG * mtG, serv = k.GamaQ * mtQ;
                torcaoNaMontagem = mont >= serv;
                mtd = Math.Max(mont, serv) / 100;                         // kN·cm/cm
            }
            if (mtd > 1e-9)
            {
                var f = TorcaoViga.Diagrama(mtd, aba.Ini, aba.Fim, xa, xb, out double ta, out double tb);
                tdEm = x => Math.Abs(f(x));
                r.TdE = ta / 100; r.TdD = tb / 100;                       // kN·m
                double phiL = r.Inferior?.Bitola ?? 12.5;
                st = TorcaoViga.Secao(b, h, cobL + phiT0 / 10 + phiL / 20);
                r.He = st.He; r.Ae = st.Ae; r.Ue = st.Ue;
                r.TRd2 = TorcaoViga.TRd2(st, fck, fcd) / 100;
                foreach (var p in r.Diagrama) r.DiagramaTorcao.Add((p.X, f(p.X) / 100));
            }
        }
        // torção da seção (D57): a carga vertical distribuída com a excentricidade digitada, presa nos dois apoios
        string torcaoSecaoMem = null;
        var ctor = cargas.TorcaoSecao ? ca.Secao.CentroTorcao : null;
        double eT = ctor.HasValue ? Math.Abs(ca.Secao.CG.Y - ctor.Value.Y) : 0;
        if (cargas.TorcaoSecao && !ctor.HasValue) r.Avisos.Add($"Torção da seção: a seção {ca.Secao.Descricao} não tem centro de torção definido (sem família) — não calculada; conferir.");
        else if (cargas.TorcaoSecao && eT < 0.05 && st == null) r.Avisos.Add("Torção da seção: o CG fica no centro de torção (seção simétrica): sem torção pelas cargas verticais.");
        if (st == null && cargas.TorcaoSecao && eT >= 0.05 && !protendida)
        {
            double mtdS = (k.GamaG * gTot + k.GamaQ * qTot) * eT / 100;   // kN·cm/cm
            double phiLs = r.Inferior?.Bitola ?? 12.5, c1s = cobL + phiT0 / 10 + phiLs / 20;
            double parcela = 1;
            string secDesc;
            var stC = ca.Retangular ? null : ca.Torcao(c1s);
            if (ca.Retangular) { st = TorcaoViga.Secao(b, h, c1s); secDesc = $"retangular {N(b, "0.#")} × {N(h, "0.#")} (17.5.1.4.1)"; }
            else if (stC != null) { st = stC; secDesc = $"seção poligonal convexa: he = A/u = {N(ca.Ac, "0")}/{N(ca.Secao.Perimetro, "0.0")} = {N(stC.He, "0.0")} cm (17.5.1.4.1)"; }
            else
            {
                var rets = ca.RetangulosTorcao();
                var alma = rets.FirstOrDefault(q => q.Nome == "alma");
                if (alma.Nome == null) { alma = ("alma", ca.Secao.LarguraAlma, h, 1.0); r.Avisos.Add("Torção da seção: o polígono não tem decomposição em retângulos — a alma retangular equivalente leva toda a torção; conferir."); }
                parcela = alma.Parcela;
                st = TorcaoViga.Secao(alma.B, alma.H, c1s);
                secDesc = $"seção composta de retângulos (17.5.1.4.2): " + string.Join("; ", rets.Select(q => $"{q.Nome} {N(q.B, "0.#")} × {N(q.H, "0.#")} → {N(q.Parcela * 100, "0")} %")) +
                          $"; a alma (estribos da viga) leva {N(parcela * 100, "0")} % de Td";
                foreach (var q in rets.Where(q => q.Nome != "alma" && q.Parcela > 0.05))
                    r.Verificacoes.Add(K("K40", "Torção", $"Torção na parte \"{q.Nome}\" ({N(q.Parcela * 100, "0")} % de Td, 17.5.1.4.2)", $"Td,i = {N(q.Parcela * mtdS * (xb - xa) / 2 / 100, "0.00")} kN·m",
                        "verificar o retângulo isolado", true, "NBR 6118, 17.5.1.4.2", SituacaoVerificacao.Conferir, "Confira a armadura de torção dessa parte (estribo da mesa/aba)."));
            }
            var fS = TorcaoViga.Diagrama(mtdS * parcela, 0, L, xa, xb, out double taS, out double tbS);
            tdEm = x => Math.Abs(fS(x));
            r.TdE = taS / 100; r.TdD = tbS / 100;
            r.He = st.He; r.Ae = st.Ae; r.Ue = st.Ue;
            r.TRd2 = TorcaoViga.TRd2(st, fck, fcd) / 100;
            foreach (var p in r.Diagrama) r.DiagramaTorcao.Add((p.X, fS(p.X) / 100));
            torcaoSecaoMem = $"Torção da seção (D57): as cargas verticais distribuídas pelo CG (γg·g + γq·q = {N(k.GamaG * gTot + k.GamaQ * qTot, "0.00")} kN/m) com e = {N(eT, "0.0")} cm " +
                             $"do CG (y = {N(ca.Secao.CG.Y, "0.0")}) ao centro de torção do polígono (y = {N(ctor.Value.Y, "0.0")}; paredes delgadas pelas partes da seção) → mt = {N(mtdS, "0.000")} kN·cm/cm; {secDesc}." +
                             (cargas.Concentradas.Count > 0 ? " As cargas concentradas não entram na torção (conferir)." : "");
        }
        else if (cargas.TorcaoSecao && st != null) r.Avisos.Add("Torção da seção: a viga já tem a torção da laje na aba — vale a da aba (as duas não se somam aqui; conferir).");
        else if (cargas.TorcaoSecao && protendida) r.Avisos.Add("Torção da seção: não implementada para a viga protendida (D57) — conferir à parte.");

        // estribo de torção por ramo (cm²/cm) na seção x
        double As90Em(double x) => st == null ? 0 : TorcaoViga.As90PorCm(st, tdEm(x), fywd);

        // ---------------- 5. cisalhamento: estribos (modelo I) ----------------
        // 2º estágio (D62, decisão do engenheiro, 30/11/2026): os estribos (e o dente, passo 7) usam a altura TOTAL, peça + capa, com
        // todas as cargas; e uma fase transitória confere a peça sozinha (d da peça) com o peso próprio, a capa fresca e a laje, antes
        // da capa endurecer. Vale o que pedir mais.
        double dV1 = r.Inferior?.D ?? h - cobF - phiTcm - 1, dV = dV1 + capa;
        double av2 = 1 - fck / 250;
        // bw (D57): a menor largura entre a linha neutra e a armadura tracionada (na retangular, b) — a da peça (a alma)
        double bw = ca.Retangular ? b : ca.BwEntre(r.XLn > 0 ? r.XLn : 0.25 * dV1, dV1);
        r.Bw = bw;
        r.VRd2 = 0.27 * av2 * fcd * bw * dV;
        r.Vc = 0.6 * fctd * bw * dV;
        double vdMax = Math.Max(r.VdE, r.VdD);
        // fase transitória (só com capa): a peça sozinha com g = PP + capa fresca + laje (γg), d da peça
        double gTrans = r.G1 + r.GCapa + nAbaLaje(cargas, aba);
        var eTrans = new EstaticaViga(L, xa, xb, gTrans / 100);
        double Vd1(double x) => capa > 0 ? k.GamaG * Math.Abs(eTrans.V(x)) : 0;
        double vd1Max = Math.Max(Vd1(xa + 1e-6), Vd1(xb - 1e-6));
        double vrd2T = 0.27 * av2 * fcd * bw * dV1, vcT = 0.6 * fctd * bw * dV1;
        r.VdTransE = Vd1(xa + 1e-6); r.VdTransD = Vd1(xb - 1e-6);
        double rhoMin = 0.2 * fctm * 10 / fywk;   // ρsw,mín
        double aswMin = rhoMin * bw;              // cm²/cm
        double AswS(double vd) => Math.Max(aswMin, Math.Max(0, vd - r.Vc) / (0.9 * dV * fywd));
        // cortante + torção (17.7.2.2): soma por ramo — o cortante dividido pelos n ramos + o ramo da torção em cada ramo (estribos iguais:
        // os de fora levam a torção, todos têm a mesma bitola) → total n·(Asw/n + A90) = Asw + n·A90. Ramos por zona (D63, item 5): os
        // escolhidos para as pontas e para o vão (2, 4 ou 6; seção poligonal, 2); a proposta não muda o número de ramos.
        bool poligonalTpl = TemplateVigaPreMoldada.SecaoPoligonalEm(v) != null;
        int nRP = poligonalTpl ? 2 : TemplateVigaPreMoldada.RamosEstribo(v, true), nRV = poligonalTpl ? 2 : TemplateVigaPreMoldada.RamosEstribo(v, false);
        r.RamosPonta = nRP; r.RamosVao = nRV;
        // aba de laje (consolo corrido): a carga da laje sobe pelos estribos da alma no trecho da aba (suspensão, NBR 6118 18.3.6)
        double fdAbaPorCm = 0;   // kN/cm, todos os lados
        if (aba.Existe && !aba.Consolo && (cargas.GAba > 0 || cargas.QAba > 0))
        {
            double gAbaProprio = aba.Largura * (aba.Altura + aba.AltPonta) / 2 / 1e4 * gc;   // kN/m por lado
            r.FdAba = k.GamaG * (cargas.GAba + gAbaProprio) + k.GamaQ * cargas.QAba;       // kN/m por lado
            fdAbaPorCm = ladosAba * r.FdAba / 100;
            r.AsSuspAba = fdAbaPorCm / fywd * 100;                                           // cm²/m
        }
        // consolo lateral para outra viga (aba curta, NBR 9062 7.3): a reação da viga apoiada é carga INDIRETA — estribos de suspensão
        // PRÓPRIOS no trecho do consolo (7.3.8), além dos de cortante (passo 5d); não entram nas zonas (não adensam a viga toda)
        var noConsolo = aba.Existe && aba.Consolo ? cargas.Concentradas.Where(c => aba.Em(c.X)).ToList() : new List<CargaConcentrada>();
        if (noConsolo.Count > 0)
        {
            r.FdConsolo = noConsolo.Sum(c => k.GamaG * c.G + k.GamaQ * c.Q);
            r.AsSuspConsolo = r.FdConsolo / Math.Min(fywd, 43.5);
        }
        double SuspEm(double x) => fdAbaPorCm > 0 && aba.Em(x) ? fdAbaPorCm / fywd : 0;
        double AswFinal(double vd, double x, int n) => Math.Max(aswMin, Math.Max(0, vd - r.Vc) / (0.9 * dV * fywd) + n * As90Em(x)) + SuspEm(x);
        double AswTrans(double x, int n) => capa <= 0 ? 0 : Math.Max(aswMin, Math.Max(0, Vd1(x) - vcT) / (0.9 * dV1 * fywd) + n * As90Em(x)) + SuspEm(x);
        double AswTot(double vd, double x, int n) => Math.Max(AswFinal(vd, x, n), AswTrans(x, n));
        double aswPonta = Math.Max(AswTot(r.VdE, xa + 1e-6, nRP), AswTot(r.VdD, xb - 1e-6, nRP));
        bool rigoroso = vdMax > 0.67 * r.VRd2;
        double sMax = rigoroso ? Math.Min(0.3 * dV, 20) : Math.Min(0.6 * dV, 30);
        if (capa > 0) sMax = Math.Min(sMax, vd1Max > 0.67 * vrd2T ? Math.Min(0.3 * dV1, 20) : Math.Min(0.6 * dV1, 30));   // a peça sozinha
        double espPadP = v.Numero("EstEspPonta") > 0 ? v.Numero("EstEspPonta") : 10, espPadV = v.Numero("EstEspVao") > 0 ? v.Numero("EstEspVao") : 15;
        double Arred(double s) => Math.Floor(s / 2.5 + 1e-9) * 2.5;
        double phiEst = phiT0, sP = 0;
        foreach (double p in BitolasEst.Where(x => x >= phiT0 - 1e-6).DefaultIfEmpty(phiT0))
        {
            phiEst = p;
            sP = Math.Min(Math.Min(Arred(nRP * A(p) / aswPonta), sMax), espPadP);
            if (sP >= 7.5 - 1e-9) break;
        }
        if (sP < 5) { r.Avisos.Add($"Estribos: com ø{N(phiEst, "0.#")} o espaçamento nas pontas fica {N(sP, "0.#")} cm — " + (nRP < 6 ? $"usar {nRP + 2} ramos ou aumentar a seção." : "aumentar a seção.")); sP = Math.Max(sP, 2.5); }
        double sV = Math.Min(Math.Min(Arred(nRV * A(phiEst) / aswMin), sMax), espPadV);
        if (sV < sP && nRV == nRP) sV = sP;
        // zona das pontas: até onde a cortante pede mais que o espaçamento do vão (das duas pontas, a maior; o template é simétrico)
        double capV = nRV * A(phiEst) / sV;
        double xFimE = xa, xIniD = xb;
        foreach (var p in r.Diagrama)
        {
            if (AswTot(Math.Abs(p.Vd), p.X, nRV) <= capV + 1e-12) continue;
            if (p.X <= (xa + xb) / 2) xFimE = Math.Max(xFimE, p.X); else xIniD = Math.Min(xIniD, p.X);
        }
        double x0E = (e.TemDente ? e.CompDente : 0) + cobP, x0D = (d.TemDente ? d.CompDente : 0) + cobP;
        double zona = Math.Max(Math.Max(xFimE - x0E, (L - xIniD) - x0D), 0);
        zona = Math.Ceiling(zona / 10 - 1e-9) * 10;
        double zonaPad = Math.Max(0, v.Numero("EstZonaPonta"));
        if (zona > 0 || zonaPad > 0) zona = Math.Max(zona, zonaPad);
        if (sV <= sP + 1e-9 && nRV == nRP) zona = 0;   // um espaçamento só (com ramos diferentes a zona das pontas fica)
        r.EstBitola = phiEst; r.EspPonta = sP; r.EspVao = sV; r.ZonaPonta = zona;
        var m5 = new PassoMemoria { Titulo = "5. Cisalhamento no ELU — estribos verticais, modelo I (NBR 6118, 17.4.2.2)" };
        if (doPoligono) m5.Linhas.Add($"bw = {N(bw, "0.0")} cm: a menor largura do polígono entre a linha neutra (x = {N(r.XLn, "0.0")} cm do topo) e a armadura tracionada (D57).");
        m5.Linhas.Add($"d = {N(dV, "0.0")} cm; αv2 = 1 − fck/250 = {N(av2, "0.000")}; VRd2 = 0,27·αv2·fcd·b·d = {N(r.VRd2, "0.0")} kN; Vd,máx = {N(vdMax, "0.0")} kN (Vd/VRd2 = {N(r.VdSobreVRd2, "0.00")}).");
        m5.Linhas.Add($"Vc = Vc0 = 0,6·fctd·b·d = 0,6·{N(fctd * 10, "0.000")}·{N(bw, "0.#")}·{N(dV, "0.0")}/10 = {N(r.Vc, "0.0")} kN (flexão simples, 17.4.2.2 b).");
        if (capa > 0)
            m5.Linhas.Add($"2º estágio (D62): d = d da peça {N(dV1, "0.0")} + capa {N(capa, "0.#")} = {N(dV, "0.0")} cm com todas as cargas. Fase transitória (capa fresca, peça sozinha): " +
                          $"g = PP {N(r.G1, "0.00")} + capa {N(r.GCapa, "0.00")} + laje {N(gTrans - r.G1 - r.GCapa, "0.00")} = {N(gTrans, "0.00")} kN/m → Vd = {N(vd1Max, "0.0")} kN; d = {N(dV1, "0.0")} cm, " +
                          $"VRd2 = {N(vrd2T, "0.0")} kN, Vc = {N(vcT, "0.0")} kN, Asw/s = {N(AswTrans(xa + 1e-6, nRP) * 100, "0.00")} cm²/m na ponta. Os estribos atendem às duas fases.");
        m5.Linhas.Add($"Asw/s = (Vsd − Vc)/(0,9·d·fywd), fywd = {N(fywd * 10, "0")} MPa; mínimo ρsw = 0,2·fctm/fywk = {N(rhoMin * 100, "0.000")} % → {N(aswMin * 100, "0.00")} cm²/m.");
        if (fdAbaPorCm > 0)
            m5.Linhas.Add($"Suspensão da carga da aba no trecho dela (18.3.6): Fd = {N(fdAbaPorCm * 100, "0.0")} kN/m ÷ fywd = {N(r.AsSuspAba, "0.00")} cm²/m, somada aos estribos da alma (a favor da segurança: sem contar o ramo do estribo da aba na face oposta).");
        m5.Linhas.Add($"Na ponta: Asw/s = {N(aswPonta * 100, "0.00")} cm²/m" + (st != null || fdAbaPorCm > 0 ? $" (cortante {N(AswS(vdMax) * 100, "0.00")}" + (st != null ? $" + torção {nRP} × {N(As90Em(xa + 1e-6) * 100, "0.00")}, passo 10" : "") +
                       (SuspEm(xa + 1e-6) > 0 ? $" + suspensão da aba {N(SuspEm(xa + 1e-6) * 100, "0.00")}" : "") + ")" : "") +
                      $" → ø{N(phiEst, "0.#")} c/{N(sP, "0.#")} ({nRP} ramos: As,sw = {nRP}·A(ø)/s = {N(nRP * A(phiEst) / sP * 100, "0.00")} cm²/m).");
        m5.Linhas.Add($"No vão: ø{N(phiEst, "0.#")} c/{N(sV, "0.#")} ({nRV} ramos = {N(nRV * A(phiEst) / sV * 100, "0.00")} cm²/m); s,máx = {(rigoroso ? "0,3d ≤ 20 cm" : "0,6d ≤ 30 cm")} = {N(sMax, "0.#")} cm (18.3.3.2)" +
                      (zona > 0 ? $"; zona das pontas: {N(zona, "0")} cm a partir da face do dente (ou da ponta)." : "."));
        m5.Linhas.Add($"O padrão do escritório é o mínimo: espaçamentos até {N(espPadP, "0.#")} (pontas) e {N(espPadV, "0.#")} cm (vão), bitola a partir de ø{N(phiT0, "0.#")}.");
        r.Memoria.Add(m5);
        // para a janela: VRd3 dos estribos propostos, zona das pontas e decalagem aℓ (modelo I)
        r.VRd3Ponta = r.Vc + nRP * A(phiEst) / sP * 0.9 * dV * fywd;
        r.VRd3Vao = r.Vc + nRV * A(phiEst) / sV * 0.9 * dV * fywd;
        r.XZonaE = zona > 0 ? x0E + zona : L / 2; r.XZonaD = zona > 0 ? L - x0D - zona : L / 2;
        r.Al = vdMax > r.Vc + 1e-9 ? Math.Min(dV, Math.Max(0.5 * dV, dV * vdMax / (2 * (vdMax - r.Vc)))) : dV;
        m5.Linhas.Add($"VRd3 = Vc + Vsw: pontas {N(r.VRd3Ponta, "0.0")} kN, vão {N(r.VRd3Vao, "0.0")} kN. Decalagem do diagrama de Md: aℓ = {N(r.Al, "0.0")} cm (17.4.2.2 c).");
        r.Verificacoes.Add(K("K5", "Cisalhamento", "Compressão das bielas (VRd2)", $"Vd = {N(vdMax, "0.0")} kN", $"≤ VRd2 = {N(r.VRd2, "0.0")} kN", vdMax > r.VRd2, "NBR 6118, 17.4.2.2",
            dica: "Aumente a largura (b) ou a altura da viga."));
        if (capa > 0)
            r.Verificacoes.Add(K("K47", "Cisalhamento", "Compressão das bielas na fase transitória (peça sozinha, capa fresca)", $"Vd = {N(vd1Max, "0.0")} kN", $"≤ VRd2 = {N(vrd2T, "0.0")} kN",
                vd1Max > vrd2T, "NBR 6118, 17.4.2.2; NBR 9062, 11.3", dica: "Aumente a largura da peça ou escore a viga até a capa endurecer."));
        r.Verificacoes.Add(K("K6", "Cisalhamento", st != null ? "Estribos nas pontas (Asw/s, cortante + torção)" : "Estribos nas pontas (Asw/s)", $"{N(nRP * A(phiEst) / sP * 100, "0.00")} cm²/m" + (nRP != 2 ? $" ({nRP} ramos)" : ""),
            $"≥ {N(aswPonta * 100, "0.00")} cm²/m", nRP * A(phiEst) / sP < aswPonta - 1e-12, st != null ? "NBR 6118, 17.4.2.2 e 17.7.2.2" : "NBR 6118, 17.4.2.2"));
        r.Verificacoes.Add(K("K7", "Cisalhamento", "Espaçamento máximo dos estribos com o Vd", $"{N(Math.Max(sP, sV), "0.#")} cm",
            $"≤ {N(sMax, "0.#")} cm ({(rigoroso ? "Vd > 0,67·VRd2" : "Vd ≤ 0,67·VRd2")})", Math.Max(sP, sV) > sMax + 1e-9, "NBR 6118, 18.3.3.2"));
        if (rp != null && rp.Modelos.Count > 0)
        {
            // estribos propostos (concreto armado, Vc sem a protensão) contra o Asw/s da protensão (Vc com M0 e o hiperestático)
            double pior = double.PositiveInfinity, xPior = xa, tem = 0, nec = 0;
            foreach (double xx in rp.Modelos[0].X.Where(q => q >= xa - 1e-6 && q <= xb + 1e-6))
            {
                double s = zona > 0 && (xx <= r.XZonaE || xx >= r.XZonaD) ? sP : sV, t = 2 * A(phiEst) / s * 100, nn = rp.AswNec(xx) + 2 * As90Em(xx) * 100 + SuspEm(xx) * 100;
                if (nn > 1e-9 && t / nn < pior) { pior = t / nn; xPior = xx; tem = t; nec = nn; }
            }
            if (!double.IsInfinity(pior))
                r.Verificacoes.Add(new ResultadoVerificacao
                {
                    Codigo = "KP27", Grupo = "Protensão — Cisalhamento", Descricao = "Estribos propostos ≥ Asw/s com o efeito da protensão (Vc com M0, + torção e suspensão)",
                    Valor = $"{N(tem, "0.00")} cm²/m (x = {N(xPior, "0")} cm)", Limite = $"≥ {N(nec, "0.00")} cm²/m", Referencia = "NBR 6118, 17.4.2.2",
                    Situacao = pior >= 1 - 1e-9 ? SituacaoVerificacao.Ok : SituacaoVerificacao.NaoAtende, Dica = pior >= 1 - 1e-9 ? "" : "Aumente os estribos.",
                    Solicitacao = $"Vd = {N(rp.Modelos.Max(m => ResultadoProtensao.Valor(m.X, m.VSd, xPior)), "0.0")} kN (x = {N(xPior, "0")} cm)",
                });
        }

        // ---------------- 5b. armadura negativa nas pontas (ligação semirrígida, D51) ----------------
        if (r.DiagramaNegativo.Count > 0 && capa <= 0)
        {
            var m5b = new PassoMemoria { Titulo = "5b. Armadura negativa nas pontas — momento da ligação semirrígida (NBR 6118, 17.2, 17.4.2.2 c e 9.4)" };
            var regra = new Normas.RegrasTraspasse { Fck = fck, Aderencia = Normas.SituacaoAderencia.Ma };
            double phiSupCanto = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Select(l => l.Bitola).DefaultIfEmpty(10).Max();
            int nSupCanto = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior).Sum(l => l.Quantidade);
            double wUtilT = (ca.Retangular ? b : ca.Largura(ca.H - cobT - phiTcm - 0.5)) - 2 * cobL - 2 * phiTcm;
            foreach (var (lado, noLado) in new (string, Func<double, bool>)[] { ("esquerda", x => x <= L / 2), ("direita", x => x > L / 2) })
            {
                var pts = r.DiagramaNegativo.Where(p => noLado(p.X)).ToList();
                if (pts.Count == 0) continue;
                // As necessária ponto a ponto, com a altura da seção em x (no dente, a do dente); na 2ª camada, d menor
                double AsEm(double x, double md, double phiMm, int camada)
                {
                    double hx = e.TemDente && x < e.CompDente ? e.Dente.Altura : d.TemDente && x > L - d.CompDente ? d.Dente.Altura : h;
                    double dx = hx - cobT - phiTcm - phiMm / 20;
                    if (camada == 2) dx -= phiSupCanto / 20 + Math.Max(2, Math.Max(phiSupCanto, phiMm) / 10) + phiMm / 20;
                    return dx > 0 ? (hx < h - 1e-6 ? mat.Armadura(Math.Abs(md) * 100, b, dx, cobF + phiTcm + 0.8).As : ca.Armadura(mat, Math.Abs(md) * 100, dx, cobF + phiTcm + 0.8, topo: false).As) : double.MaxValue;
                }
                // arranjo: na 1ª camada entre as superiores dos cantos; se não couber, na 2ª camada (a largura toda); menor área,
                // bitola não menor que 10 mm; espaçamento livre ≥ 2 cm, ø e 1,2·dmáx (18.3.2.2)
                (int N, double Phi, double Nec, int Camada) arr = (0, 0, 0, 0);
                foreach (int camada in new[] { 1, 2 })
                {
                    foreach (double phi in BitolasLong.Where(f => f >= 10 - 1e-6))
                    {
                        double nec = Math.Max(pts.Max(p => AsEm(p.X, p.Md, phi, camada)), 0);
                        int n = Math.Max(2, (int)Math.Ceiling(nec / A(phi) - 1e-9));
                        double pc = phi / 10, ahP = Math.Max(ah, pc);
                        int cabem = (int)Math.Floor((wUtilT + ahP) / (pc + ahP) + 1e-9) - (camada == 1 ? nSupCanto : 0);
                        if (n > cabem) continue;
                        if (arr.N == 0 || n * A(phi) < arr.N * A(arr.Phi) - 1e-9) arr = (n, phi, nec, camada);
                    }
                    if (arr.N > 0) break;
                }
                double xPico = pts.OrderBy(p => p.Md).First().X, mdPico = pts.Min(p => p.Md);
                if (arr.N == 0)
                {
                    r.Avisos.Add($"Negativa da ponta {lado}: não cabe numa camada (nem entre as superiores, nem na 2ª camada) — aumentar a largura ou reduzir o αR.");
                    r.Verificacoes.Add(K("K22", "Negativa", $"Armadura negativa da ponta {lado}", $"Md− = {N(mdPico, "0.0")} kN·m", "numa camada", true, "NBR 6118, 17.2.2"));
                    continue;
                }
                // ---------------- regra do usuário: se a superior já existente supre arr.Nec, não adiciona negativa nova ----------------
                // asSupPadrao = área da superior/construtiva já no template (decisão do usuário: "não soma com a superior").
                // Se ela resiste ao negativo, só registra K22 OK + memória; nenhuma barra extra (nem ancoragem adicional).
                bool topSuficiente = asSupPadrao >= arr.Nec - 1e-9;
                if (topSuficiente)
                {
                    m5b.Linhas.Add($"Ponta {lado}: Md− = {N(mdPico, "0.0")} kN·m em x = {N(xPico, "0")} cm (envoltória: {r.ModelosAnalise}); As,nec = {N(arr.Nec)} cm² ≤ superior existente {N(asSupPadrao)} cm² → sem negativa adicional (a superior resiste; só ancoragem, se precisar).");
                    r.Verificacoes.Add(K("K22", "Negativa", $"Armadura negativa da ponta {lado}", $"{N(asSupPadrao)} cm² (superior existente)", $"≥ {N(arr.Nec)} cm²", false, "NBR 6118, 17.2.2"));
                    continue;
                }
                // comprimento: da ponta (a cobrimento) até onde o negativo acaba, mais a decalagem aℓ e o comprimento de ancoragem lb,nec
                double xZero = lado == "esquerda" ? pts.Max(p => p.X) : pts.Min(p => p.X);
                double lb = regra.Lb(arr.Phi, acoL), lbNec = Math.Max(lb * arr.Nec / (arr.N * A(arr.Phi)), Math.Max(0.3 * lb, Math.Max(10 * arr.Phi / 10, 10)));
                double compr = Math.Ceiling(((lado == "esquerda" ? xZero : L - xZero) + r.Al + lbNec - cobP) / 5 - 1e-9) * 5;
                double ini = lado == "esquerda" ? cobP : Math.Max(cobP, L - cobP - compr), fim = lado == "esquerda" ? Math.Min(L - cobP, cobP + compr) : L - cobP;
                r.Negativas.Add((lado, arr.N, arr.Phi, ini, fim, arr.Nec, arr.Camada));
                m5b.Linhas.Add($"Ponta {lado}: Md− = {N(mdPico, "0.0")} kN·m em x = {N(xPico, "0")} cm (envoltória: {r.ModelosAnalise}); As,nec = {N(arr.Nec)} cm² " +
                               $"(d da seção em cada x; no dente, a altura do dente) → {arr.N} ø{N(arr.Phi, "0.#")} = {N(arr.N * A(arr.Phi))} cm², " +
                               (arr.Camada == 1 ? "na 1ª camada, entre as superiores." : "na 2ª camada de cima (entre as superiores não cabe)."));
                m5b.Linhas.Add($"Comprimento: o negativo acaba em x = {N(xZero, "0")} cm; + aℓ = {N(r.Al, "0.0")} cm; + lb,nec = lb·As,nec/As,ef = {N(lb, "0")}·{N(arr.Nec)}/{N(arr.N * A(arr.Phi))} = {N(lbNec, "0")} cm " +
                               $"(má aderência, 9.3.1; mín. 0,3·lb, 10ø e 10 cm) → barra de {N(ini, "0")} a {N(fim, "0")} cm ({N(fim - ini, "0")} cm). Não soma com a superior (decisão do usuário).");
                r.Verificacoes.Add(K("K22", "Negativa", $"Armadura negativa da ponta {lado}", $"{arr.N} ø{N(arr.Phi, "0.#")} = {N(arr.N * A(arr.Phi))} cm²", $"≥ {N(arr.Nec)} cm²",
                    false, "NBR 6118, 17.2.2"));
                r.Verificacoes.Add(K("K23", "Negativa", $"Ancoragem da negativa na ligação (ponta {lado})", "barra até a ponta", "dimensionar a ligação", true, "NBR 9062, 7",
                    SituacaoVerificacao.Conferir, "Na ponta a negativa entrega o momento à ligação (solda, chumbador, graute): confira a ancoragem nela."));
            }
            if (m5b.Linhas.Count > 0) r.Memoria.Add(m5b);
        }
        else if (r.DiagramaNegativo.Count > 0 && capa > 0)
            r.Avisos.Add("Momento negativo nas pontas com 2º estágio: a negativa vai no detalhe do capeamento da laje (não entra na peça).");

        // ---------------- 5d. consolo lateral para outra viga (D51, parte 4) ----------------
        if (r.FdConsolo > 0)
        {
            var m5d = new PassoMemoria { Titulo = "5d. Consolo lateral para outra viga (NBR 9062, 7.3; carga indireta, 7.3.8)" };
            double phiC0 = v.Numero("AbaEstBitola") > 0 ? v.Numero("AbaEstBitola") : 8;
            double eC = cargas.ExcAba > 0 ? cargas.ExcAba - b / 2 : aba.Largura / 2;                      // da face da alma à reação
            double hdC = (v.Numero("Neoprene") > 0 ? 0.16 : 0.5) * r.FdConsolo;
            double lc = aba.Comprimento;
            (int N, double Phi, double S, double Nec, double D, double Ad) arr = (0, 0, 0, 0, 0, 99);
            foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6))
            {
                double dC = aba.Altura - cobT - phi / 20, ad = dC > 0 ? eC / dC : 99;
                double nec = (ad <= 0.5 ? 0.8 * r.FdConsolo / (fyd * 1.4) : (0.1 + Math.Min(ad, 1)) * r.FdConsolo / fyd) + hdC / fyd;
                nec = Math.Max(nec, 0.04 * lc * dC * fck / TabelasNbr.Fyk(acoL));                              // ω ≥ 0,04 (7.3.5.2)
                // estribos fechados do consolo (o ramo de cima é o tirante) no comprimento dele, a cobrimento das pontas
                int n = Math.Max(2, (int)Math.Ceiling(nec / A(phi) - 1e-9));
                double sp = n > 1 ? (lc - 2 * cobP) / (n - 1) : lc;
                if (sp < Math.Max(5, phi / 10 + 2) - 1e-9) continue;
                if (arr.N == 0 || n * A(phi) < arr.N * A(arr.Phi) - 1e-9) arr = (n, phi, Math.Floor(Math.Min(sp, 20) / 2.5 + 1e-9) * 2.5, nec, dC, ad);
            }
            r.AdConsolo = arr.Ad; r.AsTirConsolo = arr.Nec;
            m5d.Linhas.Add($"Reação da viga apoiada: Fd = Σ(γg·G + γq·Q) = {N(r.FdConsolo, "0.0")} kN, a {N(eC, "0.0")} cm da face da alma; Hd = {N(hdC, "0.0")} kN; consolo de {N(lc, "0")} cm.");
            if (arr.N > 0)
            {
                m5d.Linhas.Add($"d = {N(arr.D, "0.0")} cm; a/d = {N(arr.Ad, "0.00")}; tirante: As = {(arr.Ad <= 0.5 ? "0,8·Fd/(fyd·μ)" : "(0,1 + a/d)·Fd/fyd")} + Hd/fyd ≥ ω mín = {N(arr.Nec)} cm² → " +
                               $"{arr.N} estribos fechados ø{N(arr.Phi, "0.#")} (ramo de cima) = {N(arr.N * A(arr.Phi))} cm², c/{N(arr.S, "0.#")} no comprimento do consolo.");
                r.AbaEstBitola = arr.Phi; r.AbaEstEsp = arr.S;
            }
            else r.Avisos.Add("Consolo lateral: o tirante não cabe em estribos no comprimento do consolo — aumentar o consolo ou usar barras de tirante.");
            int nSusC = Math.Max(2, (int)Math.Ceiling(r.AsSuspConsolo / (r.RamosVao * A(r.EstBitola > 0 ? r.EstBitola : 8)) - 1e-9));
            r.ConsoloSuspQtd = nSusC;
            m5d.Linhas.Add($"Suspensão da carga indireta (7.3.8): As = Fd/fyd = {N(r.AsSuspConsolo)} cm² em estribos fechados PRÓPRIOS da alma, no trecho do consolo, " +
                           $"além dos de cortante → {nSusC} estribos ø{N(r.EstBitola > 0 ? r.EstBitola : 8, "0.#")} ({r.RamosVao} ramos).");
            r.Verificacoes.Add(K("K31", "Consolo", "Estribos de suspensão próprios no trecho do consolo (além dos de cortante)", $"{nSusC} ø{N(r.EstBitola > 0 ? r.EstBitola : 8, "0.#")}",
                $"≥ {N(r.AsSuspConsolo)} cm²", true, "NBR 9062, 7.3.8", SituacaoVerificacao.Conferir,
                "Desenhados no trecho do consolo (faixa \"SUSPENSÃO DO CONSOLO\"): confira o alojamento entre os estribos da zona."));
            r.Verificacoes.Add(K("K30", "Consolo", "Tirante do consolo lateral (estribos fechados)", arr.N > 0 ? $"{N(arr.N * A(arr.Phi))} cm²" : "não cabe", $"≥ {N(arr.Nec)} cm²",
                arr.N == 0 || arr.Ad > 1, "NBR 9062, 7.3.5", arr.Ad > 1 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende));
            r.Verificacoes.Add(K("K32", "Consolo", "Torção pela reação fora do eixo da alma", $"T ≈ {N(r.FdConsolo * (eC + b / 2) / 100, "0.0")} kN·m", "conferir", true, "NBR 6118, 17.5",
                SituacaoVerificacao.Conferir, "A reação no consolo de um lado só torce a viga: confira a torção e a ligação nos apoios."));
            r.Memoria.Add(m5d);
        }

        // ---------------- 5c. aba de laje como consolo corrido (D51, parte 2) ----------------
        if (r.FdAba > 0)
        {
            var m5c = new PassoMemoria { Titulo = "5c. Aba de laje — consolo corrido (NBR 9062, 7.3) e suspensão na alma (NBR 6118, 18.3.6)" };
            double phiA0 = v.Numero("AbaEstBitola") > 0 ? v.Numero("AbaEstBitola") : 8, espA0 = v.Numero("AbaEstEsp") > 0 ? v.Numero("AbaEstEsp") : 15;
            double eLaje = cargas.ExcAba > 0 ? cargas.ExcAba - b / 2 : aba.Largura / 2;            // da face da alma à linha da carga
            bool neoAba = v.Numero("Neoprene") > 0;
            double hdAba = (neoAba ? 0.16 : 0.5) * r.FdAba;                                           // kN/m
            double phiA = phiA0, sA = espA0, asTir = 0, dA = 0, ad = 0;
            foreach (double phi in BitolasEst.Where(x => x >= phiA0 - 1e-6).DefaultIfEmpty(phiA0))
            {
                dA = aba.Altura - cobT - phi / 20;                                                     // na face da alma
                ad = dA > 0 ? eLaje / dA : 99;
                asTir = (ad <= 0.5 ? 0.8 * r.FdAba / (fyd * 1.4) : (0.1 + Math.Min(ad, 1)) * r.FdAba / fyd) + hdAba / fyd;   // cm²/m
                phiA = phi;
                sA = Math.Min(espA0, Math.Floor(A(phi) / (asTir / 100) / 2.5 + 1e-9) * 2.5);
                if (sA >= 7.5 - 1e-9) break;
            }
            r.AdAba = ad; r.AsTirAba = asTir; r.AbaEstBitola = phiA; r.AbaEstEsp = sA;
            m5c.Linhas.Add($"Carga na aba (por lado): Fd = γg·(g,laje + peso da aba) + γq·q,laje = {N(r.FdAba, "0.0")} kN/m, a {N(eLaje, "0.0")} cm da face da alma; " +
                           $"Hd = {N(neoAba ? 0.16 : 0.5)}·Fd = {N(hdAba, "0.0")} kN/m ({(neoAba ? "elastômero" : "argamassa")}).");
            m5c.Linhas.Add($"d da aba na face da alma = {N(dA, "0.0")} cm; a/d = {N(ad, "0.00")} ({(ad <= 0.5 ? "consolo muito curto: atrito-cisalhamento, μ = 1,4" : ad <= 1 ? "consolo curto" : "a/d > 1: balanço — conferir")}).");
            m5c.Linhas.Add($"Tirante (ramo de cima do estribo da aba): As = {(ad <= 0.5 ? "0,8·Fd/(fyd·μ)" : "(0,1 + a/d)·Fd/fyd")} + Hd/fyd = {N(asTir)} cm²/m → ø{N(phiA, "0.#")} c/{N(sA, "0.#")} " +
                           $"= {N(A(phiA) / sA * 100)} cm²/m (padrão do escritório: ø{N(phiA0, "0.#")} c/{N(espA0, "0.#")}, o mínimo).");
            r.Verificacoes.Add(K("K24", "Aba", "Tirante da aba de laje (estribo da aba, por metro)", $"{N(A(phiA) / sA * 100)} cm²/m", $"≥ {N(asTir)} cm²/m",
                A(phiA) / sA * 100 < asTir - 1e-9 || ad > 1, "NBR 9062, 7.3", ad > 1 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende,
                "Aumente a altura da aba ou a bitola do estribo dela."));
            double vrd2Aba = 0.27 * av2 * fcd * 100 * dA;                                              // kN por metro de aba
            r.Verificacoes.Add(K("K25", "Aba", "Biela da aba (estimativa: VRd2 por metro com o d da aba)", $"Fd = {N(r.FdAba, "0.0")} kN/m", $"≤ {N(vrd2Aba, "0.0")} kN/m",
                r.FdAba > vrd2Aba, "NBR 9062, 7.3", SituacaoVerificacao.Conferir, "Aumente a altura da aba."));
            r.Verificacoes.Add(K("K26", "Aba", "Suspensão da carga da aba pelos estribos da alma (somada ao cortante)", $"{N(r.AsSuspAba)} cm²/m", "nos estribos da alma (passo 5)",
                false, "NBR 6118, 18.3.6"));
            r.Memoria.Add(m5c);
        }

        // ---------------- 6. ancoragem no apoio (pontas retas) ----------------
        if (r.Inferior != null)
        {
            var m6 = new PassoMemoria { Titulo = "6. Armadura inferior no apoio (NBR 6118, 18.3.2.4)" };
            foreach (var (x, vd, lado) in new[] { (e, r.VdE, "esquerda"), (d, r.VdD, "direita") })
            {
                if (x.TemDente) { m6.Linhas.Add($"Ponta {lado}: dente Gerber — a força no apoio vai para o tirante e a suspensão (item 7)."); continue; }
                double al = vd > r.Vc + 1e-9 ? Math.Min(dV, Math.Max(0.5 * dV, dV * vd / (2 * (vd - r.Vc)))) : dV;
                double asApoio = al / dV * vd / fyd;
                m6.Linhas.Add($"Ponta {lado}: aℓ = {N(al, "0.0")} cm; As,apoio ≥ (aℓ/d)·Vd/fyd = {N(asApoio)} cm²; chegam {N(r.Inferior.Area)} cm² (toda a inferior).");
                r.Verificacoes.Add(K("K8", "Ancoragem", $"Armadura inferior no apoio ({lado})", $"{N(r.Inferior.Area)} cm²", $"≥ {N(asApoio)} cm²",
                    r.Inferior.Area < asApoio - 1e-9, "NBR 6118, 18.3.2.4"));
            }
            r.Memoria.Add(m6);
        }

        // ---------------- 7. dentes Gerber (D51, parte 3: armadura calculada pela NBR 9062, 7.3 e 7.4) ----------------
        // O dente é um consolo (7.4.2): tirante no topo (7.3.5), costura em 2/3 d junto dele (7.3.6, 7.4.5.1), estribos verticais
        // (7.3.7.2), suspensão concentrada junto da face (7.4.6) e o grampo no fundo, no canto do recorte, completando a ancoragem da
        // inferior (pedido do usuário, 25/11/2026). O resultado vira um TIPO NOVO no catálogo, por viga ("DG 75x25 – V101"): depois de
        // conferidos, os dentes são padronizados (decisão do usuário). O padrão do catálogo é o mínimo (bitolas e quantidades).
        var m7 = new PassoMemoria { Titulo = "7. Dentes Gerber (NBR 9062, 7.4: consolo, 7.3; suspensão, 7.4.6)" };
        bool neoprene = v.Numero("Neoprene") > 0;
        double fHd = neoprene ? 0.16 : 0.5;
        var regraMa = new Normas.RegrasTraspasse { Fck = fck, Aderencia = Normas.SituacaoAderencia.Ma };
        var regraBoa = new Normas.RegrasTraspasse { Fck = fck, Aderencia = Normas.SituacaoAderencia.Boa, PercentualEmendado = 100 };
        double dVig = TemplateVigaPreMoldada.AlturaUtil(v);
        string nomeViga = string.IsNullOrWhiteSpace(v["Nome"]) ? "calculado" : v["Nome"].Trim();
        var propostosPorLado = new Dictionary<bool, TipoDente>();
        // só a análise do CAD (D51) propõe tipos novos de dente; no cálculo do Revit (D40) o dente é o do catálogo, conferido
        bool proporDente = analise != null;
        foreach (var (x, vd, lado, apoio, esq) in new[] { (e, r.VdE, "esquerda", r.ApoioE, true), (d, r.VdD, "direita", r.ApoioD, false) })
        {
            if (!x.TemDente) continue;
            var t0 = x.Dente;
            var t = t0.Clonar();
            string id = $"ponta {lado}, {t0.Nome}";
            double hd = t0.Altura, bMin = Math.Min(b, hd);
            double phiG = t0.EstGerberQtd > 0 ? t0.EstGerberBitola / 10 : 0;
            double a = Math.Max(0, t0.Comprimento - apoio + cobP);            // do eixo do apoio até a suspensão (face do recorte)
            double Hd = fHd * vd;
            // 2º estágio (D62): o dente trabalha com a altura total (dente + capa) e toda a reação; na fase transitória, só a peça
            // (altura do dente) com a reação do PP + capa fresca + laje. Vale o que pedir mais.
            double vdT = capa > 0 ? (esq ? r.VdTransE : r.VdTransD) : 0, HdT = fHd * vdT;
            (double Nec, double Ad) NecTir(double dd, double vdx, double hdx)
            {
                double ad = dd > 0 ? a / dd : 99;
                double nec = (ad <= 0.5 ? 0.8 * vdx / (fyd * 1.4) : (0.1 + Math.Min(ad, 1)) * vdx / fyd) + hdx / fyd;
                return (Math.Max(nec, 0.04 * b * dd * fck / TabelasNbr.Fyk(acoL)), ad);
            }

            // --- tirante: área pela relação a/d, mínimo ω ≥ 0,04, ø ≤ menor dimensão/6 e ≤ 25 mm, uma camada no topo
            (int N, double Phi, double D, double As) tir = (0, 0, 0, 0);
            double asTirNec = 0, adTir = 99, necTirF = 0, necTirT = 0, adTirT = 99;
            // bitolas pela menor área que atende (o usuário liberou ajustar o catálogo, 25/11/2026)
            foreach (double phi in BitolasLong.Where(f => f >= 10 - 1e-6 && f <= Math.Min(25, bMin * 10 / 6) + 1e-6))
            {
                double dd = hd - cobF - phiG - phi / 20;                       // do topo do dente ao tirante, junto da face de baixo
                var (necF, ad) = NecTir(dd + capa, vd, Hd);                    // final: com a capa
                var (necT, adT) = capa > 0 ? NecTir(dd, vdT, HdT) : (0, 99);    // transitória: só a peça
                double nec = Math.Max(necF, necT);
                int n = Math.Max(2, (int)Math.Ceiling(nec / A(phi) - 1e-9));
                double pc = phi / 10, ahP = Math.Max(ah, pc);
                if (n > (int)Math.Floor((b - 2 * cobL - 2 * phiG + ahP) / (pc + ahP) + 1e-9)) continue;
                if (tir.N == 0 || n * A(phi) < tir.As - 1e-9) { tir = (n, phi, dd, n * A(phi)); asTirNec = nec; adTir = ad; necTirF = necF; necTirT = necT; adTirT = adT; }
            }
            if (tir.N == 0)
            {
                r.Avisos.Add($"Dente da {id}: o tirante não cabe numa camada (ø ≤ {N(Math.Min(25, bMin * 10 / 6), "0.#")} mm) — aumentar a largura ou a altura do dente.");
                r.Verificacoes.Add(K("K9", "Dente " + id, $"Tirante do dente da ponta {lado}", "não cabe", "uma camada no topo", true, "NBR 9062, 7.3.3.7"));
                continue;
            }
            double dd0 = tir.D;
            // comprimento: a ancoragem começa a (dvig − d) do primeiro estribo de suspensão (7.4.4.2), com má aderência
            double lbTir = regraMa.Lb(tir.Phi, acoL), lbTirNec = Math.Max(lbTir * asTirNec / tir.As, Math.Max(0.3 * lbTir, Math.Max(tir.Phi, 10)));
            double compTir = Math.Ceiling((t0.Comprimento + cobP + Math.Max(0, dVig - dd0) + lbTirNec - cobP) / 5 - 1e-9) * 5;
            t.TiranteQtd = tir.N; t.TiranteBitola = tir.Phi; t.TiranteComp = compTir;

            // --- suspensão: toda a Fd em estribos fechados (2 ramos), concentrados no trecho da face (≤ dvig/4, 7.4.6.2)
            double asSusp = vd / Math.Min(fywd, 43.5);
            double trecho = x.TrechoSuspensao > 0 ? x.TrechoSuspensao : cobP + dVig / 4;
            (int N, double Phi) sus = (0, 0);
            foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6))   // estribos fechados: até 12,5 mm (dobra)
            {
                int n = Math.Max(2, (int)Math.Ceiling(asSusp / (2 * A(phi)) - 1e-9));
                double esp = (trecho - cobP - phi / 20) / n;                       // a regra de posições do template (D36)
                if (esp < Math.Max(5, phi / 10 + 2) - 1e-9) continue;              // folga para o concreto passar
                if (sus.N == 0 || n * A(phi) < sus.N * A(sus.Phi) - 1e-9) sus = (n, phi);
            }
            if (sus.N == 0)
            {
                r.Avisos.Add($"Dente da {id}: a suspensão ({N(asSusp)} cm²) não cabe no trecho de {N(trecho, "0")} cm junto da face — usar 4 ramos ou aumentar a altura da viga.");
                sus = (t0.SuspQtd, t0.SuspBitola);
            }
            t.SuspQtd = sus.N; t.SuspBitola = sus.Phi;

            // --- costura: em 2/3 d junto do tirante, (As/s) ≥ 0,5 (a/d ≤ 0,5) ou 0,4 · As,tir/d, mínimo 0,15 % b; ø ≤ menor/15,
            //     espaçamento vertical ≤ 10 cm e ≤ a; U horizontal (2 ramos) com as pernas 1,5·lb dentro da viga (7.4.5.1)
            double kCost = adTir <= 0.5 ? 0.5 : 0.4, zCost = 2.0 / 3.0 * dd0;
            double asCost = Math.Max(kCost * tir.As / dd0 * zCost, 0.0015 * b * zCost);
            int nivMin = Math.Max(1, (int)Math.Ceiling(zCost / Math.Min(10, Math.Max(a, 1)) - 1e-9));
            (int N, double Phi) cos = (0, 0);
            foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6 && f <= bMin * 10 / 15 + 1e-6))
            {
                int n = Math.Max(nivMin, (int)Math.Ceiling(asCost / (2 * A(phi)) - 1e-9));
                if (cos.N == 0 || n * A(phi) < cos.N * A(cos.Phi) - 1e-9) cos = (n, phi);
            }
            if (cos.N == 0) cos = (Math.Max(nivMin, t0.CosturaQtd), t0.CosturaBitola);
            double lbCost = regraMa.Lb(cos.Phi, acoT);
            double pernaCost = Math.Ceiling((t0.Comprimento - cobP + 1.5 * lbCost) / 5 - 1e-9) * 5;
            t.CosturaQtd = cos.N; t.CosturaBitola = cos.Phi; t.CosturaPerna = pernaCost;

            // --- estribos verticais do dente: Asv = 0,25·As,tir (decisão do usuário, 30/11/2026, pela figura do dente Gerber:
            //     Ash ≥ 0,5·As,tir e Asv = 0,25·As,tir), com o tirante adotado; nunca menos que 0,15 % · b · h do dente (7.3.7.2); 2 ramos
            double asVertTir = 0.25 * tir.As, asVertMin = 0.0015 * b * (hd + capa), asVert = Math.Max(asVertTir, asVertMin);
            (int N, double Phi) ger = (0, 0);
            int cabemG = Math.Max(2, (int)Math.Floor((t0.Comprimento - 2 * cobP) / 5 + 1e-9) + 1);   // no comprimento do dente, a ≥ 5 cm
            foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6))
            {
                int n = Math.Max(2, (int)Math.Ceiling(asVert / (2 * A(phi)) - 1e-9));
                if (n > cabemG) continue;
                if (ger.N == 0 || n * A(phi) < ger.N * A(ger.Phi) - 1e-9) ger = (n, phi);
            }
            if (ger.N == 0) ger = (t0.EstGerberQtd, t0.EstGerberBitola);
            int nG = ger.N;
            t.EstGerberQtd = ger.N; t.EstGerberBitola = ger.Phi;

            // --- grampo: U no fundo, no canto do recorte, traspassando a inferior (pernas = traspasse, boa aderência). Opção
            //     CONSERVADORA escolhida pelo usuário (25/11/2026): o grampo ancora sozinho a força do canto, (aℓ/d)·Vd + Hd
            //     (NBR 6118 18.3.2.4; o nó de baixo da suspensão no modelo de bielas dá o mesmo), sem contar a barra soldada da inferior.
            double alV = vd > r.Vc + 1e-9 ? Math.Min(dV, Math.Max(0.5 * dV, dV * vd / (2 * (vd - r.Vc)))) : dV;
            double asApoio = alV / dV * vd / fyd + Hd / fyd;
            (int N, double Phi) gr = (0, 0);
            foreach (double phi in BitolasLong.Where(f => f >= 10 - 1e-6 && f <= 20 + 1e-6))
            {
                int n = Math.Max(2, (int)Math.Ceiling(asApoio / (2 * A(phi)) - 1e-9));
                if (n > 4) continue;   // até 4 U: o grampo fica junto do fundo, onde está a inferior que ele ancora
                if (gr.N == 0 || n * A(phi) < gr.N * A(gr.Phi) - 1e-9) gr = (n, phi);
            }
            if (gr.N == 0) { gr = (4, 20); r.Avisos.Add($"Dente da {id}: o grampo precisa de mais que 4 U ø20 — rever o arranjo do canto."); }
            double phiGr = gr.Phi;
            double l0t = regraBoa.Comprimento(phiGr, acoL);
            double pernaGr = Math.Ceiling((l0t + cobP) / 5 - 1e-9) * 5;
            t.GrampoQtd = gr.N; t.GrampoBitola = gr.Phi; t.GrampoPerna = pernaGr;
            double asGr = gr.N * 2 * A(phiGr);

            t.Nome = $"{t0.Nome} – {nomeViga}";
            t.Descricao = $"Calculado para a {nomeViga} (ponta {lado}), a partir do {t0.Nome}.";
            if (proporDente) propostosPorLado[esq] = t;

            m7.Linhas.Add($"Dente da {id}: Fd = Vd = {N(vd, "0.0")} kN; Hd = {N(fHd)}·Fd = {N(Hd, "0.0")} kN ({(neoprene ? "elastômero" : "argamassa")}, 7.3.9); a = {N(a, "0.0")} cm " +
                          $"(do eixo do apoio à face do recorte); d = {N(dd0 + capa, "0.0")} cm{(capa > 0 ? $" (dente {N(dd0, "0.0")} + capa {N(capa, "0.#")}, D62)" : "")} → a/d = {N(adTir, "0.00")} ({(adTir <= 0.5 ? "muito curto: μ = 1,4" : adTir <= 1 ? "curto" : "a/d > 1: viga — conferir")}).");
            m7.Linhas.Add($"Tirante: As = {(adTir <= 0.5 ? "0,8·Fd/(fyd·μ)" : "(0,1 + a/d)·Fd/fyd")} + Hd/fyd = {N(asTirNec)} cm² (ω ≥ 0,04 incluído{(capa > 0 ? $"; final com a capa {N(necTirF)} cm², transitória só a peça com Vd = {N(vdT, "0.0")} kN e a/d = {N(adTirT, "0.00")}: {N(necTirT)} cm²" : "")}) → {tir.N} ø{N(tir.Phi, "0.#")} = {N(tir.As)} cm² " +
                          $"(ø ≤ {N(Math.Min(25, bMin * 10 / 6), "0.#")} mm, 7.3.3.7; junto da face de baixo do dente, sobre o apoio: 7.3.3.11 e Fig. 23). Comprimento: dente {N(t0.Comprimento, "0")} + (dvig − d) = {N(Math.Max(0, dVig - dd0), "0")} " +
                          $"+ lb,nec = {N(lbTirNec, "0")} cm (má aderência, 7.4.4.2) → C = {N(compTir, "0")} cm, ancorado na ponta pela barra transversal soldada (7.4.4.1).");
            m7.Linhas.Add($"Suspensão: As = Fd/fyd = {N(asSusp)} cm² em estribos fechados no trecho de {N(trecho, "0")} cm junto da face (≤ dvig/4, 7.4.6) → {sus.N} ø{N(sus.Phi, "0.#")} (2 ramos) = {N(sus.N * 2 * A(sus.Phi))} cm².");
            m7.Linhas.Add($"Costura: (As/s) ≥ {N(kCost)}·As,tir/d numa faixa de 2/3·d = {N(zCost, "0")} cm acima do eixo do tirante (Fig. 23), mínimo 0,15 %·b → {N(asCost)} cm²; espaçamento ≤ 10 cm e ≤ a ({nivMin} níveis), ø ≤ {N(bMin * 10 / 15, "0.#")} mm → " +
                          $"{cos.N} U ø{N(cos.Phi, "0.#")} (2 ramos) = {N(cos.N * 2 * A(cos.Phi))} cm²; pernas = dente + 1,5·lb = {N(pernaCost, "0")} cm (7.4.5.1).");
            m7.Linhas.Add($"Estribos verticais do dente: Asv = 0,25·As,tir = 0,25·{N(tir.As)} = {N(asVertTir)} cm² (mínimo 0,15 %·b·h{(capa > 0 ? " com a capa" : "")} = {N(asVertMin)} cm², 7.3.7.2) → " +
                          $"{N(asVert)} cm² → {nG} ø{N(ger.Phi, "0.#")} (2 ramos) = {N(nG * 2 * A(ger.Phi))} cm². Grampo no canto do recorte (opção conservadora): As ≥ ((aℓ/d)·Vd + Hd)/fyd = " +
                          $"({N(alV, "0")}/{N(dV, "0")}·{N(vd, "0.0")} + {N(Hd, "0.0")})/{N(fyd * 10, "0")} = {N(asApoio)} cm² (NBR 6118 18.3.2.4), sem contar a barra soldada da inferior → " +
                          $"{gr.N} U ø{N(phiGr, "0.#")} (2 ramos) = {N(asGr)} cm²; pernas = traspasse com a inferior = {N(pernaGr, "0")} cm.");
            var tem = proporDente ? t : t0;
            double asTirTem = tem.TiranteQtd * A(tem.TiranteBitola), asSusTem = tem.SuspQtd * 2 * A(tem.SuspBitola), asCosTem = tem.CosturaQtd * 2 * A(tem.CosturaBitola);
            bool faltaTir = asTirTem < asTirNec - 1e-9;
            r.Verificacoes.Add(K("K9", "Dente " + id, $"Tirante do dente da ponta {lado}", $"{tem.TiranteQtd} ø{N(tem.TiranteBitola, "0.#")} = {N(asTirTem)} cm²", $"≥ {N(asTirNec)} cm²",
                faltaTir || adTir > 1, "NBR 9062, 7.3.5 e 7.4.4", faltaTir ? SituacaoVerificacao.NaoAtende : SituacaoVerificacao.Conferir,
                faltaTir ? "Troque o dente no catálogo (ARMDENTES) por um com mais tirante." : adTir > 1 ? "a/d > 1: calcular o dente como viga (7.3.7.1)." : ""));
            r.Verificacoes.Add(K("K10", "Dente " + id, $"Armadura de suspensão do dente da ponta {lado}", $"{N(asSusTem)} cm²", $"≥ {N(asSusp)} cm²",
                asSusTem < asSusp - 1e-9, "NBR 9062, 7.4.6", dica: proporDente ? "Use 4 ramos ou aumente a altura da viga." : "Troque o dente no catálogo (ARMDENTES) por um com mais suspensão."));
            // --- concreto do dente pelo modelo de bielas e tirantes (D61, 30/11/2026): biela do apoio, nós A, B e C e a biela que
            //     leva a reação para dentro da viga; o tirante e a suspensão do modelo são comparados com os adotados
            var susp = TemplateVigaPreMoldada.PosicoesSuspensao(tem, cobP, true, L, x.TrechoSuspensao);
            double xS0 = susp.Count > 0 ? susp[0] : tem.Comprimento + cobP, xS1 = susp.Count > 0 ? susp[susp.Count - 1] : xS0;
            // 2º estágio (D62): o modelo com a altura total (dente + capa, viga + capa) e toda a reação; e a fase transitória (só a peça,
            // reação do PP + capa fresca + laje). Cada verificação mostra a fase que pede mais.
            BielasTirantesDente.Resultado Bt(double hdx, double hx, double dvx, double vdx, double hdF) => BielasTirantesDente.Calcular(new BielasTirantesDente.Entrada
            {
                Fd = vdx, Hd = hdF, B = b, AlturaDente = hdx, CompDente = tem.Comprimento, AlturaViga = hx, DVig = dvx,
                XApoio = apoio, CompApoio = Math.Max(1, v.Numero("ApoioComp")), YTirante = TemplateVigaPreMoldada.AlturaTirante(tem, cobF),
                XSuspIni = xS0, XSuspFim = xS1, Fcd = fcd, Fck = fck, Fyd = fyd, AsTirante = asTirTem, AsSuspensao = asSusTem,
            });
            var fases = new List<(string Nome, BielasTirantesDente.Resultado R)> { (capa > 0 ? "final, com a capa" : "", Bt(tem.Altura + capa, h + capa, dVig + capa, vd, Hd)) };
            if (capa > 0) fases.Add(("transitória, peça sozinha", Bt(tem.Altura, h, dVig, vdT, HdT)));
            string MPa(double kNcm2) => N(kNcm2 * 10, "0.00") + " MPa";
            foreach (var (nomeF, q0) in fases)
            {
                m7.Linhas.Add($"Bielas e tirantes do dente{(nomeF.Length > 0 ? $" — fase {nomeF}" : "")} (D61; NBR 6118, 22.3.2): Fd = {N(q0.Suspensao, "0.0")} kN; A = apoio ({N(q0.NoA.X, "0.0")} cm da ponta, comprimento {N(Math.Max(1, v.Numero("ApoioComp")), "0")} cm, no eixo do tirante, {N(q0.NoA.Y, "0.0")} cm acima do fundo do dente); " +
                              $"B = topo do dente na linha da suspensão (x = {N(q0.NoB.X, "0.0")} cm), banzo c = {N(q0.C, "0.0")} cm; braço z = {N(q0.Z, "0.0")} cm, a = {N(q0.A, "0.0")} cm → θ = {N(q0.Theta1 * 180 / Math.PI, "0.0")}°. " +
                              $"Forças: biela AB = Fd/sen θ = {N(q0.Biela, "0.0")} kN; tirante T = Fd·cot θ + Hd = {N(q0.Tirante, "0.0")} kN (As = {N(q0.Tirante / fyd)} cm², adotado {N(asTirTem)} cm²); " +
                              $"suspensão S = Fd = {N(q0.Suspensao, "0.0")} kN (As = {N(q0.Suspensao / Math.Min(fywd, 43.5))} cm², adotado {N(asSusTem)} cm²); C = fundo da viga na suspensão: biela CE a 45° = {N(q0.BielaCE, "0.0")} kN e inferior + grampo = {N(q0.Inferior, "0.0")} kN.");
                m7.Linhas.Add($"Resistências (αv2 = {N(1 - fck / 250, "0.000")}): fcd2 = 0,60·αv2·fcd = {MPa(q0.Fcd2)}; fcd3 = 0,72·αv2·fcd = {MPa(q0.Fcd3)}. " +
                              string.Join("; ", q0.Concreto.Select(q => $"{q.Nome}: {N(q.Forca, "0.0")} kN / ({N(q.Largura, "0.0")} × {N(b, "0")}) = {MPa(q.Tensao)} {(q.Atende ? "≤" : ">")} {MPa(q.Limite)}")) +
                              (q0.CabeBanzo ? "." : $". O banzo comprimido (c = {N(q0.C, "0.0")} cm) invade a zona do tirante: o dente não tem altura para a reação."));
            }
            // a fase que pede mais em cada verificação (razão tensão/limite)
            (BielasTirantesDente.Verificacao V, string F) Pior(int i) => fases.Select(f => (V: f.R.Concreto[i], F: f.Nome)).OrderByDescending(q => q.V.Tensao / q.V.Limite).First();
            string Fase(string f) => f.Length > 0 ? $" — fase {f}" : "";
            var bAB = Pior(2); var nA = new[] { Pior(0), Pior(1) }.OrderByDescending(q => q.V.Tensao / q.V.Limite).First(); var nC = Pior(4);
            var nB = fases.OrderByDescending(f => (f.R.CabeBanzo ? 0 : 1e9) + f.R.Concreto[3].Tensao / f.R.Concreto[3].Limite + f.R.C / Math.Max(1e-6, tem.Altura)).First();
            var tirMax = fases.OrderByDescending(f => f.R.Tirante).First();
            r.Verificacoes.Add(K("K11", "Dente " + id, $"Biela do dente da ponta {lado} (bielas e tirantes: biela AB atravessada pela costura){Fase(bAB.F)}", $"σ = {MPa(bAB.V.Tensao)}", $"≤ fcd2 = {MPa(bAB.V.Limite)}",
                !bAB.V.Atende, "NBR 6118, 22.3.2; NBR 9062, 7.4", dica: "Aumente a altura ou a largura do dente."));
            r.Verificacoes.Add(K("K43", "Dente " + id, $"Nó do apoio do dente da ponta {lado} (CCT: aparelho de apoio e biela){Fase(nA.F)}", $"σ = {MPa(nA.V.Tensao)}", $"≤ fcd3 = {MPa(nA.V.Limite)}",
                !nA.V.Atende, "NBR 6118, 22.3.2", dica: "Aumente o comprimento do apoio (neoprene) ou a largura da viga."));
            r.Verificacoes.Add(K("K44", "Dente " + id, $"Nó do topo do dente da ponta {lado} (CCT: banzo comprimido junto da suspensão){Fase(nB.Nome)}", nB.R.CabeBanzo ? $"c = {N(nB.R.C, "0.0")} cm" : $"c = {N(nB.R.C, "0.0")} cm (invade o tirante)",
                $"≤ {N(nB.R.NoB.Y + nB.R.C / 2 - 2 * nB.R.NoA.Y, "0.0")} cm", !nB.R.CabeBanzo || !nB.R.Concreto[3].Atende, "NBR 6118, 22.3.2", dica: "Aumente a altura do dente."));
            r.Verificacoes.Add(K("K45", "Dente " + id, $"Biela que leva a reação da ponta {lado} para a viga (nó C, CTT){Fase(nC.F)}", $"σ = {MPa(nC.V.Tensao)}", $"≤ fcd2 = {MPa(nC.V.Limite)}",
                !nC.V.Atende, "NBR 6118, 22.3.2", dica: "Distribua a suspensão num trecho maior ou aumente a largura da viga."));
            bool tirBT = asTirTem * fyd < tirMax.R.Tirante - 1e-9;
            r.Verificacoes.Add(K("K46", "Dente " + id, $"Tirante do dente da ponta {lado} pelo modelo de bielas e tirantes{Fase(tirMax.Nome)}", $"{N(asTirTem)} cm²", $"≥ T/fyd = {N(tirMax.R.Tirante / fyd)} cm²",
                tirBT, "NBR 6118, 22.3.1", SituacaoVerificacao.Conferir, "O modelo pede mais tirante que a fórmula do consolo (7.3.5): confira a posição do apoio e a altura do dente."));
            r.Verificacoes.Add(K("K27", "Dente " + id, $"Costura do dente da ponta {lado}", $"{N(asCosTem)} cm²", $"≥ {N(asCost)} cm²", asCosTem < asCost - 1e-9, "NBR 9062, 7.3.6 e 7.4.5"));
            // Asv do dente adotado contra 0,25·As,tir do tirante dele (no catálogo, o tirante do próprio tipo)
            double asVertTem = tem.EstGerberQtd * 2 * A(tem.EstGerberBitola), asVertNecTem = Math.Max(0.25 * asTirTem, asVertMin);
            r.Verificacoes.Add(K("K42", "Dente " + id, $"Estribos verticais do dente da ponta {lado} (Asv = 0,25·As,tir)", $"{tem.EstGerberQtd} ø{N(tem.EstGerberBitola, "0.#")} = {N(asVertTem)} cm²",
                $"≥ {N(asVertNecTem)} cm²", asVertTem < asVertNecTem - 1e-9, "NBR 9062, 7.3.7.2 (Asv = 0,25·As,tir)", dica: "Aumente os estribos verticais do dente (ARMDENTES)."));
            double asGrTem = tem.GrampoQtd * 2 * A(tem.GrampoBitola);
            r.Verificacoes.Add(K("K28", "Dente " + id, $"Grampo no canto do recorte (ponta {lado}), ancorando sozinho a força do canto", $"{N(asGrTem)} cm²", $"≥ {N(asApoio)} cm²",
                asGrTem < asApoio - 1e-9, "NBR 6118, 18.3.2.4", dica: "Aumente o grampo do dente (ARMDENTES)."));
            if (!neoprene)
                r.Verificacoes.Add(K("K29", "Dente " + id, $"Força horizontal no apoio (ponta {lado})", $"Hd = {N(Hd, "0.0")} kN (0,5·Fd)", "estudo da ligação", true, "NBR 9062, 7.3.9 g",
                    SituacaoVerificacao.Conferir, "Ligação com solda ou graute: a norma pede o estudo detalhado da força horizontal."));
        }
        if (m7.Linhas.Count > 0) r.Memoria.Add(m7);
        if (propostosPorLado.TryGetValue(true, out var pe) && propostosPorLado.TryGetValue(false, out var pd) && pe.Nome == pd.Nome)
        {
            string Assinatura(TipoDente t) => $"{t.TiranteQtd}|{t.TiranteBitola}|{t.TiranteComp}|{t.SuspQtd}|{t.SuspBitola}|{t.CosturaQtd}|{t.CosturaBitola}|{t.CosturaPerna}|{t.EstGerberQtd}|{t.GrampoPerna}";
            if (Assinatura(pe) != Assinatura(pd)) { pe.Nome += " E"; pd.Nome += " D"; }
        }
        foreach (var t in propostosPorLado.Values.GroupBy(t => t.Nome).Select(g => g.First())) r.DentesPropostos.Add(t);
        r.DenteE = propostosPorLado.TryGetValue(true, out var tE) ? tE.Nome : null;
        r.DenteD = propostosPorLado.TryGetValue(false, out var tD) ? tD.Nome : null;

        // ---------------- 8. pele ----------------
        r.Pele = (0, 0);
        var pelePad = padrao.FirstOrDefault(l => l.Pele);
        if (h > 60 + 1e-9)
        {
            double bAlma = ca.Retangular ? b : ca.Secao.LarguraAlma;
            double asFace = 0.001 * bAlma * h;   // 0,10 %·Ac,alma por face (na retangular, b·h)
            double hLivre = h - cobF - cobT - 2 * phiTcm;
            int nEsp = (int)Math.Ceiling(hLivre / Math.Min(20, dV / 3) - 1e-9) - 1;
            (int, double) melhorP = (0, 0);
            foreach (double p in BitolasPele)
            {
                int n = Math.Max(nEsp, (int)Math.Ceiling(asFace / A(p) - 1e-9));
                if (melhorP.Item1 == 0 || n * A(p) < melhorP.Item1 * A(melhorP.Item2) - 1e-9) melhorP = (n, p);
            }
            if (pelePad != null && pelePad.Quantidade * A(pelePad.Bitola) >= melhorP.Item1 * A(melhorP.Item2) - 1e-9 && pelePad.Quantidade >= nEsp)
                melhorP = (pelePad.Quantidade, pelePad.Bitola);
            r.Pele = melhorP;
            r.Memoria.Add(new PassoMemoria
            {
                Titulo = "8. Armadura de pele (NBR 6118, 17.3.5.2.3)",
                Linhas =
                {
                    $"h = {N(h, "0.#")} cm > 60 cm: 0,10 %·b·h = {N(asFace)} cm² por face, espaçamento ≤ d/3 e ≤ 20 cm → {melhorP.Item1} ø{N(melhorP.Item2, "0.#")} por face.",
                },
            });
        }
        else if (pelePad != null) r.Pele = (pelePad.Quantidade, pelePad.Bitola);

        // ---------------- 9. ELS: flecha e fissuras ----------------
        if (protendida)
            r.Memoria.Add(new PassoMemoria
            {
                Titulo = "9. Estados-limite de serviço",
                Linhas = { "Viga protendida: tensões em serviço, fissuração e flechas pelo cálculo da protensão (passos P6 e P9; verificações KP14 a KP19, KP28 e KP29)." },
            });
        else if (r.Inferior != null)
        {
            var m9 = new PassoMemoria { Titulo = "9. Estados-limite de serviço (NBR 6118, 17.3)" };
            double eci = fck <= 50 ? k.AlfaE * 5600 * Math.Sqrt(fck) : 21500 * k.AlfaE * Math.Pow(fck / 10 + 1.25, 1.0 / 3);
            double ecs = Math.Min(1, 0.8 + 0.2 * fck / 80) * eci;   // MPa
            double es = 210000, dd = r.Inferior.D, As = r.Inferior.Area;
            var (ic, yt) = ca.Bruta();
            double mr = (ca.Retangular ? 1.5 : FatorMr(secao)) * fctm * ic / yt;   // kN·cm (α: 1,5 retangular, 1,2 T, 1,3 I e T invertido; 17.3.1)
            (double X, double I) EstII(double ae) => ca.EstadioII(ae, As, dd);
            var qp = new EstaticaViga(L, xa, xb, (gTot + k.Psi2 * qTot) / 100, cargas.Concentradas.Select(p => (p.X, p.G + k.Psi2 * p.Q)));
            var fr = new EstaticaViga(L, xa, xb, (gTot + k.Psi1 * qTot) / 100, cargas.Concentradas.Select(p => (p.X, p.G + k.Psi1 * p.Q)));
            double ma = qp.Pontos().Max(qp.M);
            var (x2, i2) = EstII(es / ecs);
            double rel = ma > 0 ? Math.Min(1, Math.Pow(mr / ma, 3)) : 1;
            double ie = Math.Min(ic, rel * ic + (1 - rel) * i2);
            double ecKn = ecs / 10;   // kN/cm²
            r.FlechaImediata = qp.FlechaMeio(ecKn * ie);
            if (estagios)
            {
                // estágios (D57): a peça sozinha com as cargas do 1º estágio; o resto (quase permanente) na seção composta com a capa
                var q1 = new EstaticaViga(L, xa, xb, g1Est / 100);
                var q2 = new EstaticaViga(L, xa, xb, (gTot - g1Est + k.Psi2 * qTot) / 100, cargas.Concentradas.Select(p => (p.X, p.G + k.Psi2 * p.Q)));
                double ma1 = q1.Pontos().Max(q1.M);
                double rel1 = ma1 > 0 ? Math.Min(1, Math.Pow(mr / ma1, 3)) : 1, ie1 = Math.Min(ic, rel1 * ic + (1 - rel1) * i2);
                var (icC, zgC) = caC.BrutaPerfil();
                double mrC = (caC.Retangular ? 1.5 : secao == null ? 1.2 : FatorMr(secao)) * fctm * icC / zgC;   // capa em T/L sobre a retangular: 1,2
                var (x2C, i2C) = caC.EstadioII(es / ecs, As, dd + capa);
                double relC = ma > 0 ? Math.Min(1, Math.Pow(mrC / ma, 3)) : 1, ieC = Math.Min(icC, relC * icC + (1 - relC) * i2C);
                double f1 = q1.FlechaMeio(ecKn * ie1), f2 = q2.FlechaMeio(ecKn * ieC);
                r.FlechaImediata = f1 + f2;
                m9.Linhas.Add($"Estágios (D57): 1º, a peça sozinha com g = {N(g1Est, "0.00")} kN/m → Ie = {N(ie1, "0")} cm⁴, f1 = {N(f1, "0.00")} cm; 2º, a composta com a capa " +
                              $"(Ic = {N(icC, "0")} cm⁴, x,II = {N(x2C, "0.0")} cm, Ie = {N(ieC, "0")} cm⁴) com o resto (CP + concentradas + ψ2·SC) → f2 = {N(f2, "0.00")} cm; imediata = f1 + f2.");
                // peça isolada logo depois da montagem, só com o peso próprio (sem solidarização): NBR 9062:2017, Tabela 9 — ℓ/500
                var qPP = new EstaticaViga(L, xa, xb, r.G1 / 100);
                double mPP = qPP.Pontos().Max(qPP.M), relPP = mPP > 0 ? Math.Min(1, Math.Pow(mr / mPP, 3)) : 1, iePP = Math.Min(ic, relPP * ic + (1 - relPP) * i2);
                double fPP = qPP.FlechaMeio(ecKn * iePP), limPP = r.Vao / 500;
                r.FlechaMontagem = fPP;
                m9.Linhas.Add($"Montagem (peça individual sob o peso próprio, sem solidarização): f = {N(fPP, "0.00")} cm ≤ ℓ/500 = {N(limPP, "0.00")} cm (NBR 9062, Tabela 9).");
                r.Verificacoes.Add(K("K41", "Serviço", "Flecha da peça isolada na montagem (peso próprio, sem solidarização)", $"{N(fPP, "0.00")} cm", $"≤ ℓ/500 = {N(limPP, "0.00")} cm",
                    fPP > limPP + 1e-9, "NBR 9062, Tabela 9", dica: "Aumente a altura da peça ou preveja contraflecha de fabricação (≤ ℓ/300, Tabela 9)."));
            }
            double Xi(double t) => t > 70 ? 2 : 0.68 * Math.Pow(0.996, t) * Math.Pow(t, 0.32);
            double rho2 = (capa > 0 ? 0 : Math.Max(asSupPadrao, r.Superior.N * A(r.Superior.Bitola))) / ((ca.Retangular ? b : ca.Largura(ca.H)) * dd);
            double af = (2 - Xi(k.IdadeCarregamentoMeses)) / (1 + 50 * rho2);
            r.FlechaTotal = r.FlechaImediata * (1 + af);
            double lim = r.Vao / k.FlechaLimite, limCf = r.Vao / 350;
            m9.Linhas.Add($"Ecs = αi·Eci = {N(ecs, "0")} MPa; Ic = {N(ic, "0")} cm⁴; Mr = {(ca.Retangular ? "1,5" : N(FatorMr(secao), "0.0#"))}·fctm·Ic/yt = {N(mr / 100, "0.0")} kN·m (17.3.1).");
            m9.Linhas.Add($"Quase permanente (ψ2 = {N(k.Psi2)}): Ma = {N(ma / 100, "0.0")} kN·m; estádio II: x = {N(x2, "0.0")} cm, III = {N(i2, "0")} cm⁴; Branson: Ie = {N(ie, "0")} cm⁴.");
            m9.Linhas.Add($"Flecha imediata = {N(r.FlechaImediata, "0.00")} cm; fluência: αf = Δξ/(1 + 50ρ') = {N(af, "0.00")} (t0 = {N(k.IdadeCarregamentoMeses, "0.#")} mês) → total = {N(r.FlechaTotal, "0.00")} cm; limite ℓ/{N(k.FlechaLimite, "0")} = {N(lim, "0.00")} cm.");
            bool passa = r.FlechaTotal <= lim + 1e-9;
            if (!passa && r.FlechaTotal - limCf <= lim + 1e-9)
            {
                r.Contraflecha = Math.Ceiling(Math.Min(limCf, r.FlechaTotal - lim + 0.1) * 2) / 2;   // meio centímetro
                m9.Linhas.Add($"Com contraflecha de {N(r.Contraflecha, "0.#")} cm (≤ ℓ/350 = {N(limCf, "0.00")} cm, 13.3) a flecha fica dentro do limite.");
            }
            r.Verificacoes.Add(K("K12", "Serviço", "Flecha total (imediata + diferida)", $"{N(r.FlechaTotal, "0.00")} cm", $"≤ ℓ/{N(k.FlechaLimite, "0")} = {N(lim, "0.00")} cm",
                !passa, "NBR 6118, 17.3.2.1 e 13.3", r.Contraflecha > 0 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende,
                r.Contraflecha > 0 ? $"Atende com contraflecha de {N(r.Contraflecha, "0.#")} cm (proposta na nota da prancha)." : "Aumente a altura da viga."));

            // abertura de fissuras (combinação frequente)
            double mf = fr.Pontos().Max(fr.M);
            double wLim = TabelasNbr.Classe(v["ClasseAgressividade"]) switch { ClasseAgressividade.I => 0.4, ClasseAgressividade.IV => 0.2, _ => 0.3 };
            if (mf <= mr)
            {
                r.Wk = 0;
                m9.Linhas.Add($"Frequente (ψ1 = {N(k.Psi1)}): Md,ser = {N(mf / 100, "0.0")} kN·m ≤ Mr: a seção não fissura.");
            }
            else
            {
                var (xf, ifs) = EstII(15);
                double sig = 15 * mf * (dd - xf) / ifs * 10;   // MPa
                double phi = r.Inferior.Bitola, pc = phi / 10;
                double acr = Math.Min(bFundo / Math.Max(1, r.Inferior.N1), 15 * pc) * Math.Min(cobF + phiTcm + pc / 2 + 7.5 * pc, h / 2);
                double rr = A(phi) / acr;
                double w1 = phi / (12.5 * 2.25) * sig / es * 3 * sig / (fctm * 10);
                double w2 = phi / (12.5 * 2.25) * sig / es * (4 / rr + 45);
                r.Wk = Math.Min(w1, w2);
                m9.Linhas.Add($"Frequente (ψ1 = {N(k.Psi1)}): Md,ser = {N(mf / 100, "0.0")} kN·m; σs = αe·M·(d − x)/III = {N(sig, "0")} MPa (αe = 15); ρr = {N(rr * 100, "0.00")} %.");
                m9.Linhas.Add($"wk = mín(φ/(12,5η1)·σs/Es·3σs/fctm; φ/(12,5η1)·σs/Es·(4/ρr + 45)) = mín({N(w1, "0.000")}; {N(w2, "0.000")}) = {N(r.Wk, "0.000")} mm.");
            }
            r.Verificacoes.Add(K("K13", "Serviço", "Abertura de fissuras (combinação frequente)", $"wk = {N(r.Wk, "0.00")} mm", $"≤ {N(wLim, "0.0")} mm (Tabela 13.4)",
                r.Wk > wLim + 1e-9, "NBR 6118, 17.3.3.2", dica: "Use mais barras de bitola menor na armadura inferior."));
            r.Memoria.Add(m9);
        }

        // ---------------- 10. torção de equilíbrio (carga na aba) ----------------
        if (st != null)
        {
            var m10 = new PassoMemoria { Titulo = torcaoSecaoMem != null ? "10. Torção da seção — carga excêntrica (NBR 6118, 17.5.1, 17.7.2 e 18.3.4)" : "10. Torção de equilíbrio — laje apoiada na aba (NBR 6118, 17.5.1, 17.7.2 e 18.3.4)" };
            double xCrit = r.TdE >= r.TdD ? xa + 1e-6 : xb - 1e-6, vdCrit = r.TdE >= r.TdD ? r.VdE : r.VdD;
            double tdMax = r.TdMax * 100;   // kN·cm
            if (torcaoSecaoMem != null) m10.Linhas.Add(torcaoSecaoMem);
            else
            m10.Linhas.Add($"Excentricidade da carga da aba: e = {N(eAba, "0.0")} cm do eixo da alma" + (cargas.ExcAba > 0 ? " (digitada)" : " (b/2 + meio do balanço da aba)") +
                           (ladosAba == 1 ? $"; peso da aba {N(gAbaPP, "0.00")} kN/m com o CG a {N(ePP, "0.0")} cm." : "."));
            if (torcaoSecaoMem == null)
            m10.Linhas.Add(ladosAba == 1
                ? $"Seção L: mt = γg·(g·e + g,aba·e,aba) + γq·q·e = {N(k.GamaG)}·{N(mtG / 100, "0.00")} + {N(k.GamaQ)}·{N(mtQ / 100, "0.00")} = {N((k.GamaG * mtG + k.GamaQ * mtQ) / 100, "0.00")} kN·m/m."
                : $"T invertido: as abas se equilibram em serviço; vale o pior entre a montagem com laje de um lado só (γg·g·e = {N(k.GamaG * mtG / 100, "0.00")} kN·m/m) " +
                  $"e a sobrecarga de um lado só (γq·q·e = {N(k.GamaQ * mtQ / 100, "0.00")} kN·m/m) → {(torcaoNaMontagem ? "montagem" : "sobrecarga")}.");
            m10.Linhas.Add($"Torção presa nos dois apoios (a ligação resiste a ela): Td = {N(r.TdE, "0.00")} kN·m no apoio esquerdo e {N(r.TdD, "0.00")} kN·m no direito, " +
                           (torcaoSecaoMem != null ? "diminuindo até o meio do vão." : "diminuindo até o meio do trecho com aba."));
            if (torcaoSecaoMem != null)
                m10.Linhas.Add($"Seção vazada equivalente: he = {N(st.He, "0.0")} cm; Ae = {N(st.Ae, "0.0")} cm²; ue = {N(st.Ue, "0.0")} cm (17.5.1.4.1)" + (st.PelosCantos ? "; A/u < 2c1: Ae pelos eixos das barras dos cantos." : "."));
            double au = b * h / (2 * (b + h));
            if (torcaoSecaoMem == null)
            m10.Linhas.Add($"Seção vazada equivalente da alma (17.5.1.4.1): A/u = {N(b, "0.#")}·{N(h, "0.#")}/(2·({N(b, "0.#")} + {N(h, "0.#")})) = {N(au, "0.0")} cm; 2c1 = {N(2 * st.C1, "0.0")} cm" +
                           (st.PelosCantos ? $" > A/u: he = A/u = {N(st.He, "0.0")} cm e Ae pelos eixos das barras dos cantos" : $": he = A/u = {N(st.He, "0.0")} cm") +
                           $" → Ae = {N(st.LadoB, "0.0")} × {N(st.LadoH, "0.0")} = {N(st.Ae, "0.0")} cm²; ue = {N(st.Ue, "0.0")} cm.");
            m10.Linhas.Add($"Bielas (θ = 45°, o mesmo do modelo I): TRd,2 = 0,5·αv2·fcd·Ae·he = {N(r.TRd2, "0.00")} kN·m (17.5.1.5).");
            double inter = vdCrit / r.VRd2 + tdMax / (r.TRd2 * 100);
            m10.Linhas.Add($"Cortante com torção (17.7.2.2): Vd/VRd2 + Td/TRd2 = {N(vdCrit, "0.0")}/{N(r.VRd2, "0.0")} + {N(r.TdMax, "0.00")}/{N(r.TRd2, "0.00")} = {N(inter, "0.00")} ≤ 1.");
            r.Verificacoes.Add(K("K14", "Torção", "Bielas com cortante e torção (Vd/VRd2 + Td/TRd2)", N(inter, "0.00"), "≤ 1", inter > 1 + 1e-9, "NBR 6118, 17.7.2.2",
                dica: "Aumente a largura da alma — na torção é o mais eficiente; aumentar a altura ajuda pouco."));

            // estribos: por ramo, cortante + torção
            r.As90 = TorcaoViga.As90PorCm(st, tdMax, fywd) * 100;
            double ramoNec = Math.Max(aswMin, Math.Max(0, vdCrit - r.Vc) / (0.9 * dV * fywd) + nRP * TorcaoViga.As90PorCm(st, tdMax, fywd)) / nRP, ramoTem = A(phiEst) / sP;
            m10.Linhas.Add($"Estribos (17.5.1.6): A90/s = Td/(2·Ae·fywd) = {N(r.As90, "0.00")} cm²/m por ramo; somado ao cortante (17.7.2.2): " +
                           $"{N(ramoNec * 100, "0.00")} cm²/m por ramo ({nRP} ramos); ø{N(phiEst, "0.#")} c/{N(sP, "0.#")} = {N(ramoTem * 100, "0.00")} cm²/m por ramo.");
            r.Verificacoes.Add(K("K15", "Torção", "Estribo por ramo nas pontas (cortante + torção)", $"{N(ramoTem * 100, "0.00")} cm²/m", $"≥ {N(ramoNec * 100, "0.00")} cm²/m",
                ramoTem < ramoNec - 1e-12, "NBR 6118, 17.5.1.6 e 17.7.2.2", dica: "Aumente a bitola do estribo ou use 4 ramos."));

            // longitudinal: Asℓ/ue no perímetro de Ae, somada à flexão em cada face (17.7.1.2), conferida no apoio (Td máximo)
            double asl = Math.Max(TorcaoViga.AslPorCm(st, tdMax, fyd), TorcaoViga.AslMinPorCm(st, fctm, fywk));
            r.AslPorM = asl * 100;
            double faceB = asl * st.LadoB, faceH = asl * st.LadoH;
            m10.Linhas.Add($"Longitudinal (17.5.1.6): Asℓ/ue = Td/(2·Ae·fyd) = {N(TorcaoViga.AslPorCm(st, tdMax, fyd) * 100, "0.00")} cm²/m; mínima 0,2·fctm/fywk·he = " +
                           $"{N(TorcaoViga.AslMinPorCm(st, fctm, fywk) * 100, "0.00")} cm²/m → por face: topo e fundo {N(faceB)} cm², laterais {N(faceH)} cm² cada; total {N(asl * st.Ue)} cm².");
            // fundo: a ancoragem no apoio (18.3.2.4) + a parcela da torção
            double alE = vdCrit > r.Vc + 1e-9 ? Math.Min(dV, Math.Max(0.5 * dV, dV * vdCrit / (2 * (vdCrit - r.Vc)))) : dV;
            double fundoNec = alE / dV * vdCrit / fyd + faceB, fundoTem = r.Inferior?.Area ?? 0;
            r.Verificacoes.Add(K("K16", "Torção", "Longitudinal do fundo no apoio (ancoragem + torção)", $"{N(fundoTem)} cm²", $"≥ {N(fundoNec)} cm²",
                fundoTem < fundoNec - 1e-9, "NBR 6118, 17.7.1.2", dica: "Leve mais barras inferiores até os apoios."));
            // no meio do trecho: flexão + o que sobra da torção
            double tdMeio = tdEm(r.XMdMax);
            if (tdMeio > 1e-6 && r.Inferior != null)
            {
                double meioNec = Math.Max(r.AsNec, r.AsMin) + Math.Max(TorcaoViga.AslPorCm(st, tdMeio, fyd), TorcaoViga.AslMinPorCm(st, fctm, fywk)) * st.LadoB;
                r.Verificacoes.Add(K("K21", "Torção", "Longitudinal do fundo no Md máximo (flexão + torção)", $"{N(r.Inferior.Area)} cm²", $"≥ {N(meioNec)} cm²",
                    r.Inferior.Area < meioNec - 1e-9, "NBR 6118, 17.7.1.2", dica: "Aumente a armadura inferior."));
            }
            // topo
            double topoTem = capa > 0 ? Math.Max(0, v.Inteiro("PortaEstriboQtd")) * A(v.Numero("PortaEstriboBitola")) : Math.Max(asSupPadrao, r.Superior.N * A(r.Superior.Bitola));
            if (capa <= 0 && topoTem < faceB - 1e-9)
            {
                var opc = BitolasLong.SelectMany(p => new[] { 2, 3 }.Select(n => (n, p))).Where(o => o.n * A(o.p) >= faceB)
                    .OrderBy(o => o.n * A(o.p)).ThenBy(o => o.n).FirstOrDefault();
                if (opc.n > 0) { r.Superior = opc; topoTem = opc.n * A(opc.p); }
            }
            r.Verificacoes.Add(K("K17", "Torção", capa > 0 ? "Longitudinal do topo no apoio (porta-estribo da peça)" : "Longitudinal do topo no apoio (torção)",
                $"{N(topoTem)} cm²", $"≥ {N(faceB)} cm²", topoTem < faceB - 1e-9, "NBR 6118, 17.5.1.6", capa > 0 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende,
                capa > 0 ? "Na montagem a capa ainda não existe: aumente o porta-estribo da peça." : ""));
            // laterais: barras de pele por face, espaçadas até 35 cm (18.3.4)
            int nEspTor = Math.Max(0, (int)Math.Ceiling(st.LadoH / 35 - 1e-9) - 1);
            (int N, double P) peleTor = (0, 0);
            if (faceH > 1e-9)
                foreach (double p in BitolasPele)
                {
                    int n = Math.Max(Math.Max(nEspTor, 1), (int)Math.Ceiling(faceH / A(p) - 1e-9));
                    if (peleTor.N == 0 || n * A(p) < peleTor.N * A(peleTor.P) - 1e-9) peleTor = (n, p);
                }
            double peleTem = r.Pele.NPorFace * A(r.Pele.Bitola);
            if (peleTor.N > 0 && (peleTem < faceH - 1e-9 || r.Pele.NPorFace < Math.Max(nEspTor, 1)))
            {
                r.Pele = (Math.Max(peleTor.N, r.Pele.NPorFace), Math.Max(peleTor.P, r.Pele.Bitola));
                peleTem = r.Pele.NPorFace * A(r.Pele.Bitola);
                m10.Linhas.Add($"Faces laterais: {r.Pele.NPorFace} ø{N(r.Pele.Bitola, "0.#")} por face = {N(peleTem)} cm² ≥ {N(faceH)} cm² (barras a até 35 cm, 18.3.4; entram como pele).");
            }
            r.Verificacoes.Add(K("K18", "Torção", "Longitudinal das faces laterais (por face)", $"{N(peleTem)} cm²", $"≥ {N(faceH)} cm²", peleTem < faceH - 1e-9, "NBR 6118, 17.5.1.6 e 18.3.4"));
            // ligação e detalhe: sempre para o engenheiro conferir
            r.Verificacoes.Add(K("K19", "Torção", "Ligação no apoio resiste à torção (pino, chumbador, consolo)", $"Td = {N(r.TdMax, "0.00")} kN·m", "dimensionar a ligação",
                true, "NBR 9062, 7", SituacaoVerificacao.Conferir, "A torção de equilíbrio precisa de vínculo no apoio: confira a ligação e a estabilidade na montagem."));
            r.Verificacoes.Add(K("K20", "Torção", "Estribos fechados com ganchos a 45° (135°) e uma barra em cada canto", "detalhe da armação", "18.3.4",
                true, "NBR 6118, 18.3.4", SituacaoVerificacao.Conferir, "Confira o gancho dos estribos no desenho (o template ainda não troca o gancho sozinho)."));
            m10.Linhas.Add($"No meio do Md máximo a torção vale {N(tdMeio / 100, "0.00")} kN·m. A ligação no apoio deve resistir a Td = {N(r.TdMax, "0.00")} kN·m (NBR 9062).");
            r.Memoria.Add(m10);
        }

        // ---------------- 11. ligação viga–capa: cisalhamento na interface (NBR 9062 6.3, D51 parte 4) ----------------
        // Pedido do usuário (25/11/2026): "pode calcular pelo cisalhamento na interface"; cargas do 2º estágio = CP + SC.
        if (capa > 0)
        {
            var m11 = new PassoMemoria { Titulo = "11. Ligação viga–capa: cisalhamento na interface (NBR 9062, 6.3.3 a 6.3.5)" };
            // Md do 2º estágio (γg·CP + γq·SC): da análise (casos CP e SC do modelo que dá o maior) ou da biapoiada pelas cargas
            double md2 = 0, xMd2 = (xa + xb) / 2;
            if (analise != null)
                foreach (var mod in analise.Modelos)
                    for (int i = 0; i < mod.Casos[CasoViga.CP].Count; i++)
                    {
                        double m = k.GamaG * mod.Casos[CasoViga.CP][i].M + k.GamaQ * mod.Casos[CasoViga.SC][i].M;
                        if (m > md2) { md2 = m; xMd2 = mod.Casos[CasoViga.CP][i].X; }
                    }
            else
            {
                var e2g = new EstaticaViga(L, xa, xb, (cargas.G + nAba * cargas.GAba) / 100, pg);
                foreach (double x in e2g.Pontos()) { double m = (k.GamaG * e2g.M(x) + k.GamaQ * eq.M(x)) / 100; if (m > md2) { md2 = m; xMd2 = x; } }
            }
            double dCapa = (r.Inferior?.D ?? h - cobF - phiTcm - 1) + capa, z = 0.9 * dCapa;
            double fmd = md2 * 100 / z;                                                     // kN: compressão na capa no Md máximo
            double av = Math.Max(1, Math.Min(xMd2 - xa, xb - xMd2));                       // do momento nulo ao máximo (o lado mais curto)
            double bInt = deGerador ? bTopo : b;
            r.TauSd = fmd / (av * bInt);                                                    // kN/cm²
            double fckMin = Math.Min(fck, cargas.FckCapa > 0 ? cargas.FckCapa : 25);
            double fctdInt = 0.7 * TabelasNbr.Fctm(fckMin) / 10 / k.GamaC;                 // kN/cm²
            (double Bs, double Bc) Beta(double rhoPct) =>
                rhoPct <= 0.2 ? (0, 0.3) : rhoPct >= 0.5 ? (0.9, 0.6) : (0.9 * (rhoPct - 0.2) / 0.3, 0.3 + 0.3 * (rhoPct - 0.2) / 0.3);
            // os estribos sobem na capa: os ramos do vão atravessam a interface (n ramos, D63, item 5)
            double phiI = r.EstBitola > 0 ? r.EstBitola : phiT0;
            int nI = r.RamosVao > 0 ? r.RamosVao : 2;
            double TauRd(double s) { double rho = nI * A(phiI) / (bInt * s) * 100; var (bs, bc) = Beta(rho); return bs * nI * A(phiI) * fyd / (bInt * s) + bc * fctdInt; }
            double sAtual = r.EspVao > 0 ? r.EspVao : espPadV;
            double sUsado = sAtual;
            while (TauRd(sUsado) < r.TauSd - 1e-12 && sUsado > 5 + 1e-9) sUsado -= 2.5;
            r.TauRd = TauRd(sUsado);
            r.AsInterface = nI * A(phiI) / sUsado * 100;
            double limite = 0.25 * fcd;
            m11.Linhas.Add($"Md do 2º estágio (γg·CP + γq·SC) = {N(md2, "0.0")} kN·m em x = {N(xMd2, "0")} cm; z = 0,9·d = 0,9·{N(dCapa, "0.0")} = {N(z, "0.0")} cm → " +
                           $"Fmd = Md/z = {N(fmd, "0.0")} kN (compressão na capa).");
            m11.Linhas.Add($"av = {N(av, "0")} cm (do momento nulo ao máximo); b = {N(bInt, "0.#")} cm → τsd = Fmd/(av·b) = {N(r.TauSd * 10, "0.000")} MPa.");
            m11.Linhas.Add($"Interface áspera (rugosidade ≥ 0,5 cm em 3 cm, 6.3.4); fctd do concreto mais fraco (C{N(fckMin, "0")}) = {N(fctdInt * 10, "0.000")} MPa; " +
                           $"estribos ø{N(phiI, "0.#")} c/{N(sUsado, "0.#")} atravessando ({nI} ramos, As/(b·s) = {N(nI * A(phiI) / (bInt * sUsado) * 100, "0.00")} %, βs e βc da Tabela 10) → " +
                           $"τRd = βs·As·fyd/(b·s) + βc·fctd = {N(r.TauRd * 10, "0.000")} MPa; limite 0,25·fcd = {N(limite * 10, "0.00")} MPa.");
            if (sUsado < sAtual - 1e-9)
            {
                m11.Linhas.Add($"Para atender a interface, o espaçamento dos estribos do vão passa de {N(sAtual, "0.#")} para {N(sUsado, "0.#")} cm.");
                r.EspVao = sUsado; if (r.EspPonta > sUsado) r.EspPonta = sUsado;
            }
            r.Verificacoes.Add(K("K33", "Capa", "Cisalhamento na interface viga–capa", $"τsd = {N(r.TauSd * 10, "0.000")} MPa", $"≤ τRd = {N(r.TauRd * 10, "0.000")} MPa",
                r.TauSd > r.TauRd + 1e-12, "NBR 9062, 6.3.3", dica: "Reduza o espaçamento dos estribos que sobem na capa ou acrescente barras de ligação."));
            r.Verificacoes.Add(K("K34", "Capa", "Limite da tensão na interface", $"τsd = {N(r.TauSd * 10, "0.000")} MPa", $"< 0,25·fcd = {N(limite * 10, "0.00")} MPa",
                r.TauSd >= limite, "NBR 9062, 6.3.3", dica: "Aumente a largura da interface ou a altura da viga."));
            r.Verificacoes.Add(K("K35", "Capa", "Superfície da interface intencionalmente áspera (≥ 0,5 cm em 3 cm), limpa e saturada", "nota no desenho", "6.3.4 e 6.3.5 e)",
                true, "NBR 9062, 6.3.4", SituacaoVerificacao.Conferir, "Os coeficientes βs e βc da Tabela 10 valem para a superfície áspera: confirme a nota na prancha."));
            r.Memoria.Add(m11);
        }
        // ressalto: só fôrma e apoio de alvenaria (decisão do usuário, 25/11/2026) — a alvenaria entra no CP da viga
        if (ress.Existe)
            r.Memoria.Add(new PassoMemoria
            {
                Titulo = "12. Ressalto",
                Linhas =
                {
                    $"Ressalto de {N(ress.Largura, "0.#")} × {N(ress.Altura, "0.#")} cm: só fôrma e apoio de alvenaria (decisão do usuário); a carga da alvenaria entra no CP da viga " +
                    "(tabela CARGA DA VIGA) e a armadura do ressalto é a construtiva do template.",
                },
            });

        Solicitacoes(r, cargas, k);
        if (rp != null)
        {
            r.Memoria.AddRange(rp.Memoria);
            r.Verificacoes.AddRange(rp.Verificacoes);
            foreach (var a in rp.Avisos) if (!r.Avisos.Contains(a)) r.Avisos.Add(a);
        }

        // ---------------- proposta nos valores do template ----------------
        r.Proposta = Aplicar(v, r, padrao);
        return r;
    }

    /// <summary>
    /// Escreve em cada verificação a solicitação que ela considerou (carga, força, cortante, momento, torção), para o relatório e a
    /// memória mostrarem de onde saiu o número (pedido do usuário, 26/11/2026). As regras de detalhe ficam sem solicitação.
    /// </summary>
    private static void Solicitacoes(ResultadoCalculoViga r, CargasViga cargas, CoeficientesViga k)
    {
        double vdMax = Math.Max(r.VdE, r.VdD), meio = r.L / 2;
        string md = $"Md = {N(r.MdMax, "0.0")} kN·m (x = {N(r.XMdMax, "0")} cm)";
        string vd = Math.Abs(r.VdE - r.VdD) < 0.05 ? $"Vd = {N(vdMax, "0.0")} kN" : $"Vd = {N(r.VdE, "0.0")} kN (esq.) e {N(r.VdD, "0.0")} kN (dir.)";
        string td = r.TdMax > 0 ? $"Td = {N(r.TdMax, "0.00")} kN·m" : "";
        string servico = $"g = {N(r.G1 + r.GCapa + cargas.G + cargas.GAba)} kN/m (peso próprio {N(r.G1 + r.GCapa)} + permanentes {N(cargas.G + cargas.GAba)}); q = {N(cargas.Q + cargas.QAba)} kN/m" +
                         (cargas.Concentradas.Count > 0 ? $"; {cargas.Concentradas.Count} carga(s) concentrada(s): G = {N(cargas.Concentradas.Sum(c => c.G), "0.0")} kN, Q = {N(cargas.Concentradas.Sum(c => c.Q), "0.0")} kN" : "");
        string Junta(params string[] p) => string.Join("; ", p.Where(x => !string.IsNullOrEmpty(x)));
        foreach (var x in r.Verificacoes)
        {
            bool esq = x.Descricao.Contains("esquerd") || x.Grupo.EndsWith(" E"), dir = x.Descricao.Contains("direit") || x.Grupo.EndsWith(" D");
            double vdLado = esq ? r.VdE : dir ? r.VdD : vdMax;
            string doLado = esq ? " (esq.)" : dir ? " (dir.)" : "";
            switch (x.Codigo)
            {
                case "K1": case "K2": case "K3": x.Solicitacao = md; break;
                case "K4": x.Solicitacao = $"peso próprio g1 = {N(r.G1)} kN/m (içamento, γ = {N(k.GamaG)})"; break;
                case "K5": case "K7": x.Solicitacao = vd; break;
                case "K47": x.Solicitacao = $"Vd = {N(Math.Max(r.VdTransE, r.VdTransD), "0.0")} kN (PP + capa fresca + laje)"; break;
                case "K6": x.Solicitacao = Junta(vd, td); break;
                case "K8": x.Solicitacao = $"Vd = {N(vdLado, "0.0")} kN{doLado}"; break;
                case "K9": case "K10": case "K11": case "K27": case "K28": case "K29": case "K42": case "K43": case "K44": case "K45": case "K46":
                    x.Solicitacao = $"Fd = Vd = {N(vdLado, "0.0")} kN{doLado}"; break;
                case "K12": x.Solicitacao = servico + $" — quase permanente (ψ2 = {N(k.Psi2)})"; break;
                case "K13": x.Solicitacao = servico + $" — frequente (ψ1 = {N(k.Psi1)})"; break;
                case "K14": case "K15": case "K16": case "K17": case "K18": case "K19": x.Solicitacao = Junta(vd, td); break;
                case "K21": x.Solicitacao = Junta(md, td); break;
                case "K22": case "K23":
                {
                    var pts = r.DiagramaNegativo.Where(p => esq ? p.X <= meio : !dir || p.X >= meio).ToList();
                    if (pts.Count > 0) x.Solicitacao = $"Md− = {N(pts.Min(p => p.Md), "0.0")} kN·m{doLado}";
                    break;
                }
                case "K24": case "K25": case "K26":
                    x.Solicitacao = $"Fd = {N(r.FdAba, "0.0")} kN/m por lado (carga na aba: g = {N(cargas.GAba)} kN/m, q = {N(cargas.QAba)} kN/m)"; break;
                case "K30": case "K31": case "K32": x.Solicitacao = $"Fd = {N(r.FdConsolo, "0.0")} kN (reação no consolo)"; break;
                case "K33": case "K34": x.Solicitacao = vd; break;
            }
        }
    }

    /// <summary>Peso da laje (kN/m) que chega à viga antes da solidarização (no eixo ou nas abas, todos os lados).</summary>
    private static double nAbaLaje(CargasViga c, AbaViga aba) => Math.Max(0, c.GLaje);

    /// <summary>
    /// Flexão oblíqua (D57): ELU da seção poligonal com a armadura proposta pela integração biaxial (linha neutra inclinada, parábola-
    /// retângulo, NBR 6118 17.2 e 8.2.10.1; <see cref="Pilar.Calculo.FlexoCompressaoObliqua"/>, N = 0): o Md vertical do vão e o Md lateral
    /// das cargas horizontais (biapoiada no vão de cálculo). Aproveitamento = |Md|/|MRd| na direção do momento atuante (o pior dos dois
    /// sentidos da carga lateral).
    /// </summary>
    private static void FlexaoObliquaViga(ResultadoCalculoViga r, CargasViga cargas, CoeficientesViga k, ConcretoArmadoSecao ca, double fck, string acoL,
        double cobF, double cobT, double cobL, double phiT, List<LinhaLongViga> padrao, bool protendida)
    {
        var m = new PassoMemoria { Titulo = "3b. Flexão oblíqua — linha neutra inclinada (NBR 6118, 17.2; D57)" };
        if (protendida || r.Inferior == null)
        {
            r.Avisos.Add(protendida ? "Flexão oblíqua: não implementada para a viga protendida (D57) — conferir à parte." : "Flexão oblíqua: sem armadura inferior proposta, não verificada.");
            return;
        }
        var s = ca.Secao;
        var sa = new Pilar.Calculo.SecaoArmada { Concreto = s.Contorno, FckMPa = fck, FykMPa = Normas.Verificacao.TabelasNbr.Fyk(acoL), GamaC = k.GamaC, GamaS = k.GamaS };
        void Fila(double z, int n, double phi, bool topo)
        {
            if (n <= 0) return;
            var c = s.Contorno.CortesHorizontais(z);
            if (c.Count < 2) return;
            double y0 = c[0] + cobL + phiT + phi / 20, y1 = c[c.Count - 1] - cobL - phiT - phi / 20;
            for (int i = 0; i < n; i++) sa.Barras.Add((n == 1 ? (y0 + y1) / 2 : y0 + (y1 - y0) * i / (n - 1), z, phi));
        }
        double pc = r.Inferior.Bitola / 10, z1 = cobF + phiT + pc / 2;
        Fila(z1, r.Inferior.N1, r.Inferior.Bitola, false);
        Fila(z1 + pc + Math.Max(2, pc), r.Inferior.N2, r.Inferior.Bitola, false);
        Fila(s.H - cobT - phiT - r.Superior.Bitola / 20, r.Superior.N, r.Superior.Bitola, true);
        double vao = r.Vao, mdLat = (k.GamaG * cargas.LateralG + k.GamaQ * cargas.LateralQ) / 100 * vao * vao / 8;   // kN·cm
        double myd = r.MdMax * 100;
        var curva = Pilar.Calculo.FlexoCompressaoObliqua.Curva(sa, 0);
        double ap = Math.Max(Pilar.Calculo.FlexoCompressaoObliqua.Aproveitamento(curva, 0, myd, mdLat), Pilar.Calculo.FlexoCompressaoObliqua.Aproveitamento(curva, 0, myd, -mdLat));
        double th = 0.5 * Math.Atan2(-2 * s.Iyz, s.Inercia - s.Iz) * 180 / Math.PI;
        m.Linhas.Add($"Seção {s.Descricao}: Iy = {N(s.Inercia, "0")} cm⁴, Iz = {N(s.Iz, "0")} cm⁴, Iyz = {N(s.Iyz, "0")} cm⁴ → eixos principais a {N(th, "0.0")}° da horizontal" +
                     (s.Assimetrica ? " (seção assimétrica: a linha neutra inclina mesmo com a carga vertical)." : "."));
        m.Linhas.Add($"Md vertical = {N(r.MdMax, "0.0")} kN·m; Md lateral = (γg·{N(cargas.LateralG, "0.00")} + γq·{N(cargas.LateralQ, "0.00")}) kN/m · ℓ²/8 = {N(mdLat / 100, "0.0")} kN·m (vão ℓ = {N(vao, "0")} cm).");
        m.Linhas.Add($"Integração biaxial do polígono com {sa.Barras.Count} barras (parábola-retângulo, 0,85·fcd; aço elastoplástico), girando a linha neutra: |Md|/|MRd| = {N(ap, "0.00")} na direção do momento atuante.");
        r.Memoria.Add(m);
        r.AproveitamentoObliqua = ap;
        r.Verificacoes.Add(K("K36", "Flexão", "Flexão oblíqua no ELU (linha neutra inclinada, integração biaxial do polígono)", $"|Md|/|MRd| = {N(ap, "0.00")}", "≤ 1",
            ap > 1 + 1e-9, "NBR 6118, 17.2", dica: "Aumente a armadura inferior ou trave a viga lateralmente."));
    }

    /// <summary>α do momento de fissuração (NBR 6118, 17.3.1): 1,2 nas seções T ou duplo T, 1,3 nas I ou T invertido, 1,5 nas retangulares.</summary>
    public static double FatorMr(SecaoViga s) => s == null ? 1.5 : s.Familia switch
    {
        FamiliaSecaoViga.T or FamiliaSecaoViga.TercaT => 1.2,
        FamiliaSecaoViga.I or FamiliaSecaoViga.TInvertido => 1.3,
        FamiliaSecaoViga.Retangular or FamiliaSecaoViga.Trapezoidal => 1.5,
        _ => 1.2,
    };

    /// <summary>Copia os valores e troca a armadura pela proposta (longitudinais, estribos, zonas, contraflecha, Vd/VRd2 das verificações).</summary>
    public static ValoresTemplate Aplicar(ValoresTemplate v, ResultadoCalculoViga r, List<LinhaLongViga> padrao)
    {
        var p = new ValoresTemplate();
        foreach (var kv in v.Todos) p[kv.Key] = kv.Value;
        var linhas = new List<string[]>();
        var infPad = v.Tabela("Longitudinais").FirstOrDefault(l => ValoresTemplate.Celula(l, 0).Equals(TemplateVigaPreMoldada.FInferior, StringComparison.OrdinalIgnoreCase));
        string dobE = infPad != null ? ValoresTemplate.Celula(infPad, 4) : "0", dobD = infPad != null ? ValoresTemplate.Celula(infPad, 5) : "0";
        if (r.Inferior != null)
        {
            linhas.Add(new[] { TemplateVigaPreMoldada.FInferior, r.Inferior.N1.ToString(), Fmt.N(r.Inferior.Bitola), "1", dobE, dobD, "", "" });
            if (r.Inferior.N2 > 0) linhas.Add(new[] { TemplateVigaPreMoldada.FInferior, r.Inferior.N2.ToString(), Fmt.N(r.Inferior.Bitola), "2", dobE, dobD, "", "" });
        }
        else linhas.AddRange(v.Tabela("Longitudinais").Where(l => ValoresTemplate.Celula(l, 0).Equals(TemplateVigaPreMoldada.FInferior, StringComparison.OrdinalIgnoreCase)));
        bool supTrocada = false;
        foreach (var l in v.Tabela("Longitudinais"))
        {
            string f = ValoresTemplate.Celula(l, 0);
            if (f.Equals(TemplateVigaPreMoldada.FInferior, StringComparison.OrdinalIgnoreCase) || f.Equals(TemplateVigaPreMoldada.FPele, StringComparison.OrdinalIgnoreCase)) continue;
            // com a análise, as negativas são as calculadas (as do template saem)
            if (r.ModelosAnalise != null && f.Equals(TemplateVigaPreMoldada.FNegativa, StringComparison.OrdinalIgnoreCase)) continue;
            if (f.Equals(TemplateVigaPreMoldada.FSuperior, StringComparison.OrdinalIgnoreCase) && r.Superior.N > 0 && !supTrocada)
            {
                double asPad = ValoresTemplate.NumeroCelula(l, 1) * A(ValoresTemplate.NumeroCelula(l, 2));
                if (r.Superior.N * A(r.Superior.Bitola) > asPad + 1e-9)
                {
                    var nl = (string[])l.Clone();
                    if (nl.Length < 8) Array.Resize(ref nl, 8);
                    nl[1] = r.Superior.N.ToString(); nl[2] = Fmt.N(r.Superior.Bitola);
                    if (nl.Length > 8) nl[8] = "1";   // a proposta é de barras soltas (D63, item 4)
                    linhas.Add(nl.Select(c => c ?? "").ToArray());
                    supTrocada = true;
                    continue;
                }
            }
            linhas.Add(l);
        }
        foreach (var ng in r.Negativas)
            linhas.Add(new[] { TemplateVigaPreMoldada.FNegativa, ng.N.ToString(), Fmt.N(ng.Bitola), ng.Camada.ToString(), "0", "0", Fmt.N(ng.Ini), Fmt.N(ng.Fim) });
        if (r.Pele.NPorFace > 0) linhas.Add(new[] { TemplateVigaPreMoldada.FPele, r.Pele.NPorFace.ToString(), Fmt.N(r.Pele.Bitola), "1", "0", "0", "", "" });
        p["Longitudinais"] = ValoresTemplate.JuntarTabela(linhas);
        if (r.EstBitola > 0)
        {
            p["EstBitola"] = Fmt.N(r.EstBitola);
            p["EstEspPonta"] = Fmt.N(r.EspPonta);
            p["EstEspVao"] = Fmt.N(r.EspVao);
            p["EstZonaPonta"] = Fmt.N(r.ZonaPonta);
        }
        if (r.AbaEstBitola > 0) { p["AbaEstBitola"] = Fmt.N(r.AbaEstBitola); p["AbaEstEsp"] = Fmt.N(r.AbaEstEsp); }
        if (r.ConsoloSuspQtd > 0) p["ConsoloSuspQtd"] = r.ConsoloSuspQtd.ToString();
        if (r.DenteE != null) p["ExtE"] = r.DenteE;
        if (r.DenteD != null) p["ExtD"] = r.DenteD;
        if (r.Contraflecha > 0) p["Contraflecha"] = Fmt.N(r.Contraflecha);
        p[ChaveVdVRd2] = Fmt.N(r.VdSobreVRd2, "0.####");
        p[ChaveVdE] = Fmt.N(r.VdE, "0.##");
        p[ChaveVdD] = Fmt.N(r.VdD, "0.##");
        return p;
    }

    /// <summary>Valor oculto do template: Vd/VRd2 do cálculo (as verificações V6/V7 deixam de ser "Conferir").</summary>
    public const string ChaveVdVRd2 = "CalcVdVRd2";
    /// <summary>Valores ocultos: Vd (kN) junto a cada apoio — o Fd das regras do dente (D7).</summary>
    public const string ChaveVdE = "CalcVdE", ChaveVdD = "CalcVdD";

    /// <summary>Armadura passiva do padrão do template para a 1ª passada da protensão: inferior (CG da 1ª camada) e superior + construtiva.</summary>
    private static PassivaProtensao PassivaDoPadrao(List<LinhaLongViga> padrao, double b, double h, double cobF, double cobT, double phiT)
    {
        var inf = padrao.Where(l => l.Inferior).ToList();
        var sup = padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior || l.Funcao == TemplateVigaPreMoldada.FConstrutiva).ToList();
        double phiI = inf.Select(l => l.Bitola).DefaultIfEmpty(12.5).Max(), phiS = sup.Select(l => l.Bitola).DefaultIfEmpty(10).Max();
        return new PassivaProtensao
        {
            // CG da 1ª camada nas posições reais (D63, item 4: bitolas compostas e feixes); a largura não muda o y
            As = inf.Sum(l => l.Quantidade * A(l.Bitola)), YAs = TemplateVigaPreMoldada.CgInferior(padrao, h, cobF, cobT, 0, phiT) ?? cobF + phiT / 10 + phiI / 20,
            AsSup = sup.Sum(l => l.Quantidade * A(l.Bitola)), CsSup = cobT + phiT / 10 + phiS / 20, BitolaMm = phiI,
        };
    }

    private static ResultadoVerificacao K(string cod, string grupo, string desc, string valor, string limite, bool falha, string refer,
        SituacaoVerificacao seFalha = SituacaoVerificacao.NaoAtende, string dica = "") => new ResultadoVerificacao
    {
        Codigo = cod, Grupo = "Cálculo — " + grupo, Descricao = desc, Valor = valor, Limite = limite, Referencia = refer,
        Situacao = falha ? seFalha : SituacaoVerificacao.Ok, Dica = falha ? dica : "",
    };
}

/// <summary>Flexão simples de seção retangular no ELU (NBR 6118, 17.2.2: diagrama retangular; armadura dupla além de x/d limite).</summary>
public sealed class Flexao
{
    public double Fck { get; }
    public double Fcd { get; }   // kN/cm²
    public double Fyd { get; }   // kN/cm²
    public double Lambda { get; }
    public double AlfaC { get; }
    public double XdLim { get; }

    public Flexao(double fck, double fcd, double fyd)
    {
        Fck = fck; Fcd = fcd; Fyd = fyd;
        Lambda = fck <= 50 ? 0.8 : 0.8 - (fck - 50) / 400;
        AlfaC = fck <= 50 ? 0.85 : 0.85 * (1 - (fck - 50) / 200);
        XdLim = fck <= 50 ? 0.45 : 0.35;
    }

    /// <summary>Armadura para o momento <paramref name="md"/> (kN·cm): As tracionada, As' comprimida (cm²) e a linha neutra.</summary>
    public (double As, double AsCompr, double X, double XsobreD) Armadura(double md, double b, double d, double dLinha)
    {
        if (md <= 0 || d <= 0) return (0, 0, 0, 0);
        double xl = XdLim * d;
        double mlim = AlfaC * Fcd * b * Lambda * xl * (d - Lambda * xl / 2);
        if (md <= mlim)
        {
            double x = d / Lambda * (1 - Math.Sqrt(Math.Max(0, 1 - 2 * md / (AlfaC * Fcd * b * d * d))));
            return (md / (Fyd * (d - Lambda * x / 2)), 0, x, x / d);
        }
        double asl = (md - mlim) / (Fyd * Math.Max(1, d - dLinha));
        return (mlim / (Fyd * (d - Lambda * xl / 2)) + asl, asl, xl, XdLim);
    }
}
