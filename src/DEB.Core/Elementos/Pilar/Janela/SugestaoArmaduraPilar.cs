using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.Calculo;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Resultado de <see cref="SugestaoArmaduraPilar.Sugerir"/>.</summary>
public sealed class ResultadoSugestaoPilar
{
    /// <summary>Os dados com a armadura sugerida (φℓ, barras por face, φt, s); null quando nenhum candidato atende.</summary>
    public DadosPilarJanela Dados { get; set; }
    /// <summary>O cálculo completo da sugestão (o mesmo que a janela mostra depois).</summary>
    public CalculoJanelaPilar Calculo { get; set; }
    public string Mensagem { get; set; } = "";
    public int CalculosCompletos { get; set; }
    public long Milissegundos { get; set; }
    /// <summary>Os candidatos levados ao cálculo completo e o que deu (para o relatório da busca).</summary>
    public List<string> Tentativas { get; } = new List<string>();
}

/// <summary>
/// D75, etapa 3: armadura sugerida pelo cálculo. Procura a armadura longitudinal mais leve (cantos + barras por face, uma bitola) que
/// cumpre os espaçamentos, As,mín e As ≤ 4 % Ac fora das emendas (o limite de 8 % da NBR 6118 17.3.5.3.2 conta as emendas) e a
/// flexo-compressão oblíqua; os estribos saem das regras de 18.4.3 e do cisalhamento (modelo I). A triagem usa os esforços já
/// calculados (seções mais solicitadas de cada combinação); o candidato que passa é conferido pelo método geral completo, porque
/// menos armadura dá mais 2ª ordem — se não passar, a busca segue pelos mais pesados, triados também pelos esforços dele (× 0,93);
/// sem equilíbrio, pula para 1,35 × As. O resultado é sempre um cálculo completo que atende.
/// </summary>
public static class SugestaoArmaduraPilar
{
    public static readonly double[] BitolasLong = { 10, 12.5, 16, 20, 25, 32 };
    public static readonly double[] BitolasEst = { 6.3, 8, 10, 12.5 };
    private const int MaxCompletos = 10, MaxPontosTriagem = 24;
    /// <summary>Folga da sugestão: Md/MRd ≤ 0,99, para a armadura sugerida não ficar no fio (um arredondamento a faria falhar).</summary>
    public const double AproveitamentoMax = 0.99;

    /// <summary>Grupos de verificação que a armadura resolve (λ, deslocamento e biela dependem da seção, não da armadura).</summary>
    private static bool DaArmadura(VerificacaoPilar v) =>
        v.Grupo == "Flexo-compressão oblíqua" || v.Grupo == "Armadura longitudinal" || v.Grupo == "Estribos" ||
        (v.Grupo == "Cisalhamento (modelo I)" && !v.Item.Contains("VRd2")) || v.Item == "Equilíbrio na combinação" ||
        (v.Grupo == "Incêndio" && !v.Valor.StartsWith("nula"));

    public static ResultadoSugestaoPilar Sugerir(DadosPilarJanela dados, CalculoJanelaPilar atual = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = new ResultadoSugestaoPilar();
        var c0 = atual ?? CalculoJanelaPilar.Rodar(dados);
        var d0 = c0.Dados;
        var triagemBase = Triagem(c0);
        var triagemFalha = new List<(double N, double My, double Mz)>();
        double ndMax = c0.Elu.SelectMany(e => e.R.Secoes).Select(s => s.N).DefaultIfEmpty(0).Max();
        var testados = new HashSet<string>();
        var reprovadosBase = new HashSet<string>(); var aprovadosBase = new HashSet<string>();
        var lista = Candidatos(d0, ndMax).ToList();
        // maior As que já falhou (sem equilíbrio com a armadura atual: nada mais leve que ela resolve)
        double asFalha = c0.Elu.All(e => e.R.Convergiu) ? 0 : d0.Secao().As;
        double asPiso = asFalha * 1.0001;
        DadosPilarJanela melhor = null; CalculoJanelaPilar melhorC = null;
        while (r.CalculosCompletos < MaxCompletos)
        {
            DadosPilarJanela cand = null; (double Phi, int Nx, int Ny, double As) k = default;
            // antes de achar uma que atende: a mais leve que passa na triagem; depois, a do meio do intervalo entre a maior que falhou e a
            // melhor (bissecção: cada cálculo completo é caro, e sem equilíbrio mais ainda)
            double asMelhor = melhor == null ? double.MaxValue : melhor.Secao().As, meio = melhor == null ? 0 : (asFalha + asMelhor) / 2;
            var ordem = lista.Where(q => q.As >= asPiso && q.As < asMelhor - 1e-9 && !testados.Contains($"{q.Phi}|{q.Nx}|{q.Ny}"));
            if (melhor != null) ordem = ordem.OrderBy(q => Math.Abs(q.As - meio));   // estável: empate fica na ordem da lista
            foreach (var q in ordem)
            {
                string chave = $"{q.Phi}|{q.Nx}|{q.Ny}";
                if (reprovadosBase.Contains(chave)) continue;
                var x = d0.Copia(); x.PhiL = q.Phi; x.Nx = q.Nx; x.Ny = q.Ny;
                // triagem rápida: interação nas seções mais solicitadas já conhecidas; o ponto que reprova vai para a frente (costuma
                // reprovar o seguinte também), e quem os esforços de partida reprovam fica fora da busca toda
                var sec = x.Secao();
                if (!aprovadosBase.Contains(chave))
                {
                    if (Reprova(sec, triagemBase)) { reprovadosBase.Add(chave); continue; }
                    aprovadosBase.Add(chave);
                }
                if (Reprova(sec, triagemFalha)) continue;
                if (!Estribos(x, c0)) continue;
                EstribosPilarJanela.AjustarSuplementares(x);
                cand = x; k = q; break;
            }
            if (cand == null) break;
            testados.Add($"{k.Phi}|{k.Nx}|{k.Ny}");
            // candidatos sem as fases transitórias (a montagem roda outro método geral); a sugestão final é conferida com elas
            var c = CalculoJanelaPilar.Rodar(cand, true, semFases: true);
            r.CalculosCompletos++;
            bool equilibrio = c.Elu.All(e => e.R.Convergiu);
            var falhas = c.Verificacoes.Where(v => v.Situacao == "nao" && DaArmadura(v)).ToList();
            double aprC = c.SecoesCriticas.Select(s => s.Aproveitamento).DefaultIfEmpty(0).Max();
            if (falhas.Count == 0 && aprC > AproveitamentoMax)
                falhas.Add(new VerificacaoPilar { Item = $"folga da sugestão (Md/MRd ≤ {Fmt.Virgula(AproveitamentoMax, "0.00")})" });
            string nome = $"{SecaoArmadaPilar.NumeroBarras(cand)} φ{Fmt.Virgula(cand.PhiL, "0.#")} ({Fmt.Virgula(k.As, "0.00")} cm²)";
            double apr = c.SecoesCriticas.Select(s => s.Aproveitamento).DefaultIfEmpty(double.NaN).Max();
            r.Tentativas.Add((!equilibrio ? nome + ": sem equilíbrio em alguma combinação"
                : nome + $": Md/MRd {Fmt.Virgula(apr, "0.00")}" + (falhas.Count == 0 ? " — atende" : string.Concat(falhas.Select(v => "; não atende " + v.Item)))) +
                $" [{c.Milissegundos} ms]");
            if (equilibrio && falhas.Count == 0)
            {
                // atende: volta ao intervalo entre a maior falha e ele, à procura de um mais leve
                melhor = c.Dados; melhorC = c;
                asPiso = asFalha * 1.0001;
                // no intervalo, só o cálculo completo decide: a triagem pelos esforços de quem falhou descartaria candidatos bons
                triagemFalha = new List<(double N, double My, double Mz)>();
                continue;
            }
            asFalha = Math.Max(asFalha, k.As);
            if (!equilibrio)
                // sem equilíbrio: cada cálculo assim é caro; antes de achar uma que atende, pula para armaduras bem mais pesadas
                asPiso = melhor == null ? k.As * 1.35 : k.As * 1.0001;
            else
            {
                // menos armadura dá mais 2ª ordem: os próximos são mais pesados que este, e a triagem usa os esforços dele um pouco
                // reduzidos (com mais armadura a 2ª ordem cai; reduzidos para não descartar quem atenderia com os próprios esforços)
                asPiso = k.As * 1.0001;
                if (melhor == null) triagemFalha = Triagem(c).Select(q => (q.N, 0.93 * q.My, 0.93 * q.Mz)).ToList();
            }
        }
        if (melhor != null)
        {
            var cand = melhor; var c = CalculoJanelaPilar.Rodar(melhor);
            r.CalculosCompletos++;
            r.Dados = c.Dados; r.Calculo = c;
            var resto = c.Verificacoes.Where(v => v.Situacao == "nao").ToList();
            r.Mensagem = $"Sugestão: {SecaoArmadaPilar.NumeroBarras(cand)} φ{Fmt.Virgula(cand.PhiL, "0.#")} " +
                         $"({Fmt.Virgula(cand.Secao().As, "0.00")} cm², {Fmt.Virgula(cand.Secao().As / (cand.B * cand.H) * 100, "0.00")} %) e estribos " +
                         $"φ{Fmt.Virgula(cand.PhiT, "0.#")} c/{Fmt.Virgula(cand.St, "0.#")}; Md/MRd máx. " +
                         $"{Fmt.Virgula(c.SecoesCriticas.Select(s => s.Aproveitamento).DefaultIfEmpty(0).Max(), "0.00")}." +
                         (resto.Any(v => v.Grupo != "Consolos" && v.Grupo != "Fases transitórias" && v.Grupo != "Emenda" && v.Grupo != "Protensão") ? " Ainda não atende, e a armadura não resolve: " +
                             string.Join("; ", resto.Where(v => v.Grupo != "Consolos" && v.Grupo != "Fases transitórias" && v.Grupo != "Emenda" && v.Grupo != "Protensão").Select(v => v.Item)) + " (mude a seção)." : "") +
                         (resto.Any(v => v.Grupo == "Fases transitórias") ? " Fase transitória que não atende (reveja alças, furo, fcj ou o vento de montagem): " +
                             string.Join("; ", resto.Where(v => v.Grupo == "Fases transitórias").Select(v => v.Item)) + "." : "") +
                         (resto.Any(v => v.Grupo == "Protensão") ? " Protensão que não atende (reveja as cordoalhas, σpi ou o embutimento): " +
                             string.Join("; ", resto.Where(v => v.Grupo == "Protensão").Select(v => v.Item)) + "." : "") +
                         (resto.Any(v => v.Grupo == "Emenda") ? " Emenda que não atende (reveja as barras da junta, a ancoragem ou o graute): " +
                             string.Join("; ", resto.Where(v => v.Grupo == "Emenda").Select(v => v.Item)) + "." : "") +
                         (resto.Any(v => v.Grupo == "Consolos") ? " Consolo que não atende (troque o tipo no catálogo): " +
                             string.Join("; ", resto.Where(v => v.Grupo == "Consolos").Select(v => v.Item)) + "." : "");
        }
        if (r.Dados == null)
            r.Mensagem = r.CalculosCompletos >= MaxCompletos
                ? $"Nenhuma armadura atendeu em {MaxCompletos} cálculos completos: a seção parece pequena para as cargas (aumente b ou h)."
                : "Nenhuma armadura com uma bitola e as barras por face atende os espaçamentos e a flexo-compressão: aumente a seção.";
        r.Milissegundos = sw.ElapsedMilliseconds;
        return r;
    }

    /// <summary>Candidatos que cumprem as regras de detalhamento, do mais leve ao mais pesado (empate: menos barras, arranjo equilibrado).</summary>
    public static IEnumerable<(double Phi, int Nx, int Ny, double As)> Candidatos(DadosPilarJanela d, double ndMax)
    {
        double ac = d.B * d.H, bMin = Math.Min(d.B, d.H), fyd = d.Fyk / d.GamaS / 10;
        double asMin = Math.Max(0.15 * ndMax / fyd, 0.004 * ac), asMax = 0.04 * ac;
        double eixoLim = Math.Min(40, 2 * bMin);
        var l = new List<(double, int, int, double)>();
        foreach (double phi in BitolasLong.Where(p => p <= bMin * 10 / 8 + 1e-9))
        {
            double phiT = BitolaEstribo(phi);
            double a = d.Cobrimento + phiT / 10 + phi / 20, livreMin = Math.Max(2.0, Math.Max(phi / 10, 1.2 * 1.9));
            for (int nx = 2; nx <= 20; nx++)
                for (int ny = 2; ny <= 20; ny++)
                {
                    double ex = (d.B - 2 * a) / (nx - 1), ey = (d.H - 2 * a) / (ny - 1);
                    if (Math.Min(ex, ey) - phi / 10 < livreMin - 1e-9 || Math.Max(ex, ey) > eixoLim + 1e-9) continue;
                    int n = 2 * nx + 2 * (ny - 2);
                    double As = n * Math.PI * phi * phi / 400;
                    if (As < asMin - 1e-9 || As > asMax + 1e-9) continue;
                    l.Add((phi, nx, ny, As));
                }
        }
        // empate no As: menos barras e, entre arranjos com as mesmas barras, os espaçamentos mais parecidos nas duas direções
        double Desequilibrio((double Phi, int Nx, int Ny, double As) k) => Math.Abs(d.B / (k.Nx - 1) - d.H / (k.Ny - 1));
        return l.OrderBy(k => Math.Round(k.Item4, 3)).ThenBy(k => 2 * k.Item2 + 2 * k.Item3).ThenBy(Desequilibrio);
    }

    /// <summary>Menor bitola de estribo usual ≥ máx(5 mm; φℓ/4).</summary>
    public static double BitolaEstribo(double phiL) => BitolasEst.First(p => p >= Math.Max(5, phiL / 4) - 1e-9 || p == BitolasEst[BitolasEst.Length - 1]);

    /// <summary>
    /// φt e s do trecho corrente: s ≤ mín(20 cm; menor dimensão; 12·φℓ) (18.4.3) e o cisalhamento com 2 ramos, Vc sem o acréscimo da
    /// compressão (o mesmo da verificação); s arredondado para baixo (múltiplo de 5 cm a partir de 10 cm). Falso se nem φ12,5 c/5 basta.
    /// </summary>
    public static bool Estribos(DadosPilarJanela d, CalculoJanelaPilar c)
    {
        double sMax = Math.Min(20, Math.Min(Math.Min(d.B, d.H), 12 * d.PhiL / 10));
        double fcd = d.Fck / d.GamaC / 10, fctd = (d.Fck <= 50 ? 0.21 * Math.Pow(d.Fck, 2.0 / 3) : 0.7 * 2.12 * Math.Log(1 + 0.11 * d.Fck)) / d.GamaC / 10;
        double fywd = Math.Min(d.Fyk / d.GamaS, 435) / 10;
        foreach (double phiT in BitolasEst.Where(p => p >= BitolaEstribo(d.PhiL) - 1e-9))
        {
            double s = sMax;
            foreach (char dir in new[] { 'x', 'y' })
            {
                double bw = dir == 'x' ? d.H : d.B, hh = dir == 'x' ? d.B : d.H;
                double dUtil = hh - (d.Cobrimento + phiT / 10 + d.PhiL / 20);
                double vc = 0.6 * fctd * bw * dUtil;
                double vsd = c.Elu.SelectMany(e => e.R.Secoes).Select(q => Math.Abs(dir == 'x' ? q.Vy : q.Vz)).DefaultIfEmpty(0).Max();
                if (vsd > vc) s = Math.Min(s, 2 * Math.PI * phiT * phiT / 400 * 0.9 * dUtil * fywd / (vsd - vc));
            }
            s = s >= 10 ? Math.Floor(s / 5 + 1e-9) * 5 : Math.Floor(s + 1e-9);
            if (s >= 5) { d.PhiT = phiT; d.St = s; return true; }
        }
        return false;
    }

    /// <summary>Algum ponto (N, My, Mz) passa da folga na seção; o que reprovou vai para o início da lista.</summary>
    private static bool Reprova(SecaoArmada sec, List<(double N, double My, double Mz)> pts)
    {
        for (int i = 0; i < pts.Count; i++)
        {
            var t = pts[i];
            if (FlexoCompressaoObliqua.Aproveitamento(sec, t.N, t.My, t.Mz) <= AproveitamentoMax) continue;
            if (i > 0) { pts.RemoveAt(i); pts.Insert(0, t); }
            return true;
        }
        return false;
    }

    /// <summary>As seções mais solicitadas de cada combinação ELU (base, as 3 de maior momento e a de maior Nd).</summary>
    private static List<(double N, double My, double Mz)> Triagem(CalculoJanelaPilar c)
    {
        var l = new List<(double, double, double)>();
        foreach (var e in c.Elu.Where(e => e.R.Convergiu && e.R.Secoes.Count > 0))
        {
            var s = e.R.Secoes;
            var esc = s.OrderByDescending(q => Math.Sqrt(q.MyTot * q.MyTot + q.MzTot * q.MzTot)).Take(3)
                .Concat(new[] { s[0], s.OrderByDescending(q => q.N).First() });
            foreach (var q in esc.Distinct()) l.Add((q.N, q.MyTot, q.MzTot));
        }
        // só os pontos que mais aproveitam a seção deste cálculo: cada interação oblíqua custa caro, e o candidato que passa na triagem
        // é avaliado em todos os pontos (com muitas combinações — a ponte rolante — eram mais de 100); a triagem só filtra, quem decide
        // é o cálculo completo
        if (l.Count <= MaxPontosTriagem) return l;
        var sec = c.Dados.Secao();
        return l.Select(p => (P: p, A: FlexoCompressaoObliqua.Aproveitamento(sec, p.Item1, p.Item2, p.Item3)))
                .OrderByDescending(x => double.IsNaN(x.A) ? double.MaxValue : x.A).Take(MaxPontosTriagem).Select(x => x.P).ToList();
    }
}
