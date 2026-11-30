using System;
using System.Collections.Generic;
using DEB.Core.Documentacao;
using DEB.Core.Geometria;
using DEB.Core.Geometria.Secao;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Metalica;

/// <summary>
/// Modelo canônico da barra de perfil I/H (D26, D48): o perfil, o aço, os comprimentos de flambagem e os casos de esforços
/// moram aqui. As resistências e as verificações da NBR 8800:2024 saem do mesmo modelo (<see cref="BarraAco"/>); o desenho é
/// apenas uma representação. A seção genérica (D28) é montada pelas dimensões do perfil, sem os raios de concordância — as
/// propriedades de cálculo continuam as do <see cref="PerfilI"/>.
/// </summary>
public sealed class PerfilIModelo
{
    public PerfilI Perfil { get; set; }
    public AcoEstrutural Aco { get; set; }
    public ComprimentosBarra Comprimentos { get; set; } = new ComprimentosBarra();
    public List<EsforcosAco> Casos { get; } = new List<EsforcosAco>();
    public string Grupo { get; set; } = "";

    /// <summary>Comprimento da barra para a geometria (cm); 0 = o maior comprimento de flambagem informado.</summary>
    public double Comprimento { get; set; }

    /// <summary>Comprimento usado na geometria (cm).</summary>
    public double ComprimentoGeometria =>
        Comprimento > 0 ? Comprimento : Math.Max(Comprimentos?.Lx ?? 0, Math.Max(Comprimentos?.Ly ?? 0, Comprimentos?.Lz ?? 0));

    /// <summary>Seção transversal genérica (cm), sem os raios de concordância; null se o perfil não forma uma seção I/H.</summary>
    public SecaoTransversal Secao
    {
        get
        {
            if (Perfil == null || Perfil.D <= 0 || Perfil.Bf <= 0 || Perfil.Tf <= 0 || Perfil.Tw <= 0 ||
                Perfil.D <= 2 * Perfil.Tf || Perfil.Bf <= Perfil.Tw)
                return null;
            double balanco = (Perfil.Bf - Perfil.Tw) / 20;   // mm → cm, de cada lado da alma
            return SecaoTransversal.I(Perfil.Tw / 10, Perfil.D / 10, Perfil.Tf / 10, balanco, balanco, Perfil.Tf / 10, balanco, balanco);
        }
    }

    /// <summary>Elemento linear genérico (seção + comprimento), fonte da geometria no CAD e no Revit.</summary>
    public ElementoLinear Elemento => Secao == null
        ? null
        : new ElementoLinear { Secao = Secao, Comprimento = ComprimentoGeometria };

    /// <summary>Volume de aço (m³), pela área do catálogo (com os raios de concordância).</summary>
    public double Volume() => Perfil == null ? 0 : Perfil.A * ComprimentoGeometria / 1e6;

    /// <summary>Massa (kg), pela massa linear do catálogo.</summary>
    public double Massa() => Perfil == null ? 0 : Perfil.Massa * ComprimentoGeometria / 100;

    /// <summary>True quando há dados suficientes para calcular as resistências e as verificações.</summary>
    public bool PodeCalcular =>
        Perfil != null && Aco != null && Comprimentos != null &&
        Perfil.D > 0 && Perfil.Bf > 0 && Perfil.Tf > 0 && Perfil.Tw > 0 && Perfil.D > 2 * Perfil.Tf && Perfil.Bf > Perfil.Tw &&
        Aco.Fy > 0 && Aco.Fu > 0 &&
        Comprimentos.Lx > 0 && Comprimentos.Ly > 0 && Comprimentos.Lz > 0 && Comprimentos.Lb >= 0 && Comprimentos.Cb > 0;

    /// <summary>Validação do modelo (avisos, não bloqueia).</summary>
    public List<string> Validar()
    {
        var avisos = new List<string>();
        if (Perfil == null)
        {
            avisos.Add("Perfil não informado ou não reconhecido no catálogo.");
        }
        else
        {
            if (Perfil.D <= 0) avisos.Add("Perfil: altura d deve ser positiva.");
            if (Perfil.Bf <= 0) avisos.Add("Perfil: largura bf deve ser positiva.");
            if (Perfil.Tf <= 0) avisos.Add("Perfil: espessura da mesa tf deve ser positiva.");
            if (Perfil.Tw <= 0) avisos.Add("Perfil: espessura da alma tw deve ser positiva.");
            if (Perfil.D > 0 && Perfil.Tf > 0 && Perfil.D <= 2 * Perfil.Tf) avisos.Add("Perfil: d ≤ 2·tf (não sobra alma).");
            if (Perfil.Bf > 0 && Perfil.Tw > 0 && Perfil.Bf <= Perfil.Tw) avisos.Add("Perfil: bf ≤ tw (mesas inexistentes).");
        }
        if (Aco == null) avisos.Add("Aço não informado.");
        else if (Aco.Fy <= 0 || Aco.Fu <= 0) avisos.Add("Aço: fy e fu devem ser positivos.");

        if (Comprimentos == null)
        {
            avisos.Add("Comprimentos de flambagem não informados.");
        }
        else
        {
            if (Comprimentos.Lx <= 0) avisos.Add("Comprimento de flambagem Lx deve ser positivo.");
            if (Comprimentos.Ly <= 0) avisos.Add("Comprimento de flambagem Ly deve ser positivo.");
            if (Comprimentos.Lz <= 0) avisos.Add("Comprimento de flambagem Lz deve ser positivo (flambagem por torção não verificada).");
            if (Comprimentos.Lb < 0) avisos.Add("Comprimento destravado Lb não pode ser negativo.");
            if (Comprimentos.Cb <= 0) avisos.Add("Cb deve ser positivo.");
        }
        if (Casos.Count == 0) avisos.Add("Sem casos de esforços: as verificações não têm o que conferir.");
        return avisos;
    }

    /// <summary>Resistências de cálculo (kN, kN·cm) pela NBR 8800:2024.</summary>
    public ResistenciasAco Resistencias(double gamaA1 = BarraAco.GamaA1)
    {
        if (!PodeCalcular) throw new InvalidOperationException("Modelo incompleto: informe perfil, aço e comprimentos de flambagem.");
        return BarraAco.Resistencias(Perfil, Aco, Comprimentos, gamaA1);
    }

    /// <summary>Verificações MT1…MT8 para os casos do modelo, com o caso que governa cada uma.</summary>
    public ListaVerificacoes Verificar(out ResistenciasAco resistencias, double gamaA1 = BarraAco.GamaA1)
    {
        if (!PodeCalcular) throw new InvalidOperationException("Modelo incompleto: informe perfil, aço e comprimentos de flambagem.");
        return BarraAco.Verificar(Perfil, Aco, Comprimentos, Casos, Grupo, out resistencias, gamaA1);
    }

    /// <summary>Modelo pelo nome do perfil e do aço (null quando não reconhecidos; a validação avisa).</summary>
    public static PerfilIModelo De(string perfil, string aco, ComprimentosBarra comprimentos,
                                  IEnumerable<EsforcosAco> casos = null, string grupo = "") =>
        De(PerfilI.Buscar(perfil), AcoEstrutural.Buscar(aco), comprimentos, casos, grupo);

    /// <summary>Modelo a partir dos objetos já resolvidos.</summary>
    public static PerfilIModelo De(PerfilI perfil, AcoEstrutural aco, ComprimentosBarra comprimentos,
                                  IEnumerable<EsforcosAco> casos = null, string grupo = "")
    {
        var m = new PerfilIModelo { Perfil = perfil, Aco = aco, Comprimentos = comprimentos ?? new ComprimentosBarra(), Grupo = grupo ?? "" };
        if (casos != null) m.Casos.AddRange(casos);
        return m;
    }
}

/// <summary>
/// Resultado da barra de aço: as resistências e as verificações saem do mesmo <see cref="PerfilIModelo"/>, junto com a
/// geometria genérica e a massa.
/// </summary>
public sealed class ResultadoPerfilI
{
    public PerfilIModelo Modelo { get; }
    public ResistenciasAco Resistencias { get; }
    public ListaVerificacoes Verificacoes { get; }

    public ResultadoPerfilI(PerfilIModelo modelo, ResistenciasAco resistencias, ListaVerificacoes verificacoes)
    {
        Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));
        Resistencias = resistencias ?? throw new ArgumentNullException(nameof(resistencias));
        Verificacoes = verificacoes ?? throw new ArgumentNullException(nameof(verificacoes));
    }

    public SituacaoVerificacao Situacao => Verificacoes.Geral;
    public PassoMemoria Memoria => Resistencias.Memoria;
    public SecaoTransversal Secao => Modelo.Secao;
    public ElementoLinear Elemento => Modelo.Elemento;
    public double Massa => Modelo.Massa();
    public double Volume => Modelo.Volume();
}
