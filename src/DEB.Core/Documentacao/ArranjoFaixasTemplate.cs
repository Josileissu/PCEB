using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Descricao;
using DEB.Core.Modelo;
using DEB.Core.Motor;

namespace DEB.Core.Documentacao;

/// <summary>
/// Descrição das faixas em cota dos templates (D63, item 14): decide o LADO para onde a descrição sai quando não cabe na faixa (pela
/// posição da faixa na peça: metade esquerda → esquerda, metade direita → direita) e, nas cadeias de faixas estreitas (dente, suspensão,
/// zonas de estribos na mesma linha de cota), o NÍVEL de cada descrição que sai, para não cair em cima da vizinha. Grava o resultado
/// em <see cref="FaixaTemplate.LadoChamada"/> e <see cref="FaixaTemplate.NivelChamada"/>; o CAD (ARMTEMPLATE) e a prévia (DesenhoSvg)
/// chamam antes de desenhar, e chamar de novo não muda nada. O texto é estimado com a posição "N10" (o CAD numera depois).
/// </summary>
public static class ArranjoFaixasTemplate
{
    /// <summary>Número usado para estimar o texto antes da numeração (dois algarismos: estimativa pelo lado largo).</summary>
    private const int NumeroEstimado = 10;
    /// <summary>Nível máximo que a cadeia sobe uma descrição.</summary>
    private const int NivelMaximo = 8;

    /// <summary>Resolve lado e nível das faixas em cota de <paramref name="r"/> (ver a classe).</summary>
    public static void Resolver(ResultadoTemplate r, ConfiguracaoArmadura cfg)
    {
        cfg ??= new ConfiguracaoArmadura();
        var itens = new List<(FaixaTemplate F, EntradaTextoFaixa E, double H)>();
        foreach (var f in r.Faixas)
        {
            if (!TemCota(f.Tipo)) continue;
            var b = r.Barras.FirstOrDefault(x => x.Nome == f.Barra);
            if (b == null) continue;
            var (a, bb) = LinhaDeCota(f);
            if (f.LadoChamada == LadoChamadaFaixa.Auto) f.LadoChamada = LadoPelaPeca(r, a, bb);
            double esc = f.Escala > 0 ? f.Escala : b.Escala > 0 ? b.Escala : r.Escala > 0 ? r.Escala : 25;
            double h = cfg.AlturaTexto(1, esc);
            string texto = TextoEstimado(f, b, esc, cfg);
            itens.Add((f, new EntradaTextoFaixa { A = a, B = bb, Altura = h, Texto = texto, Lado = f.LadoChamada, Nivel = f.NivelChamada, Avanco = f.AvancoChamada }, h));
        }
        // cadeias: faixas paralelas na mesma linha de cota
        var feitos = new bool[itens.Count];
        for (int i = 0; i < itens.Count; i++)
        {
            if (feitos[i]) continue;
            var grupo = new List<int> { i };
            feitos[i] = true;
            var ui = TextoFaixaEmCota.Sentido(itens[i].E.A, itens[i].E.B);
            var mi = Meio(itens[i].E);
            for (int j = i + 1; j < itens.Count; j++)
            {
                if (feitos[j]) continue;
                var uj = TextoFaixaEmCota.Sentido(itens[j].E.A, itens[j].E.B);
                var mj = Meio(itens[j].E);
                double tol = 0.5 * Math.Max(itens[i].H, itens[j].H);
                if (Math.Abs(ui.X * uj.X + ui.Y * uj.Y) < 0.9999) continue;
                if (Math.Abs((mj.X - mi.X) * -ui.Y + (mj.Y - mi.Y) * ui.X) > tol) continue;
                grupo.Add(j);
                feitos[j] = true;
            }
            ResolverCadeia(grupo.Select(k => itens[k]).ToList());
        }
    }

    /// <summary>
    /// As descrições que saem da faixa vão além da última faixa da cadeia no lado delas (sem cruzar as linhas de chamada das vizinhas)
    /// e sobem até não encostarem nas outras da mesma linha de cota.
    /// </summary>
    private static void ResolverCadeia(List<(FaixaTemplate F, EntradaTextoFaixa E, double H)> cadeia)
    {
        var arr = cadeia.Select(c => TextoFaixaEmCota.Calcular(c.E)).ToList();
        double Ao((double X, double Y) p, ArranjoTextoFaixa a) => p.X * a.U.X + p.Y * a.U.Y;
        for (int k = 0; k < cadeia.Count; k++)
        {
            if (arr[k].Dentro) continue;
            var a = arr[k];
            var e = cadeia[k].E;
            // ponta da própria faixa e a ponta da cadeia, no lado da descrição (ao longo do sentido de leitura)
            double propria = a.Lado < 0 ? Math.Min(Ao(e.A, a), Ao(e.B, a)) : Math.Max(Ao(e.A, a), Ao(e.B, a));
            var pontas = cadeia.SelectMany(c => new[] { Ao(c.E.A, a), Ao(c.E.B, a) }).ToList();
            double fim = a.Lado < 0 ? pontas.Min() : pontas.Max();
            double avanco = Math.Max(e.Avanco, Math.Abs(fim - propria) / cadeia[k].H);
            if (avanco > e.Avanco + 1e-9) { e.Avanco = avanco; arr[k] = TextoFaixaEmCota.Calcular(e); }
            cadeia[k].F.AvancoChamada = Math.Round(e.Avanco, 4);
        }
        var ocupadas = new List<(double X0, double Y0, double X1, double Y1)>();
        for (int k = 0; k < cadeia.Count; k++) if (arr[k].Dentro) ocupadas.Add(arr[k].Caixa());
        // as de fora, da mais de fora para dentro (no lado delas): a da ponta da peça fica embaixo, as vizinhas sobem
        var fora = Enumerable.Range(0, cadeia.Count).Where(k => !arr[k].Dentro)
            .OrderBy(k => arr[k].Lado * (arr[k].Meio.X * arr[k].U.X + arr[k].Meio.Y * arr[k].U.Y) * -1).ToList();
        foreach (int k in fora)
        {
            var (f, e, h) = cadeia[k];
            var a = arr[k];
            while (e.Nivel < NivelMaximo && ocupadas.Any(o => Encosta(o, a.Caixa(), 0.2 * h)))
            {
                e.Nivel++;
                a = TextoFaixaEmCota.Calcular(e);
            }
            f.NivelChamada = e.Nivel;
            ocupadas.Add(a.Caixa());
        }
    }

    private static bool Encosta((double X0, double Y0, double X1, double Y1) a, (double X0, double Y0, double X1, double Y1) b, double folga) =>
        a.X0 < b.X1 + folga && b.X0 < a.X1 + folga && a.Y0 < b.Y1 + folga && b.Y0 < a.Y1 + folga;

    private static (double X, double Y) Meio(EntradaTextoFaixa e) => ((e.A.X + e.B.X) / 2, (e.A.Y + e.B.Y) / 2);

    /// <summary>A faixa tem cota (ortogonal, alinhada ou corte + cota).</summary>
    public static bool TemCota(TipoFaixa t) => t <= TipoFaixa.CorteCotaAlinhada;

    /// <summary>
    /// Lado pela posição na peça: entre os contornos que cobrem o meio da faixa no sentido da linha de cota, o maior (a peça, não um
    /// detalhe dela); faixa na metade do começo → <see cref="LadoChamadaFaixa.Esquerda"/>, senão <see cref="LadoChamadaFaixa.Direita"/>.
    /// Sem contorno: direita (como a faixa desenhada à mão).
    /// </summary>
    public static LadoChamadaFaixa LadoPelaPeca(ResultadoTemplate r, (double X, double Y) a, (double X, double Y) b)
    {
        var u = TextoFaixaEmCota.Sentido(a, b);
        double mu = (a.X + b.X) / 2 * u.X + (a.Y + b.Y) / 2 * u.Y, mn = (a.X + b.X) / 2 * -u.Y + (a.Y + b.Y) / 2 * u.X;
        double melhor = -1, dist = double.MaxValue, centro = double.NaN;
        foreach (var c in r.Contornos)
        {
            if (c.Vertices.Count < 2) continue;
            var pu = c.Vertices.Select(p => p.X * u.X + p.Y * u.Y).ToList();
            var pn = c.Vertices.Select(p => p.X * -u.Y + p.Y * u.X).ToList();
            double u0 = pu.Min(), u1 = pu.Max(), tol = 1e-6 * Math.Max(1, u1 - u0);
            if (mu < u0 - tol || mu > u1 + tol) continue;
            double ext = u1 - u0, d = mn < pn.Min() ? pn.Min() - mn : mn > pn.Max() ? mn - pn.Max() : 0;
            if (ext > melhor + 1e-6 || (Math.Abs(ext - melhor) <= 1e-6 && d < dist)) { melhor = ext; dist = d; centro = (u0 + u1) / 2; }
        }
        if (double.IsNaN(centro)) return LadoChamadaFaixa.Direita;
        return mu < centro - 1e-6 ? LadoChamadaFaixa.Esquerda : LadoChamadaFaixa.Direita;
    }

    /// <summary>Pontas da linha de cota da faixa do template (como o CAD desenha a cota: ortogonal pelo lado da posição, ou alinhada).</summary>
    public static ((double X, double Y) A, (double X, double Y) B) LinhaDeCota(FaixaTemplate f)
    {
        double ux, uy;
        if (f.Tipo == TipoFaixa.Ortogonal || f.Tipo == TipoFaixa.CorteCotaOrtogonal)
        {
            var (hz, _) = DesenhoSvg.OrientacaoOrtogonal(f);
            ux = hz ? 1 : 0; uy = hz ? 0 : 1;
        }
        else
        {
            var s = TextoFaixaEmCota.Sentido(f.P1, f.P2);
            ux = s.X; uy = s.Y;
        }
        double nx = -uy, ny = ux;
        double t1 = f.P1.X * ux + f.P1.Y * uy, t2 = f.P2.X * ux + f.P2.Y * uy, sPos = f.Posicao.X * nx + f.Posicao.Y * ny;
        return ((t1 * ux + sPos * nx, t1 * uy + sPos * ny), (t2 * ux + sPos * nx, t2 * uy + sPos * ny));
    }

    /// <summary>Dados da faixa como o CAD os grava ao desenhar o template (campos do texto, escala, repetições…).</summary>
    public static DadosFaixa Dados(FaixaTemplate f, double escala)
    {
        var d = new DadosFaixa
        {
            Tipo = f.Tipo, Espacamento = f.Espacamento > 0 ? f.Espacamento : 15, Escala = escala, Repeticoes = Math.Max(1, f.Repeticoes),
            MostrarDiametro = f.MostrarDiametro, MostrarComprimento = f.MostrarComprimento, Patamar = f.Patamar,
            Quebras = new List<int>(f.Quebras), TextoCentrado = f.TextoCentrado, AfastamentoFinal = Math.Max(0, f.AfastamentoFinal),
            LadoChamada = f.LadoChamada, NivelChamada = Math.Max(0, f.NivelChamada), AvancoChamada = Math.Max(0, f.AvancoChamada),
        };
        if (!f.MostrarEspacamento) d.EspacamentoNoTexto = false;
        return d;
    }

    /// <summary>Descrição estimada antes da numeração (N10), com as quebras fixas do template.</summary>
    private static string TextoEstimado(FaixaTemplate f, BarraTemplate b, double esc, ConfiguracaoArmadura cfg)
    {
        var dados = Dados(f, esc);
        if (f.Tipo != TipoFaixa.Indicacao) dados.Quantidade = DesenhoSvg.QuantidadeFaixa(f, cfg);
        var barra = new DadosArmadura
        {
            Numero = NumeroEstimado, Bitola = b.Bitola, Quantidade = Math.Max(1, b.Quantidade), Espacamento = b.Espacamento,
        };
        return QuebrasTexto.Aplicar(TextoFaixa.Formatar(dados, barra, cfg), dados.Quebras);
    }
}
