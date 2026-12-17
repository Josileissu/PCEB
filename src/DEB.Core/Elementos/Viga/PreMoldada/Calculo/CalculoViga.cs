using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Cálculo da viga pré-moldada de concreto armado biapoiada (D40, 22/11/2026), sem protensão: esforços pelas cargas digitadas,
/// ELU de flexão (NBR 6118 17.2) e de cisalhamento (modelo I, 17.4.2.2), armadura mínima (17.3.5.2), pele (17.3.5.2.3), ancoragem no
/// apoio (18.3.2.4), dente Gerber (NBR 9062 7.4, tirante pelo consolo 7.3 e suspensão), içamento (momento negativo nas alças), ELS de
/// flecha (17.3.2.1, Branson + fluência) e de abertura de fissuras (17.3.3.2). Devolve a armadura PROPOSTA nos valores do template
/// (longitudinais, estribos e zonas), a memória de cálculo e as verificações (códigos K) para o relatório (D37).
/// O padrão do escritório (valores de partida) é o mínimo: a proposta não afrouxa espaçamentos nem tira barras do padrão.
/// </summary>
public static class CalculoViga
{
    public static readonly double[] BitolasLong = { 10, 12.5, 16, 20, 25, 32 };
    public static readonly double[] BitolasEst = { 5, 6.3, 8, 10, 12.5 };
    public static readonly double[] BitolasPele = { 8, 10, 12.5 };

    internal static string N(double x, string f = "0.##") => Fmt.Virgula(x, f);
    internal static double A(double phiMm) => Math.PI * phiMm * phiMm / 400;   // cm²

    /// <summary>Distância da ponta ao eixo do apoio (cm) quando não foi digitada: o furo do pino; sem furo, o meio do dente; ponta reta, 10 cm.</summary>
    public static double ApoioAutomatico(ExtremidadeViga x) =>
        x.Furos > 0 && x.DistFuro > 0 ? x.DistFuro : x.TemDente ? x.CompDente / 2 : 10;

    /// <param name="analise">Análise da viga (D51, CAD): a envoltória dos modelos rotulado e semirrígido dá Md (positivo e negativo), Vd e
    /// as reações; os apoios são os dela. Null = biapoiada pelas cargas (o cálculo do Revit, D40).</param>
    /// <param name="protensao">Parâmetros da protensão (só com "Protendida" = Sim no template); null = os de partida.</param>
    /// <param name="secao">Seção do vão como polígono (D57): o concreto armado integra o polígono em faixas b(z) (flexão, bw do cortante,
    /// estádio II, torção). Null = a alma b × h do template (o cálculo de antes; a retangular dá exatamente os mesmos números).</param>
    public static ResultadoCalculoViga Calcular(ValoresTemplate v, CargasViga cargas, CoeficientesViga k = null, IReadOnlyList<TipoDente> catalogo = null,
        ResultadoAnaliseViga analise = null, EntradaProtensao protensao = null, SecaoViga secao = null)
    {
        var c = new ContextoCalculoViga(v, cargas, k, catalogo, analise, protensao, secao);
        PassoGeometriaCargas.Executar(c);       // 1. geometria, apoios e cargas
        PassoProtensao.PrimeiraPassada(c);      // protensão (D55) com a armadura passiva do padrão
        PassoEsforcos.Executar(c);              // 2. esforços de cálculo (ELU)
        PassoFlexao.Executar(c);                // 3. flexão: armadura inferior
        PassoFlexaoObliqua.Executar(c);         // 3b. flexão oblíqua (D57)
        PassoIcamento.Executar(c);              // 4. içamento (alças) e armadura superior
        PassoProtensao.ComArmaduraProposta(c);  // protensão com a armadura proposta
        PassoTorcao.Preparar(c);                // torque e seção vazada equivalente (as verificações ficam no passo 10)
        PassoCisalhamento.Executar(c);          // 5. cisalhamento: estribos (modelo I)
        PassoNegativa.Executar(c);              // 5b. armadura negativa nas pontas (D51)
        PassoConsoloLateral.Executar(c);        // 5d. consolo lateral para outra viga
        PassoAbaConsolo.Executar(c);            // 5c. aba de laje como consolo corrido
        PassoAncoragem.Executar(c);             // 6. ancoragem no apoio (pontas retas)
        PassoDenteGerber.Executar(c);           // 7. dentes Gerber (NBR 9062, 7.3 e 7.4)
        PassoPele.Executar(c);                  // 8. pele
        PassoServico.Executar(c);               // 9. ELS: flecha e fissuras
        PassoTorcao.Executar(c);                // 10. torção
        PassoInterfaceCapa.Executar(c);         // 11. ligação viga–capa: cisalhamento na interface
        PassoInterfaceCapa.Ressalto(c);         // 12. ressalto
        PassoEstabilidadeLateral.Executar(c);   // 13. estabilidade lateral (NBR 9062, 6.1.6)
        Solicitacoes(c.R, c.Cargas, c.Coef);
        PassoProtensao.Juntar(c);
        PassoRigidezLigacao.Executar(c);        // 5e. αR pela armadura da capa (D76; NBR 9062, 5.1.2.10) — depois da KP24 da protendida
        PassoNegativaCapa.Executar(c);          // 5f. negativa na capa: barras, comprimento e My,lim (D79)
        c.R.Proposta = Aplicar(v, c.R, c.Padrao);   // proposta nos valores do template
        c.R.Contexto = c;                           // D74: o campo de tensões refaz as contas por seção com as mesmas funções
        return c.R;
    }

    /// <summary>
    /// Escreve em cada verificação a solicitação que ela considerou (carga, força, cortante, momento, torção), para o relatório e a
    /// memória mostrarem de onde saiu o número (pedido do usuário, 26/11/2026). As regras de detalhe ficam sem solicitação.
    /// </summary>
    private static void Solicitacoes(ResultadoCalculoViga r, CargasViga cargas, CoeficientesViga k)
    {
        double vdMax = Math.Max(r.VdE, r.VdD), meio = r.L / 2;
        string md = $"Md = {N(r.MdMax, "0.0")} kN·m (x = {N(r.XMdMax, "0")} cm)";
        string vd = Math.Abs(r.VdE - r.VdD) < 0.05 ? $"Vd = {N(vdMax, "0.0")} kN" : $"Vd = {N(r.VdE, "0.0")} kN (esq.) e {N(r.VdD, "0.0")} kN (dir.)";
        string td = r.TdMax > 0 ? $"Td = {N(r.TdMax, "0.00")} kN·m" : "";
        string servico = $"g = {N(r.G1 + r.GCapa + cargas.G + cargas.GAba)} kN/m (peso próprio {N(r.G1 + r.GCapa)} + permanentes {N(cargas.G + cargas.GAba)}); q = {N(cargas.Q + cargas.QAba)} kN/m" +
                         (cargas.Concentradas.Count > 0 ? $"; {cargas.Concentradas.Count} carga(s) concentrada(s): G = {N(cargas.Concentradas.Sum(c => c.G), "0.0")} kN, Q = {N(cargas.Concentradas.Sum(c => c.Q), "0.0")} kN" : "");
        string Junta(params string[] p) => string.Join("; ", p.Where(x => !string.IsNullOrEmpty(x)));
        foreach (var x in r.Verificacoes)
        {
            bool esq = x.Descricao.Contains("esquerd") || x.Grupo.EndsWith(" E"), dir = x.Descricao.Contains("direit") || x.Grupo.EndsWith(" D");
            double vdLado = esq ? r.VdE : dir ? r.VdD : vdMax;
            string doLado = esq ? " (esq.)" : dir ? " (dir.)" : "";
            switch (x.Codigo)
            {
                case "K1": case "K2": case "K3": x.Solicitacao = md; break;
                case "K4": x.Solicitacao = $"peso próprio g1 = {N(r.G1)} kN/m (içamento, γ = {N(k.GamaG)})"; break;
                case "K5": case "K7": x.Solicitacao = vd; break;
                case "K47": x.Solicitacao = $"Vd = {N(Math.Max(r.VdTransE, r.VdTransD), "0.0")} kN (PP + capa fresca + laje)"; break;
                case "K6": x.Solicitacao = Junta(vd, td); break;
                case "K8": x.Solicitacao = $"Vd = {N(vdLado, "0.0")} kN{doLado}"; break;
                case "K9": case "K10": case "K11": case "K27": case "K28": case "K29": case "K42": case "K43": case "K44": case "K45": case "K46":
                    x.Solicitacao = $"Fd = Vd = {N(vdLado, "0.0")} kN{doLado}"; break;
                case "K12": x.Solicitacao = servico + $" — quase permanente (ψ2 = {N(k.Psi2)})"; break;
                case "K13": x.Solicitacao = servico + $" — frequente (ψ1 = {N(k.Psi1)})"; break;
                case "K14": case "K15": case "K16": case "K17": case "K18": case "K19": x.Solicitacao = Junta(vd, td); break;
                case "K21": x.Solicitacao = Junta(md, td); break;
                case "K22": case "K23":
                {
                    var pts = r.DiagramaNegativo.Where(p => esq ? p.X <= meio : !dir || p.X >= meio).ToList();
                    if (pts.Count > 0) x.Solicitacao = $"Md− = {N(pts.Min(p => p.Md), "0.0")} kN·m{doLado}";
                    break;
                }
                case "K24": case "K25": case "K26":
                    x.Solicitacao = $"Fd = {N(r.FdAba, "0.0")} kN/m por lado (carga na aba: g = {N(cargas.GAba)} kN/m, q = {N(cargas.QAba)} kN/m)"; break;
                case "K30": case "K31": case "K32": x.Solicitacao = $"Fd = {N(r.FdConsolo, "0.0")} kN (reação no consolo)"; break;
                case "K33": case "K34": x.Solicitacao = vd; break;
            }
        }
    }

    /// <summary>α do momento de fissuração (NBR 6118, 17.3.1): 1,2 nas seções T ou duplo T, 1,3 nas I ou T invertido, 1,5 nas retangulares.</summary>
    public static double FatorMr(SecaoViga s) => s == null ? 1.5 : s.Familia switch
    {
        FamiliaSecaoViga.T or FamiliaSecaoViga.TercaT => 1.2,
        FamiliaSecaoViga.I or FamiliaSecaoViga.TInvertido => 1.3,
        FamiliaSecaoViga.Retangular or FamiliaSecaoViga.Trapezoidal => 1.5,
        _ => 1.2,
    };

    /// <summary>Copia os valores e troca a armadura pela proposta (longitudinais, estribos, zonas, contraflecha, Vd/VRd2 das verificações).</summary>
    public static ValoresTemplate Aplicar(ValoresTemplate v, ResultadoCalculoViga r, List<LinhaLongViga> padrao)
    {
        var p = new ValoresTemplate();
        foreach (var kv in v.Todos) p[kv.Key] = kv.Value;
        var linhas = new List<string[]>();
        var infPad = v.Tabela("Longitudinais").FirstOrDefault(l => ValoresTemplate.Celula(l, 0).Equals(TemplateVigaPreMoldada.FInferior, StringComparison.OrdinalIgnoreCase));
        string dobE = infPad != null ? ValoresTemplate.Celula(infPad, 4) : "0", dobD = infPad != null ? ValoresTemplate.Celula(infPad, 5) : "0";
        bool informada = v.SimNao(TemplateVigaPreMoldada.ParLongInformada);   // D84: inferior, superior e pele ficam como digitadas
        if (r.Inferior != null && !informada)
        {
            linhas.Add(new[] { TemplateVigaPreMoldada.FInferior, r.Inferior.N1.ToString(), Fmt.N(r.Inferior.Bitola), "1", dobE, dobD, "", "" });
            if (r.Inferior.N2 > 0) linhas.Add(new[] { TemplateVigaPreMoldada.FInferior, r.Inferior.N2.ToString(), Fmt.N(r.Inferior.Bitola), "2", dobE, dobD, "", "" });
        }
        else linhas.AddRange(v.Tabela("Longitudinais").Where(l => ValoresTemplate.Celula(l, 0).Equals(TemplateVigaPreMoldada.FInferior, StringComparison.OrdinalIgnoreCase)));
        bool supTrocada = false;
        // D86: protendida com 2º estágio — a superior proposta vai no topo da peça (liga a opção; sem linha "Superior" na lista, cria)
        if (r.SuperiorNaPecaProposta && !informada)
        {
            p[TemplateVigaPreMoldada.ParSupNaPeca] = "Sim";
            if (r.Superior.N > 0 && !v.Tabela("Longitudinais").Any(l => ValoresTemplate.Celula(l, 0).Equals(TemplateVigaPreMoldada.FSuperior, StringComparison.OrdinalIgnoreCase)))
            {
                linhas.Add(new[] { TemplateVigaPreMoldada.FSuperior, r.Superior.N.ToString(), Fmt.N(r.Superior.Bitola), "1", "0", "0", "", "" });
                supTrocada = true;
            }
        }
        foreach (var l in v.Tabela("Longitudinais"))
        {
            string f = ValoresTemplate.Celula(l, 0);
            if (f.Equals(TemplateVigaPreMoldada.FInferior, StringComparison.OrdinalIgnoreCase) || f.Equals(TemplateVigaPreMoldada.FPele, StringComparison.OrdinalIgnoreCase)) continue;
            // com a análise, as negativas são as calculadas (as do template saem)
            if (r.ModelosAnalise != null && f.Equals(TemplateVigaPreMoldada.FNegativa, StringComparison.OrdinalIgnoreCase)) continue;
            if (f.Equals(TemplateVigaPreMoldada.FSuperior, StringComparison.OrdinalIgnoreCase) && r.Superior.N > 0 && !supTrocada && !informada)
            {
                double asPad = ValoresTemplate.NumeroCelula(l, 1) * A(ValoresTemplate.NumeroCelula(l, 2));
                if (r.Superior.N * A(r.Superior.Bitola) > asPad + 1e-9)
                {
                    var nl = (string[])l.Clone();
                    if (nl.Length < 8) Array.Resize(ref nl, 8);
                    nl[1] = r.Superior.N.ToString(); nl[2] = Fmt.N(r.Superior.Bitola);
                    if (nl.Length > 8) nl[8] = "1";   // a proposta é de barras soltas (D63, item 4)
                    linhas.Add(nl.Select(c => c ?? "").ToArray());
                    supTrocada = true;
                    continue;
                }
            }
            linhas.Add(l);
        }
        foreach (var ng in r.Negativas)
            linhas.Add(new[] { TemplateVigaPreMoldada.FNegativa, ng.N.ToString(), Fmt.N(ng.Bitola), ng.Camada.ToString(), "0", "0", Fmt.N(ng.Ini), Fmt.N(ng.Fim) });
        if (informada) linhas.AddRange(v.Tabela("Longitudinais").Where(l => ValoresTemplate.Celula(l, 0).Equals(TemplateVigaPreMoldada.FPele, StringComparison.OrdinalIgnoreCase)));
        else if (r.Pele.NPorFace > 0) linhas.Add(new[] { TemplateVigaPreMoldada.FPele, r.Pele.NPorFace.ToString(), Fmt.N(r.Pele.Bitola), "1", "0", "0", "", "" });
        p["Longitudinais"] = ValoresTemplate.JuntarTabela(linhas);
        // D79: a negativa da capa (obra) por ponta, para o desenho tracejado na elevação
        if (r.NegativasNaCapaBarras.Count > 0)
            p[TemplateVigaPreMoldada.ParNegCapa] = ValoresTemplate.JuntarTabela(r.NegativasNaCapaBarras.Select(q =>
                new[] { q.Lado == "esquerda" ? "E" : "D", q.N.ToString(), Fmt.N(q.Phi), Fmt.N(q.Comprimento), Fmt.N(q.Avanco) }).ToList());
        if (r.EstBitola > 0)
        {
            p["EstBitola"] = Fmt.N(r.EstBitola);
            p["EstEspPonta"] = Fmt.N(r.EspPonta);
            p["EstEspVao"] = Fmt.N(r.EspVao);
            p["EstZonaPonta"] = Fmt.N(r.ZonaPonta);
        }
        if (r.EspNervuraProposta > 0) p[TemplateVigaPreMoldada.ParNervEstEsp] = Fmt.N(r.EspNervuraProposta);   // D70: o espaçamento próprio da nervura
        if (r.AbaEstBitola > 0) { p["AbaEstBitola"] = Fmt.N(r.AbaEstBitola); p["AbaEstEsp"] = Fmt.N(r.AbaEstEsp); }
        if (r.ConsoloSuspQtd > 0) p["ConsoloSuspQtd"] = r.ConsoloSuspQtd.ToString();
        if (r.DenteE != null) p["ExtE"] = r.DenteE;
        if (r.DenteD != null) p["ExtD"] = r.DenteD;
        if (r.Contraflecha > 0) p["Contraflecha"] = Fmt.N(r.Contraflecha);
        p[ChaveVdVRd2] = Fmt.N(r.VdSobreVRd2, "0.####");
        p[ChaveVdE] = Fmt.N(r.VdE, "0.##");
        p[ChaveVdD] = Fmt.N(r.VdD, "0.##");
        return p;
    }

    /// <summary>Valor oculto do template: Vd/VRd2 do cálculo (as verificações V6/V7 deixam de ser "Conferir").</summary>
    public const string ChaveVdVRd2 = "CalcVdVRd2";
    /// <summary>Valores ocultos: Vd (kN) junto a cada apoio — o Fd das regras do dente (D7).</summary>
    public const string ChaveVdE = "CalcVdE", ChaveVdD = "CalcVdD";

    /// <summary>Passa do limite superior, com a tolerância única das verificações (D73, <see cref="ToleranciaVerificacao"/>).</summary>
    internal static bool Excede(double valor, double limite) => ToleranciaVerificacao.Excede(valor, limite);

    /// <summary>Fica abaixo do limite inferior, com a tolerância única das verificações (D73).</summary>
    internal static bool Falta(double valor, double limite) => ToleranciaVerificacao.Falta(valor, limite);

    /// <summary>Valor e limite em texto, com as casas que decidem quando saem iguais (D73).</summary>
    internal static (string V, string L) VL(double valor, double limite, string f = "0.##") => ToleranciaVerificacao.Textos(valor, limite, f);

    internal static ResultadoVerificacao K(string cod, string grupo, string desc, string valor, string limite, bool falha, string refer,
        SituacaoVerificacao seFalha = SituacaoVerificacao.NaoAtende, string dica = "") => new ResultadoVerificacao
    {
        Codigo = cod, Grupo = "Cálculo — " + grupo, Descricao = desc, Valor = valor, Limite = limite, Referencia = refer,
        Situacao = falha ? seFalha : SituacaoVerificacao.Ok, Dica = falha ? dica : "",
    };
}
