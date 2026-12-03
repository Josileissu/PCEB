using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 1: geometria, apoios e cargas (valores característicos), peso próprio, estáticas e reações.</summary>
internal static class PassoGeometriaCargas
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R;
        r.L = c.L; r.B = c.B; r.H = c.H; r.Capa = c.Capa;
        r.SecaoDescricao = c.Secao?.Descricao ?? $"retangular {N(c.B, "0.#")} × {N(c.H, "0.#")}";
        r.SecaoPoligonal = c.DoPoligono;
        Apoios(c);
        CapaEPesoProprio(c);
        CargasEEstaticas(c);
        Reacoes(c);
        Memoria(c);
    }

    private static void Apoios(ContextoCalculoViga c)
    {
        var r = c.R; var cargas = c.Cargas; var analise = c.Analise;
        r.ApoioE = analise != null ? analise.ApoioE : cargas.ApoioE > 0 ? cargas.ApoioE : ApoioAutomatico(c.ExtremidadeE);
        r.ApoioD = analise != null ? analise.ApoioD : cargas.ApoioD > 0 ? cargas.ApoioD : ApoioAutomatico(c.ExtremidadeD);
        c.Xa = r.ApoioE; c.Xb = c.L - r.ApoioD;
    }

    private static void CapaEPesoProprio(ContextoCalculoViga c)
    {
        var r = c.R;
        double b = c.B, h = c.H, L = c.L, capa = c.Capa, gc = c.PesoEspecifico;
        // composta com a capa (2º estágio): a mesa colaborante da NBR 6118 (14.6.2.2, D63 item 11) — T com abas de laje dos dois
        // lados, L com laje de um lado (aba ou ressalto), retangular sem laje lateral; a = o vão de cálculo (biapoiada)
        // a = ℓ × o fator da opção da viga; seção poligonal (I, calha, terça, vértices): a capa no topo do polígono (ajuste de 01/12/2026)
        c.CapaSecao = c.DeGerador
            ? TemplateVigaPreMoldada.CapaPoligono(c.V, c.Secao, L, c.ExtremidadeE, c.ExtremidadeD, r.Vao)
            : TemplateVigaPreMoldada.LerCapa(c.V, b, L, c.ExtremidadeE, c.ExtremidadeD, c.Aba, c.Ressalto, r.Vao);
        c.LarguraCapa = c.DeGerador || c.CapaSecao.ComNervura ? c.CapaSecao.Bf : c.LarguraTopo + c.CapaSecao.B1E + c.CapaSecao.B1D;
        // D70: com a nervura (h,laje > 0), b,2ºestágio × h,laje e a mesa bf × e,laje; sem ela, a capa bf × e,laje como antes
        c.SecaoComposta = capa <= 0 ? c.SecaoPeca
            : c.CapaSecao.ComNervura ? new ConcretoArmadoSecao(c.SecaoPeca.Secao, c.CapaSecao.Camadas(c.LarguraCapa))
            : new ConcretoArmadoSecao(c.SecaoPeca.Secao, capa, c.LarguraCapa);
        r.CapaSecao = c.CapaSecao; r.LarguraCapa = capa > 0 ? c.LarguraCapa : 0;
        c.Volume = TemplateVigaPreMoldada.Volume(b, h, L, c.ExtremidadeE, c.ExtremidadeD) + c.Aba.VolumeCm3 / 1e6 + c.Ressalto.VolumeCm3(L) / 1e6;   // m³
        // com a análise, o peso próprio é o dela (o mesmo volume; com a seção do vão poligonal, o do polígono — D56)
        r.G1 = c.Analise != null ? c.Analise.PPViga : c.Volume * gc / (L / 100);
        // peso do 2º estágio sobre a viga: sem laje, a capa na largura do topo; com a nervura (D70), a nervura e a capa sobre ela
        // (b,2ºestágio × (h,laje + e,laje)); a capa sobre a laje é carga da laje
        r.GCapa = capa <= 0 ? 0 : c.CapaSecao.ComNervura ? c.CapaSecao.BNervura * capa / 1e4 * gc : c.LarguraTopo * capa / 1e4 * gc;
        if (capa > 0) foreach (var a in c.CapaSecao.Avisos) if (!r.Avisos.Contains(a)) r.Avisos.Add(a);
    }

    private static void CargasEEstaticas(ContextoCalculoViga c)
    {
        var r = c.R; var cargas = c.Cargas; var aba = c.Aba;
        double L = c.L, xa = c.Xa, xb = c.Xb;
        // carga da laje na aba (por lado): entra nas verticais como distribuída no comprimento todo (a favor da segurança quando a
        // aba é parcial) e gera a torção do passo 10
        c.LadosAba = aba.Existe ? aba.Lados : 0;
        if (!aba.Existe && (cargas.GAba > 0 || cargas.QAba > 0))
            r.Avisos.Add("Há carga na aba, mas a viga não tem aba no template: a carga entrou como vertical no eixo, sem torção — conferir.");
        c.NAba = aba.Existe ? c.LadosAba : 1;
        c.GTotal = r.G1 + r.GCapa + cargas.G + c.NAba * cargas.GAba;   // kN/m
        c.QTotal = cargas.Q + c.NAba * cargas.QAba;
        c.ConcentradasG = cargas.Concentradas.Select(p => (p.X, p.G)).ToList();
        c.ConcentradasQ = cargas.Concentradas.Select(p => (p.X, p.Q)).ToList();
        c.EstaticaG = new EstaticaViga(L, xa, xb, c.GTotal / 100, c.ConcentradasG);
        c.EstaticaQ = new EstaticaViga(L, xa, xb, c.QTotal / 100, c.ConcentradasQ);
        // 1º estágio (peça sozinha): todas as permanentes; com os estágios de construção (D57, NBR 9062 11.3 a), só o que chega antes da
        // solidarização com a capa: peso próprio, capa fresca e laje. As concentradas permanentes entram DEPOIS, na seção composta
        // (decisão do engenheiro, 27/11/2026)
        c.Estagios = cargas.Estagios && c.Capa > 0;
        c.GPrimeiroEstagio = c.Estagios ? r.G1 + r.GCapa + c.PesoLajeAntesDaCapa : c.GTotal;
        c.EstaticaPrimeiroEstagio = c.Estagios
            ? new EstaticaViga(L, xa, xb, c.GPrimeiroEstagio / 100)
            : new EstaticaViga(L, xa, xb, c.GPrimeiroEstagio / 100, c.ConcentradasG);
    }

    private static void Reacoes(ContextoCalculoViga c)
    {
        var r = c.R; var analise = c.Analise;
        r.RkE_G = c.EstaticaG.Ra; r.RkD_G = c.EstaticaG.Rb; r.RkE_Q = c.EstaticaQ.Ra; r.RkD_Q = c.EstaticaQ.Rb;
        if (analise != null)
        {
            // reações da análise: o maior dos modelos, G = PP + CP e Q = SC
            r.RkE_G = analise.Modelos.Max(m => m.Reacoes[CasoViga.PP].E + m.Reacoes[CasoViga.CP].E);
            r.RkD_G = analise.Modelos.Max(m => m.Reacoes[CasoViga.PP].D + m.Reacoes[CasoViga.CP].D);
            r.RkE_Q = analise.Modelos.Max(m => m.Reacoes[CasoViga.SC].E);
            r.RkD_Q = analise.Modelos.Max(m => m.Reacoes[CasoViga.SC].D);
            r.ModelosAnalise = string.Join(" + ", analise.Modelos.Select(m => m.Nome));
        }
    }

    private static void Memoria(ContextoCalculoViga c)
    {
        var r = c.R; var cargas = c.Cargas; var aba = c.Aba; var eg = c.EstaticaG; var eq = c.EstaticaQ;
        double b = c.B, h = c.H, L = c.L, capa = c.Capa, gc = c.PesoEspecifico, nAba = c.NAba;
        var m1 = new PassoMemoria { Titulo = "1. Geometria, apoios e cargas (valores característicos)" };
        m1.Linhas.Add($"Seção {N(b, "0.#")} × {N(h, "0.#")} cm" +
                      (capa > 0 && c.CapaSecao.ComNervura ? $" + 2º estágio de {N(capa, "0.#")} cm (nervura h,laje = {N(c.CapaSecao.HLaje, "0.#")} cm + capa e,laje = {N(c.CapaSecao.Espessura, "0.#")} cm)"
                       : capa > 0 ? $" + capa de {N(capa, "0.#")} cm (2º estágio)" : "") +
                      (c.DoPoligono ? "" : aba.Existe ? "; seção com aba: o cálculo usa a alma (b × h), a favor da segurança" : "") +
                      $"; comprimento L = {N(L, "0.#")} cm.");
        if (c.DoPoligono)
            m1.Linhas.Add($"Seção como polígono: {c.Secao.Descricao}; A = {N(c.SecaoPeca.Ac, "0.#")} cm², " +
                          $"CG a {N(c.Secao.CG.Z, "0.0")} cm do fundo, I = {N(c.Secao.Inercia, "0")} cm⁴ " +
                          "(integração no contorno); a flexão integra o bloco comprimido nas larguras b(z) (NBR 6118, 17.2.2).");
        m1.Linhas.Add($"Apoios: {N(r.ApoioE, "0.#")} cm da ponta esquerda e {N(r.ApoioD, "0.#")} cm da direita" +
                      (cargas.ApoioE > 0 || cargas.ApoioD > 0 ? " (digitados)" : " (eixo do pino; sem pino, meio do dente; ponta reta, 10 cm)") +
                      $" → vão de cálculo ℓ = {N(r.Vao, "0.#")} cm.");
        m1.Linhas.Add($"Peso próprio: volume {N(c.Volume, "0.000")} m³ × {N(gc, "0.#")} kN/m³ / {N(L / 100, "0.00")} m = g1 = {N(r.G1, "0.00")} kN/m.");
        if (capa > 0 && c.CapaSecao.ComNervura)
            m1.Linhas.Add($"2º estágio sobre a viga (nervura + capa sobre ela): b,2ºestágio × (h,laje + e,laje) = {N(c.CapaSecao.BNervura / 100, "0.00")} × " +
                          $"({N(c.CapaSecao.HLaje / 100, "0.00")} + {N(c.CapaSecao.Espessura / 100, "0.00")}) m × {N(gc, "0.#")} kN/m³ = {N(r.GCapa, "0.00")} kN/m.");
        else if (capa > 0) m1.Linhas.Add($"Capa sobre a viga: {N(b / 100, "0.00")} × {N(capa / 100, "0.00")} m × {N(gc, "0.#")} kN/m³ = {N(r.GCapa, "0.00")} kN/m.");
        if (capa > 0)
            m1.Linhas.Add(c.CapaSecao.Memoria() +
                          (c.CapaSecao.TemMesa ? " A capa fora da viga (sobre a laje) é carga da laje (g2), não entra no peso próprio." : ""));
        // D70: mesa digitada acima do limite da norma ou num lado sem laje — conferir, sem bloquear
        var cs = c.CapaSecao;
        if (capa > 0 && (cs.MesaDigE.HasValue || cs.MesaDigD.HasValue))
        {
            bool passa = cs.MesaDigE.HasValue && Excede(cs.MesaDigE.Value, cs.B1NormaE) || cs.MesaDigD.HasValue && Excede(cs.MesaDigD.Value, cs.B1NormaD);   // D73: a tolerância única
            string Dig(double? x) => x.HasValue ? N(x.Value, "0.#") : "norma";
            r.Verificacoes.Add(K("K51", "Capa", "Mesa colaborante digitada (b1 à esquerda, b2 à direita) × limite da NBR 6118",
                $"b1 = {Dig(cs.MesaDigE)} / b2 = {Dig(cs.MesaDigD)} cm", $"≤ mín(0,10·a; 0,5·b2) = {N(cs.B1NormaE, "0.#")} / {N(cs.B1NormaD, "0.#")} cm",
                passa, "NBR 6118, 14.6.2.2", SituacaoVerificacao.Conferir,
                "A mesa digitada passa da largura colaborante da norma: confirme a largura ou deixe o campo vazio (automático)."));
        }
        m1.Linhas.Add($"Permanente adicional (digitada): g2 = {N(cargas.G, "0.00")} kN/m; variável: q = {N(cargas.Q, "0.00")} kN/m.");
        if (cargas.GAba > 0 || cargas.QAba > 0)
            m1.Linhas.Add($"Na aba (por lado{(c.LadosAba == 2 ? ", dois lados" : "")}): g = {N(cargas.GAba, "0.00")} kN/m, " +
                          $"q = {N(cargas.QAba, "0.00")} kN/m → " +
                          $"somadas às verticais: g = {N(nAba * cargas.GAba, "0.00")} e q = {N(nAba * cargas.QAba, "0.00")} kN/m.");
        foreach (var p in cargas.Concentradas)
            m1.Linhas.Add($"Concentrada em x = {N(p.X, "0.#")} cm: G = {N(p.G, "0.##")} kN, Q = {N(p.Q, "0.##")} kN.");
        if (c.Analise == null)
            m1.Linhas.Add($"Reações características: esquerda G = {N(eg.Ra, "0.0")} kN, Q = {N(eq.Ra, "0.0")} kN; " +
                          $"direita G = {N(eg.Rb, "0.0")} kN, Q = {N(eq.Rb, "0.0")} kN.");
        else
        {
            // D71: o texto diz de onde vem a reação usada (a da análise); a estática das cargas acima fica como conferência
            m1.Linhas.Add($"Reações características usadas (da análise, o maior dos modelos; G = casos PP + CP, Q = caso SC): esquerda G = {N(r.RkE_G, "0.0")} kN, " +
                          $"Q = {N(r.RkE_Q, "0.0")} kN; direita G = {N(r.RkD_G, "0.0")} kN, Q = {N(r.RkD_Q, "0.0")} kN.");
            bool difere = System.Math.Abs(eg.Ra - r.RkE_G) > 0.01 * System.Math.Max(1, System.Math.Abs(eg.Ra)) || System.Math.Abs(eg.Rb - r.RkD_G) > 0.01 * System.Math.Max(1, System.Math.Abs(eg.Rb));
            m1.Linhas.Add($"Conferência pela estática da peça com as cargas desta lista (g1{(capa > 0 ? " + 2º estágio" : "")} + g2 + aba): G = {N(eg.Ra, "0.0")} kN " +
                          $"(esquerda) e {N(eg.Rb, "0.0")} kN (direita)" +
                          (difere ? " — DIFERE da reação da análise: a diferença é carga que não está nos casos da análise" +
                                    (capa > 0 ? " (por exemplo, o peso do 2º estágio sobre a viga)" : "") + " ou o efeito da ligação; conferir." : "."));
        }
        // D73: o aviso do peso da laje antes da capa (da análise) também na memória das cargas do dimensionamento
        if (c.Analise?.Avisos.FirstOrDefault(a => a.StartsWith(AnaliseViga.InicioAvisoPesoLaje, System.StringComparison.Ordinal)) is { } avLaje)
            m1.Linhas.Add("ATENÇÃO — " + avLaje);
        r.Memoria.Add(m1);
        if (cargas.Vazia) r.Avisos.Add("Sem cargas digitadas: o cálculo usa só o peso próprio da peça.");
        foreach (var p in cargas.Concentradas.Where(p => p.X < c.Xa || p.X > c.Xb))
            r.Avisos.Add($"Carga concentrada em x = {N(p.X, "0.#")} cm fica fora dos apoios (balanço): conferir.");
    }
}
