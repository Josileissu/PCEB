using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Estribos;
using DEB.Core.Modelo;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Motor;
using DEB.Core.Documentacao;
using DEB.Core.Geometria.Secao;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>Uma linha da lista de longitudinais da viga (cm a partir da ponta esquerda).</summary>
public sealed class LinhaLongViga
{
    public int Linha { get; set; }
    public string Funcao { get; set; } = "";
    /// <summary>Barras (pele: barras por face).</summary>
    public int Quantidade { get; set; }
    public double Bitola { get; set; }
    /// <summary>1 = junto da face; 2 = segunda camada.</summary>
    public int Camada { get; set; } = 1;
    public double DobraE { get; set; }
    public double DobraD { get; set; }
    public double Ini { get; set; }
    public double Fim { get; set; }
    /// <summary>
    /// Pele em viga com dente: centros das barras medidos do topo da seção (cm), fixados na seção cheia. Null = distribuídas na
    /// altura da seção desenhada. A linha da tabela se divide quando parte das barras passa abaixo do fundo do dente
    /// (<see cref="TemplateVigaPreMoldada.SepararPeloRecorte"/>).
    /// </summary>
    public List<double> DoTopo { get; set; }
    /// <summary>Sufixo do nome da barra quando a linha da tabela se divide (a, b…); vazio na linha inteira.</summary>
    public string Sufixo { get; set; } = "";
    /// <summary>Barras por feixe (1, 2 ou 3; D63, item 4): cada feixe ocupa uma posição da fila, com as barras encostadas.</summary>
    public int Feixe { get; set; } = 1;
    public string Nome => "long" + Linha + Sufixo;
    public bool Inferior => Funcao == TemplateVigaPreMoldada.FInferior;
    public bool Pele => Funcao == TemplateVigaPreMoldada.FPele;
    /// <summary>Posições que a linha ocupa na fila: um por feixe (a sobra de barras vira um feixe a mais).</summary>
    public int Posicoes => (Quantidade + Math.Max(1, Feixe) - 1) / Math.Max(1, Feixe);
    /// <summary>Diâmetro equivalente do feixe, φn = φ·√n (NBR 6118, 9.4.3), mm: entra no espaçamento livre (18.3.2.2).</summary>
    public double DiametroEquivalente => Bitola * Math.Sqrt(Math.Max(1, Feixe));
}

/// <summary>Zona de estribos ao longo da viga (cm a partir da ponta esquerda).</summary>
public sealed class ZonaEstriboViga
{
    public string Nome { get; set; } = "";
    public double X1 { get; set; }
    public double X2 { get; set; }
    public double Esp { get; set; }
    /// <summary>Posições dos estribos (eixo), da regra de faixas do plugin (a mesma que a faixa usa para contar).</summary>
    public List<double> Posicoes { get; set; } = new List<double>();
    /// <summary>Quantidade fixa (reforço de abertura): a faixa é contada (<c>FaixaContada</c>); 0 = pelo espaçamento.</summary>
    public int Contada { get; set; }
    /// <summary>
    /// Fim da faixa no desenho (null = <see cref="X2"/>): um espaçamento antes de X2 quando o último estribo repetiria o primeiro da
    /// zona seguinte (D30, <see cref="KitDesenho.FimSemRepetir"/>).
    /// </summary>
    public double? FimFaixa { get; set; }
    /// <summary>Ramos dos estribos da zona (2, 4 ou 6; D63, item 5): estribos iguais sobrepostos, ramos/2 por posição.</summary>
    public int Ramos { get; set; } = 2;
    /// <summary>Barra dos estribos da zona: "estribo" (os ramos do vão) ou "estribo_4r"… (<see cref="TemplateVigaPreMoldada.NomeBarraEstribo"/>).</summary>
    public string Barra { get; set; } = "estribo";
    /// <summary>Estribos por posição (ramos/2): a faixa conta "2x21 N1".</summary>
    public int PorPosicao => TemplateVigaPreMoldada.EstribosPorPosicao(Ramos);

    /// <summary>Posições pela regra de faixas, sem repetir o estribo na divisa com a zona seguinte (quando não é a última).</summary>
    public void Posicionar(bool ultima, ConfiguracaoArmadura cfg)
    {
        double fim = KitDesenho.FimSemRepetir(X1, X2, Esp, ultima, cfg);
        FimFaixa = fim;
        int n = KitDesenho.EstribosNaZona(X2 - X1, Esp, ultima, cfg);
        Posicoes = CalculoFaixa.Posicoes(fim - X1, n, Esp, cfg.EspacamentoInicialFaixa).Select(s => X1 + s).ToList();
    }
}

/// <summary>
/// Etapa 2 da viga (2026-11-08): armaduras passivas no padrão das pranchas 316-6208/6219 e GRU 702 — ARMADURAS EM ELEVAÇÃO com
/// a forma em linha fina e os estribos dentro, as longitudinais DESENHADAS FORA da forma (uma por linha, acima as superiores
/// e a pele, abaixo as inferiores) com o rótulo da função, faixas de estribos por zona cotadas embaixo da forma, SEÇÃO X-X -
/// ARMADURA ao lado de cada seção de forma (barras em ponto e uma indicação por linha) e a forma do estribo ao lado da seção
/// do vão. A armadura do dente (estribos Gerber, suspensão, grampo, costura, tirante) é a etapa 3.
/// </summary>
public sealed partial class TemplateVigaPreMoldada
{
    /// <summary>Negativa (D51, 25/11/2026): armadura de cima nas pontas, calculada pelo momento negativo da ligação semirrígida;
    /// não soma com a superior (decisão do usuário). Na seção, as superiores vão nos cantos e as negativas entre elas.</summary>
    public const string FInferior = "Inferior", FSuperior = "Superior", FPele = "Pele", FConstrutiva = "Construtiva", FNegativa = "Negativa";
    public static readonly string[] FuncoesLong = { FInferior, FSuperior, FPele, FConstrutiva, FNegativa };
    public const string EstFechado = "Fechado", EstAberto = "Aberto (U) com saliência para a capa";

    /// <summary>
    /// Estribo duplo (D72, pedido do engenheiro de 03/12/2026): um U (uma barra só) cujas duas pernas dobram a 90° no topo e retornam na
    /// horizontal por cima até a face do outro lado (a largura inteira do estribo, como o fundo), uma sobre a outra, com gancho a 45° na
    /// ponta de cada retorno, junto à perna do outro lado, por dentro (decisões do engenheiro de 03/12/2026). É o fechamento para a nervura
    /// estreita do 2º estágio (sem aviso).
    /// </summary>
    public const string EstDuplo = "Duplo (retorno)";

    /// <summary>O estribo da peça é o duplo (D72): vale com ou sem a nervura estreita.</summary>
    public static bool EstriboDaPecaDuplo(ValoresTemplate v) => v["EstTipo"] == EstDuplo;

    /// <summary>
    /// Gancho do estribo da peça, fechado e duplo (decisão do engenheiro de 03/12/2026, D72): a 45° — dobra de 135° com a ponta para dentro
    /// do núcleo —, como pede a NBR 6118:2014, 18.3.4, para o estribo de torção ("fechados em todo o seu contorno ... e com as extremidades
    /// adequadamente ancoradas por meio de ganchos em ângulo de 45°"). Ponta reta pela configuração (<see cref="Normas.RegrasDobramento.PontaReta"/>:
    /// 9.4.6.1 a, 5φt e no mínimo 5 cm). O mesmo gancho do estribo do pilar (D30) e do 3D (ganchos de 135°).
    /// </summary>
    public const FormatoSegmento GanchoEstriboPeca = FormatoSegmento.Gancho45;

    /// <summary>
    /// D72: o estribo duplo conta como FECHADO na torção? Ponto único para trocar a decisão. NBR 6118:2014, 18.3.4: "os estribos para
    /// torção devem ser fechados em todo o seu contorno, envolvendo as barras das armaduras longitudinais de tração, e com as extremidades
    /// adequadamente ancoradas por meio de ganchos em ângulo de 45°". O duplo fecha o contorno (os dois retornos de topo vão de uma face à
    /// outra, um sobre o outro) e tem as duas pontas ancoradas por ganchos a 45° (<see cref="GanchoEstriboPeca"/>, decisão do engenheiro de
    /// 03/12/2026) — atende ao 18.3.4 como o fechado.
    /// </summary>
    public const bool DuploResisteTorcao = true;

    /// <summary>
    /// O estribo da peça NÃO entra na torção (cálculo): o aberto (U) e, se a decisão <see cref="DuploResisteTorcao"/> mudar, o duplo. No
    /// cortante o duplo vale como o fechado (18.3.3.2: fechado por um ramo horizontal e ancorado na face oposta).
    /// </summary>
    public static bool EstriboDaPecaSemTorcao(ValoresTemplate v) =>
        EstriboDaPecaAberto(v) || (!DuploResisteTorcao && EstriboDaPecaDuplo(v));

    /// <summary>Nome do estribo da peça que não entra na torção, para a memória ("aberto (U)" ou "duplo (retorno)").</summary>
    public static string NomeEstriboSemTorcao(ValoresTemplate v) => EstriboDaPecaDuplo(v) ? "duplo (retorno)" : "aberto (U)";

    /// <summary>
    /// Comprimento (cm, medida externa) do gancho do estribo duplo (D72): o gancho a 45° do estribo da peça (<see cref="GanchoEstriboPeca"/>),
    /// pela configuração — ponta reta (9.4.6.1 a) + raio do pino + φ, o mesmo do fechado.
    /// </summary>
    public static double GanchoDuplo(ValoresTemplate v, ConfiguracaoArmadura cfg) =>
        cfg.Dobramento.ComprimentoGancho(GanchoEstriboPeca, v.Numero("EstBitola"), v["EstAco"], estribo: true);

    /// <summary>
    /// Vértices (medidas externas) do estribo duplo com o canto inferior esquerdo em (x, y), largura w e altura hh (D72): gancho do retorno
    /// de baixo, retorno de baixo (da perna direita até a face da perna esquerda, um φ abaixo do de cima, onde ele assenta), perna direita,
    /// fundo, perna esquerda, retorno de cima (até a face da perna direita) e o gancho dele. Os dois retornos têm a largura inteira w (como o
    /// fundo) e cada gancho sai a 45° do canto da perna do outro lado, para dentro (dobra de 135°), com o comprimento <paramref name="gancho"/>.
    /// Segmentos: 0 gancho, 1 retorno de baixo, 2 perna direita, 3 fundo, 4 perna esquerda, 5 retorno de cima, 6 gancho.
    /// </summary>
    public static List<(double X, double Y)> VerticesDuplo(double x, double y, double w, double hh, double phiCm, double gancho)
    {
        double yc = y + hh, yb = yc - phiCm, g = gancho * Math.Sqrt(0.5);
        return new List<(double X, double Y)>
        {
            (x + g, yb - g), (x, yb), (x + w, yb), (x + w, y), (x, y), (x, yc), (x + w, yc), (x + w - g, yc - g),
        };
    }

    /// <summary>
    /// O estribo da peça é aberto (U) no desenho, na relação, no 3D e no cálculo. Com a nervura estreita do 2º estágio (estribo próprio da
    /// nervura, <see cref="EstriboNervura"/>) o estribo da peça é SEMPRE fechado (D70, decisão do engenheiro de 04/12/2026: "Vamos com estribos
    /// fechados e depois fazemos um novo tipo de fechamento do estribo, como um retorno sobre o outro lado"): o "aberto (U)" pedido no parâmetro
    /// vira fechado, com aviso (<see cref="AvisoEstriboAbertoComNervura"/>). Sem nervura estreita, vale o parâmetro.
    /// </summary>
    public static bool EstriboDaPecaAberto(ValoresTemplate v) => v["EstTipo"] == EstAberto && EstriboNervura(v) == null;

    /// <summary>O parâmetro pede o estribo aberto (U), mas a nervura estreita obriga o fechado (D70, 04/12/2026).</summary>
    public static bool AbertoTrocadoPorFechado(ValoresTemplate v) => v["EstTipo"] == EstAberto && EstriboNervura(v) != null;

    /// <summary>Aviso do estribo aberto (U) trocado pelo fechado por causa da nervura estreita (D70, 04/12/2026).</summary>
    public const string AvisoEstriboAbertoComNervura =
        "Estribos: o parâmetro pede o estribo da peça aberto (U), mas a nervura do 2º estágio é estreita (tem estribo próprio) — o estribo da " +
        "peça fica FECHADO no topo da peça (desenho, relação e cálculo). Para fechar com retorno sobre o outro lado, escolha o tipo \"" + EstDuplo + "\" (D72).";
    private const string G7 = "07. Armadura longitudinal", G8 = "08. Estribos";
    /// <summary>Negativa da ligação na capa, executada na obra (D79): tracejada na elevação, fora da relação do aço.</summary>
    public const string ParNegCapa = "NegCapa";
    /// <summary>D84: Sim = o cálculo verifica a armadura longitudinal digitada (inferior, superior, pele) em vez de propor outra.</summary>
    public const string ParLongInformada = "LongInformada";

    /// <summary>A negativa da capa por ponta (D79), lida do parâmetro <see cref="ParNegCapa"/>; só com o 2º estágio.</summary>
    public static List<(bool Esq, int N, double Phi, double Comp, double Avanco)> LerNegativaCapa(ValoresTemplate v)
    {
        var r = new List<(bool, int, double, double, double)>();
        if (Capa(v) <= 0) return r;
        foreach (var l in v.Tabela(ParNegCapa))
        {
            string lado = ValoresTemplate.Celula(l, 0).Trim().ToUpperInvariant();
            int n = (int)Math.Round(ValoresTemplate.NumeroCelula(l, 1, 0));
            double phi = ValoresTemplate.NumeroCelula(l, 2), comp = ValoresTemplate.NumeroCelula(l, 3, 0), av = Math.Max(0, ValoresTemplate.NumeroCelula(l, 4, 0));
            if ((lado != "E" && lado != "D") || n < 1 || phi <= 0 || comp <= 0) continue;
            r.Add((lado == "E", n, phi, comp, av));
        }
        return r;
    }
    private static readonly string[] BitolasLongViga = { "8", "10", "12.5", "16", "20", "22", "25", "32" };

    private static IEnumerable<ParametroTemplate> ParametrosArmadura() => new[]
    {
        P(G7, "LongAco", "Aço", "CA-50", tipo: TipoParametro.Opcao, opcoes: new[] { "CA-50", "CA-60" }),
        P(G7, ParLongInformada, "Verificar com a armadura longitudinal informada", "Não", tipo: TipoParametro.SimNao,
          descricao: "Não = o cálculo propõe a inferior, a superior e a pele (as barras da lista são só o ponto de partida). Sim = o cálculo " +
                     "verifica as barras da lista como estão: o que não passa aparece como \"não atende\", e o desenho e a relação do aço " +
                     "saem com elas. Estribos e negativas continuam propostos pelo cálculo."),
        new ParametroTemplate
        {
            Grupo = G7, Nome = "Longitudinais", Rotulo = "Barras longitudinais", Tipo = TipoParametro.Tabela, NomeItem = "linha",
            Padrao = "Inferior|3|16|1|0|0||;Superior|2|10|1|0|0||;Pele|2|10|1|0|0||",
            Descricao = "Clique em … para a lista: função (inferior, superior, pele, construtiva, negativa), quantidade (pele: por face), bitola, " +
                        "camada (2 = segunda camada), dobras nas pontas (0 = reta), início/fim (cm da ponta esquerda; vazio = a viga toda; " +
                        "a inferior para antes dos dentes) e barras por feixe. Linhas da mesma face e camada dividem a fila, simétricas, " +
                        "as bitolas maiores nos cantos (ex.: 2 ø16 + 1 ø12.5 = 16, 12.5, 16).",
            Colunas =
            {
                new ColunaTabela { Nome = "Funcao", Rotulo = "Função", Tipo = TipoParametro.Opcao, Opcoes = FuncoesLong.ToList(), Padrao = FInferior, Largura = 100 },
                new ColunaTabela { Nome = "Qtd", Rotulo = "Quantidade", Tipo = TipoParametro.Numero, Padrao = "2", Largura = 75 },
                new ColunaTabela
                {
                    Nome = "Bitola", Rotulo = "Bitola (mm)", Tipo = TipoParametro.Opcao, Opcoes = BitolasLongViga.ToList(), Padrao = "12.5", Largura = 80,
                    Ajustar = (l, s) => KitDesenho.NormalizarBitola(s),
                },
                new ColunaTabela { Nome = "Camada", Rotulo = "Camada", Tipo = TipoParametro.Opcao, Opcoes = { "1", "2" }, Padrao = "1", Largura = 60 },
                new ColunaTabela { Nome = "DobraE", Rotulo = "Dobra esq. (cm)", Tipo = TipoParametro.Numero, Padrao = "0", Largura = 90 },
                new ColunaTabela { Nome = "DobraD", Rotulo = "Dobra dir. (cm)", Tipo = TipoParametro.Numero, Padrao = "0", Largura = 90 },
                new ColunaTabela { Nome = "Ini", Rotulo = "Início (cm)", Tipo = TipoParametro.Numero, Padrao = "", Largura = 75 },
                new ColunaTabela { Nome = "Fim", Rotulo = "Fim (cm)", Tipo = TipoParametro.Numero, Padrao = "", Largura = 70 },
                // D63, item 4: no fim da lista, para os valores antigos (sem a coluna) continuarem lidos com 1 barra por feixe
                new ColunaTabela { Nome = "Feixe", Rotulo = "Barras por feixe", Tipo = TipoParametro.Opcao, Opcoes = { "1", "2", "3" }, Padrao = "1", Largura = 80 },
            },
        },
        new ParametroTemplate
        {
            Grupo = G7, Nome = ParNegCapa, Rotulo = "Negativa na capa (obra)", Tipo = TipoParametro.Tabela, NomeItem = "ponta", Padrao = "",
            Descricao = "Só com o 2º estágio (D79): a armadura de continuidade da ligação, na capa, executada na obra — desenhada tracejada " +
                        "acima da peça, fora da relação do aço. Por ponta (E ou D): quantidade, bitola, comprimento dentro da viga a partir da " +
                        "ponta e o avanço além da ponta (traspasse sobre o apoio; 0 = contínua ou luva). O cálculo da janela preenche.",
            Colunas =
            {
                new ColunaTabela { Nome = "Lado", Rotulo = "Ponta", Tipo = TipoParametro.Opcao, Opcoes = { "E", "D" }, Padrao = "E", Largura = 60 },
                new ColunaTabela { Nome = "Qtd", Rotulo = "Quantidade", Tipo = TipoParametro.Numero, Padrao = "2", Largura = 75 },
                new ColunaTabela
                {
                    Nome = "Bitola", Rotulo = "Bitola (mm)", Tipo = TipoParametro.Opcao, Opcoes = BitolasLongViga.ToList(), Padrao = "12.5", Largura = 80,
                    Ajustar = (l, s) => KitDesenho.NormalizarBitola(s),
                },
                new ColunaTabela { Nome = "Comp", Rotulo = "Dentro da viga (cm)", Tipo = TipoParametro.Numero, Padrao = "200", Largura = 110 },
                new ColunaTabela { Nome = "Avanco", Rotulo = "Além da ponta (cm)", Tipo = TipoParametro.Numero, Padrao = "0", Largura = 110 },
            },
        },
        P(G7, "InfSoldada", "Inferior com barra transversal soldada nas pontas", "Sim", tipo: TipoParametro.SimNao,
          descricao: "NBR 9062 7.4/7.5: ancoragem da armadura inferior com barra transversal soldada (como nas pranchas 316 e 702)."),
        P(G7, "DiamAgregado", "Diâmetro máximo do agregado", "19", "mm", min: 4),
        P(G8, "EstAco", "Aço", "CA-50", tipo: TipoParametro.Opcao, opcoes: new[] { "CA-50", "CA-60" }),
        P(G8, "EstBitola", "Bitola", "6.3", "mm", TipoParametro.Bitola, 5, 16),
        P(G8, "EstTipo", "Tipo", EstFechado, tipo: TipoParametro.Opcao, opcoes: new[] { EstFechado, EstAberto, EstDuplo },
          descricao: "Fechado (ganchos a 45° num canto), aberto em U (saliência para a capa; com a nervura estreita do 2º estágio vira fechado, com " +
                     "aviso) ou duplo (D72): U com as duas pernas retornando por cima até a face do outro lado, uma sobre a outra, com gancho a 45° " +
                     "na ponta de cada retorno — conta como fechado no cortante e na torção."),
        P(G8, "EstSaliencia", "Saliência acima do topo (estribo aberto)", "15", "cm", min: 0),
        P(G8, "EstZonaPonta", "Zona das pontas: comprimento", "100", "cm", min: 0,
          descricao: "A partir da face do dente (ou da ponta reta), nas duas pontas. 0 = só o espaçamento do vão."),
        P(G8, "EstEspPonta", "Zona das pontas: espaçamento", "10", "cm", min: 2),
        P(G8, ParRamosPonta, "Zona das pontas: ramos", "2", tipo: TipoParametro.Opcao, opcoes: OpcoesRamos,
          descricao: "D63, item 5: 4 ramos = dois estribos fechados iguais sobrepostos no meio; 6 ramos = três, encadeados. Os ramos internos " +
                     "encostam nas barras inferiores da 1ª camada."),
        P(G8, "EstEspVao", "Vão: espaçamento", "15", "cm", min: 2),
        P(G8, ParRamosVao, "Vão: ramos", "2", tipo: TipoParametro.Opcao, opcoes: OpcoesRamos,
          descricao: "Ramos dos estribos do vão (2, 4 ou 6), como os das pontas."),
        P(G14, "SegEstagio", "Viga com segundo estágio de concretagem", "Não", tipo: TipoParametro.SimNao,
          descricao: "Pedido do usuário (2026-11-11): a capa (2º estágio) é concretada na obra. A seção vira \"b x h+capa\", os estribos sobem " +
                     "na capa e a peça leva um porta-estribo só para segurar os estribos; nota na prancha. A armadura superior é suprimida: vai no detalhe " +
                     "do capeamento da laje (decisão do usuário, 2026-11-11)."),
        P(G14, "SegEstagioCapa", "e,laje: espessura da capa (mesa; sem laje = altura do 2º estágio)", "10", "cm", min: 1,
          descricao: "D70: espessura da capa concretada sobre a laje (a mesa colaborante). Com h,laje = 0 é a altura do 2º estágio sobre a peça, como antes."),
        // D70 (pedido do engenheiro, 03/12/2026): seção do 2º estágio pelo croqui — nervura b,2ºestágio × h,laje sobre o topo da peça, entre as
        // pontas das lajes, e a mesa (capa) b1 + b,2ºestágio + b2 com a espessura e,laje acima da laje
        P(G14, ParHLaje, "h,laje: altura da laje (nervura do 2º estágio; 0 = sem laje sobre a peça)", "0", "cm", min: 0,
          descricao: "D70: altura da laje apoiada sobre a peça = altura da nervura concretada na obra entre as pontas das lajes. 0 = a capa " +
                     "assenta direto no topo da peça (seção de antes). O 2º estágio passa a ter h,laje + e,laje de altura."),
        P(G14, ParBNervura, "b,2ºestágio: largura da nervura sobre a peça (vazio = topo da peça)", "", "cm", min: 0,
          descricao: "D70: largura da nervura de 2º estágio entre as pontas das lajes, centrada no topo da peça. Vazio ou 0 = a largura do topo " +
                     "(a alma, sem o ressalto). Só vale com h,laje > 0."),
        P(G14, ParMesaE, "b1: largura da mesa (capa) à esquerda da nervura (vazio = pela norma)", "", "cm", min: 0,
          descricao: "D70: quanto a capa avança para a esquerda a partir da face da nervura (sem laje: da face da alma). Vazio = automático pela " +
                     "NBR 6118 (14.6.2.2), b1 = mín(0,10·a; 0,5·distância à viga vizinha); 0 = sem mesa desse lado. Acima do limite da norma: \"Conferir\"."),
        P(G14, ParMesaD, "b2: largura da mesa (capa) à direita da nervura (vazio = pela norma)", "", "cm", min: 0,
          descricao: "D70: como b1, para a direita (o lado de baixo da planta). Não confundir com a distância livre até a viga vizinha (b2 da norma)."),
        // D70 (decisão do engenheiro, 03/12/2026): o estribo da nervura estreita com bitola e espaçamento próprios; vazio = os do estribo da peça
        P(G14, ParNervEstBitola, "Estribo da nervura: bitola (vazio = a do estribo da peça)", "", "mm", TipoParametro.Bitola, 5, 16,
          descricao: "D70: só com a nervura mais estreita que o estribo da peça (b,2ºestágio < b − 2·cobrimento), que leva estribo próprio, fechado, " +
                     "do topo do 2º estágio ao fundo da peça. Vazio = a bitola do estribo da peça."),
        P(G14, ParNervEstEsp, "Estribo da nervura: espaçamento (vazio = os do estribo da peça)", "", "cm", min: 2,
          descricao: "D70: espaçamento único do estribo da nervura ao longo da viga. Vazio = nas mesmas posições do estribo da peça (as zonas " +
                     "das pontas e do vão)."),
        // D63 (ajuste do engenheiro, 01/12/2026): "a" escolhido pelo engenheiro e b2 por lado
        P(G14, ParCapaA, "Capa: distância a entre os momentos nulos", CapaAVao, tipo: TipoParametro.Opcao, opcoes: OpcoesCapaA,
          descricao: "NBR 6118, 14.6.2.2: a = ℓ (vão biapoiado), 0,75ℓ (tramo com momento numa só ponta), 0,60ℓ (momento nas duas pontas) " +
                     "ou 2ℓ (balanço); ℓ = vão de cálculo. Entra em b1 = mín(0,10·a; 0,5·b2) da mesa colaborante da capa."),
        P(G14, "SegEstagioB2E", "Capa: distância livre até a viga vizinha, à esquerda (b2; 0 = sem limite)", "0", "cm", min: 0,
          descricao: "D63, item 11: com aba de laje (ou ressalto), a capa avança sobre a laje com a largura colaborante da NBR 6118 (14.6.2.2): " +
                     "b1 = mín(0,10·a; 0,5·b2) a partir da face da alma. Abas dos dois lados = seção T; um lado (aba ou ressalto) = L. " +
                     "0 = sem esse limite (viga de borda ou central). Lado esquerdo = o de cima da planta."),
        P(G14, "SegEstagioB2D", "Capa: distância livre até a viga vizinha, à direita (b2; 0 = sem limite)", "0", "cm", min: 0,
          descricao: "Como a da esquerda, para o lado direito (o de baixo da planta). Desenho antigo com uma distância só: vale para os dois lados."),
        P(G14, "PortaEstriboQtd", "Porta-estribo: barras", "2", tipo: TipoParametro.Inteiro, min: 0, max: 4),
        P(G14, "PortaEstriboBitola", "Porta-estribo: bitola", "6.3", "mm", TipoParametro.Bitola, 5, 10),
        P(G14, ParSupNaPeca, "Armadura superior no topo da peça (abaixo da capa)", "Não", tipo: TipoParametro.SimNao,
          descricao: "Não = a peça leva só o porta-estribo, na capa (as linhas \"Superior\" da lista não entram na peça). Sim = as linhas " +
                     "\"Superior\" vão no topo da peça pré-moldada, abaixo da capa, e o porta-estribo continua na capa. Na viga protendida o " +
                     "cálculo liga sozinho: no ato da protensão e no içamento a capa ainda não existe."),
    };

    private const string G14 = "14. Segundo estágio de concretagem";
    public const string ParSupNaPeca = "SupNaPeca";

    /// <summary>
    /// D86: as linhas "Superior" da lista entram na peça? Sem 2º estágio, sempre; com ele, só com "Armadura superior no topo da peça" = Sim
    /// (senão a peça leva só o porta-estribo, na capa — D23). A negativa da ligação vai sempre na capa.
    /// </summary>
    public static bool SuperiorNaPeca(ValoresTemplate v) => Capa(v) <= 0 || v.SimNao(ParSupNaPeca);

    /// <summary>Distância a entre os pontos de momento nulo da mesa colaborante (NBR 6118, 14.6.2.2): as opções e o fator sobre ℓ.</summary>
    public const string ParCapaA = "SegEstagioA", CapaAVao = "Vão (biapoiada) a = ℓ", CapaAUma = "Uma ponta contínua a = 0,75ℓ",
        CapaADuas = "Duas pontas contínuas a = 0,60ℓ", CapaABalanco = "Balanço a = 2ℓ";
    public static readonly string[] OpcoesCapaA = { CapaAVao, CapaAUma, CapaADuas, CapaABalanco };

    /// <summary>Fator de a sobre o vão de cálculo pela opção da viga (desenho antigo, sem a opção = vão biapoiado, a = ℓ).</summary>
    public static double FatorCapaA(ValoresTemplate v) => v[ParCapaA] switch
    {
        CapaAUma => 0.75, CapaADuas => 0.60, CapaABalanco => 2.0, _ => 1.0,
    };

    /// <summary>A opção de a como aparece na memória ("vão (biapoiada) a = ℓ"); vazia ou desconhecida = a do vão.</summary>
    public static string OpcaoCapaA(ValoresTemplate v) => OpcoesCapaA.Contains(v[ParCapaA]) ? v[ParCapaA] : CapaAVao;

    /// <summary>
    /// Altura do 2º estágio sobre o topo da peça (concreto da obra): h,laje + e,laje (D70; sem laje, a capa); 0 = viga sem 2º estágio. É
    /// a medida de tudo que sobe até o topo do 2º estágio (estribos, d, cotas). A calha U não leva capa (D63, ajuste do engenheiro de
    /// 01/12/2026): com a seção calha, 0 mesmo com o 2º estágio marcado (sem desenho, sem seção composta, estribos sem subir) — ver
    /// <see cref="CapaIgnoradaNaCalha"/> para o aviso.
    /// </summary>
    public static double Capa(ValoresTemplate v)
    {
        double e = EspessuraCapa(v);
        return e > 0 ? e + Math.Max(0, v.Numero(ParHLaje)) : 0;
    }

    /// <summary>Seção do 2º estágio pelo croqui (D70): as chaves de h,laje, b,2ºestágio e das mesas b1 (esquerda) e b2 (direita).</summary>
    public const string ParHLaje = "SegEstagioHLaje", ParBNervura = "SegEstagioBNervura", ParMesaE = "SegEstagioMesaE", ParMesaD = "SegEstagioMesaD";

    /// <summary>Estribo da nervura estreita (D70, 03/12/2026): bitola (mm) e espaçamento (cm) próprios; vazio = os do estribo da peça.</summary>
    public const string ParNervEstBitola = "NervEstBitola", ParNervEstEsp = "NervEstEsp";

    /// <summary>e,laje (D70): espessura da capa — a mesa colaborante (cm); 0 = sem 2º estágio. Sem laje (h,laje = 0), a altura do 2º estágio.</summary>
    public static double EspessuraCapa(ValoresTemplate v) =>
        v.SimNao("SegEstagio") && !SecaoCalha(v) ? Math.Max(0, v.Numero("SegEstagioCapa")) : 0;

    /// <summary>h,laje (D70): altura da nervura do 2º estágio sobre o topo da peça (cm); 0 = a capa assenta na peça (seção de antes).</summary>
    public static double AlturaLaje(ValoresTemplate v) => EspessuraCapa(v) > 0 ? Math.Max(0, v.Numero(ParHLaje)) : 0;

    /// <summary>Mesa digitada de um lado (D70): null = vazio (automático pela norma); senão a largura (cm, ≥ 0).</summary>
    public static double? MesaDigitada(ValoresTemplate v, bool esquerda)
    {
        string s = v[esquerda ? ParMesaE : ParMesaD].Trim();
        if (s.Length == 0) return null;
        return double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
            ? Math.Max(0, x) : (double?)null;
    }

    /// <summary>Aviso do 2º estágio marcado numa calha U (ignorado).</summary>
    public const string AvisoCalhaSemCapa = "Calha U: a calha não leva capa do 2º estágio — o 2º estágio marcado foi ignorado (sem capa, sem seção composta, estribos até o topo da calha).";

    /// <summary>O 2º estágio está marcado, mas a seção é uma calha U (a capa é ignorada, com <see cref="AvisoCalhaSemCapa"/>).</summary>
    public static bool CapaIgnoradaNaCalha(ValoresTemplate v) =>
        v.SimNao("SegEstagio") && v.Numero("SegEstagioCapa") > 0 && SecaoCalha(v);

    /// <summary>A seção da viga é a calha U: a do gerador ou a poligonal digitada reconhecida como calha.</summary>
    private static bool SecaoCalha(ValoresTemplate v)
    {
        string forma = FormaDaSecao(v["SecaoForma"]);
        if (forma == "U") return true;
        if (forma != "P") return false;
        try { return SecaoPoligonalEm(v)?.Familia == Secoes.FamiliaSecaoViga.U; }
        catch (ArgumentException) { return false; }
    }

    // ======================== leitura (testável) ========================

    /// <summary>Trecho padrão de uma função: a inferior entre os dentes (a cobrimento das faces dos recortes); as outras de ponta a ponta.</summary>
    public static (double Ini, double Fim) TrechoPadrao(string funcao, double L, double cobPontas, ExtremidadeViga e, ExtremidadeViga d) =>
        funcao == FInferior
            ? ((e.TemDente ? e.CompDente : 0) + cobPontas, L - (d.TemDente ? d.CompDente : 0) - cobPontas)
            : (cobPontas, L - cobPontas);

    public static List<LinhaLongViga> LerLongitudinais(ValoresTemplate v, double L, double cobPontas, ExtremidadeViga e, ExtremidadeViga d, List<string> avisos)
    {
        var r = new List<LinhaLongViga>();
        var linhas = v.Tabela("Longitudinais");
        for (int k = 1; k <= linhas.Count; k++)
        {
            var l = linhas[k - 1];
            string f = FuncoesLong.FirstOrDefault(x => string.Equals(x, ValoresTemplate.Celula(l, 0), StringComparison.OrdinalIgnoreCase));
            if (f == null) { avisos.Add($"Longitudinal {k}: função \"{ValoresTemplate.Celula(l, 0)}\" desconhecida."); continue; }
            int q = (int)Math.Round(ValoresTemplate.NumeroCelula(l, 1, 0));
            double phi = ValoresTemplate.NumeroCelula(l, 2);
            if (q < 1 || phi <= 0) { avisos.Add($"Longitudinal {k} ({f}): informe a quantidade e a bitola."); continue; }
            var (i0, f0) = TrechoPadrao(f, L, cobPontas, e, d);
            double ini = Math.Max(i0, ValoresTemplate.NumeroCelula(l, 6, i0)), fim = Math.Min(f0, ValoresTemplate.NumeroCelula(l, 7, f0));
            if (fim - ini < 10) { avisos.Add($"Longitudinal {k} ({f}): trecho de {Num(ini, "0.#")} a {Num(fim, "0.#")} cm curto demais."); continue; }
            // 2º estágio (decisão do usuário, 2026-11-11): a superior vai no detalhe do capeamento da laje, não na peça — salvo a
            // "Superior" com a opção de pô-la no topo da peça (D86)
            if ((f == FSuperior && !SuperiorNaPeca(v) || f == FNegativa) && Capa(v) > 0) { avisos.Add($"Longitudinal {k} ({f}): viga com 2º estágio — a armadura de cima vai no detalhe do capeamento da laje e não entra na peça."); continue; }
            // feixe (D63, item 4): a coluna 8 falta nos valores antigos = 1; a pele vai sempre em barras soltas; Qtd é o total de barras
            int fx = Math.Max(1, Math.Min(3, (int)Math.Round(ValoresTemplate.NumeroCelula(l, 8, 1))));
            if (fx > 1 && f == FPele) { avisos.Add($"Longitudinal {k} (pele): feixe não se aplica à pele — barras soltas."); fx = 1; }
            if (q % fx != 0)
            {
                int nf = (q + fx - 1) / fx;
                avisos.Add($"Longitudinal {k} ({f}): {q} barras não fecham feixes de {fx} — {nf} feixes = {nf * fx} barras.");
                q = nf * fx;
            }
            r.Add(new LinhaLongViga
            {
                Linha = k, Funcao = f, Quantidade = q, Bitola = phi, Feixe = fx,
                Camada = (int)Math.Round(ValoresTemplate.NumeroCelula(l, 3, 1)) >= 2 ? 2 : 1,
                DobraE = Math.Max(0, ValoresTemplate.NumeroCelula(l, 4, 0)), DobraD = Math.Max(0, ValoresTemplate.NumeroCelula(l, 5, 0)),
                Ini = ini, Fim = fim,
            });
        }
        AvisarComposicao(r, avisos);
        // pele em viga com h > 60 cm: regra V3 das verificações (VerificacoesViga.Pele)
        return SepararPeloRecorte(v, r, L, cobPontas, e, d);
    }

    /// <summary>
    /// Barras que passam abaixo do fundo do dente (pele, construtiva) param na face do recorte, a cobrimento — senão saem do
    /// concreto. A pele com parte das barras acima e parte abaixo vira duas linhas (sufixos a, b), com as alturas da seção cheia.
    /// A inferior já vai entre os recortes (<see cref="TrechoPadrao"/>).
    /// </summary>
    public static List<LinhaLongViga> SepararPeloRecorte(ValoresTemplate v, List<LinhaLongViga> linhas, double L, double cobPontas,
        ExtremidadeViga e, ExtremidadeViga d)
    {
        if (!e.TemDente && !d.TemDente) return linhas;
        double h = v.Numero("H"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobL = v.Numero("CobLateral"), phiT = v.Numero("EstBitola");
        var r = new List<LinhaLongViga>();
        foreach (var l in linhas)
        {
            if (l.Inferior) { r.Add(l); continue; }
            var zs = PontosNaSecao(l, b: 10, h, cobF, cobT, cobL, phiT, linhas).Select(p => p.Y).Distinct().OrderByDescending(z => z).ToList();
            (double Ini, double Fim) Trecho(double z) => (
                e.TemDente && z < h - e.Dente.Altura + cobF ? Math.Max(l.Ini, e.CompDente + cobPontas) : l.Ini,
                d.TemDente && z < h - d.Dente.Altura + cobF ? Math.Min(l.Fim, L - d.CompDente - cobPontas) : l.Fim);
            var grupos = zs.GroupBy(Trecho).Where(g => g.Key.Item2 - g.Key.Item1 >= 10).ToList();
            for (int k = 0; k < grupos.Count; k++)
            {
                var g = grupos[k];
                r.Add(new LinhaLongViga
                {
                    Linha = l.Linha, Funcao = l.Funcao, Bitola = l.Bitola, Camada = l.Camada, Feixe = l.Feixe,
                    Quantidade = l.Pele ? g.Count() : l.Quantidade,
                    Ini = g.Key.Ini, Fim = g.Key.Fim,
                    DobraE = g.Key.Ini == l.Ini ? l.DobraE : 0, DobraD = g.Key.Fim == l.Fim ? l.DobraD : 0,
                    DoTopo = l.Pele ? g.Select(z => h - z).ToList() : null,
                    Sufixo = grupos.Count > 1 ? ((char)('a' + k)).ToString() : "",
                });
            }
        }
        return r;
    }

    /// <summary>
    /// Zonas de estribos simétricas: ponta E, vão e ponta D, entre as faces dos dentes (ou as pontas retas) menos o cobrimento;
    /// posições pela regra de faixas do plugin (<see cref="CalculoFaixa"/>), a mesma com que a faixa conta os estribos.
    /// </summary>
    /// <param name="fretE">Fretagem (VP-3): a zona da ponta esquerda vai pelo menos até esta distância da ponta (fim da transferência).</param>
    /// <param name="fretD">Idem, medida da ponta direita.</param>
    public static List<ZonaEstriboViga> ZonasEstribos(ValoresTemplate v, ConfiguracaoArmadura cfg, double L, ExtremidadeViga e, ExtremidadeViga d,
        double fretE = 0, double fretD = 0)
    {
        double cob = v.Numero("CobPontas"), phi = v.Numero("EstBitola") / 10;
        double x0 = (e.TemDente ? e.CompDente : 0) + cob + phi / 2 + ExtensaoSuspensao(e, cob, phi),
               x1 = L - (d.TemDente ? d.CompDente : 0) - cob - phi / 2 - ExtensaoSuspensao(d, cob, phi);
        double lz = Math.Max(0, v.Numero("EstZonaPonta")), espP = v.Numero("EstEspPonta"), espV = v.Numero("EstEspVao");
        // fretagem da protensão: a zona da ponta cobre o comprimento de transferência (a suspensão do dente também ajuda)
        double lzE = Math.Max(lz, fretE - x0), lzD = Math.Max(lz, fretD - (L - x1));
        var r = new List<ZonaEstriboViga>();
        if (x1 - x0 < 1) return r;
        // vão curto demais para ter estribos próprios (menos que um espaçamento do vão mais um da ponta): uma zona só, com o
        // espaçamento da ponta — senão o 1º estribo da ponta D cai a poucos cm do último do vão (viga curta, ou dente com suspensão)
        if (lzE <= 0 && lzD <= 0)
            r.Add(new ZonaEstriboViga { Nome = "vão", X1 = x0, X2 = x1, Esp = espV });
        else if (lzE + lzD >= x1 - x0 - (espV + espP) - 1e-6)
            r.Add(new ZonaEstriboViga { Nome = "ponta", X1 = x0, X2 = x1, Esp = espP });
        else
        {
            // divisas exatas (D51, 25/11/2026, "respeitar os espaçamentos"): as zonas das pontas em múltiplos do espaçamento delas
            // (para cima; os estribos são os mesmos contados de qualquer lado e caem nas duas divisas) e, se a sobra do vão junto da
            // ponta direita deixar dois estribos colados (< 5 cm), a ponta ganha um estribo e o vão perde o último — nenhum
            // intervalo passa do espaçamento da zona. Zona digitada já múltipla (100 c/10) não muda.
            if (lzE > 0 && lzD > 0 && espP > 0 && espV > 0)
            {
                double l0 = x1 - x0, folga = Math.Min(5, espP);
                double lE = Math.Ceiling(lzE / espP - 1e-9) * espP, lD = Math.Ceiling(lzD / espP - 1e-9) * espP;
                for (int k = 0; k < 4 && lE + lD < l0 - (espV + espP); k++)
                {
                    double lv = l0 - lE - lD, sobra = lv - Math.Floor(lv / espV + 1e-9) * espV;
                    if (sobra < 1e-6 || sobra >= folga) break;
                    lD += espP;
                }
                if (lE + lD < l0 - (espV + espP)) { lzE = lE; lzD = lD; }
            }
            if (lzE > 0) r.Add(new ZonaEstriboViga { Nome = "ponta E", X1 = x0, X2 = x0 + lzE, Esp = espP });
            r.Add(new ZonaEstriboViga { Nome = "vão", X1 = x0 + Math.Max(0, lzE), X2 = x1 - Math.Max(0, lzD), Esp = espV });
            if (lzD > 0) r.Add(new ZonaEstriboViga { Nome = "ponta D", X1 = x1 - lzD, X2 = x1, Esp = espP });
        }
        // sem estribo repetido na divisa entre as zonas (D30, mesma regra do pilar): a divisa fica com a zona seguinte
        for (int i = 0; i < r.Count; i++) r[i].Posicionar(i == r.Count - 1, cfg);
        // ramos por zona (D63, item 5): "ponta…" com os das pontas, "vão" com os do vão; a barra "estribo" é a dos ramos do vão
        int nP = RamosEstribo(v, true), nV = RamosEstribo(v, false);
        foreach (var z in r)
        {
            z.Ramos = z.Nome.StartsWith("ponta", StringComparison.Ordinal) ? nP : nV;
            z.Barra = NomeBarraEstribo(z.Ramos, nV);
        }
        return r;
    }

    private static string RotuloFuncao(Ctx c, LinhaLongViga l)
    {
        string pt = l.Funcao switch
        {
            FInferior => "ARMADURA INFERIOR", FSuperior => "ARMADURA SUPERIOR", FPele => "(PELE)", FNegativa => "ARMADURA NEGATIVA", _ => "ARMADURA CONSTRUTIVA",
        };
        string en = l.Funcao switch
        {
            FInferior => "BOTTOM REINFORCEMENT", FSuperior => "TOP REINFORCEMENT", FPele => "SKIN", FNegativa => "NEGATIVE REINFORCEMENT", _ => "CONSTRUCTION REINFORCEMENT",
        };
        if (l.Camada == 2) { pt += " - 2ª CAMADA"; en += " - 2ND LAYER"; }
        if (l.Feixe > 1) { pt += $" (FEIXE DE {l.Feixe})"; en += $" (BUNDLE OF {l.Feixe})"; }   // D63, item 4
        return string.Join(" / ", c.Linhas(pt, en));
    }

    // ======================== desenho ========================

    /// <summary>ARMADURAS EM ELEVAÇÃO abaixo de <paramref name="yTopo"/>; devolve o y abaixo de tudo.</summary>
    private double ArmadurasEmElevacao(Ctx c, ValoresTemplate v, ConfiguracaoArmadura cfg, double b, double h, double L,
        ExtremidadeViga e, ExtremidadeViga d, List<LinhaLongViga> longs, List<ZonaEstriboViga> zonas, List<(string Id, double X)> cortes, double yTopo,
        List<GrupoCordoalhas> cordSup, AbaViga aba, RessaltoViga ress, List<AberturaViga> abs = null)
    {
        abs ??= new List<AberturaViga>();
        var r = c.R;
        double hv = c.hV, esc = c.escV;
        TituloVista(c, "ARMADURAS EM ELEVAÇÃO", "REINFORCEMENT ELEVATION", 0, yTopo, esc);
        string aco = v["LongAco"];
        // barras retas: descrição logo acima da linha e a função logo abaixo (padrão de 26/11/2026); com dobra, a descrição sobe
        // acima da cota do trecho reto e a função desce abaixo das cotas das dobras
        double passo = (longs.Any(l => l.DobraE > 0 || l.DobraD > 0) ? 7.5 : 6) * hv;

        // linhas de cima (superior, construtiva, pele) e de baixo (inferior), cada uma numa linha fora da forma
        var cima = longs.Where(l => !l.Inferior).OrderBy(l => l.Pele ? 1 : 0).ThenBy(l => l.Camada).ToList();
        var baixo = longs.Where(l => l.Inferior).OrderBy(l => l.Camada).ToList();
        double y = yTopo - 6 * hv;
        // cordoalhas superiores (VP-3) acima das passivas
        if (cordSup.Count > 0) y = CordoalhasEmElevacao(c, cordSup, h, L, e, d, yTopo - 6 * hv, superiores: true) + 1 * hv;
        double capa = Capa(v);
        foreach (var l in cima) { BarraLongitudinal(c, l, aco, y, esc, L); y -= passo; }
        // armadura da aba de laje em cima, com as de cima da viga (D63, item 17: antes ia no meio das de baixo)
        if (aba.Existe && AbaLongitudinal(c, v, aba, y)) y -= passo;
        // 2º estágio: o porta-estribo (só segura os estribos que sobem na capa) numa linha própria
        int nPorta = capa > 0 ? Math.Max(0, v.Inteiro("PortaEstriboQtd")) : 0;
        if (nPorta > 0)
        {
            double cobP = v.Numero("CobPontas");
            r.Barras.Add(new BarraTemplate
            {
                Nome = "portaestribo", Bitola = v.Numero("PortaEstriboBitola"), Aco = aco, Quantidade = nPorta, Escala = esc,
                Vertices = { (cobP, y), (L - cobP, y) }, Formatos = { FormatoSegmento.Linha }, PosicaoDescricao = (L / 2, y + DescReta * hv), SemCotas = true,
            });
            c.Texto(string.Join(" / ", c.Linhas("PORTA-ESTRIBO", "STIRRUP HANGER")), L / 2, y - FuncReta * hv, 0.75 * hv, 1);
            y -= passo;
        }

        // forma em linha fina e estribos dentro
        double sal = EstriboDaPecaAberto(v) ? Math.Max(0, v.Numero("EstSaliencia")) : 0;
        double yT = y - 2 * hv - Math.Max(Math.Max(sal, capa), ress.Altura), yB = yT - h;
        var k = new ContornoTemplate { Fechado = true, Layer = "ARM-FORMA" };
        if (e.TemDente) k.Vertices.AddRange(new[] { (0.0, yT - e.Dente.Altura), (e.CompDente, yT - e.Dente.Altura), (e.CompDente, yB) });
        else k.Vertices.Add((0, yB));
        if (d.TemDente) k.Vertices.AddRange(new[] { (L - d.CompDente, yB), (L - d.CompDente, yT - d.Dente.Altura), (L, yT - d.Dente.Altura) });
        else k.Vertices.Add((L, yB));
        k.Vertices.AddRange(new[] { (L, yT), (0.0, yT) });
        r.Contornos.Add(k);
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo");
        // estribos: até o topo (ou a saliência do aberto, ou a capa do 2º estágio menos o cobrimento; D63, item 12)
        double topoEst = yB + TopoEstribo(v, h);
        foreach (var x in zonas.SelectMany(z => z.Posicoes))
            c.Linha(x, yB + cobF, x, topoEst, "ARM-BARRA-DETALHE");
        // estribo da nervura (D70, 03/12/2026): nas mesmas posições (ou no espaçamento próprio), do fundo da peça ao topo do 2º estágio
        // (cobre o da peça na elevação)
        var en = EstriboNervura(v);
        var zonasN = ZonasNervura(en, zonas, cfg);
        foreach (var x in zonasN.SelectMany(z => z.Posicoes))
            c.Linha(x, yB + en.Y0, x, yB + en.Y1, "ARM-BARRA-DETALHE");
        // longitudinais também dentro da forma (pedido do usuário, 25/11/2026): cada linha na altura dela na seção (a mesma das
        // SEÇÕES - ARMADURA), de onde começa até onde termina
        double cobLat = v.Numero("CobLateral"), phiEstL = v.Numero("EstBitola");
        foreach (var l in longs)
            foreach (double z in PontosNaSecao(l, b, h, cobF, cobT, cobLat, phiEstL, longs).Select(p => Math.Round(p.Y, 3)).Distinct())
                c.Linha(l.Ini, yB + z, l.Fim, yB + z, "ARM-BARRA-DETALHE");
        if (capa > 0) c.R.Contornos.Add(new ContornoTemplate { Vertices = { (0.0, yT), (0.0, yT + capa), (L, yT + capa), (L, yT) }, Layer = "ARM-FURO-OCULTO" });
        // negativa da ligação na capa (D79): tracejada na altura dela na capa, da ponta (ou além dela, no traspasse) até o comprimento
        // calculado; chamada acima, sem número de posição (é da obra: fora da relação do aço)
        var negCapa = LerNegativaCapa(v);
        foreach (var (esq, n, phi, comp, av) in negCapa)
        {
            double yN = yT + capa - (cobT + v.Numero("EstBitola") / 10 + phi / 20);
            double c0 = Math.Min(comp, L);
            double x0 = esq ? -av : L - c0, x1 = esq ? c0 : L + av;
            c.Tracejada(x0, yN, x1, yN, 2.0 * hv, 0.8 * hv, "ARM-BARRA-DETALHE");
            string txt = $"{n} ø{Num(phi, "0.#")} C={Num(av + c0, "0")}" + (av > 0 ? $" ({Num(c0, "0")} + {Num(av, "0")})" : "");
            c.Texto(txt + " — " + string.Join(" / ", c.Linhas("CAPA (OBRA)", "TOPPING (SITE)")), esq ? 1.0 * hv : L - 1.0 * hv, yT + capa + 0.8 * hv, 0.7 * hv, esq ? 0 : 2);   // do lado de dentro da ponta (não cruza a tracejada dela)
        }
        AbaEmElevacao(c, aba, L, yB, cotar: false);
        AberturasEmElevacaoArmaduras(c, v, cfg, abs, h, L, yB);
        // marcas das seções também aqui
        foreach (var (id, xc) in cortes) { c.MarcaSecao(id, xc, yT + ress.Altura + 0.3 * hv, hv, acima: true); c.MarcaSecao(id, xc, yB - 0.3 * hv, hv, acima: false); }

        // faixas de estribos numa cadeia só de cotas embaixo da forma (padrão de 26/11/2026): dente | suspensão | zonas | suspensão |
        // dente. Texto acima da linha e o comprimento abaixo; nas faixas estreitas o texto quebra em linhas; o do dente fica todo
        // acima e o da suspensão todo abaixo da linha, para os vizinhos não se encavalarem
        bool temDente = e.TemDente || d.TemDente;
        bool temSusp = (e.TemDente && e.Dente.SuspQtd > 0) || (d.TemDente && d.Dente.SuspQtd > 0);
        double yF = yB - (temDente ? 9 : 5.5) * hv;
        double yLinha = yF, folga = (temSusp ? 7 : 4.5) * hv;   // última linha de faixas e a distância até a próxima
        void Desce() { yLinha -= folga; folga = 4.5 * hv; }
        int linhasCurtos = CadeiaEstribos(c, v, cfg, zonas, abs, h, yF, yF - folga);
        if (linhasCurtos > 0) { Desce(); yLinha -= (linhasCurtos - 1) * 4.5 * hv; }
        if (en != null && zonasN.Count > 0)
        {
            // estribo da nervura (D70): a mesma cadeia das zonas numa linha própria, com o rótulo embaixo
            // o texto das faixas fica acima da linha (até duas linhas nas zonas estreitas): abaixo do comprimento das de cima
            double yN = yLinha - folga - 3 * hv;
            CadeiaEstribosNervura(c, cfg, zonasN, yN);
            // no trecho do dente (D70, 03/12/2026: "param no topo da capa"): o estribo da nervura sobre o dente e a suspensão
            NervuraNoDente(c, v, cfg, L, e, true, en, yT, yB, yN);
            NervuraNoDente(c, v, cfg, L, d, false, en, yT, yB, yN);
            c.Texto(string.Join(" / ", c.Linhas("ESTRIBO DA NERVURA (2º ESTÁGIO)", "RIB STIRRUP (2ND STAGE)")), (zonas[0].X1 + zonas[zonas.Count - 1].X2) / 2,
                yN - 3.2 * hv, 0.6 * hv, 1);
            Desce();
            yLinha -= 4.5 * hv;
        }
        DenteEmElevacao(c, v, cfg, L, e, true, yT, yB, yF);
        DenteEmElevacao(c, v, cfg, L, d, false, yT, yB, yF);
        // divisas da cadeia de faixas (dente, suspensão, zonas) ligadas à forma por uma linha tracejada, como as das pontas
        // (pedido do usuário, 30/11/2026)
        foreach (double xd in c.R.Faixas.Where(f => Math.Abs(f.P1.Y - yF) < 1e-6 && Math.Abs(f.P2.Y - yF) < 1e-6)
                     .SelectMany(f => new[] { f.P1.X, f.P2.X }).Select(x => Math.Round(x, 3)).Distinct()
                     .Where(x => x > 1e-3 && x < L - 1e-3))
        {
            double yFundo = e.TemDente && xd < e.CompDente - 1e-6 ? yT - e.Dente.Altura
                : d.TemDente && xd > L - d.CompDente + 1e-6 ? yT - d.Dente.Altura : yB;
            c.Tracejada(xd, yFundo, xd, yF - 1.0 * hv, 1.5 * hv, 1.0 * hv);
        }
        CantInfEmElevacao(c, v, L, e, d, yB, rotulo: false);

        // estribos da aba: traços na altura da aba e a faixa deles numa linha própria, abaixo das faixas dos estribos da alma
        bool faixaAba = AbaEstribosEmElevacao(c, v, cfg, aba, yB, yLinha - folga);
        if (faixaAba) Desce();
        // ressalto: a faixa dele acima do topo, os estribos em traços e as faixas (estribos e ligação com a capa) abaixo das outras
        int faixasRess = RessaltoEmElevacaoArmaduras(c, v, cfg, ress, L, h, yT, yLinha - folga);
        if (faixasRess > 0) { Desce(); yLinha -= (faixasRess - 1) * 3.2 * hv; }
        // consolo lateral para outra viga: estribos de suspensão EXTRAS da alma no trecho do consolo (D51, NBR 9062 7.3.8), entre os
        // da zona, numa faixa própria abaixo das outras (mesma barra "estribo": a relação do aço soma)
        int nExtra = aba.Existe && aba.Consolo ? Math.Max(0, v.Inteiro("ConsoloSuspQtd")) : 0;
        if (nExtra > 0)
        {
            double cobPc = v.Numero("CobPontas"), x0c = aba.Ini + cobPc, x1c = aba.Fim - cobPc;
            if (x1c > x0c)
            {
                var xs = nExtra == 1 ? new List<double> { (x0c + x1c) / 2 } : Enumerable.Range(0, nExtra).Select(i => x0c + i * (x1c - x0c) / (nExtra - 1)).ToList();
                foreach (var xx in xs) c.Linha(xx, yB + cobF, xx, topoEst, "ARM-BARRA-DETALHE");
                double yFc = yLinha - folga;
                // a barra e os ramos da zona do consolo (D63, item 5)
                var zc = zonas.FirstOrDefault(q => (x0c + x1c) / 2 >= q.X1 - 1e-6 && (x0c + x1c) / 2 <= q.X2 + 1e-6) ?? zonas.FirstOrDefault();
                var fc = FaixaContada(zc?.Barra ?? "estribo", x0c, x1c, yFc, nExtra, yFc + 0.8 * hv, c.escV, cfg);
                fc.Repeticoes = zc?.PorPosicao ?? 1;
                c.R.Faixas.Add(fc);
                c.Texto(string.Join(" / ", c.Linhas("SUSPENSÃO DO CONSOLO", "CORBEL HANGER")), (x0c + x1c) / 2, yFc - 3.2 * hv, 0.6 * hv, 1);
                Desce();
                yLinha -= 1.5 * hv;
            }
        }
        bool soldada = v.SimNao("InfSoldada");
        // a primeira barra de baixo: abaixo do comprimento da última faixa (e do rótulo em diagonal da barra soldada)
        y = yLinha - folga - (soldada ? 3.2 : 1.5) * hv;
        // uma barra soldada só por ponta para a 1ª camada inferior inteira, na maior bitola dela, desenhada na linha dessa bitola
        // (pedido do engenheiro, 01/12/2026: com 2ø16 + 1ø12,5 na camada, a soldada de ø16 solda todas e a de ø12,5 sai)
        var camada1 = baixo.Where(o => o.Inferior && o.Camada == 1).ToList();
        var lSolda = camada1.OrderByDescending(o => o.Bitola).FirstOrDefault();
        foreach (var l in baixo)
        {
            BarraLongitudinal(c, l, aco, y, esc, L);
            if (soldada && l == lSolda)
            {
                double w = b - 2 * v.Numero("CobLateral");
                BarraSoldada(c, $"solda_inf{l.Linha}_E", camada1.Min(o => o.Ini), y, l.Bitola, aco, w, true, esc);
                BarraSoldada(c, $"solda_inf{l.Linha}_D", camada1.Max(o => o.Fim), y, l.Bitola, aco, w, false, esc);
            }
            else if (soldada && lSolda != null && l.Inferior && l.Camada == 1)
            {
                // as outras linhas da camada: só o círculo da solda nas pontas (pedido do engenheiro, 01/12/2026)
                double rS = Math.Max(1.2, 0.6 * hv);
                foreach (double xs in new[] { l.Ini, l.Fim }) c.R.Circulos.Add(new CirculoTemplate { X = xs, Y = y, Raio = rS, Layer = "ARM-BARRA-DETALHE" });
            }
            y -= passo;
        }
        // ordem (pedido do usuário, 30/11/2026): as do fundo (inferiores e grampo do dente), depois as do nível do dente
        y = DenteBarras(c, v, b, L, e, d, y, grampos: true);
        if (RessaltoLongitudinal(c, v, ress, L, y)) y -= passo;
        y = DenteBarras(c, v, b, L, e, d, y, grampos: false);
        y = CantInfBarras(c, v, L, e, d, y);
        y = AberturasBarras(c, v, abs, h, L, y, passo);
        // pontas da viga em tracejado, de cima a baixo da vista
        foreach (double xp in new[] { 0.0, L }) c.Tracejada(xp, yTopo - 4 * hv, xp, y + 3 * hv, 1.5 * hv, 1.0 * hv);
        if (capa > 0)
        {
            c.Texto(string.Join(" / ", c.Linhas("**VIGA COM SEGUNDO ESTÁGIO DE CONCRETAGEM**", "**BEAM WITH SECOND CONCRETING STAGE**")), L / 2, y + 1 * hv, 0.9 * hv, 1);
            c.Texto(string.Join(" / ", SuperiorNaPeca(v) ? c.Linhas("ARMADURA NEGATIVA NO DETALHE DO CAPEAMENTO DA LAJE", "NEGATIVE REINFORCEMENT IN THE SLAB TOPPING DETAIL")
                : c.Linhas("ARMADURA SUPERIOR NO DETALHE DO CAPEAMENTO DA LAJE", "TOP REINFORCEMENT IN THE SLAB TOPPING DETAIL")), L / 2, y - 1.2 * hv, 0.75 * hv, 1);
            y -= 5 * hv;
            if (negCapa.Count > 0)
            {
                // uma linha por idioma: as duas juntas passam da largura da vista
                var ln = c.Linhas("CONTINUIDADE NA CAPA (TRACEJADA): DA OBRA, FORA DA RELAÇÃO DO AÇO",
                    "TOPPING CONTINUITY (DASHED): ON SITE, NOT IN THE STEEL SCHEDULE");
                for (int i = 0; i < ln.Length; i++) c.Texto(ln[i], L / 2, y + (2.2 - 1.6 * i) * hv, 0.75 * hv, 1);
                y -= (0.4 + 1.6 * ln.Length) * hv;
            }
        }
        return y;
    }

    /// <summary>Barra reta fora da forma: centro da descrição acima da linha e base do texto da função abaixo dela (× altura do texto).</summary>
    internal const double DescReta = 1.2, FuncReta = 1.5;

    /// <summary>
    /// Uma linha de longitudinais desenhada fora da forma: a barra com as dobras, a descrição em cima e a função embaixo. Barra reta
    /// (padrão de 26/11/2026): sem a cota do comprimento (já está no "C=" da descrição), descrição e função junto da linha, e a
    /// pele só com "(PELE)" na ponta direita, acima da linha.
    /// </summary>
    private static void BarraLongitudinal(Ctx c, LinhaLongViga l, string aco, double y, double esc, double L)
    {
        double hv = c.hV, s = l.Inferior ? 1 : -1;
        bool reta = l.DobraE <= 0 && l.DobraD <= 0;
        var bt = new BarraTemplate
        {
            Nome = l.Nome, Bitola = l.Bitola, Aco = aco, Quantidade = l.Quantidade, Repeticoes = l.Pele ? 2 : 1, Escala = esc,
            PosicaoDescricao = ((l.Ini + l.Fim) / 2, y + (reta ? DescReta : 2.6) * hv),   // com dobra: acima da cota do trecho reto
            SemCotas = reta,
        };
        if (l.DobraE > 0) bt.Vertices.Add((l.Ini, y + s * l.DobraE));
        bt.Vertices.Add((l.Ini, y));
        bt.Vertices.Add((l.Fim, y));
        if (l.DobraD > 0) bt.Vertices.Add((l.Fim, y + s * l.DobraD));
        for (int i = 0; i + 1 < bt.Vertices.Count; i++) bt.Formatos.Add(FormatoSegmento.Linha);
        c.R.Barras.Add(bt);
        string funcao = RotuloFuncao(c, l);
        if (reta && l.Pele) c.Texto(funcao, l.Fim, y + 0.4 * hv, 0.6 * hv, 2);
        else
        {
            // centrada na barra mas sem sair do comprimento da viga (a barra curta da ponta com o rótulo longo
            // "ARMADURA NEGATIVA - 2ª CAMADA / ..." saía para fora da vista); com dobra: abaixo das cotas
            double hf = 0.75 * hv, meia = KitDesenho.LarguraTexto(funcao, hf) / 2, xf = (l.Ini + l.Fim) / 2;
            if (2 * meia < L) xf = Math.Min(Math.Max(xf, meia), L - meia);
            c.Texto(funcao, xf, y - (reta ? FuncReta : 3.4) * hv, hf, 1);
        }
    }

    /// <summary>
    /// Barras da linha na seção (centros, coordenadas da seção com a origem no canto inferior esquerdo), feixe a feixe (as barras de um
    /// feixe seguidas). As linhas da mesma face e camada dividem uma fila só (<see cref="CentrosNaFila"/>, D63, item 4).
    /// </summary>
    public static List<(double X, double Y)> PontosNaSecao(LinhaLongViga l, double b, double hSec, double cobF, double cobT, double cobL,
        double phiT, IReadOnlyList<LinhaLongViga> todas)
    {
        double t = phiT / 10, rr = l.Bitola / 20;
        if (l.Pele)
        {
            // por face, entre a 1ª camada inferior e a superior
            double xl = cobL + t + rr, xr = b - cobL - t - rr;
            double y0 = cobF + t + rr, y1 = hSec - cobT - t - rr;
            var ys = l.DoTopo != null ? l.DoTopo.Select(dt => hSec - dt).Where(yy => yy > 0).ToList()   // alturas da seção cheia (viga com dente)
                : Enumerable.Range(1, l.Quantidade).Select(i => y0 + i * (y1 - y0) / (l.Quantidade + 1)).ToList();
            return ys.Select(yy => (xl, yy)).Concat(ys.Select(yy => (xr, yy))).ToList();
        }
        bool inf = l.Inferior;
        var mesmo = todas.Where(o => o.Inferior == inf && !o.Pele).ToList();
        // centro da fila (a de baixo, no feixe em triângulo) a partir da face: as barras encostam no estribo; a 2ª camada parte do
        // alto da 1ª (o feixe em triângulo é mais alto) com a folga de máx(2 cm; φ) — φ do feixe = φn
        double dFace = t + rr;
        if (l.Camada == 2)
        {
            var cam1 = mesmo.Where(o => o.Camada == 1).ToList();
            double alt1 = cam1.Select(AlturaFeixe).DefaultIfEmpty(l.Bitola / 10).Max();
            double phiEq1 = cam1.Select(o => o.DiametroEquivalente).DefaultIfEmpty(l.Bitola).Max();
            dFace = t + alt1 + Math.Max(2, Math.Max(phiEq1, l.DiametroEquivalente) / 10) + rr;
        }
        double yc = inf ? cobF + dFace : hSec - cobT - dFace;
        var fila = mesmo.Where(o => o.Camada == l.Camada).ToList();
        if (!fila.Any(o => o.Linha == l.Linha)) fila.Add(l);   // a linha pedida fora da lista
        return CentrosNaFila(l, b, cobL, t, fila).SelectMany(x => BarrasDoFeixe(l, x, yc)).ToList();
    }

    /// <summary>y do fundo da SEÇÃO X-X - ARMADURA desenhada com o topo em <paramref name="yTopo"/> (a mesma conta de <see cref="SecaoArmadura"/>).</summary>
    /// <param name="folga">Espaço acima do topo da alma (<see cref="FolgaTopoSecao"/>: ressalto, capa em T/L).</param>
    private static double SecaoBase(Ctx c, double yTopo, ExtremidadeViga ext, double h, double folga = 0) =>
        yTopo - (c.Idioma == IdiomaDesenho.PTEN ? 4 : 2) * c.hC - 5 * c.hC - folga - (ext?.TemDente == true ? ext.Dente.Altura : h);

    /// <summary>SEÇÃO X-X - ARMADURA no x do corte, com o topo em <paramref name="yTopo"/> (mesma altura da seção de forma).</summary>
    private static void SecaoArmadura(Ctx c, ValoresTemplate v, string id, double xCorte, double b, double h, double L, ExtremidadeViga ext,
        List<LinhaLongViga> longs, List<ZonaEstriboViga> zonas, double x0, double yTopo, AbaViga aba = null, RessaltoViga ress = null,
        AberturaViga ab = null, CapaViga cp = null, ConfiguracaoArmadura cfg = null)
    {
        double hc = c.hC, y = yTopo;
        foreach (var t in c.Linhas($"SEÇÃO {id}-{id} - ARMADURA", $"SECTION {id}-{id} - REINFORCEMENT")) { c.Texto(t, x0, y, 1.2 * hc); y -= 2 * hc; }
        c.Texto($"ESC 1:{c.escC:0}", x0, y, 0.8 * hc);
        bool comRess = ress != null && ress.Existe;
        double sx0 = x0 + 4 * hc, sy1 = y - 5 * hc - FolgaTopoSecao(c, comRess ? ress : null, cp);
        double hSec = ext?.TemDente == true ? ext.Dente.Altura : h, sy0 = sy1 - hSec;
        if (aba != null || comRess) c.R.Contornos.Add(new ContornoTemplate { Vertices = ContornoSecao(b, hSec, aba, comRess ? ress : null, sx0, sy0), Fechado = true, Layer = "ARM-FORMA" });
        else c.Retangulo(sx0, sy0, sx0 + b, sy1, "ARM-FORMA");
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobL = v.Numero("CobLateral"), phiT = v.Numero("EstBitola");
        bool comEstribo = ext?.TemDente != true && zonas.Count > 0 && xCorte >= zonas[0].X1 - 1 && xCorte <= zonas[zonas.Count - 1].X2 + 1;
        // 2º estágio: a capa em tracejado — em T/L com a mesa colaborante (D63, item 11) — e os estribos sobem nela, também no dente (item 12)
        double capa = cp != null && cp.Existe ? cp.Altura : 0;
        CapaNaSecao(c, cp, sx0, sy1);
        if (ab != null) { comEstribo = false; AberturaNaSecaoArmadura(c, v, ab, b, hSec, sx0, sy0); }   // na abertura: estribos curtos
        if (comEstribo)
        {
            double t = phiT / 20;
            // a linha do estribo pela face (a cobrimento do concreto), não pelo eixo (pedido do engenheiro, 27/11/2026); a forma da
            // relação (FormaEstribo) já tem essas medidas externas. 4/6 ramos (D63, item 5): os estribos iguais sobrepostos da zona do corte
            var zCorte = zonas.Where(z => z.Contada <= 0).FirstOrDefault(z => xCorte >= z.X1 - 1e-6 && xCorte <= z.X2 + 1e-6)
                         ?? zonas.OrderBy(z => Math.Min(Math.Abs(xCorte - z.X1), Math.Abs(xCorte - z.X2))).First();
            // nervura mais estreita que o estribo da peça (D70, 03/12/2026): o da peça fecha no topo dela e a nervura leva o estribo dela
            var en = cp != null && cp.Existe ? EstriboNervura(v) : null;
            double capaEst = en != null ? 0 : capa;
            bool duplo = EstriboDaPecaDuplo(v);
            foreach (var (ex0, ew) in ArranjoEstribos(v, zCorte.Ramos, b, h, longs).Estribos)
            {
                if (!duplo) { c.Retangulo(sx0 + ex0, sy0 + cobF, sx0 + ex0 + ew, sy1 + capaEst - cobT, "ARM-BARRA-DETALHE"); continue; }
                // estribo duplo (D72): os dois retornos de topo na largura inteira, o de baixo um φ abaixo do de cima, e os ganchos a 45° para
                // dentro, junto à perna do outro lado (a forma da relação)
                var pd = VerticesDuplo(sx0 + ex0, sy0 + cobF, ew, sy1 + capaEst - cobT - (sy0 + cobF), phiT / 10, GanchoDuplo(v, cfg ?? new ConfiguracaoArmadura()));
                c.R.Contornos.Add(new ContornoTemplate { Layer = "ARM-BARRA-DETALHE", Vertices = pd });
            }
            if (en != null) EstriboNervuraNaSecao(c, en, cp, sx0, sy0, sy1, h, BarraEstriboNervura);
            int nPorta = capa > 0 ? Math.Max(0, v.Inteiro("PortaEstriboQtd")) : 0;
            if (nPorta > 0)
            {
                // porta-estribo nos cantos de cima, por dentro do estribo (na capa; confirmado pelo usuário, 2026-11-11); com o estribo da
                // nervura, nos cantos de cima dele
                double rp = v.Numero("PortaEstriboBitola") / 20, yp = sy1 + capa - cobT - 2 * t - rp, xa = sx0 + cobL + 2 * t + rp, xb = sx0 + b - cobL - 2 * t - rp;
                if (en != null) { xa = sx0 + en.X0 + 2 * t + rp; xb = sx0 + en.X0 + en.Largura - 2 * t - rp; }
                var pp = nPorta == 1 ? new List<(double, double)> { ((xa + xb) / 2, yp) } : Enumerable.Range(0, nPorta).Select(i => (xa + i * (xb - xa) / (nPorta - 1), yp)).ToList();
                foreach (var (px, py) in pp) c.R.Circulos.Add(new CirculoTemplate { X = px, Y = py, Raio = rp, Layer = "ARM-BARRA-SECAO" });
                c.R.Faixas.Add(new FaixaTemplate { Barra = "portaestribo", Tipo = TipoFaixa.Indicacao, Referencias = pp, Posicao = (sx0 - 4 * hc, sy1 + capa + 2 * hc), Escala = c.escC });
            }
        }
        int nFaixasAntesDente = c.R.Faixas.Count;
        if (ext?.TemDente == true) DenteNaSecao(c, v, ext.Dente, xCorte < L / 2, b, sx0, sy0, sy1, RotulosAbaAEsquerda(v, aba));
        // no dente (D70, 03/12/2026): o estribo da nervura sobre o dente, do fundo do dente ao topo do 2º estágio
        if (ext?.TemDente == true && ext.Dente.EstGerberQtd > 0 && ext.Dente.EstGerberBitola > 0 && cp != null && cp.Existe && EstriboNervura(v) is { } enD)
            EstriboNervuraNaSecao(c, enD, cp, sx0, sy0, sy1, h, BarraNervuraDente(xCorte < L / 2));
        int nFaixasAntesAba = c.R.Faixas.Count;
        if (aba != null) AbaNaSecaoArmadura(c, v, aba, b, hSec, sx0, sy0, comRess ? ress : null);
        GerberForaDosRotulosDaAba(c, nFaixasAntesDente, nFaixasAntesAba, sx0, sy0 + cobF, sy1 - cobT);
        if (comRess) RessaltoNaSecaoArmadura(c, v, ress, b, hSec, sx0, sy0);
        // barras em ponto e uma indicação por linha (inferiores embaixo, superiores em cima, pele à direita)
        int kBaixo = 0, kCima = 0, kDir = 0;
        var noCorte = longs.Where(l => xCorte >= l.Ini - 1e-6 && xCorte <= l.Fim + 1e-6)
            .Select(l => (l, pts: PontosNaSecao(l, b, hSec, cobF, cobT, cobL, comEstribo ? phiT : 0, longs).Select(p => (sx0 + p.X, sy0 + p.Y))
                .Where(p => ab == null || p.Item2 < sy0 + ab.Z - 1e-6 || p.Item2 > sy0 + ab.Z1 + 1e-6).ToList()))   // a pele para na abertura
            .ToList();
        // fila composta (D63, item 4): as indicações das linhas da mesma fila vão de dentro (centro) para fora, as chamadas sem se
        // cruzar; as outras (e as filas com negativas, D51) na ordem da lista
        bool Junta(LinhaLongViga o, LinhaLongViga l) => !o.Pele && o.Inferior == l.Inferior && o.Camada == l.Camada;
        int Grupo(LinhaLongViga l) => l.Pele || longs.Any(o => Junta(o, l) && o.Funcao == FNegativa) ? longs.IndexOf(l) : longs.FindIndex(o => Junta(o, l));
        noCorte = noCorte.OrderBy(q => Grupo(q.l)).ThenBy(q => q.pts.Count == 0 ? 0 : q.pts.Average(p => Math.Abs(p.Item1 - sx0 - b / 2))).ToList();
        var vistos = new HashSet<int>();
        int kEsqB = 0, kEsqC = 0;
        foreach (var (l, pts) in noCorte)
        {
            if (pts.Count == 0) continue;
            foreach (var (px, py) in pts) c.R.Circulos.Add(new CirculoTemplate { X = px, Y = py, Raio = l.Bitola / 20, Layer = "ARM-BARRA-SECAO" });
            if (l.Pele)
            {
                // pele: um rótulo por barra, na coluna à direita da seção e na altura dela (chamadas horizontais, sem cruzar);
                // todas as barras de pele para um rótulo só formavam um leque ilegível nas vigas altas
                foreach (var p in pts.Where(p => p.Item1 > sx0 + b / 2))
                    c.R.Faixas.Add(new FaixaTemplate
                    {
                        Barra = l.Nome, Tipo = TipoFaixa.Indicacao, Referencias = { p }, Posicao = (sx0 + b + 4 * hc, p.Item2), Escala = c.escC,
                    });
                continue;
            }
            // fila composta (D63, item 4): a linha de dentro com a chamada de sempre, embaixo (ou em cima) da seção; as de fora à
            // esquerda da seção, perto da face — as chamadas delas não passam pelo texto da de dentro
            int grupo = Grupo(l);
            bool deFora = !vistos.Add(grupo);
            (double X, double Y) pos = deFora && l.Inferior ? (sx0 - 3 * hc, sy0 - (1.5 + 2 * kEsqB++) * hc)
                : deFora ? (sx0 - 3 * hc, sy1 + (1.5 + 2 * kEsqC++) * hc)
                : l.Pele ? (sx0 + b + 4 * hc, sy0 + hSec / 2 - 2 * hc * kDir++)
                : l.Inferior ? (sx0 + b / 2 + 2 * hc * kBaixo, sy0 - (3 + 2 * kBaixo++) * hc)
                : (sx0 + b / 2 + 2 * hc * kCima, sy1 + (3 + 2 * kCima++) * hc);
            c.R.Faixas.Add(new FaixaTemplate
            {
                // feixe: uma chamada por feixe, no centro dele (as barras vêm feixe a feixe)
                Barra = l.Nome, Tipo = TipoFaixa.Indicacao,
                Referencias = l.Feixe > 1 ? pts.Select((p, i) => (p, i)).GroupBy(q => q.i / l.Feixe)
                                               .Select(g => (g.Average(q => q.p.Item1), g.Average(q => q.p.Item2))).ToList() : pts,
                Posicao = pos, Escala = c.escC,
            });
        }
    }

    /// <summary>
    /// Linha de uma barra dobrada na SEÇÃO - ARMADURA pela face do lado do concreto (a cobrimento da face; pedido do engenheiro,
    /// 27/11/2026), a partir do eixo que o 3D usa (<see cref="DeslocamentoPoligono.FaceDaBarra"/>). <paramref name="concreto"/> = contorno da seção.
    /// </summary>
    private static List<(double X, double Y)> FaceNaSecao(ValoresTemplate v, IReadOnlyList<(double X, double Y)> eixo, bool fechada, double phi,
        IReadOnlyList<(double X, double Y)> concreto) =>
        DeslocamentoPoligono.FaceDaBarra(eixo.Select(q => (q.X, q.Y)).ToList(), fechada, phi / 20, concreto.Select(q => (q.X, q.Y)).ToList(),
            Math.Max(v.Numero("CobFundo"), Math.Max(v.Numero("CobTopo"), v.Numero("CobLateral"))));

    /// <summary>
    /// No corte do dente com a aba à esquerda, a indicação do estribo Gerber (no meio da altura) caía entre as da aba (D51-RA,
    /// 05/12/2026): ela passa para acima dos rótulos e das barras da aba ou, sem lugar, para abaixo, entre <paramref name="yMin"/> e
    /// <paramref name="yMax"/> (o estribo, a cobrimento).
    /// </summary>
    private static void GerberForaDosRotulosDaAba(Ctx c, int iDente, int iAba, double sx0, double yMin, double yMax)
    {
        var gerber = c.R.Faixas.Skip(iDente).Take(iAba - iDente).FirstOrDefault(f => f.Barra.StartsWith("gerber") && f.Tipo == TipoFaixa.Indicacao);
        var daAba = c.R.Faixas.Skip(iAba).Where(f => f.Tipo == TipoFaixa.Indicacao && f.Posicao.X < sx0).ToList();
        if (gerber == null || daAba.Count == 0) return;
        double hc = c.hC;
        var ys = daAba.SelectMany(f => f.Referencias.Select(r => r.Y).Append(f.Posicao.Y)).ToList();
        double lo = ys.Min() - 1.2 * hc, hi = ys.Max() + 1.2 * hc, yg = gerber.Referencias[0].Y;
        if (gerber.Posicao.Y < lo && yg < lo || gerber.Posicao.Y > hi && yg > hi) return;   // já fora da faixa da aba
        double y = hi + 0.3 * hc <= yMax ? Math.Max(hi + 0.3 * hc, (hi + yMax) / 2) : lo - 0.3 * hc >= yMin ? Math.Min(lo - 0.3 * hc, (lo + yMin) / 2) : double.NaN;
        if (double.IsNaN(y)) return;
        gerber.Referencias[0] = (gerber.Referencias[0].X, y);
        gerber.Posicao = (gerber.Posicao.X, y);
    }

    /// <summary>Forma do estribo (fechado com ganchos a 45°, U aberto com a saliência ou duplo, D72) para a relação e a descrição.</summary>
    /// <param name="largura">Largura externa (4/6 ramos: a de cada estribo igual, <see cref="ArranjoEstribos"/>); null = b − 2·cobrimento.</param>
    private static BarraTemplate FormaEstribo(ValoresTemplate v, ConfiguracaoArmadura cfg, double b, double h, double x, double y,
        double? largura = null, string nome = "estribo")
    {
        double cobL = v.Numero("CobLateral"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo");
        // 2º estágio: sobe na capa (com a nervura mais estreita que ele, D70 de 03/12/2026, fica na peça)
        double w = largura ?? b - 2 * cobL, hh = h + CapaDosEstribos(v) - cobF - cobT, phi = v.Numero("EstBitola");
        string aco = v["EstAco"];
        var bt = new BarraTemplate { Nome = nome, Bitola = phi, Aco = aco, Estribo = true, Escala = 0, Quantidade = 1 };
        if (EstriboDaPecaAberto(v))   // com a nervura estreita, sempre fechado (D70, 04/12/2026)
        {
            // pernas até a saliência acima do topo; com 2º estágio, até o topo da capa menos o cobrimento (D63, item 12)
            double hA = TopoEstribo(v, h) - cobF;
            bt.Vertices.AddRange(new[] { (x, y + hA), (x, y), (x + w, y), (x + w, y + hA) });
            bt.Formatos.AddRange(new[] { FormatoSegmento.Linha, FormatoSegmento.Linha, FormatoSegmento.Linha });
        }
        else if (EstriboDaPecaDuplo(v))
        {
            // D72: U com os dois retornos de topo na largura inteira, um sobre o outro, e um gancho a 45° em cada ponta (decisão de 03/12/2026);
            // todos os trechos contam (nenhum sobreposto) e as cotas vão no fundo, na perna esquerda (a altura toda) e no retorno de cima
            bt.Vertices.AddRange(VerticesDuplo(x, y, w, hh, phi / 10, GanchoDuplo(v, cfg)));
            bt.Formatos.AddRange(new[] { GanchoEstriboPeca, FormatoSegmento.Linha, FormatoSegmento.Linha, FormatoSegmento.Linha,
                                         FormatoSegmento.Linha, FormatoSegmento.Linha, GanchoEstriboPeca });
            bt.Cotados.Add(3); bt.Cotados.Add(4); bt.Cotados.Add(5);
        }
        else
        {
            // ganchos a 45° (decisão do engenheiro de 03/12/2026, NBR 6118 18.3.4; até então, 90°)
            var f = GeradorEstribo.FechadoPadrao(new List<(double X, double Y)> { (x, y), (x + w, y), (x + w, y + hh), (x, y + hh) }, phi, aco, cfg.Dobramento,
                                                 GanchoEstriboPeca);
            bt.Vertices.AddRange(f.Vertices.Select(p => (p.X, p.Y)));
            bt.Formatos.AddRange(f.Formatos);
            foreach (var s in f.Sobrepostos) bt.Sobrepostos.Add(s);
            foreach (var s in f.Cotados) bt.Cotados.Add(s);
        }
        return bt;
    }
}
