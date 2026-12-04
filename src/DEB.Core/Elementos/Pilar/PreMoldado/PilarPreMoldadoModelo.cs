using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Geometria.Secao;
using DEB.Core.Motor;
using DEB.Core.Elementos.Consolo;
using DEB.Core.Normas;
using DEB.Core.Normas.Verificacao;
using DEB.Core.Tabelas;
using VP = DEB.Core.Normas.Verificacao.VerificacoesPilar;

namespace DEB.Core.Elementos.Pilar.PreMoldado;

/// <summary>
/// Modelo canônico do pilar pré-moldado (D26, D28): a geometria, os cobrimentos por parte nomeada, as zonas de estribos,
/// a armadura por linha e os consolos moram aqui. O template do CAD e o modelo 3D do Revit leem este modelo; o desenho é
/// apenas uma representação. Enquanto a migração não estiver completa, o template ainda calcula partes do desenho diretamente.
/// </summary>
public sealed class PilarPreMoldadoModelo
{
    public double B { get; set; }
    public double H { get; set; }
    public double L { get; set; }
    public double Chanfro { get; set; }

    /// <summary>Seção transversal retangular, na abstração genérica por família (D28).</summary>
    public SecaoTransversal Secao => SecaoTransversal.Retangular(B, H);

    /// <summary>Cobrimentos por face interna (0 = +x, 1 = -y, 2 = -x, 3 = +y, 4 = topo, 5 = base), em cm.</summary>
    public double[] Cobrimentos { get; set; } = new double[6];

    /// <summary>Cobrimentos por parte nomeada, para as regras e o arranjo por família.</summary>
    public IReadOnlyDictionary<ParteSecao, double> CobrimentosPorParte =>
        FacesRetangulo.Cobrimentos(Cobrimentos.Take(4).ToArray());

    public List<ZonaEstribo> Zonas { get; set; } = new List<ZonaEstribo>();
    public List<LinhaLongitudinal> Linhas { get; set; } = new List<LinhaLongitudinal>();
    public List<ConsoloPilar> Consolos { get; set; } = new List<ConsoloPilar>();

    /// <summary>Volume de concreto da forma (m³), com chanfros.</summary>
    public double Volume() => (B * H - 2 * Chanfro * Chanfro) * L / 1e6;

    /// <summary>Volume total com os consolos (m³).</summary>
    public double VolumeTotal() => Volume() + Consolos.Sum(c => c.Volume);

    /// <summary>Altura do CG ao longo do eixo (cm), para o içamento.</summary>
    public double AlturaCG() => TemplatePilarPreMoldado.AlturaCG(B, H, L, Chanfro, Consolos);

    /// <summary>Posições das longitudinais pela seção nomeada e cobrimentos por parte.</summary>
    public PosicoesPorLinha PosicoesLongitudinais(double sCanto, double phiT) =>
        ArmaduraPorLinha.Posicoes(Secao, CobrimentosPorParte, phiT, Linhas, sCanto);

    /// <summary>
    /// Verificações normativas do pilar todo (regras únicas do núcleo), aplicadas sobre o modelo. Avisos, não bloqueiam.
    /// </summary>
    public void VerificarArmadura(ResultadoTemplate r, ValoresTemplate v)
    {
        var lista = new ListaVerificacoes();
        double bMm = B * 10, hMm = H * 10, menor = Math.Min(bMm, hMm);
        string aco = v["LongAco"], acoEst = v["EstAco"];
        double fck = v.Numero("Fck");
        lista.Add(VP.DimensaoMinima(bMm, hMm), false);
        lista.Add(VP.PilarParede(bMm, hMm), false);
        foreach (var phi in Linhas.Select(x => x.Bitola).Distinct())
            lista.Add(VP.BitolaLongitudinal(phi, menor), false);
        double phiEqMax = Linhas.Max(x => x.Bitola * Math.Sqrt(Math.Max(1, x.Feixe))), phiMin = Linhas.Min(x => x.Bitola);
        foreach (var z in Zonas.GroupBy(z => (z.Bitola, z.Esp)).Select(g => g.First()))
        {
            lista.Add(VP.BitolaEstribo(z.Bitola, phiEqMax, z.Esp * 10, TabelasNbr.Fyk(acoEst)), false);
            lista.Add(VP.EspacamentoEstribos(z.Esp * 10, menor, phiMin, aco), false);
        }
        lista.Add(VP.ConcretoAltaResistencia(fck), false);
        double yIni = Zonas.Min(z => z.Y1), yFim = Zonas.Max(z => z.Y2), y = yIni;
        foreach (var l in Linhas.Where(l => l.Arranjo == ArmaduraPorLinha.Cantos).OrderBy(l => l.Ini))
            if (l.Ini <= y + 1e-6) y = Math.Max(y, l.Fim);
        lista.Add(VP.Vertices(y, yFim), false);
        var dc = new DadosCobrimento
        {
            Classe = TabelasNbr.Classe(v["ClasseAgressividade"]), Elemento = ElementoCobrimento.VigaPilar, PreMoldado = true,
            FckMPa = fck, AguaCimentoAte045 = v.SimNao("AguaCimento045"),
            CobrimentoMm = Cobrimentos.Take(4).Min() * 10, MaiorBitolaMm = Zonas.Max(z => z.Bitola), AgregadoMm = v.Numero("DiamAgregado"),
        };
        foreach (var x in RegrasCobrimento.Verificar(dc)) lista.Add(x, false);
        foreach (var a in lista.Avisos()) if (!r.Avisos.Contains(a)) r.Avisos.Add(a);
        r.Verificacoes.Juntar(lista);
    }

    public static PilarPreMoldadoModelo De(ValoresTemplate v)
    {
        double l = v.Numero("L");
        var cob = TemplatePilarPreMoldado.Cobrimentos(v);
        double yIni = cob[5], yFim = l - cob[4];
        var ignorar = new List<string>();   // os avisos da leitura saem no desenho do template
        return De(v.Numero("B"), v.Numero("H"), l, Math.Max(0, v.Numero("Chanfro")), cob,
            TemplatePilarPreMoldado.LerZonas(v, yIni, yFim, l, ignorar),
            TemplatePilarPreMoldado.LerLongitudinais(v, yIni, yFim, ignorar),
            TemplatePilarPreMoldado.LerConsolos(v, TemplatePilarPreMoldado.Catalogo, l, ignorar));
    }

    public static PilarPreMoldadoModelo De(double b, double h, double l, double chanfro, double[] cobrimentos,
        List<ZonaEstribo> zonas, List<LinhaLongitudinal> linhas, List<ConsoloPilar> consolos) =>
        new PilarPreMoldadoModelo
        {
            B = b, H = h, L = l, Chanfro = chanfro, Cobrimentos = cobrimentos, Zonas = zonas, Linhas = linhas, Consolos = consolos,
        };

    /// <summary>
    /// C16 e C17 (o pilar como elemento-suporte do consolo): barras da face do consolo em toda a altura dele e a ancoragem
    /// do tirante no pilar, pelas regras únicas do núcleo. Avisos, não bloqueiam.
    /// </summary>
    public void VerificarSuporteConsolos(ResultadoTemplate r, ValoresTemplate v, Dictionary<int, List<BarraNaSecao>> posicoes)
    {
        var consolos = Consolos.Count > 0 ? Consolos : TemplatePilarPreMoldado.LerConsolos(v, TemplatePilarPreMoldado.Catalogo, L, new List<string>());
        if (consolos.Count == 0) return;
        var lista = new ListaVerificacoes();
        double phiEst = TemplatePilarPreMoldado.BitolaMaxEstribo(v), phiLong = TemplatePilarPreMoldado.BitolaMaxLongitudinal(v);
        string aco = v["LongAco"];
        double Dist(BarraNaSecao x, int f) => f == 1 ? B - x.X : f == 2 ? x.Y : f == 3 ? x.X : H - x.Y;
        var vistos = new HashSet<string>();
        foreach (var co in consolos)
            foreach (int f in co.Faces)
            {
                bool passante = co.Pares.Any(p => p.F1 == f || p.F2 == f);
                if (!vistos.Add($"{co.Tipo}|{f}|{passante}")) continue;
                var dados = new DadosConsolo
                {
                    Nome = co.Tipo, B = co.B, A = co.A, H = co.H, H1 = co.H1, Cob = Cobrimentos.Take(4).Min(),
                    TirN = co.TirN, TirPhi = co.TirPhi, TirAlca = co.Laco, FckMPa = v.Numero("Fck"), FykMPa = TabelasNbr.Fyk(aco),
                };
                // consolo de topo (rente ao topo do pilar): as barras param um cobrimento abaixo; valem as que chegam a 10 cm do topo
                double zSup = co.ZTopo >= L - 10 ? Math.Min(co.ZTopo, L - 10) : co.ZTopo;
                var barras = Linhas.Where(l => l.Ini <= co.ZTopo - co.H + 1e-6 && l.Fim >= zSup - 1e-6)
                                   .SelectMany(l => posicoes.TryGetValue(l.Linha, out var p) ? p : new List<BarraNaSecao>()).ToList();
                double asFace = 0;
                if (barras.Count > 0)
                {
                    double dMin = barras.Min(x => Dist(x, f));
                    asFace = barras.Where(x => Dist(x, f) <= dMin + 1).Sum(x => x.Feixe * Math.PI * x.Bitola * x.Bitola / 400);
                }
                lista.Add(VerificacoesConsolo.ArmaduraNaFaceDoSuporte(dados, TemplatePilarPreMoldado.FaceExibida(f).ToString(), asFace));
                double prof = f == 1 || f == 3 ? B : H;
                int oposta = (f + 1) % 4 + 1;
                double disp = BarrasConsolo.FimNoPilar(prof, Cobrimentos[oposta - 1], phiEst, phiLong);
                lista.Add(VerificacoesConsolo.AncoragemNoSuporte(dados, passante, disp, true, aco));
            }
        foreach (var a in lista.Avisos()) if (!r.Avisos.Contains(a)) r.Avisos.Add(a);
        r.Verificacoes.Juntar(lista);
    }

    /// <summary>Validação do modelo (avisos, não bloqueia): dimensões, cobrimentos, zonas, armadura e consolos.</summary>
    public List<string> Validar()
    {
        var avisos = new List<string>();
        if (B < 10) avisos.Add($"Seção: b = {B:0.#} cm abaixo do mínimo (10 cm).");
        if (H < 10) avisos.Add($"Seção: h = {H:0.#} cm abaixo do mínimo (10 cm).");
        if (L < 50) avisos.Add($"Comprimento: L = {L:0.#} cm abaixo do mínimo (50 cm).");
        if (Chanfro < 0 || Chanfro > 10) avisos.Add($"Chanfro: {Chanfro:0.#} cm fora do intervalo (0 a 10 cm).");
        for (int i = 0; i < Math.Min(4, Cobrimentos.Length); i++)
            if (Cobrimentos[i] < 1 || Cobrimentos[i] > 15)
                avisos.Add($"Cobrimento da face {i + 1}: {Cobrimentos[i]:0.#} cm fora do intervalo (1 a 15 cm).");
        for (int i = 4; i < Math.Min(6, Cobrimentos.Length); i++)
            if (Cobrimentos[i] < 1 || Cobrimentos[i] > 15)
                avisos.Add($"Cobrimento {(i == 4 ? "do topo" : "da base")}: {Cobrimentos[i]:0.#} cm fora do intervalo (1 a 15 cm).");
        foreach (var z in Zonas)
        {
            if (z.Y2 - z.Y1 < 1) avisos.Add($"Zona de estribos \"{z.Nome}\": trecho menor que 1 cm.");
            if (z.Bitola <= 0) avisos.Add($"Zona de estribos \"{z.Nome}\": bitola não informada.");
            if (z.Esp <= 0) avisos.Add($"Zona de estribos \"{z.Nome}\": espaçamento não informado.");
            if (z.Y1 < 0 || z.Y2 > L) avisos.Add($"Zona de estribos \"{z.Nome}\": fora do pilar.");
        }
        foreach (var l in Linhas)
        {
            if (l.Bitola <= 0) avisos.Add($"Longitudinal {l.Linha}: bitola não informada.");
            if (l.Fim - l.Ini < 10) avisos.Add($"Longitudinal {l.Linha}: trecho curto demais.");
            if (l.Feixe < 1 || l.Feixe > 3) avisos.Add($"Longitudinal {l.Linha}: feixe fora do intervalo (1 a 3).");
        }
        foreach (var c in Consolos)
        {
            if (c.ZTopo - c.H < 0) avisos.Add($"Consolo {c.Slot}: abaixo da base do pilar.");
            if (c.ZTopo > L) avisos.Add($"Consolo {c.Slot}: acima do topo do pilar.");
            if (c.Faces.Count == 0) avisos.Add($"Consolo {c.Slot}: nenhuma face informada.");
            if (c.B <= 0 || c.A <= 0 || c.H <= 0) avisos.Add($"Consolo {c.Slot}: dimensões inválidas.");
        }
        return avisos;
    }
}
