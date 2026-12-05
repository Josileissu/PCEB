using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Estribos;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using DEB.Core.Documentacao;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Etapa 3 da viga (2026-11-08): armadura do dente Gerber do catálogo (NBR 9062 7.4; padrão das pranchas 316-6208/6219):
/// estribos Gerber dentro do dente e suspensão junto da face do recorte (desenhados na elevação, com a indicação N), grampo,
/// costura e tirante fora da forma (linhas com a função, como as longitudinais), o tirante e a armadura inferior com a barra
/// transversal soldada na ponta ("VER DET. DE SOLDA"), o dente na seção de armadura e as formas dos estribos do dente.
/// </summary>
public sealed partial class TemplateVigaPreMoldada
{
    private static string Sufixo(bool esquerda) => esquerda ? "_E" : "_D";

    /// <summary>x (eixo) dos estribos Gerber dentro do dente, divididos por igual entre as faces (a cobrimento).</summary>
    public static List<double> PosicoesGerber(TipoDente t, double cobPontas, bool esquerda, double L)
    {
        double phi = t.EstGerberBitola / 10, a = cobPontas + phi / 2, z = t.Comprimento - cobPontas - phi / 2;
        int n = Math.Max(0, t.EstGerberQtd);
        var xs = n <= 0 || z < a ? new List<double>() : n == 1 ? new List<double> { (a + z) / 2 }
            : Enumerable.Range(0, n).Select(i => a + i * (z - a) / (n - 1)).ToList();
        return esquerda ? xs : xs.Select(x => L - x).ToList();
    }

    /// <summary>
    /// Trecho da suspensão a partir da face do recorte (cm): cobrimento + dvig/4, arredondado para baixo (cm inteiro) — pedido do
    /// usuário (18/11/2026, D36): a suspensão fica concentrada junto ao dente (NBR 9062 7.4.6.2, Fig. 23) e a cota do detalhe vai do
    /// dente até o fim desse trecho.
    /// </summary>
    public static double TrechoSuspensao(double cobPontas, double dvig) => dvig <= 0 ? 0 : Math.Floor(cobPontas + dvig / 4 + 1e-9);

    /// <summary>
    /// x (eixo) da suspensão. Com o trecho (D36): a primeira a cobrimento da face do recorte e as demais com o mesmo espaçamento
    /// até o primeiro estribo da alma, que fica no fim do trecho. Sem o trecho: a cada SuspEsp (regra antiga).
    /// </summary>
    public static List<double> PosicoesSuspensao(TipoDente t, double cobPontas, bool esquerda, double L, double trecho = 0)
    {
        double x0 = t.Comprimento + cobPontas + t.SuspBitola / 20;
        int n = Math.Max(0, t.SuspQtd);
        double e = trecho > 0 && n > 0 ? (trecho - cobPontas - t.SuspBitola / 20) / n : t.SuspEsp;
        var xs = Enumerable.Range(0, n).Select(i => x0 + i * e).ToList();
        return esquerda ? xs : xs.Select(x => L - x).ToList();
    }

    /// <summary>Altura do eixo do tirante acima do fundo do dente (cm): junto da face de baixo, sobre o apoio, dentro do estribo do
    /// dente (NBR 9062 7.3.3.11 e Figura 23, apontada pelo usuário em 25/11/2026).</summary>
    public static double AlturaTirante(TipoDente t, double cobF) =>
        cobF + (t.EstGerberQtd > 0 ? t.EstGerberBitola / 10 : 0) + t.TiranteBitola / 20;

    /// <summary>
    /// Altura (acima do fundo do dente, cm) de cada nível da costura: distribuídos por igual numa faixa de 2/3·d ACIMA do eixo do
    /// tirante (NBR 9062 7.3.6 e Figura 23), o último no topo da faixa; d = do topo do dente ao eixo do tirante.
    /// </summary>
    public static List<double> NiveisCostura(TipoDente t, double cobT, double cobF)
    {
        int q = Math.Max(0, t.CosturaQtd);
        if (q == 0 || t.CosturaBitola <= 0) return new List<double>();
        double tg = t.EstGerberQtd > 0 ? t.EstGerberBitola / 10 : 0;
        double yt = AlturaTirante(t, cobF), dd = t.Altura - yt;
        double topo = Math.Min(yt + 2.0 / 3.0 * dd, t.Altura - cobT - tg - t.CosturaBitola / 20);
        return Enumerable.Range(1, q).Select(k => yt + k * (topo - yt) / q).ToList();
    }

    /// <summary>Fim da região do dente e da suspensão, medido da ponta (cm).</summary>
    public static double FimSuspensao(ExtremidadeViga x) =>
        !x.TemDente ? 0 : x.CompDente + (x.Dente.SuspQtd <= 0 ? 0 : x.TrechoSuspensao > 0 ? x.TrechoSuspensao : x.Dente.SuspQtd * x.Dente.SuspEsp);

    /// <summary>
    /// Quanto a suspensão empurra o primeiro estribo da alma (somado a face do recorte + cobrimento + φ/2). Com o trecho (D36) o
    /// eixo do primeiro estribo da alma cai exatamente no fim do trecho, e a cota da suspensão fica igual ao trecho.
    /// </summary>
    public static double ExtensaoSuspensao(ExtremidadeViga x, double cobPontas, double phiEst)
    {
        if (!x.TemDente || x.Dente.SuspQtd <= 0) return 0;
        return x.TrechoSuspensao > 0 ? Math.Max(0, x.TrechoSuspensao - cobPontas - phiEst / 2) : x.Dente.SuspQtd * x.Dente.SuspEsp;
    }

    /// <summary>
    /// Estribos Gerber e suspensão na elevação das armaduras: as linhas dentro da forma e, como nas pranchas do escritório
    /// (pedido do usuário, 2026-11-11: "na região próxima ao dente é apresentada a armadura de suspensão, a armadura do dente e as
    /// faixas respectivas"), uma FAIXA COM COTA de cada um na linha <paramref name="yF"/> das faixas dos estribos: o dente (da ponta
    /// à face do recorte, "4 N4" em 25) e a suspensão (da face do recorte ao fim dela, "5 N10" em 20), encadeadas com a faixa dos
    /// estribos da alma. O texto da suspensão fica uma linha abaixo para não encavalar com o do dente.
    /// </summary>
    private static void DenteEmElevacao(Ctx c, ValoresTemplate v, ConfiguracaoArmadura cfg, double L, ExtremidadeViga x, bool esquerda,
        double yT, double yB, double yF)
    {
        if (!x.TemDente) return;
        var t = x.Dente;
        double hv = c.hV, cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cob = v.Numero("CobPontas");
        string suf = Sufixo(esquerda);
        double X(double d) => esquerda ? d : L - d;   // distância à ponta → x da elevação
        var g = PosicoesGerber(t, cob, esquerda, L);
        // com 2º estágio, até o topo da capa menos o cobrimento (D63, item 12); nervura estreita (D70, 03/12/2026): na peça
        double yTopoT = yT - cobT + CapaDosEstribos(v);
        foreach (var xx in g) c.Linha(xx, yT - t.Altura + cobF, xx, yTopoT, "ARM-BARRA-DETALHE");
        if (g.Count > 0)
        {
            // dente: a descrição quebra pela largura e, se não couber, sai para o lado da ponta da viga com linha de chamada (D63, item 14:
            // ArranjoFaixasTemplate decide o lado e sobe a da suspensão vizinha); o comprimento fica centrado na cota estreita
            var fg = FaixaContada("gerber" + suf, X(0), X(x.CompDente), yF, g.Count, yF + 0.8 * hv, c.escV, cfg);
            fg.TextoCentrado = true;
            c.R.Faixas.Add(fg);
        }
        var s = PosicoesSuspensao(t, cob, esquerda, L, x.TrechoSuspensao);
        foreach (var xx in s) c.Linha(xx, yB + cobF, xx, yTopoT, "ARM-BARRA-DETALHE");
        // barras horizontais do dente dentro da forma (pedido do usuário, 25/11/2026): tirante junto da face de baixo do dente, costura
        // em 2/3·d acima dele (NBR 9062 7.3.6, Fig. 23) e o grampo no fundo da viga, do canto do recorte para dentro (traspassa a inferior)
        double yFundoDente = yT - t.Altura;
        double yTir = yFundoDente + AlturaTirante(t, cobF);
        if (t.TiranteQtd > 0) c.Linha(X(cob), yTir, X(cob + t.TiranteComp), yTir, "ARM-BARRA-DETALHE");
        foreach (double hc0 in NiveisCostura(t, cobT, cobF))
            c.Linha(X(cob), yFundoDente + hc0, X(cob + t.CosturaPerna), yFundoDente + hc0, "ARM-BARRA-DETALHE");
        if (t.GrampoQtd > 0 && t.GrampoBitola > 0)
        {
            double yg = yB + cobF + v.Numero("EstBitola") / 10 + t.GrampoBitola / 20;
            c.Linha(X(x.CompDente + cob), yg, X(x.CompDente + cob + t.GrampoPerna), yg, "ARM-BARRA-DETALHE");
        }
        if (s.Count > 0)
        {
            // até onde começa a faixa dos estribos da alma (ZonasEstribos), para a cadeia de cotas não ter folga
            double fim = x.CompDente + ExtensaoSuspensao(x, cob, v.Numero("EstBitola") / 10) + cob + v.Numero("EstBitola") / 20;
            var fs = FaixaContada("suspensao" + suf, X(x.CompDente), X(fim), yF, s.Count, yF + 0.8 * hv, c.escV, cfg);
            fs.TextoCentrado = true;
            c.R.Faixas.Add(fs);
        }
    }

    /// <summary>Barra do estribo da nervura sobre o dente (D70): desce até o fundo do dente, mais curto que o do vão.</summary>
    public static string BarraNervuraDente(bool esquerda) => "estribonervdente" + Sufixo(esquerda);

    /// <summary>
    /// Estribo da nervura no trecho do dente (D70, decisão do engenheiro de 03/12/2026 sobre os estribos do dente: "Param no topo da capa"):
    /// com a nervura estreita, os estribos do dente e da suspensão (na largura da peça) fecham no topo da peça e quem sobe até o topo do 2º
    /// estágio é o estribo da nervura — um em cada posição do estribo do dente (do fundo do dente, a cobrimento, ao topo do 2º estágio:
    /// barra própria, <see cref="BarraNervuraDente"/>) e um em cada posição da suspensão (do fundo da peça: o mesmo do vão,
    /// <see cref="BarraEstriboNervura"/>). Na elevação, as linhas e as faixas contadas na linha <paramref name="yN"/> das faixas da nervura.
    /// </summary>
    private static void NervuraNoDente(Ctx c, ValoresTemplate v, ConfiguracaoArmadura cfg, double L, ExtremidadeViga x, bool esquerda,
        EstriboNervuraViga en, double yT, double yB, double yN)
    {
        if (!x.TemDente || en == null) return;
        var t = x.Dente;
        double hv = c.hV, cobF = v.Numero("CobFundo"), cob = v.Numero("CobPontas");
        double X(double dd) => esquerda ? dd : L - dd;
        var g = t.EstGerberQtd > 0 && t.EstGerberBitola > 0 ? PosicoesGerber(t, cob, esquerda, L) : new List<double>();
        foreach (var xx in g) c.Linha(xx, yT - t.Altura + cobF, xx, yB + en.Y1, "ARM-BARRA-DETALHE");
        if (g.Count > 0)
        {
            var fg = FaixaContada(BarraNervuraDente(esquerda), X(0), X(x.CompDente), yN, g.Count, yN + 0.8 * hv, c.escV, cfg);
            fg.TextoCentrado = true;
            c.R.Faixas.Add(fg);
        }
        var s = t.SuspQtd > 0 && t.SuspBitola > 0 ? PosicoesSuspensao(t, cob, esquerda, L, x.TrechoSuspensao) : new List<double>();
        foreach (var xx in s) c.Linha(xx, yB + en.Y0, xx, yB + en.Y1, "ARM-BARRA-DETALHE");
        if (s.Count > 0)
        {
            double fim = x.CompDente + ExtensaoSuspensao(x, cob, v.Numero("EstBitola") / 10) + cob + v.Numero("EstBitola") / 20;
            var fs = FaixaContada(BarraEstriboNervura, X(x.CompDente), X(fim), yN, s.Count, yN + 0.8 * hv, c.escV, cfg);
            fs.TextoCentrado = true;
            c.R.Faixas.Add(fs);
        }
    }

    /// <summary>
    /// Faixa com cota de <paramref name="n"/> barras exatamente entre xa e xb (estribos do dente, suspensão): o espaçamento é o que dá
    /// <paramref name="n"/> pela regra de faixas da configuração, e ele não aparece no texto ("4 N4", não "4 N4 c/6.7").
    /// </summary>
    public static FaixaTemplate FaixaContada(string barra, double xa, double xb, double y, int n, double yTexto, double esc, ConfiguracaoArmadura cfg)
    {
        double comp = Math.Abs(xb - xa), f0 = Math.Max(0, Math.Min(1, cfg.EspacamentoInicialFaixa));
        // Quantidade = piso(q) + 1 (ou teto(q) + 1) com q = comp/s − 2·f0 → q = n − 1; no modo Teto, q = n
        double k = cfg.ModoQuantidadeFaixa == ModoQuantidadeFaixa.Teto ? n : n - 1;
        double s = n <= 1 && k <= 0 ? comp : comp / (k + 2 * f0);
        double x1 = Math.Min(xa, xb), x2 = Math.Max(xa, xb);
        return new FaixaTemplate
        {
            Barra = barra, Tipo = TipoFaixa.Ortogonal, P1 = (x1, y), P2 = (x2, y), Posicao = ((x1 + x2) / 2, yTexto),
            Espacamento = Math.Max(0.1, s), MostrarEspacamento = false, Escala = esc,
        };
    }

    /// <summary>
    /// Uma barra do dente desenhada fora da forma, na ponta dela: descrição em cima, função embaixo. Barra reta: sem cota (o
    /// comprimento está na descrição) e os textos junto da linha. <paramref name="cotados"/> = só estes segmentos cotados (U do
    /// grampo e da costura: a largura e a perna de baixo; a perna de cima fica livre para a descrição).
    /// </summary>
    private static BarraTemplate BarraDoDente(Ctx c, string nome, double phi, string aco, int qtd, List<(double X, double Y)> pts,
        string pt, string en, double esc, int[] cotados = null, double? xTexto = null)
    {
        double hv = c.hV;
        bool reta = pts.Count == 2;
        var bt = new BarraTemplate { Nome = nome, Bitola = phi, Aco = aco, Quantidade = Math.Max(1, qtd), Escala = esc, SemCotas = reta };
        bt.Vertices.AddRange(pts);
        for (int i = 0; i + 1 < pts.Count; i++) bt.Formatos.Add(FormatoSegmento.Linha);
        if (cotados != null) foreach (int s in cotados) bt.Cotados.Add(s);
        double x0 = pts.Min(p => p.X), x1 = pts.Max(p => p.X), y0 = pts.Min(p => p.Y), y1 = pts.Max(p => p.Y);
        double xm = xTexto ?? (x0 + x1) / 2;
        bt.PosicaoDescricao = (xm, y1 + (reta || cotados != null ? DescReta : 2.6) * hv);
        c.R.Barras.Add(bt);
        c.Texto(string.Join(" / ", c.Linhas(pt, en)), xm, y0 - (reta ? FuncReta : cotados != null ? 3.0 : 3.4) * hv, 0.75 * hv, 1);
        return bt;
    }

    /// <summary>
    /// Barra transversal soldada na ponta: círculo, a barra curta na diagonal inclinada para fora da viga com a descrição em três
    /// linhas paralela a ela ("1 N9" / "ø16.0" / "C=14") e "VER DET." / "DE SOLDA" logo abaixo do círculo (padrão de 26/11/2026,
    /// inclinação corrigida em 30/11/2026).
    /// </summary>
    private static void BarraSoldada(Ctx c, string nome, double x, double y, double phi, string aco, double comp, bool esquerda, double esc)
    {
        double hv = c.hV, r = Math.Max(1.2, 0.6 * hv);
        c.R.Circulos.Add(new CirculoTemplate { X = x, Y = y, Raio = r, Layer = "ARM-BARRA-DETALHE" });
        double s = esquerda ? -1 : 1;
        // a barra curta na diagonal, inclinada para FORA da viga (pedido do usuário, 30/11/2026): o pé fica para fora da ponta e a
        // barra sobe em direção à viga, a partir do alto do círculo; a descrição corre paralela, por cima dela
        double ang = Math.PI / 4, dx = Math.Cos(ang) * comp, dy = Math.Sin(ang) * comp;   // a barra inteira (largura − 2 cob)
        var topo = (X: x + s * (r + 1), Y: y + r + 1 + dy);
        var pe = (X: x + s * (r + 1) + s * dx, Y: y + r + 1);
        double nx = s * Math.Sqrt(0.5), ny = Math.Sqrt(0.5);   // normal à barra, para cima e para fora
        var bt = new BarraTemplate
        {
            Nome = nome, Bitola = phi, Aco = aco, Quantidade = 1, Escala = esc,
            Vertices = { topo, pe },
            Formatos = { FormatoSegmento.Linha }, SemCotas = true, Quebras = { 2, 3 },
            PosicaoDescricao = ((topo.X + pe.X) / 2 + nx * 2.2 * hv, (topo.Y + pe.Y) / 2 + ny * 2.2 * hv),
            RotacaoDescricao = esquerda ? ang : -ang,
        };
        c.R.Barras.Add(bt);
        double yy = y - r - 0.9 * hv;
        foreach (var t in c.Linhas("VER DET.|DE SOLDA", "SEE WELDING|DET.").SelectMany(t => t.Split('|'))) { c.Texto(t, x, yy, 0.6 * hv, 1); yy -= 1.1 * hv; }
    }

    /// <summary>
    /// Barras do dente de cada ponta em linhas abaixo de <paramref name="y"/>. Ordem da vista (pedido do usuário, 30/11/2026): o
    /// grampo, que fica no fundo da viga, vem junto das inferiores (<paramref name="grampos"/> = true); o tirante (com a barra
    /// soldada) e a costura, no nível do dente, vêm depois (<paramref name="grampos"/> = false).
    /// </summary>
    private static double DenteBarras(Ctx c, ValoresTemplate v, double b, double L, ExtremidadeViga e, ExtremidadeViga d, double y, bool grampos)
    {
        double hv = c.hV, esc = c.escV, cob = v.Numero("CobPontas"), cobL = v.Numero("CobLateral");
        string aco = v["LongAco"];
        double w = b - 2 * cobL, passo = 9.5 * hv;
        // as barras das duas pontas dividem a linha só se não se cruzarem (viga curta: a da direita vai na linha de baixo)
        bool Cruzam(double alcanceE, double alcanceD) => cob + alcanceE + 8 * hv > L - cob - alcanceD;
        // tirante
        bool tE = !grampos && e.TemDente && e.Dente.TiranteQtd > 0, tD = !grampos && d.TemDente && d.Dente.TiranteQtd > 0;
        bool separa = tE && tD && Cruzam(e.Dente.TiranteComp, d.Dente.TiranteComp);
        if (tE || tD) y -= 2 * hv;   // o rótulo em diagonal da barra soldada sobe acima da linha
        // grampo logo abaixo das inferiores: a perna de cima (e a descrição dela) sobe w acima da linha; com a inferior soldada, o
        // "VER DET. / DE SOLDA" dela também desce até aqui
        if (grampos && new[] { e, d }.Any(x => x.TemDente && x.Dente.GrampoQtd > 0 && x.Dente.GrampoBitola > 0))
            y -= w + (v.SimNao("InfSoldada") ? 4 : 1.5) * hv;
        foreach (var (x, esq) in new[] { (e, true), (d, false) })
        {
            if (grampos || !x.TemDente || x.Dente.TiranteQtd <= 0) continue;
            var t = x.Dente;
            if (!esq && separa) y -= passo;
            double x0 = esq ? cob : L - cob, x1 = esq ? cob + t.TiranteComp : L - cob - t.TiranteComp;
            BarraDoDente(c, "tirante" + Sufixo(esq), t.TiranteBitola, aco, t.TiranteQtd, new List<(double, double)> { (x0, y), (x1, y) }, "TIRANTE", "TIE", esc,
                xTexto: esq ? Math.Max((x0 + x1) / 2, x0 + 9.5 * hv) : Math.Min((x0 + x1) / 2, x0 - 9.5 * hv));   // livre do rótulo da barra soldada
            BarraSoldada(c, "solda_tirante" + Sufixo(esq), x0, y, t.TiranteBitola, aco, w, esq, esc);
        }
        if (tE || tD) y -= 7.5 * hv + w;
        // grampo e costura: U horizontal (vistos de cima) com as pernas entrando na viga; a descrição acima da perna de cima, a
        // largura cotada ao lado, a perna de baixo cotada e a função embaixo
        foreach (var (rotPt, rotEn, nome, sel) in new (string, string, string, Func<TipoDente, (double Phi, int Q, double Perna)>)[]
                 {
                     ("GRAMPO", "HAIRPIN", "grampo", t => (t.GrampoBitola, t.GrampoQtd, t.GrampoPerna)),
                     ("COSTURA", "STITCH", "costura", t => (t.CosturaBitola, t.CosturaQtd, t.CosturaPerna)),
                 })
        {
            if ((nome == "grampo") != grampos) continue;
            bool linha = false;
            double Alc(ExtremidadeViga x) => sel(x.Dente).Perna + (nome == "grampo" ? x.CompDente : 0);
            bool sepU = e.TemDente && d.TemDente && Cruzam(Alc(e), Alc(d));
            foreach (var (x, esq) in new[] { (e, true), (d, false) })
            {
                if (!x.TemDente) continue;
                var (phi, q, perna) = sel(x.Dente);
                if (q <= 0 || phi <= 0) continue;
                if (!esq && sepU && linha) y -= passo + w;
                linha = true;
                double ini = nome == "grampo" ? x.CompDente + cob : cob;   // grampo: do canto do recorte para dentro (D51)
                double xb = esq ? ini : L - ini, s = esq ? 1 : -1;
                var pts = new List<(double X, double Y)> { (xb + s * perna, y + w), (xb, y + w), (xb, y), (xb + s * perna, y) };
                BarraDoDente(c, nome + Sufixo(esq), phi, aco, q, pts, rotPt, rotEn, esc, new[] { 1, 2 });
            }
            if (linha) y -= passo + w;
        }
        return y;
    }

    /// <summary>O dente na SEÇÃO X-X - ARMADURA: estribo Gerber, tirante junto da face de baixo e as costuras em 2/3·d acima dele (as
    /// pernas, nos lados; NBR 9062 Fig. 23). O grampo fica no fundo da viga, depois do recorte (D51): não aparece na seção do dente.</summary>
    private static void DenteNaSecao(Ctx c, ValoresTemplate v, TipoDente t, bool esquerda, double b, double sx0, double sy0, double sy1, bool abaAEsquerda = false)
    {
        double hc = c.hC, cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobL = v.Numero("CobLateral");
        string suf = Sufixo(esquerda);
        double tg = t.EstGerberBitola / 10;
        var niv = NiveisCostura(t, cobT, cobF);
        bool temCostura = niv.Count > 0 && t.CosturaBitola > 0;
        bool costuraEsq = temCostura && !abaAEsquerda;   // com os rótulos da aba à esquerda, a costura fica à direita, como antes
        // costura indicada pelas pernas da ESQUERDA, rótulo à esquerda: à direita o leque dela cortava as chamadas horizontais da
        // pele (D51-RA, 05/12/2026); o Gerber, do mesmo lado, aponta acima da costura mais alta, com o rótulo acima do dela
        double yMeio = sy0 + (sy1 - sy0) / 2;
        double yGerber = costuraEsq ? sy0 + niv.Max() + Math.Max(1.2 * hc, (sy1 - sy0 - niv.Max()) / 2) : yMeio;
        if (yGerber > sy1 - cobT) yGerber = (sy0 + niv.Max() + sy1) / 2;
        double yRotCostura = costuraEsq ? Math.Min(sy0 + niv.Average(), yGerber - 2.4 * hc) : yMeio;
        if (t.EstGerberQtd > 0)
        {
            // pela face (a cobrimento do concreto), não pelo eixo (pedido do engenheiro, 27/11/2026)
            c.Retangulo(sx0 + cobL, sy0 + cobF, sx0 + b - cobL, sy1 + CapaDosEstribos(v) - cobT, "ARM-BARRA-DETALHE");   // sobe na capa (D63, item 12)
            c.R.Faixas.Add(new FaixaTemplate { Barra = "gerber" + suf, Tipo = TipoFaixa.Indicacao, Referencias = { (sx0 + cobL, yGerber) },
                Posicao = (sx0 - 5 * hc, costuraEsq ? Math.Max(yGerber, yRotCostura + 2.4 * hc) : yGerber), Escala = c.escC });
        }
        double xl = sx0 + cobL + tg, xr = sx0 + b - cobL - tg;
        var pts = new List<(double X, double Y)>();
        // refs: os pontos que a indicação aponta (null = todos)
        void Pontos(string nome, double phi, IEnumerable<(double X, double Y)> ps, (double X, double Y) pos, Func<(double X, double Y), bool> refs = null)
        {
            var l = ps.ToList();
            if (l.Count == 0 || phi <= 0) return;
            foreach (var (px, py) in l) c.R.Circulos.Add(new CirculoTemplate { X = px, Y = py, Raio = phi / 20, Layer = "ARM-BARRA-SECAO" });
            c.R.Faixas.Add(new FaixaTemplate { Barra = nome + suf, Tipo = TipoFaixa.Indicacao, Referencias = refs == null ? l : l.Where(refs).ToList(), Posicao = pos, Escala = c.escC });
        }
        // tirante: uma camada junto da face de baixo do dente (sobre o apoio), dentro do estribo Gerber
        double yTir = sy0 + AlturaTirante(t, cobF);
        int nt = Math.Max(0, t.TiranteQtd);
        Pontos("tirante", t.TiranteBitola, Enumerable.Range(0, nt).Select(i => (nt == 1 ? (xl + xr) / 2 : xl + t.TiranteBitola / 20 + i * (xr - xl - t.TiranteBitola / 10) / (nt - 1), yTir)),
            (sx0 + b / 2, sy0 - 3 * hc));
        // grampos na metade de cima, costuras na de baixo (as duas pernas de cada U)
        double ya = sy0 + cobF + tg, ym = sy0 + (sy1 - sy0) / 2, yb = yTir - t.TiranteBitola / 20 - 1.5;
        // as duas pernas de cada U em ponto (pedido do engenheiro, 27/11/2026: antes só a da direita); a indicação aponta as da
        // esquerda, do lado oposto ao da pele
        Pontos("costura", t.CosturaBitola, niv.SelectMany(yc => new[] { (xl + t.CosturaBitola / 20, sy0 + yc), (xr - t.CosturaBitola / 20, sy0 + yc) }),
            // com a aba à esquerda: à direita, como a pele — chamada horizontal até a perna de cima, sem leque sobre as da pele
            costuraEsq ? (sx0 - 5 * hc, yRotCostura) : (sx0 + b + 4 * hc, sy0 + (niv.Count > 0 ? niv.Max() : (sy1 - sy0) / 2)),
            p => costuraEsq ? p.X < sx0 + b / 2 : p.X > sx0 + b / 2 && niv.Count > 0 && Math.Abs(p.Y - sy0 - niv.Max()) < 1e-6);
    }

    /// <summary>Formas dos estribos do dente (Gerber e suspensão) para a coluna das formas, com a descrição embaixo.</summary>
    private static List<BarraTemplate> FormasDente(ValoresTemplate v, ConfiguracaoArmadura cfg, double b, double h, ExtremidadeViga x, bool esquerda)
    {
        var r = new List<BarraTemplate>();
        if (!x.TemDente) return r;
        var t = x.Dente;
        double cobL = v.Numero("CobLateral"), cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), w = b - 2 * cobL;
        string aco = v["EstAco"];
        BarraTemplate Fechado(string nome, double phi, double hh, int q)
        {
            var f = GeradorEstribo.FechadoPadrao(new List<(double X, double Y)> { (0, 0), (w, 0), (w, hh), (0, hh) }, phi, aco, cfg.Dobramento);
            var bt = new BarraTemplate { Nome = nome, Bitola = phi, Aco = aco, Estribo = true, Quantidade = Math.Max(1, q) };
            bt.Vertices.AddRange(f.Vertices.Select(p => (p.X, p.Y)));
            bt.Formatos.AddRange(f.Formatos);
            foreach (var s in f.Sobrepostos) bt.Sobrepostos.Add(s);
            foreach (var s in f.Cotados) bt.Cotados.Add(s);
            return bt;
        }
        // 2º estágio (D63, item 12): os dois sobem até o topo da capa menos o cobrimento (nervura estreita, D70: ficam na peça)
        double capa = CapaDosEstribos(v);
        if (t.EstGerberQtd > 0 && t.EstGerberBitola > 0) r.Add(Fechado("gerber" + Sufixo(esquerda), t.EstGerberBitola, t.Altura + capa - cobF - cobT, t.EstGerberQtd));
        if (t.SuspQtd > 0 && t.SuspBitola > 0) r.Add(Fechado("suspensao" + Sufixo(esquerda), t.SuspBitola, TopoTransversal(v, h) - cobF, t.SuspQtd));
        // estribo da nervura sobre o dente (D70, 03/12/2026): do fundo do dente ao topo do 2º estágio, na largura dele (um por estribo do dente)
        if (t.EstGerberQtd > 0 && t.EstGerberBitola > 0 && EstriboNervura(v) is { } en)
        {
            var f = GeradorEstribo.FechadoPadrao(new List<(double X, double Y)> { (0, 0), (en.Largura, 0), (en.Largura, en.Y1 - (h - t.Altura) - cobF),
                (0, en.Y1 - (h - t.Altura) - cobF) }, en.Bitola, en.Aco, cfg.Dobramento);
            var bt = new BarraTemplate { Nome = BarraNervuraDente(esquerda), Bitola = en.Bitola, Aco = en.Aco, Estribo = true, Quantidade = Math.Max(1, t.EstGerberQtd) };
            bt.Vertices.AddRange(f.Vertices.Select(p => (p.X, p.Y)));
            bt.Formatos.AddRange(f.Formatos);
            foreach (var s in f.Sobrepostos) bt.Sobrepostos.Add(s);
            foreach (var s in f.Cotados) bt.Cotados.Add(s);
            r.Add(bt);
        }
        return r;
    }
}
