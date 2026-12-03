using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using DEB.Core.Motor;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Correções da análise crítica do cálculo da viga pré-moldada (D73, 03/12/2026): uma regra só para os estribos (K6 × KP27), ancoragem no
/// apoio com dente e cordoalhas (K8, K16 × KP31), tolerância única das verificações, aviso do peso da laje antes da capa, Vc com o MSd
/// máximo do semitramo e dicas por fibra.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class VigaAnaliseCriticaTests
{
    private static ValoresTemplate Protendida(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "30"; v["H"] = "70"; v["L"] = "1000"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40"; v["FcjSaque"] = "25";
        v["Protendida"] = "Sim"; v["Cordoalhas"] = "1|4|12.7|0|0|14;2|2|12.7|100|100|14"; v["LiberacaoGradual"] = "Sim"; v["ClasseAgressividade"] = "II";
        ajustar?.Invoke(v);
        return v;
    }

    /// <summary>Números de um texto em pt-BR ("4,21") na ordem.</summary>
    private static double[] Numeros(string s) =>
        Regex.Matches(s, @"-?\d+(?:,\d+)?").Cast<Match>().Select(m => double.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture)).ToArray();

    // ------------------------------------------------------------------ item 1: estribos, uma regra só

    [Fact]
    public void Estribos_RegraUnica_MinimoNoTotal()
    {
        // os números do exemplo da análise crítica: mínimo 4,21, cortante 0, torção 2 × 1,90, suspensão 2,19 → 6,40 (e não 10,20)
        Assert.Equal(6.40, Cisalhamento.EstribosNecessarios(4.21, 0, 3.80, 2.19), 6);
        Assert.Equal(4.21 + 2.19, Cisalhamento.EstribosNecessarios(4.21, 1.0, 2.0, 2.19), 6);
        Assert.Equal(7.0, Cisalhamento.EstribosNecessarios(4.21, 3.0, 4.0, 0), 6);
    }

    [Fact]
    public void KP27_MesmaRegraDoK6_ComOsRamosDaZona()
    {
        // protendida com aba de um lado (torção de equilíbrio e suspensão) e 4 ramos nas pontas
        var v = Protendida(x =>
        {
            x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "20"; x["AbaAltura"] = "20";
            x[TemplateVigaPreMoldada.ParRamosPonta] = "4"; x[TemplateVigaPreMoldada.ParRamosVao] = "2";
        });
        var r = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 8, GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 });
        var kp27 = r.Verificacoes.Single(q => q.Codigo == "KP27");
        // "≥ nec cm²/m = máx(mínimo A; cortante B + torção n·A90 C) + suspensão D": nec = máx(A; B + C) + D (não A + C + D)
        var lim = Numeros(kp27.Limite);
        Assert.Contains("máx(mínimo", kp27.Limite);
        Assert.Contains("torção", kp27.Limite);
        Assert.Contains("suspensão", kp27.Limite);
        double nec = lim[0], a = lim[1], b = lim[2], n = lim[3], c = lim[5], d = lim[6];
        Assert.Equal(Math.Max(a, b + c) + d, nec, 1);
        // os ramos da zona: na ponta, os 4 da proposta (antes eram sempre 2)
        var x0 = Numeros(kp27.Valor)[1];
        bool naPonta = x0 <= r.XZonaE || x0 >= r.XZonaD;
        Assert.Contains($"{(naPonta ? 4 : 2)} ramos", kp27.Valor);
        Assert.Equal(naPonta ? 4 : 2, n);
    }

    // ------------------------------------------------------------------ item 2: ancoragem no apoio

    [Fact]
    public void K16_NaoSeAplicaComDenteNasDuasPontas()
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "25"; v["H"] = "75"; v["L"] = "700"; v["Fck"] = "40"; v["ExtE"] = "DG 45x25"; v["ExtD"] = "DG 45x25";
        v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "20"; v["AbaAltura"] = "20";
        var r = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 5, GAba = 15, QAba = 5 });
        Assert.Contains(r.Verificacoes, q => q.Codigo == "K15");                 // a torção foi calculada
        Assert.DoesNotContain(r.Verificacoes, q => q.Codigo == "K16");
        Assert.Contains(r.Memoria.SelectMany(m => m.Linhas), l => l.Contains("K16") && l.Contains("não se aplica") && l.Contains("tirante"));
    }

    [Fact]
    public void K16_ComDenteNumaPonta_UsaAPontaReta()
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "25"; v["H"] = "75"; v["L"] = "700"; v["Fck"] = "40"; v["ExtE"] = "Reta"; v["ExtD"] = "DG 45x25";
        // aba só na metade da direita: a maior torção fica na ponta do dente
        v["Aba"] = TemplateVigaPreMoldada.AbaDir; v["AbaLargura"] = "20"; v["AbaAltura"] = "20"; v["AbaIni"] = "400"; v["AbaFim"] = "650";
        var r = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 5, GAba = 15, QAba = 5 });
        Assert.True(r.TdD > r.TdE);   // a ponta da maior torção é a do dente: o K16 vai para a ponta reta e a memória diz por quê
        Assert.Contains(r.Memoria.SelectMany(m => m.Linhas), l => l.Contains("K16") && l.Contains("ponta esquerda") && l.Contains("dente Gerber"));
        Assert.Single(r.Verificacoes, q => q.Codigo == "K16");
    }

    [Fact]
    public void Protendida_AncoragemNoApoio_SoPelaContaDaKP31()
    {
        var v = Protendida(x => { x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "20"; x["AbaAltura"] = "20"; });
        var r = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 8, GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 });
        // sem dois resultados para o mesmo fenômeno: a K8 (sem as cordoalhas) não sai; a KP31 (Rst − Fp) fica
        Assert.DoesNotContain(r.Verificacoes, q => q.Codigo == "K8");
        Assert.Contains(r.Verificacoes, q => q.Codigo == "KP31");
        var m6 = r.Memoria.Single(m => m.Titulo.StartsWith("6."));
        Assert.All(m6.Linhas, l => Assert.Contains("Rst − Fp", l));
        // o K16 desconta as cordoalhas com os números da KP31: limite = (Rst − Fp)/fyd + parcela da torção
        var k16 = r.Verificacoes.Single(q => q.Codigo == "K16");
        var linha = r.Memoria.SelectMany(m => m.Linhas).Single(l => l.StartsWith("Longitudinal do fundo no apoio (K16)"));
        Assert.Contains("como na KP31", linha);
        var kp31 = r.Verificacoes.Where(q => q.Codigo == "KP31").Select(q => Numeros(q.Limite)[0]).Max();
        double faceB = Numeros(linha.Substring(linha.IndexOf("+ torção", StringComparison.Ordinal)))[0];
        Assert.Equal(kp31 + faceB, Numeros(k16.Limite)[0], 1);
    }

    // ------------------------------------------------------------------ item 4: peso da laje antes da capa

    [Theory]
    [InlineData(true, 0, 2, true)]     // capa, PP,laje zero e CP,laje: avisa
    [InlineData(false, 0, 2, false)]   // sem capa: a sequência de construção não se aplica
    [InlineData(true, 3, 2, false)]    // PP,laje informado
    [InlineData(true, 0, 0, false)]    // sem CP,laje
    public void PesoDaLajeAntesDaCapa_Aviso(bool capa, double pp, double cp, bool avisa)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40";
        if (capa) { v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10"; }
        var e = new EntradaAnaliseViga
        {
            Semirrigido = false, VigaCP = 2, LajePP = { Valor = pp, VaoInfluencia = 5 }, LajeCP = { Valor = cp, VaoInfluencia = 5 },
            LajeSC = { Valor = 3, VaoInfluencia = 5 },
        };
        var an = AnaliseViga.Rodar(v, e);
        var calc = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(e, v), analise: an);
        bool temAviso = an.Avisos.Any(a => a.StartsWith(AnaliseViga.InicioAvisoPesoLaje) && a.Contains("PP,laje") && a.Contains("seção composta"));
        Assert.Equal(avisa, temAviso);
        // na memória das cargas: passo A2 da análise e passo 1 do dimensionamento
        var a2 = MemoriaAnaliseViga.PassosAnalise(an, e).Single(p => p.Titulo.StartsWith("A2."));
        Assert.Equal(avisa, a2.Linhas.Any(l => l.Contains(AnaliseViga.InicioAvisoPesoLaje)));
        Assert.Equal(avisa, calc.Memoria.Single(p => p.Titulo.StartsWith("1.")).Linhas.Any(l => l.Contains(AnaliseViga.InicioAvisoPesoLaje)));
    }

    // ------------------------------------------------------------------ item 5: Vc com a protensão e o trecho do cisalhamento

    [Fact]
    public void Vc_ComProtensao_UsaOMSdMaximoDoSemitramo()
    {
        var ent = VigaProtensaoCalculoTests.Rotulada();
        var r = VigaProtensaoCalculoTests.Rodar(VigaProtensaoCalculoTests.Viga("1|4|12.7|0|0|14"), ent);
        var m = r.Modelos.Single(); var ct = m.Contas;
        double meio = (m.Xa + m.Xb) / 2;
        double maxE = Enumerable.Range(0, m.X.Length).Where(j => m.X[j] >= m.Xa - 1e-6 && m.X[j] <= meio + 1e-6).Max(j => m.MSd[j]) * 100;   // kN·cm
        int i50 = Array.FindIndex(m.X, x => Math.Abs(x - 50) < 1e-6);
        // perto do apoio o MSd da estação é pequeno; o do Vc é o maior do semitramo (17.4.2.2 b)
        Assert.True(m.MSd[i50] * 100 < 0.5 * maxE);
        Assert.Equal(maxE, ct.MSdVc[i50], 6);
        Assert.Equal(Cisalhamento.VcComProtensao(m.Vc0[i50], m.M0[i50] * 100, maxE), m.Vc[i50], 6);
        Assert.True(m.Vc[i50] < 2 * m.Vc0[i50] - 1);   // antes: Vc → 2·Vc0 perto do apoio
    }

    [Fact]
    public void Cisalhamento_Protendida_ComecaNaFaceDoDente()
    {
        var v = Protendida(x => { x["H"] = "75"; x["ExtE"] = "DG 45x25"; x["ExtD"] = "DG 45x25"; });
        var r = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 8 });
        Assert.NotNull(r.Protensao);
        foreach (var m in r.Protensao.Modelos)
        {
            Assert.Equal(25, m.XIniCortante, 6);
            Assert.Equal(975, m.XFimCortante, 6);
            Assert.InRange(m.XVSdSobreVRd2Max, 25 - 1e-6, 975 + 1e-6);
        }
        // KP26 e KP27 com x fora do dente
        foreach (var cod in new[] { "KP26", "KP27" })
        {
            var q = r.Verificacoes.Single(k => k.Codigo == cod);
            double xv = Numeros(q.Valor.Substring(q.Valor.IndexOf("x =", StringComparison.Ordinal)))[0];
            Assert.InRange(xv, 25 - 0.5, 975 + 0.5);
        }
        Assert.Contains(r.Protensao.Memoria.Single(p => p.Titulo.StartsWith("P8.")).Linhas, l => l.Contains("face do recorte"));
    }

    // ------------------------------------------------------------------ item 6: dicas por fibra e ELS-D só com protensão

    [Fact]
    public void ElsD_SoOndeHaProtensao_EDicaPorFibra()
    {
        var r = CalculoViga.Calcular(Protendida(), new CargasViga { G = 10, Q = 8 });
        foreach (var m in r.Protensao.Modelos)
        {
            foreach (var cod in new[] { "KP16", "KP17" })
            {
                var it = m.Itens.Single(i => i.Codigo == cod);
                int i0 = Array.FindIndex(m.X, x => Math.Abs(x - it.X) < 1e-9);
                Assert.True(m.PInf[i0] > 1e-6, $"{cod} em x = {it.X} sem protensão");   // antes: x = 0, P∞ = 0
            }
            // os limites do ELS-D não colorem as estações sem protensão
            var lD = m.LimitesTensao.First(l => l.Codigo == "KP17");
            int semP = Array.FindIndex(m.PInf, p => p <= 1e-6);
            Assert.True(semP >= 0);
            Assert.Equal(ClasseLimite.Neutro, lD.Classe(99, semP));
        }
        // tração no topo: a dica não manda aumentar a protensão
        foreach (var q in r.Verificacoes.Where(v => v.Codigo == "KP14" || v.Codigo == "KP16").Where(v => !string.IsNullOrEmpty(v.Dica)))
        {
            Assert.DoesNotContain("Aumente a protensão", q.Dica);
            Assert.Contains("topo", q.Dica);
        }
        Assert.Contains(r.Verificacoes, v => v.Codigo == "KP16" && v.Situacao == SituacaoVerificacao.NaoAtende && v.Dica.Contains("isole cordoalhas"));
    }

    // ------------------------------------------------------------------ item 7: negativa da ligação na capa

    [Fact]
    public void NegativaNaCapa_Protendida_KP24PropoeAAreaNaCapa()
    {
        var v = Protendida(x => { x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "10"; });
        var e = new EntradaAnaliseViga { Rotulado = true, Semirrigido = true, AlfaRE = 0.1, AlfaRD = 0.1, ApoioE = 10, ApoioD = 10, VigaCP = 10, VigaSC = 8 };
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(e, v), analise: AnaliseViga.Rodar(v, e));
        // o porta-estribo da peça não confere mais o negativo com capa (antes: KP23 NÃO ATENDE com 0,62 cm² no topo da peça)
        Assert.DoesNotContain(r.Verificacoes, q => q.Codigo == "KP23");
        var kp24 = r.Verificacoes.Single(q => q.Codigo == "KP24");
        Assert.Equal(SituacaoVerificacao.Conferir, kp24.Situacao);
        Assert.Contains("capa", kp24.Descricao);
        double asCapa = Numeros(kp24.Valor)[0];
        Assert.True(asCapa > 0);
        var semi = r.Protensao.Modelos.Single(m => m.AsNecNeg != null && m.AsNecNeg.Max() > 0);
        Assert.Equal(semi.AsNecNeg.Max(), asCapa, 2);
        // d até a armadura da capa: topo do 2º estágio (70 + 10) − (cobrimento + estribo + ø10/2)
        double cob = v.Numero("CobTopo"), est = v.Numero("EstBitola") > 0 ? v.Numero("EstBitola") : 6.3;
        Assert.Equal(80 - (cob + est / 10 + 0.5), semi.DNegativaCapa, 6);
    }

    [Fact]
    public void NegativaNaCapa_ConcretoArmado_PropoeAAreaNaCapa()
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "25"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40";
        v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10";
        var e = new EntradaAnaliseViga { Rotulado = true, Semirrigido = true, AlfaRE = 0.5, AlfaRD = 0.5, ApoioE = 15, ApoioD = 15, VigaCP = 10, VigaSC = 8 };
        var r = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(e, v), analise: AnaliseViga.Rodar(v, e));
        var k22 = r.Verificacoes.Where(q => q.Codigo == "K22").ToList();
        Assert.Equal(2, k22.Count);   // antes: só um aviso, sem conta
        Assert.All(k22, q =>
        {
            Assert.Equal(SituacaoVerificacao.Conferir, q.Situacao);
            Assert.Contains("na capa", q.Descricao);
            Assert.True(Numeros(q.Valor)[0] > 0);
        });
        Assert.Contains(r.Avisos, a => a.StartsWith("Negativa da ligação na capa"));
        var m5b = r.Memoria.Single(p => p.Titulo.StartsWith("5b.") && p.Titulo.Contains("capa"));
        // conferência à mão (retângulo 25 cm comprimido no fundo, C40, CA-50): 0,85·fcd·b·0,8x·(d − 0,4x) = Md → As = 0,85·fcd·b·0,8x/fyd
        var linha = m5b.Linhas.First(l => l.StartsWith("Ponta esquerda"));
        var nums = Numeros(linha.Substring(linha.IndexOf("a maior área", StringComparison.Ordinal)));   // x, Md−, d, As
        double md = Math.Abs(nums[1]) * 100, d = nums[2], fcd = 4.0 / 1.4, fyd = 50 / 1.15, b = 25;
        double y = d - Math.Sqrt(d * d - 2 * md / (0.85 * fcd * b));   // y = 0,8·x, raiz da equação do 2º grau
        double asMao = 0.85 * fcd * b * y / fyd;   // Md e d da memória já arredondados: 1 % de folga
        Assert.InRange(nums[3], 0.99 * asMao, 1.01 * asMao);
        Assert.Equal(60 + 10 - (v.Numero("CobTopo") + (v.Numero("EstBitola") > 0 ? v.Numero("EstBitola") : 6.3) / 10 + 0.5), d, 1);
    }

    // ------------------------------------------------------------------ item 3: tolerância única

    [Fact]
    public void Tolerancia_Unica_RelativaAoLimite()
    {
        Assert.Equal(0.001, ToleranciaVerificacao.Relativa);
        Assert.True(ToleranciaVerificacao.Atende(3.483, 3.48, true));      // 0,09 % acima: atende
        Assert.False(ToleranciaVerificacao.Atende(3.49, 3.48, true));      // 0,29 % acima: não atende
        Assert.True(ToleranciaVerificacao.Atende(-21.02, -21, false));     // compressão: limite inferior negativo
        Assert.False(ToleranciaVerificacao.Atende(-21.03, -21, false));
        Assert.True(ToleranciaVerificacao.Atende(1.998, 2, false));        // armadura: 0,1 % abaixo
        Assert.False(ToleranciaVerificacao.Atende(1.99, 2, false));
        // limite zero (ELS-D): 0,1 % da escala (fct,f)
        Assert.True(ToleranciaVerificacao.Atende(0.003, 0, true, 4.0));
        Assert.False(ToleranciaVerificacao.Atende(0.005, 0, true, 4.0));
        Assert.False(ToleranciaVerificacao.Atende(double.NaN, 1, true));
    }

    [Fact]
    public void Tolerancia_TextoComAsCasasQueDecidem()
    {
        Assert.Equal(("3,483", "3,480"), ToleranciaVerificacao.Textos(3.4831, 3.48, "0.00"));
        Assert.Equal(("3,49", "3,48"), ToleranciaVerificacao.Textos(3.49, 3.48, "0.00"));
        Assert.Equal(("3,48", "3,48"), ToleranciaVerificacao.Textos(3.48, 3.48, "0.00"));
        Assert.Equal(("12,31", "12,27"), ToleranciaVerificacao.Textos(12.31, 12.27, "0.#"));   // "0.#": 12,3 × 12,3 → uma casa a mais
    }

    [Fact]
    public void K44_NoBNoLimite_NaoAcusaFalsoAlarme()
    {
        // o banzo do nó B é dimensionado para σ = fcd3: antes saía "17,28 MPa > 17,28 MPa → NÃO ATENDE" com o banzo cabendo
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "20"; v["H"] = "75"; v["L"] = "700"; v["Fck"] = "40"; v["ExtE"] = "DG 45x25"; v["ExtD"] = "DG 45x25";
        var r = CalculoViga.Calcular(v, new CargasViga { G = 70, Q = 40 });
        var k44 = r.Verificacoes.Where(q => q.Codigo == "K44").ToList();
        Assert.Equal(2, k44.Count);
        Assert.All(k44, q => Assert.Equal(SituacaoVerificacao.Ok, q.Situacao));
        Assert.DoesNotContain(r.Memoria.SelectMany(m => m.Linhas), l => l.Contains("17,28 MPa > 17,28 MPa"));
    }
}
