using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Modelo3D;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>Estribos da alma com 2, 4 ou 6 ramos por zona (D63, item 5): estribos fechados iguais sobrepostos.</summary>
[Collection("Pilar")]
public class VigaEstribosRamosTests
{
    private static ValoresTemplate Valores(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "40"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = "Reta"; v["ExtD"] = "Reta";
        v["Longitudinais"] = "Inferior|5|16|1|0|0||;Superior|2|10|1|0|0||";
        ajustar?.Invoke(v);
        return v;
    }

    private static ResultadoTemplate Gerar(ValoresTemplate v) => new TemplateVigaPreMoldada().Gerar(v, new ConfiguracaoArmadura());

    private static List<LinhaLongViga> Longs(ValoresTemplate v)
    {
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, TemplateVigaPreMoldada.CatalogoDentes, new List<string>());
        return TemplateVigaPreMoldada.LerLongitudinais(v, v.Numero("L"), v.Numero("CobPontas"), e, d, new List<string>());
    }

    private static List<(double C, double R)> Inferiores(ValoresTemplate v, List<LinhaLongViga> longs) =>
        longs.Where(l => l.Inferior && l.Camada == 1)
             .SelectMany(l => TemplateVigaPreMoldada.PontosNaSecao(l, v.Numero("B"), v.Numero("H"), v.Numero("CobFundo"), v.Numero("CobTopo"),
                 v.Numero("CobLateral"), v.Numero("EstBitola"), longs).Select(p => (p.X, l.Bitola / 20)))
             .OrderBy(p => p.Item1).ToList();

    [Fact]
    public void DoisRamosIgualAoAtual()
    {
        // desenho antigo sem os parâmetros = 2 ramos: mesmas barras, faixas e textos
        var vNovo = Valores();
        var vAntigo = Valores();
        var dic = vAntigo.Todos.Where(kv => kv.Key != TemplateVigaPreMoldada.ParRamosPonta && kv.Key != TemplateVigaPreMoldada.ParRamosVao).ToList();
        var vSem = new ValoresTemplate();
        foreach (var kv in dic) vSem[kv.Key] = kv.Value;
        var a = Gerar(vNovo);
        var b = Gerar(vSem);
        Assert.Equal(a.Barras.Select(x => x.Nome), b.Barras.Select(x => x.Nome));
        Assert.Equal(a.Faixas.Count, b.Faixas.Count);
        Assert.Equal(a.Textos.Select(t => t.Texto), b.Textos.Select(t => t.Texto));
        Assert.Single(a.Barras, x => x.Nome.StartsWith("estribo"));
        Assert.All(a.Faixas.Where(f => f.Barra == "estribo"), f => Assert.Equal(1, Math.Max(1, f.Repeticoes)));
        // a forma de 2 ramos tem a largura toda: 40 − 2·2,5
        var est = a.Barras.Single(x => x.Nome == "estribo");
        Assert.Equal(35, est.Vertices.Max(p => p.X) - est.Vertices.Min(p => p.X), 1);
        var arr = TemplateVigaPreMoldada.ArranjoEstribos(vNovo, 2, 40, 60, Longs(vNovo));
        Assert.Single(arr.Estribos);
        Assert.Equal((2.5, 35.0), arr.Estribos[0]);
    }

    [Fact]
    public void QuatroRamosDoisEstribosComRamosInternosNasBarras()
    {
        var v = Valores(q => { q[TemplateVigaPreMoldada.ParRamosPonta] = "4"; q[TemplateVigaPreMoldada.ParRamosVao] = "4"; });
        var longs = Longs(v);
        var arr = TemplateVigaPreMoldada.ArranjoEstribos(v, 4, 40, 60, longs);
        Assert.Equal(2, arr.Estribos.Count);
        Assert.True(arr.Encostado);
        Assert.Equal(arr.Estribos[0].W, arr.Estribos[1].W, 6);
        Assert.Equal(2.5, arr.Estribos[0].X0, 6);
        Assert.Equal(40 - 2.5, arr.Estribos[1].X0 + arr.Estribos[1].W, 6);
        // 5 barras: cada estribo abraça 3 (a do meio na sobreposição) — os ramos internos encostam por dentro na barra do meio
        var inf = Inferiores(v, longs);
        double t = 0.63;
        var meio = inf[2];
        Assert.Equal(meio.C + meio.R, arr.Estribos[0].X0 + arr.Estribos[0].W - t, 2);
        Assert.Equal(meio.C - meio.R, arr.Estribos[1].X0 + t, 2);
        Assert.True(arr.Estribos[0].X0 + arr.Estribos[0].W > arr.Estribos[1].X0, "os estribos se sobrepõem");

        // 4 barras: estribos nas barras 1–3 e 2–4
        var v4 = Valores(q => q["Longitudinais"] = "Inferior|4|16|1|0|0||;Superior|4|10|1|0|0||");
        var l4 = Longs(v4);
        var a4 = TemplateVigaPreMoldada.ArranjoEstribos(v4, 4, 40, 60, l4);
        var i4 = Inferiores(v4, l4);
        Assert.True(a4.Encostado);
        Assert.Equal(i4[2].C + i4[2].R, a4.Estribos[0].X0 + a4.Estribos[0].W - t, 2);
        Assert.Equal(i4[1].C - i4[1].R, a4.Estribos[1].X0 + t, 2);
    }

    [Fact]
    public void SeisRamosTresEstribosEncadeados()
    {
        // viga larga, 6 barras inferiores: estribos nas barras 1–4, 2–5 e 3–6 (um ramo em cada barra)
        var v = Valores(q =>
        {
            q["B"] = "50"; q["Longitudinais"] = "Inferior|6|16|1|0|0||;Superior|6|10|1|0|0||";
            q[TemplateVigaPreMoldada.ParRamosPonta] = "6"; q[TemplateVigaPreMoldada.ParRamosVao] = "6";
        });
        var longs = Longs(v);
        var arr = TemplateVigaPreMoldada.ArranjoEstribos(v, 6, 50, 60, longs);
        Assert.Equal(3, arr.Estribos.Count);
        Assert.True(arr.Encostado);
        Assert.Empty(arr.Avisos);
        var inf = Inferiores(v, longs);
        double t = 0.63;
        Assert.Equal(inf[1].C - inf[1].R, arr.Estribos[1].X0 + t, 2);
        Assert.Equal(inf[3].C + inf[3].R, arr.Estribos[0].X0 + arr.Estribos[0].W - t, 2);
        Assert.Equal(inf[2].C - inf[2].R, arr.Estribos[2].X0 + t, 2);
        Assert.Equal(inf[4].C + inf[4].R, arr.Estribos[1].X0 + arr.Estribos[1].W - t, 2);

        // sem barras onde encostar (2 inferiores): distribuição por igual, com aviso
        var v2 = Valores(q => { q["B"] = "50"; q["Longitudinais"] = "Inferior|2|16|1|0|0||"; });
        var a2 = TemplateVigaPreMoldada.ArranjoEstribos(v2, 6, 50, 60, Longs(v2));
        Assert.Equal(3, a2.Estribos.Count);
        Assert.False(a2.Encostado);
        Assert.NotEmpty(a2.Avisos);
    }

    [Fact]
    public void QuantidadeNaRelacaoDobraETriplica()
    {
        int Qtd(string ramos, out ResultadoTemplate r)
        {
            r = Gerar(Valores(q =>
            {
                q["B"] = "50"; q["Longitudinais"] = "Inferior|6|16|1|0|0||;Superior|6|10|1|0|0||";
                q[TemplateVigaPreMoldada.ParRamosPonta] = ramos; q[TemplateVigaPreMoldada.ParRamosVao] = ramos;
            }));
            var d = DesenhoSvg.De(r, new ConfiguracaoArmadura());
            return d.Ra.Linhas.Where(l => Math.Abs(l.Bitola - 6.3) < 1e-9).Sum(l => l.Quantidade);
        }
        int q2 = Qtd("2", out var r2), q4 = Qtd("4", out var r4), q6 = Qtd("6", out var r6);
        Assert.Equal(2 * q2, q4);
        Assert.Equal(3 * q2, q6);
        Assert.All(r4.Faixas.Where(f => f.Barra == "estribo" && f.Tipo == TipoFaixa.Ortogonal), f => Assert.Equal(2, f.Repeticoes));
        Assert.All(r6.Faixas.Where(f => f.Barra == "estribo" && f.Tipo == TipoFaixa.Ortogonal), f => Assert.Equal(3, f.Repeticoes));
        // a forma do estribo de 4 ramos é mais estreita que a de 2
        double W(ResultadoTemplate r) { var e = r.Barras.Single(b => b.Nome == "estribo"); return e.Vertices.Max(p => p.X) - e.Vertices.Min(p => p.X); }
        Assert.True(W(r4) < W(r2) - 5);
        Assert.True(W(r6) <= W(r4) + 1e-6);   // 6 barras: 4 ramos = barras 1–4 e 3–6; 6 ramos = 1–4, 2–5, 3–6 (mesma largura)
        // peso: ramos/2 estribos por posição — a forma já leva as 2 repetições ("2x… N1"), o peso dela é o dos dois
        var zonas = new List<ZonaEstriboViga> { new ZonaEstriboViga { Barra = "estribo", Ramos = 4, Posicoes = { 10, 20, 30 } } };
        var so = new ResultadoTemplate();
        so.Barras.Add(r4.Barras.Single(b => b.Nome == "estribo"));
        Assert.Equal(2, so.Barras[0].Repeticoes);
        Assert.Equal(3 * MedidaBarra.Peso(so.Barras[0], new ConfiguracaoArmadura()), TemplateVigaPreMoldada.PesoPassivo(so, new ConfiguracaoArmadura(), zonas), 6);
    }

    [Fact]
    public void FormaDe4E6RamosEmEstribosIguaisDeslocadosEDescricaoComRepeticao()
    {
        // ajuste do engenheiro de 01/12/2026 (croqui): a forma do estribo de 4 ramos = 2 estribos iguais sobrepostos e deslocados na diagonal
        // (o 2º 0,6 da largura para a direita e um pouco para baixo); 6 ramos = 3 em escada. A descrição "2x44 N1 ø6.3 c/10 C=163"; a RA com
        // posições × n
        foreach (var (ramos, n) in new[] { ("4", 2), ("6", 3) })
        {
            var r = Gerar(Valores(q =>
            {
                q["B"] = "50"; q["Longitudinais"] = "Inferior|6|16|1|0|0||;Superior|6|10|1|0|0||";
                q[TemplateVigaPreMoldada.ParRamosPonta] = ramos; q[TemplateVigaPreMoldada.ParRamosVao] = ramos;
            }));
            var est = r.Barras.Single(b => b.Nome == "estribo");
            Assert.Equal(n, est.Repeticoes);
            double w = est.Vertices.Max(q => q.X) - est.Vertices.Min(q => q.X);
            // as cópias: contornos com a mesma forma, deslocadas k·(0,6·w; −dy)
            var copias = r.Contornos.Where(k => k.Layer == "ARM-BARRA-DETALHE" && k.Vertices.Count == est.Vertices.Count
                && Math.Abs(k.Vertices[0].X - est.Vertices[0].X - (k.Vertices[1].X - est.Vertices[1].X)) < 1e-6
                && Math.Abs(k.Vertices[0].X - est.Vertices[0].X) > 1e-6
                && k.Vertices.Zip(est.Vertices, (a, b) => (a.X - b.X, a.Y - b.Y)).Distinct().Count() == 1).ToList();
            Assert.Equal(n - 1, copias.Count);
            var desl = copias.Select(k => (k.Vertices[0].X - est.Vertices[0].X, k.Vertices[0].Y - est.Vertices[0].Y)).OrderBy(q => q.Item1).ToList();
            for (int k = 0; k < n - 1; k++)
            {
                Assert.Equal((k + 1) * 0.6 * w, desl[k].Item1, 6);
                Assert.True(desl[k].Item2 < 0, "deslocada para baixo");
            }
            // descrição e relação do aço
            var d = DesenhoSvg.De(r, new ConfiguracaoArmadura());
            var linha = d.Ra.Linhas.Single(l => Math.Abs(l.Bitola - 6.3) < 1e-9);
            Assert.Equal(0, linha.Quantidade % n);
            Assert.Contains($"{n}x{linha.Quantidade / n} N", d.Corpo);
        }
        // 2 ramos: como antes, sem repetição nem cópia
        var r2 = Gerar(Valores(q => { q["B"] = "50"; q["Longitudinais"] = "Inferior|6|16|1|0|0||;Superior|6|10|1|0|0||"; }));
        Assert.Equal(1, r2.Barras.Single(b => b.Nome == "estribo").Repeticoes);
    }

    [Fact]
    public void QuatroRamosNasPontasEDoisNoVao()
    {
        var v = Valores(q => { q[TemplateVigaPreMoldada.ParRamosPonta] = "4"; q["EstZonaPonta"] = "100"; });
        var r = Gerar(v);
        // duas barras de estribo: a do vão ("estribo", 2 ramos) e a das pontas ("estribo_4r", 2 por posição)
        Assert.Contains(r.Barras, b => b.Nome == "estribo");
        Assert.Contains(r.Barras, b => b.Nome == "estribo_4r");
        var fp = r.Faixas.Where(f => f.Barra == "estribo_4r" && f.Tipo == TipoFaixa.Ortogonal).ToList();
        Assert.Equal(2, fp.Count);
        Assert.All(fp, f => Assert.Equal(2, f.Repeticoes));
        Assert.Single(r.Faixas, f => f.Barra == "estribo" && f.Tipo == TipoFaixa.Ortogonal);
        // uma seção a mais, na zona da ponta: A-A (4 ramos) e B-B (vão)
        Assert.Contains(r.Textos, t => t.Texto == "SEÇÃO A-A - ARMADURA");
        Assert.Contains(r.Textos, t => t.Texto == "SEÇÃO B-B - ARMADURA");
        Assert.DoesNotContain(r.Textos, t => t.Texto == "SEÇÃO C-C - ARMADURA");
        // 3D: na ponta, 2 estribos por posição; no vão, 1
        var bars = VigaRebarLayout.Compute(v, new ConfiguracaoArmadura(), 0, 0);
        var est = bars.Where(b => b.Role == BarRole.Stirrup).SelectMany(b => b.Instances()).Select(i => i.Average(p => p.A) * 30.48).ToList();
        int naPonta = est.Count(x => x < 50), noMeio = est.Count(x => Math.Abs(x - 300) < 7.5);
        Assert.Equal(0, naPonta % 2);
        Assert.True(naPonta >= 8);
        Assert.Equal(1, noMeio);
    }

    [Fact]
    public void CortanteUsaOsRamosDaZona()
    {
        CargasViga Cargas() => new CargasViga { G = 10, Q = 5, ApoioE = 15, ApoioD = 15 };
        var r2 = CalculoViga.Calcular(Valores(), Cargas());
        var r4 = CalculoViga.Calcular(Valores(q => { q[TemplateVigaPreMoldada.ParRamosPonta] = "4"; q[TemplateVigaPreMoldada.ParRamosVao] = "4"; }), Cargas());
        Assert.Equal(2, r2.RamosPonta);
        Assert.Equal(4, r4.RamosPonta);
        Assert.Equal(4, r4.RamosVao);
        Assert.Equal(r2.EstBitola, r4.EstBitola, 6);
        Assert.Equal(r2.EspPonta, r4.EspPonta, 6);   // limitado pelo padrão do escritório
        Assert.Equal(2 * (r2.VRd3Ponta - r2.Vc), r4.VRd3Ponta - r4.Vc, 6);   // As,sw = n·A(φ)/s
        Assert.Contains(r4.Memoria.SelectMany(m => m.Linhas), l => l.Contains("4 ramos"));
        Assert.DoesNotContain(r2.Memoria.SelectMany(m => m.Linhas), l => l.Contains("4 ramos"));
    }
}
