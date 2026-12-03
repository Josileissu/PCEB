using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 7: dentes Gerber (D51, parte 3: armadura calculada pela NBR 9062, 7.3 e 7.4). O dente é um consolo (7.4.2): tirante no topo
/// (7.3.5), costura em 2/3 d junto dele (7.3.6, 7.4.5.1), estribos verticais (7.3.7.2), suspensão concentrada junto da face (7.4.6) e o
/// grampo no fundo, no canto do recorte, completando a ancoragem da inferior (pedido do usuário, 25/11/2026). O resultado vira um TIPO
/// NOVO no catálogo, por viga ("DG 75x25 – V101"): depois de conferidos, os dentes são padronizados (decisão do usuário). O padrão do
/// catálogo é o mínimo (bitolas e quantidades).
/// </summary>
internal static class PassoDenteGerber
{
    /// <summary>Uma ponta com dente: entradas, a armadura calculada e o que a memória e as verificações mostram.</summary>
    private sealed class Ponta
    {
        public ExtremidadeViga X;
        public double Vd, Apoio;
        public string Lado, Id;
        public bool Esq;
        public TipoDente T0, T;
        public double Hd0, BMin, PhiG, A, Hd, VdT, HdT;
        /// <summary>Altura útil da viga no template (cm, do topo).</summary>
        public double DVig;
        // tirante
        public (int N, double Phi, double D, double As) Tir;
        public double AsTirNec, AdTir = 99, NecTirF, NecTirT, AdTirT = 99, Dd0, LbTirNec, CompTir;
        // suspensão
        public double AsSusp, Trecho;
        public (int N, double Phi) Sus;
        // costura
        public double KCost, ZCost, AsCost, PernaCost;
        public int NivMin;
        public (int N, double Phi) Cos;
        // estribos verticais
        public double AsVertTir, AsVertMin, AsVert;
        public (int N, double Phi) Ger;
        // grampo
        public double AlV, AsApoio, PernaGr, AsGr;
        public (int N, double Phi) Gr;
    }

    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        var m7 = new PassoMemoria { Titulo = "7. Dentes Gerber (NBR 9062, 7.4: consolo, 7.3; suspensão, 7.4.6)" };
        var propostosPorLado = new Dictionary<bool, TipoDente>();
        // só a análise do CAD (D51) propõe tipos novos de dente; no cálculo do Revit (D40) o dente é o do catálogo, conferido
        bool proporDente = c.Analise != null;
        var pontas = new[] { (c.ExtremidadeE, r.VdE, "esquerda", r.ApoioE, true), (c.ExtremidadeD, r.VdD, "direita", r.ApoioD, false) };
        foreach (var (x, vd, lado, apoio, esq) in pontas)
        {
            if (!x.TemDente) continue;
            var p = Iniciar(c, x, vd, lado, apoio, esq);
            if (!Tirante(c, p)) continue;
            Suspensao(c, p);
            Costura(c, p);
            EstribosVerticais(c, p);
            Grampo(c, p);
            p.T.Nome = $"{p.T0.Nome} – {c.NomeViga}";
            p.T.Descricao = $"Calculado para a {c.NomeViga} (ponta {lado}), a partir do {p.T0.Nome}.";
            // dente de armadura fixa (D67): fica o do catálogo, conferido contra o que o cálculo pede
            bool propor = proporDente && !p.T0.ArmaduraFixa;
            if (propor) propostosPorLado[esq] = p.T;
            Memoria(c, m7, p);
            if (proporDente && !propor)
                m7.Linhas.Add($"Dente da {p.Id}: armadura FIXA do catálogo (não recalculada) — {ResumoArmadura(p.T0)}. " +
                              "As verificações abaixo comparam essa armadura com a calculada acima.");
            var tem = propor ? p.T : p.T0;
            Verificacoes(c, m7, p, tem, propor);
        }
        if (m7.Linhas.Count > 0) r.Memoria.Add(m7);
        Propostos(r, propostosPorLado);
    }

    private static string ResumoArmadura(TipoDente t) =>
        $"tirante {t.TiranteQtd} ø{N(t.TiranteBitola, "0.#")}, suspensão {t.SuspQtd} ø{N(t.SuspBitola, "0.#")}, " +
        $"costura {t.CosturaQtd} ø{N(t.CosturaBitola, "0.#")}, estribos do dente {t.EstGerberQtd} ø{N(t.EstGerberBitola, "0.#")}, " +
        $"grampo {t.GrampoQtd} ø{N(t.GrampoBitola, "0.#")}";

    private static Ponta Iniciar(ContextoCalculoViga c, ExtremidadeViga x, double vd, string lado, double apoio, bool esq)
    {
        var r = c.R;
        var p = new Ponta { X = x, Vd = vd, Lado = lado, Apoio = apoio, Esq = esq, T0 = x.Dente };
        p.T = p.T0.Clonar();
        p.DVig = TemplateVigaPreMoldada.AlturaUtil(c.V);
        p.Id = $"ponta {lado}, {p.T0.Nome}";
        p.Hd0 = p.T0.Altura; p.BMin = Math.Min(c.B, p.Hd0);
        p.PhiG = p.T0.EstGerberQtd > 0 ? p.T0.EstGerberBitola / 10 : 0;
        p.A = Math.Max(0, p.T0.Comprimento - apoio + c.CobPontas);            // do eixo do apoio até a suspensão (face do recorte)
        double fHd = ConsoloCurto.FatorHorizontal(c.Neoprene);
        p.Hd = fHd * vd;
        // 2º estágio (D62): o dente trabalha com a altura total (dente + capa) e toda a reação; na fase transitória, só a peça
        // (altura do dente) com a reação do PP + capa fresca + laje. Vale o que pedir mais.
        p.VdT = c.Capa > 0 ? (esq ? r.VdTransE : r.VdTransD) : 0; p.HdT = fHd * p.VdT;
        return p;
    }

    /// <summary>Tirante do consolo (7.3.5) pela relação a/d, com o mínimo ω ≥ 0,04.</summary>
    private static (double Nec, double Ad) NecTir(ContextoCalculoViga c, Ponta p, double dd, double vdx, double hdx)
    {
        double ad = ConsoloCurto.RelacaoAd(p.A, dd);
        double nec = ConsoloCurto.Tirante(vdx, hdx, ad, c.Fyd);
        return (Math.Max(nec, ConsoloCurto.TiranteMinimo(c.B, dd, c.Fck, TabelasNbr.Fyk(c.AcoLongitudinal))), ad);
    }

    /// <summary>
    /// Tirante: área pela relação a/d, mínimo ω ≥ 0,04, ø ≤ menor dimensão/6 e ≤ 25 mm, uma camada no topo; comprimento com a
    /// ancoragem começando a (dvig − d) do primeiro estribo de suspensão (7.4.4.2), com má aderência. False = não cabe (K9 falha).
    /// </summary>
    private static bool Tirante(ContextoCalculoViga c, Ponta p)
    {
        var r = c.R;
        double capa = c.Capa, b = c.B, cobP = c.CobPontas, ah = c.EspacamentoLivre;
        // bitolas pela menor área que atende (o usuário liberou ajustar o catálogo, 25/11/2026)
        foreach (double phi in BitolasLong.Where(f => f >= 10 - 1e-6 && f <= Math.Min(25, p.BMin * 10 / 6) + 1e-6))
        {
            double dd = p.Hd0 - c.CobFundo - p.PhiG - phi / 20;                     // do topo do dente ao tirante, junto da face de baixo
            var (necF, ad) = NecTir(c, p, dd + capa, p.Vd, p.Hd);                  // final: com a capa
            var (necT, adT) = capa > 0 ? NecTir(c, p, dd, p.VdT, p.HdT) : (0, 99);  // transitória: só a peça
            double nec = Math.Max(necF, necT);
            int n = Alojamento.Barras(nec, A(phi));
            if (n > Alojamento.CabemNaCamada(b - 2 * c.CobLateral - 2 * p.PhiG, phi / 10, ah)) continue;
            if (p.Tir.N == 0 || n * A(phi) < p.Tir.As - 1e-9)
            {
                p.Tir = (n, phi, dd, n * A(phi)); p.AsTirNec = nec; p.AdTir = ad; p.NecTirF = necF; p.NecTirT = necT; p.AdTirT = adT;
            }
        }
        if (p.Tir.N == 0)
        {
            r.Avisos.Add($"Dente da {p.Id}: o tirante não cabe numa camada (ø ≤ {N(Math.Min(25, p.BMin * 10 / 6), "0.#")} mm) — " +
                         "aumentar a largura ou a altura do dente.");
            r.Verificacoes.Add(K("K9", "Dente " + p.Id, $"Tirante do dente da ponta {p.Lado}", "não cabe", "uma camada no topo", true, "NBR 9062, 7.3.3.7"));
            return false;
        }
        p.Dd0 = p.Tir.D;
        var regraMa = new Normas.RegrasTraspasse { Fck = c.Fck, Aderencia = Normas.SituacaoAderencia.Ma };
        double dVig = p.DVig;
        double lbTir = regraMa.Lb(p.Tir.Phi, c.AcoLongitudinal);
        p.LbTirNec = AncoragemBarra.LbNecessario(lbTir, p.AsTirNec, p.Tir.As, p.Tir.Phi);
        p.CompTir = Alojamento.ArredondarComprimento(p.T0.Comprimento + cobP + Math.Max(0, dVig - p.Dd0) + p.LbTirNec - cobP);
        p.T.TiranteQtd = p.Tir.N; p.T.TiranteBitola = p.Tir.Phi; p.T.TiranteComp = p.CompTir;
        return true;
    }

    /// <summary>Suspensão: toda a Fd em estribos fechados (2 ramos), concentrados no trecho da face (≤ dvig/4, 7.4.6.2).</summary>
    private static void Suspensao(ContextoCalculoViga c, Ponta p)
    {
        double cobP = c.CobPontas;
        double dVig = p.DVig;
        p.AsSusp = ConsoloCurto.Suspensao(p.Vd, c.Fywd);
        p.Trecho = p.X.TrechoSuspensao > 0 ? p.X.TrechoSuspensao : cobP + dVig / 4;
        (int N, double Phi) sus = (0, 0);
        foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6))   // estribos fechados: até 12,5 mm (dobra)
        {
            int n = Alojamento.Barras(p.AsSusp, 2 * A(phi));
            double esp = (p.Trecho - cobP - phi / 20) / n;                     // a regra de posições do template (D36)
            if (esp < Math.Max(5, phi / 10 + 2) - 1e-9) continue;              // folga para o concreto passar
            if (sus.N == 0 || n * A(phi) < sus.N * A(sus.Phi) - 1e-9) sus = (n, phi);
        }
        if (sus.N == 0)
        {
            c.R.Avisos.Add($"Dente da {p.Id}: a suspensão ({N(p.AsSusp)} cm²) não cabe no trecho de {N(p.Trecho, "0")} cm junto da face — " +
                           "usar 4 ramos ou aumentar a altura da viga.");
            sus = (p.T0.SuspQtd, p.T0.SuspBitola);
        }
        p.Sus = sus;
        p.T.SuspQtd = sus.N; p.T.SuspBitola = sus.Phi;
    }

    /// <summary>
    /// Costura: em 2/3 d junto do tirante, (As/s) ≥ 0,5 (a/d ≤ 0,5) ou 0,4 · As,tir/d, mínimo 0,15 % b; ø ≤ menor/15, espaçamento
    /// vertical ≤ 10 cm e ≤ a; U horizontal (2 ramos) com as pernas 1,5·lb dentro da viga (7.4.5.1).
    /// </summary>
    private static void Costura(ContextoCalculoViga c, Ponta p)
    {
        (p.KCost, p.ZCost, p.AsCost) = ArmadurasDente.Costura(p.AdTir, p.Tir.As, p.Dd0, c.B);
        p.NivMin = ArmadurasDente.NiveisCostura(p.ZCost, p.A);
        (int N, double Phi) cos = (0, 0);
        foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6 && f <= p.BMin * 10 / 15 + 1e-6))
        {
            int n = Alojamento.Barras(p.AsCost, 2 * A(phi), p.NivMin);
            if (cos.N == 0 || n * A(phi) < cos.N * A(cos.Phi) - 1e-9) cos = (n, phi);
        }
        if (cos.N == 0) cos = (Math.Max(p.NivMin, p.T0.CosturaQtd), p.T0.CosturaBitola);
        p.Cos = cos;
        var regraMa = new Normas.RegrasTraspasse { Fck = c.Fck, Aderencia = Normas.SituacaoAderencia.Ma };
        double lbCost = regraMa.Lb(cos.Phi, c.AcoEstribo);
        p.PernaCost = Alojamento.ArredondarComprimento(p.T0.Comprimento - c.CobPontas + 1.5 * lbCost);
        p.T.CosturaQtd = cos.N; p.T.CosturaBitola = cos.Phi; p.T.CosturaPerna = p.PernaCost;
    }

    /// <summary>
    /// Estribos verticais do dente: Asv = 0,25·As,tir (decisão do usuário, 30/11/2026, pela figura do dente Gerber: Ash ≥ 0,5·As,tir e
    /// Asv = 0,25·As,tir), com o tirante adotado; nunca menos que 0,15 % · b · h do dente (7.3.7.2); 2 ramos.
    /// </summary>
    private static void EstribosVerticais(ContextoCalculoViga c, Ponta p)
    {
        p.AsVertTir = ArmadurasDente.EstribosVerticais(p.Tir.As);
        p.AsVertMin = ArmadurasDente.EstribosVerticaisMinimos(c.B, p.Hd0 + c.Capa);
        p.AsVert = Math.Max(p.AsVertTir, p.AsVertMin);
        (int N, double Phi) ger = (0, 0);
        int cabemG = Math.Max(2, (int)Math.Floor((p.T0.Comprimento - 2 * c.CobPontas) / 5 + 1e-9) + 1);   // no comprimento do dente, a ≥ 5 cm
        foreach (double phi in BitolasEst.Where(f => f >= 6.3 - 1e-6))
        {
            int n = Alojamento.Barras(p.AsVert, 2 * A(phi));
            if (n > cabemG) continue;
            if (ger.N == 0 || n * A(phi) < ger.N * A(ger.Phi) - 1e-9) ger = (n, phi);
        }
        if (ger.N == 0) ger = (p.T0.EstGerberQtd, p.T0.EstGerberBitola);
        p.Ger = ger;
        p.T.EstGerberQtd = ger.N; p.T.EstGerberBitola = ger.Phi;
    }

    /// <summary>
    /// Grampo: U no fundo, no canto do recorte, traspassando a inferior (pernas = traspasse, boa aderência). Opção CONSERVADORA escolhida
    /// pelo usuário (25/11/2026): o grampo ancora sozinho a força do canto, (aℓ/d)·Vd + Hd (NBR 6118 18.3.2.4; o nó de baixo da
    /// suspensão no modelo de bielas dá o mesmo), sem contar a barra soldada da inferior.
    /// </summary>
    private static void Grampo(ContextoCalculoViga c, Ponta p)
    {
        var r = c.R;
        double dV = c.AlturaUtil, vd = p.Vd, fyd = c.Fyd;
        p.AlV = Cisalhamento.Decalagem(vd, r.Vc, dV);
        p.AsApoio = Cisalhamento.AsNoApoio(p.AlV, dV, vd, fyd) + p.Hd / fyd;
        (int N, double Phi) gr = (0, 0);
        foreach (double phi in BitolasLong.Where(f => f >= 10 - 1e-6 && f <= 20 + 1e-6))
        {
            int n = Alojamento.Barras(p.AsApoio, 2 * A(phi));
            if (n > 4) continue;   // até 4 U: o grampo fica junto do fundo, onde está a inferior que ele ancora
            if (gr.N == 0 || n * A(phi) < gr.N * A(gr.Phi) - 1e-9) gr = (n, phi);
        }
        if (gr.N == 0) { gr = (4, 20); r.Avisos.Add($"Dente da {p.Id}: o grampo precisa de mais que 4 U ø20 — rever o arranjo do canto."); }
        p.Gr = gr;
        var regraBoa = new Normas.RegrasTraspasse { Fck = c.Fck, Aderencia = Normas.SituacaoAderencia.Boa, PercentualEmendado = 100 };
        double l0t = regraBoa.Comprimento(gr.Phi, c.AcoLongitudinal);
        p.PernaGr = Alojamento.ArredondarComprimento(l0t + c.CobPontas);
        p.T.GrampoQtd = gr.N; p.T.GrampoBitola = gr.Phi; p.T.GrampoPerna = p.PernaGr;
        p.AsGr = gr.N * 2 * A(gr.Phi);
    }

    private static void Memoria(ContextoCalculoViga c, PassoMemoria m7, Ponta p)
    {
        double capa = c.Capa, fyd = c.Fyd, dV = c.AlturaUtil, vd = p.Vd;
        double dVig = p.DVig;
        double fHd = ConsoloCurto.FatorHorizontal(c.Neoprene);
        var tir = p.Tir;
        m7.Linhas.Add($"Dente da {p.Id}: Fd = Vd = {N(vd, "0.0")} kN; Hd = {N(fHd)}·Fd = {N(p.Hd, "0.0")} kN " +
                      $"({(c.Neoprene ? "elastômero" : "argamassa")}, 7.3.9); " +
                      $"a = {N(p.A, "0.0")} cm " +
                      $"(do eixo do apoio à face do recorte); d = {N(p.Dd0 + capa, "0.0")} cm" +
                      $"{(capa > 0 ? $" (dente {N(p.Dd0, "0.0")} + capa {N(capa, "0.#")}, D62)" : "")} → " +
                      $"a/d = {N(p.AdTir, "0.00")} ({(p.AdTir <= 0.5 ? "muito curto: μ = 1,4" : p.AdTir <= 1 ? "curto" : "a/d > 1: viga — conferir")}).");
        // o tirante passo a passo (D71): a fórmula do consolo e o mínimo ω ≥ 0,04, com o que governa (as mesmas contas de NecTir)
        double fyk = TabelasNbr.Fyk(c.AcoLongitudinal);
        string Conta(string fase, double dd, double vdx, double hdx, double ad, double nec)
        {
            double form = ConsoloCurto.Tirante(vdx, hdx, ad, fyd), min = ConsoloCurto.TiranteMinimo(c.B, dd, c.Fck, fyk);
            string f = ad <= 0.5
                ? $"0,8·Fd/(fyd·μ) + Hd/fyd = 0,8 × {N(vdx, "0.0")}/({N(fyd * 10, "0")}/10 × 1,4) + {N(hdx, "0.0")}/({N(fyd * 10, "0")}/10)"
                : $"(0,1 + a/d)·Fd/fyd + Hd/fyd = (0,1 + {N(Math.Min(ad, 1), "0.00")}) × {N(vdx, "0.0")}/({N(fyd * 10, "0")}/10) + {N(hdx, "0.0")}/({N(fyd * 10, "0")}/10)";
            return $"Tirante, {fase} (d = {N(dd, "0.0")} cm, a/d = {N(ad, "0.00")}): fórmula As = {f} = {N(form)} cm²; mínimo ω ≥ 0,04 (7.3.5.2): " +
                   $"As,mín = 0,04·b·d·fck/fyk = 0,04 × {N(c.B, "0.#")} × {N(dd, "0.0")} × {N(c.Fck, "0.#")}/{N(fyk, "0")} = {N(min)} cm² → " +
                   $"vale {N(nec)} cm² ({(min > form ? "governa o mínimo" : "governa a fórmula")}).";
        }
        m7.Linhas.Add(Conta(capa > 0 ? "fase final com a capa" : "NBR 9062, 7.3.5", tir.D + capa, vd, p.Hd, p.AdTir, p.NecTirF));
        if (capa > 0) m7.Linhas.Add(Conta("fase transitória, só a peça", tir.D, p.VdT, p.HdT, p.AdTirT, p.NecTirT));
        m7.Linhas.Add($"Tirante: As,nec = {N(p.AsTirNec)} cm²" + (capa > 0 ? " (o maior das duas fases)" : "") +
                      $" → {tir.N} ø{N(tir.Phi, "0.#")} = {N(tir.As)} cm² " +
                      $"(ø ≤ {N(Math.Min(25, p.BMin * 10 / 6), "0.#")} mm, 7.3.3.7; junto da face de baixo do dente, sobre o apoio: 7.3.3.11 e Fig. 23). " +
                      $"Comprimento: dente {N(p.T0.Comprimento, "0")} + (dvig − d) = {N(Math.Max(0, dVig - p.Dd0), "0")} " +
                      $"+ lb,nec = {N(p.LbTirNec, "0")} cm (má aderência, 7.4.4.2) → C = {N(p.CompTir, "0")} cm, " +
                      "ancorado na ponta pela barra transversal soldada (7.4.4.1).");
        m7.Linhas.Add($"Suspensão: As = Fd/fyd = {N(p.AsSusp)} cm² em estribos fechados no trecho de {N(p.Trecho, "0")} cm junto da face " +
                      $"(≤ dvig/4, 7.4.6) → {p.Sus.N} ø{N(p.Sus.Phi, "0.#")} (2 ramos) = {N(p.Sus.N * 2 * A(p.Sus.Phi))} cm².");
        m7.Linhas.Add($"Costura: (As/s) ≥ {N(p.KCost)}·As,tir/d numa faixa de 2/3·d = {N(p.ZCost, "0")} cm acima do eixo do tirante (Fig. 23), " +
                      $"mínimo 0,15 %·b → {N(p.AsCost)} cm²; espaçamento ≤ 10 cm e ≤ a ({p.NivMin} níveis), ø ≤ {N(p.BMin * 10 / 15, "0.#")} mm → " +
                      $"{p.Cos.N} U ø{N(p.Cos.Phi, "0.#")} (2 ramos) = {N(p.Cos.N * 2 * A(p.Cos.Phi))} cm²; " +
                      $"pernas = dente + 1,5·lb = {N(p.PernaCost, "0")} cm (7.4.5.1).");
        m7.Linhas.Add($"Estribos verticais do dente: Asv = 0,25·As,tir = 0,25·{N(tir.As)} = {N(p.AsVertTir)} cm² " +
                      $"(mínimo 0,15 %·b·h{(capa > 0 ? " com a capa" : "")} = {N(p.AsVertMin)} cm², 7.3.7.2) → " +
                      $"{N(p.AsVert)} cm² → {p.Ger.N} ø{N(p.Ger.Phi, "0.#")} (2 ramos) = {N(p.Ger.N * 2 * A(p.Ger.Phi))} cm². " +
                      "Grampo no canto do recorte (opção conservadora): As ≥ ((aℓ/d)·Vd + Hd)/fyd = " +
                      $"({N(p.AlV, "0")}/{N(dV, "0")}·{N(vd, "0.0")} + {N(p.Hd, "0.0")})/{N(fyd * 10, "0")} = {N(p.AsApoio)} cm² (NBR 6118 18.3.2.4), " +
                      "sem contar a barra soldada da inferior → " +
                      $"{p.Gr.N} U ø{N(p.Gr.Phi, "0.#")} (2 ramos) = {N(p.AsGr)} cm²; pernas = traspasse com a inferior = {N(p.PernaGr, "0")} cm.");
    }

    /// <summary>Tirante, suspensão, bielas e tirantes, costura, estribos verticais, grampo e força horizontal do dente adotado.</summary>
    private static void Verificacoes(ContextoCalculoViga c, PassoMemoria m7, Ponta p, TipoDente tem, bool proporDente)
    {
        var r = c.R;
        string id = p.Id, lado = p.Lado;
        double asTirTem = tem.TiranteQtd * A(tem.TiranteBitola), asSusTem = tem.SuspQtd * 2 * A(tem.SuspBitola);
        double asCosTem = tem.CosturaQtd * 2 * A(tem.CosturaBitola);
        bool faltaTir = Falta(asTirTem, p.AsTirNec);   // D73: a tolerância única
        var k9 = VL(asTirTem, p.AsTirNec);
        r.Verificacoes.Add(K("K9", "Dente " + id, $"Tirante do dente da ponta {lado}",
            $"{tem.TiranteQtd} ø{N(tem.TiranteBitola, "0.#")} = {k9.V} cm²", $"≥ {k9.L} cm²", faltaTir || p.AdTir > 1,
            "NBR 9062, 7.3.5 e 7.4.4", faltaTir ? SituacaoVerificacao.NaoAtende : SituacaoVerificacao.Conferir,
            faltaTir ? "Aumente o tirante do dente no catálogo (janela de dentes ou ARMDENTES)."
                     : p.AdTir > 1 ? "a/d > 1: calcular o dente como viga (7.3.7.1)." : ""));
        var k10 = VL(asSusTem, p.AsSusp);
        r.Verificacoes.Add(K("K10", "Dente " + id, $"Armadura de suspensão do dente da ponta {lado}", $"{k10.V} cm²", $"≥ {k10.L} cm²",
            Falta(asSusTem, p.AsSusp), "NBR 9062, 7.4.6",
            dica: proporDente ? "Use 4 ramos ou aumente a altura da viga." : "Aumente a suspensão do dente no catálogo (janela de dentes ou ARMDENTES)."));
        BielasETirantes(c, m7, p, tem, asTirTem, asSusTem);
        var k27 = VL(asCosTem, p.AsCost);
        r.Verificacoes.Add(K("K27", "Dente " + id, $"Costura do dente da ponta {lado}", $"{k27.V} cm²", $"≥ {k27.L} cm²",
            Falta(asCosTem, p.AsCost), "NBR 9062, 7.3.6 e 7.4.5"));
        // Asv do dente adotado contra 0,25·As,tir do tirante dele (no catálogo, o tirante do próprio tipo)
        double asVertTem = tem.EstGerberQtd * 2 * A(tem.EstGerberBitola);
        double asVertNecTem = Math.Max(ArmadurasDente.EstribosVerticais(asTirTem), p.AsVertMin);
        r.Verificacoes.Add(K("K42", "Dente " + id, $"Estribos verticais do dente da ponta {lado} (Asv = 0,25·As,tir)",
            $"{tem.EstGerberQtd} ø{N(tem.EstGerberBitola, "0.#")} = {VL(asVertTem, asVertNecTem).V} cm²",
            $"≥ {VL(asVertTem, asVertNecTem).L} cm²", Falta(asVertTem, asVertNecTem), "NBR 9062, 7.3.7.2 (Asv = 0,25·As,tir)",
            dica: "Aumente os estribos verticais do dente (ARMDENTES)."));
        double asGrTem = tem.GrampoQtd * 2 * A(tem.GrampoBitola);
        r.Verificacoes.Add(K("K28", "Dente " + id, $"Grampo no canto do recorte (ponta {lado}), ancorando sozinho a força do canto",
            $"{VL(asGrTem, p.AsApoio).V} cm²", $"≥ {VL(asGrTem, p.AsApoio).L} cm²", Falta(asGrTem, p.AsApoio), "NBR 6118, 18.3.2.4", dica: "Aumente o grampo do dente (ARMDENTES)."));
        if (!c.Neoprene)
            r.Verificacoes.Add(K("K29", "Dente " + id, $"Força horizontal no apoio (ponta {lado})", $"Hd = {N(p.Hd, "0.0")} kN (0,5·Fd)",
                "estudo da ligação", true, "NBR 9062, 7.3.9 g", SituacaoVerificacao.Conferir,
                "Ligação com solda ou graute: a norma pede o estudo detalhado da força horizontal."));
    }

    /// <summary>
    /// Concreto do dente pelo modelo de bielas e tirantes (D61, 30/11/2026): biela do apoio, nós A, B e C e a biela que leva a reação
    /// para dentro da viga; o tirante e a suspensão do modelo são comparados com os adotados. 2º estágio (D62): o modelo com a altura
    /// total (dente + capa, viga + capa) e toda a reação; e a fase transitória (só a peça, reação do PP + capa fresca + laje). Cada
    /// verificação mostra a fase que pede mais.
    /// </summary>
    private static void BielasETirantes(ContextoCalculoViga c, PassoMemoria m7, Ponta p, TipoDente tem, double asTirTem, double asSusTem)
    {
        double capa = c.Capa, h = c.H, b = c.B;
        double dVig = p.DVig;
        var susp = TemplateVigaPreMoldada.PosicoesSuspensao(tem, c.CobPontas, true, c.L, p.X.TrechoSuspensao);
        double xS0 = susp.Count > 0 ? susp[0] : tem.Comprimento + c.CobPontas, xS1 = susp.Count > 0 ? susp[susp.Count - 1] : xS0;
        BielasTirantesDente.Resultado Bt(double hdx, double hx, double dvx, double vdx, double hdF) =>
            BielasTirantesDente.Calcular(new BielasTirantesDente.Entrada
            {
                Fd = vdx, Hd = hdF, B = b, AlturaDente = hdx, CompDente = tem.Comprimento, AlturaViga = hx, DVig = dvx,
                XApoio = p.Apoio, CompApoio = c.CompApoio, YTirante = TemplateVigaPreMoldada.AlturaTirante(tem, c.CobFundo),
                XSuspIni = xS0, XSuspFim = xS1, Fcd = c.Fcd, Fck = c.Fck, Fyd = c.Fyd, AsTirante = asTirTem, AsSuspensao = asSusTem,
            });
        var fases = new List<(string Nome, BielasTirantesDente.Resultado R)>
        {
            (capa > 0 ? "final, com a capa" : "", Bt(tem.Altura + capa, h + capa, dVig + capa, p.Vd, p.Hd)),
        };
        if (capa > 0) fases.Add(("transitória, peça sozinha", Bt(tem.Altura, h, dVig, p.VdT, p.HdT)));
        // D74: o modelo da fase final vai para o campo de tensões da viga (o mesmo desenho e a mesma convenção)
        c.R.BielasDentes.Add(new BielasDenteCalculado
        {
            Esquerda = p.Esq, Nome = tem.Nome, Fase = fases[0].Nome, R = fases[0].R, AsTirante = asTirTem, AsSuspensao = asSusTem,
            AlturaDente = tem.Altura + capa, CompDente = tem.Comprimento, AlturaViga = h + capa, Fyd = c.Fyd, Fywd = c.Fywd,
            XSuspIni = xS0, XSuspFim = xS1, CompApoio = c.CompApoio,
        });
        foreach (var (nomeF, q0) in fases) MemoriaBielas(c, m7, nomeF, q0, asTirTem, asSusTem);
        VerificacoesBielas(c, p, tem, fases, asTirTem);
    }

    private static string MPa(double kNcm2) => N(kNcm2 * 10, "0.00") + " MPa";

    private static void MemoriaBielas(ContextoCalculoViga c, PassoMemoria m7, string nomeF, BielasTirantesDente.Resultado q0, double asTirTem,
        double asSusTem)
    {
        double fyd = c.Fyd, b = c.B;
        m7.Linhas.Add($"Bielas e tirantes do dente{(nomeF.Length > 0 ? $" — fase {nomeF}" : "")} (NBR 6118, 22.3.2): " +
                      $"Fd = {N(q0.Suspensao, "0.0")} kN; " +
                      $"A = apoio ({N(q0.NoA.X, "0.0")} cm da ponta, comprimento {N(c.CompApoio, "0")} cm, no eixo do tirante, " +
                      $"{N(q0.NoA.Y, "0.0")} cm acima do fundo do dente); " +
                      $"B = topo do dente na linha da suspensão (x = {N(q0.NoB.X, "0.0")} cm), banzo c = {N(q0.C, "0.0")} cm; braço z = {N(q0.Z, "0.0")} cm, " +
                      $"a = {N(q0.A, "0.0")} cm → θ = {N(q0.Theta1 * 180 / Math.PI, "0.0")}°. " +
                      $"Forças: biela AB = Fd/sen θ = {N(q0.Biela, "0.0")} kN; tirante T = Fd·cot θ + Hd = {N(q0.Tirante, "0.0")} kN " +
                      $"(As = {N(q0.Tirante / fyd)} cm², adotado {N(asTirTem)} cm²); " +
                      $"suspensão S = Fd = {N(q0.Suspensao, "0.0")} kN (As = {N(ConsoloCurto.Suspensao(q0.Suspensao, c.Fywd))} cm², " +
                      $"adotado {N(asSusTem)} cm²); " +
                      $"C = fundo da viga na suspensão: biela CE a 45° = {N(q0.BielaCE, "0.0")} kN e inferior + grampo = {N(q0.Inferior, "0.0")} kN.");
        m7.Linhas.Add($"Resistências (αv2 = {N(Cisalhamento.Alfav2(c.Fck), "0.000")}): fcd2 = 0,60·αv2·fcd = {MPa(q0.Fcd2)}; " +
                      $"fcd3 = 0,72·αv2·fcd = {MPa(q0.Fcd3)}. " +
                      string.Join("; ", q0.Concreto.Select(q => $"{q.Nome}: {N(q.Forca, "0.0")} kN / ({N(q.Largura, "0.0")} × {N(b, "0")}) = " +
                                                                $"{MPa(q.Tensao)} {(q.Atende ? "≤" : ">")} {MPa(q.Limite)}")) +
                      (q0.CabeBanzo ? "."
                          : $". O banzo comprimido (c = {N(q0.C, "0.0")} cm) invade a zona do tirante: o dente não tem altura para a reação."));
    }

    private static void VerificacoesBielas(ContextoCalculoViga c, Ponta p, TipoDente tem, List<(string Nome, BielasTirantesDente.Resultado R)> fases,
        double asTirTem)
    {
        var r = c.R;
        string id = p.Id, lado = p.Lado;
        double fyd = c.Fyd;
        // a fase que pede mais em cada verificação (razão tensão/limite)
        (BielasTirantesDente.Verificacao V, string F) Pior(int i) =>
            fases.Select(f => (V: f.R.Concreto[i], F: f.Nome)).OrderByDescending(q => q.V.Tensao / q.V.Limite).First();
        string Fase(string f) => f.Length > 0 ? $" — fase {f}" : "";
        var bAB = Pior(2); var nC = Pior(4);
        var nA = new[] { Pior(0), Pior(1) }.OrderByDescending(q => q.V.Tensao / q.V.Limite).First();
        double PesoNoB(BielasTirantesDente.Resultado q) =>
            (q.CabeBanzo ? 0 : 1e9) + q.Concreto[3].Tensao / q.Concreto[3].Limite + q.C / Math.Max(1e-6, tem.Altura);
        var nB = fases.OrderByDescending(f => PesoNoB(f.R)).First();
        var tirMax = fases.OrderByDescending(f => f.R.Tirante).First();
        r.Verificacoes.Add(K("K11", "Dente " + id, $"Biela do dente da ponta {lado} (bielas e tirantes: biela AB atravessada pela costura){Fase(bAB.F)}",
            $"σ = {MPa(bAB.V.Tensao)}", $"≤ fcd2 = {MPa(bAB.V.Limite)}",
            !bAB.V.Atende, "NBR 6118, 22.3.2; NBR 9062, 7.4", dica: "Aumente a altura ou a largura do dente."));
        r.Verificacoes.Add(K("K43", "Dente " + id, $"Nó do apoio do dente da ponta {lado} (CCT: aparelho de apoio e biela){Fase(nA.F)}",
            $"σ = {MPa(nA.V.Tensao)}", $"≤ fcd3 = {MPa(nA.V.Limite)}",
            !nA.V.Atende, "NBR 6118, 22.3.2", dica: "Aumente o comprimento do apoio (neoprene) ou a largura da viga."));
        r.Verificacoes.Add(K("K44", "Dente " + id, $"Nó do topo do dente da ponta {lado} (CCT: banzo comprimido junto da suspensão){Fase(nB.Nome)}",
            nB.R.CabeBanzo ? $"c = {N(nB.R.C, "0.0")} cm" : $"c = {N(nB.R.C, "0.0")} cm (invade o tirante)",
            $"≤ {N(nB.R.NoB.Y + nB.R.C / 2 - 2 * nB.R.NoA.Y, "0.0")} cm", !nB.R.CabeBanzo || !nB.R.Concreto[3].Atende, "NBR 6118, 22.3.2",
            dica: "Aumente a altura do dente."));
        r.Verificacoes.Add(K("K45", "Dente " + id, $"Biela que leva a reação da ponta {lado} para a viga (nó C, CTT){Fase(nC.F)}",
            $"σ = {MPa(nC.V.Tensao)}", $"≤ fcd2 = {MPa(nC.V.Limite)}",
            !nC.V.Atende, "NBR 6118, 22.3.2", dica: "Distribua a suspensão num trecho maior ou aumente a largura da viga."));
        bool tirBT = Falta(asTirTem * fyd, tirMax.R.Tirante);
        r.Verificacoes.Add(K("K46", "Dente " + id, $"Tirante do dente da ponta {lado} pelo modelo de bielas e tirantes{Fase(tirMax.Nome)}",
            $"{VL(asTirTem, tirMax.R.Tirante / fyd).V} cm²", $"≥ T/fyd = {VL(asTirTem, tirMax.R.Tirante / fyd).L} cm²", tirBT, "NBR 6118, 22.3.1", SituacaoVerificacao.Conferir,
            "O modelo pede mais tirante que a fórmula do consolo (7.3.5): confira a posição do apoio e a altura do dente."));
    }

    /// <summary>Dentes propostos: o mesmo nome nas duas pontas com armaduras diferentes ganha " E" e " D"; um tipo por nome.</summary>
    private static void Propostos(ResultadoCalculoViga r, Dictionary<bool, TipoDente> propostosPorLado)
    {
        if (propostosPorLado.TryGetValue(true, out var pe) && propostosPorLado.TryGetValue(false, out var pd) && pe.Nome == pd.Nome)
        {
            string Assinatura(TipoDente t) =>
                $"{t.TiranteQtd}|{t.TiranteBitola}|{t.TiranteComp}|{t.SuspQtd}|{t.SuspBitola}|{t.CosturaQtd}|{t.CosturaBitola}|{t.CosturaPerna}|" +
                $"{t.EstGerberQtd}|{t.GrampoPerna}";
            if (Assinatura(pe) != Assinatura(pd)) { pe.Nome += " E"; pd.Nome += " D"; }
        }
        foreach (var t in propostosPorLado.Values.GroupBy(t => t.Nome).Select(g => g.First())) r.DentesPropostos.Add(t);
        r.DenteE = propostosPorLado.TryGetValue(true, out var tE) ? tE.Nome : null;
        r.DenteD = propostosPorLado.TryGetValue(false, out var tD) ? tD.Nome : null;
    }
}
