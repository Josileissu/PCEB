using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.PreMoldado;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Um trecho de estribos do pilar (cm a partir do pé), com o arranjo dos suplementares.</summary>
public sealed class TrechoEstriboPilar
{
    public string Nome { get; set; } = "";
    public double Y1 { get; set; }
    public double Y2 { get; set; }
    public double PhiT { get; set; }
    public double S { get; set; }
    public TipoSuplementar Suplementar { get; set; }
    public ArranjoSuplementar Arranjo { get; set; }
}

/// <summary>
/// D75, etapa 3 (04/12/2026, "uma lista configurando os níveis e aplicando os estribos nessa faixa/zona"): as zonas de estribos da
/// janela viram trechos pela mesma regra do template (<see cref="TemplatePilarPreMoldado.MontarZonas"/>: onde se sobrepõem vale o menor
/// espaçamento; nos vãos, o trecho corrente), e cada trecho ganha o arranjo dos suplementares (<see cref="SuplementaresPilar"/>).
/// </summary>
public static class EstribosPilarJanela
{
    /// <summary>Padrão do escritório (o mesmo do template PP-1): base até 160 cm acima do cálice, topo nos últimos 100 cm.</summary>
    public const double BaseAcimaDoCalice = 160, TopoComprimento = 100;

    /// <summary>Trecho [y1, y2] da zona, em cm a partir do pé; null se a referência não existe (nível apagado).</summary>
    public static (double Y1, double Y2)? Intervalo(DadosPilarJanela d, ZonaEstriboJanela z)
    {
        double a = Math.Min(z.De, z.Ate), b = Math.Max(z.De, z.Ate);
        string r = (z.Ref ?? "").Trim();
        double y1, y2;
        if (r.Length == 0 || r.Equals("pe", StringComparison.OrdinalIgnoreCase)) { y1 = a; y2 = b; }
        else if (r.Equals("topo", StringComparison.OrdinalIgnoreCase)) { y1 = d.Comprimento - b; y2 = d.Comprimento - a; }
        else
        {
            var n = d.Niveis.FirstOrDefault(q => string.Equals(q.Nome?.Trim(), r, StringComparison.OrdinalIgnoreCase));
            if (n == null) return null;
            y1 = n.Cota + a; y2 = n.Cota + b;
        }
        y1 = Math.Max(0, y1); y2 = Math.Min(d.Comprimento, y2);
        return y2 - y1 < 1 ? ((double, double)?)null : (y1, y2);
    }

    /// <summary>As barras longitudinais na seção (cm, origem no canto; x ao longo de b).</summary>
    public static List<(double X, double Y)> Barras(DadosPilarJanela d) => SecaoArmadaPilar.Barras(d).Select(p => (p.Y, p.Z)).ToList();

    /// <summary>Os trechos do pé ao topo, com os suplementares montados.</summary>
    public static List<TrechoEstriboPilar> Trechos(DadosPilarJanela d, List<string> avisos = null)
    {
        var lista = new List<ZonaEstribo>();
        foreach (var z in d.Zonas)
        {
            var iv = Intervalo(d, z);
            if (iv == null) { avisos?.Add($"Zona de estribos \"{z.Nome}\": referência \"{z.Ref}\" inexistente ou trecho fora do pilar."); continue; }
            lista.Add(new ZonaEstribo { Nome = string.IsNullOrWhiteSpace(z.Nome) ? "zona" : z.Nome, Y1 = iv.Value.Y1, Y2 = iv.Value.Y2, Bitola = z.PhiT, Esp = z.S, Suplementar = z.Suplementar });
        }
        var corrente = new ZonaEstribo { Nome = "corrente", Bitola = d.PhiT, Esp = d.St, Suplementar = d.SupCorrente };
        var barras = Barras(d);
        return TemplatePilarPreMoldado.MontarZonas(lista, 0, d.Comprimento, corrente, avisos).Select(z => new TrechoEstriboPilar
        {
            Nome = z.Nome, Y1 = z.Y1, Y2 = z.Y2, PhiT = z.Bitola, S = z.Esp, Suplementar = z.Suplementar,
            Arranjo = SuplementaresPilar.Montar(z.Suplementar, barras, z.Bitola),
        }).ToList();
    }

    /// <summary>O suplementar mais simples que protege todas as barras com a bitola dada: nenhum, ou grampos nas barras.</summary>
    public static TipoSuplementar SuplementarMinimo(DadosPilarJanela d, double phiT) =>
        SuplementaresPilar.Montar(TipoSuplementar.Nenhum, Barras(d), phiT).Desprotegidas.Count == 0 ? TipoSuplementar.Nenhum : TipoSuplementar.Grampos;

    /// <summary>
    /// Zonas padrão (as do template PP-1, presas ao pilar da janela): base do pé até 160 cm acima do cálice com φ8 c/10 e topo nos
    /// últimos 100 cm com φ8 c/5 (φt nunca menor que o corrente), com o suplementar mínimo de cada uma.
    /// </summary>
    public static List<ZonaEstriboJanela> Padrao(DadosPilarJanela d)
    {
        double phi = Math.Max(8, d.PhiT);
        return new List<ZonaEstriboJanela>
        {
            new ZonaEstriboJanela { Nome = "base", Ref = "pe", De = 0, Ate = d.Embutimento + BaseAcimaDoCalice, PhiT = phi, S = 10, Suplementar = SuplementarMinimo(d, phi) },
            new ZonaEstriboJanela { Nome = "topo", Ref = "topo", De = 0, Ate = TopoComprimento, PhiT = phi, S = 5, Suplementar = SuplementarMinimo(d, phi) },
        };
    }

    /// <summary>
    /// Ajusta os suplementares ao arranjo das longitudinais (sugestão de armadura): onde o tipo escolhido deixa barras sem proteção, troca
    /// por grampos; onde não precisa de nenhum, mantém o escolhido. Zonas com φt menor que φℓ/4 sobem para a bitola mínima e com s acima
    /// do máximo da 18.4.3 descem para ele.
    /// </summary>
    public static void AjustarSuplementares(DadosPilarJanela d)
    {
        var barras = Barras(d);
        TipoSuplementar Ok(TipoSuplementar t, double phi) =>
            SuplementaresPilar.Montar(t, barras, phi).Desprotegidas.Count == 0 ? t : TipoSuplementar.Grampos;
        d.SupCorrente = Ok(d.SupCorrente, d.PhiT);
        double sMax = Math.Min(20, Math.Min(Math.Min(d.B, d.H), 12 * d.PhiL / 10));
        foreach (var z in d.Zonas)
        {
            z.PhiT = Math.Max(z.PhiT, SugestaoArmaduraPilar.BitolaEstribo(d.PhiL));
            if (z.S > sMax) z.S = sMax >= 10 ? Math.Floor(sMax / 5 + 1e-9) * 5 : Math.Floor(sMax + 1e-9);
            z.Suplementar = Ok(z.Suplementar, z.PhiT);
        }
    }
}
