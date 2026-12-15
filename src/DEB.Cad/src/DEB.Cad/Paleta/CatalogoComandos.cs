using System.Collections.Generic;
using System.Linq;

namespace DEB.Cad.Paleta;

/// <summary>Um botão de comando: o rótulo, o comando ARM* que ele chama e a dica.</summary>
internal sealed class BotaoComando
{
    public string Rotulo { get; set; } = "";
    public string Cmd { get; set; } = "";
    public string Dica { get; set; } = "";
    /// <summary>Botão grande na ribbon (os mais usados de cada painel).</summary>
    public bool Grande { get; set; }
    /// <summary>Nome da lista (▾) em que o botão fica na ribbon; vazio = botão solto.</summary>
    public string Lista { get; set; } = "";
}

/// <summary>Um painel (grupo) de comandos.</summary>
internal sealed class GrupoComandos
{
    public string Titulo { get; set; } = "";
    /// <summary>Título curto do painel no painel de comandos (paleta); vazio = o mesmo.</summary>
    public string TituloPaleta { get; set; } = "";
    public List<BotaoComando> Botoes { get; } = new List<BotaoComando>();
}

/// <summary>
/// A lista única dos comandos do PCEB no CAD, por painel: a ribbon (aba PCEB) e o painel de comandos (ARMCOMANDOS) leem daqui,
/// para nunca divergirem. Proposta aprovada pelo engenheiro em 05/12/2026 (D78): os 8 grupos do painel de comandos; botões grandes
/// para os mais usados, o resto pequeno ou em listas (▾).
/// </summary>
internal static class CatalogoComandos
{
    public static readonly IReadOnlyList<GrupoComandos> Grupos = Montar();

    private static List<GrupoComandos> Montar()
    {
        GrupoComandos G(string titulo, string tituloPaleta = "") => new GrupoComandos { Titulo = titulo, TituloPaleta = tituloPaleta };
        BotaoComando B(string rotulo, string cmd, string dica, bool grande = false, string lista = "") =>
            new BotaoComando { Rotulo = rotulo, Cmd = cmd, Dica = dica, Grande = grande, Lista = lista };

        var barras = G("Barras");
        barras.Botoes.AddRange(new[]
        {
            B("Barra", "ARMBARRA", "Desenha uma barra de armadura (pontos da poligonal).", true),
            B("Converter", "ARMCONVERTER", "Converte linhas e polilinhas em barras de armadura."),
            B("Reconhecer", "ARMRECONHECER", "Reconhece armaduras desenhadas por outros programas e as converte."),
            B("Offset", "ARMOFFSET", "Armadura paralela a uma poligonal, afastada dela (ex.: o cobrimento)."),
            B("Propriedades", "ARMPROP", "Edita as propriedades das barras selecionadas."),
            B("Segmento", "ARMEDITSEG", "Edita um segmento da barra.", lista: "Editar"),
            B("Recotar", "ARMRECOTA", "Volta a cota apagada de um segmento.", lista: "Editar"),
            B("Rebater", "ARMREBATER", "Rebate a barra (desenho da barra estendida ao lado).", lista: "Editar"),
            B("Dividir", "ARMDIVIDIR", "Divide a barra com traspasse ou pelo comprimento comercial.", lista: "Editar"),
            B("Barra → polilinha", "ARMPOLILINHA", "Transforma a barra em polilinha comum (sai a descrição, as cotas, as faixas e as rebatidas).", lista: "Editar"),
            B("Textos padrão", "ARMTEXTOPADRAO", "Aplica o texto padrão às indicações selecionadas.", lista: "Editar"),
        });
        var estribos = G("Estribos", "Estribos / treliças / telas");
        estribos.Botoes.AddRange(new[]
        {
            B("Estribo", "ARMESTRIBO", "Seção → estribo rebatido e faixas.", true),
            B("Repetir estribo", "ARMESTRIBOREP", "Repete um estribo já desenhado em outra faixa."),
            B("Treliça", "ARMTRELICA", "Treliça do catálogo pelo banzo inferior (2 pontos)."),
            B("Tela", "ARMTELA", "Painel de tela soldada (2 cantos)."),
        });
        var faixas = G("Faixas e cortes", "Faixas");
        faixas.Botoes.AddRange(new[]
        {
            B("Faixa ort.", "ARMFAIXAORT", "Faixa de distribuição ortogonal.", true),
            B("Faixa ali.", "ARMFAIXAALI", "Faixa de distribuição alinhada."),
            B("Corte+cota ort.", "ARMCORTECOTAORT", "Corte com cota ortogonal.", lista: "Cortes"),
            B("Corte+cota ali.", "ARMCORTECOTAALI", "Corte com cota alinhada.", lista: "Cortes"),
            B("Corte+chamada", "ARMCORTECHAMADA", "Corte com chamada.", lista: "Cortes"),
            B("Corte em arco", "ARMCORTECHAMADAARCO", "Corte em arco com chamada.", lista: "Cortes"),
            B("Chamada", "ARMCHAMADA", "Chamada (linha de chamada com o texto da posição)."),
            B("Indicação", "ARMINDICACAO", "Indicação da barra."),
        });
        var ra = G("Relação do aço");
        ra.Botoes.AddRange(new[]
        {
            B("Inserir", "ARMRAINSERIR", "Insere a relação do aço e o resumo.", true),
            B("Atualizar", "ARMRAATUALIZAR", "Atualiza as relações do aço do desenho."),
            B("Parcial", "ARMRAPARCIAL", "Relação só com os blocos escolhidos."),
            B("Associar", "ARMRAASSOCIAR", "Associa blocos a uma relação."),
            B("Bloquear", "ARMRABLOQUEAR", "Liga/desliga o bloqueio da relação (controle de revisões)."),
            B("Corte e dobra", "ARMCORTEDOBRA", "Lista de corte e dobra ao lado do DWG (CSV e HTML)."),
        });
        var det = G("Detalhamentos");
        det.Botoes.AddRange(new[]
        {
            B("Templates", "ARMTEMPLATE", "Detalhamento por template (pilar, viga, bloco, reservatório…).", true),
            B("Criar", "ARMDETCRIAR", "Transforma a seleção num detalhamento (bloco com nome)."),
            B("Gerenciar", "ARMDETGERENCIAR", "Grade com todos os detalhamentos do desenho."),
            B("Consolos", "ARMCONSOLOS", "Catálogo de consolos padrão.", lista: "Catálogos"),
            B("Dentes", "ARMDENTES", "Catálogo de dentes Gerber padrão.", lista: "Catálogos"),
            B("Insertos", "ARMINSERTOS", "Catálogo de insertos metálicos padrão.", lista: "Catálogos"),
            B("Reservatório", "ARMRESERVATORIO", "Reservatório pelo template, a partir do desenho de formas."),
            B("Importar templ.", "ARMTEMPLATEIMPORTAR", "Traz os modelos de um arquivo para o template.", lista: "Modelos"),
            B("Exportar templ.", "ARMTEMPLATEEXPORTAR", "Salva uma cópia dos modelos de um template.", lista: "Modelos"),
        });
        var vigas = G("Vigas");
        vigas.Botoes.AddRange(new[]
        {
            B("Janela de viga", "ARMVIGAJANELA", "Janela de análise e detalhamento das vigas pré-moldadas.", true),
            B("Análise de viga", "ARMVIGAANALISE", "Análise da viga no desenho (tabelas, memória e viga armada)."),
            B("Atualizar viga", "ARMVIGAATUALIZAR", "Aplica os valores editados na paleta Viga."),
            B("Copiar viga", "ARMVIGACOPIAR", "Copia a viga com os mesmos valores para outro ponto."),
        });
        var pilares = G("Pilares");
        pilares.Botoes.Add(B("Janela de pilar", "ARMPILARJANELA", "Janela de análise e detalhamento dos pilares pré-moldados.", true));
        var geral = G("Geral");
        geral.Botoes.AddRange(new[]
        {
            B("Configuração", "ARMCONFIG", "Configurações do PCEB.", true),
            B("Paleta prop.", "ARMPALETA", "Mostra/esconde a paleta de propriedades."),
            B("Prop. rápida", "ARMPALETARAPIDA", "Propriedades rápidas ao lado do cursor."),
            B("Unidades", "ARMUNIDADES", "Unidades do desenho e da apresentação."),
            B("Layers", "ARMLAYERS", "Aplica o padrão de layers (layers.csv)."),
            B("Importar .cad", "ARMIMPORTARCAD", "Importa um arquivo .cad.", lista: "Arquivos"),
            B("Importar peças", "ARMIMPORTARPECAS", "Importa as peças de outro programa.", lista: "Arquivos"),
            B("PDFs em lote", "ARMPDFLOTE", "Gera os PDFs das folhas em lote.", lista: "Arquivos"),
            B("Aceites", "ARMACEITES", "Aceites e pendências das verificações da obra.", lista: "Arquivos"),
            B("Quadro verif.", "ARMQUADROVERIF", "Quadro-resumo das verificações de um grupo.", lista: "Arquivos"),
            B("Sobre", "ARMSOBRE", "Versão e informações do PCEB."),
        });
        return new List<GrupoComandos> { barras, estribos, faixas, ra, det, vigas, pilares, geral };
    }

    /// <summary>Todos os botões, na ordem.</summary>
    public static IEnumerable<BotaoComando> Todos => Grupos.SelectMany(g => g.Botoes);
}
