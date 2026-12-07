using System;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Como a negativa da capa passa pela ligação viga-pilar (D79-b, 07/12/2026): barra contínua sobre o apoio, emenda por traspasse sobre o
/// apoio (a barra avança ℓ0t além da ponta da peça, NBR 6118 9.5.2.2) ou emenda por luva (sem traspasse).
/// </summary>
public static class ContinuidadeNegativa
{
    public const string Continua = "continua", Traspasse = "traspasse", Luva = "luva";

    /// <summary>O valor pelo texto (aceita acentos, maiúsculas e o rótulo); null = não reconhecido.</summary>
    public static string Ler(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        string t = s.Trim().ToLowerInvariant().Replace("í", "i");
        if (t.StartsWith("cont", StringComparison.Ordinal)) return Continua;
        if (t.StartsWith("trasp", StringComparison.Ordinal) || t.StartsWith("emenda por trasp", StringComparison.Ordinal)) return Traspasse;
        if (t.StartsWith("luva", StringComparison.Ordinal) || t.StartsWith("emenda por luva", StringComparison.Ordinal)) return Luva;
        return null;
    }

    /// <summary>O valor reconhecido; vazio ou desconhecido = contínua.</summary>
    public static string Normalizar(string s) => Ler(s) ?? Continua;

    /// <summary>Texto curto para a tabela da análise e a memória.</summary>
    public static string Rotulo(string s) => Normalizar(s) switch
    {
        Traspasse => "traspasse",
        Luva => "luva",
        _ => "contínua",
    };
}
