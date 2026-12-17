using System;
using System.Linq;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>Fibra de uma tensão normal da seção (tração +).</summary>
public enum FibraTensao { Topo, Base, TopoCapa }

/// <summary>
/// Classe de um valor diante do limite de uma verificação, para colorir as tabelas da janela como a aba Verificações (D71): não atende
/// (vermelho), atenção ou conferir (laranja), ok (sem cor) e neutro (valor sem limite).
/// </summary>
public enum ClasseLimite { Neutro, Ok, Atencao, Conferir, NaoAtende }

/// <summary>
/// Critério das cores (D71, 03/12/2026): "não atende" é o resultado da própria verificação (mesma conta e mesma tolerância); "atenção"
/// é o valor que atende mas usa 90 % ou mais do limite (a aba Verificações não tinha critério numérico de atenção — o "conferir" dela é
/// a verificação que o programa não decide sozinho; os dois saem em laranja).
/// </summary>
public static class CriterioLimite
{
    /// <summary>Uso (valor/limite) a partir do qual um valor que atende é marcado como atenção.</summary>
    public const double LimiarAtencao = 0.90;

    /// <summary>A classe pela situação da verificação (<paramref name="ok"/>: true atende, false não atende, null conferir) e o uso.</summary>
    public static ClasseLimite Classe(bool? ok, double uso) =>
        ok == false ? ClasseLimite.NaoAtende : ok == null ? ClasseLimite.Conferir
        : !double.IsNaN(uso) && !double.IsInfinity(uso) && uso >= LimiarAtencao - 1e-12 ? ClasseLimite.Atencao : ClasseLimite.Ok;

    /// <summary>A pior de duas classes (não atende &gt; conferir &gt; atenção &gt; ok &gt; neutro).</summary>
    public static ClasseLimite Pior(ClasseLimite a, ClasseLimite b) => (ClasseLimite)Math.Max((int)a, (int)b);

    /// <summary>Classe CSS da célula (as cores da aba Verificações: --nao e --conf).</summary>
    public static string Css(ClasseLimite c) => c switch
    {
        ClasseLimite.NaoAtende => "c-nao",
        ClasseLimite.Conferir or ClasseLimite.Atencao => "c-conf",
        _ => "",
    };

    /// <summary>Uso em porcentagem inteira, truncado (89,6 % sai "89 %": só o que é laranja aparece como 90 %).</summary>
    public static string UsoTexto(double uso) =>
        double.IsNaN(uso) || double.IsInfinity(uso) ? "—" : Fmt.Virgula(Math.Floor(uso * 100 + 1e-9), "0") + " %";

    /// <summary>Texto curto da classe (dica da célula).</summary>
    public static string Rotulo(ClasseLimite c) => c switch
    {
        ClasseLimite.NaoAtende => "não atende",
        ClasseLimite.Conferir => "conferir",
        ClasseLimite.Atencao => "atenção (uso ≥ 90 % do limite)",
        ClasseLimite.Ok => "atende",
        _ => "",
    };

    /// <summary>
    /// Uso de um valor diante de um limite: tração (≤) com limite positivo = valor/limite; compressão (≥) com limite negativo =
    /// valor/limite; limite zero (descompressão) = 1 + valor/escala (a escala é a resistência à tração na flexão, fct,f).
    /// </summary>
    public static double Uso(double valor, double limite, bool menorOuIgual, double escala = double.NaN)
    {
        if (double.IsNaN(valor) || double.IsNaN(limite)) return double.NaN;
        if (Math.Abs(limite) < 1e-12) return escala > 0 ? (menorOuIgual ? 1 + valor / escala : 1 - valor / escala) : double.NaN;
        return valor / limite;
    }
}

/// <summary>
/// Um limite de tensão normal de uma verificação KP (MPa, tração +): as combinações e a fibra que ele vale, o sentido, o valor e a
/// tolerância da própria verificação. É o MESMO objeto que decide a verificação e que colore as tabelas (D71), para que uma célula vermelha
/// corresponda sempre a uma verificação que não atende e vice-versa.
/// </summary>
internal sealed class LimiteTensao
{
    public string Codigo = "", Rotulo = "", Referencia = "";
    /// <summary>Combinações cujas tensões entram na verificação (a de serviço inclui a permanente sozinha, que é a envoltória dela).</summary>
    public CombinacaoProtensao[] Combinacoes = new CombinacaoProtensao[0];
    public FibraTensao Fibra;
    /// <summary>true = tração (valor ≤ limite); false = compressão (valor ≥ limite).</summary>
    public bool Tracao;
    public double Limite, Escala = double.NaN;
    /// <summary>D85: passar do limite é admitido pela opção da viga (topo fissurado no ato) — sai "conferir" em vez de "não atende".</summary>
    public bool Tolerado;

    /// <summary>A situação de um valor: true atende, false não atende, null conferir (limite tolerado e ultrapassado).</summary>
    public bool? Situacao(double v) => Atende(v) ? true : Tolerado ? (bool?)null : false;

    /// <summary>O texto de quando o valor passa do limite.</summary>
    public string TextoExcede => Tolerado ? "acima do limite: fissura admitida pela opção da viga, conferir a armadura" : "NÃO ATENDE";

    /// <summary>A tolerância única das verificações (D73, <see cref="ToleranciaVerificacao"/>); com limite zero, 0,1 % da escala (fct,f).</summary>
    public bool Atende(double v) => ToleranciaVerificacao.Atende(v, Limite, Tracao, Escala);

    public double Uso(double v) => CriterioLimite.Uso(v, Limite, Tracao, Escala);

    public ClasseLimite Classe(double v) => double.IsNaN(v) ? ClasseLimite.Neutro : CriterioLimite.Classe(Situacao(v), Uso(v));

    /// <summary>
    /// Estações em que o limite se aplica (null = todas). D73: o ELS-D só onde há protensão transferida — onde P = 0 a seção é de
    /// concreto armado e a descompressão não tem sentido.
    /// </summary>
    public bool[] Aplica;

    public bool AplicaEm(int i) => Aplica == null || i < 0 || i >= Aplica.Length || Aplica[i];

    /// <summary>A classe na estação <paramref name="i"/>: neutra onde o limite não se aplica.</summary>
    public ClasseLimite Classe(double v, int i) => AplicaEm(i) ? Classe(v) : ClasseLimite.Neutro;

    public bool Vale(CombinacaoProtensao cb, FibraTensao f) => Fibra == f && Combinacoes.Contains(cb);
}
