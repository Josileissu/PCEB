using System;
using System.Collections.Generic;
using System.ComponentModel;
using DEB.Core.Modelo;

namespace DEB.Cad.Paleta;

/// <summary>Uma faixa (cota, corte ou chamada) como o PropertyGrid a mostra.</summary>
[TypeConverter(typeof(OrdemDeclaradaConverter))]
internal sealed class PropriedadesFaixa : IPropriedadesCondicionais
{
    public bool Mostrar(string condicao) => condicao switch
    {
        "Chamada" => F.TemLinhasDeChamada,
        "LinhaChamada" => F.TemLinhasDeChamada || F.TemCota,   // faixa em cota: a chamada da descrição que sai da faixa
        "Quantidade" => F.TextoTemQuantidade,
        "DiametroEspacamento" => F.TextoTemDiametroEspacamento,
        "Cota" => F.TemCota,
        "Distribuicao" => F.Tipo != TipoFaixa.Chamada && F.Tipo != TipoFaixa.Indicacao,
        "Indicacao" => F.Tipo == TipoFaixa.Indicacao,
        _ => true,
    };

    private const string G = "1. Faixa";

    internal ObjectId Id { get; }
    internal DadosFaixa F { get; }
    internal List<Action<DadosFaixa>> Pendentes { get; } = new List<Action<DadosFaixa>>();
    private readonly double _escalaBarra;

    internal PropriedadesFaixa(ObjectId id, DadosFaixa f, double escalaBarra)
    {
        Id = id; F = f; _escalaBarra = escalaBarra;
    }

    [Category(G), DisplayName("Tipo"), ReadOnly(true)]
    public string Tipo => F.Tipo switch
    {
        TipoFaixa.Ortogonal => "Faixa ortogonal",
        TipoFaixa.Alinhada => "Faixa alinhada",
        TipoFaixa.CorteCotaOrtogonal => "Corte + cota ortogonal",
        TipoFaixa.CorteCotaAlinhada => "Corte + cota alinhada",
        TipoFaixa.CorteChamada => "Corte + chamada",
        TipoFaixa.CorteChamadaArco => "Corte + chamada em arco",
        TipoFaixa.Chamada => "Chamada",
        _ => "Indicação",
    };

    // Escala em 2º lugar em todos os elementos da paleta (barra, estribo, tela, faixa, tabela).
    [Category(G), DisplayName("Escala"), TypeConverter(typeof(EscalaConverter)),
     Description("Escala da faixa (textos, cota e círculos do corte). Pode ser diferente da escala da barra: " +
                 "ex.: barra na elevação 1:50 e distribuição na seção 1:25.")]
    public double Escala
    {
        get => F.EscalaEfetiva(_escalaBarra);
        set
        {
            if (value <= 0) throw new ArgumentException("A escala deve ser positiva (ex.: 1:25).");
            F.Escala = value;
            Pendentes.Add(f => f.Escala = value);
        }
    }

    [Category(G), DisplayName("Usar a escala da barra"), TypeConverter(typeof(SimNaoConverter)),
     Description("Sim: a faixa acompanha a escala da barra (comportamento anterior).")]
    public bool EscalaDaBarra
    {
        get => F.Escala <= 0;
        set
        {
            if (!value) { if (F.Escala <= 0) { F.Escala = _escalaBarra; Pendentes.Add(f => f.Escala = _escalaBarra); } return; }
            F.Escala = 0;
            Pendentes.Add(f => f.Escala = 0);
        }
    }

    [Category(G), DisplayName("Quantidade"),
     Description("Calculada pelo comprimento e pelo espaçamento; só a chamada tem quantidade digitada.")]
    public int Quantidade
    {
        get => F.Quantidade;
        set
        {
            if (!F.QuantidadeDigitada) throw new ArgumentException("A quantidade desta faixa é calculada pelo comprimento e pelo espaçamento.");
            if (value < 1) throw new ArgumentException("A quantidade mínima é 1.");
            F.Quantidade = value;
            Pendentes.Add(f => f.Quantidade = value);
        }
    }

    [Category(G), DisplayName("Repetições"), SoQuando("Quantidade"),
     Description("Multiplica a quantidade que a faixa soma na barra (ex.: a mesma distribuição em 2 camadas). " +
                 "O texto fica \"2x11 N1 …\" (sem parênteses).")]
    public int Repeticoes
    {
        get => Math.Max(1, F.Repeticoes);
        set
        {
            if (value < 1) throw new ArgumentException("O mínimo é 1 (sem repetição).");
            Campo(f => f.Repeticoes = value);
        }
    }

    [Category(G), DisplayName("Espaçamento (cm)"), TypeConverter(typeof(CmConverter))]
    public double Espacamento
    {
        get => F.Espacamento;
        set
        {
            if (value <= 0) throw new ArgumentException("O espaçamento deve ser positivo.");
            F.Espacamento = value;
            Pendentes.Add(f => f.Espacamento = value);
        }
    }

    [Category(G), DisplayName("Afastamento inicial (cm)"), TypeConverter(typeof(CmConverter)), SoQuando("Distribuicao"),
     Description("Distância da primeira barra ao início da faixa (o 1º ponto). A cota continua medindo a peça inteira; " +
                 "as barras ficam entre os afastamentos e a sobra fica no fim. 0 = sem afastamento digitado.")]
    public double AfastamentoInicial
    {
        get => F.AfastamentoInicial;
        set
        {
            if (value < 0) throw new ArgumentException("O afastamento não pode ser negativo.");
            Campo(f => f.AfastamentoInicial = value);
        }
    }

    [Category(G), DisplayName("Afastamento final (cm)"), TypeConverter(typeof(CmConverter)), SoQuando("Distribuicao"),
     Description("Distância da última barra ao fim da faixa (o 2º ponto). 0 = sem afastamento digitado.")]
    public double AfastamentoFinal
    {
        get => F.AfastamentoFinal;
        set
        {
            if (value < 0) throw new ArgumentException("O afastamento não pode ser negativo.");
            Campo(f => f.AfastamentoFinal = value);
        }
    }

    private const string GT = "2. Descrição";

    // um nome só para todos os tipos (na indicação vem desligado; ela não soma na barra) — pedido de 2026-11-03
    [Category(GT), DisplayName("Mostrar quantidade"), TypeConverter(typeof(SimNaoConverter)), SoQuando("Quantidade")]
    public bool MostrarQuantidade
    {
        get => F.QuantidadeNoTexto;
        set => Campo(f => f.QuantidadeNoTexto = value);
    }

    [Category(GT), DisplayName("Quantidade indicada"), SoQuando("Indicacao"),
     Description("Quantidade escrita na indicação; 0 = a quantidade da barra.")]
    public int QuantidadeIndicada
    {
        get => F.Quantidade;
        set
        {
            if (value < 0) throw new ArgumentException("Quantidade negativa.");
            Campo(f => f.Quantidade = value);
        }
    }

    [Category(GT), DisplayName("Mostrar N"), TypeConverter(typeof(SimNaoConverter))]
    public bool MostrarPosicao
    {
        get => F.MostrarPosicao;
        set => Campo(f => f.MostrarPosicao = value);
    }

    [Category(GT), DisplayName("Mostrar bitola"), TypeConverter(typeof(SimNaoConverter)), SoQuando("DiametroEspacamento")]
    public bool MostrarDiametro
    {
        get => F.DiametroNoTexto;
        set => Campo(f => f.DiametroNoTexto = value);
    }

    [Category(GT), DisplayName("Mostrar espaçamento"), TypeConverter(typeof(SimNaoConverter)), SoQuando("DiametroEspacamento"),
     Description("Na indicação, o espaçamento da barra (\"c/15\"), se ela tiver.")]
    public bool MostrarEspacamento
    {
        get => F.EspacamentoNoTexto;
        set => Campo(f => f.EspacamentoNoTexto = value);
    }

    [Category(GT), DisplayName("Mostrar comprimento"), TypeConverter(typeof(SimNaoConverter)), SoQuando("Cota"),
     Description("Comprimento da faixa abaixo da linha de cota. Desligue quando várias faixas ficam juntas.")]
    public bool MostrarComprimento
    {
        get => F.MostrarComprimento;
        set => Campo(f => f.MostrarComprimento = value);
    }

    [Category(GT), DisplayName("Lado da chamada"), TypeConverter(typeof(LadoChamadaConverter)), SoQuando("Cota"),
     Description("Para onde a descrição vai quando não cabe na largura da faixa (sai com linha de chamada). Automático = direita " +
                 "(nos templates, o lado vem pela posição da faixa na peça).")]
    public LadoChamadaFaixa LadoChamada
    {
        get => F.LadoChamada;
        set => Campo(f => { f.LadoChamada = value; f.RestaurarPosicaoTexto(); });
    }

    [Category(GT), DisplayName("Mostrar linha de chamada"), TypeConverter(typeof(SimNaoConverter)), SoQuando("LinhaChamada"),
     Description("Não: apaga as linhas de chamada e deixa só o texto (os pontos ficam guardados para voltar a mostrar). " +
                 "Linha apagada à mão não volta sozinha; Sim recria todas. Na faixa em cota: a chamada da descrição que não cabe na faixa.")]
    public bool MostrarLinhas
    {
        get => !F.OcultarLinhas && F.LinhasApagadas.Count == 0;
        set
        {
            void Aplicar(DadosFaixa f) { f.OcultarLinhas = !value; if (value) f.LinhasApagadas.Clear(); }
            Aplicar(F);
            Pendentes.Add(Aplicar);
        }
    }

    [Category(GT), DisplayName("Patamar na chamada"), TypeConverter(typeof(SimNaoConverter)), SoQuando("Chamada"),
     Description("Sim: as linhas das barras se encontram ao lado do texto e um trecho horizontal vai até ele (\"N12 ——\", " +
                 "como nas pranchas do escritório).")]
    public bool Patamar
    {
        get => F.Patamar;
        set => Campo(f => f.Patamar = value);
    }

    private void Campo(Action<DadosFaixa> aplicar)
    {
        aplicar(F);
        Pendentes.Add(aplicar);
    }
}

internal sealed class LadoChamadaConverter : NomesEnumConverter<LadoChamadaFaixa>
{
    public LadoChamadaConverter() : base(
        (LadoChamadaFaixa.Auto, "Automático"),
        (LadoChamadaFaixa.Esquerda, "Esquerda"),
        (LadoChamadaFaixa.Direita, "Direita")) { }
}
