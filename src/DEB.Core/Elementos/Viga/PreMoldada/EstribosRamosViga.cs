using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Arranjo dos estribos da alma com 2, 4 ou 6 ramos numa seção (D63, item 5): estribos IGUAIS sobrepostos — n = ramos/2 estribos da
/// mesma largura, o 1º na face esquerda, o último na direita e os do meio a passo igual, cada um sobreposto ao vizinho.
/// Coordenadas da seção (origem na face esquerda): <see cref="Estribos"/> = (face externa esquerda, largura externa) de cada estribo.
/// </summary>
public sealed class ArranjoEstribosViga
{
    public int Ramos { get; set; } = 2;
    public List<(double X0, double W)> Estribos { get; } = new List<(double X0, double W)>();
    /// <summary>Os ramos internos encostam em barras inferiores da 1ª camada (largura escolhida por elas); false = distribuição por igual.</summary>
    public bool Encostado { get; set; } = true;
    public List<string> Avisos { get; } = new List<string>();
    /// <summary>Largura externa de cada estribo (todos iguais).</summary>
    public double Largura => Estribos.Count > 0 ? Estribos[0].W : 0;

    /// <summary>Eixos dos ramos verticais (x da seção), em ordem, com o estribo de bitola <paramref name="t"/> (cm).</summary>
    public List<double> EixosRamos(double t) =>
        Estribos.SelectMany(e => new[] { e.X0 + t / 2, e.X0 + e.W - t / 2 }).OrderBy(x => x).ToList();

    /// <summary>Maior distância transversal entre ramos vizinhos (eixo a eixo, cm) — NBR 6118, 18.3.3.2 (V7).</summary>
    public double MaiorDistanciaRamos(double t)
    {
        var x = EixosRamos(t);
        double m = 0;
        for (int i = 0; i + 1 < x.Count; i++) m = Math.Max(m, x[i + 1] - x[i]);
        return m;
    }
}

public sealed partial class TemplateVigaPreMoldada
{
    /// <summary>Ramos dos estribos da alma por zona (D63, item 5). Desenho antigo sem o parâmetro = 2 ramos.</summary>
    public const string ParRamosPonta = "EstRamosPonta", ParRamosVao = "EstRamosVao";
    public static readonly string[] OpcoesRamos = { "2", "4", "6" };

    /// <summary>Ramos escolhidos para a zona das pontas (<paramref name="ponta"/>) ou do vão: 2, 4 ou 6 (outro valor ou vazio = 2).</summary>
    public static int RamosEstribo(ValoresTemplate v, bool ponta)
    {
        int n = v.Inteiro(ponta ? ParRamosPonta : ParRamosVao);
        return n == 4 || n == 6 ? n : 2;
    }

    /// <summary>Nome da barra dos estribos da alma com <paramref name="ramos"/> ramos: "estribo" para o principal (o do vão), "estribo_4r"/"estribo_6r"/"estribo_2r" para o outro.</summary>
    public static string NomeBarraEstribo(int ramos, int ramosPrincipal) => ramos == ramosPrincipal ? "estribo" : $"estribo_{ramos}r";

    /// <summary>Estribos por posição ao longo da viga (estribos iguais sobrepostos): ramos/2.</summary>
    public static int EstribosPorPosicao(int ramos) => Math.Max(1, ramos / 2);

    /// <summary>
    /// Arranjo dos estribos de <paramref name="ramos"/> ramos na seção retangular de largura <paramref name="b"/> (D63, item 5, decisão do
    /// engenheiro de 01/12/2026). n = ramos/2 estribos fechados iguais, o 1º com a face a cobrimento da face esquerda, o último a cobrimento
    /// da direita e os do meio a passo igual. A largura é a MENOR com que todos os ramos internos encostam (por dentro) numa barra inferior da
    /// 1ª camada nas posições reais (<see cref="PontosNaSecao"/>) e os estribos vizinhos se sobrepõem — ex.: 5 barras e 4 ramos = estribos nas
    /// barras 1–3 e 3–5 (a do meio na sobreposição); 4 barras = 1–3 e 2–4; 6 barras e 6 ramos = 1–4, 2–5 e 3–6. Sem barra onde encostar:
    /// ramos distribuídos por igual na largura, com aviso. Também avisa quando os ramos internos não têm barra de cima.
    /// </summary>
    public static ArranjoEstribosViga ArranjoEstribos(ValoresTemplate v, int ramos, double b, double h, IReadOnlyList<LinhaLongViga> longs)
    {
        double cobL = v.Numero("CobLateral"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), phiT = v.Numero("EstBitola"), t = phiT / 10;
        int n = EstribosPorPosicao(ramos);
        var a = new ArranjoEstribosViga { Ramos = 2 * n };
        double wt = b - 2 * cobL;
        if (n <= 1 || wt <= 4 * t)
        {
            a.Estribos.Add((cobL, wt));
            a.Ramos = 2;
            if (n > 1) a.Avisos.Add($"Estribos de {ramos} ramos: a seção (b = {Num(b, "0.#")} cm) não comporta — 2 ramos.");
            return a;
        }
        longs ??= new List<LinhaLongViga>();
        // barras (centro, raio) da 1ª camada de baixo e da de cima, nas posições reais da fila
        List<(double C, double R)> Fila(bool inferior) => longs
            .Where(l => !l.Pele && l.Inferior == inferior && l.Camada == 1)
            .SelectMany(l => PontosNaSecao(l, b, h, cobF, cobT, cobL, phiT, longs).Select(p => (p.X, l.Bitola / 20)))
            .OrderBy(p => p.Item1).ToList();
        var inf = Fila(true);
        const double tol = 0.3;
        bool Encosta(List<(double C, double R)> fila, double face, bool esquerda) =>
            fila.Any(p => Math.Abs((esquerda ? p.C - p.R : p.C + p.R) - face) <= tol);
        bool achou = false;
        // candidatos: o ramo direito do 1º estribo abraça a barra j (o estribo vai da face esquerda até ela)
        foreach (double w in inf.Select(p => p.C + p.R + t - cobL).Where(w => w < wt - 1e-6).Distinct().OrderBy(w => w))
        {
            double s = (wt - w) / (n - 1);
            if (w - s < 2 * t - 1e-9) continue;   // sem sobreposição (os ramos vizinhos têm de se cruzar)
            bool ok = true;
            for (int k = 0; k < n && ok; k++)
            {
                double x0 = cobL + k * s;
                if (k > 0 && !Encosta(inf, x0 + t, true)) ok = false;            // ramo esquerdo interno
                if (k < n - 1 && !Encosta(inf, x0 + w - t, false)) ok = false;   // ramo direito interno
            }
            if (!ok) continue;
            for (int k = 0; k < n; k++) a.Estribos.Add((cobL + k * s, w));
            achou = true;
            break;
        }
        if (!achou)
        {
            // ramos (eixos) por igual na largura: o estribo k leva os ramos k e k + n
            double eixo = wt - t, passo = eixo / (2 * n - 1), w = n * passo + t;
            for (int k = 0; k < n; k++) a.Estribos.Add((cobL + k * passo, w));
            a.Encostado = false;
            a.Avisos.Add($"Estribos de {2 * n} ramos: as barras inferiores da 1ª camada ({inf.Count}) não dão onde encostar os ramos internos com estribos iguais " +
                         $"sobrepostos — ramos distribuídos por igual na largura (estribos de {Num(w, "0.#")} cm); conferir ou mudar as barras.");
        }
        // ramos internos sem barra de cima onde encostar
        var sup = Fila(false);
        int semCima = 0;
        for (int k = 0; k < n; k++)
        {
            var (x0, w) = a.Estribos[k];
            if (k > 0 && !Encosta(sup, x0 + t, true)) semCima++;
            if (k < n - 1 && !Encosta(sup, x0 + w - t, false)) semCima++;
        }
        if (semCima > 0)
            a.Avisos.Add($"Estribos de {2 * n} ramos: {semCima} ramo(s) interno(s) sem barra longitudinal de cima onde encostar — " +
                         "acrescente barras (construtivas ou porta-estribos) junto deles.");
        return a;
    }

    /// <summary>
    /// Seções da folha (as letras das marcas): as de <see cref="CortesForma"/> e, com ramos diferentes nas pontas e no vão (D63, item 5), uma
    /// a mais no meio da zona da ponta esquerda — cada SEÇÃO - ARMADURA mostra os estribos da zona dela. Letras da esquerda para a direita.
    /// </summary>
    public static List<(string Id, double X)> CortesDaFolha(ValoresTemplate v, ExtremidadeViga e, ExtremidadeViga d, double L, AbaViga aba, bool poligonal = false)
    {
        var xs = CortesForma(e, d, L, aba != null && aba.Existe && !aba.Em(L / 2) ? (aba.Ini + aba.Fim) / 2 : (double?)null).Select(q => q.X).ToList();
        if (!poligonal && RamosEstribo(v, true) != RamosEstribo(v, false))
        {
            var z = ZonasEstribos(v, new Configuracao.ConfiguracaoArmadura(), L, e, d).FirstOrDefault(q => q.Nome == "ponta E");
            if (z != null) xs.Add((z.X1 + z.X2) / 2);
        }
        return xs.OrderBy(x => x).Select((x, i) => (((char)('A' + i)).ToString(), x)).ToList();
    }

    /// <summary>
    /// Deslocamento de cada estribo igual na forma dos de 4/6 ramos (ajuste do engenheiro de 01/12/2026, croqui): a forma é desenhada como n
    /// estribos iguais em escada, cada um 0,6 da largura <paramref name="largura"/> para a direita e um pouco (a altura do texto
    /// <paramref name="hc"/>) para baixo, de modo a se cruzarem.
    /// </summary>
    public static (double Dx, double Dy) DeslocamentoFormaRamos(double largura, double hc) => (0.6 * largura, hc);

    /// <summary>Arranjo dos estribos da zona (a seção cheia do vão, com as longitudinais da lista).</summary>
    public static ArranjoEstribosViga ArranjoDaZona(ValoresTemplate v, ZonaEstriboViga z, IReadOnlyList<LinhaLongViga> longs) =>
        ArranjoEstribos(v, z?.Ramos ?? 2, v.Numero("B"), v.Numero("H"), longs);
}
