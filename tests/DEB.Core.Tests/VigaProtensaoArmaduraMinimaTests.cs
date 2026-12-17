using System;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// D83: na viga protendida, o Md,mín (NBR 6118, 17.3.5.2.1) vale em todas as seções do vão — perto dos apoios, onde as cordoalhas ainda não
/// ancoraram, quem o resiste é a armadura passiva — e a armadura de compressão é calculada quando o x/d passa do limite (14.6.4.3).
/// Mesma viga dos casos de referência (30 × 70, L = 10 m, fck 40).
/// </summary>
[Collection("Pilar")]
public class VigaProtensaoArmaduraMinimaTests
{
    private const string UmaFiada = "1|4|12.7|0|0|14";
    private const string MuitaCordoalha = "1|8|12.7|0|0|14;2|6|12.7|0|0|14";

    private static ResultadoProtensao Rodar(string cordoalhas, double asInf, double asSup)
    {
        var v = VigaProtensaoCalculoTests.Viga(cordoalhas); var ent = VigaProtensaoCalculoTests.Rotulada();
        return CalculoProtensao.Calcular(v, AnaliseViga.Rodar(v, ent), ent, new PassivaProtensao { As = asInf, YAs = 5, AsSup = asSup, CsSup = 4, BitolaMm = 12.5 }, null);
    }

    private static SituacaoVerificacao Sit(ResultadoProtensao r, string cod) => r.Verificacoes.Where(x => x.Codigo == cod).Max(x => x.Situacao);

    [Fact]
    public void MdMin_ValeEmTodoOVao_NoApoioAPassivaResisteSozinha()
    {
        var r = Rodar(UmaFiada, 2, 1); var m = r.Modelos.Single();
        int iAp = Array.FindIndex(m.X, x => x >= m.Xa - 1e-6);
        // no apoio as cordoalhas não têm ancoragem: a passiva do Md,mín é a de uma seção armada, As = Md,mín/(fyd·z), com z entre 0,9·d e d
        double fyd = 50 / 1.15, d = 65, need = m.AsNecMdMin.Max();
        Assert.Equal(need, m.AsNecMdMin[iAp], 9);
        Assert.InRange(need, m.MdMin * 100 / (fyd * d), m.MdMin * 100 / (fyd * 0.9 * d));
        // no meio do vão as cordoalhas resistem ao Md,mín sozinhas
        Assert.Equal(0, m.AsNecMdMin[m.IMeio], 9);
        Assert.True(r.AsPassivaNec >= need - 1e-9);
        // com 2 cm² não atende (antes da D83, com o Md,mín só no meio do vão, atendia); com a necessária, atende
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP21"));
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP22"));
        var ok = Rodar(UmaFiada, r.AsPassivaNec * 1.001, 1);
        Assert.Equal(SituacaoVerificacao.Ok, Sit(ok, "KP21"));
        Assert.Equal(SituacaoVerificacao.Ok, Sit(ok, "KP22"));
        Assert.True(ok.Modelos.Single().MRdNoMdMin >= ok.Modelos.Single().MdMin - 1e-6);
    }

    [Fact]
    public void TaxaMinima_NaSecaoDeMenosCordoalhaAderente()
    {
        // 0,15 %·Ac = 3,15 cm²: no apoio não há cordoalha aderente, a passiva conta sozinha
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(Rodar(UmaFiada, 2, 1), "KP33"));
        Assert.Equal(SituacaoVerificacao.Ok, Sit(Rodar(UmaFiada, 3.2, 1), "KP33"));
    }

    [Fact]
    public void SemExcessoDeArmadura_NaoHaArmaduraDeCompressao()
    {
        var r = Rodar(UmaFiada, 2, 1); var m = r.Modelos.Single();
        Assert.Equal(0, r.AsCompNec, 9);
        Assert.Equal(0, m.AsCompConsiderada, 9);
        Assert.DoesNotContain(r.Verificacoes, x => x.Codigo == "KP34");
        Assert.Equal(m.XdMeio, m.XdMax, 9);
    }

    [Fact]
    public void XdAcimaDoLimite_CalculaAArmaduraDeCompressao()
    {
        // 14 cordoalhas numa 30 × 70: a linha neutra passa de 0,45·d com armadura simples
        var r = Rodar(MuitaCordoalha, 4, 1); var m = r.Modelos.Single();
        Assert.True(r.AsCompNec > 1 && !double.IsInfinity(r.AsCompNec), $"As' = {r.AsCompNec}");
        Assert.Equal(1, m.AsCompConsiderada, 9);
        Assert.True(m.XdMax > 0.45);
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP25"));
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP34"));
        // com a armadura de compressão necessária o x/d fica no limite e o MRd sobe
        var ok = Rodar(MuitaCordoalha, 4, r.AsCompNec * 1.001); var mo = ok.Modelos.Single();
        Assert.Equal(SituacaoVerificacao.Ok, Sit(ok, "KP25"));
        Assert.Equal(SituacaoVerificacao.Ok, Sit(ok, "KP34"));
        Assert.InRange(mo.XdMax, 0.44, 0.45 + 1e-6);
        Assert.True(mo.MRdMeio > m.MRdMeio);
        // com menos armadura de compressão que a necessária, não atende
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(Rodar(MuitaCordoalha, 4, r.AsCompNec * 0.9), "KP25"));
    }
}
