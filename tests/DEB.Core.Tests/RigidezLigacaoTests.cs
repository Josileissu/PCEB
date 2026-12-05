using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>D76: αR pela armadura da capa (NBR 9062:2017, 5.1.2.10 e Tabela 1), conferido contra o adotado (K52).</summary>
[Collection("Pilar")]
public class RigidezLigacaoTests
{
    private static readonly ConfiguracaoArmadura Cfg = new ConfiguracaoArmadura();

    [Fact]
    public void Tipologia1_ContaAMao()
    {
        // Led = 25·1,25 + 10 = 41,25 cm; Rsec = 0,75·5·21000·60²/41,25 = 6 872 727 kN·cm/rad;
        // αR = 1/(1 + 3·4·10⁹/(6 872 727·1000)) = 1/(1 + 1,74603) = 0,36416
        var c = RigidezLigacaoNegativa.Calcular(RigidezLigacaoNegativa.Achar("1"), 5, 60, 12.5, 10, 4e9, 1000);
        Assert.Equal(41.25, c.Led, 9);
        Assert.Equal(6872727.27, c.Rsec, 1);
        Assert.Equal(0.36416, c.AlfaR, 5);
        // o Rsec pelo αR (o da análise) volta ao mesmo número
        Assert.Equal(c.Rsec, AnaliseViga.RsecPorAlfaR(c.AlfaR, 4e9, 1000), 3);
    }

    [Fact]
    public void Tipologias4e6_DaTabela()
    {
        var t4 = RigidezLigacaoNegativa.Calcular(RigidezLigacaoNegativa.Achar("4"), 5, 60, 12.5, 10, 4e9, 1000);
        Assert.Equal(0.85, t4.AlfaR, 9);
        var t6 = RigidezLigacaoNegativa.Calcular(RigidezLigacaoNegativa.Achar("6b"), 5, 60, 12.5, 10, 4e9, 1000);
        Assert.Equal(25 * 1.25, t6.Led, 9);   // sem La
        Assert.Equal(30 * 1.25, RigidezLigacaoNegativa.Calcular(RigidezLigacaoNegativa.Achar("6L"), 5, 60, 12.5, 10, 4e9, 1000).Led, 9);
        Assert.Equal(1.0, RigidezLigacaoNegativa.Achar("2").K, 9);
        Assert.Equal(0.85, RigidezLigacaoNegativa.Achar("5").K, 9);
        Assert.Null(RigidezLigacaoNegativa.Achar(""));
        Assert.Null(RigidezLigacaoNegativa.Achar("7"));
    }

    private static DadosVigaJanela Ex8(string tipologia)
    {
        var d = ExemplosJanelaViga.Vigas().First(v => v.Id == "ex8").Copia();
        d.Entrada.LigacaoTipologia = tipologia; d.Entrada.LigacaoLa = 15; d.Entrada.LigacaoPhi = 16;
        return d;
    }

    [Fact]
    public void ArmadaComCapa_K52PorPonta_ComAContaDaK22()
    {
        Assert.DoesNotContain(CalculoJanelaViga.Rodar(Ex8(""), Cfg).Calculo.Verificacoes, x => x.Codigo == "K52");
        var cj = CalculoJanelaViga.Rodar(Ex8("1"), Cfg);
        var r = cj.Calculo;
        var k52 = r.Verificacoes.Where(x => x.Codigo == "K52").ToList();
        Assert.Equal(2, k52.Count);
        Assert.Equal(2, r.AlfaRLigacao.Count);
        var an = r.Contexto.Analise;
        foreach (var (lado, asNec, d) in r.NegativasNaCapa)
        {
            var conta = RigidezLigacaoNegativa.Calcular(RigidezLigacaoNegativa.Achar("1"), asNec, d, 16, 15, an.EIsec, an.Vao);
            Assert.Equal(conta.AlfaR, r.AlfaRLigacao.Single(q => q.Lado == lado).AlfaR, 9);
            var k = k52.Single(x => x.Descricao.Contains(lado));
            var semi = an.Modelos.First(m => m.AlfaRE > 0 || m.AlfaRD > 0);
            double adot = lado == "esquerda" ? semi.AlfaRE : semi.AlfaRD;
            bool rotulado = an.Modelos.Any(m => m.AlfaRE <= 0 && m.AlfaRD <= 0);
            var esperada = ToleranciaVerificacao.Excede(conta.AlfaR, adot) ? SituacaoVerificacao.NaoAtende
                : !rotulado && ToleranciaVerificacao.Falta(conta.AlfaR, adot) ? SituacaoVerificacao.Conferir : SituacaoVerificacao.Ok;
            Assert.Equal(esperada, k.Situacao);
            Assert.Contains("As = ", k.Solicitacao);
        }
        Assert.Contains(r.Memoria, m => m.Titulo.StartsWith("5e."));
        // a entrada vai e volta pelo JSON da janela
        var volta = ContratoJanelaViga.DeJson(ContratoJanelaViga.ParaJson(Ex8("6L")));
        Assert.Equal("6L", volta.Entrada.LigacaoTipologia);
        Assert.Equal(15, volta.Entrada.LigacaoLa, 9);
        Assert.Equal(16, volta.Entrada.LigacaoPhi, 9);
    }

    [Fact]
    public void Corrigir_AdotaOAlfaRDaLigacao()
    {
        // αR adotado bem abaixo do da ligação (tipologia 2, a mais rígida): K52 NÃO ATENDE; o Corrigir sobe o αR adotado até atender
        var v = Ex8("2");
        v.Entrada.AlfaRE = v.Entrada.AlfaRD = 0.04;
        var alvo = RespostaJanelaViga.Verificacoes(CalculoJanelaViga.Rodar(v, Cfg)).First(x => x.Codigo == "K52");
        Assert.Equal(SituacaoVerificacao.NaoAtende, alvo.Situacao);
        var r = CorrecaoViga.Propor(v, alvo.Codigo, alvo.Descricao, Cfg);
        var p = r.Propostas.FirstOrDefault(q => q.Id == "alfaR+");
        Assert.True(p != null, r.Mensagem + " | " + string.Join("; ", r.Propostas.Select(q => q.Id)));
        Assert.True(p.Viga.Entrada.AlfaRE > 0.04);
        var depois = RespostaJanelaViga.Verificacoes(CalculoJanelaViga.Rodar(p.Viga, Cfg));
        Assert.Equal(SituacaoVerificacao.Ok, depois.First(x => x.Codigo == "K52" && x.Descricao == alvo.Descricao).Situacao);
    }
}
