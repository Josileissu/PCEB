using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DEB.Core.Documentacao;

/// <summary>
/// Uma linha de conta da memória (D71, pedido do engenheiro: "quero ver o passo a passo até chegar no valor"): a grandeza, a fórmula, os
/// termos com valor e unidade, o resultado, o item da norma e onde ela vale. Os números saem das mesmas variáveis da conta (quem monta a
/// linha passa os valores que a conta usou); <see cref="Avaliar"/> refaz o resultado a partir dos termos, só para os testes conferirem que
/// a fórmula escrita fecha com o número impresso.
/// Formato do texto: "grandeza = fórmula = valores = resultado unidade (norma)".
/// </summary>
public sealed class LinhaConta
{
    /// <summary>Grandeza calculada ("σc,g", "Asw/s").</summary>
    public string Grandeza { get; set; } = "";
    /// <summary>Fórmula com os termos entre chaves: "{P}/{A} + {Pe}/{Ws}". Sem chaves, a linha é só texto (sem conta).</summary>
    public string Expressao { get; set; } = "";
    public List<TermoConta> Termos { get; } = new List<TermoConta>();
    public double Resultado { get; set; } = double.NaN;
    public string Unidade { get; set; } = "";
    public string Formato { get; set; } = "0.00";
    /// <summary>Item da norma ("NBR 6118, 9.6.3.4.2").</summary>
    public string Norma { get; set; } = "";
    /// <summary>Observação curta depois do resultado ("vale o maior", "governa").</summary>
    public string Nota { get; set; } = "";
    /// <summary>Refaz o resultado a partir dos valores dos termos (pelo símbolo); só para conferência.</summary>
    internal Func<Func<string, double>, double> Avaliar { get; set; }

    private static readonly Regex Chave = new Regex(@"\{([^{}]+)\}", RegexOptions.CultureInvariant);

    public static LinhaConta De(string grandeza, string expressao, double resultado, string unidade, string formato = "0.00") =>
        new LinhaConta { Grandeza = grandeza, Expressao = expressao, Resultado = resultado, Unidade = unidade, Formato = formato };

    /// <summary>Linha só de texto (explicação entre as contas), sem grandeza nem resultado.</summary>
    public static LinhaConta Texto_(string texto) => new LinhaConta { Expressao = texto ?? "" };

    /// <summary>true = linha só de texto (sem grandeza).</summary>
    public bool EhTexto => Grandeza.Length == 0;

    /// <summary>Acrescenta um termo (símbolo da fórmula, valor, unidade e formato de impressão).</summary>
    public LinhaConta T(string simbolo, double valor, string unidade = "", string formato = "0.##")
    {
        Termos.Add(new TermoConta { Simbolo = simbolo, Valor = valor, Unidade = unidade, Formato = formato });
        return this;
    }

    public LinhaConta Com(Func<Func<string, double>, double> avaliar) { Avaliar = avaliar; return this; }
    public LinhaConta Ref(string norma) { Norma = norma ?? ""; return this; }
    public LinhaConta Obs(string nota) { Nota = nota ?? ""; return this; }

    public TermoConta Termo(string simbolo) => Termos.FirstOrDefault(t => t.Simbolo == simbolo);

    /// <summary>Fórmula simbólica ("P/A + P·e/Ws").</summary>
    public string Formula => Chave.Replace(Expressao, m => m.Groups[1].Value);

    /// <summary>Fórmula com os valores dos termos ("651/1905 + 14246/20103"); negativo entre parênteses.</summary>
    public string Substituicao => Chave.Replace(Expressao, m =>
    {
        var t = Termo(m.Groups[1].Value);
        if (t == null) return m.Groups[1].Value;
        string s = t.Texto;
        return t.Valor < 0 && s.StartsWith("-", StringComparison.Ordinal) ? "(" + s + ")" : s;
    });

    public string ResultadoTexto => double.IsNaN(Resultado) ? "—" : Num(Resultado, Formato);

    /// <summary>Número com vírgula, sem o "−0" de um valor que arredonda a zero.</summary>
    public static string Num(double x, string formato)
    {
        string s = Fmt.Virgula(x, formato);
        return s.StartsWith("-", StringComparison.Ordinal) && s.Substring(1).All(ch => ch == '0' || ch == ',') ? s.Substring(1) : s;
    }

    /// <summary>Linha inteira em texto: "grandeza = fórmula = valores = resultado unidade (norma) — nota".</summary>
    public string Texto
    {
        get
        {
            if (EhTexto) return Expressao;
            string u = Unidade.Length > 0 ? " " + Unidade : "";
            string corpo = Termos.Count == 0 || !Chave.IsMatch(Expressao)
                ? $"{Grandeza} = {Expressao} = {ResultadoTexto}{u}"
                : Formula == Substituicao ? $"{Grandeza} = {Formula} = {ResultadoTexto}{u}" : $"{Grandeza} = {Formula} = {Substituicao} = {ResultadoTexto}{u}";
            return corpo + (Norma.Length > 0 ? $" ({Norma})" : "") + (Nota.Length > 0 ? " — " + Nota : "");
        }
    }

    /// <summary>Os termos com unidade: "P = 716 kN; A = 1905 cm²".</summary>
    public string TermosTexto => string.Join("; ", Termos.Select(t => $"{t.Simbolo} = {t.Texto}{(t.Unidade.Length > 0 ? " " + t.Unidade : "")}"));

    /// <summary>Refaz o resultado com os termos exatos (arredondados = false) ou como impressos (true); NaN sem <see cref="Avaliar"/>.</summary>
    internal double Reavaliar(bool arredondados) =>
        Avaliar == null ? double.NaN : Avaliar(s => { var t = Termo(s) ?? throw new KeyNotFoundException("Termo " + s + " na linha " + Grandeza); return arredondados ? t.Impresso : t.Valor; });

    public override string ToString() => Texto;
}

/// <summary>Um termo de uma <see cref="LinhaConta"/>: símbolo, valor (o da conta), unidade e formato de impressão.</summary>
public sealed class TermoConta
{
    public string Simbolo { get; set; } = "";
    public double Valor { get; set; }
    public string Unidade { get; set; } = "";
    public string Formato { get; set; } = "0.##";
    public string Texto => LinhaConta.Num(Valor, Formato);

    /// <summary>O valor como sai impresso (arredondado pelas casas do formato).</summary>
    internal double Impresso
    {
        get
        {
            int i = Formato.IndexOf('.');
            int casas = i < 0 ? 0 : Formato.Length - i - 1;
            if (Formato.IndexOf('E') >= 0 || Formato.IndexOf('e') >= 0) return Valor;
            return Math.Round(Valor, Math.Min(15, casas), MidpointRounding.AwayFromZero);
        }
    }
}

/// <summary>
/// Um bloco do passo a passo: título (o que e onde: seção x, combinação, modelo), linhas de conta e, quando ajuda, uma tabela pronta
/// (cabeçalho e linhas de texto). A janela mostra os blocos na seção "Passo a passo" de cada aba; a memória usa as mesmas linhas.
/// </summary>
public sealed class BlocoConta
{
    public string Titulo { get; set; } = "";
    public List<LinhaConta> Linhas { get; } = new List<LinhaConta>();
    /// <summary>Tabela opcional (cabeçalho e linhas de texto), mostrada depois das linhas.</summary>
    public List<string> Cabecalho { get; set; }
    public List<List<string>> Tabela { get; set; }

    public BlocoConta Add(LinhaConta l) { Linhas.Add(l); return this; }
    public BlocoConta Txt(string texto) { Linhas.Add(LinhaConta.Texto_(texto)); return this; }

    /// <summary>As linhas em texto, para a memória de cálculo (o título não entra; a tabela vira linhas "a | b | c").</summary>
    public IEnumerable<string> Textos()
    {
        foreach (var l in Linhas) yield return l.Texto;
        if (Cabecalho != null && Tabela != null)
        {
            yield return string.Join(" | ", Cabecalho);
            foreach (var t in Tabela) yield return string.Join(" | ", t);
        }
    }
}
