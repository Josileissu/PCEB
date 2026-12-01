using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Modelo;

/// <summary>
/// Para que lado a descrição de uma faixa em cota sai quando não cabe entre as linhas de chamada (D63, item 14).
/// </summary>
public enum LadoChamadaFaixa
{
    /// <summary>Automático: nos templates, pela posição da faixa na peça (metade esquerda → esquerda); à mão, à direita.</summary>
    Auto = 0,
    /// <summary>Para o início da linha de cota no sentido de leitura (à esquerda na horizontal; para baixo na vertical).</summary>
    Esquerda = 1,
    /// <summary>Para o fim da linha de cota no sentido de leitura (à direita na horizontal; para cima na vertical).</summary>
    Direita = 2,
}

/// <summary>Ponto de inserção da descrição da faixa em cota (o canto de baixo do texto, no sentido de leitura).</summary>
public enum AncoragemTextoFaixa
{
    /// <summary>Embaixo, no centro: a descrição entre as linhas de chamada (cresce para cima quando quebra).</summary>
    BaixoCentro = 0,
    /// <summary>Embaixo, à esquerda: a descrição fora, à direita da faixa.</summary>
    BaixoEsquerda = 1,
    /// <summary>Embaixo, à direita: a descrição fora, à esquerda da faixa.</summary>
    BaixoDireita = 2,
}

/// <summary>O que é preciso para arrumar a descrição de uma faixa em cota.</summary>
public sealed class EntradaTextoFaixa
{
    /// <summary>Pontas da LINHA DE COTA (não das linhas de chamada), em coordenadas do desenho.</summary>
    public (double X, double Y) A { get; set; }
    public (double X, double Y) B { get; set; }
    /// <summary>Altura do texto (unidades do desenho).</summary>
    public double Altura { get; set; }
    /// <summary>Descrição já com as quebras do usuário ("\P").</summary>
    public string Texto { get; set; } = "";
    public LadoChamadaFaixa Lado { get; set; }
    /// <summary>Fora da faixa: quantas linhas de texto acima da posição normal (cadeias de faixas estreitas nos templates).</summary>
    public int Nivel { get; set; }
    /// <summary>
    /// Fora da faixa: quanto o texto avança além da ponta da faixa, em alturas de texto (cadeias dos templates: a descrição vai além da
    /// última faixa da cadeia, para não cruzar as linhas de chamada das vizinhas).
    /// </summary>
    public double Avanco { get; set; }
    /// <summary>Texto movido à mão: ponto de inserção − meio da linha de cota.</summary>
    public (double Dx, double Dy)? Deslocamento { get; set; }
    /// <summary>Ponta da linha de chamada do lado da faixa posta à mão: ponto − meio da linha de cota.</summary>
    public (double Dx, double Dy)? InicioChamada { get; set; }
}

/// <summary>
/// Resultado da regra: onde e como fica a descrição da faixa em cota, e a linha de chamada quando ela sai da faixa. O CAD usa a
/// largura, o ponto, a ancoragem e a rotação (o MText quebra sozinho); a prévia usa também as linhas estimadas.
/// </summary>
public sealed class ArranjoTextoFaixa
{
    /// <summary>A descrição fica entre as linhas de chamada (acima da linha de cota, centrada).</summary>
    public bool Dentro { get; set; }
    /// <summary>Fora: −1 para o início da linha (esquerda), +1 para o fim (direita); dentro: 0.</summary>
    public int Lado { get; set; }
    /// <summary>Largura do MText (quebra automática); 0 = sem largura forçada (fora da faixa).</summary>
    public double Largura { get; set; }
    /// <summary>Linhas estimadas (largura média de <see cref="TextoFaixaEmCota.LarguraCaractere"/> × altura por caractere).</summary>
    public List<string> Linhas { get; set; } = new List<string>();
    public (double X, double Y) Insercao { get; set; }
    public AncoragemTextoFaixa Ancoragem { get; set; }
    /// <summary>Rotação do texto (rad): a da linha de cota, sempre legível (como o texto da cota).</summary>
    public double Rotacao { get; set; }
    /// <summary>Meio da linha de cota, sentido de leitura (U) e o lado "de cima" do texto (N).</summary>
    public (double X, double Y) Meio { get; set; }
    public (double X, double Y) U { get; set; }
    public (double X, double Y) N { get; set; }
    /// <summary>Caixa estimada do texto no sistema da linha de cota (a partir do meio: ao longo de U e de N).</summary>
    public double A0 { get; set; }
    public double A1 { get; set; }
    public double B0 { get; set; }
    public double B1 { get; set; }
    /// <summary>Fora da faixa a descrição recebe uma linha de chamada até o meio da faixa.</summary>
    public bool ComChamada => !Dentro;
    public (double X, double Y) InicioChamada { get; set; }
    /// <summary>Ponta da chamada junto ao texto, pela caixa estimada (o CAD recalcula com a caixa real).</summary>
    public (double X, double Y) FimChamada { get; set; }

    /// <summary>Ponto do desenho a partir das coordenadas no sistema da linha de cota.</summary>
    public (double X, double Y) Ponto(double a, double b) => (Meio.X + U.X * a + N.X * b, Meio.Y + U.Y * a + N.Y * b);

    /// <summary>Caixa estimada em coordenadas do desenho (envolvente dos 4 cantos).</summary>
    public (double X0, double Y0, double X1, double Y1) Caixa()
    {
        var c = new[] { Ponto(A0, B0), Ponto(A1, B0), Ponto(A0, B1), Ponto(A1, B1) };
        return (c.Min(p => p.X), c.Min(p => p.Y), c.Max(p => p.X), c.Max(p => p.Y));
    }
}

/// <summary>
/// Descrição da faixa em cota separada do comprimento (D63, item 14; pedido do engenheiro, 01/12/2026): o comprimento continua no
/// texto da cota, abaixo da linha; a descrição é um texto próprio, acima da linha, com a largura da faixa — conforme a faixa estreita,
/// o texto quebra e cresce para cima. Abaixo da largura mínima ele sai para a esquerda ou para a direita, com uma linha de chamada até
/// o meio da faixa.
/// <para>Largura mínima (critério): a maior palavra da descrição e, no mínimo, <see cref="MinimoCaracteres"/> caracteres, com a largura
/// estimada de <see cref="LarguraCaractere"/> × altura por caractere (conservadora: as fontes do CAD ficam entre 0,6 e 0,8 h), mais
/// <see cref="FolgaLateral"/> × altura de cada lado. Assim a descrição nunca vira uma coluna de palavras mais largas que a faixa, e uma
/// faixa minúscula não recebe nem um "N3" espremido.</para>
/// Mesma regra no CAD (ServicoFaixa) e na prévia (DesenhoSvg), D26.
/// </summary>
public static class TextoFaixaEmCota
{
    /// <summary>Largura estimada de um caractere (× altura).</summary>
    public const double LarguraCaractere = 0.75;
    /// <summary>Distância entre as linhas de um MText com espaçamento 1 (× altura).</summary>
    public const double PassoLinha = 5.0 / 3;
    /// <summary>Folga entre o texto e cada linha de chamada da cota (× altura).</summary>
    public const double FolgaLateral = 0.25;
    /// <summary>Distância da linha de cota ao pé do texto (× altura).</summary>
    public const double Afastamento = 0.5;
    /// <summary>Fora da faixa: distância da ponta da faixa ao texto (× altura), além do traço da cota.</summary>
    public const double AfastamentoPonta = 0.5;
    /// <summary>Folga entre a ponta da linha de chamada e o texto (× altura), como nas chamadas (ServicoFaixa.FolgaLinha).</summary>
    public const double FolgaChamada = 0.4;
    /// <summary>Largura mínima da descrição dentro da faixa, em caracteres.</summary>
    public const int MinimoCaracteres = 4;

    /// <summary>Caracteres que aparecem (símbolos %%c/%%d/%%p contam um só).</summary>
    public static int Caracteres(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int n = s.Length;
        for (int i = s.IndexOf("%%", StringComparison.Ordinal); i >= 0 && i + 2 < s.Length; i = s.IndexOf("%%", i + 3, StringComparison.Ordinal))
            if ("cCdDpP".IndexOf(s[i + 2]) >= 0) n -= 2;
        return Math.Max(0, n);
    }

    /// <summary>Largura estimada de um texto de uma linha.</summary>
    public static double Largura(string s, double h) => LarguraCaractere * h * Caracteres(s);

    /// <summary>Parágrafos (separados pelas quebras do usuário, "\P") e as palavras de cada um.</summary>
    public static List<List<string>> Paragrafos(string texto) =>
        (texto ?? "").Replace("\\P", "\n").Split('\n')
            .Select(p => p.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList())
            .Where(p => p.Count > 0).ToList();

    /// <summary>Largura mínima que a descrição precisa dentro da faixa (ver o critério na classe).</summary>
    public static double LarguraMinima(string texto, double h)
    {
        int maior = Paragrafos(texto).SelectMany(p => p).Select(Caracteres).DefaultIfEmpty(0).Max();
        return LarguraCaractere * h * Math.Max(maior, MinimoCaracteres);
    }

    /// <summary>Largura útil para o texto numa faixa de largura <paramref name="largura"/>.</summary>
    public static double LarguraUtil(double largura, double h) => largura - 2 * FolgaLateral * h;

    /// <summary>A descrição cabe entre as linhas de chamada (quebrando o que for preciso).</summary>
    public static bool CabeDentro(string texto, double largura, double h) => LarguraUtil(largura, h) >= LarguraMinima(texto, h) - 1e-9;

    /// <summary>
    /// Quebra automática estimada (como a do MText): palavra a palavra, enquanto couber em <paramref name="larguraUtil"/>; as quebras do
    /// usuário continuam valendo. Uma palavra mais larga que a linha fica sozinha nela.
    /// </summary>
    public static List<string> Quebrar(string texto, double larguraUtil, double h)
    {
        var r = new List<string>();
        foreach (var par in Paragrafos(texto))
        {
            string linha = "";
            foreach (var w in par)
            {
                string cand = linha.Length == 0 ? w : linha + " " + w;
                if (linha.Length == 0 || Largura(cand, h) <= larguraUtil + 1e-9) linha = cand;
                else { r.Add(linha); linha = w; }
            }
            if (linha.Length > 0) r.Add(linha);
        }
        return r;
    }

    /// <summary>Altura estimada de um texto de <paramref name="linhas"/> linhas.</summary>
    public static double Altura(int linhas, double h) => h + Math.Max(0, linhas - 1) * PassoLinha * h;

    /// <summary>Sentido de leitura da linha A→B (da esquerda para a direita; na vertical, de baixo para cima).</summary>
    public static (double X, double Y) Sentido((double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
        if (l < 1e-12) return (1, 0);
        double ux = dx / l, uy = dy / l;
        if (ux < -1e-9 || (Math.Abs(ux) <= 1e-9 && uy < 0)) { ux = -ux; uy = -uy; }
        return (ux, uy);
    }

    /// <summary>A regra (ver a classe).</summary>
    public static ArranjoTextoFaixa Calcular(EntradaTextoFaixa e)
    {
        double h = e.Altura > 0 ? e.Altura : 1;
        var u = Sentido(e.A, e.B);
        var n = (X: -u.Y, Y: u.X);
        double comp = Math.Sqrt(Math.Pow(e.B.X - e.A.X, 2) + Math.Pow(e.B.Y - e.A.Y, 2));
        var r = new ArranjoTextoFaixa
        {
            Meio = ((e.A.X + e.B.X) / 2, (e.A.Y + e.B.Y) / 2), U = u, N = n, Rotacao = Math.Atan2(u.Y, u.X),
            Dentro = CabeDentro(e.Texto, comp, h),
        };
        double b0 = Afastamento * h, ia, ib;
        if (r.Dentro)
        {
            double util = LarguraUtil(comp, h);
            r.Linhas = Quebrar(e.Texto, util, h);
            r.Largura = util;
            r.Ancoragem = AncoragemTextoFaixa.BaixoCentro;
            double w = r.Linhas.Select(l => Largura(l, h)).DefaultIfEmpty(0).Max();
            ia = 0; ib = b0;
            r.A0 = -w / 2; r.A1 = w / 2;
        }
        else
        {
            int s = e.Lado == LadoChamadaFaixa.Esquerda ? -1 : 1;
            r.Lado = s;
            // fora, sem largura forçada: uma linha por parágrafo (as quebras do usuário)
            r.Linhas = Paragrafos(e.Texto).Select(p => string.Join(" ", p)).ToList();
            r.Ancoragem = s < 0 ? AncoragemTextoFaixa.BaixoDireita : AncoragemTextoFaixa.BaixoEsquerda;
            double w = r.Linhas.Select(l => Largura(l, h)).DefaultIfEmpty(0).Max();
            double perto = s * (comp / 2 + (AfastamentoPonta + Math.Max(0, e.Avanco)) * h);
            ia = perto; ib = b0 + Math.Max(0, e.Nivel) * PassoLinha * h;
            r.A0 = s < 0 ? perto - w : perto; r.A1 = s < 0 ? perto : perto + w;
        }
        r.B0 = ib; r.B1 = ib + Altura(Math.Max(1, r.Linhas.Count), h);
        if (e.Deslocamento is { } d)
        {
            // movido à mão: o ponto de inserção fica onde o usuário pôs (em relação ao meio da faixa)
            double na = d.Dx * u.X + d.Dy * u.Y, nb = d.Dx * n.X + d.Dy * n.Y;
            r.A0 += na - ia; r.A1 += na - ia; r.B0 += nb - ib; r.B1 += nb - ib;
            ia = na; ib = nb;
        }
        r.Insercao = r.Ponto(ia, ib);
        var ini = e.InicioChamada is { } c ? (r.Meio.X + c.Dx, r.Meio.Y + c.Dy) : r.Meio;
        r.InicioChamada = ini;
        r.FimChamada = PontaJuntoAoTexto(r, ini, r.A0, r.A1, r.B0, r.B1, h);
        return r;
    }

    /// <summary>
    /// Ponta da linha de chamada junto ao texto: ao lado da caixa (meia altura), afastada <see cref="FolgaChamada"/> × altura, do lado de
    /// onde a linha vem. Caixa no sistema da linha de cota do arranjo.
    /// </summary>
    public static (double X, double Y) PontaJuntoAoTexto(ArranjoTextoFaixa r, (double X, double Y) de, double a0, double a1, double b0, double b1, double h)
    {
        double da = (de.X - r.Meio.X) * r.U.X + (de.Y - r.Meio.Y) * r.U.Y;
        double a = da >= (a0 + a1) / 2 ? a1 + FolgaChamada * h : a0 - FolgaChamada * h;
        return r.Ponto(a, (b0 + b1) / 2);
    }
}
