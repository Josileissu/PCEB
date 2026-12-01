using System;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using DEB.Core.Persistencia;
using Xunit;

namespace DEB.Core.Tests;

/// <summary>
/// Descrição da faixa em cota separada do comprimento (D63, item 14): quebra pela largura e sobe; abaixo do mínimo, sai para o lado
/// com linha de chamada; lado pela posição na peça; cadeias dos templates sem encavalar.
/// </summary>
[Collection("Pilar")]   // os templates usam os catálogos estáticos
public class TextoFaixaEmCotaTests
{
    private const double H = 5;
    private const string Texto = "2x10 N1 %%c6.3 c/10";

    private static ArranjoTextoFaixa Horizontal(double largura, string texto = Texto, LadoChamadaFaixa lado = LadoChamadaFaixa.Auto, int nivel = 0) =>
        TextoFaixaEmCota.Calcular(new EntradaTextoFaixa { A = (100, 0), B = (100 + largura, 0), Altura = H, Texto = texto, Lado = lado, Nivel = nivel });

    [Fact]
    public void LarguraMinimaEhAMaiorPalavraOuQuatroCaracteres()
    {
        // "%%c6.3" conta 4 caracteres (ø6.3); a maior palavra é "2x10" ou "c/10" (4) → 4 × 0,75 h
        Assert.Equal(4, TextoFaixaEmCota.Caracteres("%%c6.3"));
        Assert.Equal(4 * 0.75 * H, TextoFaixaEmCota.LarguraMinima(Texto, H), 9);
        // palavra comprida manda
        Assert.Equal(6 * 0.75 * H, TextoFaixaEmCota.LarguraMinima("5 N7 %%c10.0", H) + 0.75 * H, 9);
        // texto curto ("N3"): no mínimo 4 caracteres
        Assert.Equal(4 * 0.75 * H, TextoFaixaEmCota.LarguraMinima("N3", H), 9);
        // largura útil = faixa − 0,25 h de cada lado
        Assert.True(TextoFaixaEmCota.CabeDentro(Texto, 4 * 0.75 * H + 0.5 * H, H));
        Assert.False(TextoFaixaEmCota.CabeDentro(Texto, 4 * 0.75 * H + 0.5 * H - 0.01, H));
    }

    [Fact]
    public void FaixaLargaTextoInteiroNumaLinhaAcimaDaLinhaDeCota()
    {
        var a = Horizontal(300);
        Assert.True(a.Dentro);
        Assert.False(a.ComChamada);
        Assert.Equal(new[] { "2x10 N1 %%c6.3 c/10" }, a.Linhas);
        Assert.Equal(AncoragemTextoFaixa.BaixoCentro, a.Ancoragem);
        Assert.Equal(300 - 0.5 * H, a.Largura, 9);                      // o MText quebra sozinho nesta largura
        Assert.Equal(250, a.Insercao.X, 9);                             // meio da faixa
        Assert.Equal(TextoFaixaEmCota.Afastamento * H, a.Insercao.Y, 9); // logo acima da linha
        Assert.Equal(0, a.Rotacao, 9);
    }

    [Fact]
    public void EstreitandoQuebraECresceParaCima()
    {
        var larga = Horizontal(80);
        var media = Horizontal(45);
        var estreita = Horizontal(4 * 0.75 * H + 0.5 * H);   // a largura mínima: uma palavra por linha
        Assert.True(larga.Dentro && media.Dentro && estreita.Dentro);
        Assert.Single(larga.Linhas);
        Assert.Equal(new[] { "2x10 N1", "%%c6.3 c/10" }, media.Linhas);
        Assert.Equal(new[] { "2x10", "N1", "%%c6.3", "c/10" }, estreita.Linhas);
        // o pé do texto continua logo acima da linha; o topo sobe
        Assert.Equal(larga.B0, estreita.B0, 9);
        Assert.True(media.B1 > larga.B1 && estreita.B1 > media.B1);
        // nenhuma linha estimada passa da largura útil
        Assert.All(media.Linhas, l => Assert.True(TextoFaixaEmCota.Largura(l, H) <= media.Largura + 1e-9));
    }

    [Fact]
    public void QuebrasDoUsuarioContinuamValendo()
    {
        var a = Horizontal(300, "2x10 N1\\P%%c6.3 c/10");
        Assert.True(a.Dentro);
        Assert.Equal(new[] { "2x10 N1", "%%c6.3 c/10" }, a.Linhas);
        // fora da faixa também (sem largura forçada: só as quebras do usuário)
        var f = Horizontal(10, "2x10 N1\\P%%c6.3 c/10");
        Assert.False(f.Dentro);
        Assert.Equal(new[] { "2x10 N1", "%%c6.3 c/10" }, f.Linhas);
        Assert.Equal(0, f.Largura);
    }

    [Fact]
    public void AbaixoDoMinimoSaiParaOLadoComChamada()
    {
        double largura = 16;   // "5 N7 ø10.0": ø10.0 = 5 caracteres = 18,75 > 16 − 2,5
        var dir = Horizontal(largura, "5 N7 %%c10.0");
        Assert.False(dir.Dentro);
        Assert.True(dir.ComChamada);
        Assert.Equal(1, dir.Lado);                                       // Auto = direita
        Assert.Equal(AncoragemTextoFaixa.BaixoEsquerda, dir.Ancoragem);
        Assert.Equal(new[] { "5 N7 %%c10.0" }, dir.Linhas);              // uma linha, sem largura forçada
        Assert.Equal(116 + TextoFaixaEmCota.AfastamentoPonta * H, dir.Insercao.X, 9);
        Assert.Equal((108.0, 0.0), dir.InicioChamada);                   // a chamada sai do meio da faixa
        Assert.True(dir.FimChamada.X > 108 && dir.FimChamada.X < dir.Insercao.X);
        var esq = Horizontal(largura, "5 N7 %%c10.0", LadoChamadaFaixa.Esquerda);
        Assert.Equal(-1, esq.Lado);
        Assert.Equal(AncoragemTextoFaixa.BaixoDireita, esq.Ancoragem);
        Assert.Equal(100 - TextoFaixaEmCota.AfastamentoPonta * H, esq.Insercao.X, 9);
        Assert.True(esq.A1 <= -largura / 2);                             // a caixa toda fora da faixa
        Assert.True(esq.FimChamada.X < 108 && esq.FimChamada.X > esq.Insercao.X - 1e-9);
        // nível: sobe linhas inteiras
        var alto = Horizontal(largura, "5 N7 %%c10.0", LadoChamadaFaixa.Esquerda, 2);
        Assert.Equal(esq.Insercao.Y + 2 * TextoFaixaEmCota.PassoLinha * H, alto.Insercao.Y, 9);
    }

    [Fact]
    public void VerticalLeDeBaixoParaCimaEEsquerdaEhParaBaixo()
    {
        var a = TextoFaixaEmCota.Calcular(new EntradaTextoFaixa
        {
            A = (0, 200), B = (0, 100), Altura = H, Texto = "N3", Lado = LadoChamadaFaixa.Esquerda,   // pontas ao contrário
        });
        Assert.Equal(Math.PI / 2, a.Rotacao, 9);
        Assert.True(a.Dentro);
        Assert.Equal(-TextoFaixaEmCota.Afastamento * H, a.Insercao.X, 9);   // "acima" do texto girado = à esquerda da linha
        Assert.Equal(150, a.Insercao.Y, 9);
        var f = TextoFaixaEmCota.Calcular(new EntradaTextoFaixa { A = (0, 100), B = (0, 110), Altura = H, Texto = "21 N1 c/15", Lado = LadoChamadaFaixa.Esquerda });
        Assert.False(f.Dentro);
        Assert.True(f.Insercao.Y < 100);                                     // esquerda = para baixo
    }

    [Fact]
    public void TextoMovidoAMaoFicaOndeOUsuarioPos()
    {
        var a = TextoFaixaEmCota.Calcular(new EntradaTextoFaixa
        {
            A = (100, 0), B = (116, 0), Altura = H, Texto = "5 N7 %%c10.0", Deslocamento = (30, 12), InicioChamada = (2, 0),
        });
        Assert.Equal((138.0, 12.0), a.Insercao);
        Assert.Equal((110.0, 0.0), a.InicioChamada);
        Assert.True(a.ComChamada);
    }

    [Fact]
    public void DadosNovosVaoEVoltamNoXData()
    {
        var f = new DadosFaixa
        {
            Tipo = TipoFaixa.Ortogonal, LadoChamada = LadoChamadaFaixa.Esquerda, NivelChamada = 2,
            TextoMovido = true, TextoDx = 3.5, TextoDy = -1.25, TemInicioChamada = true, InicioChamadaDx = 4, InicioChamadaDy = 0.5,
        };
        var x = CodecDados.DecodificarFaixa(CodecDados.Codificar(f));
        Assert.Equal(LadoChamadaFaixa.Esquerda, x.LadoChamada);
        Assert.Equal(2, x.NivelChamada);
        Assert.True(x.TextoMovido);
        Assert.Equal((3.5, -1.25), (x.TextoDx, x.TextoDy));
        Assert.True(x.TemInicioChamada);
        Assert.Equal((4.0, 0.5), (x.InicioChamadaDx, x.InicioChamadaDy));
        // faixa antiga: Auto, nível 0, nada movido
        var antiga = CodecDados.DecodificarFaixa(CodecDados.Codificar(new DadosFaixa()));
        Assert.Equal(LadoChamadaFaixa.Auto, antiga.LadoChamada);
        Assert.False(antiga.TextoMovido || antiga.TemInicioChamada);
        // ARMTEXTOPADRAO esquece as posições postas à mão
        x.PontasNoTexto.Add((0, 1, 1));
        x.RestaurarPosicaoTexto();
        Assert.False(x.TextoMovido || x.TemInicioChamada);
        Assert.Empty(x.PontasNoTexto);
        // a descrição em texto próprio é uma parte nova ("FXTXT"), com vínculo à faixa
        var v = CodecDados.DecodificarVinculo(CodecDados.Codificar(new Vinculo { Tipo = TipoParte.TextoFaixa, HandleBarra = "1A2B" }));
        Assert.Equal(TipoParte.TextoFaixa, v.Tipo);
        Assert.Equal("1A2B", v.HandleBarra);
    }

    [Fact]
    public void TextoDaCotaNovoSoComOComprimentoEDescricaoAntigaLida()
    {
        Assert.Equal("\\X300", TextoFaixa.NaCota("300", true));
        Assert.Equal(" ", TextoFaixa.NaCota("300", false));   // vazio = a medida do CAD
        // desenhos antigos: "descrição\Xcomprimento", Acima ("descrição\Pcomprimento") e Abaixo ("\Xdescrição\Pcomprimento")
        Assert.Equal("21 N1 c/15", TextoFaixa.DescricaoAntiga("21 N1 c/15\\X300"));
        Assert.Equal("4 N2\\P%%c8.0", TextoFaixa.DescricaoAntiga("\\X4 N2\\P%%c8.0"));
        Assert.Equal("21 N1\\Pc/15", TextoFaixa.DescricaoAntiga("21 N1\\Pc/15"));
    }

    [Fact]
    public void LadoPelaPosicaoNaPeca()
    {
        var r = new ResultadoTemplate();
        r.Contornos.Add(new ContornoTemplate { Vertices = { (0, 0), (500, 0), (500, 60), (0, 60) }, Fechado = true });
        r.Contornos.Add(new ContornoTemplate { Vertices = { (0, 0), (25, 0), (25, 20), (0, 20) }, Fechado = true });   // detalhe: não manda
        Assert.Equal(LadoChamadaFaixa.Esquerda, ArranjoFaixasTemplate.LadoPelaPeca(r, (25, -20), (41, -20)));
        Assert.Equal(LadoChamadaFaixa.Direita, ArranjoFaixasTemplate.LadoPelaPeca(r, (459, -20), (475, -20)));
        Assert.Equal(LadoChamadaFaixa.Direita, ArranjoFaixasTemplate.LadoPelaPeca(r, (900, -20), (910, -20)));   // fora da peça
        // vertical (pilar): metade de baixo = esquerda (para baixo)
        var p = new ResultadoTemplate();
        p.Contornos.Add(new ContornoTemplate { Vertices = { (0, 0), (40, 0), (40, 1000), (0, 1000) }, Fechado = true });
        Assert.Equal(LadoChamadaFaixa.Esquerda, ArranjoFaixasTemplate.LadoPelaPeca(p, (-30, 100), (-30, 120)));
        Assert.Equal(LadoChamadaFaixa.Direita, ArranjoFaixasTemplate.LadoPelaPeca(p, (-30, 900), (-30, 920)));
    }

    [Fact]
    public void CadeiaDeFaixasEstreitasNaoEncavala()
    {
        var cfg = new ConfiguracaoArmadura();
        var r = new ResultadoTemplate { Escala = 25 };
        r.Contornos.Add(new ContornoTemplate { Vertices = { (0, 0), (500, 0), (500, 60), (0, 60) }, Fechado = true });
        r.Barras.Add(new BarraTemplate { Nome = "d", Bitola = 8, Quantidade = 4, Vertices = { (0, 0), (0, 50) } });
        r.Barras.Add(new BarraTemplate { Nome = "s", Bitola = 10, Quantidade = 5, Vertices = { (0, 0), (0, 50) } });
        r.Barras.Add(new BarraTemplate { Nome = "e", Bitola = 6.3, Quantidade = 20, Vertices = { (0, 0), (0, 50) } });
        // na ponta esquerda: dente (0–12), suspensão (12–24) e estribos (24–300), todos na mesma linha de cota
        r.Faixas.Add(TemplateVigaPreMoldada.FaixaContada("d", 0, 12, -20, 4, -16, 25, cfg));
        r.Faixas.Add(TemplateVigaPreMoldada.FaixaContada("s", 12, 24, -20, 5, -16, 25, cfg));
        r.Faixas.Add(new FaixaTemplate { Barra = "e", P1 = (24, -20), P2 = (300, -20), Posicao = (162, -16), Espacamento = 15, Escala = 25 });
        ArranjoFaixasTemplate.Resolver(r, cfg);
        Assert.All(r.Faixas.Take(2), f => Assert.Equal(LadoChamadaFaixa.Esquerda, f.LadoChamada));
        Assert.Equal(LadoChamadaFaixa.Esquerda, r.Faixas[2].LadoChamada);   // o meio dela (162) está na metade esquerda
        // as duas estreitas saem para a esquerda: a da ponta fica embaixo, a vizinha sobe para não encostar
        Assert.Equal(0, r.Faixas[0].NivelChamada);
        Assert.True(r.Faixas[1].NivelChamada > 0);
        Assert.Equal(0, r.Faixas[2].NivelChamada);
        // chamar de novo não muda nada
        int n1 = r.Faixas[1].NivelChamada;
        ArranjoFaixasTemplate.Resolver(r, cfg);
        Assert.Equal(n1, r.Faixas[1].NivelChamada);
    }

    [Fact]
    public void VigaComDentesSemDescricoesSobrepostas()
    {
        // B=30, H=60, L=500 com dentes e 4 ramos nas pontas (o caso do engenheiro)
        var t = new TemplateVigaPreMoldada();
        var v = new ValoresTemplate(t.Parametros);
        v["Nome"] = "V1"; v["B"] = "30"; v["H"] = "60"; v["L"] = "500"; v["EstRamosPonta"] = "4";
        var cfg = new ConfiguracaoArmadura();
        var r = t.Gerar(v, cfg);
        ArranjoFaixasTemplate.Resolver(r, cfg);
        var cotas = r.Faixas.Where(f => ArranjoFaixasTemplate.TemCota(f.Tipo)).ToList();
        Assert.Contains(cotas, f => f.Barra.StartsWith("gerber"));
        // nenhuma das quebras estimadas de antes: a descrição quebra sozinha pela largura
        Assert.All(cotas.Where(f => f.Barra.StartsWith("gerber") || f.Barra.StartsWith("suspensao")), f => Assert.Empty(f.Quebras));
        // descrições de cada linha de cota (estimadas) não se sobrepõem
        var caixas = cotas.Select(f =>
        {
            var b = r.Barras.First(x => x.Nome == f.Barra);
            double esc = f.Escala > 0 ? f.Escala : b.Escala > 0 ? b.Escala : r.Escala;
            double h = cfg.AlturaTexto(1, esc);
            var (a, bb) = ArranjoFaixasTemplate.LinhaDeCota(f);
            var d = ArranjoFaixasTemplate.Dados(f, esc);
            d.Quantidade = 10;
            string tx = TextoFaixa.Formatar(d, new DadosArmadura { Numero = 10, Bitola = b.Bitola, Quantidade = 10 }, cfg);
            return TextoFaixaEmCota.Calcular(new EntradaTextoFaixa { A = a, B = bb, Altura = h, Texto = tx, Lado = f.LadoChamada, Nivel = f.NivelChamada, Avanco = f.AvancoChamada }).Caixa();
        }).ToList();
        for (int i = 0; i < caixas.Count; i++)
            for (int j = i + 1; j < caixas.Count; j++)
            {
                var a = caixas[i]; var b = caixas[j];
                bool cruza = a.X0 < b.X1 - 1e-6 && b.X0 < a.X1 - 1e-6 && a.Y0 < b.Y1 - 1e-6 && b.Y0 < a.Y1 - 1e-6;
                Assert.False(cruza, $"descrições de {cotas[i].Barra} e {cotas[j].Barra} encavaladas");
            }
    }
}
