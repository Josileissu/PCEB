using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Core.Motor;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Armadura do dente Gerber no 3D da janela de análise de viga (relato do usuário, 27/11/2026: no ARMVIGAJANELA o tirante não aparecia no
/// 3D, só na folha 2D). O 3D (<see cref="Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout"/>, também usado pelo Revit) tem de ter cada
/// armadura do dente que a folha desenha, na mesma posição: tirante junto da face de baixo do dente, costura 2/3·d acima dele, grampo no
/// fundo a partir do canto do recorte — e, na seção poligonal (D57), o mesmo dente com a largura total da seção.
/// </summary>
[Collection("Pilar")]   // o catálogo de dentes é estático
public class Viga3DDenteTests
{
    private static double Cm(double ft) => ft * 30.48;

    /// <summary>Barras do dente na folha do CAD (nome sem o sufixo _E/_D) → papel da barra no 3D.</summary>
    private static readonly (string Prefixo, BarRole Papel)[] DoDente =
    {
        ("gerber_", BarRole.BeamGerber), ("suspensao_", BarRole.BeamHanger), ("tirante_", BarRole.BeamTie),
        ("solda_tirante_", BarRole.BeamWelded), ("grampo_", BarRole.BeamHairpin), ("costura_", BarRole.BeamStitch),
    };

    private static readonly BarRole[] PapeisDente = { BarRole.BeamGerber, BarRole.BeamHanger, BarRole.BeamTie, BarRole.BeamHairpin, BarRole.BeamStitch };

    /// <summary>Cada barra do dente da folha tem o papel no 3D; o tirante, a costura e o grampo ficam onde a folha os desenha.</summary>
    private static void ConfereDente(CalculoJanelaViga c)
    {
        var v = c.Calculo.Proposta;
        var bars = c.Barras3D;
        double h = v.Numero("H"), L = v.Numero("L"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobP = v.Numero("CobPontas");
        var nomes = c.Folha.Barras.Select(b => b.Nome ?? "").ToList();
        foreach (var (pre, papel) in DoDente)
            if (nomes.Any(n => n.StartsWith(pre, StringComparison.Ordinal)))
                Assert.True(bars.Any(b => b.Role == papel), $"a folha tem \"{pre}…\" e o 3D não tem {papel}");
        var lixo = new List<string>();
        foreach (var (x, esq) in new[] { (TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, lixo), true), (TemplateVigaPreMoldada.LerExtremidade(v, false, c.Catalogo, lixo), false) })
        {
            if (!x.TemDente) continue;
            var t = x.Dente;
            bool DoLado(BarDef b) => esq ? Cm(b.Points.Average(p => p.A)) < L / 2 : Cm(b.Points.Average(p => p.A)) > L / 2;
            // tirante: junto da face de baixo do dente, de cobrimento a cobrimento + TiranteComp
            var tir = bars.Where(b => b.Role == BarRole.BeamTie && DoLado(b)).ToList();
            Assert.Equal(t.TiranteQtd, tir.Count);
            double zTir = h - t.Altura + TemplateVigaPreMoldada.AlturaTirante(t, cobF);
            foreach (var b in tir)
            {
                Assert.Equal(2, b.Points.Count);
                Assert.All(b.Points, p => Assert.Equal(zTir, Cm(p.C), 2));
                Assert.Equal(t.TiranteComp, Math.Abs(Cm(b.Points[1].A - b.Points[0].A)), 2);
                Assert.Equal(esq ? cobP : L - cobP, Cm(b.Points[0].A), 2);
            }
            // a barra soldada na ponta do tirante
            Assert.Contains(bars, b => b.Role == BarRole.BeamWelded && DoLado(b) && Math.Abs(Cm(b.Points[0].C) - zTir) < 3 * t.TiranteBitola / 10);
            // costura: um U em cada nível da folha (2/3·d acima do tirante), fechado na ponta
            var cos = bars.Where(b => b.Role == BarRole.BeamStitch && DoLado(b)).Select(b => Math.Round(Cm(b.Points[0].C), 2)).OrderBy(z => z).ToList();
            Assert.Equal(TemplateVigaPreMoldada.NiveisCostura(t, cobT, cobF).Select(z => Math.Round(h - t.Altura + z, 2)), cos);
            Assert.All(cos, z => Assert.True(z > zTir, "a costura fica acima do tirante"));
            // grampo: no fundo da viga, fechado no canto do recorte (a cobrimento da face) e entrando na viga
            var gr = bars.Where(b => b.Role == BarRole.BeamHairpin && DoLado(b) && b.Normal.C != 0).ToList();
            Assert.Equal(t.GrampoQtd, gr.Count);
            double xCanto = esq ? x.CompDente + cobP : L - x.CompDente - cobP;
            Assert.All(gr, b => Assert.Equal(xCanto, Cm(b.Points[1].A), 2));
            Assert.All(gr, b => Assert.True(Cm(b.Points[0].C) < h - t.Altura, "o grampo fica no fundo, abaixo do dente"));
        }
        // o tirante não pode ficar escondido dentro de outra barra paralela (antes ele coincidia com as superiores, no topo do dente)
        foreach (var tb in bars.Where(b => b.Role == BarRole.BeamTie))
        {
            double ya = Cm(tb.Points[0].B), za = Cm(tb.Points[0].C), xa = Math.Min(Cm(tb.Points[0].A), Cm(tb.Points[1].A)), xb = Math.Max(Cm(tb.Points[0].A), Cm(tb.Points[1].A));
            foreach (var o in bars.Where(b => b != tb))
                foreach (var inst in o.Instances())
                    for (int i = 0; i + 1 < inst.Count; i++)
                    {
                        var p = inst[i]; var q = inst[i + 1];
                        if (Math.Abs(Cm(p.B - q.B)) > 1e-6 || Math.Abs(Cm(p.C - q.C)) > 1e-6) continue;   // só trechos ao longo da viga
                        double s0 = Math.Min(Cm(p.A), Cm(q.A)), s1 = Math.Max(Cm(p.A), Cm(q.A));
                        if (s1 - s0 < 1 || s1 < xa + 1 || s0 > xb - 1) continue;
                        double dist = Math.Sqrt(Math.Pow(Cm(p.B) - ya, 2) + Math.Pow(Cm(p.C) - za, 2));
                        Assert.True(dist >= (tb.DiameterMm + o.DiameterMm) / 20 - 0.05, $"tirante encoberto por {o.Role} ø{o.DiameterMm} (distância {dist:0.00} cm)");
                    }
        }
    }

    /// <summary>Ponto (largura, altura) dentro do polígono do concreto (com folga de borda).</summary>
    private static bool Dentro(ValorJson pol, double z, double y)
    {
        var pts = pol.Itens.Select(q => (Z: q[0].Numero, Y: q[1].Numero)).ToList();
        bool dentro = false;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
            if ((pts[i].Y > y) != (pts[j].Y > y) && z < (pts[j].Z - pts[i].Z) * (y - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].Z) dentro = !dentro;
        return dentro;
    }

    /// <summary>No modelo da página: as barras do dente (cor "dente") e o tirante dentro do concreto do trecho em que está (só nos x em que
    /// <paramref name="conferirEm"/> vale, quando dado).</summary>
    private static void ConfereModelo(ValorJson m, int tirantes, Func<double, bool> conferirEm = null)
    {
        var bars = m["barras"].Itens.ToList();
        var tir = bars.Where(b => b["papel"]?.Texto == nameof(BarRole.BeamTie)).ToList();
        Assert.Equal(tirantes, tir.Count);
        Assert.All(tir, b => Assert.Equal("dente", b["f"].Texto));
        foreach (var papel in new[] { BarRole.BeamGerber, BarRole.BeamHanger, BarRole.BeamHairpin, BarRole.BeamStitch })
            Assert.Contains(bars, b => b["papel"]?.Texto == papel.ToString() && b["f"].Texto == "dente");
        var conc = m["concreto"].Itens.ToList();
        foreach (var b in tir)
        {
            var a = b["p"][0]; var z = b["p"][1];
            for (double k = 0.02; k <= 0.98; k += 0.12)
            {
                double x = a[0].Numero + k * (z[0].Numero - a[0].Numero);
                if (conferirEm != null && !conferirEm(x)) continue;
                var tr = conc.First(q => q["x0"].Numero <= x && x <= q["x1"].Numero);
                Assert.True(Dentro(tr["pol"], a[2].Numero, a[1].Numero), $"tirante fora do concreto em x = {x:0.#}");
            }
        }
    }

    [Fact]
    public void VigaComDenteDaDemonstracaoTemNo3DTodaArmaduraDoDenteDaFolha()
    {
        var c = CalculoJanelaViga.Rodar(ExemplosJanelaViga.Vigas()[0], new ConfiguracaoArmadura());
        var v = c.Calculo.Proposta;
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, new List<string>());
        Assert.True(e.TemDente);
        ConfereDente(c);
        var m = RespostaJanelaViga.Modelo3D(c);
        ConfereModelo(m, 2 * e.Dente.TiranteQtd);
        // cada instância de barra do dente vira um tubo "dente" na página
        int n = c.Barras3D.Where(b => PapeisDente.Contains(b.Role)).Sum(b => b.Count);
        Assert.Equal(n, m["barras"].Itens.Count(b => b["f"].Texto == "dente"));
    }

    [Fact]
    public void VigaLidaDoDesenhoComDenteDoCatalogoDoUsuarioTemOTiranteNo3D()
    {
        // como o CAD: o catálogo vem do config.json (ARMDENTES) com um dente que não é de fábrica, e a viga lida do bloco só traz o nome
        var antes = TemplateVigaPreMoldada.CatalogoDentes;
        try
        {
            var proprio = new TipoDente { Nome = "DG 50x30 – V7", Altura = 50, Comprimento = 30, TiranteQtd = 2, TiranteBitola = 12.5, TiranteComp = 150 };
            TemplateVigaPreMoldada.CatalogoDentes = TipoDente.Padrao().Concat(new[] { proprio }).ToList();
            var d = new DadosVigaJanela { Id = "b:2F1", Origem = "detalhamento V7" };
            d.Valores["Nome"] = "V7"; d.Valores["B"] = "25"; d.Valores["H"] = "70"; d.Valores["L"] = "650";
            d.Valores["ExtE"] = proprio.Nome; d.Valores["ExtD"] = proprio.Nome;
            d.Forma = DadosVigaJanela.FormaDe(d.Valores);
            d.Entrada.LajePP = new Elementos.Viga.PreMoldada.Calculo.CargaLaje { Valor = 2.7, VaoInfluencia = 4 };
            // o caminho da janela: ler → calcular, pelo serviço
            var srv = new ServicoJanelaViga(new HospedeiroDemonstracao(new List<DadosVigaJanela> { d }));
            var lida = Json.Ler(srv.Receber("{\"id\":1,\"pedido\":\"ler\",\"idViga\":\"b:2F1\"}"));
            Assert.True(lida["ok"].Booleano, lida["erro"]?.Texto);
            var pedido = ValorJson.NovoObjeto().Definir("id", 2).Definir("pedido", "calcular").Definir("viga", lida["viga"]);
            var r = Json.Ler(srv.Receber(Json.Gravar(pedido, false)));
            Assert.True(r["ok"].Booleano, r["erro"]?.Texto);
            var c = CalculoJanelaViga.Rodar(ContratoJanelaViga.DeJson(lida["viga"]), new ConfiguracaoArmadura());
            var e = TemplateVigaPreMoldada.LerExtremidade(c.Calculo.Proposta, true, c.Catalogo, new List<string>());
            Assert.True(e.TemDente);
            Assert.Contains(c.Folha.Barras, b => b.Nome == "tirante_E");
            ConfereDente(c);
            ConfereModelo(r["resultado"]["modelo3d"], 2 * e.Dente.TiranteQtd);
        }
        finally { TemplateVigaPreMoldada.CatalogoDentes = antes; }
    }

    [Fact]
    public void SecaoPoligonalComDenteTemODenteNo3DComALarguraTotal()
    {
        var d = ExemplosJanelaViga.Vigas()[3];   // V4: I com mísulas por vértices
        string dente = TemplateVigaPreMoldada.CatalogoDentes.First().Nome;
        d.Valores["ExtE"] = dente; d.Valores["ExtD"] = dente;
        var c = CalculoJanelaViga.Rodar(d, new ConfiguracaoArmadura());
        Assert.True(c.Dados.Poligonal);
        var v = c.Calculo.Proposta;
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, c.Catalogo, new List<string>());
        Assert.True(e.TemDente);
        double bt = c.Secao.B, h = v.Numero("H"), cobF = v.Numero("CobFundo"), cobL = v.Numero("CobLateral");
        var m = RespostaJanelaViga.Modelo3D(c);
        // dentro do concreto só no trecho do dente: depois da face do recorte o tirante com a largura total sai da alma do I — é o que a
        // folha desenha hoje (aviso do D57: dente em seção poligonal não decidido)
        double L = v.Numero("L");
        ConfereModelo(m, 2 * e.Dente.TiranteQtd, x => x <= e.CompDente || x >= L - e.CompDente);
        Assert.Contains(c.Folha.Avisos, a => a.Contains("largura total"));
        var bars = m["barras"].Itens.ToList();
        // o dente com a largura total da seção (como a folha): o concreto do trecho e o tirante
        var trDente = m["concreto"].Itens.First(q => q["x1"].Numero <= e.CompDente + 1e-6);
        Assert.Equal(bt, trDente["pol"].Itens.Max(q => q[0].Numero) - trDente["pol"].Itens.Min(q => q[0].Numero), 2);
        var tir = bars.Where(b => b["papel"].Texto == nameof(BarRole.BeamTie)).ToList();
        double zTir = h - e.Dente.Altura + TemplateVigaPreMoldada.AlturaTirante(e.Dente, cobF);
        Assert.All(tir, b => Assert.Equal(zTir, b["p"][0][1].Numero, 1));
        Assert.All(tir, b => Assert.InRange(b["p"][0][2].Numero, -bt / 2 + cobL, bt / 2 - cobL));
        // folha × 3D: cada barra do dente da folha tem o papel no modelo
        var papeis = new HashSet<string>(bars.Select(b => b["papel"]?.Texto ?? ""));
        foreach (var (pre, papel) in DoDente)
            if (c.Folha.Barras.Any(b => (b.Nome ?? "").StartsWith(pre, StringComparison.Ordinal)))
                Assert.Contains(papel.ToString(), papeis);
        // as longitudinais abaixo do fundo do dente param na face do recorte (não atravessam o vazio)
        foreach (var b in bars.Where(q => q["papel"]?.Texto == nameof(BarRole.Longitudinal) && q["p"][0][1].Numero < h - e.Dente.Altura))
            Assert.True(b["p"].Itens.Min(q => q[0].Numero) >= e.CompDente - 1e-6, "longitudinal no vazio do recorte");
    }
}
