using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Metalica;

/// <summary>Cantoneira laminada de abas iguais, em polegadas (medidas em mm).</summary>
public sealed class PerfilCantoneira
{
    /// <summary>Designação sem aspas, como no nome dos desenhos da biblioteca (ex.: "L 2 1/2 x 1/4").</summary>
    public string Nome { get; set; } = "";
    public double Aba { get; set; }
    public double Espessura { get; set; }
    /// <summary>Raio do canto interno (entre as abas).</summary>
    public double RaioInterno { get; set; }
    /// <summary>Raio da ponta das abas, pelo lado de dentro.</summary>
    public double RaioPonta { get; set; }

    /// <summary>Designação de prancha, com as polegadas: L 2 1/2" x 1/4".</summary>
    public string Designacao
    {
        get
        {
            int i = Nome.IndexOf(" x ", StringComparison.Ordinal);
            return i < 0 ? Nome : Nome.Substring(0, i) + "\" x " + Nome.Substring(i + 3) + "\"";
        }
    }

    /// <summary>Seção com o canto externo em (0, 0) e as abas em +x e +y (mm): vértices e o bulge de cada um (cantos arredondados).</summary>
    public (List<(double X, double Y)> Vertices, List<double> Bulges) Secao()
    {
        double b = Aba, t = Espessura, r = Math.Min(RaioInterno, b - t), p = Math.Min(RaioPonta, t);
        double q = Math.Tan(Math.PI / 8);   // bulge de um quarto de círculo
        var v = new List<(double, double)>
        {
            (0, 0), (b, 0), (b, t - p), (b - p, t), (t + r, t), (t, t + r), (t, b - p), (t - p, b), (0, b),
        };
        var g = new List<double> { 0, 0, p > 0 ? q : 0, 0, r > 0 ? -q : 0, 0, p > 0 ? q : 0, 0, 0 };
        // raio da ponta = espessura: o trecho reto da ponta some (fica o vértice de onde o arco sai)
        for (int i = v.Count - 2; i >= 0; i--)
            if (Math.Abs(v[i].Item1 - v[i + 1].Item1) < 1e-9 && Math.Abs(v[i].Item2 - v[i + 1].Item2) < 1e-9)
            {
                if (g[i] != 0) { v.RemoveAt(i + 1); g.RemoveAt(i + 1); } else { v.RemoveAt(i); g.RemoveAt(i); }
            }
        return (v, g);
    }
}

/// <summary>
/// Cantoneiras de abas iguais (D52, 26/11/2026): as da biblioteca de perfis do escritório (um desenho por perfil), com a aba, a
/// espessura e os raios lidos de lá. Serve aos insertos do concreto (cantoneira do dente Gerber) e às ligações metálicas.
/// </summary>
public static class CatalogoCantoneiras
{
    private static PerfilCantoneira C(string aba, string esp, double raioInterno = 0)
    {
        double a = Polegadas(aba) * 25.4, t = Polegadas(esp) * 25.4;
        return new PerfilCantoneira { Nome = $"L {aba} x {esp}", Aba = Math.Round(a, 2), Espessura = Math.Round(t, 3), RaioInterno = raioInterno > 0 ? raioInterno : Math.Round(t, 3), RaioPonta = Math.Round(t, 3) };
    }

    /// <summary>"2 1/2" → 2,5; "3/16" → 0,1875; "4" → 4.</summary>
    public static double Polegadas(string texto)
    {
        double s = 0;
        foreach (var p in (texto ?? "").Replace("\"", "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var f = p.Split('/');
            if (f.Length == 2 && double.TryParse(f[0], out double n) && double.TryParse(f[1], out double d) && d != 0) s += n / d;
            else if (f.Length == 1 && double.TryParse(f[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out double i)) s += i;
            else return 0;
        }
        return s;
    }

    /// <summary>Os perfis, por aba e espessura crescentes. Raio interno = espessura, salvo onde a biblioteca traz outro.</summary>
    public static readonly IReadOnlyList<PerfilCantoneira> Perfis = new[]
    {
        C("5/8", "1/8"), C("3/4", "1/8"), C("7/8", "1/8"),
        C("1", "1/8"), C("1", "3/16"), C("1", "1/4"),
        C("1 1/4", "1/8", 5), C("1 1/4", "3/16"), C("1 1/4", "1/4"),
        C("1 1/2", "1/8", 5), C("1 1/2", "3/16"), C("1 1/2", "1/4"), C("1 1/2", "5/16"),
        C("1 3/4", "1/8"), C("1 3/4", "3/16"), C("1 3/4", "1/4"), C("1 3/4", "5/16"),
        C("2", "1/8", 5), C("2", "3/16", 6), C("2", "1/4"), C("2", "5/16"), C("2", "3/8"),
        C("2 1/2", "3/16"), C("2 1/2", "1/4", 8), C("2 1/2", "5/16"), C("2 1/2", "3/8"), C("2 1/2", "1/2"),
        C("3", "3/16", 6), C("3", "1/4", 8), C("3", "5/16"), C("3", "3/8"), C("3", "7/16"),
        C("4", "1/4"), C("4", "5/16"), C("4", "3/8"), C("4", "7/16"), C("4", "1/2"), C("4", "9/16"), C("4", "5/8"),
        C("5", "3/8"), C("5", "1/2"),
        C("6", "3/8"), C("6", "1/2"), C("6", "5/8"),
    };

    public static IEnumerable<string> Nomes => Perfis.Select(p => p.Nome);

    private static string Chave(string nome) =>
        new string((nome ?? "").ToUpperInvariant().Where(ch => !char.IsWhiteSpace(ch) && ch != '"' && ch != '”' && ch != '″').ToArray());

    /// <summary>Perfil pelo nome, com ou sem aspas e espaços ("L 2 1/2 x 1/4", "L2 1/2\"x1/4\""); null se não existe.</summary>
    public static PerfilCantoneira Procurar(string nome)
    {
        string k = Chave(nome);
        return Perfis.FirstOrDefault(p => Chave(p.Nome) == k);
    }
}
