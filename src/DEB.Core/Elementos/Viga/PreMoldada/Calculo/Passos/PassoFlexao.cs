using System;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Normas.Verificacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>Passo 3: flexão no ELU — armadura inferior (NBR 6118, 17.2.2): As,mín, escolha do arranjo, linha neutra, MRd e K1 a K3.</summary>
internal static class PassoFlexao
{
    public static void Executar(ContextoCalculoViga c)
    {
        var r = c.R; var k = c.Coef; var mat = c.Material = new Flexao(c.Fck, c.Fcd, c.Fyd);
        double fck = c.Fck;
        // viga protendida: a passiva inferior é a que falta ao ELU com as cordoalhas (com o Md,mín e a construção) e à tração no ato
        r.AsMin = c.Protendida ? 0 : Flexao.AsMinima(fck, c.SecaoPeca.Ac);   // ρmín·Ac (Tabela 17.3); na retangular, b·h
        c.AsSupPadrao = c.Padrao.Where(l => l.Funcao == TemplateVigaPreMoldada.FSuperior || l.Funcao == TemplateVigaPreMoldada.FConstrutiva)
            .Sum(l => l.Quantidade * A(l.Bitola));
        var (melhor, asNecMelhor, asComprMelhor, xdMelhor) = c.ArmaduraInformada ? ArranjoInformado(c) : EscolherArranjo(c);
        var m3 = new PassoMemoria { Titulo = "3. Flexão no ELU — armadura inferior (NBR 6118, 17.2.2)" };
        m3.Linhas.Add($"fcd = fck/γc = {N(fck)}/{N(k.GamaC)} = {N(c.Fcd * 10, "0.00")} MPa; fyd = {N(c.Fyd * 10, "0.0")} MPa; " +
                      $"λ = {N(mat.Lambda, "0.00")}; αc = {N(mat.AlfaC, "0.00")}; x/d ≤ {N(mat.XdLim)} (14.6.4.3).");
        if (c.Protendida)
            m3.Linhas.Add($"Viga protendida: As,nec = a passiva que falta ao ELU com as cordoalhas (passo P7, com o Md,mín e a construção) = " +
                          $"{N(c.ProtensaoPadrao.AsPassivaNec)} cm² " +
                          $"e a da tração no ato na base (P6) = {N(c.ProtensaoPadrao.AsAtoBase)} cm²; " +
                          "o mínimo de concreto armado (Tabela 17.3) não se aplica.");
        else
            m3.Linhas.Add($"As,mín = ρmín·b·h = {N(TabelasNbr.RhoMinVigaPct(fck), "0.000")} % × {N(c.B, "0.#")} × {N(c.H, "0.#")} = " +
                          $"{N(r.AsMin)} cm² (Tabela 17.3).");
        if (c.ArmaduraInformada)
            m3.Linhas.Add("Armadura informada: o cálculo verifica as longitudinais da lista como estão, sem propor outras" +
                          (c.Padrao.Any(l => l.Inferior && !Inteira(c, l)) ? "; as inferiores que não vão de ponta a ponta ficam fora da conta." : "."));
        if (melhor == null && c.ArmaduraInformada) SemInferior(c, m3, asNecMelhor);
        else if (melhor == null) SemArranjo(c, m3);
        else if (c.Protendida) Protendida(c, m3, melhor, asNecMelhor);
        else ConcretoArmado(c, m3, melhor, asNecMelhor, asComprMelhor, xdMelhor);
        r.Memoria.Add(m3);
    }

    /// <summary>As necessária para a altura útil dd (da peça): composta com a capa e, com capa, também a peça sozinha no 1º estágio.</summary>
    private static double AsNecessaria(ContextoCalculoViga c, double dd, out double asCompr, out double xd)
    {
        var rp0 = c.ProtensaoPadrao;
        if (rp0 != null) { asCompr = 0; xd = 0; return Math.Max(rp0.AsPassivaNec, rp0.AsAtoBase); }
        double capa = c.Capa, dLinha = c.CobTopo + c.BitolaEstriboCm + 0.8;
        var f2 = c.SecaoComposta.Armadura(c.Material, c.R.MdMax * 100, dd + capa, dLinha);
        asCompr = f2.AsCompr; xd = f2.XsobreD;
        double a = f2.As;
        if (capa > 0)
        {
            var f1 = c.SecaoPeca.Armadura(c.Material, c.MdPrimeiroEstagio * 100, dd, dLinha);
            if (f1.As > a) { a = f1.As; asCompr = Math.Max(asCompr, f1.AsCompr); xd = f1.XsobreD; }
        }
        return a;
    }

    /// <summary>Bitola × número de barras × camadas: a menor nota (área + penalidades) que atende As,nec e As,mín.</summary>
    private static (ArranjoInferior Melhor, double AsNec, double AsCompr, double Xd) EscolherArranjo(ContextoCalculoViga c)
    {
        var ca = c.SecaoPeca;
        double b = c.B, h = c.H, cobF = c.CobFundo, cobL = c.CobLateral, phiTcm = c.BitolaEstriboCm;
        ArranjoInferior melhor = null;
        double melhorNota = double.MaxValue, asNecMelhor = 0, asComprMelhor = 0, xdMelhor = 0;
        // largura útil das barras de baixo: a do polígono no fundo (na retangular, b)
        c.LarguraFundo = ca.Retangular ? b : Math.Min(ca.Largura(cobF + phiTcm + 0.5), ca.Largura(cobF + phiTcm + 4));
        double ah = c.EspacamentoLivre = Math.Max(2, 1.2 * c.DiametroAgregado / 10);
        double wUtil = c.LarguraFundo - 2 * cobL - 2 * phiTcm;
        double phiPadrao = c.Padrao.Where(l => l.Inferior).Select(l => l.Bitola).DefaultIfEmpty(0).Max();
        foreach (double phi in BitolasLong)
        {
            double pc = phi / 10;
            int nMax = Alojamento.CabemNaCamada(wUtil, pc, ah);
            if (nMax < 2) continue;
            for (int n = 2; n <= 2 * nMax; n++)
            {
                int n1 = Math.Min(n, nMax), n2 = n - n1;
                if (n2 == 1) { n1 = n - 2; n2 = 2; }   // 2ª camada com pelo menos 2 barras (nos cantos do estribo)
                if (n1 < n2 || n1 < 2) continue;
                double y1 = cobF + phiTcm + pc / 2, y2 = y1 + pc + Math.Max(2, pc);
                double ycg = (n1 * y1 + n2 * y2) / n;
                var arr = new ArranjoInferior { Bitola = phi, N1 = n1, N2 = n2, D = h - ycg };
                double nec = AsNecessaria(c, arr.D, out double ac, out double xd);
                if (arr.Area < Math.Max(nec, c.R.AsMin) - 1e-9) continue;
                if (arr.Area > Flexao.AsMaxima(ca.Ac)) continue;
                // nota: área (cm²) + penalidade da 2ª camada e do número de barras; bitola menor que a do padrão só se for bem melhor
                double nota = arr.Area * (n2 > 0 ? 1.06 : 1) + 0.25 * n + (phi < phiPadrao - 1e-6 ? 0.5 : 0);
                if (nota < melhorNota - 1e-9) { melhorNota = nota; melhor = arr; asNecMelhor = nec; asComprMelhor = ac; xdMelhor = xd; }
                break;   // mais barras da mesma bitola só pioram a nota
            }
        }
        return (melhor, asNecMelhor, asComprMelhor, xdMelhor);
    }

    /// <summary>A linha inferior vai de ponta a ponta (o trecho inteiro da inferior, que para antes dos dentes)?</summary>
    private static bool Inteira(ContextoCalculoViga c, LinhaLongViga l)
    {
        var inf = c.Padrao.Where(o => o.Inferior).ToList();
        return l.Ini <= inf.Min(o => o.Ini) + 1 && l.Fim >= inf.Max(o => o.Fim) - 1;
    }

    /// <summary>
    /// D84: o arranjo das inferiores digitadas (as que vão de ponta a ponta) — área somada, altura útil pelo CG das posições reais, a maior
    /// bitola — e a As que a seção pede com essa altura útil. Null sem inferior na lista.
    /// </summary>
    private static (ArranjoInferior Melhor, double AsNec, double AsCompr, double Xd) ArranjoInformado(ContextoCalculoViga c)
    {
        var ca = c.SecaoPeca;
        double cobF = c.CobFundo, phiTcm = c.BitolaEstriboCm;
        c.LarguraFundo = ca.Retangular ? c.B : Math.Min(ca.Largura(cobF + phiTcm + 0.5), ca.Largura(cobF + phiTcm + 4));
        c.EspacamentoLivre = Math.Max(2, 1.2 * c.DiametroAgregado / 10);
        var inf = c.Padrao.Where(l => l.Inferior).GroupBy(l => l.Linha).Select(g => g.First()).Where(l => Inteira(c, l)).ToList();
        if (inf.Count == 0)
        {
            double semBarra = AsNecessaria(c, c.H - cobF - phiTcm - 0.8, out double ac0, out double xd0);
            return (null, semBarra, ac0, xd0);
        }
        double phi = inf.Max(l => l.Bitola);
        double ycg = TemplateVigaPreMoldada.CgInferior(inf, c.H, cobF, c.CobTopo, c.CobLateral, c.BitolaEstriboPadrao) ?? cobF + phiTcm + phi / 20;
        var arr = new ArranjoInferior
        {
            Bitola = phi, N1 = inf.Where(l => l.Camada < 2).Sum(l => l.Quantidade), N2 = inf.Where(l => l.Camada >= 2).Sum(l => l.Quantidade),
            D = c.H - ycg, AreaInformada = inf.Sum(l => l.Quantidade * A(l.Bitola)),
            TextoInformado = string.Join(" + ", inf.Select(l => $"{l.Quantidade} ø{N(l.Bitola, "0.#")}")) + (inf.Any(l => l.Camada >= 2) ? " (2 camadas)" : ""),
        };
        double nec = AsNecessaria(c, arr.D, out double ac, out double xd);
        return (arr, nec, ac, xd);
    }

    /// <summary>D84: armadura informada sem inferior na lista — a K1 acusa quando a seção pede alguma.</summary>
    private static void SemInferior(ContextoCalculoViga c, PassoMemoria m3, double asNec)
    {
        var r = c.R;
        r.AsNec = asNec;
        double pede = Math.Max(asNec, r.AsMin);
        m3.Linhas.Add($"A lista não tem armadura inferior de ponta a ponta; a seção pede As,nec = {N(pede)} cm².");
        r.Verificacoes.Add(K("K1", "Flexão", c.Protendida ? "Armadura passiva inferior informada (ELU com a protensão e tração no ato)" : "Armadura inferior de flexão informada (ELU)",
            "sem inferior", $"≥ As,nec = {N(pede)} cm²", pede > 1e-9, "NBR 6118, 17.2.2",
            dica: "Informe a armadura inferior na lista de longitudinais ou volte para a proposta do programa."));
    }

    private static void SemArranjo(ContextoCalculoViga c, PassoMemoria m3)
    {
        var r = c.R;
        r.Avisos.Add("Flexão: nenhum arranjo de até duas camadas resolve a armadura inferior nesta seção — aumentar a altura ou a largura da viga.");
        r.Verificacoes.Add(K("K1", "Flexão", "Armadura inferior de flexão (ELU)", $"Md = {N(r.MdMax, "0.0")} kN·m", "arranjo em até 2 camadas", true,
            "NBR 6118, 17.2.2", dica: "Aumente a seção."));
        m3.Linhas.Add("Nenhum arranjo de barras cabe na seção: aumentar a seção.");
    }

    private static void Protendida(ContextoCalculoViga c, PassoMemoria m3, ArranjoInferior melhor, double asNecMelhor)
    {
        var r = c.R;
        r.Inferior = melhor; r.AsNec = asNecMelhor;
        m3.Linhas.Add($"{Rotulo(melhor)}: {melhor.Texto} = {N(melhor.Area)} cm² (espaçamento livre ≥ {N(c.EspacamentoLivre, "0.0#")} cm, 18.3.2.2).");
        r.Verificacoes.Add(K("K1", "Flexão", $"Armadura passiva inferior{Sufixo(melhor)} (ELU com a protensão e tração no ato)", $"{melhor.Texto} = {N(melhor.Area)} cm²",
            $"≥ As,nec = {N(asNecMelhor)} cm²", Falta(melhor.Area, asNecMelhor), "NBR 6118, 17.2.2 e 17.2.4.3.2 c", dica: DicaInformada));
    }

    private static string Rotulo(ArranjoInferior a) => a.Informada ? "Informada" : "Proposta";
    private static string Sufixo(ArranjoInferior a) => a.Informada ? " informada" : "";
    private const string DicaInformada = "Aumente a armadura inferior da lista ou volte para a proposta do programa.";

    private static void ConcretoArmado(ContextoCalculoViga c, PassoMemoria m3, ArranjoInferior melhor, double asNecMelhor, double asComprMelhor,
        double xdMelhor)
    {
        var r = c.R; var mat = c.Material; var caC = c.SecaoComposta;
        double capa = c.Capa, dLinha = c.CobTopo + c.BitolaEstriboCm + 0.8;
        r.Inferior = melhor; r.AsNec = asNecMelhor; r.AsComprNec = asComprMelhor;
        double dd = melhor.D;
        // MRd da armadura proposta (só a tracionada; a linha neutra limitada ao x/d de ductilidade)
        r.MRd = caC.MRd(mat, melhor.Area, dd + capa) / 100;
        var f = caC.Armadura(mat, r.MdMax * 100, dd + capa, dLinha);
        r.XLn = f.X;
        m3.Linhas.Add($"d = h − (cobrimento + estribo + CG das barras) = {N(dd, "0.0")} cm" +
                      (capa > 0 ? $" (peça); com a capa, d = {N(dd + capa, "0.0")} cm" : "") + ".");
        if (c.CapaSecao.TemMesa)
        {
            // D70: hf = e,laje; com a nervura, o bloco que passa da capa desce na nervura (e dela na alma)
            double hf = c.CapaSecao.Espessura;
            bool nerv = c.CapaSecao.ComNervura;
            m3.Linhas.Add($"Momento positivo no 2º estágio: a mesa colaborante (bf = {N(c.LarguraCapa, "0.#")} cm, hf = {N(hf, "0.#")} cm, " +
                          $"seção {c.CapaSecao.Forma}" + (nerv ? $", sobre a nervura b,2ºestágio = {N(c.CapaSecao.BNervura, "0.#")} cm × h,laje = {N(c.CapaSecao.HLaje, "0.#")} cm" : "") +
                          ") entra na compressão; " +
                          (mat.Lambda * f.X <= hf + 1e-9
                              ? $"λx = {N(mat.Lambda * f.X, "0.0")} cm ≤ hf: o bloco comprimido fica na capa."
                              : nerv && mat.Lambda * f.X <= capa + 1e-9
                              ? $"λx = {N(mat.Lambda * f.X, "0.0")} cm > hf: o bloco comprimido desce na nervura."
                              : $"λx = {N(mat.Lambda * f.X, "0.0")} cm > hf: o bloco comprimido desce na alma."));
        }
        string dupla = f.AsCompr > 0 ? $" > {N(mat.XdLim)}: armadura dupla, As' = {N(f.AsCompr)} cm²" : "";
        if (c.DoPoligono || !caC.Retangular)
            m3.Linhas.Add($"Bloco comprimido integrado {(c.DoPoligono ? "no polígono" : "na seção composta")}: " +
                          $"αc·fcd{(caC.FatorBloco(f.X, true) < 1 ? "·0,9 (largura diminui para a borda comprimida, 17.2.2 e)" : "")}·∫b(z)dz em λx, " +
                          $"momento em torno da armadura: x = {N(f.X, "0.0")} cm → x/d = {N(f.XsobreD, "0.000")}" + dupla + ".");
        else
            m3.Linhas.Add($"x = (d/λ)·[1 − √(1 − 2·Md/(αc·fcd·b·d²))] = {N(f.X, "0.0")} cm → x/d = {N(f.XsobreD, "0.000")}" + dupla + ".");
        m3.Linhas.Add($"As = {(c.DoPoligono || !caC.Retangular ? "Rcc/fyd" : "Md/(fyd·(d − λx/2))")} = {N(f.As)} cm²" +
                      (capa > 0 ? $"; 1º estágio: {N(c.SecaoPeca.Armadura(mat, c.MdPrimeiroEstagio * 100, dd, dLinha).As)} cm²" : "") +
                      $" → As,nec = {N(Math.Max(asNecMelhor, r.AsMin))} cm².");
        m3.Linhas.Add($"{Rotulo(melhor)}: {melhor.Texto} = {N(melhor.Area)} cm² (espaçamento livre ≥ {N(c.EspacamentoLivre, "0.0#")} cm, 18.3.2.2).");
        r.Verificacoes.Add(K("K1", "Flexão", $"Armadura inferior de flexão{Sufixo(melhor)} (ELU)", $"{melhor.Texto} = {N(melhor.Area)} cm²",
            $"≥ As,nec = {N(asNecMelhor)} cm²", Falta(melhor.Area, asNecMelhor), "NBR 6118, 17.2.2", dica: DicaInformada));
        r.Verificacoes.Add(K("K2", "Flexão", "Armadura mínima de flexão", $"{N(melhor.Area)} cm²", $"≥ As,mín = {N(r.AsMin)} cm²", Falta(melhor.Area, r.AsMin),
            "NBR 6118, 17.3.5.2.1", dica: DicaInformada));
        r.Verificacoes.Add(K("K3", "Flexão", "Ductilidade: posição da linha neutra", $"x/d = {N(xdMelhor, "0.000")}", $"≤ {N(mat.XdLim)}",
            asComprMelhor > 0, "NBR 6118, 14.6.4.3", SituacaoVerificacao.Conferir,
            asComprMelhor > 0 ? $"Com armadura dupla (As' = {N(asComprMelhor)} cm²); prefira aumentar a altura da viga." : ""));
    }
}
