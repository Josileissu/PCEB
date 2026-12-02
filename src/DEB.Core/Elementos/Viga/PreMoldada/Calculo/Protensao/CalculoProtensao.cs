using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// =====================================================================================================================
// Viga protendida por pré-tração (D55, 26/11/2026): porte para o núcleo do motor de referência em JavaScript (fora do Git;
// NBR 6118:2023), tratando CADA GRUPO DE CORDOALHAS separadamente — bitola, força e isolamento em cada ponta próprios
// (decisão do usuário). Cobre: seção bruta e composta (capa de 2º estágio homogeneizada), transferência e ancoragem (9.4.5),
// força ao longo da viga por grupo, perdas imediatas (acomodação, relaxação inicial, encurtamento elástico) e progressivas
// (9.6.3.4.2), tensões no ato, na concretagem da capa e em serviço (ELS-F, ELS-D, ELS-W pela Tabela 13.4), armadura para a tração
// no ato, ELU de flexão com o pré-alongamento de cada camada, armadura passiva necessária, momento negativo, cisalhamento com
// o efeito da protensão (Vc com M0), flechas e contraflecha, abertura de fissuras, fretagem e ancoragem nos apoios.
// Unidades internas: cm, kN, kN/cm² (= 10 MPa); saídas: kN, kN·m, cm, MPa (ver as propriedades do resultado).
// =====================================================================================================================

public static class CalculoProtensao
{
    private static string N(double x, string f = "0.##") => Fmt.Virgula(x, f);

    /// <summary>
    /// Protensão com os esforços da análise da viga (modelos rotulado e semirrígido do <see cref="AnaliseViga"/>).
    /// </summary>
    public static ResultadoProtensao Calcular(ValoresTemplate v, ResultadoAnaliseViga analise, EntradaAnaliseViga ent, PassivaProtensao passiva,
        EntradaProtensao ep = null, CoeficientesViga k = null, IReadOnlyList<TipoDente> catalogo = null)
    {
        ep ??= new EntradaProtensao();
        ent ??= new EntradaAnaliseViga();
        var sols = analise.Modelos.Select(m => SolicitacoesProtensao.DaAnalise(analise, m, ep.CargaConstrucao)).ToList();
        return Calcular(v, sols, passiva, ent.FckCapa, ep, k, catalogo);
    }

    /// <summary>Protensão com esforços já montados (um item por modelo de ligação).</summary>
    public static ResultadoProtensao Calcular(ValoresTemplate v, IList<SolicitacoesProtensao> modelos, PassivaProtensao passiva, double fckCapa,
        EntradaProtensao ep = null, CoeficientesViga k = null, IReadOnlyList<TipoDente> catalogo = null)
    {
        ep ??= new EntradaProtensao();
        k ??= new CoeficientesViga();
        passiva ??= new PassivaProtensao();
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        var r = new ResultadoProtensao { Passiva = passiva };
        var av = new List<string>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, av);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, av);
        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, av);
        var ress = TemplateVigaPreMoldada.LerRessalto(v, b, h, av);
        var cords = TemplateVigaPreMoldada.LerCordoalhas(v, r.Avisos);
        if (modelos == null || modelos.Count == 0) { r.Avisos.Add("Protensão: sem modelo de esforços."); return r; }

        // ---------------- materiais (MPa) ----------------
        double fck = v.Numero("Fck"), fckj = v.Numero("FcjSaque") > 0 ? v.Numero("FcjSaque") : fck;
        double gc = k.GamaC, gs = k.GamaS;
        double fctm = TabelasProtensao.Fctm(fck), fctmj = TabelasProtensao.Fctm(fckj), fctkinf = 0.7 * fctm, fctksup = 1.3 * fctm, fctd = fctkinf / gc;
        double eci = TabelasProtensao.Eci(fck, k.AlfaE), ecij = TabelasProtensao.EciJ(eci, fckj, fck), ecs = TabelasProtensao.AlfaI(fck) * eci;
        double fptk = ep.Fptk, fpyk = 0.9 * fptk, Ep = ep.EpGPa * 1000, fpyd = fpyk / gs, fptd = fptk / gs;
        string acoL = string.IsNullOrWhiteSpace(v["LongAco"]) ? "CA-50" : v["LongAco"], acoT = string.IsNullOrWhiteSpace(v["EstAco"]) ? "CA-50" : v["EstAco"];
        double fyd = TabelasNbr.Fyk(acoL) / gs, fywk = TabelasNbr.Fyk(acoT), fywd = Math.Min(fywk / gs, 435), Es = 210000;
        double capa = TemplateVigaPreMoldada.Capa(v);
        // a calha U não leva capa do 2º estágio (D63, 01/12/2026): também o contorno da janela reconhecido como calha
        bool calha = TemplateVigaPreMoldada.CapaIgnoradaNaCalha(v);
        if (!calha && capa > 0 && ep.ContornoVao != null && AnaliseViga.PoligonoValido(ep.ContornoVao) is { } pc)
            try { calha = SecaoViga.Digitada(pc.Contorno).Familia == FamiliaSecaoViga.U; } catch (ArgumentException) { }
        if (calha) { capa = 0; r.Avisos.Add(TemplateVigaPreMoldada.AvisoCalhaSemCapa); }
        double fckL = capa > 0 ? fckCapa : fck;
        double ecsL = TabelasProtensao.AlfaI(fckL) * TabelasProtensao.Eci(fckL, k.AlfaE), nL = capa > 0 ? ecsL / ecs : 1;
        bool gradual = v.SimNao("LiberacaoGradual");
        var (nivel, nivelEscolhido) = TemplateVigaPreMoldada.NivelProtensao(v, ep.Nivel);   // D63: parâmetro da viga
        r.Fck = fck; r.Fckj = fckj; r.Eci = eci; r.Ecij = ecij; r.Ecs = ecs; r.Ep = Ep; r.Fptk = fptk; r.Fpyd = fpyd; r.Nivel = nivel; r.NivelEscolhido = nivelEscolhido; r.Capa = capa;
        if (fckj > fck + 1e-9) r.Avisos.Add($"fcj na protensão ({N(fckj, "0.#")} MPa) é maior que o fck ({N(fck, "0.#")} MPa).");
        if (fckj < 21 - 1e-9) r.Avisos.Add($"fcj na protensão ({N(fckj, "0.#")} MPa) é baixo para protender; confira a resistência mínima do sistema de protensão.");

        // ---------------- seção do vão (pré-moldada) ----------------
        var poli = AnaliseViga.PoligonoValido(ep.ContornoVao ?? (TemplateVigaPreMoldada.SecaoPoligonalEm(v) is { } spT ? TemplateVigaPreMoldada.ContornoCentrado(spT) : null));
        var S = PerfilLarguras.DePoligono(poli != null ? poli.Contorno : AnaliseViga.ContornoSecao(L / 2, b, h, L, e, d, aba));
        r.Secao = S;
        bool comAba = poli != null || aba.Existe && aba.Em(L / 2);
        // a mesa colaborante do 2º estágio é a do desenho (D63, ajuste do engenheiro de 01/12/2026): a mesma capa em T/L da folha e do
        // concreto armado (CapaViga: lados com laje, b1 = mín(0,10·a; 0,5·b2) por lado, a pela opção da viga); a seção poligonal (do template
        // ou os vértices da janela) com a capa no topo do polígono
        SecaoViga secCapa = TemplateVigaPreMoldada.SecaoPoligonalEm(v);
        if (secCapa == null && poli != null) try { secCapa = SecaoViga.Digitada(poli.Contorno); } catch (ArgumentException) { secCapa = null; }
        CapaViga CapaPara(double vao) => secCapa != null ? TemplateVigaPreMoldada.CapaPoligono(v, secCapa, L, e, d, vao) : TemplateVigaPreMoldada.LerCapa(v, b, L, e, d, aba, ress, vao);
        // αF (fct,f = α·fctk,inf; 17.3.1): 1,5 retangular, 1,3 T invertido/I/poligonal; com capa, 1,2 na retangular (motor de referência)
        double alfaF = comAba ? 1.3 : capa > 0 ? 1.2 : 1.5;

        // ---------------- grupos (por linha da tabela) ----------------
        double fpyd0 = 0.9 * fptk / gs;
        double fbpdJ = 1.2 * 1.0 * (0.7 * fctmj / gc), fbpd28 = 1.2 * 1.0 * (0.7 * fctm / gc);   // boa aderência (ηp2 = 1,0)
        foreach (var g in cords)
        {
            if (g.Forca <= 0) { r.Avisos.Add($"Cordoalhas, grupo {g.Linha}: sem força de protensão digitada — o grupo fica fora do cálculo."); continue; }
            double ap1 = TemplateVigaPreMoldada.AreaCordoalha(g.Bitola);
            var (ini, fim) = TemplateVigaPreMoldada.TrechoCordoalha(g, h, L, e, d);
            var gp = new GrupoProtensao
            {
                Linha = g.Linha, Fiada = g.Fiada, Quantidade = g.Quantidade, Bitola = g.Bitola, Ap1 = ap1, Y = g.Y, ForcaTf = g.Forca,
                SigmaPi = g.Forca * TemplateVigaPreMoldada.KnPorTf * 10 / ap1, IsolE = g.IsolE, IsolD = g.IsolD, Ini = ini, Fim = fim,
                MaAderencia = TemplateVigaPreMoldada.MaAderencia(g.Y, S.H),
                PosicoesX = g.Cordoalhas.Select(q => q.X).ToList(), Numeros = g.Cordoalhas.Select(q => q.Numero).ToList(),
            };
            double np2 = gp.MaAderencia ? 0.7 : 1.0;             // 9.3.2.2: cordoalha em zona de má aderência (9.3.1)
            gp.LbpJ = 7 * g.Bitola / 36 * fpyd0 / (np2 * fbpdJ) / 10;   // cm
            gp.Lbp28 = 7 * g.Bitola / 36 * fpyd0 / (np2 * fbpd28) / 10;
            gp.Lbpt = 0.5 * gp.LbpJ * gp.SigmaPi / fpyd0 * (gradual ? 1 : 1.25);
            // perdas imediatas que não dependem de x: acomodação na pista e relaxação até a liberação (8.4.8)
            gp.PerdaAncoragem = ep.AcomodacaoMm * Ep / (ep.ComprimentoPistaM * 1000);
            double s1 = gp.SigmaPi - gp.PerdaAncoragem;
            gp.PsiTj = TabelasProtensao.Psi1000(s1 / fptk, ep.RelaxacaoBaixa) / 100 * Math.Pow(Math.Max(1, ep.IdadeProtensaoDias) / 41.67, 0.15);
            gp.PerdaRelaxacaoInicial = gp.PsiTj * s1;
            gp.Sigma1 = s1 - gp.PerdaRelaxacaoInicial;
            r.Grupos.Add(gp);
            if (gp.Y < 3 || gp.Y > S.H - 3) r.Avisos.Add($"Cordoalhas, grupo {g.Linha}: a fiada fica a menos de 3 cm de uma face da seção.");
            if (S.Largura(gp.Y) <= 0) r.Avisos.Add($"Cordoalhas, grupo {g.Linha}: a fiada passa numa cota sem concreto.");
            if (gp.IsolE + gp.IsolD + 2 * gp.Lbpt > fim - ini)
                r.Avisos.Add($"Cordoalhas, grupo {g.Linha}: isolamento + comprimento de transferência das duas pontas ultrapassam o comprimento da cordoalha.");
            else if (Math.Max(ini + gp.IsolE + gp.Lbpt, L - (fim - gp.IsolD - gp.Lbpt)) > L / 2)
                r.Avisos.Add($"Cordoalhas, grupo {g.Linha}: isolamento + comprimento de transferência ultrapassam o meio do vão.");
        }
        if (r.Grupos.Count == 0) { r.Avisos.Add("Viga protendida sem cordoalhas com força: a protensão não foi calculada."); return r; }
        foreach (var fi in r.Grupos.GroupBy(g => Math.Round(g.Y, 3)))
        {
            int nn = fi.Sum(g => g.Quantidade); double phi = fi.Max(g => g.Bitola) / 10, need = nn * phi + (nn + 1) * Math.Max(2, phi);
            if (need > S.Largura(fi.Key)) r.Avisos.Add($"{nn} cordoalhas na cota {N(fi.Key, "0.#")} cm não cabem com folga na largura da seção ({N(S.Largura(fi.Key), "0.#")} cm).");
        }

        // perdas progressivas: φ e εcs pela Tabela 8.1 com a espessura fictícia da seção pré-moldada
        double hfic = 2 * S.A / S.U;
        double phiF = ep.FluenciaManual ?? TabelasProtensao.CoeficienteFluencia(ep.Umidade, hfic, ep.IdadeProtensaoDias, fck);
        double ecsPorMil = ep.RetracaoManualPorMil ?? TabelasProtensao.RetracaoPorMil(ep.Umidade, hfic, ep.IdadeProtensaoDias);
        r.Fluencia = phiF; r.RetracaoPorMil = ecsPorMil; r.EspessuraFicticia = hfic;

        var ctx = new Contexto
        {
            V = v, K = k, Ep_ = ep, R = r, S = S, L = L, Fck = fck, Fckj = fckj, FckL = fckL, Fctm = fctm, Fctmj = fctmj, Fctkinf = fctkinf, Fctksup = fctksup,
            Fctd = fctd, Eci = eci, Ecij = ecij, Ecs = ecs, Ep = Ep, Fptk = fptk, Fpyd = fpyd, Fptd = fptd, Fyd = fyd, Fywd = fywd, Fywk = fywk, Es = Es,
            Capa = capa, NL = nL, AlfaF = alfaF, Nivel = nivel, PhiF = phiF, EcsPorMil = ecsPorMil, Passiva = passiva, E = e, D = d, Aba = aba,
            CapaPara = CapaPara,
        };
        foreach (var sol in modelos) r.Modelos.Add(Modelo(ctx, sol));

        // ---------------- envoltórias e verificações (a pior entre os modelos) ----------------
        r.AsPassivaNec = r.Modelos.Max(m => m.AsNec.Where(a => !double.IsNaN(a)).DefaultIfEmpty(0).Max());
        r.AsAtoBase = r.Modelos.Max(m => m.AsAtoBase.Max());
        r.AsAtoTopo = r.Modelos.Max(m => m.AsAtoTopo.Max());
        r.AsNegNec = r.Modelos.Max(m => m.AsNecNeg == null ? 0 : m.AsNecNeg.Where(a => !double.IsNaN(a)).DefaultIfEmpty(0).Max());
        r.ForcaFretagem = r.Grupos.Sum(g => g.Ap * g.Sigma1 / 10);
        r.AsFretagem = 0.04 * r.ForcaFretagem / 14;   // fs = 140 MPa
        r.ZonaFretagem = S.H / 4;
        r.LimiteTracaoAto = 1.2 * fctmj; r.LimiteCompressaoAto = -(fck <= 50 ? 0.7 * fckj : 0.7 * (1 - (fckj - 50) / 200) * fckj); r.Fctf = alfaF * fctkinf;
        var itens = r.Modelos.SelectMany(m => m.Itens.Select(i => { i.Modelo = r.Modelos.Count > 1 ? m.Nome : ""; return i; })).ToList();
        itens.Add(new ItemVerificacao
        {
            Codigo = "KP30", Grupo = "Fretagem", Descricao = "Fretagem nas pontas: armadura de introdução da força (estribos fechados em h/4)",
            Valor = r.AsFretagem, Limite = double.NaN, Unidade = "cm²", Sentido = $"estribos em h/4 = {N(r.ZonaFretagem, "0")} cm de cada ponta", Ok = null, Formato = "0.00", Referencia = "NBR 6118, 21.2.3",
            Solicitacao = $"Pi = Σ n·Ap·σ1 = {N(r.ForcaFretagem, "0")} kN (todas as cordoalhas, em cada ponta)",
            Dica = $"Detalhar {N(r.AsFretagem, "0.00")} cm² de estribos em {N(r.ZonaFretagem, "0")} cm a partir de cada ponta (As = 0,04·Pi/fs, fs = 140 MPa).",
        });
        foreach (var grp in itens.GroupBy(i => (i.Codigo, i.Descricao)))
        {
            var pior = grp.OrderByDescending(i => i.Ok == false ? 1 : 0).ThenByDescending(i => i.Utilizacao).First();
            r.Verificacoes.Add(Formatar(pior));
        }
        r.Verificacoes.Sort((a1, a2) => Ordem(a1.Codigo).CompareTo(Ordem(a2.Codigo)));
        MemoriaProtensao.Escrever(ctx, r);
        r.Hipoteses.AddRange(r.Memoria.Last().Linhas);
        r.Avisos.AddRange(av.Where(a => !r.Avisos.Contains(a)));
        return r;
    }

    private static int Ordem(string cod) => int.TryParse(cod.Substring(2), out int n) ? n : 999;

    private static ResultadoVerificacao Formatar(ItemVerificacao i)
    {
        string onde = double.IsNaN(i.X) ? "" : $" (x = {N(i.X, "0")} cm{(i.Modelo.Length > 0 ? ", " + i.Modelo.ToLowerInvariant() : "")})";
        string u = i.Unidade.Length > 0 ? " " + i.Unidade : "";
        return new ResultadoVerificacao
        {
            Codigo = i.Codigo, Grupo = "Protensão — " + i.Grupo, Descricao = i.Descricao,
            Valor = (double.IsNaN(i.Valor) ? "—" : N(i.Valor, i.Formato) + u) + onde,
            Limite = double.IsNaN(i.Limite) ? i.Sentido : $"{i.Sentido} {N(i.Limite, i.Formato)}{u}".Trim(),
            Situacao = i.Ok == true ? SituacaoVerificacao.Ok : i.Ok == false ? SituacaoVerificacao.NaoAtende : SituacaoVerificacao.Conferir,
            Referencia = i.Referencia, Solicitacao = i.Solicitacao, Dica = i.Ok == true ? "" : i.Dica,
        };
    }

    /// <summary>Dados comuns aos modelos (materiais em MPa; seção em cm).</summary>
    internal sealed class Contexto
    {
        public ValoresTemplate V; public CoeficientesViga K; public EntradaProtensao Ep_; public ResultadoProtensao R; public PerfilLarguras S;
        public double L, Fck, Fckj, FckL, Fctm, Fctmj, Fctkinf, Fctksup, Fctd, Eci, Ecij, Ecs, Ep, Fptk, Fpyd, Fptd, Fyd, Fywd, Fywk, Es;
        public double Capa, NL, AlfaF, PhiF, EcsPorMil;
        public int Nivel;
        public PassivaProtensao Passiva;
        public ExtremidadeViga E, D;
        public AbaViga Aba;
        /// <summary>A capa do 2º estágio (mesa colaborante do desenho) para o vão de cálculo ℓ de um modelo.</summary>
        public Func<double, CapaViga> CapaPara;
    }

    // ================================================================================================ um modelo de ligação
    private static ProtensaoModelo Modelo(Contexto c, SolicitacoesProtensao sol)
    {
        const double MPa = 0.1;   // MPa → kN/cm²
        var S = c.S; var gs = c.R.Grupos; var k = c.K; var ep = c.Ep_; var pas = c.Passiva;
        double L = c.L, xa = sol.Xa, xb = sol.Xb, lvao = xb - xa;
        int ng = gs.Count;
        double Ep = c.Ep * MPa, Ecs = c.Ecs * MPa, Ecij = c.Ecij * MPa, Eci = c.Eci * MPa, Es = c.Es * MPa;
        double fpyd = c.Fpyd * MPa, fptd = c.Fptd * MPa, fyd = c.Fyd * MPa, fywd = c.Fywd * MPa, fptk = c.Fptk * MPa;
        double fctm = c.Fctm * MPa, fctmj = c.Fctmj * MPa, fctkinf = c.Fctkinf * MPa, fctksup = c.Fctksup * MPa, fctd = c.Fctd * MPa;
        var m = new ProtensaoModelo { Nome = sol.Nome, Xa = xa, Xb = xb };

        // ---- estações: divisões iguais + os apoios
        var xsL = Enumerable.Range(0, ep.Estacoes + 1).Select(i => L * i / ep.Estacoes).ToList();
        foreach (double xx in new[] { xa, xb }) if (xsL.All(q => Math.Abs(q - xx) > 1e-3)) xsL.Add(xx);
        xsL.Sort();
        var x = xsL.ToArray();
        int n = x.Length, NU = n - 1;
        m.X = x;
        int Perto(double xv) { int bi = 0; for (int i = 1; i < n; i++) if (Math.Abs(x[i] - xv) < Math.Abs(x[bi] - xv)) bi = i; return bi; }
        int ia = Perto(xa), ib = Perto(xb), iMid = Perto((xa + xb) / 2);
        m.IMeio = iMid;

        // ---- seção composta deste modelo: a mesa colaborante do desenho (CapaViga, D63; 14.6.2.2 com a pela opção da viga e o ℓ deste
        // modelo); antes era uma mesa própria pela largura de influência da laje, dos dois lados, com a pelas pontas com momento
        var capaM = c.Capa > 0 ? c.CapaPara(lvao) : null;
        var C = capaM != null && capaM.Existe ? SecaoComposta.Com(S, capaM.Bf, c.Capa, c.NL) : SecaoComposta.Sem(S);
        m.LarguraColaborante = C.Bc; m.SecaoFinal = C; m.Capa = capaM;
        bool comp = c.Capa > 0, esc = comp && ep.Escorado;

        // ---- esforços característicos nas estações (kN·cm, kN)
        var es = new EsforcosProtensao[n]; var esL = new EsforcosProtensao[n]; var esR = new EsforcosProtensao[n];
        for (int i = 0; i < n; i++) { es[i] = sol.Em(x[i], 0); esL[i] = sol.Em(x[i], -1); esR[i] = sol.Em(x[i], 1); }
        double[] Mg1 = es.Select(q => q.Mg1).ToArray(), MgL = es.Select(q => q.MgL).ToArray(), Mg2 = es.Select(q => q.Mg2).ToArray(),
                 Mq = es.Select(q => q.Mq).ToArray(), Mqc = es.Select(q => q.Mqc).ToArray();

        // ---- força por grupo: transferência, perdas imediatas e progressivas
        var fac = new double[ng][]; var Af = new double[ng][]; var ey = new double[ng];
        for (int g = 0; g < ng; g++)
        {
            ey[g] = S.Yc - gs[g].Y;
            fac[g] = x.Select(gs[g].Fator).ToArray();
            Af[g] = fac[g].Select(f => gs[g].Ap * f).ToArray();
        }
        double ApTot = gs.Sum(g => g.Ap);
        var sig1 = gs.Select(g => g.Sigma1 * MPa).ToArray();
        var dEE = Matriz(ng, n); var sP0 = Matriz(ng, n); var sInf = Matriz(ng, n);
        var dRet = Matriz(ng, n); var dFlu = Matriz(ng, n); var dRel = Matriz(ng, n);
        double[] P0 = new double[n], Pe0 = new double[n], PInf = new double[n], PeInf = new double[n], Pi = new double[n], eRes = new double[n];
        double apj = Ep / Ecij, ap28 = Ep / Eci, A = S.A, I = S.I;
        for (int i = 0; i < n; i++)
        {
            // encurtamento elástico (9.6.3.3.2.1), por grupo: Δσg = αp·σc,g, com σc,g na altura do grupo pela força de TODOS os grupos
            // depois das perdas deles e pelo peso próprio: sistema linear (n grupos)
            var M_ = new double[ng, ng]; var rhs = new double[ng];
            for (int g = 0; g < ng; g++)
            {
                double soma = 0;
                for (int j = 0; j < ng; j++)
                {
                    double kk = 1 / A + ey[j] * ey[g] / I;
                    M_[g, j] = (g == j ? 1 : 0) + apj * Af[j][i] * kk;
                    soma += Af[j][i] * sig1[j] * kk;
                }
                rhs[g] = apj * (soma - Mg1[i] * ey[g] / I);
            }
            var dsg = Resolver(M_, rhs);
            double p0 = 0, pe0 = 0;
            for (int g = 0; g < ng; g++)
            {
                dEE[g][i] = Af[g][i] > 0 ? Math.Max(0, dsg[g]) : 0;
                sP0[g][i] = sig1[g] - dEE[g][i];
                p0 += Af[g][i] * sP0[g][i]; pe0 += Af[g][i] * sP0[g][i] * ey[g];
                Pi[i] += Af[g][i] * sig1[g];
            }
            P0[i] = p0; Pe0[i] = pe0;
            // perdas progressivas (9.6.3.4.2, processo simplificado), por grupo: numerador com a tensão do grupo e a do concreto na
            // altura dele; denominador (restrição do concreto pela armadura) com a resultante e a armadura total, como no motor
            double afTot = Enumerable.Range(0, ng).Sum(g => Af[g][i]);
            double eR = afTot > 0 ? Enumerable.Range(0, ng).Sum(g => Af[g][i] * ey[g]) / afTot : Enumerable.Range(0, ng).Sum(g => gs[g].Ap * ey[g]) / ApTot;
            eRes[i] = eR;
            double eta = 1 + eR * eR * A / I, rhop = ApTot / A;
            double pinf = 0, peinf = 0;
            for (int g = 0; g < ng; g++)
            {
                double sc = p0 / A + pe0 * ey[g] / I - Mg1[i] * ey[g] / I;   // compressão +
                double psiInf = Math.Max(0, 2.5 * TabelasProtensao.Psi1000(sP0[g][i] / fptk, ep.RelaxacaoBaixa) / 100 - gs[g].PsiTj);
                double chi = -Math.Log(1 - Math.Min(psiInf, 0.5));
                double den = (1 + chi) + (1 + 0.5 * c.PhiF) * ap28 * eta * rhop;
                dRet[g][i] = c.EcsPorMil / 1000 * Ep / den;
                dFlu[g][i] = ap28 * sc * c.PhiF / den;
                dRel[g][i] = sP0[g][i] * chi / den;
                sInf[g][i] = sP0[g][i] - (dRet[g][i] + dFlu[g][i] + dRel[g][i]);
                pinf += Af[g][i] * sInf[g][i]; peinf += Af[g][i] * sInf[g][i] * ey[g];
            }
            PInf[i] = pinf; PeInf[i] = peinf;
        }
        for (int g = 0; g < ng; g++)
            m.Grupos.Add(new SerieGrupo
            {
                Linha = gs[g].Linha, Fator = fac[g],
                Pi = Enumerable.Range(0, n).Select(i => Af[g][i] * sig1[g]).ToArray(),
                P0 = Enumerable.Range(0, n).Select(i => Af[g][i] * sP0[g][i]).ToArray(),
                PInf = Enumerable.Range(0, n).Select(i => Af[g][i] * sInf[g][i]).ToArray(),
                Sigma0 = sP0[g].Select(s => s * 10).ToArray(), SigmaInf = sInf[g].Select(s => s * 10).ToArray(),
                PerdaEncurtamento = dEE[g].Select(s => s * 10).ToArray(), PerdaRetracao = dRet[g].Select(s => s * 10).ToArray(),
                PerdaFluencia = dFlu[g].Select(s => s * 10).ToArray(), PerdaRelaxacao = dRel[g].Select(s => s * 10).ToArray(),
            });
        m.Pi = Pi.ToArray(); m.P0 = P0.ToArray(); m.PInf = PInf.ToArray(); m.Excentricidade = eRes;

        // ---- hiperestáticos da protensão (ligação semirrígida): curvatura imposta −P·e no vão, molas pelo αR (11.3.3.5)
        var (Mh0, Vh0) = Hiperestatico(x, Pe0, xa, xb, sol.AlfaRE, sol.AlfaRD);
        var (Mhi, Vhi) = Hiperestatico(x, PeInf, xa, xb, sol.AlfaRE, sol.AlfaRD);
        m.Mh0 = Mh0.Select(q => q / 100).ToArray(); m.MhInf = Mhi.Select(q => q / 100).ToArray();

        // ---- tensões (tração +): fibras topo e base da viga e topo da capa
        TensoesFibras Nova() => new TensoesFibras { Topo = new double[n], Base = new double[n], TopoCapa = comp ? new double[n] : null };
        var st = new Dictionary<CombinacaoProtensao, TensoesFibras>();
        foreach (CombinacaoProtensao cb in Enum.GetValues(typeof(CombinacaoProtensao)))
            if (comp && !esc || (cb != CombinacaoProtensao.ConcretagemInicio && cb != CombinacaoProtensao.ConcretagemInfinito)) st[cb] = Nova();
        (double T, double B) Pre(double P, double Pe, double Mm) => (-P / A + Pe / S.Ws - Mm / S.Ws, -P / A - Pe / S.Wi + Mm / S.Wi);
        void Por(CombinacaoProtensao cb, int i, (double T, double B) s, double? mc)
        {
            var t = st[cb];
            double sT = s.T, sB = s.B, sL = 0;
            if (mc.HasValue) { sT -= mc.Value / C.WsB; sB += mc.Value / C.WiB; sL = comp ? -c.NL * mc.Value / C.WsL : 0; }
            t.Topo[i] = sT; t.Base[i] = sB;
            if (t.TopoCapa != null) t.TopoCapa[i] = mc.HasValue ? sL : double.NaN;
        }
        double gp = ep.GamaPAto, psi1 = k.Psi1, psi2 = k.Psi2;
        for (int i = 0; i < n; i++)
        {
            Por(CombinacaoProtensao.Ato, i, Pre(gp * P0[i], gp * Pe0[i], Mg1[i] + gp * Mh0[i]), null);
            if (comp && !esc)
            {
                Por(CombinacaoProtensao.ConcretagemInicio, i, Pre(P0[i], Pe0[i], Mg1[i] + MgL[i] + Mqc[i] + Mh0[i]), null);
                Por(CombinacaoProtensao.ConcretagemInfinito, i, Pre(PInf[i], PeInf[i], Mg1[i] + MgL[i] + Mqc[i] + Mhi[i]), null);
            }
            double mpre = Mg1[i] + (esc ? 0 : MgL[i]), mcp = Mg2[i] + (esc ? MgL[i] : 0);
            var bas = Pre(PInf[i], PeInf[i], mpre + Mhi[i]);
            Por(CombinacaoProtensao.Permanente, i, bas, mcp);
            Por(CombinacaoProtensao.Rara, i, bas, mcp + Mq[i]);
            Por(CombinacaoProtensao.Frequente, i, bas, mcp + psi1 * Mq[i]);
            Por(CombinacaoProtensao.QuasePermanente, i, bas, mcp + psi2 * Mq[i]);
        }
        // envoltória com e sem a carga variável (a permanente sozinha também é uma combinação de serviço)
        double[] EnvT(CombinacaoProtensao cb, Func<TensoesFibras, double[]> f) => Enumerable.Range(0, n).Select(i => Math.Max(f(st[cb])[i], f(st[CombinacaoProtensao.Permanente])[i])).ToArray();
        double[] EnvC(CombinacaoProtensao cb, Func<TensoesFibras, double[]> f) => Enumerable.Range(0, n).Select(i => Math.Min(f(st[cb])[i], f(st[CombinacaoProtensao.Permanente])[i])).ToArray();
        // 8.2.11: a fluência da Tabela 8.1 (linear) vale para compressão até 0,5·fc no primeiro carregamento (aqui P0 com γp = 1,0)
        double scAto = -Enumerable.Range(0, n).Min(i => { var q = Pre(P0[i], Pe0[i], Mg1[i] + Mh0[i]); return Math.Min(q.T, q.B); }) * 10;
        if (scAto > 0.5 * c.Fckj + 1e-9)
        {
            string avF = $"Compressão no concreto na liberação ({N(scAto, "0.0")} MPa) acima de 0,5·fcj = {N(0.5 * c.Fckj, "0.0")} MPa: a fluência " +
                         "da Tabela 8.1 não cobre esse nível (NBR 6118, 8.2.11) — as perdas e a contraflecha reais são maiores que as calculadas.";
            if (!c.R.Avisos.Any(a => a.StartsWith("Compressão no concreto na liberação"))) c.R.Avisos.Add(avF);
        }
        double fctf = c.AlfaF * fctkinf;
        double limAtoC = -(c.Fck <= 50 ? 0.7 * c.Fckj : 0.7 * (1 - (c.Fckj - 50) / 200) * c.Fckj) * MPa, limAtoT = 1.2 * fctmj;

        // ---- ELU de flexão (17.2.2): camadas com o pré-alongamento de cada grupo e o limite de ancoragem (9.4.5.3)
        var lawB = new LeiConcreto(c.Fck, k.GamaC); var lawL = new LeiConcreto(c.FckL, k.GamaC);
        double epy = fpyd / Ep, epu = 0.035;
        double SigPs(double eps) => eps <= epy ? Math.Max(-fpyd, Ep * eps) : fpyd + (fptd - fpyd) * (Math.Min(eps, epu) - epy) / (epu - epy);
        double SigSs(double eps) => Math.Max(-fyd, Math.Min(fyd, Es * eps));
        double ys = pas.YAs, csSup = pas.CsSup;
        const int NF = 180;
        Flex Flexao(int i, bool final, double? asOv, bool neg)
        {
            double AsU = asOv ?? (neg ? pas.AsSup : pas.As);
            double Htop = final ? C.H : S.H;
            Func<double, double> width = final ? (Func<double, double>)(y => y <= S.H ? S.Largura(Math.Min(y, S.H)) : C.Bc) : S.Largura;
            Func<double, LeiConcreto> law = final ? (Func<double, LeiConcreto>)(y => y > S.H + 1e-9 ? lawL : lawB) : (_ => lawB);
            double ecu = law(neg ? 0 : Htop).Ecu;
            double Depth(double yy) => neg ? yy : Htop - yy;
            double Pn = 0.9 * PInf[i], Pen = 0.9 * PeInf[i];
            var lay = new List<(double A, double D, bool P, double Cap, double Ep0)>();
            for (int g = 0; g < ng; g++)
            {
                var gr = gs[g]; double si = sInf[g][i], yy = gr.Y;
                double lbpd = gr.Lbpt + gr.Lbp28 * Math.Max(0, fpyd - si) / fpyd, dd = gr.Aderente(x[i]);
                double cap = dd <= 0 ? 0 : dd < gr.Lbpt ? si * dd / gr.Lbpt : dd < lbpd ? si + (fpyd - si) * (dd - gr.Lbpt) / Math.Max(lbpd - gr.Lbpt, 0.1) : double.PositiveInfinity;
                double epR = 0.9 * si / Ep + (Pn / A + Pen * (S.Yc - yy) / I) / Ecs;
                lay.Add((gr.Ap, Depth(yy), true, cap, epR));
            }
            if (AsU > 0) lay.Add((AsU, neg ? S.H - csSup : Htop - ys, false, 0, 0));
            double dmax = lay.Max(l => l.D), x23 = ecu / (ecu + 0.010) * dmax;
            (double F, double M, double SigP, double CcL) Estado(double xn)
            {
                double kap = xn < x23 ? 0.010 / (dmax - xn) : ecu / xn;
                double xc = Math.Min(xn, Htop), dz = xc / NF, Cc = 0, Mc = 0, CcL = 0;
                for (int f = 0; f < NF; f++)
                {
                    double z = (f + 0.5) * dz, y = neg ? z : Htop - z;
                    double fc = law(y).Sigma(kap * (xn - z)) * width(y) * dz;
                    Cc += fc; Mc += fc * z;
                    if (y > S.H) CcL += fc;
                }
                double T = 0, MT = 0, sigP = double.NaN, pd = double.NegativeInfinity;
                foreach (var l in lay)
                {
                    double s = l.P ? Math.Min(l.Cap, SigPs(l.Ep0 + kap * (l.D - xn))) : SigSs(kap * (l.D - xn));
                    T += l.A * s; MT += l.A * s * l.D;
                    if (l.P && l.D > pd) { sigP = s; pd = l.D; }
                }
                return (Cc - T, MT - Mc, sigP, CcL);
            }
            double lo = 1e-3 * Htop, hi = Htop, xnS;
            if (Estado(hi).F < 0) xnS = hi;
            else if (Estado(lo).F > 0) xnS = lo;
            else { for (int it = 0; it < 55; it++) { double md = 0.5 * (lo + hi); if (Estado(md).F > 0) hi = md; else lo = md; } xnS = 0.5 * (lo + hi); }
            var sS = Estado(xnS);
            // tensão de cada camada no estado último (MPa): as cordoalhas na ordem dos grupos e, por último, a passiva (se houver)
            double kapS = xnS < x23 ? 0.010 / (dmax - xnS) : ecu / xnS;
            var sigCam = lay.Select(l => 10 * (l.P ? Math.Min(l.Cap, SigPs(l.Ep0 + kapS * (l.D - xnS))) : SigSs(kapS * (l.D - xnS)))).ToArray();
            double num = 0, den = 0;
            foreach (var l in lay) { if (l.D <= Htop / 2 && l.P && lay.Count > 1) continue; double ff = l.P ? fpyd : fyd; num += l.A * ff * l.D; den += l.A * ff; }
            if (!(den > 0)) foreach (var l in lay) { double ff = l.P ? fpyd : fyd; num += l.A * ff * l.D; den += l.A * ff; }
            double dEff = num / den;
            return new Flex { MRd = sS.M, X = xnS, Xd = xnS / dEff, SigP = sS.SigP, DEff = dEff, FLaje = sS.CcL, SigCamadas = sigCam };
        }
        // ELU: γg ou 1,0 nas permanentes; γq ou 0 na variável; γp = 1,2 ou 0,9 no hiperestático (Tabela 11.1; o isostático está na resistência)
        var combos = new List<(double G, double Q, double H)>();
        foreach (double fg in new[] { k.GamaG, 1.0 }) foreach (double fq in new[] { k.GamaQ, 0.0 }) foreach (double fh in new[] { 1.2, 0.9 }) combos.Add((fg, fq, fh));
        double[] MSd = new double[n], MSdNeg = new double[n];
        for (int i = 0; i < n; i++)
        {
            double up = double.NegativeInfinity, dn = 0;
            foreach (var (fg, fq, fh) in combos)
            {
                double G = fg * (Mg1[i] + MgL[i] + Mg2[i]) + fh * Mhi[i];
                up = Math.Max(up, G + fq * Math.Max(Mq[i], 0));
                dn = Math.Min(dn, G + fq * Math.Min(Mq[i], 0));
            }
            MSd[i] = up; MSdNeg[i] = dn;
        }
        const int FS = 4;
        (double[] Out, Flex[] Objs) Amostrar(Func<int, Flex> fn)
        {
            var o = new double[n]; var objs = new Flex[n];
            for (int i = 0; i < n; i += FS) objs[i] = fn(i);
            if (objs[NU] == null) objs[NU] = fn(NU);
            for (int i = 0; i < n; i++)
            {
                int i0 = i / FS * FS, i1 = Math.Min(NU, i0 + FS);
                if (i == i0) { o[i] = objs[i0].MRd; continue; }
                double t = (double)(i - i0) / (i1 - i0);
                o[i] = objs[i0].MRd + (objs[i1].MRd - objs[i0].MRd) * t;
                objs[i] = objs[t < 0.5 ? i0 : i1];
            }
            return (o, objs);
        }
        var (MRd, flexAt) = Amostrar(i => Flexao(i, true, null, false));
        var fMid = flexAt[iMid];
        double Mmin = 0.8 * C.WiB * fctksup;
        double MsdCons(int i) => ep.GamaGConstrucao * (Mg1[i] + MgL[i]) + ep.GamaQConstrucao * Mqc[i] + Math.Max(1.2 * Mh0[i], 0.9 * Mh0[i]);
        double[] MRdC = null;
        if (comp && !esc)
        {
            MRdC = Amostrar(i => Flexao(i, false, null, false)).Out;
            m.MRdConstrucao = MRdC.Select(q => q / 100).ToArray(); m.MSdConstrucao = Enumerable.Range(0, n).Select(i => MsdCons(i) / 100).ToArray();
        }

        // armadura passiva necessária no ELU (mesma posição da As do template), secante com salvaguarda por bissecção
        double AsMax = 0.04 * S.A;
        double AsReq(int i, bool final, double Mt, bool neg)
        {
            if (!(Mt > 0) || Flexao(i, final, 0, neg).MRd >= Mt) return 0;
            if (Flexao(i, final, AsMax, neg).MRd < Mt) return double.PositiveInfinity;
            double a0 = 0, m0 = Flexao(i, final, 0, neg).MRd, a1 = Math.Min(AsMax, (Mt - m0) / (fyd * 0.85 * (final ? C.H : S.H))), lo = 0, hi = AsMax;
            for (int it = 0; it < 12; it++)
            {
                double m1 = Flexao(i, final, a1, neg).MRd;
                if (m1 >= Mt) hi = Math.Min(hi, a1); else lo = Math.Max(lo, a1);
                if (Math.Abs(m1 - Mt) <= 1e-4 * Mt && m1 >= Mt) return a1;
                double dm = m1 - m0;
                double a2 = a1 + (Mt - m1) * (a1 - a0) / (dm != 0 ? dm : 1);
                if (!(a2 > lo && a2 < hi)) a2 = 0.5 * (lo + hi);
                a0 = a1; m0 = m1; a1 = a2;
            }
            return hi;
        }
        var stIdx = new SortedSet<int>(); for (int i = 0; i <= NU; i += 20) stIdx.Add(i); stIdx.Add(NU); stIdx.Add(ia); stIdx.Add(ib); stIdx.Add(iMid);
        var smp = stIdx.Select(i => (I: i, F: AsReq(i, true, MSd[i], false), C: comp && !esc ? AsReq(i, false, MsdCons(i), false) : 0)).ToList();
        double asMinMid = AsReq(iMid, true, Mmin, false);
        double[] AsNecFin = new double[n], AsNecCons = new double[n], AsNec = new double[n];
        Interpolar(smp.Select(s => (s.I, s.F)).ToList(), AsNecFin);
        Interpolar(smp.Select(s => (s.I, s.C)).ToList(), AsNecCons);
        for (int i = 0; i < n; i++) AsNec[i] = Math.Max(Math.Max(AsNecFin[i], AsNecCons[i]), i == iMid ? asMinMid : 0);
        int iAs = ArgMax(AsNec);
        m.MSd = MSd.Select(q => q / 100).ToArray(); m.MSdNeg = MSdNeg.Select(q => q / 100).ToArray(); m.MRd = MRd.Select(q => q / 100).ToArray(); m.AsNec = AsNec;
        m.Xd = flexAt.Select(f => f.Xd).ToArray(); m.DEfetiva = flexAt.Select(f => f.DEff).ToArray(); m.SigmaPd = flexAt.Select(f => f.SigP * 10).ToArray();
        m.SigmaPdCamadas = Enumerable.Range(0, ng).Select(g => flexAt.Select(f => f.SigCamadas != null && g < f.SigCamadas.Length ? f.SigCamadas[g] : double.NaN).ToArray()).ToArray();
        m.SigmaSdPassiva = flexAt.Select(f => f.SigCamadas != null && pas.As > 0 && f.SigCamadas.Length > ng ? f.SigCamadas[ng] : double.NaN).ToArray();
        m.MRdMeioSoAp = Flexao(iMid, true, 0, false).MRd / 100;
        m.Mg1 = Mg1.Select(q => q / 100).ToArray(); m.MgL = MgL.Select(q => q / 100).ToArray(); m.Mg2 = Mg2.Select(q => q / 100).ToArray(); m.Mq = Mq.Select(q => q / 100).ToArray();
        {
            double piIni = Enumerable.Range(0, ng).Sum(g => Af[g][iMid] * gs[g].SigmaPi * MPa);
            m.PerdaTotalPctMeio = piIni > 0 ? 100 * (1 - PInf[iMid] / piIni) : 0;
            int iw = -1; double w = double.PositiveInfinity;
            for (int i = 0; i < n; i++) if (MSd[i] > 1e-6 * Math.Max(1, MSd.Max()) && MRd[i] / MSd[i] < w) { w = MRd[i] / MSd[i]; iw = i; }
            m.MRdSobreMSdMin = iw >= 0 ? w : double.PositiveInfinity; m.XMRdSobreMSdMin = iw >= 0 ? x[iw] : double.NaN;
        }
        {
            // compressão que cai na capa no estado último, na seção do maior MSd (para a interface, NBR 9062 6.3.3)
            int iFl = ArgMax(MSd);
            m.ForcaCapaElu = comp ? flexAt[iFl].FLaje : 0; m.XForcaCapaElu = x[iFl]; m.MSdCapaElu = Math.Max(0, MSd[iFl]) / 100;
        }
        m.MRdMeio = fMid.MRd / 100; m.XdMeio = fMid.Xd; m.SigmaPdMeio = fMid.SigP * 10; m.MdMin = Mmin / 100;

        // momento negativo (só quando as cargas o produzem)
        double refM = Math.Max(MSd.Max(), 1);
        bool temNeg = MSdNeg.Any(q => q < -1e-6 * refM);
        double[] MRdN = null, AsNecN = null; Flex[] flexN = null;
        if (temNeg)
        {
            (MRdN, flexN) = Amostrar(i => Flexao(i, true, null, true));
            AsNecN = new double[n];
            Interpolar(stIdx.Select(i => (i, AsReq(i, true, -MSdNeg[i], true))).ToList(), AsNecN);
            m.MRdNeg = MRdN.Select(q => q / 100).ToArray(); m.AsNecNeg = AsNecN;
        }

        // ---- armadura para a tração no ato (17.2.4.3.2 c): resultante das trações do estádio I, Δσs limitado
        double sigAto = ep.SigmaAtoArmaduraMPa * MPa;
        double[] AsAtoT = new double[n], AsAtoB = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sT = st[CombinacaoProtensao.Ato].Topo[i], sB = st[CombinacaoProtensao.Ato].Base[i], hi = S.H, rT = 0, rB = 0;
            const int NS = 80;
            for (int q = 0; q < NS; q++)
            {
                double y = (q + 0.5) * hi / NS, sv = sB + (sT - sB) * y / hi;
                if (sv <= 0) continue;
                if (sT > 0 && (sB <= 0 || y >= hi / 2)) rT += sv * S.Largura(y) * hi / NS; else rB += sv * S.Largura(y) * hi / NS;
            }
            AsAtoT[i] = rT / sigAto; AsAtoB[i] = rB / sigAto;
        }
        m.AsAtoTopo = AsAtoT; m.AsAtoBase = AsAtoB;

        // ---- abertura de fissuras (17.3.3.2), combinação frequente, estádio II com αe = 15, por grupo de cordoalhas
        var sBenv = EnvT(CombinacaoProtensao.Frequente, t => t.Base); var sTenv = EnvT(CombinacaoProtensao.Frequente, t => t.Topo);
        double Ec2 = Es / 15;
        double Bw2(double y) => y <= S.H ? S.Largura(Math.Min(y, S.H)) : c.NL * C.Bc;
        var wkArr = Enumerable.Repeat(double.NaN, n).ToArray();
        (double Wk, bool Falta, string Grupo, List<FissuraCamada> Camadas) Fissura(int i, bool neg)
        {
            var camadas = new List<FissuraCamada>();
            double MGh = Mg1[i] + MgL[i] + Mg2[i] + Mhi[i];
            double Mtot = neg ? -(MGh + psi1 * Math.Min(Mq[i], 0)) : MGh + psi1 * Math.Max(Mq[i], 0);
            double sB = neg ? sTenv[i] : sBenv[i];
            if (!(sB > fctf)) return (0, false, "", camadas);
            double Ht = C.H;
            double DOf(double y) => neg ? y : Ht - y;
            var aco = new List<(double A, double D, double E, double Phi, double Eta, bool Ctrl, int Nb, double Y, string Nome)>();
            double Pd = 0, PdD = 0;
            for (int g = 0; g < ng; g++)
            {
                var gr = gs[g]; double ag = Af[g][i];
                aco.Add((ag, DOf(gr.Y), Ep, gr.Bitola, 1.2, true, gr.Quantidade, gr.Y, $"cordoalhas do grupo {gr.Linha}"));
                double scp = PInf[i] / A + PeInf[i] * ey[g] / I;
                double pdg = ag * sInf[g][i] + Ep / Ecs * ag * scp;
                Pd += pdg; PdD += pdg * DOf(gr.Y);
            }
            double phiS = pas.BitolaMm, aB = Math.PI * phiS * phiS / 400;
            if (pas.As > 0) aco.Add((pas.As, DOf(ys), Es, phiS, 2.25, !neg, Math.Max(1, (int)Math.Round(pas.As / aB)), ys, "armadura passiva inferior"));
            if (pas.AsSup > 0) aco.Add((pas.AsSup, DOf(S.H - csSup), Es, phiS, 2.25, neg, Math.Max(1, (int)Math.Round(pas.AsSup / aB)), S.H - csSup, "armadura passiva superior"));
            double dp = Pd > 0 ? PdD / Pd : 0;
            const int NZ = 160;
            (double F, double G) FG(double xn)
            {
                double Fc = 0, Gc = 0, dz = Math.Min(xn, Ht) / NZ;
                for (int f = 0; f < NZ; f++) { double z = (f + 0.5) * dz, w = Bw2(neg ? z : Ht - z) * (xn - z) * dz; Fc += w; Gc += w * z; }
                double Fs = 0, Gs = 0;
                foreach (var sv in aco) { Fs += sv.E * sv.A * (sv.D - xn); Gs += sv.E * sv.A * (sv.D - xn) * sv.D; }
                return (Ec2 * Fc - Fs, Gs - Ec2 * Gc);
            }
            double Hx(double xn) { var q = FG(xn); return q.G * Pd - (Mtot - Pd * dp) * q.F; }
            double lo = 0.1, hi = Ht, hLo = Hx(lo), hHi = Hx(hi);
            if (hLo * hHi > 0) return (0, true, "", camadas);
            for (int it = 0; it < 60; it++) { double md = 0.5 * (lo + hi), hm = Hx(md); if (hm * hLo > 0) { lo = md; hLo = hm; } else hi = md; }
            double xnF = 0.5 * (lo + hi); var fg = FG(xnF);
            double kap = Pd > 0 ? Pd / fg.F : Mtot / fg.G;
            double wk = double.NaN; string nome = "";
            foreach (var sv in aco.Where(q => q.Ctrl && q.A > 0))
            {
                double sig = sv.E * kap * (sv.D - xnF);
                if (!(sig > 0)) continue;
                double phc = sv.Phi / 10, faceD = neg ? Ht - sv.Y : sv.Y;
                double hcr = Math.Min(faceD, 7.5 * phc) + 7.5 * phc, bLarg = S.Largura(sv.Y), bcr = Math.Min(bLarg > 0 ? bLarg : 0.1, sv.Nb * 15 * phc);
                double rho = sv.A / (hcr * bcr), bas = sv.Phi / (12.5 * sv.Eta) * sig / sv.E;
                double w = Math.Min(bas * 3 * sig / fctm, bas * (4 / rho + 45));
                camadas.Add(new FissuraCamada { Nome = sv.Nome, X = x[i], SigmaS = sig * 10, Acr = hcr * bcr, Rho = rho, Wk = w, Negativo = neg });
                if (double.IsNaN(wk) || w > wk) { wk = w; nome = sv.Nome; }
            }
            return (wk, double.IsNaN(wk), nome, camadas);
        }
        double wkCrit = 0; int iW = iMid, nFalta = 0; string grW = "";
        List<FissuraCamada> camW = new List<FissuraCamada>();
        for (int i = 0; i <= NU; i += 10)
        {
            if (i == 0 || i == NU) { wkArr[i] = 0; continue; }
            var c1 = Fissura(i, false);
            if (c1.Falta) nFalta++;
            if (sTenv[i] > fctf) { var c2 = Fissura(i, true); if (c2.Falta) nFalta++; if (!double.IsNaN(c2.Wk) && (double.IsNaN(c1.Wk) || c2.Wk > c1.Wk)) c1 = c2; }
            wkArr[i] = c1.Wk;
            if (!double.IsNaN(c1.Wk) && c1.Wk > wkCrit) { wkCrit = c1.Wk; iW = i; grW = c1.Grupo; camW = c1.Camadas; }
        }
        m.FissuraCritica = camW;
        if (NU % 10 != 0) wkArr[NU] = 0;
        for (int i = 0; i < n; i++)
            if (double.IsNaN(wkArr[i]) && i % 10 != 0) { int i0 = i - i % 10, i1 = Math.Min(NU, i0 + 10); wkArr[i] = wkArr[i0] + (wkArr[i1] - wkArr[i0]) * (i - i0) / (i1 - i0); }
        m.Wk = wkArr;

        // ---- cisalhamento (modelo I, 17.4.2.2) com o efeito da protensão no Vc (17.4.2.2 b: M0)
        bool use08h = pas.As > 0;
        double av2 = 1 - c.Fck / 250, rhoMin = 0.2 * c.Fctm / c.Fywk;
        double[] VSd = new double[n], VRd2 = new double[n], Vc = new double[n], Asw = new double[n], dSh = new double[n], bwArr = new double[n];
        double[] Vc0s = new double[n], M0s = new double[n];
        for (int i = 0; i < n; i++)
        {
            double dd = use08h ? Math.Max(flexAt[i].DEff, 0.8 * C.H) : flexAt[i].DEff;
            dSh[i] = dd;
            double bmin = double.PositiveInfinity, yTop = S.H, yBot = Math.Max(0, C.H - dd);
            for (int q = 0; q <= 40; q++) { double yy = yBot + (yTop - yBot) * q / 40, w = S.Largura(Math.Min(yy, S.H)); if (w > 0) bmin = Math.Min(bmin, w); }
            if (double.IsInfinity(bmin)) bmin = S.BwMin;
            bwArr[i] = bmin;
            double vMax = 0;
            void EvalV(EsforcosProtensao q, double vh)
            {
                foreach (var (fg, fq, fh) in combos)
                {
                    double G = fg * (q.Vg1 + q.VgL + q.Vg2) + fh * vh;
                    foreach (double vext in new[] { G + fq * Math.Max(q.Vq, 0), G + fq * Math.Min(q.Vq, 0), G }) vMax = Math.Max(vMax, Math.Abs(vext));
                }
            }
            EvalV(esR[i], Vhi[i]);
            if (i > 0) EvalV(esL[i], Vhi[i]);
            VSd[i] = vMax;
            VRd2[i] = 0.27 * av2 * lawB.Fcd * bmin * dd;
            double vc0 = 0.6 * fctd * bmin * dd;
            double sigBotP = 0.9 * (PInf[i] / A + PeInf[i] / S.Wi), sigTopP = 0.9 * (PInf[i] / A - PeInf[i] / S.Ws);
            bool negDom = -MSdNeg[i] > MSd[i];
            double M0 = Math.Max(0, negDom ? sigTopP * C.WsB : sigBotP * C.WiB);
            Vc[i] = Math.Min(2 * vc0, vc0 * (1 + M0 / Math.Max(negDom ? -MSdNeg[i] : MSd[i], 1e-4)));
            Vc0s[i] = vc0; M0s[i] = M0 / 100;
            // 17.4.1.1.1: a armadura mínima usa a largura média da alma ao longo de d; as mesas (largura > 1,5·mínima) ficam de fora
            double sW = 0, yb_ = Math.Max(0, C.H - dd), yt_ = S.H; int nW = 0;
            for (int q = 0; q < 40; q++) { double w = S.Largura(yb_ + (yt_ - yb_) * (q + 0.5) / 40); if (w > 0 && w <= 1.5 * bmin) { sW += w; nW++; } }
            double bwMed = nW > 0 ? sW / nW : bmin;
            Asw[i] = Math.Max(Math.Max(0, VSd[i] - Vc[i]) / (0.9 * dd * fywd), rhoMin * bwMed);
        }
        {
            int iv = 0; for (int i = 1; i < n; i++) if (VSd[i] / VRd2[i] > VSd[iv] / VRd2[iv]) iv = i;
            m.VSdSobreVRd2Max = VSd[iv] / VRd2[iv]; m.XVSdSobreVRd2Max = x[iv];
            // reações características: salto do cortante no apoio; hiperestático pelo cortante dele no vão; Rd pela envoltória do ELU
            (double G, double Q, double H, double Rd) Reac(int i, bool esq)
            {
                // reação = salto do cortante (forças à esquerda, para cima +): V logo à direita − V logo à esquerda
                bool ponta0 = x[i] <= 1e-6, pontaL = x[i] >= L - 1e-6;
                double G(EsforcosProtensao q) => q.Vg1 + q.VgL + q.Vg2;
                double gg = (pontaL ? 0 : G(esR[i])) - (ponta0 ? 0 : G(esL[i])), qq = (pontaL ? 0 : esR[i].Vq) - (ponta0 ? 0 : esL[i].Vq);
                double hh = esq ? Vhi[Math.Min(n - 1, i + 1)] : -Vhi[Math.Max(0, i - 1)];
                double rd = combos.Max(cb => cb.G * gg + cb.Q * Math.Max(qq, 0) + cb.H * hh);
                return (gg, qq, hh, rd);
            }
            m.ReacaoE = Reac(ia, true); m.ReacaoD = Reac(ib, false);
        }
        m.VSd = VSd; m.VRd2 = VRd2; m.Vc = Vc; m.Asw = Asw.Select(a => a * 100).ToArray(); m.AlturaUtil = dSh; m.Bw = bwArr;
        m.Vc0 = Vc0s; m.M0 = M0s;

        // ---- flechas (17.3.2): curvaturas integradas e corrigidas para zero nos apoios; rigidez equivalente onde fissura (qp)
        double EcsJ = TabelasProtensao.AlfaI(c.Fck) * Ecij;
        var fatorEq = Enumerable.Repeat(1.0, n).ToArray();
        bool fissF = false;
        for (int i = 0; i < n; i++)
        {
            double sB = st[CombinacaoProtensao.QuasePermanente].Base[i], fctDef = c.AlfaF * fctm;
            if (!(sB > fctDef)) continue;
            fissF = true;
            double sP = PInf[i] / A + PeInf[i] / S.Wi, ratio = Math.Min(1, Math.Max(0, (fctDef + sP) / (sB + sP)));
            double Ht = C.H;
            var aS = new List<(double A, double D, double Nn)>();
            for (int g = 0; g < ng; g++) aS.Add((Af[g][i], Ht - gs[g].Y, Ep / Ecs));
            aS.Add((pas.As, Ht - ys, Es / Ecs));
            double Fx(double xn) { double f = 0, dz = Math.Min(xn, Ht) / 60; for (int q = 0; q < 60; q++) { double z = (q + 0.5) * dz; f += Bw2(Ht - z) * (xn - z) * dz; } foreach (var s in aS) f -= s.Nn * s.A * (s.D - xn); return f; }
            double lo = 0.1, hi = Ht;
            for (int it = 0; it < 40; it++) { double md = 0.5 * (lo + hi); if (Fx(md) > 0) hi = md; else lo = md; }
            double xn2 = 0.5 * (lo + hi), dz2 = Math.Min(xn2, Ht) / 60, I2 = 0;
            for (int q = 0; q < 60; q++) { double z = (q + 0.5) * dz2; I2 += Bw2(Ht - z) * (xn2 - z) * (xn2 - z) * dz2; }
            foreach (var s in aS) I2 += s.Nn * s.A * (s.D - xn2) * (s.D - xn2);
            double r3 = ratio * ratio * ratio, Ieq = Math.Min(C.I, r3 * C.I + (1 - r3) * I2);
            fatorEq[i] = C.I / Ieq;
        }
        double[] kAto = new double[n], kQP = new double[n], kQ = new double[n];
        for (int i = 0; i < n; i++)
        {
            kAto[i] = (Mg1[i] + Mh0[i] - Pe0[i]) / (EcsJ * S.I);
            double pm = Mg1[i] + (esc ? 0 : MgL[i]) + Mhi[i] - PeInf[i], cp = Mg2[i] + (esc ? MgL[i] : 0);
            double kPerm = (pm / S.I + cp / C.I) / Ecs, kq = Mq[i] / (Ecs * C.I);
            kQP[i] = (kPerm + psi2 * kq) * fatorEq[i];
            kQ[i] = kq * fatorEq[i];
        }
        m.FlechaAto = Integrar(x, kAto, ia, ib);
        m.FlechaImediata = Integrar(x, kQP, ia, ib);
        m.FlechaInfinita = m.FlechaImediata.Select(a => a * (1 + c.PhiF)).ToArray();
        m.FlechaVariavel = Integrar(x, kQ, ia, ib);
        if (fissF) c.R.Avisos.Add("Há fissuração na combinação quase permanente: a flecha usa a rigidez equivalente de 17.3.2.1.1 (avaliação aproximada).");

        // ---- tensões para a janela (MPa)
        foreach (var kv in st)
            m.Tensoes[kv.Key] = new TensoesFibras
            {
                Topo = kv.Value.Topo.Select(s => s * 10).ToArray(), Base = kv.Value.Base.Select(s => s * 10).ToArray(),
                TopoCapa = kv.Value.TopoCapa?.Select(s => s * 10).ToArray(),
            };

        // ---- ancoragem nos apoios (18.3.2.4 b): Rst = (aℓ/d)·Vd, descontada a parcela ancorada pelas cordoalhas aderentes
        (double Rst, double Fp, double AsFalta) Ancorar(int i, bool esq)
        {
            double dd = dSh[i], vv = VSd[i], vc = Vc[i];
            double al = vv <= vc ? dd : Math.Max(0.5 * dd, Math.Min(dd, dd * vv / (2 * (vv - vc))));
            double rst = al / dd * vv, fp = 0;
            for (int g = 0; g < ng; g++)
            {
                var gr = gs[g]; double sMid = sInf[g][iMid];
                double s = esq ? x[i] - gr.Ini - gr.IsolE : gr.Fim - gr.IsolD - x[i];
                if (s > 0) fp += gr.Ap * Math.Min(sMid * Math.Min(1, s / gr.Lbpt), sMid);
            }
            return (rst, fp, Math.Max(0, rst - fp) / fyd);
        }
        m.AncoragemE = Ancorar(ia, true); m.AncoragemD = Ancorar(ib, false);

        // ================= verificações deste modelo =================
        var it2 = m.Itens;
        string Xs(int i) => $"x = {N(x[i], "0")} cm";
        ItemVerificacao Add(string cod, string grupo, string desc, double val, double lim, bool? ok, string unid, int i, string sentido, string refer, string solic = "", string dica = "", string fmt = "0.00")
        {
            var q = new ItemVerificacao
            {
                Codigo = cod, Grupo = grupo, Descricao = desc, Valor = val, Limite = lim, Ok = ok, Unidade = unid, X = i >= 0 ? x[i] : double.NaN,
                Sentido = sentido, Referencia = refer, Solicitacao = solic, Dica = dica, Formato = fmt,
            };
            it2.Add(q);
            return q;
        }
        int Ext(double[] a, bool maior) { int bi = 0; for (int i = 1; i < a.Length; i++) if (maior ? a[i] > a[bi] : a[i] < a[bi]) bi = i; return bi; }
        double sLim = 0.77 * c.Fptk;
        for (int g = 0; g < ng; g++)
        {
            var gr = gs[g];
            string nomeG = $"grupo {gr.Linha} ({gr.Quantidade} ø{N(gr.Bitola, "0.0")}, fiada {gr.Fiada})";
            Add("KP1", "Tensões no aço", $"Tensão inicial σpi = F/Ap, {nomeG}", gr.SigmaPi, sLim, gr.SigmaPi <= sLim + 0.05, "MPa", -1, "≤",
                "NBR 6118, 9.6.1.2.1 (pré-tração, Errata 1: 0,77·fptk)", $"F = {N(gr.ForcaTf)} tf por cordoalha (1 tf = 10 kN); Ap = {N(gr.Ap1, "0.000")} cm²",
                "Diminua a força por cordoalha.", "0");
            int im = Ext(sP0[g], true);
            Add("KP2", "Tensões no aço", $"σp0 depois das perdas imediatas, {nomeG}", sP0[g][im] * 10, 0.74 * c.Fptk, sP0[g][im] * 10 <= 0.74 * c.Fptk + 0.05, "MPa", im, "≤",
                "NBR 6118, 9.6.1.2.2", $"σpi = {N(gr.SigmaPi, "0")} MPa − acomodação − relaxação inicial − encurtamento elástico", "Diminua a força por cordoalha.", "0");
        }
        string FibNm(bool topo) => topo ? "topo da viga" : "base da viga";
        foreach (bool topo in new[] { true, false })
        {
            var a = topo ? st[CombinacaoProtensao.Ato].Topo : st[CombinacaoProtensao.Ato].Base;
            int iT = Ext(a, true), iC = Ext(a, false);
            string sol0(int i) => $"γp·P0 = {N(gp)} × {N(P0[i], "0")} kN; Mg1 = {N(Mg1[i] / 100, "0.0")} kN·m ({Xs(i)})";
            Add(topo ? "KP3" : "KP4", "Ato da protensão", $"Tração no ato, {FibNm(topo)}", a[iT] * 10, limAtoT * 10, a[iT] <= limAtoT, "MPa", iT, "≤",
                "NBR 6118, 17.2.4.3.2 b", sol0(iT), topo ? "Ponha cordoalhas superiores, isole mais cordoalhas nas pontas ou detalhe a armadura do ato (KP7)." : "Detalhe a armadura do ato (KP8).");
            Add(topo ? "KP5" : "KP6", "Ato da protensão", $"Compressão no ato, {FibNm(topo)}", a[iC] * 10, limAtoC * 10, a[iC] >= limAtoC, "MPa", iC, "≥",
                "NBR 6118, 17.2.4.3.2 a", sol0(iC), "Aumente o fcj da liberação ou isole cordoalhas nas pontas.");
        }
        int iAt = Ext(AsAtoT, true), iAb = Ext(AsAtoB, true);
        if (AsAtoT[iAt] > 0)
            Add("KP7", "Ato da protensão", $"Armadura superior para a tração no ato (Δσs ≤ {N(ep.SigmaAtoArmaduraMPa, "0")} MPa)", pas.AsSup, AsAtoT[iAt], pas.AsSup >= AsAtoT[iAt] - 0.01, "cm²", iAt, "≥",
                "NBR 6118, 17.2.4.3.2 c", $"resultante de tração no topo, estádio I ({Xs(iAt)})", "Aumente a armadura superior da peça.");
        if (AsAtoB[iAb] > 0)
            Add("KP8", "Ato da protensão", $"Armadura inferior para a tração no ato (Δσs ≤ {N(ep.SigmaAtoArmaduraMPa, "0")} MPa)", pas.As, AsAtoB[iAb], pas.As >= AsAtoB[iAb] - 0.01, "cm²", iAb, "≥",
                "NBR 6118, 17.2.4.3.2 c", $"resultante de tração na base, estádio I ({Xs(iAb)})", "Aumente a armadura inferior.");
        if (comp && !esc)
        {
            foreach (bool topo in new[] { true, false })
            {
                var a0 = topo ? st[CombinacaoProtensao.ConcretagemInicio].Topo : st[CombinacaoProtensao.ConcretagemInicio].Base;
                var a1 = topo ? st[CombinacaoProtensao.ConcretagemInfinito].Topo : st[CombinacaoProtensao.ConcretagemInfinito].Base;
                var envT = a0.Select((s, i) => Math.Max(s, a1[i])).ToArray(); var envC = a0.Select((s, i) => Math.Min(s, a1[i])).ToArray();
                int iT = Ext(envT, true), iC = Ext(envC, false);
                string sc(int i) => $"P0 e P∞; Mg1 + Mg,laje + Mq,constr = {N((Mg1[i] + MgL[i] + Mqc[i]) / 100, "0.0")} kN·m ({Xs(i)})";
                Add(topo ? "KP9" : "KP10", "Concretagem da capa", $"Tração na concretagem da capa, {FibNm(topo)}", envT[iT] * 10, fctf * 10, envT[iT] <= fctf, "MPa", iT, "≤",
                    "NBR 6118, 17.2.4.3 e NBR 9062", sc(iT), "Escore a viga na concretagem ou reveja a protensão.");
                Add(topo ? "KP11" : "KP12", "Concretagem da capa", $"Compressão na concretagem da capa, {FibNm(topo)}", envC[iC] * 10, -0.6 * c.Fck, envC[iC] >= -0.6 * c.Fck * MPa, "MPa", iC, "≥",
                    "NBR 6118, 17.2.4.3 e NBR 9062", sc(iC), "Reveja a protensão.");
            }
            int iF = 0; double w = double.PositiveInfinity;
            for (int i = 1; i < NU; i++) { double rr = MRdC[i] / Math.Max(MsdCons(i), 1e-4); if (rr < w) { w = rr; iF = i; } }
            Add("KP13", "Concretagem da capa", "ELU na concretagem: MSd ≤ MRd da seção pré-moldada", MsdCons(iF) / 100, MRdC[iF] / 100, MsdCons(iF) <= MRdC[iF], "kN·m", iF, "≤",
                "NBR 6118, Tabela 11.1 (γg = 1,3; γq = 1,2)", $"Md = 1,3·(Mg1 + Mg,laje) + 1,2·Mq,constr = {N(MsdCons(iF) / 100, "0.0")} kN·m", "Escore a viga ou aumente a armadura.", "0.0");
        }
        // serviço pelo nível de protensão (Tabela 13.4)
        var combosEls = c.Nivel == 3 ? new[] { (CombinacaoProtensao.Rara, "F"), (CombinacaoProtensao.Frequente, "D") }
                      : c.Nivel == 2 ? new[] { (CombinacaoProtensao.Frequente, "F"), (CombinacaoProtensao.QuasePermanente, "D") }
                      : new[] { (CombinacaoProtensao.Frequente, "W") };
        string CNome(CombinacaoProtensao cb) => cb == CombinacaoProtensao.Rara ? "rara" : cb == CombinacaoProtensao.Frequente ? "frequente" : "quase permanente";
        double Psi(CombinacaoProtensao cb) => cb == CombinacaoProtensao.Rara ? 1 : cb == CombinacaoProtensao.Frequente ? psi1 : psi2;
        string SolEls(CombinacaoProtensao cb, int i) =>
            $"P∞ = {N(PInf[i], "0")} kN; Mg = {N((Mg1[i] + MgL[i] + Mg2[i]) / 100, "0.0")} kN·m; ψ·Mq = {N(Psi(cb))} × {N(Mq[i] / 100, "0.0")} kN·m ({Xs(i)})";
        foreach (var (cb, tp) in combosEls)
            foreach (bool topo in new[] { true, false })
            {
                var a = EnvT(cb, t => topo ? t.Topo : t.Base);
                int iT = Ext(a, true);
                if (tp == "F")
                    Add(topo ? "KP14" : "KP15", "Serviço", $"ELS-F ({CNome(cb)}): tração no {FibNm(topo)} ≤ α·fctk,inf", a[iT] * 10, fctf * 10, a[iT] <= fctf, "MPa", iT, "≤",
                        "NBR 6118, 13.4.2 e Tabela 13.4", SolEls(cb, iT), "Aumente a protensão (ou a altura da viga).");
                else if (tp == "D")
                    Add(topo ? "KP16" : "KP17", "Serviço", $"ELS-D ({CNome(cb)}): sem tração no {FibNm(topo)}", a[iT] * 10, 0, a[iT] <= 0.0005, "MPa", iT, "≤",
                        "NBR 6118, 13.4.2 e Tabela 13.4", SolEls(cb, iT), "Aumente a protensão.");
            }
        if (c.Nivel >= 2)
        {
            var cc = new List<(CombinacaoProtensao Cb, double Lv, double LvL)>
            {
                (CombinacaoProtensao.QuasePermanente, -0.45 * c.Fck, -0.45 * c.FckL), (CombinacaoProtensao.Frequente, -0.6 * c.Fck, -0.6 * c.FckL),
            };
            if (c.Nivel == 3) cc.Add((CombinacaoProtensao.Rara, -0.6 * c.Fck, -0.6 * c.FckL));
            foreach (var (cb, lv, lvL) in cc)
                foreach (int fib in comp ? new[] { 0, 1, 2 } : new[] { 0, 1 })
                {
                    var a = EnvC(cb, t => fib == 0 ? t.Topo : fib == 1 ? t.Base : t.TopoCapa);
                    int iC = Ext(a, false); double l = fib == 2 ? lvL : lv;
                    Add("KP18", "Serviço", $"Compressão ({CNome(cb)}), {(fib == 0 ? "topo da viga" : fib == 1 ? "base da viga" : "topo da capa")}", a[iC] * 10, l, a[iC] * 10 >= l - 1e-6,
                        "MPa", iC, "≥", "NBR 6118, 17.2.4.4.1", SolEls(cb, iC), "Reveja a protensão ou a seção.");
                }
        }
        if (c.Nivel == 1)
        {
            if (nFalta > 0)
                Add("KP19", "Serviço", "Abertura de fissuras wk (frequente): não calculada em trecho fissurado", wkArr.Where(w => !double.IsNaN(w)).DefaultIfEmpty(0).Max(), 0.2, false, "mm", iW, "≤",
                    "NBR 6118, 17.3.3.2 e Tabela 13.4", "", "Confira a armadura aderente de controle da fissuração.", "0.00");
            else
                Add("KP19", "Serviço", "Abertura de fissuras wk (frequente)", wkCrit, 0.2, wkCrit <= 0.2 + 1e-9, "mm", iW, "≤", "NBR 6118, 17.3.3.2 e Tabela 13.4",
                    SolEls(CombinacaoProtensao.Frequente, iW) + (grW.Length > 0 ? "; controle: " + grW : ""), "Aumente a protensão ou a armadura passiva.");
        }
        {
            int iF = 0; double worst = double.PositiveInfinity;
            for (int i = 1; i < NU; i++) { double rr = MRd[i] / Math.Max(MSd[i], 1e-4); if (MSd[i] > 0 && rr < worst) { worst = rr; iF = i; } }
            Add("KP20", "Flexão (ELU)", "MSd ≤ MRd (cordoalhas com pré-alongamento + armadura passiva)" + (comp ? " — seção composta" : ""), MSd[iF] / 100, MRd[iF] / 100, MSd[iF] <= MRd[iF], "kN·m", iF, "≤",
                "NBR 6118, 17.2.2 e 17.2.4.2.1", $"Md = {N(MSd[iF] / 100, "0.0")} kN·m (envoltória: γg/1,0, γq/0, γp = 1,2/0,9 no hiperestático)", "Aumente a protensão ou a armadura passiva.", "0.0");
            Add("KP21", "Flexão (ELU)", "MRd ≥ Md,mín = 0,8·W0·fctk,sup (meio do vão)", MRd[iMid] / 100, Mmin / 100, MRd[iMid] >= Mmin, "kN·m", iMid, "≥",
                "NBR 6118, 17.3.5.2.1", $"W0 = {N(C.WiB, "0")} cm³; fctk,sup = {N(c.Fctksup)} MPa", "Aumente a armadura passiva.", "0.0");
            double need = AsNec[iAs];
            var q = Add("KP22", "Flexão (ELU)", "Armadura passiva inferior ≥ As,nec (envoltória do ELU, construção e Md,mín)", pas.As, double.IsInfinity(need) ? double.NaN : need,
                double.IsInfinity(need) ? false : pas.As >= need - 0.01, "cm²", iAs, double.IsInfinity(need) ? "seção insuficiente" : "≥", "NBR 6118, 17.2.2 e 17.3.5.2.1",
                $"Md = {N(MSd[iAs] / 100, "0.0")} kN·m ({Xs(iAs)})", "Aumente a armadura inferior (ou a protensão).");
            double xdLim = c.Fck <= 50 ? 0.45 : 0.35;
            if (temNeg)
            {
                int iW2 = 0; double wR = double.PositiveInfinity;
                for (int i = 0; i < n; i++) if (MSdNeg[i] < 0) { double rr = MRdN[i] / -MSdNeg[i]; if (rr < wR) { wR = rr; iW2 = i; } }
                Add("KP23", "Flexão (ELU)", "Momento negativo: |MSd| ≤ MRd", -MSdNeg[iW2] / 100, MRdN[iW2] / 100, -MSdNeg[iW2] <= MRdN[iW2], "kN·m", iW2, "≤",
                    "NBR 6118, 17.2.2", $"Md− = {N(MSdNeg[iW2] / 100, "0.0")} kN·m (ligação semirrígida)", "Aumente a armadura superior (negativa).", "0.0");
                int iN = ArgMax(AsNecN); double needN = AsNecN[iN];
                Add("KP24", "Flexão (ELU)", "Momento negativo: armadura superior ≥ As,nec", pas.AsSup, double.IsInfinity(needN) ? double.NaN : needN, double.IsInfinity(needN) ? false : pas.AsSup >= needN - 0.01,
                    "cm²", iN, double.IsInfinity(needN) ? "seção insuficiente" : "≥", "NBR 6118, 17.2.2", $"Md− = {N(MSdNeg[iN] / 100, "0.0")} kN·m", "Aumente a armadura superior (negativa).");
                // a protensão comprime a zona comprimida do negativo: a ductilidade sai da seção com a menor folga
                Add("KP32", "Flexão (ELU)", "Ductilidade x/d no momento negativo", flexN[iW2].Xd, xdLim, flexN[iW2].Xd <= xdLim, "", iW2, "≤", "NBR 6118, 14.6.4.3",
                    $"Md− = {N(MSdNeg[iW2] / 100, "0.0")} kN·m", "Aumente a altura da viga ou diminua a armadura negativa (menos engastamento).", "0.000");
            }
            Add("KP25", "Flexão (ELU)", "Ductilidade x/d (meio do vão)", fMid.Xd, xdLim, fMid.Xd <= xdLim, "", iMid, "≤", "NBR 6118, 14.6.4.3",
                $"Md = {N(MSd[iMid] / 100, "0.0")} kN·m", "Aumente a altura da viga ou ponha armadura de compressão.", "0.000");
            // taxa mínima absoluta (17.3.5.2.1): conta a armadura aderente tracionada — a passiva inferior e as cordoalhas abaixo do centro de gravidade
            double apTr = Enumerable.Range(0, ng).Where(g => gs[g].Y < S.Yc).Sum(g => Af[g][iMid]), asTaxa = 0.0015 * S.A;
            Add("KP33", "Flexão (ELU)", "Taxa mínima de armadura de flexão: As + Ap ≥ 0,15 %·Ac (meio do vão)", pas.As + apTr, asTaxa, pas.As + apTr >= asTaxa - 0.005, "cm²",
                iMid, "≥", "NBR 6118, 17.3.5.2.1", $"As = {N(pas.As)} cm²; Ap = {N(apTr)} cm² (cordoalhas aderentes abaixo do centro de gravidade); Ac = {N(S.A, "0")} cm²",
                "Aumente a armadura passiva inferior.");
            int iV = Ext(VSd.Select((vv, i) => vv / VRd2[i]).ToArray(), true);
            Add("KP26", "Cisalhamento", "VSd ≤ VRd2 (bielas, com a menor largura ao longo de d)", VSd[iV], VRd2[iV], VSd[iV] <= VRd2[iV], "kN", iV, "≤", "NBR 6118, 17.4.2.2",
                $"Vd = {N(VSd[iV], "0.0")} kN (envoltória, com o hiperestático da protensão)", "Aumente a largura da alma.", "0.0");
        }
        // flechas: só no vão (as pontas além dos apoios são a distância ao eixo do apoio, não balanços)
        {
            int iT = -1, iQ = -1; double rT = -1, rQ = -1;
            for (int i = ia; i <= ib; i++)
            {
                double a1 = Math.Abs(m.FlechaInfinita[i]) / (lvao / 250), a2 = Math.Abs(m.FlechaVariavel[i]) / (lvao / 350);
                if (a1 > rT) { rT = a1; iT = i; }
                if (a2 > rQ) { rQ = a2; iQ = i; }
            }
            string dirT = m.FlechaInfinita[iT] < 0 ? " (para cima: contraflecha)" : "";
            Add("KP28", "Deformação", "Flecha total no tempo infinito, quase permanente" + dirT, Math.Abs(m.FlechaInfinita[iT]), lvao / 250, rT <= 1, "cm", iT, "≤",
                "NBR 6118, 17.3.2 e Tabela 13.3", $"PP + CP + ψ2·SC = {N(psi2)}·SC, com P∞; × (1 + φ) = {N(1 + c.PhiF)}", "Reveja a protensão ou a altura da viga.", "0.00");
            Add("KP29", "Deformação", "Flecha da carga variável", Math.Abs(m.FlechaVariavel[iQ]), lvao / 350, rQ <= 1, "cm", iQ, "≤", "NBR 6118, Tabela 13.3",
                "SC (característica)", "Aumente a rigidez da viga.", "0.00");
        }
        foreach (var (anc, esq, i) in new[] { (m.AncoragemE, true, ia), (m.AncoragemD, false, ib) })
        {
            var ext = esq ? c.E : c.D;
            if (ext.TemDente) continue;   // na ponta com dente a ancoragem é a do dente (K9 a K29)
            Add("KP31", "Ancoragem", $"Ancoragem no apoio {(esq ? "esquerdo" : "direito")}: As que chega ao apoio ≥ (Rst − Fp)/fyd", pas.As, anc.AsFalta, pas.As >= anc.AsFalta - 0.01, "cm²", i, "≥",
                "NBR 6118, 18.3.2.4 b e 9.4.5", $"Rst = (aℓ/d)·Vd = {N(anc.Rst, "0.0")} kN; cordoalhas aderentes ancoram Fp = {N(anc.Fp, "0.0")} kN", "Ponha grampos no apoio.");
        }
        return m;
    }

    internal sealed class Flex
    {
        public double MRd, X, Xd, SigP, DEff, FLaje;
        /// <summary>Tensão de cada camada no estado último (MPa): cordoalhas por grupo e a passiva no fim.</summary>
        public double[] SigCamadas;
    }

    // Momento hiperestático (kN·cm) e cortante (kN) da protensão no vão entre xa e xb com molas pelo αR: compatibilidade das rotações
    // nas pontas sob a curvatura imposta Mp = −P·e (o EI some, pois a mola é definida pelo αR com a mesma rigidez da barra).
    private static (double[] M, double[] V) Hiperestatico(double[] x, double[] pe, double xa, double xb, double alfaE, double alfaD)
    {
        int n = x.Length;
        var M = new double[n]; var V = new double[n];
        if (alfaE <= 0 && alfaD <= 0) return (M, V);
        double l = xb - xa, IA = 0, IB = 0;
        double Mp(double xx) => -ResultadoProtensao.Valor(x, pe, xx);
        const int K = 400;
        for (int j = 0; j < K; j++)
        {
            double x0 = xa + l * j / K, x1 = xa + l * (j + 1) / K, xm = (x0 + x1) / 2, ksi = (xm - xa) / l, mp = Mp(xm), dx = x1 - x0;
            IA += mp * (1 - ksi) * dx; IB += mp * ksi * dx;
        }
        // [ℓ/(3αA)  ℓ/6 ] [MA]   [−IA]
        // [ℓ/6   ℓ/(3αB)] [MB] = [−IB]   (αR = 0: M = 0; αR = 1: engaste)
        double ma, mb;
        if (alfaE <= 0) { ma = 0; mb = -IB / (l / (3 * alfaD)); }
        else if (alfaD <= 0) { mb = 0; ma = -IA / (l / (3 * alfaE)); }
        else
        {
            double a11 = l / (3 * Math.Min(1, alfaE)), a22 = l / (3 * Math.Min(1, alfaD)), a12 = l / 6, det = a11 * a22 - a12 * a12;
            ma = (-IA * a22 + IB * a12) / det; mb = (-IB * a11 + IA * a12) / det;
        }
        for (int i = 0; i < n; i++)
            if (x[i] >= xa - 1e-6 && x[i] <= xb + 1e-6) { double ksi = (x[i] - xa) / l; M[i] = ma * (1 - ksi) + mb * ksi; V[i] = (mb - ma) / l; }
        return (M, V);
    }

    // Flecha (cm, para baixo +) pela integração dupla da curvatura (1/cm), corrigida para zero nos dois apoios.
    private static double[] Integrar(double[] x, double[] kap, int ia, int ib)
    {
        int n = x.Length;
        var th = new double[n]; var a = new double[n];
        for (int i = 1; i < n; i++) { double dx = x[i] - x[i - 1]; th[i] = th[i - 1] - 0.5 * (kap[i] + kap[i - 1]) * dx; a[i] = a[i - 1] + 0.5 * (th[i] + th[i - 1]) * dx; }
        double a1 = a[ia], a2 = a[ib], x1 = x[ia], x2 = x[ib];
        for (int i = 0; i < n; i++) a[i] -= a1 + (a2 - a1) * (x[i] - x1) / (x2 - x1);
        return a;
    }

    private static void Interpolar(List<(int I, double V)> s, double[] o)
    {
        s = s.OrderBy(q => q.I).ToList();
        for (int k = 0; k + 1 < s.Count; k++)
        {
            var (i0, f0) = s[k]; var (i1, f1) = s[k + 1];
            for (int i = i0; i <= i1; i++)
                o[i] = !double.IsInfinity(f0) && !double.IsInfinity(f1) ? f0 + (f1 - f0) * (i1 > i0 ? (double)(i - i0) / (i1 - i0) : 0) : double.PositiveInfinity;
        }
    }

    private static int ArgMax(double[] a) { int b = 0; for (int i = 1; i < a.Length; i++) if (a[i] > a[b]) b = i; return b; }

    private static double[][] Matriz(int ng, int n) => Enumerable.Range(0, ng).Select(_ => new double[n]).ToArray();

    // Eliminação de Gauss com pivoteamento parcial (sistema pequeno: um por grupo de cordoalhas).
    private static double[] Resolver(double[,] a, double[] b)
    {
        int n = b.Length;
        var m = (double[,])a.Clone(); var r = (double[])b.Clone();
        for (int c = 0; c < n; c++)
        {
            int p = c; for (int i = c + 1; i < n; i++) if (Math.Abs(m[i, c]) > Math.Abs(m[p, c])) p = i;
            if (p != c) { for (int j = 0; j < n; j++) { double t = m[c, j]; m[c, j] = m[p, j]; m[p, j] = t; } double tr = r[c]; r[c] = r[p]; r[p] = tr; }
            double piv = m[c, c];
            if (Math.Abs(piv) < 1e-30) continue;
            for (int i = c + 1; i < n; i++)
            {
                double f = m[i, c] / piv; if (f == 0) continue;
                for (int j = c; j < n; j++) m[i, j] -= f * m[c, j];
                r[i] -= f * r[c];
            }
        }
        var x = new double[n];
        for (int i = n - 1; i >= 0; i--)
        {
            double s = r[i]; for (int j = i + 1; j < n; j++) s -= m[i, j] * x[j];
            x[i] = Math.Abs(m[i, i]) < 1e-30 ? 0 : s / m[i, i];
        }
        return x;
    }
}
