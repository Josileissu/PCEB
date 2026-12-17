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
// Aqui ficam os dados comuns (materiais, seção, grupos) e a envoltória dos modelos; cada modelo de ligação é calculado
// pelo CalculoModeloProtensao (pasta Modelo, um arquivo por assunto), com as contas puras em Calculo/Contas.
// =====================================================================================================================

public static class CalculoProtensao
{
    internal static string N(double x, string f = "0.##") => Fmt.Virgula(x, f);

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
        var r = new ResultadoProtensao { Passiva = passiva, Entrada = ep };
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
            double psi1000Ini = TabelasProtensao.Psi1000(s1 / fptk, ep.RelaxacaoBaixa) / 100, fatorIdade = Math.Pow(Math.Max(1, ep.IdadeProtensaoDias) / 41.67, 0.15);
            gp.PsiTj = psi1000Ini * fatorIdade;
            gp.SigmaAposAcomodacao = s1; gp.Psi1000Inicial = psi1000Ini; gp.FatorIdade = fatorIdade;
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
        foreach (var sol in modelos) r.Modelos.Add(new CalculoModeloProtensao(ctx, sol).Executar());

        // ---------------- envoltórias e verificações (a pior entre os modelos) ----------------
        r.AsPassivaNec = r.Modelos.Max(m => m.AsNec.Where(a => !double.IsNaN(a)).DefaultIfEmpty(0).Max());
        r.AsAtoBase = r.Modelos.Max(m => m.AsAtoBase.Max());
        r.AsAtoTopo = r.Modelos.Max(m => m.AsAtoTopo.Max());
        r.AsNegNec = r.Modelos.Max(m => m.AsNecNeg == null ? 0 : m.AsNecNeg.Where(a => !double.IsNaN(a)).DefaultIfEmpty(0).Max());
        r.AsCompNec = r.Modelos.Max(m => m.AsCompNec.Where(a => !double.IsNaN(a)).DefaultIfEmpty(0).Max());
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
            var pior = grp.OrderByDescending(i => i.Ok == false ? 1 : 0).ThenByDescending(i => i.Utilizacao)
                .ThenByDescending(i => double.IsNaN(i.Limite) && !double.IsNaN(i.Valor) ? i.Valor : 0).First();   // sem limite (KP24 na capa, D73): a maior área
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
        // D73: no limite, com as casas que decidem
        var (tv, tl) = ToleranciaVerificacao.Textos(i.Valor, i.Limite, i.Formato);
        return new ResultadoVerificacao
        {
            Codigo = i.Codigo, Grupo = "Protensão — " + i.Grupo, Descricao = i.Descricao,
            Valor = (double.IsNaN(i.Valor) ? "—" : tv + u) + onde,
            Limite = double.IsNaN(i.Limite) ? i.Sentido : $"{i.Sentido} {tl}{u}".Trim(),
            Situacao = i.Ok == true ? SituacaoVerificacao.Ok : i.Ok == false ? SituacaoVerificacao.NaoAtende : SituacaoVerificacao.Conferir,
            Referencia = i.Referencia, Solicitacao = i.Solicitacao, Dica = i.Ok == true ? "" : i.Dica, Uso = i.Uso,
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
}
