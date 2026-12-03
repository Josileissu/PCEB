using System;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Pendências da análise crítica da viga (complementos da D73, decisões do engenheiro de 03/12/2026): largura média da alma no mínimo dos
/// estribos, fissuração do negativo com capa, momento negativo de ruído no modelo rotulado.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class VigaAnaliseCritica2Tests
{
    private static CalculoJanelaViga Exemplo(string id) =>
        CalculoJanelaViga.Rodar(ExemplosJanelaViga.Vigas().First(v => v.Id == id), new ConfiguracaoArmadura());

    /// <summary>
    /// (a) Mínimo dos estribos com a largura MÉDIA da alma ao longo de d (17.4.1.1.1, "a largura média"), na armada (K6) como na protendida
    /// (KP27): uma função só, <see cref="Cisalhamento.LarguraMediaDaAlma"/>. Na I com mísulas a média passa da menor largura (antes, a menor).
    /// </summary>
    [Fact]
    public void MinimoDosEstribosPelaLarguraMediaDaAlma()
    {
        // a função: alma de 12 cm com uma mísula de 12 → 24 cm no quarto de baixo; a mesa de 40 cm (> 1,5·12) fica de fora
        double B(double z) => z < 10 ? 12 + 12 * (10 - z) / 10 : z > 50 ? 40 : 12;
        double med = Cisalhamento.LarguraMediaDaAlma(B, 0, 60, 12);
        Assert.InRange(med, 12.2, 12.5);   // (5 cm de mísula a 15 cm em média + 40 cm a 12)/45 ≈ 12,3
        Assert.Equal(25, Cisalhamento.LarguraMediaDaAlma(_ => 25, 5, 60, 25), 12);   // retangular: a própria largura

        // a armada (passo 5 da viga I protendida, a proposta dos estribos): o mínimo usa a média, não o bw do cortante
        var r = Exemplo("ex5").Calculo; var c = r.Contexto;
        double bwMed = Cisalhamento.LarguraMediaDaAlma(c.SecaoPeca.Largura, c.H - c.AlturaUtilPeca, c.H, r.Bw);
        Assert.True(bwMed > r.Bw + 0.05, $"bw,méd {bwMed} × bw {r.Bw}");
        Assert.Equal(bwMed, c.BwMinimo, 12);
        Assert.Equal(Cisalhamento.TaxaMinima(c.Fctm, c.Fywk) * bwMed, c.AswMinimo, 12);
        Assert.Contains(r.Memoria.SelectMany(m => m.Linhas), l => l.Contains("bw,méd"));
        // a protendida: o mínimo de cada estação é ρsw,mín·bw,méd pela mesma função
        var ct = r.Protensao.Modelos[0].Contas;
        for (int i = 0; i < ct.AswMinimo.Length; i++)
            if (ct.BwMedio[i] > 0) Assert.Equal(ct.RhoSwMin * ct.BwMedio[i], ct.AswMinimo[i], 12);
    }

    /// <summary>
    /// (e) Fissuração do negativo da protendida com capa: a mesma armadura do ELU negativo (KP24) — a negativa da ligação proposta na capa, na
    /// cota da capa — e não o porta-estribo da peça; dispara pela fibra mais tracionada (o topo da capa).
    /// </summary>
    [Fact]
    public void FissuracaoDoNegativoComCapaUsaANegativaDaCapa()
    {
        var d = JanelaVigaClarezaTests.VigaExemplo();
        d.Entrada.Rotulado = false; d.Entrada.AlfaRE = 0.8; d.Entrada.AlfaRD = 0.8;   // ligação quase engastada: a capa fissura no apoio
        var rp = CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura()).Calculo.Protensao;
        var m = rp.Modelos.Single();
        Assert.True(m.DNegativaCapa > 0);
        var neg = m.FissuraCritica.Where(q => q.Negativo).ToList();
        Assert.NotEmpty(neg);
        Assert.All(neg, q => Assert.DoesNotContain("passiva superior", q.Nome));
        Assert.Contains(neg, q => q.Nome.Contains("na capa"));
    }

    /// <summary>
    /// (f) O "momento residual" do modelo ROTULADO é o trecho de apoio: a ponta da peça além do eixo do apoio (a = xa), um balancinho carregado —
    /// Md− = −pd·a²/2 no eixo, zero entre os apoios. Físico, não numérico; decisão do engenheiro (03/12/2026): o eixo do apoio fica, os esforços
    /// ficam, mas esse momento não gera as verificações do negativo (KP23, KP24, KP32) nem a negativa — só a ligação semirrígida ou um balanço
    /// de verdade (a &gt; h). A memória diz que ele foi desprezado.
    /// </summary>
    [Fact]
    public void MomentoDoTrechoDeApoioNaoGeraAsVerificacoesDoNegativo()
    {
        var r = RegressaoCalculoVigaTests.Rodar["protendida_capa_analise"]();   // a referência da D73 (KP32 em x = 10 cm, rotulado)
        var rp = r.Protensao;
        var rot = rp.Modelos.Single(q => q.Nome == "Rotulado");
        // os esforços não mudam: o negativo existe só no eixo do apoio e além dele, nada entre os apoios
        var neg = Enumerable.Range(0, rot.X.Length).Where(i => rot.MSdNeg[i] < -1e-9).ToList();
        Assert.NotEmpty(neg);
        Assert.All(neg, i => Assert.True(rot.X[i] <= rot.Xa + 1e-6 || rot.X[i] >= rot.Xb - 1e-6, $"x = {rot.X[i]}"));
        // o valor no eixo = −q·a²/2: o modelo leva a carga do trecho ao nó da ponta, Mg1, Mg2 e Mq são retos até o eixo
        int ia = Array.FindIndex(rot.X, q => Math.Abs(q - rot.Xa) < 1e-6);
        Assert.True(ia > 0);
        foreach (var s in new[] { rot.Mg1, rot.Mg2, rot.Mq })
            if (Math.Abs(s[ia]) > 1e-12) Assert.Equal(s[ia] / rot.Xa, s[1] / rot.X[1], 9);
        double a = rot.Xa / 100;   // m
        Assert.InRange(-rot.Mg1[ia] / (a * a / 2), 1, 100);   // o peso próprio em kN/m: valor físico
        Assert.True(rot.Xa <= 90, "trecho de apoio (a ≤ h)");
        // sem verificações do negativo no rotulado; o momento desprezado vai para a memória
        Assert.DoesNotContain(rot.Itens, q => q.Codigo == "KP23" || q.Codigo == "KP24" || q.Codigo == "KP32");
        Assert.Null(rot.MRdNeg); Assert.Null(rot.AsNecNeg);
        Assert.True(rot.MdNegApoioDesprezado < 0);
        Assert.Equal(rot.MSdNeg.Min(), rot.MdNegApoioDesprezado, 9);   // kN·m
        Assert.Contains(r.Memoria.SelectMany(q => q.Linhas), l => l.StartsWith("Rotulado: o momento negativo do trecho de apoio"));
        // o semirrígido continua com elas
        var semi = rp.Modelos.Single(q => q.Nome != "Rotulado");
        Assert.Equal(0, semi.MdNegApoioDesprezado);
        foreach (var cod in new[] { "KP24", "KP32" })
            Assert.Contains("ligação semirrígida", semi.Itens.Single(q => q.Codigo == cod).Solicitacao);
        // e a do relatório (pior entre os modelos) já não é a do rotulado
        Assert.DoesNotContain("rotulado", r.Verificacoes.Single(q => q.Codigo == "KP32").Valor);
    }

    /// <summary>
    /// (c) A soma dos estribos de cortante e torção é o 17.7.2.3 da NBR 6118 (2014 e 2023: "A armadura transversal pode ser calculada pela soma
    /// das armaduras calculadas separadamente para VSd e TSd"); o 17.7.2.2 é a compressão das bielas (K14).
    /// </summary>
    [Fact]
    public void SomaDeCortanteETorcaoCitaO17723()
    {
        var r = Exemplo("ex3").Calculo;   // armada em L com torção
        foreach (var cod in new[] { "K6", "K15" })
        {
            var v = r.Verificacoes.Single(q => q.Codigo == cod);
            Assert.Contains("17.7.2.3", v.Referencia);
            Assert.DoesNotContain("17.7.2.2", v.Referencia);
        }
        Assert.Contains("17.7.2.2", r.Verificacoes.Single(q => q.Codigo == "K14").Referencia);
        var p = Exemplo("ex5").Calculo.Verificacoes.Single(q => q.Codigo == "KP27");
        Assert.Contains("17.7.2.3", p.Referencia);
    }
}
