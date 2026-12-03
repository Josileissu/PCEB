using System;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Calculo;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using Xunit;
using BarRole = DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D.BarRole;
using VigaRebarLayout = DEB.Core.Elementos.Viga.PreMoldada.Modelo3D.VigaRebarLayout;

namespace DEB.Core.Tests;

/// <summary>
/// D72 (pedido do engenheiro, 03/12/2026): estribo da peça "duplo (retorno)" — U com as duas pernas retornando por cima até o outro lado,
/// uma sobre a outra, com gancho de 90° na ponta de cada retorno. Conta como fechado no cortante e na torção; com a nervura estreita do 2º
/// estágio é aceito sem aviso.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class VigaEstriboDuploTests
{
    private static ValoresTemplate Valores(Action<ValoresTemplate> ajustar = null)
    {
        var v = new ValoresTemplate(new TemplateVigaPreMoldada().Parametros);
        v["B"] = "40"; v["H"] = "60"; v["L"] = "600"; v["ExtE"] = TemplateVigaPreMoldada.Reta; v["ExtD"] = TemplateVigaPreMoldada.Reta;
        v["Longitudinais"] = "Inferior|3|16|1|0|0||;Superior|2|10|1|0|0||";
        ajustar?.Invoke(v);
        return v;
    }

    /// <summary>2º estágio com a nervura estreita (b,2ºestágio = 30 cm sobre a peça de 40), que leva estribo próprio.</summary>
    private static ValoresTemplate Estreita(Action<ValoresTemplate> ajustar = null) => Valores(x =>
    {
        x["SegEstagio"] = "Sim"; x["SegEstagioCapa"] = "5";
        x[TemplateVigaPreMoldada.ParHLaje] = "20"; x[TemplateVigaPreMoldada.ParMesaE] = "30"; x[TemplateVigaPreMoldada.ParMesaD] = "45";
        x[TemplateVigaPreMoldada.ParBNervura] = "30";
        ajustar?.Invoke(x);
    });

    private static readonly Action<ValoresTemplate> Duplo = x => x["EstTipo"] = TemplateVigaPreMoldada.EstDuplo;
    private static readonly Action<ValoresTemplate> Aba = x => { x["Aba"] = TemplateVigaPreMoldada.AbaDir; x["AbaLargura"] = "15"; x["AbaAltura"] = "20"; };

    private static BarraTemplate Estribo(ValoresTemplate v, ConfiguracaoArmadura cfg, out ResultadoTemplate r)
    {
        r = new TemplateVigaPreMoldada().Gerar(v, cfg);
        return r.Barras.Single(b => b.Nome == "estribo");
    }

    [Fact]
    public void OpcaoNoParametro()
    {
        var p = new TemplateVigaPreMoldada().Parametros.Single(x => x.Nome == "EstTipo");
        Assert.Equal(new[] { TemplateVigaPreMoldada.EstFechado, TemplateVigaPreMoldada.EstAberto, TemplateVigaPreMoldada.EstDuplo }, p.Opcoes);
        Assert.Equal(TemplateVigaPreMoldada.EstFechado, p.Padrao);   // o padrão continua o fechado
    }

    [Fact]
    public void FormaDaBarra()
    {
        var cfg = new ConfiguracaoArmadura();
        var v = Valores(Duplo);
        var e = Estribo(v, cfg, out _);
        double w = 40 - 2 * v.Numero("CobLateral"), hh = 60 - v.Numero("CobFundo") - v.Numero("CobTopo"), phi = v.Numero("EstBitola") / 10;
        var (lg, d) = TemplateVigaPreMoldada.MedidasDuplo(v, cfg, w);
        Assert.True(lg > 0 && d > 0);
        // 0 gancho, 1 retorno de baixo, 2 perna direita, 3 fundo, 4 perna esquerda, 5 retorno de cima, 6 gancho
        Assert.Equal(8, e.Vertices.Count);
        Assert.Equal(new[] { FormatoSegmento.Gancho90, FormatoSegmento.Linha, FormatoSegmento.Linha, FormatoSegmento.Linha, FormatoSegmento.Linha,
                             FormatoSegmento.Linha, FormatoSegmento.Gancho90 }, e.Formatos);
        Assert.Empty(e.Sobrepostos);   // os dois retornos contam inteiros
        var p = e.Vertices;
        // fundo e pernas
        Assert.Equal(w, p[2].X - p[4].X, 6);
        Assert.Equal(hh, p[5].Y - p[4].Y, 6);
        Assert.Equal(hh - phi, p[2].Y - p[3].Y, 6);
        // retornos horizontais, sobrepostos (o de baixo um φ abaixo do de cima), de largura w − d, traspassados
        Assert.Equal(p[1].Y, p[2].Y, 6); Assert.Equal(p[5].Y, p[6].Y, 6);
        Assert.Equal(phi, p[5].Y - p[1].Y, 6);
        Assert.Equal(w - d, p[2].X - p[1].X, 6); Assert.Equal(w - d, p[6].X - p[5].X, 6);
        Assert.True(p[6].X > p[1].X);   // traspasse
        // ganchos para baixo (para dentro da peça), a d da perna do outro lado, com o comprimento do gancho do fechado
        Assert.Equal(p[0].X, p[1].X, 6); Assert.Equal(lg, p[1].Y - p[0].Y, 6); Assert.Equal(d, p[1].X - p[4].X, 6);
        Assert.Equal(p[7].X, p[6].X, 6); Assert.Equal(lg, p[6].Y - p[7].Y, 6); Assert.Equal(d, p[2].X - p[6].X, 6);
        // cotas: fundo, perna esquerda e retorno de cima
        Assert.Equal(new[] { 3, 4, 5 }, e.Cotados.OrderBy(i => i));
    }

    [Fact]
    public void ComprimentoDeCorte()
    {
        var cfg = new ConfiguracaoArmadura();
        var v = Valores(Duplo);
        var e = Estribo(v, cfg, out _);
        double w = 40 - 2 * v.Numero("CobLateral"), hh = 60 - v.Numero("CobFundo") - v.Numero("CobTopo");
        double bit = v.Numero("EstBitola"), phi = bit / 10;
        var (lg, d) = TemplateVigaPreMoldada.MedidasDuplo(v, cfg, w);
        // medidas externas: 2 retornos (w − d), pernas hh e hh − φ, fundo w, 2 ganchos; 4 cantos e 2 ganchos de 90° descontados (como no fechado)
        double ext = 2 * (w - d) + hh + (hh - phi) + w + 2 * lg;
        double pino = cfg.Dobramento.DiametroPino(bit, v["EstAco"], true), re = (pino + phi) / 2, re2 = pino / 2 + phi;
        double desconto = cfg.DescontarDobras ? 6 * (2 * re2 - re * Math.PI / 2) : 0;
        double esperado = CalculoComprimento.Arredondar(ext - desconto, cfg.CasasDecimais, cfg.Arredondamento);
        Assert.Equal(esperado, MedidaBarra.Unitario(e, cfg), 6);
        // frente ao fechado da mesma seção (2w + 2hh + 2 passagens d + 2 ganchos, 5 dobras de canto e 2 de gancho): + w − φ − 4d e uma
        // dobra de canto a menos
        var f = Estribo(Valores(), cfg, out _);
        double canto = cfg.DescontarDobras ? 2 * re2 - re * Math.PI / 2 : 0;
        Assert.InRange(MedidaBarra.Unitario(e, cfg) - MedidaBarra.Unitario(f, cfg) - (w - phi - 4 * d + canto), -1.0, 1.0);
    }

    [Fact]
    public void SecaoE3D()
    {
        var cfg = new ConfiguracaoArmadura();
        var v = Valores(Duplo);
        Estribo(v, cfg, out var r);
        Estribo(Valores(), cfg, out var rf);
        // seção X-X - armadura: a polilinha aberta do duplo (8 vértices) no lugar do retângulo do fechado
        Assert.Contains(r.Contornos, k => k.Layer == "ARM-BARRA-DETALHE" && !k.Fechado && k.Vertices.Count == 8);
        Assert.DoesNotContain(rf.Contornos, k => k.Layer == "ARM-BARRA-DETALHE" && !k.Fechado && k.Vertices.Count == 8);
        // 3D: barra aberta com os retornos e os ganchos (8 pontos), sem os ganchos de 135° do fechado
        var est = VigaRebarLayout.Compute(v, cfg, 0, 0).Where(b => b.Role == BarRole.Stirrup).ToList();
        Assert.NotEmpty(est);
        Assert.All(est, b => { Assert.False(b.Closed); Assert.False(b.Hooks135); Assert.Equal(8, b.Points.Count); });
    }

    /// <summary>
    /// Imagem para o engenheiro: só roda com ARM_ESTRIBO_DUPLO_3D = pasta de saída. Grava em SVG o eixo do estribo duplo do 3D (o que vai
    /// para o Revit e para a janela) no plano da seção, com e sem a nervura estreita, ampliado.
    /// </summary>
    [Fact]
    public void GerarEixo3DParaConferir()
    {
        string saida = Environment.GetEnvironmentVariable("ARM_ESTRIBO_DUPLO_3D");
        if (string.IsNullOrEmpty(saida)) return;
        System.IO.Directory.CreateDirectory(saida);
        foreach (var (nome, v) in new[] { ("eixo3d_duplo", Valores(Duplo)), ("eixo3d_duplo_nervura", Estreita(Duplo)) })
        {
            var bars = VigaRebarLayout.Compute(v, new ConfiguracaoArmadura(), 0, 0).Where(b => b.Role == BarRole.Stirrup).ToList();
            double x0 = bars[0].Points[0].A; const double cm = 30.48;   // o 3D é em pés
            var sb = new System.Text.StringBuilder();
            const double k = 10, m = 40;   // 10 px/cm
            sb.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"560\" height=\"1000\" style=\"background:#fff\">");
            sb.Append($"<rect x=\"{m}\" y=\"{m}\" width=\"{40 * k}\" height=\"{(100 - 15) * k}\" fill=\"none\" stroke=\"#bbb\"/>");
            foreach (var b in bars.Where(b => Math.Abs(b.Points[0].A - x0) < 1e-6))
            {
                string pts = string.Join(" ", (b.Closed ? b.Points.Concat(new[] { b.Points[0] }) : b.Points).Select(p => FormattableString.Invariant($"{m + p.B * cm * k:0.##},{m + (85 - p.C * cm) * k:0.##}")));
                sb.Append($"<polyline points=\"{pts}\" fill=\"{(b.Closed ? "rgba(0,0,255,0.05)" : "none")}\" stroke=\"{(b.Closed ? "blue" : "red")}\" stroke-width=\"{FormattableString.Invariant($"{b.DiameterMm / 10 * k:0.#}")}\" stroke-opacity=\"0.6\"/>");
            }
            sb.Append("</svg>");
            System.IO.File.WriteAllText(System.IO.Path.Combine(saida, nome + ".svg"), sb.ToString());
        }
    }

    [Fact]
    public void CalculoIgualAoFechado()
    {
        Assert.True(TemplateVigaPreMoldada.DuploResisteTorcao);
        var cargas = new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 };
        // com torção (aba de um lado), sem e com a nervura estreita: as mesmas verificações (área por metro) do fechado
        foreach (var (fd, ff) in new (ValoresTemplate, ValoresTemplate)[]
                 {
                     (Valores(x => { Aba(x); Duplo(x); }), Valores(Aba)),
                     (Estreita(x => { Aba(x); Duplo(x); }), Estreita(Aba)),
                 })
        {
            Assert.False(TemplateVigaPreMoldada.EstriboDaPecaSemTorcao(fd));
            var rd = CalculoViga.Calcular(fd, cargas);
            var rf = CalculoViga.Calcular(ff, cargas);
            Assert.Contains(rf.Verificacoes, k => k.Codigo == "K15");
            Assert.Equal(rf.Verificacoes.Select(k => (k.Codigo, k.Valor, k.Limite, k.Situacao)), rd.Verificacoes.Select(k => (k.Codigo, k.Valor, k.Limite, k.Situacao)));
        }
    }

    [Fact]
    public void NervuraEstreitaSemAviso()
    {
        var cfg = new ConfiguracaoArmadura();
        var v = Estreita(Duplo);
        Assert.NotNull(TemplateVigaPreMoldada.EstriboNervura(v));
        Assert.False(TemplateVigaPreMoldada.EstriboDaPecaAberto(v));
        Assert.False(TemplateVigaPreMoldada.AbertoTrocadoPorFechado(v));
        var e = Estribo(v, cfg, out var r);
        Assert.DoesNotContain(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, r.Avisos);
        // o duplo fecha no topo da peça (a nervura leva o estribo dela)
        Assert.Equal(8, e.Vertices.Count);
        Assert.Equal(60 - v.Numero("CobFundo") - v.Numero("CobTopo"), e.Vertices[5].Y - e.Vertices[4].Y, 6);
        var c = CalculoViga.Calcular(Estreita(x => { Aba(x); Duplo(x); }), new CargasViga { GAba = 15, QAba = 5, ApoioE = 15, ApoioD = 15 });
        Assert.DoesNotContain(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, c.Avisos);
    }

    [Fact]
    public void AbertoComNervuraEstreitaSugereODuplo()
    {
        var v = Estreita(x => x["EstTipo"] = TemplateVigaPreMoldada.EstAberto);
        var r = new TemplateVigaPreMoldada().Gerar(v, new ConfiguracaoArmadura());
        Assert.Contains(TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura, r.Avisos);
        Assert.Contains(TemplateVigaPreMoldada.EstDuplo, TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura);
        Assert.DoesNotContain("ainda não existe", TemplateVigaPreMoldada.AvisoEstriboAbertoComNervura);
    }
}
