using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DEB.Core.Modelo;

/// <summary>Tipos de faixa de armadura (seção 2.3).</summary>
public enum TipoFaixa
{
    Ortogonal = 0,
    Alinhada = 1,
    CorteCotaOrtogonal = 2,
    CorteCotaAlinhada = 3,
    CorteChamada = 4,
    CorteChamadaArco = 5,
    Chamada = 6,
    Indicacao = 7,
}

/// <summary>Regra para a quantidade de barras numa faixa (configurável).</summary>
public enum ModoQuantidadeFaixa
{
    /// <summary>n = ⌊(L − 2·e0)/s⌋ + 1</summary>
    PisoMaisUm = 0,
    /// <summary>n = ⌈(L − 2·e0)/s⌉ + 1</summary>
    TetoMaisUm = 1,
    /// <summary>n = ⌈(L − 2·e0)/s⌉</summary>
    Teto = 2,
}

/// <summary>Dados de uma faixa, gravados na entidade principal dela (cota ou texto).</summary>
public sealed class DadosFaixa
{
    public TipoFaixa Tipo { get; set; }
    /// <summary>Handle (hex) da barra.</summary>
    public string HandleBarra { get; set; } = "";
    /// <summary>Espaçamento em cm.</summary>
    public double Espacamento { get; set; } = 15;
    /// <summary>Espaçamento inicial como fração do espaçamento (0 a 1).</summary>
    public double EspacamentoInicial { get; set; }
    /// <summary>
    /// Afastamento (cm) da primeira barra ao início da faixa (P1). 0 = vale o <see cref="EspacamentoInicial"/> (fração).
    /// A cota mede a peça inteira e as barras ficam entre os afastamentos (pedido do usuário, 20/11/2026).
    /// </summary>
    public double AfastamentoInicial { get; set; }
    /// <summary>Afastamento (cm) da última barra ao fim da faixa (P2). 0 = vale o <see cref="EspacamentoInicial"/> (fração).</summary>
    public double AfastamentoFinal { get; set; }

    /// <summary>Trechos sem barra no início e no fim da faixa, em cm: o afastamento digitado ou, sem ele, a fração do espaçamento.</summary>
    public (double Inicial, double Final) AfastamentosCm()
    {
        double e0 = Math.Max(0, Math.Min(1, EspacamentoInicial)) * Math.Max(0, Espacamento);
        return (AfastamentoInicial > 0 ? AfastamentoInicial : e0, AfastamentoFinal > 0 ? AfastamentoFinal : e0);
    }
    /// <summary>Quantidade: calculada (faixas com comprimento) ou digitada (Chamada).</summary>
    public int Quantidade { get; set; }
    /// <summary>Lado do corte: +1 à esquerda da linha base (p1→p2), −1 à direita.</summary>
    public int LadoCorte { get; set; } = 1;
    /// <summary>Ponto da linha base (corte e chamada / chamada / indicação): coordenadas do desenho.</summary>
    public double P1X { get; set; }
    public double P1Y { get; set; }
    public double P2X { get; set; }
    public double P2Y { get; set; }
    /// <summary>Corte e chamada: onde a chamada encosta (0 início, 1 centro, 2 fim).</summary>
    public int PontoChamada { get; set; } = 1;
    /// <summary>Arco (corte e chamada em arco): centro, raio, ângulos inicial/final (rad).</summary>
    public double CX { get; set; }
    public double CY { get; set; }
    public double Raio { get; set; }
    public double AnguloIni { get; set; }
    public double AnguloFim { get; set; }
    /// <summary>Pontos de referência das chamadas (Chamada/Indicação).</summary>
    public List<(double X, double Y)> Referencias { get; set; } = new List<(double, double)>();
    /// <summary>Handles das partes: círculos do corte e linhas de chamada.</summary>
    public List<string> Partes { get; set; } = new List<string>();
    /// <summary>
    /// Escala da faixa (1:n) para textos, cota e círculos do corte; 0 = a da barra. Permite distribuir
    /// numa seção 1:25 a barra desenhada numa elevação 1:50 (pedido do usuário, 2026-10-27).
    /// </summary>
    public double Escala { get; set; }

    /// <summary>Chamada, indicação e corte+chamada: oculta as linhas de chamada (os pontos ficam guardados).</summary>
    public bool OcultarLinhas { get; set; }
    /// <summary>
    /// Chamada/indicação com patamar (padrão do escritório, P56): as linhas das barras se encontram num ponto ao lado do texto
    /// e um trecho horizontal liga esse ponto ao texto ("N12 ——").
    /// </summary>
    public bool Patamar { get; set; }

    /// <summary>
    /// Linhas de chamada apagadas pelo usuário (índice da referência; corte+chamada = 0): não são recriadas
    /// até ele voltar "Mostrar linha de chamada" para Sim (pedido do usuário, 2026-10-27).
    /// </summary>
    public List<int> LinhasApagadas { get; set; } = new List<int>();

    /// <summary>Quebras de linha que o usuário deu no texto da faixa (depois da palavra k; ver QuebrasTexto).</summary>
    public List<int> Quebras { get; set; } = new List<int>();

    /// <summary>
    /// Pontas junto ao texto que o usuário pôs à mão (índice da linha; deslocamento em relação ao ponto de inserção do texto,
    /// XData "PFI/PFX/PFY"). Sem registro, a ponta fica ao lado do texto, calculada. Pedido do usuário (27/11/2026): as linhas de
    /// chamada ficavam travadas no texto — a ponta e a seta voltavam ao lugar calculado a cada atualização.
    /// </summary>
    public List<(int Indice, double Dx, double Dy)> PontasNoTexto { get; set; } = new List<(int, double, double)>();

    /// <summary>Ponta junto ao texto posta à mão para a linha <paramref name="indice"/> (deslocamento a partir do texto), ou null.</summary>
    public (double Dx, double Dy)? PontaNoTexto(int indice)
    {
        foreach (var p in PontasNoTexto) if (p.Indice == indice) return (p.Dx, p.Dy);
        return null;
    }

    /// <summary>
    /// Linha de chamada editada à mão (grips, STRETCH…): a ponta do lado da barra passa a ser a referência dela (chamada e
    /// indicação) e a ponta do lado do texto, se saiu do lugar esperado, fica guardada em relação ao texto. Pontos em
    /// coordenadas do desenho; <paramref name="fimEsperado"/> = onde o plugin desenharia a ponta junto ao texto.
    /// Retorna se algo mudou. Linhas de patamar (índice ≥ 1000) e o lado do corte (círculo) continuam calculados.
    /// </summary>
    public bool RegistrarLinhaEditada(int indice, (double X, double Y) inicio, (double X, double Y) fim,
        (double X, double Y) fimEsperado, (double X, double Y) texto, double tolerancia = 1e-6)
    {
        if (indice < 0 || indice >= 1000) return false;
        bool Longe((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) > tolerancia || Math.Abs(a.Y - b.Y) > tolerancia;
        bool mudou = false;
        if ((Tipo == TipoFaixa.Chamada || Tipo == TipoFaixa.Indicacao) && indice < Referencias.Count && Longe(inicio, Referencias[indice]))
        {
            Referencias[indice] = inicio;
            mudou = true;
        }
        if (Longe(fim, fimEsperado))
        {
            PontasNoTexto.RemoveAll(p => p.Indice == indice);
            PontasNoTexto.Add((indice, fim.X - texto.X, fim.Y - texto.Y));
            mudou = true;
        }
        return mudou;
    }

    /// <summary>
    /// Repetições da faixa (ex.: a mesma distribuição em 2 camadas): a quantidade que ela soma na barra é
    /// multiplicada, e o texto vira "2x11 N1 …" como a descrição da barra (pedido do usuário, 2026-10-27).
    /// </summary>
    public int Repeticoes { get; set; } = 1;

    /// <summary>
    /// Âncoras da última atualização (faixas de texto): posição do texto e centro do 1º círculo do corte. Se o conjunto
    /// inteiro aparece deslocado (EXPLODE de detalhamento, edição do bloco no lugar, MOVE de tudo), os pontos guardados
    /// (linha base, arco, referências) andam junto — antes as chamadas iam para as coordenadas do bloco.
    /// </summary>
    public bool TemAncora { get; set; }
    public double AncoraX { get; set; }
    public double AncoraY { get; set; }
    public bool TemCirculo0 { get; set; }
    public double Circulo0X { get; set; }
    public double Circulo0Y { get; set; }

    /// <summary>Desloca todos os pontos guardados (linha base, centro do arco, referências e âncoras).</summary>
    public void Deslocar(double dx, double dy)
    {
        P1X += dx; P1Y += dy; P2X += dx; P2Y += dy;
        if (Raio > 0) { CX += dx; CY += dy; }
        Referencias = Referencias.Select(r => (r.X + dx, r.Y + dy)).ToList();
        if (TemAncora) { AncoraX += dx; AncoraY += dy; }
        if (TemCirculo0) { Circulo0X += dx; Circulo0Y += dy; }
    }

    /// <summary>
    /// MATCHPROP entre faixas, indicações e chamadas (pedido do usuário, 2026-11-05): copia as opções (escala, campos do
    /// texto, patamar, linhas, repetições) e, entre faixas de distribuição, o espaçamento. Nunca copia a barra dona, o tipo,
    /// os pontos (linha base, arco, referências) nem as partes desenhadas.
    /// </summary>
    public void CopiarPropriedadesDe(DadosFaixa o)
    {
        if (o == null || ReferenceEquals(o, this)) return;
        Escala = o.Escala;
        Repeticoes = o.Repeticoes;
        // campos do texto pelo nome único (na indicação vão para os "Indicar…"); a chamada não mostra diâmetro/espaçamento
        QuantidadeNoTexto = o.QuantidadeNoTexto;
        MostrarPosicao = o.MostrarPosicao;
        if (o.TextoTemDiametroEspacamento && TextoTemDiametroEspacamento)
        {
            DiametroNoTexto = o.DiametroNoTexto;
            EspacamentoNoTexto = o.EspacamentoNoTexto;
        }
        if (o.TemCota && TemCota) { MostrarComprimento = o.MostrarComprimento; LadoChamada = o.LadoChamada; }
        if (o.TemLinhasDeChamada && TemLinhasDeChamada)
        {
            OcultarLinhas = o.OcultarLinhas;
            Patamar = o.Patamar;
        }
        // distribuição (cota/corte): espaçamento; quantidade digitada: só entre chamadas, e entre indicações
        bool distribui = Tipo != TipoFaixa.Chamada && Tipo != TipoFaixa.Indicacao;
        bool origemDistribui = o.Tipo != TipoFaixa.Chamada && o.Tipo != TipoFaixa.Indicacao;
        if (distribui && origemDistribui)
        {
            Espacamento = o.Espacamento;
            EspacamentoInicial = o.EspacamentoInicial;
            AfastamentoInicial = o.AfastamentoInicial;
            AfastamentoFinal = o.AfastamentoFinal;
        }
        else if (Tipo == o.Tipo && (Tipo == TipoFaixa.Chamada || Tipo == TipoFaixa.Indicacao))
            Quantidade = o.Quantidade;
    }

    /// <summary>
    /// Diâmetro no texto ao CRIAR a faixa: as faixas em cota ortogonal e alinhada nascem sem ele (pedido do usuário,
    /// 2026-11-05); as outras, com ele. Não muda as faixas existentes (o padrão da classe continua ligado).
    /// </summary>
    public static bool MostrarDiametroAoCriar(TipoFaixa tipo) => tipo != TipoFaixa.Ortogonal && tipo != TipoFaixa.Alinhada;

    /// <summary>Quantidade que a faixa soma na barra (com as repetições).</summary>
    public int QuantidadeTotal => SomaQuantidade ? Math.Max(0, Quantidade) * Math.Max(1, Repeticoes) : 0;

    /// <summary>Quantidade que a faixa soma numa barra com <paramref name="repeticoesBarra"/> repetições (ver <see cref="RepeticoesQueSomam"/>).</summary>
    public int QuantidadeNaBarra(int repeticoesBarra) =>
        SomaQuantidade ? Math.Max(0, Quantidade) * RepeticoesQueSomam(Repeticoes, repeticoesBarra) : 0;

    /// <summary>
    /// Repetições da faixa que multiplicam a quantidade da barra. A faixa com as MESMAS repetições da barra só mostra o "nx" dela — ex.: o
    /// estribo de 4 ramos da viga (D63, ajuste do engenheiro de 01/12/2026): 2 estribos iguais por posição, a faixa "2x44 N1 c/10" e a
    /// forma "2x44 N1 ø6.3 c/10" —, então não multiplica de novo: a barra fica com 44 e a RA com 44 × 2. Repetições diferentes multiplicam.
    /// </summary>
    public static int RepeticoesQueSomam(int repeticoesFaixa, int repeticoesBarra) =>
        repeticoesBarra > 1 && repeticoesFaixa == repeticoesBarra ? 1 : Math.Max(1, repeticoesFaixa);

    /// <summary>Campos opcionais do texto da faixa (todos ligados por padrão).</summary>
    public bool MostrarQuantidade { get; set; } = true;
    public bool MostrarPosicao { get; set; } = true;
    public bool MostrarDiametro { get; set; } = true;
    public bool MostrarEspacamento { get; set; } = true;
    /// <summary>Faixa em cota: o comprimento da faixa abaixo da linha de cota (pedido do usuário, 2026-10-30; liga/desliga na paleta).</summary>
    public bool MostrarComprimento { get; set; } = true;
    /// <summary>
    /// Faixa em cota, formato ANTIGO (descrição no texto da cota): de que lado da linha ficavam o texto e o comprimento. Lido e gravado
    /// só para não perder o valor de desenhos antigos; sem efeito desde a descrição em texto próprio (D63, item 14).
    /// </summary>
    public LadoTextoFaixa LadoTexto { get; set; }
    /// <summary>Faixa em cota: o comprimento (texto da cota) fica centrado entre as linhas de chamada mesmo sem caber (o CAD não o joga para o lado).</summary>
    public bool TextoCentrado { get; set; }

    /// <summary>
    /// Faixa em cota: para que lado a descrição sai quando não cabe na largura da faixa (XData "LCH" só quando não é Auto). Auto = à
    /// direita (os templates gravam o lado pela posição da faixa na peça).
    /// </summary>
    public LadoChamadaFaixa LadoChamada { get; set; }
    /// <summary>Faixa em cota, descrição fora da faixa: linhas de texto acima da posição normal (cadeias dos templates; XData "NCH").</summary>
    public int NivelChamada { get; set; }
    /// <summary>Faixa em cota, descrição fora: avanço além da ponta da faixa, em alturas de texto (cadeias dos templates; XData "AVC").</summary>
    public double AvancoChamada { get; set; }
    /// <summary>
    /// Faixa em cota: descrição movida à mão — o ponto de inserção dela em relação ao meio da linha de cota (XData "TDX/TDY"). Sem
    /// registro, a posição é a da regra (<see cref="TextoFaixaEmCota"/>).
    /// </summary>
    public bool TextoMovido { get; set; }
    public double TextoDx { get; set; }
    public double TextoDy { get; set; }
    /// <summary>Faixa em cota: ponta da linha de chamada do lado da faixa posta à mão, em relação ao meio da linha de cota (XData "ICX/ICY").</summary>
    public bool TemInicioChamada { get; set; }
    public double InicioChamadaDx { get; set; }
    public double InicioChamadaDy { get; set; }

    /// <summary>Esquece as posições postas à mão da descrição e da chamada da faixa em cota (ARMTEXTOPADRAO).</summary>
    public void RestaurarPosicaoTexto()
    {
        TextoMovido = false; TextoDx = TextoDy = 0;
        TemInicioChamada = false; InicioChamadaDx = InicioChamadaDy = 0;
        if (TemCota) PontasNoTexto.Clear();
    }

    /// <summary>
    /// Indicação com mais dados no texto (pedido do usuário, 2026-11-03): quantidade (a digitada; 0 = a da barra), diâmetro e
    /// espaçamento (o da barra). Desligados por padrão — as indicações antigas continuam "N3". A indicação nunca soma na barra.
    /// </summary>
    public bool IndicarQuantidade { get; set; }
    public bool IndicarDiametro { get; set; }
    public bool IndicarEspacamento { get; set; }

    /// <summary>O texto deste tipo de faixa pode levar a quantidade (todos; na indicação, só se ligada).</summary>
    public bool TextoTemQuantidade => true;
    /// <summary>O texto deste tipo de faixa pode levar diâmetro e espaçamento (a chamada não).</summary>
    public bool TextoTemDiametroEspacamento => Tipo != TipoFaixa.Chamada;

    private bool Indicacao => Tipo == TipoFaixa.Indicacao;

    /// <summary>
    /// Campos do texto, um nome só para todos os tipos (pedido do usuário, 2026-11-03): na indicação valem os "Indicar…"
    /// (desligados por padrão, para as antigas continuarem "N3"); nas outras, os "Mostrar…" (ligados por padrão).
    /// </summary>
    public bool QuantidadeNoTexto
    {
        get => Indicacao ? IndicarQuantidade : MostrarQuantidade;
        set { if (Indicacao) IndicarQuantidade = value; else MostrarQuantidade = value; }
    }

    public bool DiametroNoTexto
    {
        get => Indicacao ? IndicarDiametro : MostrarDiametro;
        set { if (Indicacao) IndicarDiametro = value; else MostrarDiametro = value; }
    }

    public bool EspacamentoNoTexto
    {
        get => Indicacao ? IndicarEspacamento : MostrarEspacamento;
        set { if (Indicacao) IndicarEspacamento = value; else MostrarEspacamento = value; }
    }

    /// <summary>A linha de chamada da referência <paramref name="indice"/> deve ser desenhada.</summary>
    public bool MostraLinha(int indice) => !OcultarLinhas && !LinhasApagadas.Contains(indice);

    /// <summary>A faixa tem linhas de chamada (texto ligado por linhas à barra ou ao corte).</summary>
    public bool TemLinhasDeChamada => Tipo == TipoFaixa.Chamada || Tipo == TipoFaixa.Indicacao
                                      || Tipo == TipoFaixa.CorteChamada || Tipo == TipoFaixa.CorteChamadaArco;

    /// <summary>Escala efetiva: a da faixa ou, sem ela, a da barra.</summary>
    public double EscalaEfetiva(double escalaDaBarra) => Escala > 0 ? Escala : escalaDaBarra;

    public bool TemCota => Tipo <= TipoFaixa.CorteCotaAlinhada;
    public bool TemCorte => Tipo >= TipoFaixa.CorteCotaOrtogonal && Tipo <= TipoFaixa.CorteChamadaArco;
    public bool QuantidadeDigitada => Tipo == TipoFaixa.Chamada;
    /// <summary>Indicação só aponta a barra: não soma quantidade.</summary>
    public bool SomaQuantidade => Tipo != TipoFaixa.Indicacao;
}

public static class CalculoFaixa
{
    /// <summary>
    /// Chamada/indicação: o texto TERMINA no ponto clicado (fica à esquerda dele) quando as referências estão à direita —
    /// a linha de chamada chega pelo lado do ponto e o texto não fica por cima dela. Referências à esquerda (ou na mesma
    /// vertical): o texto começa no ponto.
    /// </summary>
    public static bool TextoTerminaNoPonto(double xTexto, IEnumerable<double> xReferencias)
    {
        var xs = xReferencias?.ToList();
        return xs != null && xs.Count > 0 && xs.Average() > xTexto + 1e-9;
    }

    /// <summary>Quantidade de barras distribuídas em <paramref name="comprimento"/> (cm) com espaçamento s.</summary>
    public static int Quantidade(double comprimento, double espacamento, double fracaoInicial, ModoQuantidadeFaixa modo,
        bool fechada = false)
    {
        double e0 = Math.Max(0, Math.Min(1, fracaoInicial)) * Math.Max(0, espacamento);
        return QuantidadeEntre(comprimento, espacamento, e0, e0, modo, fechada);
    }

    /// <summary>
    /// Como <see cref="Quantidade"/>, com os trechos sem barra em cm: <paramref name="inicial"/> no começo e
    /// <paramref name="final"/> no fim (<see cref="DadosFaixa.AfastamentosCm"/>).
    /// </summary>
    public static int QuantidadeEntre(double comprimento, double espacamento, double inicial, double final,
        ModoQuantidadeFaixa modo, bool fechada = false)
    {
        if (espacamento <= 0 || comprimento <= 0) return comprimento > 0 ? 1 : 0;
        if (fechada) return Math.Max(1, (int)Math.Round(comprimento / espacamento)); // circunferência: sem "+1"
        double util = comprimento - Math.Max(0, inicial) - Math.Max(0, final);
        if (util < 0) return 1;
        double q = util / espacamento;
        const double tol = 1e-6; // 400/15 exato não vira 27,0000001
        return modo switch
        {
            ModoQuantidadeFaixa.TetoMaisUm => (int)Math.Ceiling(q - tol) + 1,
            ModoQuantidadeFaixa.Teto => Math.Max(1, (int)Math.Ceiling(q - tol)),
            _ => (int)Math.Floor(q + tol) + 1,
        };
    }

    /// <summary>Distâncias (cm, a partir do início) das barras na faixa.</summary>
    public static List<double> Posicoes(double comprimento, int n, double espacamento, double fracaoInicial, bool fechada = false)
    {
        double e0 = Math.Max(0, Math.Min(1, fracaoInicial)) * Math.Max(0, espacamento);
        return PosicoesEntre(comprimento, n, espacamento, e0, e0, fechada);
    }

    /// <summary>Como <see cref="Posicoes"/>, com os trechos sem barra em cm (início e fim).</summary>
    public static List<double> PosicoesEntre(double comprimento, int n, double espacamento, double inicial, double final,
        bool fechada = false)
    {
        var r = new List<double>();
        if (n <= 0) return r;
        if (fechada)
        {
            double passoCirc = comprimento / n;
            for (int i = 0; i < n; i++) r.Add(i * passoCirc);
            return r;
        }
        inicial = Math.Max(0, inicial);
        final = Math.Max(0, final);
        if (inicial + final > comprimento) inicial = final = 0; // os trechos não cabem: distribui na faixa toda
        double util = comprimento - inicial - final;
        if (n == 1) { r.Add(inicial + util / 2); return r; }
        // barras a cada s a partir do trecho inicial (a sobra fica no fim); se a regra de arredondamento pôs barra
        // além do fim, redistribui por igual para nenhuma ficar fora da faixa
        double passo = (n - 1) * espacamento <= util + 1e-6 ? espacamento : util / (n - 1);
        for (int i = 0; i < n; i++) r.Add(inicial + i * passo);
        return r;
    }
}

/// <summary>Lado do texto de uma faixa em cota em relação à linha de cota.</summary>
public enum LadoTextoFaixa
{
    /// <summary>Texto acima da linha e o comprimento abaixo.</summary>
    Padrao = 0,
    /// <summary>Texto e comprimento acima da linha.</summary>
    Acima = 1,
    /// <summary>Texto e comprimento abaixo da linha.</summary>
    Abaixo = 2,
}

/// <summary>Textos das faixas.</summary>
public static class TextoFaixa
{
    /// <summary>
    /// Texto da cota da faixa no formato novo (D63, item 14): só o comprimento, abaixo da linha ("\X" no começo: nada acima, o
    /// comprimento embaixo); a descrição é um texto próprio, parte da faixa. Sem o comprimento, um espaço (texto vazio na cota = a
    /// medida do CAD).
    /// </summary>
    public static string NaCota(string comprimento, bool mostrarComprimento) =>
        mostrarComprimento && !string.IsNullOrEmpty(comprimento) ? "\\X" + comprimento : " ";

    /// <summary>
    /// Descrição de uma faixa em cota no formato ANTIGO (texto da cota "descrição\Xcomprimento", "\Xdescrição\Pcomprimento" ou
    /// "descrição\Pcomprimento"): a parte antes do comprimento, para ler as quebras do usuário de desenhos antigos.
    /// </summary>
    public static string DescricaoAntiga(string textoDaCota)
    {
        string t = textoDaCota ?? "";
        if (t.StartsWith("\\X", StringComparison.Ordinal)) t = t.Substring(2);
        int i = t.IndexOf("\\X", StringComparison.Ordinal);
        return i >= 0 ? t.Substring(0, i) : t;
    }

    public static string Formatar(DadosFaixa f, DadosArmadura barra, Configuracao.ConfiguracaoArmadura cfg)
    {
        string n = cfg.PrefixoPosicao + barra.Numero.ToString(CultureInfo.InvariantCulture);
        string bit = cfg.SimboloDiametro + barra.Bitola.ToString("0.0", CultureInfo.InvariantCulture);
        // repetições coladas na quantidade, sem parênteses: "2x11 N1 ø10.0 c/15" (a indicação não soma: não repete)
        string rep = f.SomaQuantidade ? Descricao.FormatadorDescricao.Repeticao(f.Repeticoes) : "";
        var campos = new List<string>();
        // indicação: a quantidade digitada (0 = a da barra) e o espaçamento da barra (ela não distribui)
        bool indic = f.Tipo == TipoFaixa.Indicacao;
        bool comQtd = f.TextoTemQuantidade && f.QuantidadeNoTexto;
        int qtd = indic && f.Quantidade <= 0 ? barra.Quantidade : f.Quantidade;
        if (comQtd) campos.Add(rep + qtd.ToString(CultureInfo.InvariantCulture));
        if (f.MostrarPosicao) campos.Add(n);
        if (f.TextoTemDiametroEspacamento && f.DiametroNoTexto) campos.Add(bit);
        double sEsp = indic ? barra.Espacamento : f.Espacamento;
        if (f.TextoTemDiametroEspacamento && f.EspacamentoNoTexto && (!indic || sEsp > 0))
            campos.Add("c/" + Calculo.CalculoComprimento.Espacamento(sEsp, cfg));
        // texto vazio deixaria a faixa invisível e impossível de selecionar: fica ao menos a posição
        string texto = campos.Count > 0 ? string.Join(" ", campos) : n;
        // sem a quantidade no texto, a repetição vai na frente: "2x N1 ø10.0 c/15"
        return !comQtd && rep.Length > 0 ? rep + " " + texto : texto;
    }
}
