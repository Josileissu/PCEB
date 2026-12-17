using System;
using System.Linq;
using DEB.Core.Documentacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

/// <summary>Memória de cálculo da protensão (passos P1 a P11), com as contas passo a passo (D71) e o que foi adotado onde o cálculo simplifica.</summary>
internal static class MemoriaProtensao
{
    private static string N(double x, string f = "0.##") => Fmt.Virgula(x, f);

    private const string TabelaAntesDe5Dias =
        "A Tabela 8.1 começa em t0 = 5 dias: com a liberação antes disso, φ e εcs são os de 5 dias (contra a segurança nas perdas e na contraflecha; " +
        "para mais precisão, Anexo A com a idade fictícia da cura — os dois valores podem ser digitados).";

    public static void Escrever(CalculoProtensao.Contexto c, ResultadoProtensao r)
    {
        var S = r.Secao; var m0 = r.Modelos[0]; int i = m0.IMeio;
        string xm = $"x = {N(m0.X[i], "0")} cm";

        var p1 = new PassoMemoria { Titulo = "P1. Protensão por pré-tração — cordoalhas e materiais" };
        p1.Linhas.Add($"CP-{N(c.Fptk / 10, "0")} {(c.Ep_.RelaxacaoBaixa ? "RB" : "RN")}: fptk = {N(c.Fptk, "0")} MPa; fpyk = 0,9·fptk; fpyd = fpyk/γs = {N(c.Fpyd, "0")} MPa; Ep = {N(c.Ep / 1000, "0")} GPa (8.4.4).");
        p1.Linhas.Add($"Concreto: fck = {N(c.Fck, "0.#")} MPa; fcj na liberação = {N(c.Fckj, "0.#")} MPa; Eci = {N(c.Eci, "0")} MPa; Eci(tj) = {N(c.Ecij, "0")} MPa; Ecs = {N(c.Ecs, "0")} MPa; " +
                      $"fctm = {N(c.Fctm)} MPa; fctm,j = {N(c.Fctmj)} MPa.");
        foreach (var g in r.Grupos)
            p1.Linhas.Add($"Grupo {g.Linha}: {g.Quantidade} ø{N(g.Bitola, "0.0")} (Ap = {g.Quantidade} × {N(g.Ap1, "0.000")} = {N(g.Ap, "0.000")} cm²) na fiada {g.Fiada} (y = {N(g.Y, "0.#")} cm); " +
                          $"F = {N(g.ForcaTf)} tf → σpi = F/Ap1 = {N(g.SigmaPi, "0")} MPa ≤ 0,77·fptk = {N(0.77 * c.Fptk, "0")} MPa; isolamento {N(g.IsolE, "0.#")} cm (esq.) e {N(g.IsolD, "0.#")} cm (dir.)" +
                          (g.Ini > 0 || g.Fim < c.L ? $"; cordoalha de x = {N(g.Ini, "0.#")} a {N(g.Fim, "0.#")} cm (cortada no recorte do dente)" : "") + ".");
        p1.Linhas.Add($"Força total: P = Σ n·Ap1·σpi = {N(r.Grupos.Sum(g => g.Ap * g.SigmaPi / 10), "0")} kN ({r.Grupos.Sum(g => g.Quantidade)} cordoalhas).");
        r.Memoria.Add(p1);

        var p2 = new PassoMemoria { Titulo = "P2. Seção (pré-moldada e composta)" };
        p2.Linhas.Add($"Seção do vão por perfil de larguras: A = {N(S.A, "0")} cm²; yc = {N(S.Yc, "0.0")} cm (do fundo); I = {N(S.I, "0")} cm⁴; Wi = {N(S.Wi, "0")} cm³; Ws = {N(S.Ws, "0")} cm³; " +
                      $"perímetro u = {N(S.U, "0")} cm → espessura fictícia 2A/u = {N(r.EspessuraFicticia, "0.0")} cm.");
        if (c.Capa > 0)
            foreach (var m in r.Modelos)
                // a mesa colaborante é a do desenho (CapaViga; D63, ajuste do engenheiro de 01/12/2026), com o ℓ deste modelo
                p2.Linhas.Add($"{m.Nome}: " + (m.Capa != null && m.Capa.ComNervura
                                  // D70: as cinco medidas do 2º estágio (b1, b,2ºestágio, b2, h,laje, e,laje)
                                  ? $"2º estágio de {N(c.Capa, "0.#")} cm — nervura b,2ºestágio = {N(m.Capa.BNervura, "0.#")} × h,laje = {N(m.Capa.HLaje, "0.#")} cm " +
                                    $"e capa e,laje = {N(m.Capa.Espessura, "0.#")} cm com b1 = {N(m.Capa.B1E, "0.#")} e b2 = {N(m.Capa.B1D, "0.#")} cm"
                                  : $"capa de {N(c.Capa, "0.#")} cm") + $" (fck = {N(c.FckL, "0.#")} MPa) com a mesa colaborante do desenho, bf = {N(m.LarguraColaborante, "0.#")} cm" +
                              (m.Capa != null && m.Capa.Existe ? $" (seção {m.Capa.Forma}). {m.Capa.Memoria()}" : ".") +
                              $" Seção composta homogeneizada por Ecs,capa/Ecs = {N(c.NL, "0.000")}.");
        r.Memoria.Add(p2);

        var p3 = new PassoMemoria { Titulo = "P3. Transferência e ancoragem da protensão (NBR 6118, 9.4.5)" };
        p3.Linhas.Add($"fbpd = ηp1·ηp2·fctd = 1,2 × 1,0 × 0,7·fctm/γc (cordoalha de 7 fios, boa aderência): {N(1.2 * 0.7 * c.Fctmj / c.K.GamaC, "0.000")} MPa " +
                      $"na liberação e {N(1.2 * 0.7 * c.Fctm / c.K.GamaC, "0.000")} MPa aos 28 dias.");
        if (r.Grupos.Any(g => g.MaAderencia))
            p3.Linhas.Add($"Zona de má aderência (9.3.1: {(S.H < 60 ? "h < 60 cm, a mais de 30 cm do fundo" : "h ≥ 60 cm, a menos de 30 cm do topo")}): " +
                          "ηp2 = 0,7 (9.3.2.2) — fbpd × 0,7 e os comprimentos ÷ 0,7.");
        foreach (var g in r.Grupos)
            p3.Linhas.Add($"Grupo {g.Linha}{(g.MaAderencia ? " (má aderência, ηp2 = 0,7)" : "")}: ℓbp = (7φ/36)·fpyd/fbpd = {N(g.LbpJ, "0.0")} cm (liberação) e " +
                          $"{N(g.Lbp28, "0.0")} cm (28 dias); ℓbpt = 0,5·ℓbp·σpi/fpyd" +
                          $"{(c.V.SimNao("LiberacaoGradual") ? "" : " × 1,25 (liberação não gradual)")} = {N(g.Lbpt, "0.0")} cm — força toda transferida em x = {N(g.FimTransfE, "0")} cm " +
                          $"(esq.) e a partir de x = {N(g.FimTransfD, "0")} cm (dir.), contada do fim do isolamento de cada ponta.");
        p3.Linhas.Add("No ELU, a tensão de cada camada fica limitada pela ancoragem (9.4.5.3): σpd ≤ σp∞·ℓx/ℓbpt até ℓbpt e cresce até fpyd em ℓbpd = ℓbpt + ℓbp,28·(fpyd − σp∞)/fpyd.");
        r.Memoria.Add(p3);

        var p4 = new PassoMemoria { Titulo = $"P4. Perdas imediatas, por grupo ({m0.Nome.ToLowerInvariant()}, {xm})" };
        p4.Linhas.Add($"Acomodação da ancoragem na pista: Δσ = δ·Ep/Lpista = {N(c.Ep_.AcomodacaoMm, "0.#")} mm × {N(c.Ep / 1000, "0")} GPa / {N(c.Ep_.ComprimentoPistaM, "0")} m.");
        p4.Linhas.Add($"Relaxação até a liberação (8.4.8): ψ(t) = ψ1000·(t/41,67)^0,15 com t = {N(c.Ep_.IdadeProtensaoDias, "0.#")} dia(s) (Tabela 8.3).");
        p4.Linhas.Add("Encurtamento elástico (9.6.3.3.2.1), resolvido para todos os grupos juntos: Δσg = αp·σc,g, com σc,g na altura do grupo devido às forças de todos os grupos (já com as perdas deles) e ao peso próprio; αp = Ep/Eci(tj).");
        // passo a passo de cada grupo (D71): as mesmas linhas da aba PERDAS da janela
        var blocos = Enumerable.Range(0, r.Grupos.Count).Select(g => PassoAPassoProtensao.PerdasGrupo(r, m0, g, i)).ToList();
        int Corte(BlocoConta b) { int k = b.Linhas.FindIndex(l => l.EhTexto && l.Expressao.StartsWith("Perdas progressivas", StringComparison.Ordinal)); return k < 0 ? b.Linhas.Count : k; }
        foreach (var b in blocos)
        {
            p4.Linhas.Add(b.Titulo + ":");
            p4.Linhas.AddRange(b.Linhas.Take(Corte(b)).Select(l => "  " + l.Texto));
        }
        p4.Linhas.Add($"Total no meio do vão: P0 = {N(m0.P0[i], "0")} kN.");
        r.Memoria.Add(p4);

        var p5 = new PassoMemoria { Titulo = $"P5. Perdas progressivas, por grupo (9.6.3.4.2, processo simplificado; {xm})" };
        p5.Linhas.Add($"Tabela 8.1: U = {N(c.Ep_.Umidade, "0")} %, espessura fictícia {N(r.EspessuraFicticia, "0.0")} cm, t0 = {N(c.Ep_.IdadeProtensaoDias, "0.#")} dia(s) → φ(t∞,t0) = {N(r.Fluencia, "0.00")}; " +
                      $"εcs = {N(r.RetracaoPorMil, "0.000")} ‰" + (c.Ep_.FluenciaManual.HasValue || c.Ep_.RetracaoManualPorMil.HasValue ? " (digitados)" : "") + ".");
        if (c.Ep_.IdadeProtensaoDias < 5 && !(c.Ep_.FluenciaManual.HasValue && c.Ep_.RetracaoManualPorMil.HasValue))
            p5.Linhas.Add(TabelaAntesDe5Dias);
        p5.Linhas.Add("Δσp = [εcs·Ep + αp·σc,p0g·φ + σp0·χ] / [(1 + χ) + (1 + 0,5φ)·αp·η·ρp], com χ = −ln(1 − ψ∞), ψ∞ = 2,5·ψ1000 − ψ(tj); σc,p0g e σp0 de cada grupo; η = 1 + e²·A/I e ρp = Ap/A da resultante e da armadura total (simplificação declarada em P11).");
        foreach (var b in blocos)
        {
            p5.Linhas.Add(b.Titulo + ":");
            p5.Linhas.AddRange(b.Linhas.Skip(Corte(b) + 1).Select(l => "  " + l.Texto));
        }
        double piTot = r.Grupos.Sum(g => g.Ap * g.SigmaPi / 10);
        p5.Linhas.Add($"Total no meio do vão: P∞ = {N(m0.PInf[i], "0")} kN (perda total {N(100 * (1 - m0.PInf[i] / piTot), "0.0")} % de Pi = {N(piTot, "0")} kN); excentricidade da resultante e = {N(m0.Excentricidade[i], "0.0")} cm.");
        r.Memoria.Add(p5);

        var p6 = new PassoMemoria { Titulo = "P6. Tensões normais no ato da protensão e em serviço (NBR 6118, 17.2.4.3.2, 17.2.4.4 e Tabela 13.4)" };
        p6.Linhas.Add($"Nível de protensão {(r.Nivel == 3 ? "3 (completa)" : r.Nivel == 2 ? "2 (limitada)" : "1 (parcial)")} " + (r.NivelEscolhido ? "(escolhido na viga)" : "pela classe de agressividade (pré-tração)") +
                      $": {(r.Nivel == 3 ? "ELS-F na rara e ELS-D na frequente" : r.Nivel == 2 ? "ELS-F na frequente e ELS-D na quase permanente" : "ELS-W (wk ≤ 0,2 mm) na frequente")}.");
        p6.Linhas.Add($"Ato (γp = {N(c.Ep_.GamaPAto)}): tração ≤ 1,2·fctm,j = {N(1.2 * c.Fctmj)} MPa; compressão ≤ 0,7·fcj = {N(0.7 * c.Fckj, "0.0")} MPa. Serviço: fct,f = α·fctk,inf = {N(c.AlfaF)} × {N(c.Fctkinf)} = " +
                      $"{N(c.AlfaF * c.Fctkinf)} MPa; compressão 0,45·fck (quase permanente) e 0,6·fck (frequente e rara).");
        foreach (var m in r.Modelos)
        {
            var ato = m.Tensoes[CombinacaoProtensao.Ato];
            p6.Linhas.Add($"{m.Nome}: ato — topo de {N(ato.Topo.Min(), "0.00")} a {N(ato.Topo.Max(), "0.00")} MPa, base de {N(ato.Base.Min(), "0.00")} a {N(ato.Base.Max(), "0.00")} MPa (tração +); " +
                          $"meio do vão na frequente: topo {N(m.Tensoes[CombinacaoProtensao.Frequente].Topo[m.IMeio], "0.00")} MPa, base {N(m.Tensoes[CombinacaoProtensao.Frequente].Base[m.IMeio], "0.00")} MPa.");
        }
        // a decomposição da tensão que governa cada limite (D71), no modelo de maior uso
        foreach (var grp in r.Modelos.SelectMany(m => m.LimitesTensao.Select(l => (M: m, L: l))).GroupBy(q => (q.L.Codigo, q.L.Rotulo, q.L.Fibra)))
        {
            var pior = grp.Select(q => (q.M, q.L, G: PassoAPassoProtensao.Governante(q.M, q.L)))
                          .OrderByDescending(q => q.L.Atende(q.G.V) ? 0 : 1).ThenByDescending(q => q.L.Uso(q.G.V)).First();
            var lin = PassoAPassoProtensao.LinhaDoLimite(pior.M, pior.L);
            if (lin != null) p6.Linhas.Add(lin.Texto + $" [{pior.M.Nome.ToLowerInvariant()}]");
        }
        if (r.AsAtoTopo > 0 || r.AsAtoBase > 0)
            p6.Linhas.Add($"Tração no ato absorvida por armadura passiva (17.2.4.3.2 c, Δσs ≤ {N(c.Ep_.SigmaAtoArmaduraMPa, "0")} MPa): topo {N(r.AsAtoTopo)} cm², base {N(r.AsAtoBase)} cm².");
        if (r.Nivel >= 2)
            foreach (var m in r.Modelos)
            {
                double wk = m.Wk.Where(w => !double.IsNaN(w)).DefaultIfEmpty(0).Max();
                if (wk > 0) p6.Linhas.Add($"{m.Nome}: abertura de fissuras na frequente (informativo; no nível {r.Nivel} valem as tensões): wk,máx = {N(wk, "0.000")} mm.");
            }
        r.Memoria.Add(p6);

        var p7 = new PassoMemoria { Titulo = "P7. ELU de flexão com o pré-alongamento de cada camada (NBR 6118, 17.2.2)" };
        p7.Linhas.Add("Equilíbrio por fibras (parábola-retângulo, 180 faixas); cada grupo é uma camada com a própria altura útil, εp = 0,9·σp∞/Ep + εc,p (pré-alongamento com γp = 0,9) + ε da flexão, " +
                      "tensão pela lei bilinear do aço de protensão (εpu = 3,5 %) e limitada pela ancoragem; armadura passiva elástica-perfeitamente plástica.");
        foreach (var m in r.Modelos)
            p7.Linhas.Add($"{m.Nome}: no meio do vão Md = {N(m.MSd[m.IMeio], "0.0")} kN·m; MRd = {N(m.MRdMeio, "0.0")} kN·m; x/d = {N(m.XdMeio, "0.000")}; σpd (camada mais baixa) = {N(m.SigmaPdMeio, "0")} MPa; " +
                          $"Md,mín = 0,8·W0·fctk,sup = {N(m.MdMin, "0.0")} kN·m, em todas as seções do vão (a de menor MRd: {N(m.MRdNoMdMin, "0.0")} kN·m em x = {N(m.XMdMin, "0")} cm; " +
                          $"passiva para o Md,mín = {N(m.AsNecMdMin.Where(a => !double.IsInfinity(a)).DefaultIfEmpty(0).Max())} cm²); " +
                          $"As,nec (envoltória) = {N(m.AsNec.Where(a => !double.IsInfinity(a)).DefaultIfEmpty(0).Max())} cm²." +
                          (m.AsCompNec.Max() > 0 ? " x/d passa do limite com armadura simples: armadura de compressão As' = " +
                              $"{(double.IsInfinity(m.AsCompNec.Max()) ? "não resolve (aumentar a altura)" : N(m.AsCompNec.Max()) + " cm²")} na superior da peça " +
                              $"(considerada no MRd: {N(m.AsCompConsiderada)} cm²)." : ""));
        {
            // a seção de menor MRd/MSd, passo a passo (D71)
            var mf = r.Modelos.OrderBy(q => q.MRdSobreMSdMin).First();
            var bf = PassoAPassoProtensao.FlexaoQueGoverna(r, mf, c.K.GamaG, c.K.GamaQ);
            p7.Linhas.Add(bf.Titulo + ":");
            p7.Linhas.AddRange(bf.Textos().Select(t => "  " + t));
        }
        foreach (var m in r.Modelos.Where(q => q.MdNegApoioDesprezado < -1e-9))
            p7.Linhas.Add($"{m.Nome}: o momento negativo do trecho de apoio (da ponta ao eixo do apoio, Md = −pd·a²/2 = {N(m.MdNegApoioDesprezado, "0.00")} kN·m) " +
                          "é desprezado nas verificações do negativo (KP23, KP24, KP32): fica na região do apoio, sem ligação semirrígida nem balanço de verdade " +
                          "(trecho além do eixo maior que a altura da peça).");
        p7.Linhas.Add($"Armadura passiva considerada: inferior {N(r.Passiva.As)} cm² (y = {N(r.Passiva.YAs, "0.0")} cm); superior {N(r.Passiva.AsSup)} cm² (a {N(r.Passiva.CsSup, "0.0")} cm do topo).");
        r.Memoria.Add(p7);

        var p8 = new PassoMemoria { Titulo = "P8. Cisalhamento com a protensão (NBR 6118, 17.4.2.2, modelo I)" };
        p8.Linhas.Add("d = máx(d das camadas tracionadas; 0,8·h) com armadura passiva; bw = menor largura ao longo de d; VRd2 = 0,27·αv2·fcd·bw·d; Vc = Vc0·(1 + M0/MSd,máx) ≤ 2·Vc0, " +
                      "M0 = 0,9·P∞·(1/A + e/Wi)·W0 (descompressão da base); MSd,máx = o maior MSd do semitramo da seção (17.4.2.2 b: \"pode ser tomado como o de " +
                      "maior valor no semitramo considerado\"), do sinal que traciona a borda dela; cordoalhas retas (Vp = 0).");
        if (r.Modelos.Count > 0 && (r.Modelos[0].XIniCortante > 1e-6 || r.Modelos[0].XFimCortante < r.Modelos[0].X[r.Modelos[0].X.Length - 1] - 1e-6))
            p8.Linhas.Add($"Com dente Gerber, o cisalhamento da viga (KP26, KP27 e a pior seção abaixo) começa na face do recorte: x de " +
                          $"{N(r.Modelos[0].XIniCortante, "0")} a {N(r.Modelos[0].XFimCortante, "0")} cm; dentro do dente vale o cálculo do dente (passo 7).");
        foreach (var m in r.Modelos)
        {
            int iv = Enumerable.Range(0, m.X.Length).Where(j => m.X[j] >= m.XIniCortante - 1e-6 && m.X[j] <= m.XFimCortante + 1e-6)
                .DefaultIfEmpty(0).OrderByDescending(j => m.VSd[j] / m.VRd2[j]).First();
            p8.Linhas.Add($"{m.Nome}: pior seção x = {N(m.X[iv], "0")} cm: VSd = {N(m.VSd[iv], "0.0")} kN; VRd2 = {N(m.VRd2[iv], "0.0")} kN; Vc = {N(m.Vc[iv], "0.0")} kN; Asw/s = {N(m.Asw[iv])} cm²/m.");
        }
        {
            // a seção que governa, passo a passo (D71)
            var mv = r.Modelos.OrderByDescending(q => q.VSdSobreVRd2Max).First();
            foreach (var bv in PassoAPassoProtensao.CortanteQueGoverna(r, mv))
            {
                p8.Linhas.Add(bv.Titulo + ":");
                p8.Linhas.AddRange(bv.Textos().Select(t => "  " + t));
            }
        }
        r.Memoria.Add(p8);

        var p9 = new PassoMemoria { Titulo = "P9. Flechas e contraflecha (NBR 6118, 17.3.2)" };
        p9.Linhas.Add($"Curvaturas integradas ao longo da peça (Ecs·I; no ato Ecs(tj)·I com P0), corrigidas para zero nos apoios; rigidez equivalente onde a quase permanente fissura; " +
                      $"tempo infinito = imediata × (1 + φ) = × {N(1 + r.Fluencia, "0.00")} (simplificação adotada; ver P11).");
        foreach (var m in r.Modelos)
        {
            int ia = Array.IndexOf(m.X, m.X.OrderBy(q => Math.Abs(q - m.Xa)).First()), ib = Array.IndexOf(m.X, m.X.OrderBy(q => Math.Abs(q - m.Xb)).First());
            double ato = Enumerable.Range(ia, ib - ia + 1).Select(j => m.FlechaAto[j]).OrderBy(q => -Math.Abs(q)).First();
            double inf = Enumerable.Range(ia, ib - ia + 1).Select(j => m.FlechaInfinita[j]).OrderBy(q => -Math.Abs(q)).First();
            p9.Linhas.Add($"{m.Nome}: no ato {N(ato * 10, "0.0")} mm; quase permanente no tempo infinito {N(inf * 10, "0.0")} mm (para baixo +); carga variável {N(m.FlechaVariavel.Max() * 10, "0.0")} mm.");
        }
        r.Memoria.Add(p9);

        var p10 = new PassoMemoria { Titulo = "P10. Fretagem e ancoragem nos apoios" };
        p10.Linhas.Add($"Fretagem em cada ponta (21.2.3): Pi = {N(r.ForcaFretagem, "0")} kN (todas as cordoalhas) → As = 0,04·Pi/fs = 0,04 × {N(r.ForcaFretagem, "0")} kN / 14 kN/cm² (fs = 140 MPa) = {N(r.AsFretagem)} cm² em h/4 = {N(r.ZonaFretagem, "0")} cm.");
        foreach (var m in r.Modelos)
            p10.Linhas.Add($"{m.Nome}: ancoragem no apoio (18.3.2.4 b) — esquerdo Rst = {N(m.AncoragemE.Rst, "0.0")} kN, cordoalhas aderentes Fp = {N(m.AncoragemE.Fp, "0.0")} kN, As,nec = {N(m.AncoragemE.AsFalta)} cm²; " +
                           $"direito Rst = {N(m.AncoragemD.Rst, "0.0")} kN, Fp = {N(m.AncoragemD.Fp, "0.0")} kN, As,nec = {N(m.AncoragemD.AsFalta)} cm² (Fp com a parcela ancorada até o eixo do apoio).");
        r.Memoria.Add(p10);

        var p11 = new PassoMemoria { Titulo = "P11. Adotado no cálculo (para conferência do engenheiro)" };
        p11.Linhas.Add("Força por cordoalha em tf com 1 tf = 10 kN (convenção adotada no cálculo e no desenho).");
        p11.Linhas.Add("Seção do vão constante ao longo da peça nas tensões e no ELU (as pontas com dente são verificadas pelo dente; a cordoalha que passa no recorte começa na face dele).");
        p11.Linhas.Add("Perdas progressivas por grupo: o denominador (η, ρp) é o da resultante e da armadura total (simplificação); o numerador usa a tensão do grupo e a do concreto na altura dele.");
        p11.Linhas.Add("Fretagem com a força de todas as cordoalhas em cada ponta (também as isoladas, que transferem longe da ponta), a favor da segurança.");
        p11.Linhas.Add("Flecha só no vão entre apoios (as pontas além do apoio não são tratadas como balanço); tempo infinito = imediata × (1 + φ).");
        if (c.Ep_.IdadeProtensaoDias < 5 && !(c.Ep_.FluenciaManual.HasValue && c.Ep_.RetracaoManualPorMil.HasValue)) p11.Linhas.Add(TabelaAntesDe5Dias);
        p11.Linhas.Add("Não entram no cálculo: as perdas iniciais por retração e por temperatura na cura térmica (9.6.3.2 d); a retração diferencial entre a viga e a " +
                       "capa e a redistribuição por fluência (NBR 9062, 6.3.1); a distância de regularização de 9.6.2.3 (as tensões usam ℓbpt).");
        p11.Linhas.Add("Perda por fluência com σc,p0g só da protensão e do peso próprio (as outras permanentes aliviam: a favor da segurança para P∞); " +
                       "Vc com M0/MSd,máx da própria seção (17.4.2.2).");
        p11.Linhas.Add("Carga variável aplicada no vão inteiro (sem alternância por trecho); sequência de construção na ligação semirrígida: o ato da protensão, o peso próprio da peça e da laje e a concretagem da capa atuam na peça isostática (a ligação ainda não existe); a ligação recebe as cargas CP e SC e, da protensão, só o hiperestático da variação de P·e pelas perdas progressivas (ΔP·e = P∞·e − P0·e), pelo αR (o EI da barra é o da análise). A redistribuição por fluência das parcelas anteriores à ligação não entra.");
        r.Memoria.Add(p11);
    }
}
