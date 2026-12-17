using System;
using System.Globalization;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Motor;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Cálculo da viga protendida por pré-tração (D55), por grupo de cordoalhas. (a) Casos com grupos iguais e isolamento simétrico
/// comparados com o motor de referência em JavaScript (fora do Git), rodado no node com a mesma entrada (seção 30 × 70, L = 10 m,
/// apoios nas pontas, rotulado, fck 40 / fcj 25, CP-190 RB ø12,7 a 14 tf, U = 70 %, tj = 1 dia, CAA II; CP = 10 e SC = 8 kN/m;
/// As = 2 cm² a 5 cm, As' = 1 cm² a 4 cm do topo). Tolerância: 0,5 % nos valores e 0,02 MPa nas tensões — o C# lê os momentos
/// do AnaliseViga (estações a cada ℓ/40, interpolados linearmente: erro de até (1/40)² do momento máximo) e trata as perdas por
/// grupo (no motor, uma resultante única); as diferenças observadas ficaram abaixo de 0,2 %. (b) Coerência por grupo. (c) Cultura.
/// D73 (03/12/2026): o Vc com a protensão usa o MSd,máx do semitramo (NBR 6118, 17.4.2.2 b); o motor usa o MSd da própria estação — o Vc
/// perto do apoio deixou de seguir o motor (o valor do motor fica no comentário de cada caso).
/// </summary>
[Collection("Pilar")]
public class VigaProtensaoCalculoTests
{
    internal static ValoresTemplate Viga(string cordoalhas, Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "30"; v["H"] = "70"; v["L"] = "1000"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta"; v["Fck"] = "40"; v["FcjSaque"] = "25";
        v["Protendida"] = "Sim"; v["Cordoalhas"] = cordoalhas; v["LiberacaoGradual"] = "Sim"; v["ClasseAgressividade"] = "II";
        v[TemplateVigaPreMoldada.ParTopoAto] = TemplateVigaPreMoldada.TopoAtoLimita;   // como o motor de referência (D85: o padrão admite a fissura)
        ajustar?.Invoke(v);
        return v;
    }

    internal static PassivaProtensao Passiva() => new PassivaProtensao { As = 2, YAs = 5, AsSup = 1, CsSup = 4, BitolaMm = 12.5 };

    internal static ResultadoProtensao Rodar(ValoresTemplate v, EntradaAnaliseViga ent, EntradaProtensao ep = null) =>
        CalculoProtensao.Calcular(v, AnaliseViga.Rodar(v, ent), ent, Passiva(), ep);

    internal static EntradaAnaliseViga Rotulada(double cp = 10, double sc = 8) =>
        new EntradaAnaliseViga { Rotulado = true, Semirrigido = false, ApoioE = 0, ApoioD = 0, VigaCP = cp, VigaSC = sc };

    private static void Perto(double esperado, double obtido, double rel = 0.005, double abs = 1e-6) =>
        Assert.True(Math.Abs(esperado - obtido) <= Math.Max(abs, rel * Math.Abs(esperado)), $"esperado {esperado}, obtido {obtido}");

    private static void Tensao(double esperado, double obtido) => Perto(esperado, obtido, 0.005, 0.02);

    private const string UmaFiada = "1|4|12.7|0|0|14";
    private const string DuasFiadas = "1|4|12.7|0|0|14;2|2|12.7|100|100|14";

    // ------------------------------------------------------------------------------------------- (a) motor de referência
    [Fact]
    public void ReferenciaJs_UmaFiada()
    {
        var r = Rodar(Viga(UmaFiada), Rotulada());
        var g = r.Grupos.Single(); var m = r.Modelos.Single(); int i = m.IMeio; var s = m.Grupos[0];
        int i50 = Array.FindIndex(m.X, x => Math.Abs(x - 50) < 1e-6);
        Perto(113.801408, g.Lbpt); Perto(3.06375, r.Fluencia); Perto(0.3889375, r.RetracaoPorMil); Perto(21, r.EspessuraFicticia);
        Perto(1384.993031, g.Sigma1, 1e-6);
        Perto(41.409911, s.PerdaEncurtamento[i]); Perto(1343.583120, s.Sigma0[i], 1e-4);
        Perto(68.539201, s.PerdaRetracao[i]); Perto(88.374476, s.PerdaFluencia[i]); Perto(57.785863, s.PerdaRelaxacao[i]);
        Perto(1128.883580, s.SigmaInf[i], 1e-4);
        Perto(530.446616, m.P0[i]); Perto(445.683237, m.PInf[i]); Perto(236.314163, m.P0[i50]); Perto(205.411376, m.PInf[i50]);
        var ato = m.Tensoes[CombinacaoProtensao.Ato];
        Tensao(3.245521, ato.Topo.Max()); Tensao(-8.764024, ato.Base.Min());
        Tensao(-6.078221, m.Tensoes[CombinacaoProtensao.Frequente].Topo[i]); Tensao(1.833619, m.Tensoes[CombinacaoProtensao.Frequente].Base[i]);
        Tensao(1.425455, m.Tensoes[CombinacaoProtensao.QuasePermanente].Base[i]); Tensao(4.282598, m.Tensoes[CombinacaoProtensao.Rara].Base[i]);
        Perto(406.875014, m.MSd[i]); Perto(415.051822, m.MRdMeio); Perto(0.199600, m.XdMeio); Perto(1533.930214, m.SigmaPdMeio); Perto(89.404766, m.MdMin);
        Perto(146.475003, m.VSd[i50]); Perto(244.126857, m.Vc[i50]);   // D73: MSd,máx do semitramo (o motor: o MSd da estação → 2·Vc0 = 409,80)
        Perto(1263.6, m.VRd2[i50]); Perto(4.210586, m.Asw[i50]); Perto(65, m.AlturaUtil[i50]);
        Perto(-0.586964, m.FlechaAto[i]); Perto(0.242977, m.FlechaImediata[i]); Perto(0.987398, m.FlechaInfinita[i]); Perto(0.381092, m.FlechaVariavel[i]);
        // cabeçalho do relatório: MRd só com Ap, perda total, reações
        Perto(366.181696, m.MRdMeioSoAp); Perto(20.413708, m.PerdaTotalPctMeio); Perto(76.25, m.ReacaoE.G); Perto(40, m.ReacaoE.Q); Perto(76.25, m.ReacaoD.G);
        Perto(415.051822 / 406.875014, m.MRdSobreMSdMin, 0.01);
        var sec = m.NaSecao(i); Assert.Equal(m.PInf[i], sec.PInf, 9); Assert.Equal(m.Grupos.Count, sec.PInfPorGrupo.Length);
        // D83: o motor exige o Md,mín só no meio do vão; a envoltória (r.AsPassivaNec) agora inclui o Md,mín junto aos apoios
        Perto(1.662380, m.AsNec[i], 0.01); Assert.True(r.AsPassivaNec > 3); Perto(3.682621, r.AsAtoTopo); Assert.Equal(0, r.AsAtoBase, 6); Perto(1.562272, r.AsFretagem);
        // mesmas situações do motor: tração no topo no ato e As' do ato não atendem; ELS-D (quase permanente) não atende na base
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP3"));
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP7"));
        Assert.Equal(SituacaoVerificacao.Ok, Sit(r, "KP15"));
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP17"));
        Assert.Equal(SituacaoVerificacao.Ok, Sit(r, "KP20"));
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP22"));   // D83 (no motor atende: Md,mín só no meio do vão)
    }

    [Fact]
    public void ReferenciaJs_DuasFiadasComIsolamentoSimetrico()
    {
        // o motor trata as perdas pela resultante; aqui cada grupo tem as suas — as totais ficam iguais a 0,01 %
        var r = Rodar(Viga(DuasFiadas), Rotulada());
        var m = r.Modelos.Single(); int i = m.IMeio; int i50 = Array.FindIndex(m.X, x => Math.Abs(x - 50) < 1e-6);
        Perto(782.609295, m.P0[i]); Perto(634.354729, m.PInf[i]); Perto(206.538530, m.PInf[i50]);
        Tensao(4.026914, m.Tensoes[CombinacaoProtensao.Ato].Topo.Max()); Tensao(-12.196218, m.Tensoes[CombinacaoProtensao.Ato].Base.Min());
        Tensao(-5.097927, m.Tensoes[CombinacaoProtensao.Frequente].Topo[i]); Tensao(-0.943546, m.Tensoes[CombinacaoProtensao.Frequente].Base[i]);
        Tensao(-1.351710, m.Tensoes[CombinacaoProtensao.QuasePermanente].Base[i]); Tensao(1.505433, m.Tensoes[CombinacaoProtensao.Rara].Base[i]);
        Perto(561.050641, m.MRdMeio); Perto(0.265352, m.XdMeio); Perto(238.638043, m.Vc[i50]);   // D73 (motor: 400,95)
        Perto(1234.111936, m.VRd2[i50]);
        Perto(-0.911665, m.FlechaAto[i]); Perto(0.220181, m.FlechaInfinita[i], 0.01); Perto(4.203099, r.AsAtoTopo); Perto(2.343408, r.AsFretagem);
        // perda média ponderada pelos grupos = a do motor (Δσ total 250,35 MPa no meio do vão)
        double dTot = m.Grupos.Select((s, k) => r.Grupos[k].Ap * (s.PerdaRetracao[i] + s.PerdaFluencia[i] + s.PerdaRelaxacao[i])).Sum() / r.Grupos.Sum(g => g.Ap);
        Perto(250.345435, dTot, 0.005);
        Assert.Equal(SituacaoVerificacao.Ok, Sit(r, "KP17"));   // agora a base fica comprimida na quase permanente (como no motor)
    }

    [Fact]
    public void ReferenciaJs_SecaoCompostaComCapa()
    {
        // D63 (ajuste do engenheiro, 01/12/2026): a mesa colaborante da protensão passou a ser a do desenho (CapaViga). A viga 30 × 70 sem aba
        // de laje nem ressalto não recebe laje lateral: a capa fica retangular, bf = bw = 30 cm. O motor de referência (e este teste até
        // então) usava uma mesa própria pela largura de influência dos dois lados, bf = 30 + 2·mín(0,1·1000; 0,5·(500 − 30)) = 230 cm.
        // Os valores da seção composta abaixo foram regravados do núcleo com bf = 30 (o que depende só da peça sozinha — a concretagem
        // da capa, KP10 e KP13 — continua igual ao motor). Antes (bf = 230): σ freq. topo −5,615 / base 1,697; QP base 1,288 / topo da
        // capa −1,038; rara base 4,150 MPa; MRd 708,82 kN·m; x/d 0,0843; Md,mín 167,38 kN·m; Vc 464,11 kN; flechas 0,874 e 0,247 cm;
        // As,nec 0,454 cm².
        var ent = Rotulada(5, 0);
        ent.LajePP = new CargaLaje { Valor = 2.5, VaoInfluencia = 5 };   // capa de 10 cm × 25 kN/m³ na largura de influência (como o motor)
        ent.LajeSC = new CargaLaje { Valor = 3, VaoInfluencia = 5 };
        ent.FckCapa = 30;
        var r = Rodar(Viga(DuasFiadas, v => { v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10"; }), ent);
        var m = r.Modelos.Single(); int i = m.IMeio; int i50 = Array.FindIndex(m.X, x => Math.Abs(x - 50) < 1e-6);
        Perto(30, m.LarguraColaborante);
        Assert.Equal("retangular", m.Capa.Forma);
        Tensao(-8.205354, m.Tensoes[CombinacaoProtensao.Frequente].Topo[i]); Tensao(3.131527, m.Tensoes[CombinacaoProtensao.Frequente].Base[i]);
        Tensao(2.527790, m.Tensoes[CombinacaoProtensao.QuasePermanente].Base[i]); Tensao(-3.334983, m.Tensoes[CombinacaoProtensao.QuasePermanente].TopoCapa[i]);
        Tensao(6.753948, m.Tensoes[CombinacaoProtensao.Rara].Base[i]);
        Perto(660.625009, m.MSd[i]); Perto(641.186331, m.MRdMeio); Perto(0.270786, m.XdMeio, 0.01); Perto(113.330849, m.MdMin);
        Perto(237.825002, m.VSd[i50]); Perto(266.542297, m.Vc[i50]);   // D73 (motor: 413,57)
        Perto(1428.511936, m.VRd2[i50]); Perto(73.483124, m.AlturaUtil[i50]);
        Perto(1.531560, m.FlechaInfinita[i]); Perto(0.501837, m.FlechaVariavel[i]); Perto(2.801129, m.AsNec[i], 0.01);   // D83: no meio do vão, como o motor
        // construção: concretagem da capa (motor: tração na base 1,2503 MPa; ELU 363,44 ≤ 561,05 kN·m) — a peça sozinha, sem a mesa
        Tensao(1.250318, double.Parse(r.Verificacoes.First(x => x.Codigo == "KP10").Valor.Split(' ')[0].Replace(',', '.'), CultureInfo.InvariantCulture));
        Assert.Contains(r.Verificacoes, x => x.Codigo == "KP13" && x.Valor.StartsWith("363,4") && x.Limite.Contains("561,0"));
        Assert.Equal(SituacaoVerificacao.NaoAtende, Sit(r, "KP17"));
    }

    [Fact]
    public void MesaColaboranteDaProtensaoEADoDesenho()
    {
        // D63 (ajuste de 01/12/2026): abas de laje dos dois lados = capa em T; a da protensão é a mesma da folha e do concreto armado, com a
        // pela opção da viga (aqui 0,60ℓ) e b2 por lado; o mesmo para os dois modelos (rotulado e semirrígido)
        void Ajustar(ValoresTemplate v)
        {
            v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10"; v["Aba"] = TemplateVigaPreMoldada.AbaDois; v["AbaLargura"] = "15"; v["AbaAltura"] = "20";
            v[TemplateVigaPreMoldada.ParCapaA] = TemplateVigaPreMoldada.CapaADuas; v["SegEstagioB2E"] = "80"; v["SegEstagioB2D"] = "0";
        }
        var vv = Viga(UmaFiada, Ajustar);
        var ent = new EntradaAnaliseViga { Rotulado = true, Semirrigido = true, ApoioE = 0, ApoioD = 0, VigaCP = 10, VigaSC = 8, FckCapa = 30 };
        var r = Rodar(vv, ent);
        Assert.Equal(2, r.Modelos.Count);
        double b1E = Math.Min(0.1 * 0.6 * 1000, 0.5 * 80), b1D = 0.1 * 0.6 * 1000;   // 40 (b2 manda) e 60
        foreach (var m in r.Modelos)
        {
            Assert.Equal("T", m.Capa.Forma);
            Perto(30 + b1E + b1D, m.LarguraColaborante);
            Perto(600, m.Capa.A);
        }
        // a mesma capa do desenho (LerCapa com o vão de cálculo) e do concreto armado
        var avisos = new System.Collections.Generic.List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(vv, true, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        var d = TemplateVigaPreMoldada.LerExtremidade(vv, false, TemplateVigaPreMoldada.CatalogoDentes, avisos);
        var cp = TemplateVigaPreMoldada.LerCapa(vv, 30, 1000, e, d, TemplateVigaPreMoldada.LerAba(vv, 70, 1000, e, d, avisos), TemplateVigaPreMoldada.LerRessalto(vv, 30, 70, avisos), 1000);
        Perto(cp.Bf, r.Modelos[0].LarguraColaborante);
        var mem = r.Memoria.SelectMany(p => p.Linhas).ToList();
        Assert.Contains(mem, l => l.Contains("mesa colaborante do desenho") && l.Contains(TemplateVigaPreMoldada.CapaADuas) && l.Contains("0,5·b2"));
    }

    [Fact]
    public void MesaColaboranteDaProtensaoNaSecaoIENaCalha()
    {
        // ajustes do engenheiro de 01/12/2026: na seção I, b1 medido da face da alma (bw = 12; bf = bw + 2·b1); a calha U não leva capa
        var ent = new EntradaAnaliseViga { Rotulado = true, ApoioE = 0, ApoioD = 0, VigaCP = 10, VigaSC = 8, FckCapa = 30 };
        var ri = Rodar(Viga(UmaFiada, v => { v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10"; v["SecaoForma"] = TemplateVigaPreMoldada.SecaoI; }), ent);
        var m = ri.Modelos.First();
        Assert.True(m.Capa.Poligonal);
        Assert.Equal("T", m.Capa.Forma);
        Assert.Equal(12, m.Capa.Bw, 9);
        Perto(12 + m.Capa.B1E + m.Capa.B1D, m.LarguraColaborante);
        Perto(0.1 * m.Capa.A, m.Capa.B1E);
        var ru = Rodar(Viga(UmaFiada, v => { v["SegEstagio"] = "Sim"; v["SegEstagioCapa"] = "10"; v["SecaoForma"] = TemplateVigaPreMoldada.SecaoU; }), ent);
        Assert.Equal(0, ru.Capa, 9);
        Assert.All(ru.Modelos, q => Assert.Null(q.Capa));
        Assert.Contains(TemplateVigaPreMoldada.AvisoCalhaSemCapa, ru.Avisos);
    }

    private static SituacaoVerificacao Sit(ResultadoProtensao r, string cod) => r.Verificacoes.Where(x => x.Codigo == cod).Max(x => x.Situacao);

    // ------------------------------------------------------------------------------------------- (b) por grupo
    [Fact]
    public void ForcaTotalIgualASomaDosGruposEmTodasAsEstacoes()
    {
        var r = Rodar(Viga("1|4|15.2|0|0|18;2|2|12.7|150|0|12;13|2|9.5|0|60|6"), Rotulada());
        var m = r.Modelos.Single();
        for (int i = 0; i < m.X.Length; i++)
        {
            Assert.Equal(m.P0[i], m.Grupos.Sum(g => g.P0[i]), 9);
            Assert.Equal(m.PInf[i], m.Grupos.Sum(g => g.PInf[i]), 9);
            Assert.Equal(m.Pi[i], m.Grupos.Sum(g => g.Pi[i]), 9);
            Assert.True(m.PInf[i] <= m.P0[i] + 1e-9 && m.P0[i] <= m.Pi[i] + 1e-9);
        }
        // cada grupo com a própria área e tensão inicial
        Assert.Equal(1.40, r.Grupos[0].Ap1, 6); Assert.Equal(18 * 100 / 1.40, r.Grupos[0].SigmaPi, 6);
        Assert.Equal(0.987, r.Grupos[1].Ap1, 6); Assert.Equal(0.548, r.Grupos[2].Ap1, 6);
        // ℓbpt ∝ φ·σpi/ηp2 (mesmo concreto): a fiada superior fica em má aderência (9.3.1), ηp2 = 0,7
        Assert.False(r.Grupos[0].MaAderencia); Assert.True(r.Grupos[2].MaAderencia);
        Assert.Equal(0.7 * 15.2 * r.Grupos[0].SigmaPi / (9.5 * r.Grupos[2].SigmaPi), r.Grupos[0].Lbpt / r.Grupos[2].Lbpt, 9);
    }

    [Fact]
    public void EquilibrioDasTensoesPelosGrupos()
    {
        // tensão no ato = −ΣP/A ± ΣPg·eg/W − M/W, refeita com as forças de cada grupo
        var v = Viga("1|4|15.2|0|0|18;2|2|12.7|150|0|12;13|2|9.5|0|60|6");
        var ent = Rotulada();
        var an = AnaliseViga.Rodar(v, ent);
        var r = CalculoProtensao.Calcular(v, an, ent, Passiva());
        var m = r.Modelos.Single(); var S = r.Secao;
        double frac = an.PPViga / an.Linear[CasoViga.PP];
        foreach (int i in new[] { 40, 120, m.IMeio, 300 })
        {
            double P = 0, Pe = 0;
            for (int g = 0; g < r.Grupos.Count; g++) { P += 1.1 * m.Grupos[g].P0[i]; Pe += 1.1 * m.Grupos[g].P0[i] * (S.Yc - r.Grupos[g].Y); }
            double mg1 = an.Modelos[0].Casos[CasoViga.PP].OrderBy(p => Math.Abs(p.X - m.X[i])).First().M * 100 * frac;
            double topo = (-P / S.A + Pe / S.Ws - mg1 / S.Ws) * 10, bas = (-P / S.A - Pe / S.Wi + mg1 / S.Wi) * 10;
            Assert.Equal(topo, m.Tensoes[CombinacaoProtensao.Ato].Topo[i], 1);
            Assert.Equal(bas, m.Tensoes[CombinacaoProtensao.Ato].Base[i], 1);
        }
    }

    [Fact]
    public void SimetriaQuandoOsDadosSaoSimetricos()
    {
        var r = Rodar(Viga("1|4|12.7|0|0|14;2|2|15.2|80|80|18;13|2|9.5|0|0|6"), Rotulada());
        var m = r.Modelos.Single(); int n = m.X.Length;
        for (int i = 0; i < n; i++)
        {
            Perto(m.PInf[i], m.PInf[n - 1 - i], 1e-6, 1e-4);   // Mg1 da análise interpolado: assimetria numérica de 1e-5 kN
            Perto(m.Tensoes[CombinacaoProtensao.Ato].Topo[i], m.Tensoes[CombinacaoProtensao.Ato].Topo[n - 1 - i], 1e-4, 1e-4);
            Perto(m.FlechaInfinita[i], m.FlechaInfinita[n - 1 - i], 1e-4, 1e-5);   // momentos da análise interpolados: assimetria de 1e-6 cm
        }
        Assert.Equal(m.AncoragemE.Fp, m.AncoragemD.Fp, 6);
    }

    [Fact]
    public void IsolamentoAssimetricoContaATransferenciaDeCadaPonta()
    {
        var r = Rodar(Viga("1|4|12.7|0|0|14;2|2|12.7|150|30|14"), Rotulada());
        var g = r.Grupos[1]; var m = r.Modelos.Single(); var s = m.Grupos[1];
        Assert.Equal(0, g.Fator(150), 9);
        Assert.Equal(0.5, g.Fator(150 + g.Lbpt / 2), 9);
        Assert.Equal(1, g.Fator(150 + g.Lbpt), 9);
        Assert.Equal(0, g.Fator(1000 - 30), 9);
        Assert.Equal(1, g.Fator(1000 - 30 - g.Lbpt), 9);
        Assert.Equal(150 + g.Lbpt, g.FimTransfE, 9); Assert.Equal(1000 - 30 - g.Lbpt, g.FimTransfD, 9);
        // a força do grupo 2 a 100 cm da ponta: zero à esquerda (isolada), cheia à direita
        double pE = ResultadoProtensao.Valor(m.X, s.PInf, 100), pD = ResultadoProtensao.Valor(m.X, s.PInf, 1000 - 30 - g.Lbpt - 5);
        Assert.Equal(0, pE, 9);
        Assert.True(pD > 0.95 * s.PInf[m.IMeio]);
        // o grupo 1 (aderente) continua simétrico
        Assert.Equal(m.Grupos[0].Fator[10], m.Grupos[0].Fator[m.X.Length - 11], 9);
    }

    [Fact]
    public void GrupoDivididoNaMesmaFiadaRecuperaOCasoUniforme()
    {
        var a = Rodar(Viga(UmaFiada), Rotulada());
        var b = Rodar(Viga("1|2|12.7|0|0|14;1|2|12.7|0|0|14"), Rotulada());
        var ma = a.Modelos.Single(); var mb = b.Modelos.Single();
        for (int i = 0; i < ma.X.Length; i += 7)
        {
            Assert.Equal(ma.P0[i], mb.P0[i], 6); Assert.Equal(ma.PInf[i], mb.PInf[i], 6);
            Assert.Equal(ma.Tensoes[CombinacaoProtensao.Rara].Base[i], mb.Tensoes[CombinacaoProtensao.Rara].Base[i], 6);
            Assert.Equal(ma.MRd[i], mb.MRd[i], 4);
            Assert.Equal(ma.FlechaInfinita[i], mb.FlechaInfinita[i], 6);
        }
        Assert.Equal(a.AsPassivaNec, b.AsPassivaNec, 4);
    }

    [Fact]
    public void ForcasDiferentesNaMesmaFiadaMantemAForcaInicial()
    {
        var a = Rodar(Viga(UmaFiada), Rotulada());
        var b = Rodar(Viga("1|2|12.7|0|0|12;1|2|12.7|0|0|16"), Rotulada());
        var ma = a.Modelos.Single(); var mb = b.Modelos.Single(); int i = ma.IMeio;
        Assert.Equal(a.Grupos.Sum(g => g.Ap * g.SigmaPi), b.Grupos.Sum(g => g.Ap * g.SigmaPi), 6);
        // a relaxação não é linear em σ: o grupo mais tracionado perde mais (Tabela 8.3); o total fica perto do uniforme
        Assert.True(mb.Grupos[1].PerdaRelaxacao[i] > mb.Grupos[0].PerdaRelaxacao[i]);
        Assert.True(b.Grupos[1].PerdaRelaxacaoInicial > b.Grupos[0].PerdaRelaxacaoInicial);
        Perto(ma.PInf[i], mb.PInf[i], 0.01);
    }

    [Fact]
    public void SemirrigidoCriaHiperestaticoDaProtensao()
    {
        // engaste perfeito nas duas pontas com protensão simétrica: o hiperestático no vão é a média do P·e imposto depois da ligação
        // (rotação total nula) — a variação pelas perdas progressivas, (P∞ − P0)·e (D69)
        var v = Viga(UmaFiada);
        var ent = new EntradaAnaliseViga { Rotulado = false, Semirrigido = true, AlfaRE = 1, AlfaRD = 1, ApoioE = 0, ApoioD = 0, VigaCP = 10, VigaSC = 8 };
        var r = Rodar(v, ent);
        var m = r.Modelos.Single(); var S = r.Secao;
        var pe = m.X.Select((x, i) => (m.PInf[i] - m.P0[i]) * m.Excentricidade[i]).ToArray();
        double media = 0; for (int i = 1; i < m.X.Length; i++) media += 0.5 * (pe[i] + pe[i - 1]) * (m.X[i] - m.X[i - 1]);
        media /= 1000;
        Assert.Equal(media / 100, m.MhInf[m.IMeio], 1);
        Assert.Equal(m.MhInf[0], m.MhInf[m.X.Length - 1], 3);
        // rotulado: sem hiperestático
        var rr = Rodar(v, Rotulada());
        Assert.All(rr.Modelos[0].MhInf, q => Assert.Equal(0, q, 9));
    }

    // ------------------------------------------------------------------------------------------- integração e cultura
    [Fact]
    public void CalculoDaVigaChamaAProtensaoSoComProtendida()
    {
        var ent = new EntradaAnaliseViga { Rotulado = true, Semirrigido = true, AlfaRE = 0.1, AlfaRD = 0.1, ApoioE = 10, ApoioD = 10, VigaCP = 10, VigaSC = 8 };
        var v = Viga(DuasFiadas);
        var an = AnaliseViga.Rodar(v, ent);
        var c = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v), analise: an);
        Assert.NotNull(c.Protensao);
        Assert.Equal(2, c.Protensao.Modelos.Count);
        Assert.Contains(c.Verificacoes, x => x.Codigo == "KP20");
        Assert.Contains(c.Verificacoes, x => x.Codigo == "KP27");
        Assert.DoesNotContain(c.Verificacoes, x => x.Codigo == "K12" || x.Codigo == "K13" || x.Codigo == "K2");
        Assert.Contains(c.Memoria, p => p.Titulo.StartsWith("P5."));
        Assert.True(c.Inferior.Area >= c.Protensao.AsPassivaNec - 1e-9);
        // a 2ª passada usa a armadura proposta
        Assert.Equal(c.Inferior.Area, c.Protensao.Passiva.As, 9);
        // sem análise (cálculo do Revit): biapoiada pelas cargas
        var c2 = CalculoViga.Calcular(v, new CargasViga { G = 10, Q = 8 });
        Assert.Single(c2.Protensao.Modelos);
        // armada: nada de protensão
        v["Protendida"] = "Não";
        var c3 = CalculoViga.Calcular(v, AnaliseViga.CargasParaCalculo(ent, v), analise: AnaliseViga.Rodar(v, ent));
        Assert.Null(c3.Protensao);
        Assert.DoesNotContain(c3.Verificacoes, x => x.Codigo.StartsWith("KP"));
    }

    [Fact]
    public void ComDenteEAbaCalculaSemErro()
    {
        var v = Viga(DuasFiadas, x => { x["ExtE"] = "DG 75x25"; x["Aba"] = TemplateVigaPreMoldada.AbaDois; });
        var ent = Rotulada();
        var an = AnaliseViga.Rodar(v, ent);
        var r = CalculoProtensao.Calcular(v, an, ent, Passiva());
        Assert.NotEmpty(r.Verificacoes);
        Assert.All(r.Modelos[0].PInf, p => Assert.False(double.IsNaN(p)));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void MesmoResultadoEmOutraCultura(string cultura)
    {
        var antes = CultureInfo.CurrentCulture;
        ResultadoProtensao a, b;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            a = Rodar(Viga(DuasFiadas), Rotulada());
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultura);
            b = Rodar(Viga(DuasFiadas), Rotulada());
        }
        finally { CultureInfo.CurrentCulture = antes; }
        Assert.Equal(a.Grupos.Count, b.Grupos.Count);
        Assert.Equal(a.Modelos[0].PInf[200], b.Modelos[0].PInf[200], 9);
        Assert.Equal(a.Verificacoes.Select(x => x.Valor + x.Limite), b.Verificacoes.Select(x => x.Valor + x.Limite));
        Assert.Equal(a.Memoria.SelectMany(p => p.Linhas), b.Memoria.SelectMany(p => p.Linhas));
        Assert.Contains(b.Verificacoes, x => x.Valor.Contains(","));   // textos da prancha com vírgula decimal em qualquer cultura
    }

    // ------------------------------------------------------------------------------------------- (d) nível de protensão da viga (D63)
    [Theory]
    [InlineData("Pela CAA", "I", 1, false)]
    [InlineData("Pela CAA", "II", 2, false)]
    [InlineData("Pela CAA", "IV", 3, false)]
    [InlineData("1 - parcial", "IV", 1, true)]
    [InlineData("3 - completa", "I", 3, true)]
    public void NivelDaVigaValeSobreAClasseDeAgressividade(string nivel, string caa, int esperado, bool escolhido)
    {
        var v = Viga(UmaFiada, x => { x["NivelProtensao"] = nivel; x["ClasseAgressividade"] = caa; });
        var r = Rodar(v, Rotulada());
        Assert.Equal(esperado, r.Nivel);
        Assert.Equal(escolhido, r.NivelEscolhido);
        // as verificações de serviço seguem o nível: 1 = ELS-W (KP19); 2 e 3 = ELS-F (KP14/15) e ELS-D (KP16/17)
        Assert.Equal(esperado == 1, r.Verificacoes.Any(x => x.Codigo == "KP19"));
        Assert.Equal(esperado >= 2, r.Verificacoes.Any(x => x.Codigo == "KP16"));
    }

    [Fact]
    public void NivelDigitadoNumProjetoAntigoDaJanelaContinuaValendo()
    {
        var v = Viga(UmaFiada, x => x["ClasseAgressividade"] = "II");
        Assert.Equal(3, Rodar(v, Rotulada(), new EntradaProtensao { Nivel = 3 }).Nivel);
        // o parâmetro da viga, quando escolhido, vale sobre o da janela
        v["NivelProtensao"] = "1 - parcial";
        Assert.Equal(1, Rodar(v, Rotulada(), new EntradaProtensao { Nivel = 3 }).Nivel);
    }
}
