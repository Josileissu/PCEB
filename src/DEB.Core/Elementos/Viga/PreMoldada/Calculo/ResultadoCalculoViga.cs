using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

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
    /// <summary>Com capa (D73, item 7): a negativa da ligação proposta na capa em cada ponta — área (cm², a da K22) e d (cm, do fundo da peça).</summary>
    public List<(string Lado, double AsNec, double D)> NegativasNaCapa { get; } = new List<(string, double, double)>();
    /// <summary>A negativa da capa em barras (D79, K53): n ϕ, o comprimento mínimo dentro da viga, da ponta (cm), e o avanço além da
    /// ponta para o traspasse sobre o apoio (ℓ0t, cm; 0 = contínua ou luva).</summary>
    public List<(string Lado, int N, double Phi, double Comprimento, double Avanco)> NegativasNaCapaBarras { get; } = new List<(string, int, double, double, double)>();
    /// <summary>αR que a negativa proposta na capa dá em cada ponta, com a tipologia da ligação (D76, K52).</summary>
    public List<(string Lado, double AlfaR)> AlfaRLigacao { get; } = new List<(string, double)>();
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
    /// <summary>D86: viga com 2º estágio com a superior no topo da peça. Interno: a regressão lista as propriedades públicas.</summary>
    internal bool SuperiorNaPecaProposta { get; set; }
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
    /// <summary>
    /// Espaçamento próprio do estribo da nervura proposto pela interface viga–capa (cm; 0 = o digitado atende ou não há; D70, 03/12/2026).
    /// Interno: fora das referências de regressão.
    /// </summary>
    internal double EspNervuraProposta { get; set; }

    /// <summary>
    /// O contexto do cálculo (materiais, seções, estáticas e as contas intermediárias dos passos), guardado para o campo de tensões da D74
    /// (<see cref="CamposTensoesViga"/>) refazer as contas em cada seção com as MESMAS funções dos passos. Interno: fora das referências.
    /// </summary>
    internal ContextoCalculoViga Contexto { get; set; }
    /// <summary>Modelo de bielas e tirantes de cada dente Gerber (passo 7, fase final), para o campo de tensões (D74). Interno.</summary>
    internal List<BielasDenteCalculado> BielasDentes { get; } = new List<BielasDenteCalculado>();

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
        if (Superior.N > 0 && (Capa <= 0 || SuperiorNaPecaProposta)) l.Add($"Superior: {Superior.N} ø{Nm(Superior.Bitola)}");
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
