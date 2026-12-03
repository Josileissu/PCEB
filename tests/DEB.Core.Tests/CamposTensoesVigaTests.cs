using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Normas.Verificacao;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Campo de tensões da viga no ELU (D74): equilíbrio das bielas com os estribos e o Vc, do banzo com o tirante (e a protensão), a força do
/// tirante no apoio igual à da verificação de ancoragem, os aproveitamentos iguais aos das verificações K/KP e a aba nas vigas armada e
/// protendida.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class CamposTensoesVigaTests
{
    private static CalculoJanelaViga Rodar(DadosVigaJanela d) => CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura());

    /// <summary>Viga armada simples (pontas retas, rotulada, sem capa) — a das imagens para o engenheiro.</summary>
    public static DadosVigaJanela ArmadaSimples()
    {
        var d = new DadosVigaJanela { Id = "armada", Origem = "exemplo" };
        var v = d.Valores;
        v["Nome"] = "VA1"; v["B"] = "25"; v["H"] = "60"; v["L"] = "650"; v["Fck"] = "30";
        v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        double K(double kgf) => kgf * 9.80665 / 1000;
        d.Entrada.LajePP = new CargaLaje { Valor = K(280), VaoInfluencia = 5 };
        d.Entrada.LajeCP = new CargaLaje { Valor = K(150), VaoInfluencia = 5 };
        d.Entrada.LajeSC = new CargaLaje { Valor = K(300), VaoInfluencia = 5 };
        d.Entrada.Pontuais.Add(new CargaConcentrada { X = 220, G = 30, Q = 15 });
        d.Entrada.Semirrigido = false;
        return d;
    }

    private static DadosVigaJanela Exemplo(string id) => ExemplosJanelaViga.Vigas().First(v => v.Id == id);

    public static IEnumerable<object[]> Armadas() => new[] { "armada", "ex1", "ex3", "ex8" }.Select(i => new object[] { i });
    public static IEnumerable<object[]> Protendidas() =>
        new[] { "clareza" }.Concat(ExemplosJanelaViga.Vigas().Where(v => v.Valores.SimNao("Protendida")).Select(v => v.Id)).Select(i => new object[] { i });

    private static CalculoJanelaViga Viga(string id) =>
        Rodar(id == "armada" ? ArmadaSimples() : id == "clareza" ? JanelaVigaClarezaTests.VigaExemplo() : Exemplo(id));

    private static string Aba(CalculoJanelaViga c, string id) =>
        RelatorioJanelaViga.Abas(c, "kN", new ConfiguracaoArmadura(), null)["abas"].Itens.FirstOrDefault(a => a["id"].Texto == id)?["html"].Texto;

    private static void Igual(double esperado, double obtido, double tolRel, string msg) =>
        Assert.True(Math.Abs(esperado - obtido) <= tolRel * Math.Max(1, Math.Abs(esperado)), $"{msg}: esperado {esperado}, obtido {obtido}");

    [Theory]
    [MemberData(nameof(Armadas))]
    [MemberData(nameof(Protendidas))]
    public void AbaPresenteNasDuasVigas(string id)
    {
        var c = Viga(id);
        string html = Aba(c, "campos");
        Assert.NotNull(html);
        Assert.Contains("class=\"svgcampo\"", html);
        Assert.Contains("Não é o CSFM", html);
        Assert.Contains("O CSFM completo", html);
        Assert.Contains("Valores por seção", html);
        int nMod = CamposTensoesViga.Montar(c.Calculo).Count;
        Assert.Equal(nMod > 1, html.Contains("data-campos=\"m\""));
        // o relatório exportado leva todos os modelos, sem o seletor
        string exp = RelatorioJanelaViga.ParaExportar(html);
        Assert.DoesNotContain("campossel", exp);
        Assert.DoesNotContain("\" hidden><p class=\"mapacap\">", exp);
        Assert.Equal(nMod, exp.Split(new[] { "<!--fimcampo-->" }, StringSplitOptions.None).Length - 1);
    }

    /// <summary>Equilíbrio vertical: a componente vertical das bielas é o Vd; os estribos (Vsw) e o Vc somam o Vd quando ele passa do Vc.</summary>
    [Theory]
    [MemberData(nameof(Armadas))]
    [MemberData(nameof(Protendidas))]
    public void EquilibrioDasBielasComOsEstribos(string id)
    {
        foreach (var cm in CamposTensoesViga.Montar(Viga(id).Calculo))
        {
            Assert.True(cm.Estacoes.Count > 5, $"{id}: poucas seções");
            foreach (var e in cm.Estacoes)
            {
                double vd = Math.Abs(e.Vd);
                double zv = 0.9 * e.D, vert = e.SigmaCw * e.Bw * zv * Math.Sin(cm.Theta) * Math.Cos(cm.Theta);
                Igual(vd, vert, 1e-9, $"{id} {cm.Nome} x = {e.X}: componente vertical das bielas");
                if (vd > e.Vc + 1e-6) Igual(vd, e.Vsw + e.Vc, 1e-9, $"{id} x = {e.X}: Vsw + Vc");
                else Assert.Equal(0, e.Vsw, 9);
                // banzo × tirante (N = 0): a compressão é a força do tirante sem a decalagem
                Igual(e.FsSemDecalagem, e.Fc, 1e-12, $"{id} x = {e.X}: Fc = Fs");
                // momento: Fc·z efetivo = Md
                Igual(Math.Max(0, e.Md) * 100, e.Fc * e.ZEfetivo, 1e-9, $"{id} x = {e.X}: Fc·z = Md");
                // a decalagem só aumenta a força do tirante (fora do nó do apoio)
                if (!e.NoApoio) Assert.True(e.Fs >= e.FsSemDecalagem - 1e-9, $"{id} x = {e.X}: Fs com aℓ < Md/z");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Armadas))]
    public void ArmadaIgualAsVerificacoesK(string id)
    {
        var c = Viga(id); var r = c.Calculo;
        var cm = CamposTensoesViga.Montar(r).Single();
        Assert.False(cm.Protendida);
        double fyd = cm.Fyd;
        // bielas: σcw/fcd2 = Vd/VRd2 em cada seção; nos apoios, o K5 (sem torção)
        foreach (var e in cm.Estacoes.Where(q => q.Td <= 1e-12))
            Igual(Math.Abs(e.Vd) / r.VRd2, e.UsoBiela, 1e-9, $"{id} x = {e.X}: σcw/fcd2 = Vd/VRd2");
        var apoios = cm.Estacoes.Where(q => q.NoApoio).ToList();
        if (r.TdMax <= 0 && apoios.Count == 2) Igual(r.VdSobreVRd2, apoios.Max(q => q.UsoBiela), 1e-9, $"{id}: K5");
        // tirante no apoio = a força da verificação de ancoragem K8 ((aℓ/d)·Vd); o uso = As,apoio/As,ef
        var k8 = r.Verificacoes.Where(v => v.Codigo == "K8").ToList();
        Assert.Equal(k8.Count, apoios.Count);
        foreach (var e in apoios)
        {
            bool esq = e.X < r.L / 2;
            var v = k8.Single(q => q.Descricao.Contains(esq ? "esquerda" : "direita"));
            Assert.Equal($"≥ {Fmt.Virgula(e.Fs / fyd, "0.##")} cm²", v.Limite);
            Assert.Equal(v.Situacao == SituacaoVerificacao.NaoAtende, e.UsoTirante > 1 + 1e-9);
            Igual(r.Inferior.Area * fyd, e.FsR, 1e-12, $"{id}: As·fyd");
        }
        // tirante no vão: Md/z contra As·fyd = Md/MRd (o MRd do passo 3) quando a armadura escoa
        var eu = r.Contexto.SecaoComposta.EstadoResistente(r.Contexto.Material, r.Inferior.Area, r.Contexto.AlturaUtil);
        Igual(r.MRd * 100, eu.MRd, 1e-12, $"{id}: o estado último é o do MRd");
        if (Math.Abs(eu.Rcc - r.Inferior.Area * fyd) < 1e-9)
            Igual(r.MdMax / r.MRd, cm.Estacoes.Max(q => q.FsSemDecalagem / q.FsR), 1e-9, $"{id}: Md,máx/MRd");
        // estribos nos apoios: o uso do K6 (Asw,nec/Asw,adot) quando o espaçamento das pontas é o do passo 5
        var k6 = r.Verificacoes.Single(v => v.Codigo == "K6");
        if (r.Contexto.RamosNervura == 0 && r.Contexto.EspPonta == r.EspPonta && apoios.Count == 2 && cm.Dentes.Count == 0)
        {
            double tem = double.Parse(k6.Valor.Split(' ')[0].Replace(",", "."), CultureInfo.InvariantCulture);
            double nec = double.Parse(k6.Limite.Split(' ')[1].Replace(",", "."), CultureInfo.InvariantCulture);
            Igual(nec / tem, apoios.Max(q => q.UsoEstribo), 0.01, $"{id}: K6");
        }
    }

    [Theory]
    [MemberData(nameof(Protendidas))]
    public void ProtendidaIgualAsVerificacoesKP(string id)
    {
        var c = Viga(id); var r = c.Calculo; var rp = r.Protensao;
        var mods = CamposTensoesViga.Montar(r);
        Assert.Equal(rp.Modelos.Count, mods.Count);
        double fyd = r.Contexto.Fyd;
        for (int k = 0; k < mods.Count; k++)
        {
            var m = rp.Modelos[k]; var cm = mods[k];
            Assert.True(cm.Protendida);
            int Idx(double x) => Array.FindIndex(m.X, q => Math.Abs(q - x) < 1e-9);
            foreach (var e in cm.Estacoes)
            {
                int i = Idx(e.X);
                // bielas: VSd/VRd2 (KP26)
                if (e.Td <= 1e-12) Igual(m.VSd[i] / m.VRd2[i], e.UsoBiela, 1e-9, $"{id} {m.Nome} x = {e.X}: VSd/VRd2");
                // banzo e tirante: Fc = Fs + P — a força do tirante é a dos carregamentos somada à protensão (que ele nunca perde)
                double fsCargas = e.Fc - e.Pd;
                Assert.True(fsCargas >= -1e-9, $"{id} x = {e.X}: Fc < Pd");
                Igual(Math.Max(m.MSd[i] * 100 / e.Z, e.Pd), fsCargas + e.Pd, 1e-12, $"{id} x = {e.X}: Fc = Fs + Pd");
                // onde o banzo trabalha (Md/z ≥ Pd): o uso é MSd/MRd, o da verificação de flexão
                if (m.MSd[i] > 1e-6 && e.ZEfetivo >= e.Z - 1e-9) Igual(m.MSd[i] / m.MRd[i], e.UsoBanzo, 1e-9, $"{id} x = {e.X}: MSd/MRd");
                // parcela da protensão: 0,9·P∞ das cordoalhas do tirante — cresce da ponta com a transferência
                Assert.True(e.Pd <= 0.9 * m.PInf[i] + 1e-9);
            }
            // KP26 no pior ponto, se ele estiver no trecho desenhado
            if (cm.Estacoes.All(q => q.Td <= 1e-12) && m.XVSdSobreVRd2Max >= cm.X0 - 1e-6 && m.XVSdSobreVRd2Max <= cm.X1 + 1e-6)
                Igual(m.VSdSobreVRd2Max, cm.Estacoes.Max(q => q.UsoBiela), 1e-9, $"{id} {m.Nome}: KP26");
            // nó do apoio: Rst e Fp + As·fyd da ancoragem (KP31)
            foreach (var e in cm.Estacoes.Where(q => q.NoApoio))
            {
                bool esq = e.X < r.L / 2;
                var anc = esq ? m.AncoragemE : m.AncoragemD;
                Igual(anc.Rst, e.Fs, 1e-12, $"{id}: Rst");
                Igual(anc.Fp + rp.Passiva.As * fyd, e.FsR, 1e-12, $"{id}: Fp + As·fyd");
                var it = m.Itens.FirstOrDefault(q => q.Codigo == "KP31" && q.Descricao.Contains(esq ? "esquerdo" : "direito"));
                if (it != null) Assert.Equal(it.Ok == true, rp.Passiva.As >= anc.AsFalta - 0.01);
                if (it != null && anc.AsFalta <= 1e-9) Assert.True(e.UsoTirante <= 1 + 1e-9, $"{id}: KP31 atende e o tirante do apoio passa");
            }
        }
        // estribos: a MESMA conta da KP27 (PassoCisalhamento.EstribosComProtensaoEm, D73 + D74) — o maior uso dos modelos = o KP27
        // (necessário/proposto), com os ramos de cada zona; vale quando o espaçamento não mudou depois dele (a interface com a capa pode apertar)
        // e o trecho desenhado começa na face do dente (sem dente desenhado pelo modelo de bielas)
        var kp27 = r.Verificacoes.FirstOrDefault(v => v.Codigo == "KP27");
        Assert.NotNull(kp27);
        if (r.Contexto.EspPonta == r.EspPonta && r.Contexto.Capa <= 0 && mods.All(q => q.Dentes.Count == 0))
            Igual(kp27.Uso, mods.Max(q => q.UsoMax(e => e.UsoEstribo)), 1e-9, $"{id}: KP27");
        // em cada seção, o necessário do campo é o da regra única com as parcelas do modelo (cortante com o Vc pelo semitramo, mínimo)
        for (int k = 0; k < mods.Count; k++)
            foreach (var e in mods[k].Estacoes.Where(q => !double.IsNaN(q.UsoEstribo) && q.UsoEstribo < 9))
            {
                var (cort, min) = ResultadoProtensao.AswParcelasDe(rp.Modelos[k], e.X);
                Assert.True(e.AswNec >= Math.Max(cort, min) * 100 - 1e-9, $"{id} x = {e.X}: Asw,nec ≥ máx(mínimo; cortante)");
            }
        // a alma só da face do recorte do dente para dentro (D73)
        for (int k = 0; k < mods.Count; k++)
            Assert.All(mods[k].Estacoes, e => Assert.InRange(e.X, rp.Modelos[k].XIniCortante - 1e-6, rp.Modelos[k].XFimCortante + 1e-6));
    }

    /// <summary>
    /// Negativa da ligação com capa (D73, item 7): o tirante do negativo do campo é a armadura proposta na capa — na armada, a área da K22 de
    /// cada ponta; na protendida, a da KP24 — na cota da capa, e o uso no pico é 100 % (a área é a necessária).
    /// </summary>
    [Fact]
    public void NegativaNaCapaComOTiranteDoCalculo()
    {
        // protendida com capa, semirrígida
        var c = Viga("clareza"); var r = c.Calculo; var rp = r.Protensao;
        var mods = CamposTensoesViga.Montar(r);
        bool algum = false;
        for (int k = 0; k < mods.Count; k++)
        {
            var m = rp.Modelos[k];
            var neg = mods[k].Estacoes.Where(e => e.FsSup > 1e-9).ToList();
            if (neg.Count == 0) continue;
            algum = true;
            Assert.True(m.DNegativaCapa > 0);
            double asProp = m.AsNecNeg.Where(a => !double.IsNaN(a) && !double.IsInfinity(a)).Max();
            Assert.All(neg, e => Assert.Equal(m.DNegativaCapa, e.ZTiranteSup, 9));
            Assert.All(neg, e => Igual(asProp * r.Contexto.Fyd, e.FsSupR, 1e-12, "As proposta·fyd"));
            Assert.All(neg, e => Assert.False(double.IsNaN(e.UsoTiranteSup)));
            Assert.True(neg.Max(e => e.UsoTiranteSup) <= 1 + 1e-9);
        }
        Assert.True(algum, "a protendida semirrígida com capa tem negativo");
        // armada com capa e ligação semirrígida: a K22 de cada ponta
        var ra = Viga("ex8").Calculo;
        Assert.True(ra.Contexto.Capa > 0 && ra.NegativasNaCapa.Count == 2, "ex8: armada com capa e negativa nas duas pontas");
        var cma = CamposTensoesViga.Montar(ra).Single();
        var nega = cma.Estacoes.Where(q => q.FsSup > 1e-9).ToList();
        Assert.NotEmpty(nega);
        foreach (var e in nega)
        {
            var nc = ra.NegativasNaCapa.Single(q => q.Lado == (e.X <= ra.L / 2 ? "esquerda" : "direita"));
            Igual(nc.AsNec * ra.Contexto.Fyd, e.FsSupR, 1e-12, "ex8: K22·fyd");
            Igual(nc.D, e.ZTiranteSup, 1e-9, "ex8: d da capa");
        }
        Assert.True(nega.Max(e => e.UsoTiranteSup) <= 1 + 1e-6, "ex8: a área da K22 dá conta do negativo");
    }

    [Fact]
    public void DenteComOModeloDeBielasDoCalculo()
    {
        var c = Viga("ex1"); var r = c.Calculo;
        var cm = CamposTensoesViga.Montar(r).Single();
        Assert.Equal(2, cm.Dentes.Count);
        foreach (var d in cm.Dentes)
        {
            var q = d.R;
            Igual(q.Concreto[2].Tensao / q.Concreto[2].Limite, d.UsoBielaAB, 1e-12, "biela AB");
            Igual(q.Concreto[4].Tensao / q.Concreto[4].Limite, d.UsoBielaCE, 1e-12, "biela CE");
            Igual(q.Tirante / (d.AsTirante * cm.Fyd), d.UsoTirante, 1e-12, "tirante");
            string lado = d.Esquerda ? "esquerda" : "direita";
            var k11 = r.Verificacoes.Single(v => v.Codigo == "K11" && v.Descricao.Contains(lado));
            Assert.Equal($"σ = {Fmt.Virgula(q.Concreto[2].Tensao * 10, "0.00")} MPa", k11.Valor);
            var k46 = r.Verificacoes.Single(v => v.Codigo == "K46" && v.Descricao.Contains(lado));
            Assert.Equal($"≥ T/fyd = {Fmt.Virgula(q.Tirante / cm.Fyd, "0.##")} cm²", k46.Limite);
            // o campo contínuo da alma começa na linha da suspensão
            if (d.Esquerda) Assert.Equal(q.NoC.X, cm.X0, 9); else Assert.Equal(r.L - q.NoC.X, cm.X1, 9);
        }
        Assert.DoesNotContain(cm.Estacoes, e => e.NoApoio);   // com dente, o nó do apoio é o do dente
        string html = Aba(c, "campos");
        Assert.Contains("class=\"svgcampodente\"", html);
        Assert.Contains("(K11)", html);
    }

    [Fact]
    public void EstadoResistenteIgualAoMRd()
    {
        var mat = new Flexao(30, 30 / 1.4 / 10, 50 / 1.15);
        var ret = ConcretoArmadoSecao.Retangulo(25, 60);
        foreach (double As in new[] { 2.0, 6.0, 12.0, 30.0 })
        {
            Assert.Equal(mat.MRd(As, 25, 55), ret.EstadoResistente(mat, As, 55).MRd);
            var e = ret.EstadoResistente(mat, As, 55);
            Igual(e.MRd, e.Rcc * e.Z, 1e-12, "MRd = Rcc·z");
            Assert.True(e.Rcc <= As * mat.Fyd + 1e-9 && e.Rcc <= e.TensaoBloco * e.ABloco + 1e-9);
        }
    }

    /// <summary>
    /// Imagens para o engenheiro: só roda com ARM_CAMPOS_TENSOES = pasta de saída. Grava a aba CAMPOS DE TENSÕES de três vigas (armada simples,
    /// armada com dentes Gerber e protendida com capa, semirrígida) e um index.html; o PNG é feito pelo Edge sem cabeça.
    /// </summary>
    [Fact]
    public void GerarCamposParaConferir()
    {
        string saida = Environment.GetEnvironmentVariable("ARM_CAMPOS_TENSOES");
        if (string.IsNullOrEmpty(saida)) return;
        Directory.CreateDirectory(saida);
        string css = RelatorioJanelaViga.Estilo();
        var casos = new[]
        {
            ("armada_simples", "Viga armada simples (pontas retas, carga concentrada)", Viga("armada")),
            ("armada_dente", "Viga armada com dentes Gerber (exemplo V1)", Viga("ex1")),
            ("protendida_capa", "Viga protendida com capa, rotulada e semirrígida (exemplo da D71)", Viga("clareza")),
        };
        var idx = new StringBuilder($"<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>Campos de tensões — D74</title><style>{css} body.rel{{padding:14px 18px;max-width:1300px}} img{{max-width:100%;border:1px solid #ccc}}</style></head><body class=\"rel\"><h1>Campos de tensões no ELU (D74)</h1>");
        foreach (var (arq, titulo, c) in casos)
        {
            string aba = Aba(c, "campos");
            File.WriteAllText(Path.Combine(saida, arq + ".html"),
                $"<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><style>{css} body.rel{{padding:14px 18px;max-width:1300px}}</style></head>" +
                $"<body class=\"rel\"><h2>{titulo}</h2>{aba}</body></html>", new UTF8Encoding(false));
            // o segundo modelo (protendida) também, numa página própria
            if (CamposTensoesViga.Montar(c.Calculo).Count > 1)
                File.WriteAllText(Path.Combine(saida, arq + "_todos.html"),
                    $"<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><style>{css} body.rel{{padding:14px 18px;max-width:1300px}}</style></head>" +
                    $"<body class=\"rel\"><h2>{titulo} — todos os modelos</h2>{RelatorioJanelaViga.ParaExportar(aba)}</body></html>", new UTF8Encoding(false));
            idx.Append($"<h2>{titulo}</h2><p><a href=\"{arq}.html\">página da aba</a></p><img src=\"{arq}.png\" alt=\"{titulo}\">");
        }
        File.WriteAllText(Path.Combine(saida, "index.html"), idx.Append("</body></html>").ToString(), new UTF8Encoding(false));
    }
}
