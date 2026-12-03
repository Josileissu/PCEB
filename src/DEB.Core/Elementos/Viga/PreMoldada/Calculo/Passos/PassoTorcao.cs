using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Torção (NBR 6118, 17.5.1 e 17.7.2; θ = 45°, o mesmo do modelo I do cortante). <see cref="Preparar"/> (antes do cisalhamento): o
/// torque da carga na aba ou da excentricidade da seção e a seção vazada equivalente. <see cref="Executar"/> (passo 10): bielas,
/// estribos, longitudinais e as verificações K14 a K21.
/// </summary>
internal static class PassoTorcao
{
    public static void Preparar(ContextoCalculoViga c)
    {
        TorqueDaAba(c);
        TorcaoDaSecao(c);
    }

    /// <summary>
    /// Torque da carga na aba e seção vazada equivalente. Só com carga digitada na aba: a laje fora do eixo da alma é torção de
    /// EQUILÍBRIO (17.5.1.2), presa nos dois apoios.
    /// </summary>
    private static void TorqueDaAba(ContextoCalculoViga c)
    {
        var r = c.R; var cargas = c.Cargas; var aba = c.Aba; var k = c.Coef;
        double b = c.B;
        if (!(aba.Existe && cargas.Torcao && (cargas.GAba > 0 || cargas.QAba > 0))) return;
        c.ExcAba = cargas.ExcAba > 0 ? cargas.ExcAba : b / 2 + aba.Largura / 2;
        double h0 = aba.Altura, h1 = aba.AltPonta, w = aba.Largura;
        c.PesoAba = w * (h0 + h1) / 2 / 1e4 * c.PesoEspecifico;              // peso da aba (kN/m), por lado
        c.ExcPesoAba = b / 2 + w * (h0 + 2 * h1) / (3 * (h0 + h1));          // CG do trapézio da aba até o eixo da alma (cm)
        // torque por metro (kN·cm/m): seção L = a aba toda de um lado; T invertido = equilibrado, salvo a montagem
        // (laje de um lado só, sem sobrecarga) e a sobrecarga de um lado só — vale o pior dos dois
        c.MtG = c.LadosAba == 1 ? cargas.GAba * c.ExcAba + c.PesoAba * c.ExcPesoAba : cargas.GAba * c.ExcAba;
        c.MtQ = cargas.QAba * c.ExcAba;
        double mtd;
        if (c.LadosAba == 1) mtd = (k.GamaG * c.MtG + k.GamaQ * c.MtQ) / 100;
        else
        {
            double mont = k.GamaG * c.MtG, serv = k.GamaQ * c.MtQ;
            c.TorcaoNaMontagem = mont >= serv;
            mtd = Math.Max(mont, serv) / 100;                                 // kN·cm/cm
        }
        if (!(mtd > 1e-9)) return;
        var f = TorcaoViga.Diagrama(mtd, aba.Ini, aba.Fim, c.Xa, c.Xb, out double ta, out double tb);
        c.TdEm = x => Math.Abs(f(x));
        r.TdE = ta / 100; r.TdD = tb / 100;                                   // kN·m
        double phiL = r.Inferior?.Bitola ?? 12.5;
        var st = c.SecaoTorcao = TorcaoViga.Secao(b, c.H, c.CobLateral + c.BitolaEstriboPadrao / 10 + phiL / 20);
        r.He = st.He; r.Ae = st.Ae; r.Ue = st.Ue;
        r.TRd2 = TorcaoViga.TRd2(st, c.Fck, c.Fcd) / 100;
        foreach (var p in r.Diagrama) r.DiagramaTorcao.Add((p.X, f(p.X) / 100));
    }

    /// <summary>Torção da seção (D57): a carga vertical distribuída com a excentricidade do CG ao centro de torção, presa nos dois apoios.</summary>
    private static void TorcaoDaSecao(ContextoCalculoViga c)
    {
        var r = c.R; var cargas = c.Cargas; var k = c.Coef; var ca = c.SecaoPeca;
        double b = c.B, h = c.H, L = c.L, xa = c.Xa, xb = c.Xb;
        var ctor = cargas.TorcaoSecao ? ca.Secao.CentroTorcao : null;
        double eT = ctor.HasValue ? Math.Abs(ca.Secao.CG.Y - ctor.Value.Y) : 0;
        if (cargas.TorcaoSecao && !ctor.HasValue)
            r.Avisos.Add($"Torção da seção: a seção {ca.Secao.Descricao} não tem centro de torção definido (sem família) — " +
                         "não calculada; conferir.");
        else if (cargas.TorcaoSecao && eT < 0.05 && c.SecaoTorcao == null)
            r.Avisos.Add("Torção da seção: o CG fica no centro de torção (seção simétrica): sem torção pelas cargas verticais.");
        if (c.SecaoTorcao == null && cargas.TorcaoSecao && eT >= 0.05 && !c.Protendida)
        {
            double mtdS = (k.GamaG * c.GTotal + k.GamaQ * c.QTotal) * eT / 100;   // kN·cm/cm
            double phiLs = r.Inferior?.Bitola ?? 12.5, c1s = c.CobLateral + c.BitolaEstriboPadrao / 10 + phiLs / 20;
            double parcela = 1;
            string secDesc;
            SecaoTorcao st;
            var stC = ca.Retangular ? null : ca.Torcao(c1s);
            if (ca.Retangular) { st = TorcaoViga.Secao(b, h, c1s); secDesc = $"retangular {N(b, "0.#")} × {N(h, "0.#")} (17.5.1.4.1)"; }
            else if (stC != null)
            {
                st = stC;
                secDesc = $"seção poligonal convexa: he = A/u = {N(ca.Ac, "0")}/{N(ca.Secao.Perimetro, "0.0")} = {N(stC.He, "0.0")} cm (17.5.1.4.1)";
            }
            else
            {
                var rets = ca.RetangulosTorcao();
                var alma = rets.FirstOrDefault(q => q.Nome == "alma");
                if (alma.Nome == null)
                {
                    alma = ("alma", ca.Secao.LarguraAlma, h, 1.0);
                    r.Avisos.Add("Torção da seção: o polígono não tem decomposição em retângulos — " +
                                 "a alma retangular equivalente leva toda a torção; conferir.");
                }
                parcela = alma.Parcela;
                st = TorcaoViga.Secao(alma.B, alma.H, c1s);
                secDesc = $"seção composta de retângulos (17.5.1.4.2): " +
                          string.Join("; ", rets.Select(q => $"{q.Nome} {N(q.B, "0.#")} × {N(q.H, "0.#")} → {N(q.Parcela * 100, "0")} %")) +
                          $"; a alma (estribos da viga) leva {N(parcela * 100, "0")} % de Td";
                foreach (var q in rets.Where(q => q.Nome != "alma" && q.Parcela > 0.05))
                    r.Verificacoes.Add(K("K40", "Torção", $"Torção na parte \"{q.Nome}\" ({N(q.Parcela * 100, "0")} % de Td, 17.5.1.4.2)",
                        $"Td,i = {N(q.Parcela * mtdS * (xb - xa) / 2 / 100, "0.00")} kN·m", "verificar o retângulo isolado", true, "NBR 6118, 17.5.1.4.2",
                        SituacaoVerificacao.Conferir, "Confira a armadura de torção dessa parte (estribo da mesa/aba)."));
            }
            c.SecaoTorcao = st;
            var fS = TorcaoViga.Diagrama(mtdS * parcela, 0, L, xa, xb, out double taS, out double tbS);
            c.TdEm = x => Math.Abs(fS(x));
            r.TdE = taS / 100; r.TdD = tbS / 100;
            r.He = st.He; r.Ae = st.Ae; r.Ue = st.Ue;
            r.TRd2 = TorcaoViga.TRd2(st, c.Fck, c.Fcd) / 100;
            foreach (var p in r.Diagrama) r.DiagramaTorcao.Add((p.X, fS(p.X) / 100));
            c.MemoriaTorcaoSecao = $"Torção da seção: as cargas verticais distribuídas pelo CG " +
                                   $"(γg·g + γq·q = {N(k.GamaG * c.GTotal + k.GamaQ * c.QTotal, "0.00")} kN/m) com e = {N(eT, "0.0")} cm " +
                                   $"do CG (y = {N(ca.Secao.CG.Y, "0.0")}) ao centro de torção do polígono (y = {N(ctor.Value.Y, "0.0")}; " +
                                   $"paredes delgadas pelas partes da seção) → mt = {N(mtdS, "0.000")} kN·cm/cm; {secDesc}." +
                                   (cargas.Concentradas.Count > 0 ? " As cargas concentradas não entram na torção (conferir)." : "");
        }
        else if (cargas.TorcaoSecao && c.SecaoTorcao != null)
            r.Avisos.Add("Torção da seção: a viga já tem a torção da laje na aba — vale a da aba (as duas não se somam aqui; conferir).");
        else if (cargas.TorcaoSecao && c.Protendida) r.Avisos.Add("Torção da seção: não implementada para a viga protendida — conferir à parte.");
    }

    // ------------------------------------------------------------------ passo 10

    /// <summary>Passo 10: torção de equilíbrio (carga na aba) ou da seção — bielas, estribos e longitudinais.</summary>
    public static void Executar(ContextoCalculoViga c)
    {
        var st = c.SecaoTorcao;
        if (st == null) return;
        var r = c.R;
        bool daSecao = c.MemoriaTorcaoSecao != null;
        var m10 = new PassoMemoria
        {
            Titulo = daSecao ? "10. Torção da seção — carga excêntrica (NBR 6118, 17.5.1, 17.7.2 e 18.3.4)"
                             : "10. Torção de equilíbrio — laje apoiada na aba (NBR 6118, 17.5.1, 17.7.2 e 18.3.4)",
        };
        double vdCrit = r.TdE >= r.TdD ? r.VdE : r.VdD;
        double tdMax = r.TdMax * 100;   // kN·cm
        MemoriaTorque(c, m10);
        MemoriaSecaoVazada(c, m10);
        Bielas(c, m10, vdCrit, tdMax);
        double faceB, faceH;
        Estribos(c, m10, vdCrit, tdMax);
        // D73: o Td deste passo × o do passo 5 (K6) e da KP27 — dizer a diferença quando houver
        double tdSecao = Math.Max(c.TdEm(c.Xa + 1e-6), c.TdEm(c.Xb - 1e-6));
        if (tdMax - tdSecao > 1e-6 * Math.Max(1, tdMax))
            m10.Linhas.Add($"Td dos estribos: este passo (K14, K15, K16) usa o Td no apoio, {N(tdMax / 100, "0.00")} kN·m — a reação que a ligação " +
                           "recebe, que soma a torção do trecho com aba além do eixo do apoio; o passo 5 (K6) e a KP27 usam o Td da seção logo depois " +
                           $"do apoio, {N(tdSecao / 100, "0.00")} kN·m, o que os estribos do vão recebem. Aqui fica a favor da segurança.");
        double tdMeio = Longitudinais(c, m10, vdCrit, tdMax, out faceB, out faceH);
        Topo(c, faceB);
        Laterais(c, m10, faceH);
        // ligação e detalhe: sempre para o engenheiro conferir
        r.Verificacoes.Add(K("K19", "Torção", "Ligação no apoio resiste à torção (pino, chumbador, consolo)", $"Td = {N(r.TdMax, "0.00")} kN·m",
            "dimensionar a ligação", true, "NBR 9062, 7", SituacaoVerificacao.Conferir,
            "A torção de equilíbrio precisa de vínculo no apoio: confira a ligação e a estabilidade na montagem."));
        r.Verificacoes.Add(K("K20", "Torção", "Estribos fechados com ganchos a 45° (135°) e uma barra em cada canto", "detalhe da armação", "18.3.4",
            true, "NBR 6118, 18.3.4", SituacaoVerificacao.Conferir,
            "O estribo da peça (fechado ou duplo) já sai com ganchos a 45° (ponta reta 5φt ≥ 5 cm, 9.4.6.1 a); confira a barra em cada canto e o " +
            "gancho dos outros estribos da viga (dente, nervura, aba, ressalto), ainda de 90° no desenho."));
        m10.Linhas.Add($"No meio do Md máximo a torção vale {N(tdMeio / 100, "0.00")} kN·m. " +
                       $"A ligação no apoio deve resistir a Td = {N(r.TdMax, "0.00")} kN·m (NBR 9062).");
        r.Memoria.Add(m10);
    }

    /// <summary>De onde vem o torque: a excentricidade da aba (seção L ou T invertido) ou a linha da torção da seção; Td nos apoios.</summary>
    private static void MemoriaTorque(ContextoCalculoViga c, PassoMemoria m10)
    {
        var r = c.R; var k = c.Coef; var cargas = c.Cargas;
        double mtG = c.MtG, mtQ = c.MtQ;
        bool daSecao = c.MemoriaTorcaoSecao != null;
        if (daSecao) m10.Linhas.Add(c.MemoriaTorcaoSecao);
        else
            m10.Linhas.Add($"Excentricidade da carga da aba: e = {N(c.ExcAba, "0.0")} cm do eixo da alma" +
                           (cargas.ExcAba > 0 ? " (digitada)" : " (b/2 + meio do balanço da aba)") +
                           (c.LadosAba == 1 ? $"; peso da aba {N(c.PesoAba, "0.00")} kN/m com o CG a {N(c.ExcPesoAba, "0.0")} cm." : "."));
        if (!daSecao)
            m10.Linhas.Add(c.LadosAba == 1
                ? $"Seção L: mt = γg·(g·e + g,aba·e,aba) + γq·q·e = {N(k.GamaG)}·{N(mtG / 100, "0.00")} + {N(k.GamaQ)}·{N(mtQ / 100, "0.00")} = " +
                  $"{N((k.GamaG * mtG + k.GamaQ * mtQ) / 100, "0.00")} kN·m/m."
                : $"T invertido: as abas se equilibram em serviço; vale o pior entre a montagem com laje de um lado só " +
                  $"(γg·g·e = {N(k.GamaG * mtG / 100, "0.00")} kN·m/m) " +
                  $"e a sobrecarga de um lado só (γq·q·e = {N(k.GamaQ * mtQ / 100, "0.00")} kN·m/m) → {(c.TorcaoNaMontagem ? "montagem" : "sobrecarga")}.");
        m10.Linhas.Add($"Torção presa nos dois apoios (a ligação resiste a ela): Td = {N(r.TdE, "0.00")} kN·m no apoio esquerdo e " +
                       $"{N(r.TdD, "0.00")} kN·m no direito, " +
                       (daSecao ? "diminuindo até o meio do vão." : "diminuindo até o meio do trecho com aba."));
    }

    private static void MemoriaSecaoVazada(ContextoCalculoViga c, PassoMemoria m10)
    {
        var st = c.SecaoTorcao;
        double b = c.B, h = c.H;
        if (c.MemoriaTorcaoSecao != null)
            m10.Linhas.Add($"Seção vazada equivalente: he = {N(st.He, "0.0")} cm; Ae = {N(st.Ae, "0.0")} cm²; ue = {N(st.Ue, "0.0")} cm (17.5.1.4.1)" +
                           (st.PelosCantos ? "; A/u < 2c1: Ae pelos eixos das barras dos cantos." : "."));
        double au = b * h / (2 * (b + h));
        if (c.MemoriaTorcaoSecao == null)
            m10.Linhas.Add($"Seção vazada equivalente da alma (17.5.1.4.1): A/u = {N(b, "0.#")}·{N(h, "0.#")}/(2·({N(b, "0.#")} + {N(h, "0.#")})) = " +
                           $"{N(au, "0.0")} cm; 2c1 = {N(2 * st.C1, "0.0")} cm" +
                           (st.PelosCantos ? $" > A/u: he = A/u = {N(st.He, "0.0")} cm e Ae pelos eixos das barras dos cantos"
                                           : $": he = A/u = {N(st.He, "0.0")} cm") +
                           $" → Ae = {N(st.LadoB, "0.0")} × {N(st.LadoH, "0.0")} = {N(st.Ae, "0.0")} cm²; ue = {N(st.Ue, "0.0")} cm.");
    }

    /// <summary>Bielas com cortante e torção (17.7.2.2): Vd/VRd2 + Td/TRd2 ≤ 1.</summary>
    private static void Bielas(ContextoCalculoViga c, PassoMemoria m10, double vdCrit, double tdMax)
    {
        var r = c.R;
        m10.Linhas.Add($"Bielas (θ = 45°, o mesmo do modelo I): TRd,2 = 0,5·αv2·fcd·Ae·he = {N(r.TRd2, "0.00")} kN·m (17.5.1.5).");
        double inter = TorcaoViga.InteracaoBielas(vdCrit, r.VRd2, tdMax, r.TRd2 * 100);
        m10.Linhas.Add("Cortante com torção (17.7.2.2): Vd/VRd2 + Td/TRd2 = " +
                       $"{N(vdCrit, "0.0")}/{N(r.VRd2, "0.0")} + {N(r.TdMax, "0.00")}/{N(r.TRd2, "0.00")} = " +
                       $"{N(inter, "0.00")} ≤ 1.");
        r.Verificacoes.Add(K("K14", "Torção", "Bielas com cortante e torção (Vd/VRd2 + Td/TRd2)", VL(inter, 1, "0.00").V, "≤ 1", Excede(inter, 1),
            "NBR 6118, 17.7.2.2", dica: "Aumente a largura da alma — na torção é o mais eficiente; aumentar a altura ajuda pouco."));
    }

    /// <summary>
    /// Como o estribo da peça entra na torção (memória): fechado ou duplo (D72), os dois com ganchos a 45° — decisão do engenheiro de 03/12/2026,
    /// NBR 6118 18.3.4 (<see cref="TemplateVigaPreMoldada.GanchoEstriboPeca"/>); o duplo fecha o contorno pelos dois retornos de topo.
    /// </summary>
    private static string EstriboDaPecaNaTorcao(ContextoCalculoViga c) => TemplateVigaPreMoldada.EstriboDaPecaDuplo(c.V)
        ? "o estribo da peça (duplo: fecha o contorno pelos dois retornos de topo, de face a face, com as pontas em ganchos a 45°, 18.3.4)"
        : "o estribo da peça (fechado, ganchos a 45°, 18.3.4)";

    /// <summary>Estribos: por ramo, cortante + torção (17.5.1.6 e 17.7.2.3), nas pontas.</summary>
    private static void Estribos(ContextoCalculoViga c, PassoMemoria m10, double vdCrit, double tdMax)
    {
        var r = c.R; var st = c.SecaoTorcao;
        double fywd = c.Fywd, phiEst = c.BitolaEstribo, sP = c.EspPonta;
        int nRP = c.RamosPonta;
        r.As90 = TorcaoViga.As90PorCm(st, tdMax, fywd) * 100;
        double cortante = Cisalhamento.AswPorCortante(vdCrit, r.Vc, c.AlturaUtil, fywd);
        if (c.RamosNervura > 0 || c.EstriboAberto) { EstribosComNervura(c, m10, cortante, tdMax); return; }
        double ramoNec = Cisalhamento.EstribosNecessarios(c.AswMinimo, cortante, nRP * TorcaoViga.As90PorCm(st, tdMax, fywd), 0) / nRP;   // D73
        double ramoTem = A(phiEst) / sP;
        m10.Linhas.Add($"Estribos (17.5.1.6): {EstriboDaPecaNaTorcao(c)}; A90/s = Td/(2·Ae·fywd) = {N(r.As90, "0.00")} cm²/m por ramo; somado ao cortante (17.7.2.3): " +
                       $"{N(ramoNec * 100, "0.00")} cm²/m por ramo ({nRP} ramos); " +
                       $"ø{N(phiEst, "0.#")} c/{N(sP, "0.#")} = {N(ramoTem * 100, "0.00")} cm²/m por ramo.");
        r.Verificacoes.Add(K("K15", "Torção", "Estribo por ramo nas pontas (cortante + torção)", $"{VL(ramoTem * 100, ramoNec * 100, "0.00").V} cm²/m",
            $"≥ {VL(ramoTem * 100, ramoNec * 100, "0.00").L} cm²/m", Falta(ramoTem, ramoNec), "NBR 6118, 17.5.1.6 e 17.7.2.3",
            dica: "Aumente a bitola do estribo ou use 4 ramos."));
    }

    /// <summary>
    /// Estribos com o estribo da nervura do 2º estágio ou com o estribo da peça aberto (D70, decisão do engenheiro de 03/12/2026 para a torção:
    /// "Considera o conjunto todo"). Os dois estribos fechados resistem juntos: cada um T = 2·Ae·A90·fywd/s com a área que envolve (NBR 6118,
    /// 17.5.1.6), o da nervura com Ae,n = (largura dele − øn)·(altura da seção vazada da peça) — o peso k = Ae,n/Ae por unidade de área. A
    /// torção T = n·A90 vai primeiro para o estribo da peça (até n·A(ø)/s; 0 se aberto: só o fechado resiste à torção, 17.5.1.2 e 18.3.4) e o
    /// resto, para o da nervura, que precisa de (T − Ot)/k; a soma com o cortante (17.7.2.3) é peça + nervura ≥ máx(mín; Vsw + T) +
    /// (T − Ot)·(1/k − 1). Simplificação registrada: as duas células com a mesma rotação, sem compatibilizar as rigidezes, e a altura de Ae,n
    /// limitada à da seção vazada da peça (a parte do estribo da nervura no 2º estágio não entra). Contorno crítico (D70, 04/12/2026): o da
    /// nervura só entra se os ramos dele ficarem na parede he da seção vazada da peça (<see cref="ContextoCalculoViga.NervuraNaTorcao"/>);
    /// fora dela, k = 0 e a torção fica toda no estribo da peça.
    /// </summary>
    private static void EstribosComNervura(ContextoCalculoViga c, PassoMemoria m10, double cortante, double tdMax)
    {
        var r = c.R; var st = c.SecaoTorcao;
        double phi = c.BitolaEstribo, sP = c.EspPonta;
        int n = c.RamosPonta, nN = c.RamosNervura;
        double a90 = TorcaoViga.As90PorCm(st, tdMax, c.Fywd), tor = n * a90;
        double peca = n * A(phi) / sP, ot = c.EstriboAberto ? 0 : peca, nerv = c.AswNervura(phi, sP), k = c.KTorcaoNervura(phi);
        double falta = Math.Max(0, tor - ot), precisaN = falta <= 1e-15 ? 0 : k > 1e-9 ? falta / k : double.PositiveInfinity;
        double nec = Cisalhamento.EstribosNecessarios(c.AswMinimo, cortante, tor, 0) + (falta <= 1e-15 ? 0 : k > 1e-9 ? falta * (1 / k - 1) : 0), tem = peca + nerv;
        bool cabe = precisaN <= nerv + 1e-12;
        var en = c.EstriboNervura;
        string pecaTxt = c.EstriboAberto ? $"o estribo da peça é {c.NomeEstriboSemTorcao}: não resiste à torção (só o fechado; 17.5.1.2 e 18.3.4), Ot = 0"
                                         : $"{EstriboDaPecaNaTorcao(c)} leva até Ot = {n}·A(ø)/s = {N(peca * 100, "0.00")} cm²/m";
        if (nN > 0)
        {
            var pn = c.NervuraNaTorcao(phi);
            m10.Linhas.AddRange(LinhasPosicaoNervura(pn));
            if (pn.NaParede)
                m10.Linhas.Add($"Torção com os dois estribos (D70, decisão do engenheiro: \"considera o conjunto todo\"): cada estribo fechado da parede " +
                               $"resiste T = 2·Ae·A90·fywd/s com a área que envolve (17.5.1.6). O da nervura, por dentro, envolve Ae,n = (bn − øn)·hAe = " +
                               $"{N(pn.EntreEixos, "0.0")} × {N(st.LadoH, "0.0")} = {N(pn.AeN, "0.0")} cm² ≤ Ae = {N(st.Ae, "0.0")} cm²: entra na torção com o peso " +
                               $"k = Ae,n/Ae = {N(pn.AeN, "0.0")}/{N(st.Ae, "0.0")} = {N(k, "0.00")} por unidade de área (no cortante, por inteiro). Simplificação: as " +
                               "duas células com a mesma rotação, sem compatibilizar as rigidezes, e a altura de Ae,n limitada à da seção vazada da peça (a parte no " +
                               "2º estágio não entra).");
            m10.Linhas.Add($"Na ponta: T = {n}·A90 = {n} × {N(a90 * 100, "0.00")} = {N(tor * 100, "0.00")} cm²/m; {pecaTxt}; " +
                           (falta <= 1e-15 ? "o estribo da nervura fica com o cortante"
                            : k > 1e-9 ? $"o resto vai para o estribo da nervura, que precisa de (T − Ot)/k = ({N(tor * 100, "0.00")} − {N(ot * 100, "0.00")})/{N(k, "0.00")} = " +
                                         $"{N(precisaN * 100, "0.00")} cm²/m (tem {nN}·A(øn)/s = {N(nerv * 100, "0.00")} cm²/m)"
                                       : $"faltam T − Ot = {N(falta * 100, "0.00")} cm²/m e o estribo da nervura, fora da parede, não pode levá-los: a torção " +
                                         "toda tem de caber no estribo da peça") +
                           $". Soma (17.7.2.3): peça + nervura = {N(peca * 100, "0.00")} + {N(nerv * 100, "0.00")} = {N(tem * 100, "0.00")} cm²/m ≥ " +
                           $"máx(mín; Vsw + T){(falta > 1e-15 && k > 1e-9 ? " + (T − Ot)·(1/k − 1)" : "")} = {N(nec * 100, "0.00")} cm²/m.");
        }
        else
            m10.Linhas.Add($"Estribos (17.5.1.6): A90/s = {N(a90 * 100, "0.00")} cm²/m por ramo; {pecaTxt} e a viga não tem outro estribo fechado " +
                           "(sem a nervura estreita do 2º estágio) — a torção fica sem estribo.");
        bool naParede = nN > 0 && k > 1e-9;
        r.Verificacoes.Add(K("K15", "Torção",
            !(nN > 0) ? "Estribo nas pontas (cortante + torção): estribo da peça " + (c.NomeEstriboSemTorcao == "aberto (U)" ? "aberto" : c.NomeEstriboSemTorcao)
            : naParede ? "Estribos nas pontas, peça + nervura (cortante + torção pelos dois estribos fechados)"
                       : "Estribos nas pontas, peça + nervura (cortante); torção só no estribo da peça (o da nervura fica fora da parede he)",
            $"{N(tem * 100, "0.00")} cm²/m" + (nN > 0 ? $" (peça {N(peca * 100, "0.00")} + nervura {N(nerv * 100, "0.00")})" : ""),
            $"≥ {N(nec * 100, "0.00")} cm²/m" +
            (falta <= 1e-15 ? "" : naParede ? $"; torção na nervura (T − Ot)/k = {N(precisaN * 100, "0.00")} ≤ {N(nerv * 100, "0.00")} cm²/m"
                                            : $"; torção na peça Ot = {N(ot * 100, "0.00")} ≥ T = {N(tor * 100, "0.00")} cm²/m"),
            Falta(tem, nec) || !cabe, "NBR 6118, 17.5.1.6 e 17.7.2.3",
            dica: c.EstriboAberto && nN == 0 ? (c.NomeEstriboSemTorcao == "aberto (U)" ? "Use estribo fechado na peça: o aberto não resiste à torção." : "Use estribo fechado na peça: o " + c.NomeEstriboSemTorcao + " não está contado na torção.") : "Aumente a bitola do estribo (da peça ou da nervura) ou diminua o espaçamento."));
    }

    /// <summary>
    /// Onde o estribo da nervura fica na seção vazada equivalente (D70, 04/12/2026: "precisa avaliar o contorno crítico"), com os números: A, u,
    /// he, 2·c1, a distância do eixo do ramo à face e se ele fica dentro da parede (17.5.1.4.1) — só então conta na torção (17.5.1.6).
    /// </summary>
    internal static IEnumerable<string> LinhasPosicaoNervura(NervuraTorcao p)
    {
        bool ret = Math.Abs(p.A - p.B * (p.U / 2 - p.B)) < 1e-6;   // retângulo b × h: u = 2(b + h)
        double h = p.U / 2 - p.B;
        string au = ret ? $"A = b·h = {N(p.B, "0.#")} × {N(h, "0.#")} = {N(p.A, "0")} cm², u = 2·(b + h) = {N(p.U, "0")} cm"
                        : $"A = {N(p.A, "0")} cm², u = {N(p.U, "0.0")} cm (contorno da peça)";
        string he = p.PelosCantos
            ? $"A/u = {N(p.A / p.U, "0.0")} cm < 2·c1 = 2 × {N(p.C1, "0.0")} = {N(2 * p.C1, "0.0")} cm → he = {N(p.He, "0.0")} cm (a alternativa da norma, Ae pelos eixos das barras dos cantos)"
            : $"A/u = {N(p.A / p.U, "0.0")} cm ≥ 2·c1 = 2 × {N(p.C1, "0.0")} = {N(2 * p.C1, "0.0")} cm → he = A/u = {N(p.He, "0.0")} cm";
        yield return $"Contorno crítico da torção (NBR 6118, 17.5.1.4.1, 17.5.1.6 e 18.3.4: seção vazada equivalente da peça; só são efetivos os ramos " +
                     $"dos estribos contidos na parede fictícia): {au}; {he}.";
        yield return $"Estribo da nervura: largura externa bn = {N(p.Largura, "0.0")} cm, øn {N(p.Bitola, "0.#")} mm → eixos dos ramos a bn − øn = " +
                     $"{N(p.EntreEixos, "0.00")} cm; centrado na peça, o eixo de cada ramo fica a dn = (b − (bn − øn))/2 = ({N(p.B, "0.#")} − {N(p.EntreEixos, "0.00")})/2 = " +
                     $"{N(p.Dn, "0.0")} cm da face " +
                     (p.NaParede
                         ? $"≤ he = {N(p.He, "0.0")} cm: DENTRO da parede — o estribo da nervura conta na torção (17.5.1.6), com o peso abaixo."
                         : $"> he = {N(p.He, "0.0")} cm: FORA da parede (no núcleo, que a seção vazada equivalente despreza) — o estribo da nervura NÃO conta " +
                           "na torção (continua contando no cortante, passo 5); a torção fica toda no estribo da peça.");
    }

    /// <summary>
    /// Longitudinal: Asℓ/ue no perímetro de Ae, somada à flexão em cada face (17.7.1.2), conferida no apoio (Td máximo) e no Md máximo.
    /// Devolve o Td (kN·cm) no Md máximo.
    /// </summary>
    private static double Longitudinais(ContextoCalculoViga c, PassoMemoria m10, double vdCrit, double tdMax, out double faceB, out double faceH)
    {
        var r = c.R; var st = c.SecaoTorcao;
        double fyd = c.Fyd, fctm = c.Fctm * 10, fywk = c.Fywk, dV = c.AlturaUtil;   // fctm e fywk em MPa (a mínima usa a razão)
        double asl = Math.Max(TorcaoViga.AslPorCm(st, tdMax, fyd), TorcaoViga.AslMinPorCm(st, fctm, fywk));
        r.AslPorM = asl * 100;
        faceB = asl * st.LadoB; faceH = asl * st.LadoH;
        m10.Linhas.Add($"Longitudinal (17.5.1.6): Asℓ/ue = Td/(2·Ae·fyd) = {N(TorcaoViga.AslPorCm(st, tdMax, fyd) * 100, "0.00")} cm²/m; " +
                       $"mínima 0,2·fctm/fywk·he = {N(TorcaoViga.AslMinPorCm(st, fctm, fywk) * 100, "0.00")} cm²/m → " +
                       $"por face: topo e fundo {N(faceB)} cm², laterais {N(faceH)} cm² cada; " +
                       $"total {N(asl * st.Ue)} cm².");
        // fundo: a ancoragem no apoio (18.3.2.4) + a parcela da torção — na ponta da maior torção; ponta com dente Gerber não entra (D73: lá a
        // força do apoio vai ao tirante e à suspensão do dente, passo 7); na protendida a ancoragem desconta as cordoalhas (a conta da KP31)
        bool esqCrit = r.TdE >= r.TdD;
        ExtremidadeViga extCrit = esqCrit ? c.ExtremidadeE : c.ExtremidadeD, extOutra = esqCrit ? c.ExtremidadeD : c.ExtremidadeE;
        bool? esqK16 = !extCrit.TemDente ? esqCrit : !extOutra.TemDente ? !esqCrit : (bool?)null;
        if (esqK16 == null)
            m10.Linhas.Add("Longitudinal do fundo no apoio (K16): não se aplica — as duas pontas têm dente Gerber, e lá a força do apoio vai ao tirante e à " +
                           "suspensão do dente (passo 7); a parcela da torção no fundo fica com as barras que chegam ao dente.");
        else
        {
            bool e16 = esqK16.Value;
            double vd16 = e16 == esqCrit ? vdCrit : (e16 ? r.VdE : r.VdD);
            var prot = PassoAncoragem.Protendida(c, e16);
            double ancoragem = prot.HasValue ? prot.Value.AsFalta : Cisalhamento.AsNoApoio(Cisalhamento.Decalagem(vd16, r.Vc, dV), dV, vd16, fyd);
            double fundoNec = ancoragem + faceB, fundoTem = r.Inferior?.Area ?? 0;
            if (e16 != esqCrit || prot.HasValue)
                m10.Linhas.Add($"Longitudinal do fundo no apoio (K16), ponta {(e16 ? "esquerda" : "direita")}" +
                               (e16 != esqCrit ? " (a outra tem dente Gerber: lá a força do apoio vai ao tirante e à suspensão do dente)" : "") +
                               (prot.HasValue ? $": ancoragem máx(0; Rst − Fp)/fyd = máx(0; {N(prot.Value.Rst, "0.0")} − {N(prot.Value.Fp, "0.0")})/fyd = {N(ancoragem)} cm² (as cordoalhas, como na KP31)"
                                              : $": ancoragem (aℓ/d)·Vd/fyd = {N(ancoragem)} cm²") +
                               $" + torção {N(faceB)} cm² = {N(fundoNec)} cm².");
            r.Verificacoes.Add(K("K16", "Torção", "Longitudinal do fundo no apoio (ancoragem + torção)", $"{VL(fundoTem, fundoNec).V} cm²", $"≥ {VL(fundoTem, fundoNec).L} cm²",
                Falta(fundoTem, fundoNec), "NBR 6118, 17.7.1.2", dica: "Leve mais barras inferiores até os apoios."));
        }
        // no meio do trecho: flexão + o que sobra da torção
        double tdMeio = c.TdEm(r.XMdMax);
        if (tdMeio > 1e-6 && r.Inferior != null)
        {
            double aslMeio = Math.Max(TorcaoViga.AslPorCm(st, tdMeio, fyd), TorcaoViga.AslMinPorCm(st, fctm, fywk));
            double meioNec = Math.Max(r.AsNec, r.AsMin) + aslMeio * st.LadoB;
            r.Verificacoes.Add(K("K21", "Torção", "Longitudinal do fundo no Md máximo (flexão + torção)", $"{VL(r.Inferior.Area, meioNec).V} cm²",
                $"≥ {VL(r.Inferior.Area, meioNec).L} cm²", Falta(r.Inferior.Area, meioNec), "NBR 6118, 17.7.1.2", dica: "Aumente a armadura inferior."));
        }
        return tdMeio;
    }

    /// <summary>Topo: a superior (ou o porta-estribo, com capa) contra a parcela da torção na face de cima.</summary>
    private static void Topo(ContextoCalculoViga c, double faceB)
    {
        var r = c.R; double capa = c.Capa;
        double topoTem = capa > 0 ? c.AsPortaEstribo : Math.Max(c.AsSupPadrao, r.Superior.N * A(r.Superior.Bitola));
        if (capa <= 0 && topoTem < faceB - 1e-9)
        {
            var opc = BitolasLong.SelectMany(p => new[] { 2, 3 }.Select(n => (n, p))).Where(o => o.n * A(o.p) >= faceB)
                .OrderBy(o => o.n * A(o.p)).ThenBy(o => o.n).FirstOrDefault();
            if (opc.n > 0) { r.Superior = opc; topoTem = opc.n * A(opc.p); }
        }
        r.Verificacoes.Add(K("K17", "Torção",
            capa > 0 ? "Longitudinal do topo no apoio (porta-estribo da peça)" : "Longitudinal do topo no apoio (torção)",
            $"{VL(topoTem, faceB).V} cm²", $"≥ {VL(topoTem, faceB).L} cm²", Falta(topoTem, faceB), "NBR 6118, 17.5.1.6",
            capa > 0 ? SituacaoVerificacao.Conferir : SituacaoVerificacao.NaoAtende,
            capa > 0 ? "Na montagem a capa ainda não existe: aumente o porta-estribo da peça." : ""));
    }

    /// <summary>Laterais: barras de pele por face, espaçadas até 35 cm (18.3.4).</summary>
    private static void Laterais(ContextoCalculoViga c, PassoMemoria m10, double faceH)
    {
        var r = c.R; var st = c.SecaoTorcao;
        int nEspTor = Math.Max(0, (int)Math.Ceiling(st.LadoH / 35 - 1e-9) - 1);
        (int N, double P) peleTor = (0, 0);
        if (faceH > 1e-9)
            foreach (double p in BitolasPele)
            {
                int n = Alojamento.Barras(faceH, A(p), Math.Max(nEspTor, 1));
                if (peleTor.N == 0 || n * A(p) < peleTor.N * A(peleTor.P) - 1e-9) peleTor = (n, p);
            }
        double peleTem = r.Pele.NPorFace * A(r.Pele.Bitola);
        if (peleTor.N > 0 && (peleTem < faceH - 1e-9 || r.Pele.NPorFace < Math.Max(nEspTor, 1)))
        {
            r.Pele = (Math.Max(peleTor.N, r.Pele.NPorFace), Math.Max(peleTor.P, r.Pele.Bitola));
            peleTem = r.Pele.NPorFace * A(r.Pele.Bitola);
            m10.Linhas.Add($"Faces laterais: {r.Pele.NPorFace} ø{N(r.Pele.Bitola, "0.#")} por face = {N(peleTem)} cm² ≥ {N(faceH)} cm² " +
                           "(barras a até 35 cm, 18.3.4; entram como pele).");
        }
        r.Verificacoes.Add(K("K18", "Torção", "Longitudinal das faces laterais (por face)", $"{VL(peleTem, faceH).V} cm²", $"≥ {VL(peleTem, faceH).L} cm²",
            Falta(peleTem, faceH), "NBR 6118, 17.5.1.6 e 18.3.4"));
    }
}
