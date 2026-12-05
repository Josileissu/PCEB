using System.Reflection;
using Autodesk.Revit.UI;
using DEB.Revit.Commands;
using DEB.Revit.Tools;
using DEB.Revit.UI;

namespace DEB.Revit
{
    /// <summary>
    /// Ponto de entrada do plugin: cria a aba "Detalhador Estrutural Brasileiro" no Ribbon.
    /// </summary>
    public class App : IExternalApplication
    {
        public const string TabName = "Detalhador Estrutural Brasileiro";

        public Result OnStartup(UIControlledApplication application)
        {
            try { application.CreateRibbonTab(TabName); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* aba já existe */ }

            RibbonPanel panel = application.CreateRibbonPanel(TabName, "Peças estruturais");
            string dll = Assembly.GetExecutingAssembly().Location;

            var detalhar = new PushButtonData("SD_DetalharPeca", "Detalhar\npeça", dll, typeof(DetailPieceCommand).FullName)
            {
                ToolTip = "Gera o detalhamento da peça selecionada: assembly, elevações, cortes, cotas e folha.",
                LongDescription =
                    "Selecione uma ou mais vigas / pilares (moldados in loco ou pré-fabricados) e clique. " +
                    "Para cada peça é criado um assembly alinhado ao eixo da peça, com elevações, cortes transversais, " +
                    "vista 3D, lista de peças, cotas gerais e uma folha montada automaticamente.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "DP"),
                Image = IconFactory.Create(16, "D")
            };
            panel.AddItem(detalhar);

            var config = new PushButtonData("SD_Configurar", "Configurar", dll, typeof(OpenConfigCommand).FullName)
            {
                ToolTip = "Abre o arquivo de configuração (escalas, templates de vista, carimbo, margens da folha).",
                LargeImage = IconFactory.Create(32, "⚙"),
                Image = IconFactory.Create(16, "⚙")
            };
            panel.AddItem(config);

            var cfgProjeto = new PushButtonData("DEB_ConfiguracaoProjeto", "Configuração\ndo projeto", dll, typeof(ConfiguracaoProjetoCommand).FullName)
            {
                ToolTip = "Normas, coeficientes, materiais, durabilidade, unidades e bitolas do projeto (D45): padrão do escritório e do projeto.",
                LongDescription = "O escritório fica num arquivo comum ao CAD; o projeto fica gravado dentro do modelo. Valor fora da norma é aceito com justificativa, que sai no memorial.",
                LargeImage = IconFactory.Create(32, "⚖"),
                Image = IconFactory.Create(16, "⚖")
            };
            panel.AddItem(cfgProjeto);

            var parametros = new PushButtonData("DEB_ParametrosPceb", "Parâmetros\ndo PCEB", dll, typeof(ParametrosPcebCommand).FullName)
            {
                ToolTip = "Cria no projeto os parâmetros compartilhados que o PCEB usa: armaduras, formas, cargas das vigas e cargas e tipo das lajes (análise).",
                LongDescription = "Mostra o que falta antes de criar. GUIDs fixos: os mesmos em todos os projetos e nas famílias de anotação; os que já existem não mudam.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "⊞"),
                Image = IconFactory.Create(16, "⊞")
            };
            panel.AddItem(parametros);

            var bibLig = new PushButtonData("DEB_BibliotecaLigacoes", "Biblioteca de\nligações", dll, typeof(BibliotecaLigacoesCommand).FullName)
            {
                ToolTip = "Ligações metálicas parametrizadas do PCEB e do escritório (D49): chapa de alma, cantoneira dupla, chapa de topo e placa de base.",
                LongDescription = "As do PCEB vêm com o programa; o escritório edita, cria e grava as suas num arquivo comum ao CAD e ao Revit. A análise usa a primeira de cada tipo e verifica pela NBR 8800:2024.",
                LargeImage = IconFactory.Create(32, "⛓"),
                Image = IconFactory.Create(16, "⛓")
            };
            panel.AddItem(bibLig);

            var modLig = new PushButtonData("DEB_ModelarLigacoes", "Modelar\nligações", dll, typeof(ModelarLigacoesCommand).FullName)
            {
                ToolTip = "Verifica e modela as ligações das peças de aço (D49) com as famílias PCEB: chapas, parafusos e chumbadores.",
                LongDescription = "Usa a biblioteca de ligações e a NBR 8800:2024; mostra o resumo antes de criar. Cada ligação vira um grupo \"PCEB <id>\"; rodar de novo atualiza.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "⚙"),
                Image = IconFactory.Create(16, "⚙")
            };
            panel.AddItem(modLig);
            var muro = new PushButtonData("DEB_MuroArrimo", "Muro de\narrimo", dll, typeof(MuroArrimoCommand).FullName)
            {
                ToolTip = "Muro de arrimo em balanço (D47): empuxo (Rankine ou Coulomb), tombamento, deslizamento, tensões e capacidade de carga, armaduras do fuste, do talão e da ponta.",
                LongDescription = "Selecione a parede do muro (a sapata corrida dela dá a ponta e o talão; o solo fica do lado do talão). Sem parede, a janela abre só para cálculo. \"Aplicar ao elemento\" grava os dados na parede.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "◣"),
                Image = IconFactory.Create(16, "◣")
            };
            panel.AddItem(muro);

            var diag = new PushButtonData("SD_Diagnostico", "Diagnóstico", dll, typeof(DiagnosticsCommand).FullName)
            {
                ToolTip = "Grava um levantamento do modelo (pilares, vigas, consolos, contatos entre peças) para análise.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "?"),
                Image = IconFactory.Create(16, "?")
            };
            panel.AddItem(diag);

            RibbonPanel precast = application.CreateRibbonPanel(TabName, "Pré-moldados");
            var pilares = new PushButtonData("SD_PilaresPM", "Pilares\npré-moldados", dll, typeof(PrecastColumnsCommand).FullName)
            {
                ToolTip = "Pré-visualiza todos os pilares pré-moldados (com consolos), agrupa as peças iguais e gera armaduras e detalhamento.",
                LongDescription =
                    "Levanta os pilares da obra e os consolos encostados neles (inclusive consolos aninhados nas famílias de viga), " +
                    "agrupa as peças iguais, mesmo giradas, e abre uma janela para escolher a armadura de cada grupo: longitudinal, " +
                    "estribos por zonas, tirante e costura dos consolos, alças de içamento e insertos. Depois arma todos os pilares, " +
                    "cria os assemblies (pilar + consolos + armaduras) e uma folha por peça.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "PM"),
                Image = IconFactory.Create(16, "P")
            };
            precast.AddItem(pilares);

            var vigas = new PushButtonData("DEB_VigasPM", "Vigas\npré-moldadas", dll, typeof(PrecastBeamsCommand).FullName)
            {
                ToolTip = "Calcula as vigas pré-moldadas de concreto armado (biapoiadas) pelas cargas digitadas, propõe a armadura e arma no Revit.",
                LongDescription =
                    "Levanta as vigas da obra (o mesmo levantamento do \"Conferir peças\"), agrupa as iguais e lê as cargas digitadas nos " +
                    "parâmetros PCEB_ da viga (permanente, variável e concentradas; o peso próprio é calculado). Calcula flexão, cortante, " +
                    "dente Gerber, içamento, flecha e fissuras (NBR 6118 / NBR 9062), propõe a armadura no padrão do escritório e, no aceite, " +
                    "cria as barras, a montagem, as vistas e as tabelas de aço. O relatório de cálculo de cada grupo vai para \"Relatórios PCEB\".",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "VM"),
                Image = IconFactory.Create(16, "V")
            };
            precast.AddItem(vigas);

            var janelaViga = new PushButtonData("DEB_JanelaAnaliseViga", "Análise\nde viga", dll, typeof(JanelaAnaliseVigaCommand).FullName)
            {
                ToolTip = "Janela de análise de viga (a mesma do CAD): cargas, modelos rotulado e semirrígido, protensão por grupo de cordoalhas, folha, 3D e relatório.",
                LongDescription =
                    "Lista as vigas pré-moldadas do modelo (o levantamento de \"Vigas pré-moldadas\") e calcula no núcleo do PCEB, como no CAD (ARMVIGAJANELA): " +
                    "análise com as ligações rotulada e semirrígida, concreto armado ou protensão por pré-tração, a folha do detalhamento proposto, " +
                    "seções, 3D e o relatório. Não escreve no modelo (para armar, use \"Vigas pré-moldadas\").",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "AV"),
                Image = IconFactory.Create(16, "A")
            };
            precast.AddItem(janelaViga);

            var janelaPilar = new PushButtonData("DEB_JanelaAnalisePilar", "Análise\nde pilar", dll, typeof(JanelaAnalisePilarCommand).FullName)
            {
                ToolTip = "Janela de análise de pilar pré-moldado (a mesma do CAD): 2ª ordem pelo método geral, armadura, consolos, fases, incêndio, emenda, protensão, cálice e ligações.",
                LongDescription =
                    "Lista os pilares pré-moldados do modelo (o levantamento do \"Conferir peças\") e calcula no núcleo do PCEB, como no CAD (ARMPILARJANELA). " +
                    "Travamentos e cargas são digitados na janela, que guarda a lista por projeto fora do modelo. Não escreve no modelo (para armar, use \"Pilares pré-moldados\").",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "AP"),
                Image = IconFactory.Create(16, "P")
            };
            precast.AddItem(janelaPilar);

            var analitico = new PushButtonData("DEB_ModeloAnalitico", "Modelo de\nanálise", dll, typeof(ModeloAnaliticoCommand).FullName)
            {
                ToolTip = "Monta pilares, vigas e ligações por consolo como objetos (D46), analisa e mostra na janela do PCEB: 3D, deformada, diagramas e mapa de cores.",
                LongDescription = "O modelo é do PCEB (não escreve no Revit). Cada barra guarda o dono (pilar, viga ou ligação). Consolo = barra rígida até o ponto de apoio; aparelho de apoio = mola pela rigidez do elastômero.",
                LargeImage = IconFactory.Create(32, "⌗"),
                Image = IconFactory.Create(16, "⌗")
            };
            precast.AddItem(analitico);

            var conferir = new PushButtonData("DEB_ConferirPecas", "Conferir\npeças", dll, typeof(ReviewPiecesCommand).FullName)
            {
                ToolTip = "Confere vigas e pilares antes de exportar: seção medida na geometria × nome do tipo, trechos e seções cotadas.",
                LongDescription =
                    "Cada peça é cortada ao longo do eixo (viga) ou da altura (pilar) em trechos de seção constante — dentes, abas de laje " +
                    "e de escada, trechos sem apoio. A janela mostra os grupos de peças iguais pela geometria, o tipo do Revit, a situação " +
                    "(ok, atenção, seção que o CAD ainda não desenha), a elevação com os trechos e as seções em escala com as cotas. " +
                    "Não altera o modelo.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "CF"),
                Image = IconFactory.Create(16, "F")
            };
            precast.AddItem(conferir);

            var exportar = new PushButtonData("DEB_ExportarPecas", "Exportar\npara o CAD", dll, typeof(ExportPiecesCommand).FullName)
            {
                ToolTip = "Grava os grupos de pilares e vigas pré-moldados iguais num arquivo .json para detalhar no CAD (ARMIMPORTARPECAS).",
                LongDescription =
                    "Usa o mesmo levantamento do botão \"Pilares pré-moldados\" (peças iguais ou giradas = mesmo grupo) e grava, por " +
                    "grupo: seção, comprimento, cota da base, níveis, embutimento e consolos; e as vigas pré-moldadas (seção, comprimento, " +
                    "dentes Gerber; invertidas = iguais). No GstarCAD/AutoCAD, o ARMIMPORTARPECAS gera um detalhamento por grupo pelos " +
                    "templates do pilar e da viga pré-moldados. Não altera o modelo.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "CAD"),
                Image = IconFactory.Create(16, "C")
            };
            precast.AddItem(exportar);

            var lajeAlveolar = new PushButtonData("DEB_PaginarLajeAlveolar", "Paginar laje\nalveolar", dll, typeof(LajeAlveolar.PaginarLajeAlveolarCommand).FullName)
            {
                ToolTip = "Pagina os pisos selecionados em painéis alveolares (módulo, ajustes, aberturas, pilares, faixas maciças) e insere os painéis no modelo.",
                LongDescription =
                    "Lê o contorno e os furos do croqui de cada piso, o sentido do vão, as vigas em volta (alma e aba medidas na geometria) e os " +
                    "pilares; distribui os painéis pela estratégia escolhida (aberturas primeiro, melhor distribuição ou de um lado), mostra a prévia " +
                    "com os avisos e, ao confirmar, insere os painéis (família de quadro estrutural escolhida), as faixas maciças e, se ligados, a capa, " +
                    "as chaves de cisalhamento e os tirantes dos suportes de instalações. Marca, etapa de concretagem e relatório no fim.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "LA"),
                Image = IconFactory.Create(16, "L")
            };
            precast.AddItem(lajeAlveolar);

            RibbonPanel concreto = application.CreateRibbonPanel(TabName, "Concreto armado");
            var escada = new PushButtonData("DEB_Escada", "Escada", dll, typeof(EscadaCommand).FullName)
            {
                ToolTip = "Escada em laje armada longitudinalmente: calcula, confere por elementos finitos, cria a escada no modelo e arma.",
                LongDescription =
                    "Selecione as duas vigas (ou lajes) de apoio — a de baixo e a de cima — e clique; sem seleção, clique o eixo do apoio inferior " +
                    "e o sentido de subida numa planta. A janela calcula a escada (geometria, cargas, momento, cortante, normal, reações, flecha e " +
                    "fissuras pela NBR 6118), propõe a armadura com as barras cruzadas na quina do patamar e confere os esforços pelo OpenSees e pelo " +
                    "CalculiX, se instalados. No aceite, a escada entra como família PCEB (modelo genérico que aceita armadura) com as barras.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "ES"),
                Image = IconFactory.Create(16, "E")
            };
            concreto.AddItem(escada);
            var escadaLU = new PushButtonData("DEB_EscadaLU", "Escada L/U", dll, typeof(ConjuntoEscadaCommand).FullName)
            {
                ToolTip = "Escada em L ou U montada por peças (lances, patamar e viga do patamar), no local ou pré-moldada.",
                LongDescription =
                    "Clique o eixo do apoio de baixo do 1º lance e o sentido de subida numa planta. A janela monta o arranjo (em U com o patamar como " +
                    "peça e a viga do patamar, em L ou em linha com o patamar de um lance sobre o do outro), deixa editar cada peça, passa as reações de " +
                    "uma peça para a outra e calcula a viga do patamar. No aceite, cria todas as peças com as barras.",
                AvailabilityClassName = typeof(ProjectOnlyAvailability).FullName,
                LargeImage = IconFactory.Create(32, "LU"),
                Image = IconFactory.Create(16, "U")
            };
            concreto.AddItem(escadaLU);

            AddToolsPanel(application, dll);
            AddFormasPanel(application, dll);

            AutoRun.Register(application);
            return Result.Succeeded;
        }

        /// <summary>Painel "Ferramentas": os scripts do escritório (Revit_Suelio) transformados em comandos do DEB.</summary>
        private static void AddToolsPanel(UIControlledApplication application, string dll)
        {
            RibbonPanel tools = application.CreateRibbonPanel(TabName, "Ferramentas");
            string projectOnly = typeof(ProjectOnlyAvailability).FullName;
            PushButtonData Btn(string id, string text, System.Type cmd, string tip, string icon) => new PushButtonData(id, text, dll, cmd.FullName)
            {
                ToolTip = tip,
                AvailabilityClassName = projectOnly,
                LargeImage = IconFactory.Create(32, icon),
                Image = IconFactory.Create(16, icon.Substring(0, 1))
            };

            var renumber = (PulldownButton)tools.AddItem(new PulldownButtonData("DEB_Renumerar", "Renumerar\nmarcas")
            {
                ToolTip = "Renumera as marcas das peças selecionadas (soltas ou em grupos), de cima para baixo e da esquerda para a direita.",
                LargeImage = IconFactory.Create(32, "N#"),
                Image = IconFactory.Create(16, "N")
            });
            const string orderTip = " Selecione as peças ou grupos e informe prefixo e número inicial.";
            renumber.AddPushButton(Btn("DEB_RenPilares", "Pilares", typeof(RenumberColumnsCommand), "Pilares em linhas pelo canto superior esquerdo do croqui (tolerância 0,50 m)." + orderTip, "P"));
            renumber.AddPushButton(Btn("DEB_RenVigas", "Vigas", typeof(RenumberBeamsCommand), "Horizontais (cima → baixo), depois verticais (esquerda → direita), depois inclinadas." + orderTip, "V"));
            renumber.AddPushButton(Btn("DEB_RenLajes", "Lajes", typeof(RenumberSlabsCommand), "Linhas pela sobreposição em Y (≥ 50 % da laje), cada uma da esquerda para a direita." + orderTip, "L"));
            renumber.AddPushButton(Btn("DEB_RenFundacoes", "Fundações", typeof(RenumberFoundationsCommand), "Fundações em linhas pelo canto superior esquerdo do croqui (tolerância 0,50 m)." + orderTip, "F"));
            renumber.AddPushButton(Btn("DEB_RenParedes", "Paredes", typeof(RenumberWallsCommand), "Horizontais, depois verticais, depois inclinadas; faixas de 0,50 m de cima para baixo." + orderTip, "W"));
            renumber.AddPushButton(Btn("DEB_RenPecas", "Peças (qualquer)", typeof(RenumberPiecesCommand), "Qualquer elemento com marca editável, em linhas pelo canto superior esquerdo." + orderTip, "*"));

            tools.AddItem(Btn("DEB_SelMarca", "Selecionar\npor marca", typeof(SelectByMarkCommand),
                "Seleciona pilares, fundações, vigas, lajes ou paredes pela marca (começa com, contém, igual, expressão regular).", "S"));
            tools.AddItem(Btn("DEB_Material", "Alterar\nmaterial", typeof(ChangeMaterialCommand),
                "Grava o material escolhido nos tipos de pilares e/ou vigas (padrão: Concreto - Pré-Moldado - C40).", "M"));
            tools.AddItem(Btn("DEB_ExportCsv", "Exportar\nCSV", typeof(ExportCsvCommand),
                "Exporta parâmetros, BuiltInParameters e geometria das peças para 6 arquivos CSV.", "CSV"));

            var copy = (PulldownButton)tools.AddItem(new PulldownButtonData("DEB_Copiar", "Copiar de\noutro arquivo")
            {
                ToolTip = "Copia elementos de outro .rvt para o projeto atual, na mesma posição.",
                LargeImage = IconFactory.Create(32, "⇄"),
                Image = IconFactory.Create(16, "⇄")
            });
            copy.AddPushButton(Btn("DEB_CopFundacoes", "Fundações", typeof(CopyFoundationsCommand), "Fundações, sapatas corridas e montagens com fundações de outro arquivo.", "F"));
            copy.AddPushButton(Btn("DEB_CopMontagens", "Montagens com vistas", typeof(CopyAssembliesCommand), "Montagens com membros, vistas da montagem e folhas de outro arquivo.", "A"));
        }

        /// <summary>Painel "Formas" (D25): pranchas de locação e de montagem — dados SD_, cargas por CSV, plantas anotadas, tabelas e folhas.</summary>
        private static void AddFormasPanel(UIControlledApplication application, string dll)
        {
            RibbonPanel formas = application.CreateRibbonPanel(TabName, "Formas");
            string projectOnly = typeof(ProjectOnlyAvailability).FullName;
            PushButtonData Btn(string id, string text, System.Type cmd, string tip, string longTip, string icon) => new PushButtonData(id, text, dll, cmd.FullName)
            {
                ToolTip = tip,
                LongDescription = longTip,
                AvailabilityClassName = projectOnly,
                LargeImage = IconFactory.Create(32, icon),
                Image = IconFactory.Create(16, icon.Substring(0, 1))
            };
            formas.AddItem(Btn("DEB_FormasDados", "Atualizar\ndados", typeof(Formas.AtualizarDadosFormasCommand),
                "Cria os parâmetros SD_ das pranchas de formas e grava os textos calculados (seção, níveis, comprimento, elevação, dados das lajes).",
                "Pilares: PCEB_Secao, PCEB_NivelTopo, PCEB_NivelTopoBloco, PCEB_NivelBase (\"12,00 m (907,80)\") e PCEB_ComprimentoTotal. Vigas: PCEB_Secao e " +
                "PCEB_Elevacao (\"e=-29.5\"). Lajes com marca: altura, elevação, nível, tipo e peso próprio (estes dois só se vazios). Esforços, " +
                "sobrecargas e observações digitados nunca são alterados. Rode de novo depois de mexer no modelo.", "D"));
            formas.AddItem(Btn("DEB_FormasCargas", "Cargas\n(CSV)", typeof(Formas.CargasCsvFormasCommand),
                "Importa ou exporta os esforços na fundação dos pilares (Marca;Fz_Max;Fz_Min;Mx_Pos;…;Fy_Neg).",
                "Importar grava os valores nos pilares com a mesma marca (vírgula ou ponto decimal; célula vazia não altera) e lista as marcas " +
                "que não existem no modelo. Exportar grava os valores do modelo no mesmo formato.", "CSV"));
            formas.AddItem(Btn("DEB_FormasLocacao", "Planta de\nlocação", typeof(Formas.PlantaLocacaoCommand),
                "Planta de locação do nível em 1:50: cotas de eixos, identificadores de pilares e fundações, tabela de cargas na fundação e folha.",
                "As famílias de identificador e os nomes vêm da seção \"Formas\" do padrão PCEB-FORMAS-A0 (Configurar). Rodar de novo atualiza o " +
                "que o comando criou, sem duplicar.", "LO"));
            formas.AddItem(Btn("DEB_FormasMontagem", "Planta de\nmontagem", typeof(Formas.PlantaMontagemCommand),
                "Planta de montagem do pavimento em 1:50: cotas de eixos, identificadores de pilares, vigas e lajes, sentido do vão, tabela de lajes e folha.",
                "As famílias de identificador e os nomes vêm da seção \"Formas\" do padrão PCEB-FORMAS-A0. Rodar de novo atualiza o que o comando " +
                "criou, sem duplicar.", "MO"));
            formas.AddItem(Btn("DEB_FormasPaginacao", "Paginação\ndas lajes", typeof(Formas.PlantaPaginacaoCommand),
                "Planta de paginação das lajes alveolares do pavimento: painéis identificados, tabela dos painéis, nota dos furos e folha.",
                "Painéis = quadro estrutural com a marca do filtro de painéis (padrão: começa com L). Rodar de novo atualiza sem duplicar.", "PG"));
            formas.AddItem(Btn("DEB_FormasCortes", "Cortes e\nelevações", typeof(Formas.CortesFormasCommand),
                "Cria (ou atualiza) um corte por direção entre os eixos centrais e as quatro elevações da estrutura, com identificadores e folhas.",
                "Os cortes que já existem no modelo não são alterados; os do comando são reaproveitados ao rodar de novo.", "CT"));
            formas.AddItem(Btn("DEB_FormasSecoes", "Seções\nconsideradas", typeof(Formas.SecoesFormasCommand),
                "Folha com as seções de vigas e pilares usadas no modelo (tabela por tipo: seção, quantidade, material).",
                "Usa PCEB_Secao gravado pelo \"Atualizar dados\".", "SC"));
            formas.AddItem(Btn("DEB_FormasAnotarCorte", "Anotar\ncorte", typeof(Formas.AnotarCorteCommand),
                "Cota, nomeia e põe cotas de nível no corte ativo (ou nos cortes escolhidos), no padrão do escritório: geral, caixa de elevador ou escada.",
                "Só o que está cortado ou visível é anotado (peça escondida atrás de outra ou de fase posterior fica de fora). Rodar de novo refaz " +
                "as cotas do comando; o que foi feito à mão não é tocado.", "AC"));
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
