using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Geometria;
using DEB.Core.Elementos.Metalica.Ligacoes;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Metalica;

/// <summary>
/// Modelo canônico da ligação flexível por chapa de alma (D26, D48): os dados da ligação (viga, aços, parafusos, chapa e
/// solda), os casos de esforços e o pilar de apoio (opcional, só para a geometria do conjunto) moram aqui. As verificações
/// LC1…LC9 saem do mesmo modelo (<see cref="LigacaoChapaAlma"/>); o desenho é apenas uma representação.
/// </summary>
public sealed class ChapaAlmaModelo
{
    public DadosChapaAlma Dados { get; set; } = new DadosChapaAlma();
    /// <summary>Pilar de apoio; null = a ligação aparece só com a viga (a geometria do conjunto fica sem o suporte).</summary>
    public PerfilI Pilar { get; set; }
    public string Grupo { get; set; } = "";
    /// <summary>Casos de cálculo (nome, Vd em kN e Nd em kN, tração positiva).</summary>
    public List<(string Nome, double Vd, double Nd)> Casos { get; } = new List<(string, double, double)>();

    /// <summary>Largura da chapa (mm): da solda à borda livre (excentricidade + distância horizontal da borda).</summary>
    public double LarguraChapa => Dados == null ? 0 : Dados.A + Dados.EhChapa;

    /// <summary>Chapa como superfície genérica (cm): contorno retangular e espessura.</summary>
    public ElementoSuperficie Chapa
    {
        get
        {
            if (Dados == null || LarguraChapa <= 0 || Dados.AlturaChapa <= 0 || Dados.Tp <= 0) return null;
            double b = LarguraChapa / 10, h = Dados.AlturaChapa / 10;
            return new ElementoSuperficie
            {
                Contorno = new List<(double, double)> { (0, 0), (b, 0), (b, h), (0, h) },
                Espessura = Dados.Tp / 10,
            };
        }
    }

    /// <summary>Volume de aço da chapa (m³), sem descontar os furos.</summary>
    public double VolumeChapa() => Chapa?.Volume() ?? 0;

    /// <summary>Massa da chapa (kg), pela massa específica do aço (7.850 kg/m³).</summary>
    public double MassaChapa() => VolumeChapa() * 7850;

    /// <summary>True quando há dados suficientes para verificar a ligação.</summary>
    public bool PodeCalcular =>
        Dados != null && Dados.Viga != null && Dados.AcoViga != null && Dados.AcoChapa != null && Dados.Parafuso != null &&
        Dados.Viga.D > 0 && Dados.Viga.Tf > 0 && Dados.Viga.Tw > 0 && Dados.Viga.D > 2 * Dados.Viga.Tf &&
        Dados.Db > 0 && Dados.N >= 2 && Dados.S > 0 && Dados.Tp > 0 && Dados.Ev > 0 && Dados.EhChapa > 0 && Dados.EhViga > 0 &&
        Dados.A > 0 && Dados.Perna > 0 && Dados.Fw > 0;

    /// <summary>Validação do modelo (avisos, não bloqueia).</summary>
    public List<string> Validar()
    {
        var avisos = new List<string>();
        if (Dados == null)
        {
            avisos.Add("Dados da ligação não informados.");
            return avisos;
        }
        if (Dados.Viga == null)
        {
            avisos.Add("Viga não informada ou não reconhecida no catálogo.");
        }
        else
        {
            if (Dados.Viga.D <= 0) avisos.Add("Viga: altura d deve ser positiva.");
            if (Dados.Viga.Tf <= 0) avisos.Add("Viga: espessura da mesa tf deve ser positiva.");
            if (Dados.Viga.Tw <= 0) avisos.Add("Viga: espessura da alma tw deve ser positiva.");
            if (Dados.Viga.D > 0 && Dados.Viga.Tf > 0 && Dados.Viga.D <= 2 * Dados.Viga.Tf) avisos.Add("Viga: d ≤ 2·tf (não sobra alma).");
        }
        if (Dados.AcoViga == null) avisos.Add("Aço da viga não informado.");
        else if (Dados.AcoViga.Fy <= 0 || Dados.AcoViga.Fu <= 0) avisos.Add("Aço da viga: fy e fu devem ser positivos.");
        if (Dados.AcoChapa == null) avisos.Add("Aço da chapa não informado.");
        else if (Dados.AcoChapa.Fy <= 0 || Dados.AcoChapa.Fu <= 0) avisos.Add("Aço da chapa: fy e fu devem ser positivos.");
        if (Dados.Parafuso == null) avisos.Add("Parafuso não informado.");
        else if (Dados.Parafuso.Fub <= 0) avisos.Add("Parafuso: fub deve ser positivo.");

        if (Dados.Db <= 0) avisos.Add("Diâmetro do parafuso db deve ser positivo.");
        if (Dados.N < 2) avisos.Add("A ligação precisa de pelo menos 2 parafusos numa fila.");
        if (Dados.S <= 0) avisos.Add("Passo vertical s deve ser positivo.");
        if (Dados.Tp <= 0) avisos.Add("Espessura da chapa tp deve ser positiva.");
        if (Dados.Ev <= 0) avisos.Add("Distância vertical de borda ev deve ser positiva.");
        if (Dados.EhChapa <= 0) avisos.Add("Distância horizontal de borda da chapa ehChapa deve ser positiva.");
        if (Dados.EhViga <= 0) avisos.Add("Distância horizontal da ponta da viga ehViga deve ser positiva.");
        if (Dados.A <= 0) avisos.Add("Excentricidade a da solda à fila deve ser positiva.");
        if (Dados.Perna <= 0) avisos.Add("Perna do filete deve ser positiva.");
        if (Dados.Fw <= 0) avisos.Add("Resistência do eletrodo fw deve ser positiva.");

        if (Dados.Viga != null && Dados.Viga.D > 0 && Dados.Viga.Tf > 0 && Dados.AlturaChapa > 0)
        {
            double livre = Dados.Viga.D - 2 * Dados.Viga.Tf - 2 * Math.Max(Dados.Viga.R, 10);
            if (Dados.AlturaChapa > livre + 1e-6)
                avisos.Add($"Chapa ({Dados.AlturaChapa:0.#} mm) mais alta que a alma livre da viga ({livre:0.#} mm).");
        }
        if (Casos.Count == 0) avisos.Add("Sem casos de esforços: as verificações não têm o que conferir.");
        return avisos;
    }

    /// <summary>Verificações LC1…LC9 para os casos do modelo, com a memória de cálculo.</summary>
    public ListaVerificacoes Verificar(out PassoMemoria memoria, double gamaA1 = 1.10, double gamaA2 = 1.35)
    {
        if (!PodeCalcular) throw new InvalidOperationException("Modelo incompleto: informe viga, aços, parafuso, chapa, solda e pelo menos 2 parafusos.");
        return LigacaoChapaAlma.Verificar(Dados, Casos, Grupo, out memoria, gamaA1, gamaA2);
    }

    /// <summary>Geometria do conjunto em caixas (mm); sem pilar, só a chapa, a solda, os parafusos e a viga.</summary>
    public List<Caixa> Geometria() => GeometriaLigacao.MontarChapaAlma(Dados, Pilar);

    /// <summary>Modelo a partir dos dados já montados.</summary>
    public static ChapaAlmaModelo De(DadosChapaAlma dados, IEnumerable<(string Nome, double Vd, double Nd)> casos = null,
                                     PerfilI pilar = null, string grupo = "")
    {
        var m = new ChapaAlmaModelo { Dados = dados ?? new DadosChapaAlma(), Pilar = pilar, Grupo = grupo ?? "" };
        if (casos != null) m.Casos.AddRange(casos);
        return m;
    }

    /// <summary>
    /// Modelo pela proposta do PCEB para a viga (parafusos ø19 a cada 75 mm, chapa de 9,5 mm e filetes de 6 mm); o pilar
    /// entra só na geometria.
    /// </summary>
    public static ChapaAlmaModelo Proposta(PerfilI viga, AcoEstrutural acoViga, AcoEstrutural acoChapa, TipoParafuso parafuso,
                                           IEnumerable<(string Nome, double Vd, double Nd)> casos = null,
                                           PerfilI pilar = null, string grupo = "") =>
        De(DadosChapaAlma.Proposta(viga, acoViga, acoChapa, parafuso), casos, pilar, grupo);
}

/// <summary>
/// Resultado da ligação por chapa de alma: as verificações e a memória saem do mesmo <see cref="ChapaAlmaModelo"/>, junto
/// com a geometria e a massa da chapa.
/// </summary>
public sealed class ResultadoChapaAlma
{
    public ChapaAlmaModelo Modelo { get; }
    public ListaVerificacoes Verificacoes { get; }
    public PassoMemoria Memoria { get; }

    public ResultadoChapaAlma(ChapaAlmaModelo modelo, ListaVerificacoes verificacoes, PassoMemoria memoria)
    {
        Modelo = modelo ?? throw new ArgumentNullException(nameof(modelo));
        Verificacoes = verificacoes ?? throw new ArgumentNullException(nameof(verificacoes));
        Memoria = memoria ?? new PassoMemoria();
    }

    public SituacaoVerificacao Situacao => Verificacoes.Geral;
    public List<Caixa> Geometria => Modelo.Geometria();
    public ElementoSuperficie Chapa => Modelo.Chapa;
    public double VolumeChapa => Modelo.VolumeChapa();
    public double MassaChapa => Modelo.MassaChapa();
}
