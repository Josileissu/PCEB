using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;
using DEB.Core.Geometria.Secao;
using DEB.Core.Motor;
using DEB.Core.Pecas;

namespace DEB.Core.Elementos.Viga.PreMoldada.Secoes;

/// <summary>
/// Família da seção da viga pré-moldada (D57): escolhe o padrão de armadura (<see cref="PadroesArmaduraSecao"/>). Retangular, T, T
/// invertido e L são as formas do template (alma + aba); "com aba" é a aba em posição livre; I (com mísulas), calha U e terça T são
/// geradores com parâmetros; poligonal = vértices digitados que não casam com nenhuma (calcula, sem padrão de estribo: aviso).
/// </summary>
public enum FamiliaSecaoViga { Retangular, T, TInvertido, L, ComAba, I, U, TercaT, Trapezoidal, Poligonal }

/// <summary>Parâmetro de um gerador de seção (cm).</summary>
public sealed class ParametroSecaoViga
{
    public ParametroSecaoViga(string nome, string rotulo, double padrao) { Nome = nome; Rotulo = rotulo; Padrao = padrao; }
    public string Nome { get; }
    public string Rotulo { get; }
    public double Padrao { get; }
}

/// <summary>
/// Seção transversal da viga pré-moldada como POLÍGONO (D57): toda seção — retangular, T, L, I, calha U, terça T, com aba ou ressalto,
/// poligonal digitada — é um contorno (cm; y na horizontal, z a partir do fundo), e as propriedades geométricas saem da integração no
/// contorno (<see cref="SecaoPoligonal"/>, fonte única). A família diz qual padrão de armadura vale. Imutável.
/// </summary>
public sealed class SecaoViga
{
    private readonly Dictionary<string, double> _par;

    private SecaoViga(FamiliaSecaoViga familia, IEnumerable<(double Y, double Z)> contorno, Dictionary<string, double> par, string descricao)
    {
        Familia = familia;
        var c = DeslocamentoPoligono.Limpar(contorno);
        if (DeslocamentoPoligono.AreaComSinal(c) < 0) c.Reverse();   // sempre anti-horário
        double z0 = c.Count > 0 ? c.Min(p => p.Z) : 0;
        Contorno = new SecaoPoligonal { Contorno = c.Select(p => (p.Y, p.Z - z0)).ToList() };
        _par = par ?? new Dictionary<string, double>();
        Descricao = descricao;
    }

    public FamiliaSecaoViga Familia { get; }
    /// <summary>Contorno anti-horário com o fundo em z = 0 (o y é o do gerador: a alma do template fica de 0 a b).</summary>
    public SecaoPoligonal Contorno { get; }
    public IReadOnlyDictionary<string, double> Parametros => _par;
    public string Descricao { get; }
    public double Parametro(string nome, double padrao = 0) => _par.TryGetValue(nome, out var x) ? x : padrao;

    // ---- propriedades: todas do contorno
    public double Area => Contorno.Area;
    public (double Y, double Z) CG => Contorno.CG;
    /// <summary>Inércia em torno do eixo horizontal pelo CG (flexão vertical), cm⁴.</summary>
    public double Inercia => Contorno.Iy;
    public double Iz => Contorno.Iz;
    public double Iyz => Contorno.Iyz;
    public double Perimetro => Contorno.Perimetro;
    public double H => Contorno.H;
    public double B => Contorno.B;
    public double YMin => Contorno.YMin;
    public double YMax => Contorno.YMax;
    /// <summary>Perfil de larguras b(z) (o mesmo da protensão).</summary>
    public PerfilLarguras Perfil => PerfilLarguras.DePoligono(Contorno.Contorno);
    /// <summary>Largura da alma: o parâmetro bw do gerador; nas outras, a menor largura do polígono.</summary>
    public double LarguraAlma => _par.TryGetValue("bw", out var bw) ? bw : _par.TryGetValue("b", out var b) && Familia == FamiliaSecaoViga.Retangular ? b : Math.Max(1, Perfil.BwMin);
    /// <summary>Retângulo exato (o caso particular: o cálculo usa as fórmulas fechadas de antes).</summary>
    public bool Retangular => Contorno.Contorno.Count == 4 && Contorno.Faixas()?.Count == 1;
    /// <summary>Eixos principais inclinados (produto de inércia não nulo): seção assimétrica (L, aba de um lado).</summary>
    public bool Assimetrica => Math.Abs(Iyz) > 1e-6 * Math.Max(1, Math.Sqrt(Math.Abs(Inercia * Iz)));
    /// <summary>
    /// Centro de torção (cisalhamento) pelo polígono (D57, decisão do engenheiro de 27/11/2026), pela teoria das barras de paredes delgadas
    /// aplicada às partes da família: seções simétricas em relação ao eixo vertical (retangular, trapezoidal, T, T invertido, I, terça) —
    /// no eixo de simetria; L e com aba — no cruzamento das linhas médias da alma e da aba; calha U — na média das paredes ponderada pela
    /// rigidez à flexão delas (t·h³). null na poligonal sem família (sem centro definido).
    /// </summary>
    public (double Y, double Z)? CentroTorcao
    {
        get
        {
            double yc = (YMin + YMax) / 2;
            switch (Familia)
            {
                case FamiliaSecaoViga.Retangular: case FamiliaSecaoViga.Trapezoidal: case FamiliaSecaoViga.TercaT:
                    return (yc, CG.Z);
                case FamiliaSecaoViga.I:
                {
                    // mesas: as inércias laterais (t·b³) puxam o centro para a mais rígida
                    double bs = Parametro("bs"), hs = Parametro("hs") + Parametro("ms") / 2, bi = Parametro("bi"), hi = Parametro("hi") + Parametro("mi") / 2;
                    double i1 = hs * bs * bs * bs, i2 = hi * bi * bi * bi, z1 = H - hs / 2, z2 = hi / 2;
                    return (yc, i1 + i2 > 0 ? (i1 * z1 + i2 * z2) / (i1 + i2) : CG.Z);
                }
                case FamiliaSecaoViga.T: case FamiliaSecaoViga.TInvertido: case FamiliaSecaoViga.L: case FamiliaSecaoViga.ComAba:
                {
                    var (alma, aba) = PadroesArmaduraSecao.PartesComAba(this);
                    if (alma == null) return null;
                    return ((alma.Value.Y0 + alma.Value.Y1) / 2, (aba.Value.Z0 + aba.Value.Z1) / 2);
                }
                case FamiliaSecaoViga.U:
                {
                    double b = Parametro("b", B), hf = Parametro("hf"), t = (Parametro("tTopo") + Parametro("tBase")) / 2;
                    double hE = Parametro("hE", H) - hf, hD = Parametro("hD", H) - hf;
                    double iE = t * hE * hE * hE, iD = t * hD * hD * hD, yE = YMin + t / 2, yD = YMin + b - t / 2;
                    return ((iE * yE + iD * yD) / (iE + iD), hf / 2);
                }
                default: return null;
            }
        }
    }

    /// <summary>Largura na altura z (soma dos trechos cheios).</summary>
    public double Largura(double z) => Perfil.Largura(z);

    public override string ToString() => Descricao;

    // ======================== geradores ========================

    private static Dictionary<string, double> D(params (string, double)[] p) => p.ToDictionary(q => q.Item1, q => q.Item2);
    private static string N(double x) => Fmt.Virgula(x, "0.#");

    public static SecaoViga Retangulo(double b, double h) =>
        new SecaoViga(FamiliaSecaoViga.Retangular, SecaoPoligonal.Retangulo(b, h).Contorno, D(("b", b), ("h", h)), $"retangular {N(b)} × {N(h)}");

    /// <summary>T simétrico (mesa em cima): alma bw, altura h, mesa bf × hf.</summary>
    public static SecaoViga T(double bw, double h, double bf, double hf)
    {
        Validar(bw > 0 && h > 0 && bf > bw && hf > 0 && hf < h, "T: bw > 0, bf > bw e 0 < hf < h.");
        double a = (bf - bw) / 2;
        var c = SecaoTransversal.T(bw, h, hf, a, a).Contorno().Contorno;
        return new SecaoViga(FamiliaSecaoViga.T, c, D(("bw", bw), ("h", h), ("bf", bf), ("hf", hf)), $"T: alma {N(bw)}, mesa {N(bf)} × {N(hf)}, h = {N(h)}");
    }

    /// <summary>
    /// I com mísulas (D57; a "I" da imagem do padrão): mesa superior bs com a ponta de altura hs e a mísula de altura ms até a alma; mesa
    /// inferior bi com hi e mi; alma bw. Mísulas 0 = mesas retangulares (a I da D28).
    /// </summary>
    public static SecaoViga I(double bw, double h, double bs, double hs, double ms, double bi, double hi, double mi)
    {
        Validar(bw > 0 && h > 0 && bs > bw && bi > bw && hs > 0 && hi > 0 && ms >= 0 && mi >= 0 && hs + ms + hi + mi < h,
            "I: bw > 0, mesas mais largas que a alma e hs + ms + hi + mi < h.");
        double b = Math.Max(bs, bi), c = b / 2, w = bw / 2;
        var p = new List<(double, double)>
        {
            (c - bi / 2, 0), (c + bi / 2, 0), (c + bi / 2, hi), (c + w, hi + mi), (c + w, h - hs - ms), (c + bs / 2, h - hs), (c + bs / 2, h),
            (c - bs / 2, h), (c - bs / 2, h - hs), (c - w, h - hs - ms), (c - w, hi + mi), (c - bi / 2, hi),
        };
        return new SecaoViga(FamiliaSecaoViga.I, p, D(("bw", bw), ("h", h), ("bs", bs), ("hs", hs), ("ms", ms), ("bi", bi), ("hi", hi), ("mi", mi)),
            $"I: alma {N(bw)}, mesa superior {N(bs)} × {N(hs)}" + (ms > 0 ? $" + mísula {N(ms)}" : "") + $", inferior {N(bi)} × {N(hi)}" + (mi > 0 ? $" + mísula {N(mi)}" : "") + $", h = {N(h)}");
    }

    /// <summary>
    /// Calha U (D57; a calha protendida da imagem do padrão): largura externa b, paredes de alturas hE (esquerda) e hD (direita), fundo de
    /// espessura hf, paredes com espessura tTopo no topo e tBase junto do fundo (face interna inclinada; faces externas a prumo).
    /// </summary>
    public static SecaoViga U(double b, double hE, double hD, double hf, double tTopo, double tBase)
    {
        tBase = Math.Max(tBase, tTopo);
        Validar(b > 0 && hE > hf && hD > hf && hf > 0 && tTopo > 0 && 2 * tBase < b, "Calha U: paredes mais altas que o fundo e 2·tBase < b.");
        var p = new List<(double, double)>
        {
            (0, 0), (b, 0), (b, hD), (b - tTopo, hD), (b - tBase, hf), (tBase, hf), (tTopo, hE), (0, hE),
        };
        return new SecaoViga(FamiliaSecaoViga.U, p, D(("b", b), ("hE", hE), ("hD", hD), ("hf", hf), ("tTopo", tTopo), ("tBase", tBase)),
            $"calha U {N(b)} × {N(Math.Max(hE, hD))}: paredes {N(hE)} e {N(hD)}, fundo {N(hf)}, espessura {N(tTopo)}–{N(tBase)}");
    }

    /// <summary>
    /// Terça T (D57; a terça protendida da imagem do padrão), seção do VÃO: mesa bf com altura hf junto da alma e hfp na ponta, alma que
    /// afina de bwTopo (sob a mesa) a bwBase (no pé), altura h. A seção das pontas (cheia, trapezoidal) é <see cref="TercaTEm"/>.
    /// </summary>
    public static SecaoViga TercaT(double bf, double h, double hf, double hfp, double bwTopo, double bwBase) =>
        TercaTMorfo(bf, h, hf, hfp, bwTopo, bwBase, bf, 0);

    /// <summary>
    /// Terça T na posição x (cm da ponta esquerda) de uma peça de comprimento L: nas pontas, seção cheia trapezoidal (bf no topo, biP no
    /// fundo) no comprimento cP; depois uma transição linear de comprimento tP até a seção do vão (cortes AA, BB e CC do padrão).
    /// </summary>
    public static SecaoViga TercaTEm(IReadOnlyDictionary<string, double> p, double x, double L)
    {
        double Get(string k, double d) => p != null && p.TryGetValue(k, out var v) ? v : d;
        double bf = Get("bf", 21), h = Get("h", 30), hf = Get("hf", 5), hfp = Get("hfp", 3.5), bt = Get("bwTopo", 7), bb = Get("bwBase", 5);
        double biP = Get("biP", 18), cP = Get("cP", 0), tP = Get("tP", 0);
        double dx = Math.Min(Math.Max(0, x), Math.Max(0, L - x));
        double s = cP <= 0 && tP <= 0 ? 0 : dx <= cP ? 1 : tP > 0 && dx < cP + tP ? 1 - (dx - cP) / tP : 0;
        return TercaTMorfo(bf, h, hf, hfp, bt, bb, biP, s);
    }

    /// <summary>
    /// Onde a seção da terça T muda de trecho numa peça de comprimento L (cm): fim da ponta cheia (cP) e fim da transição (cP + tP), nas
    /// duas pontas. São os nós da análise e as divisas das seções do modelo.
    /// </summary>
    public static List<double> CortesTercaT(IReadOnlyDictionary<string, double> p, double L)
    {
        double Get(string k) => p != null && p.TryGetValue(k, out var v) ? v : ParametrosGerador("terca").First(q => q.Nome == k).Padrao;
        double cP = Get("cP"), tP = Get("tP");
        return new[] { cP, cP + tP, L - cP - tP, L - cP }.Where(x => x > 1e-6 && x < L - 1e-6).Distinct().OrderBy(x => x).ToList();
    }

    /// <summary>Terça T com o enchimento s (0 = vão, 1 = ponta cheia) pelos parâmetros (os ausentes = padrão).</summary>
    public static SecaoViga TercaTComEnchimento(IReadOnlyDictionary<string, double> p, double s)
    {
        double Get(string k) => p != null && p.TryGetValue(k, out var v) ? v : ParametrosGerador("terca").First(q => q.Nome == k).Padrao;
        return TercaTMorfo(Get("bf"), Get("h"), Get("hf"), Get("hfp"), Get("bwTopo"), Get("bwBase"), Get("biP"), Math.Max(0, Math.Min(1, s)));
    }

    /// <summary>Terça T com o "enchimento" s (0 = seção do vão, 1 = trapézio cheio da ponta): os 8 vértices andam em linha reta.</summary>
    private static SecaoViga TercaTMorfo(double bf, double h, double hf, double hfp, double bwTopo, double bwBase, double biP, double s)
    {
        Validar(bf > bwTopo && bwTopo >= bwBase && bwBase > 0 && hf > 0 && hf < h && hfp > 0 && hfp <= hf && biP > 0 && biP <= bf,
            "Terça T: bf > bwTopo ≥ bwBase > 0, 0 < hfp ≤ hf < h e 0 < biP ≤ bf.");
        double c = bf / 2;
        // vão (s = 0)
        var v = new[]
        {
            (c - bwBase / 2, 0.0), (c + bwBase / 2, 0.0), (c + bwTopo / 2, h - hf), (bf, h - hfp), (bf, h), (0.0, h), (0.0, h - hfp), (c - bwTopo / 2, h - hf),
        };
        // ponta (s = 1): os mesmos 8 vértices sobre o trapézio bf (topo) × biP (fundo)
        double YLado(double z, bool dir) { double w = biP + (bf - biP) * z / h; return dir ? c + w / 2 : c - w / 2; }
        var t = new[]
        {
            (c - biP / 2, 0.0), (c + biP / 2, 0.0), (YLado(h - hf, true), h - hf), (YLado(h - hfp, true), h - hfp), (bf, h), (0.0, h),
            (YLado(h - hfp, false), h - hfp), (YLado(h - hf, false), h - hf),
        };
        var p = v.Zip(t, (a, b) => (a.Item1 + s * (b.Item1 - a.Item1), a.Item2 + s * (b.Item2 - a.Item2))).ToList();
        string desc = s >= 1 - 1e-9 ? $"terça T (ponta cheia {N(bf)}/{N(biP)} × {N(h)})" : s > 1e-9 ? $"terça T (transição, {Fmt.Virgula(s * 100, "0")} % cheia)"
            : $"terça T: mesa {N(bf)} × {N(hfp)}–{N(hf)}, alma {N(bwTopo)}–{N(bwBase)}, h = {N(h)}";
        return new SecaoViga(FamiliaSecaoViga.TercaT, p,
            D(("bf", bf), ("h", h), ("hf", hf), ("hfp", hfp), ("bwTopo", bwTopo), ("bwBase", bwBase), ("biP", biP), ("enchimento", s)), desc);
    }

    /// <summary>Polígono digitado: reconhece a família (retangular, T, T invertido, L, I, U, trapezoidal) ou fica poligonal.</summary>
    public static SecaoViga Digitada(IEnumerable<(double Y, double Z)> pontos)
    {
        var c = DeslocamentoPoligono.Limpar(pontos);
        if (c.Count < 3 || Math.Abs(DeslocamentoPoligono.AreaComSinal(c)) < 1e-6) throw new ArgumentException("Seção poligonal: informe pelo menos 3 vértices que formem uma área.");
        var (fam, par, desc) = Reconhecer(new SecaoPoligonal { Contorno = c });
        return new SecaoViga(fam, c, par, desc);
    }

    /// <summary>
    /// Seção do template em x (forma do template: alma b × h + aba; no dente, a altura do dente): a mesma de <see cref="AnaliseViga.ContornoSecao"/>.
    /// A família vem da forma da janela (ret, T, Ti, L, aba); sem forma, da aba lida.
    /// </summary>
    public static SecaoViga DoTemplate(double x, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d, AbaViga aba, string forma = null)
    {
        var c = AnaliseViga.ContornoSecao(x, b, h, L, e, d, aba);
        bool noDente = e.TemDente && x < e.CompDente - 1e-6 || d.TemDente && x > L - d.CompDente + 1e-6;
        bool comAba = c.Count > 4;
        FamiliaSecaoViga fam = !comAba ? FamiliaSecaoViga.Retangular : forma switch
        {
            "T" => FamiliaSecaoViga.T, "Ti" => FamiliaSecaoViga.TInvertido, "L" => FamiliaSecaoViga.L,
            _ => aba.Lados == 1 && aba.Base <= 1e-6 && !aba.Inclinada ? FamiliaSecaoViga.L
               : aba.Lados == 2 && aba.Base <= 1e-6 && !aba.Inclinada ? FamiliaSecaoViga.TInvertido
               : aba.Lados == 2 && Math.Abs(aba.Base + aba.Altura - h) < 1e-6 && !aba.Inclinada ? FamiliaSecaoViga.T : FamiliaSecaoViga.ComAba,
        };
        double hx = c.Max(p => p.Item2) - c.Min(p => p.Item2);
        var par = D(("bw", b), ("h", hx));
        if (comAba) { par["aba"] = aba.Largura; par["abaAltura"] = aba.Altura; par["abaBase"] = aba.Base; par["abaLados"] = aba.Lados; par["abaEsquerda"] = aba.Esquerda ? 1 : 0; }
        string desc = !comAba ? $"retangular {N(b)} × {N(hx)}" + (noDente ? " (dente)" : "")
            : $"{(fam == FamiliaSecaoViga.ComAba ? "com aba" : fam == FamiliaSecaoViga.TInvertido ? "T invertido" : fam.ToString())}: alma {N(b)} × {N(hx)}, aba {N(aba.Largura)} × {N(aba.Altura)}" +
              (aba.Lados == 2 ? " (dois lados)" : "");
        return new SecaoViga(fam, c, par, desc);
    }

    /// <summary>Seção de um gerador pelo id da forma da janela ("I", "U", "terca") e os parâmetros (os ausentes = padrão).</summary>
    public static SecaoViga DoGerador(string forma, IReadOnlyDictionary<string, double> p, double? x = null, double L = 0)
    {
        double G(string k) => p != null && p.TryGetValue(k, out var v) ? v : ParametrosGerador(forma).First(q => q.Nome == k).Padrao;
        switch (forma)
        {
            case "I": return I(G("bw"), G("h"), G("bs"), G("hs"), G("ms"), G("bi"), G("hi"), G("mi"));
            case "U": return U(G("b"), G("hE"), G("hD"), G("hf"), G("tTopo"), G("tBase"));
            case "terca":
            {
                var tudo = ParametrosGerador("terca").ToDictionary(q => q.Nome, q => G(q.Nome));
                return x.HasValue ? TercaTEm(tudo, x.Value, L) : TercaT(tudo["bf"], tudo["h"], tudo["hf"], tudo["hfp"], tudo["bwTopo"], tudo["bwBase"]);
            }
            default: throw new ArgumentException($"Forma \"{forma}\" não é um gerador de seção.");
        }
    }

    /// <summary>Parâmetros de cada gerador, com os padrões (as dimensões das imagens do padrão do escritório, arredondadas).</summary>
    public static IReadOnlyList<ParametroSecaoViga> ParametrosGerador(string forma) => forma switch
    {
        "I" => new[]
        {
            new ParametroSecaoViga("bw", "alma: largura", 12), new ParametroSecaoViga("h", "altura total", 140),
            new ParametroSecaoViga("bs", "mesa superior: largura", 40), new ParametroSecaoViga("hs", "mesa superior: altura na ponta", 12),
            new ParametroSecaoViga("ms", "mesa superior: mísula", 8), new ParametroSecaoViga("bi", "mesa inferior: largura", 40),
            new ParametroSecaoViga("hi", "mesa inferior: altura na ponta", 18), new ParametroSecaoViga("mi", "mesa inferior: mísula", 8),
        },
        "U" => new[]
        {
            new ParametroSecaoViga("b", "largura externa", 40), new ParametroSecaoViga("hE", "parede esquerda: altura", 57),
            new ParametroSecaoViga("hD", "parede direita: altura", 40), new ParametroSecaoViga("hf", "fundo: espessura", 10),
            new ParametroSecaoViga("tTopo", "parede: espessura no topo", 5), new ParametroSecaoViga("tBase", "parede: espessura no fundo", 8),
        },
        "terca" => new[]
        {
            new ParametroSecaoViga("bf", "mesa: largura", 21), new ParametroSecaoViga("h", "altura total", 30),
            new ParametroSecaoViga("hf", "mesa: altura junto da alma", 6), new ParametroSecaoViga("hfp", "mesa: altura na ponta", 3.5),
            new ParametroSecaoViga("bwTopo", "alma: largura sob a mesa", 7), new ParametroSecaoViga("bwBase", "alma: largura no pé", 5),
            new ParametroSecaoViga("biP", "ponta cheia: largura no fundo", 18), new ParametroSecaoViga("cP", "ponta cheia: comprimento", 20),
            new ParametroSecaoViga("tP", "transição até o vão", 20),
        },
        _ => new ParametroSecaoViga[0],
    };

    /// <summary>Formas da janela que são geradores (polígono pelos parâmetros).</summary>
    public static readonly string[] Geradores = { "I", "U", "terca" };

    private static void Validar(bool ok, string msg) { if (!ok) throw new ArgumentException("Seção " + msg); }

    // ======================== reconhecimento ========================

    /// <summary>
    /// Família de um polígono qualquer: retangular, T, T invertido, L, I e trapezoidal pelo reconhecimento da D28 (faixas de largura
    /// constante); I com mísulas, calha U e terça T pelas larguras ao longo da altura (simétricas em relação ao eixo vertical); o resto
    /// fica poligonal.
    /// </summary>
    public static (FamiliaSecaoViga Familia, Dictionary<string, double> Par, string Descricao) Reconhecer(SecaoPoligonal s)
    {
        var d28 = ReconhecimentoSecao.Reconhecer(s);
        var par = new Dictionary<string, double>();
        if (d28.Familia != FamiliasSecao.Poligonal)
        {
            foreach (var kv in d28.Valores) par[kv.Key] = kv.Value;
            var f = d28.Familia == FamiliasSecao.Retangular ? FamiliaSecaoViga.Retangular
                : d28.Familia == FamiliasSecao.T ? (d28.Orientacao.EspelhoVertical ? FamiliaSecaoViga.TInvertido : FamiliaSecaoViga.T)
                : d28.Familia == FamiliasSecao.L ? FamiliaSecaoViga.L : d28.Familia == FamiliasSecao.I ? FamiliaSecaoViga.I : FamiliaSecaoViga.Trapezoidal;
            if (f == FamiliaSecaoViga.Retangular) { par["b"] = s.B; par["h"] = s.H; }
            if (f == FamiliaSecaoViga.I) { par["bs"] = par["ase"] + par["bw"] + par["asd"]; par["bi"] = par["aie"] + par["bw"] + par["aid"]; par["ms"] = 0; par["mi"] = 0; }
            return (f, par, d28.Descricao);
        }
        // larguras e número de pedaços ao longo da altura
        double z0 = s.ZMin, h = s.H;
        int n = 60;
        var pedacos = new List<int>(); var larg = new List<double>(); var centros = new List<double>();
        for (int i = 0; i < n; i++)
        {
            var c = s.CortesHorizontais(z0 + (i + 0.5) * h / n);
            pedacos.Add(c.Count / 2);
            double w = 0; for (int k = 0; k + 1 < c.Count; k += 2) w += c[k + 1] - c[k];
            larg.Add(w); centros.Add(c.Count >= 2 ? (c[0] + c[c.Count - 1]) / 2 : 0);
        }
        string NN(double x) => Fmt.Virgula(x, "0.#");
        double yEixo = (s.YMin + s.YMax) / 2;
        bool simetrica = centros.All(cc => Math.Abs(cc - yEixo) < SecaoPoligonal.Tolerancia + 1e-6);
        // calha: um pedaço embaixo (o fundo), dois (as paredes) e, se uma parede é mais alta, um de novo em cima, encostado num lado
        int k0 = pedacos.TakeWhile(q => q == 1).Count(), k1 = pedacos.Skip(k0).TakeWhile(q => q == 2).Count();
        bool resto1 = pedacos.Skip(k0 + k1).All(q => q == 1);
        if (k0 > 0 && k1 > 0 && resto1 && (k0 + k1 == n || larg.Skip(k0 + k1).All(w => w < s.B / 2)))
        {
            par["b"] = s.B; par["hf"] = k0 * h / n;
            return (FamiliaSecaoViga.U, par, $"calha U {NN(s.B)} × {NN(h)} (reconhecida)");
        }
        if (pedacos.Any(q => q != 1) || !simetrica) return (FamiliaSecaoViga.Poligonal, par, $"poligonal {NN(s.B)} × {NN(h)} (A = {NN(s.Area)} cm²)");
        double wMin = larg.Min(); int iMin = larg.IndexOf(wMin);
        double wBaixo = larg[0], wCima = larg[n - 1];
        par["bw"] = wMin; par["h"] = h;
        if (wBaixo > wMin + 1 && wCima > wMin + 1 && iMin > 0 && iMin < n - 1)
        {
            par["bs"] = wCima; par["bi"] = wBaixo;
            return (FamiliaSecaoViga.I, par, $"I com mísulas: alma {NN(wMin)}, mesas {NN(wCima)} e {NN(wBaixo)}, h = {NN(h)} (reconhecida)");
        }
        if (wCima > wMin + 1 && wBaixo <= wMin + 1e-6 + 0.5)
        {
            par["bf"] = wCima;
            return (FamiliaSecaoViga.TercaT, par, $"T com alma inclinada: mesa {NN(wCima)}, alma {NN(wMin)}, h = {NN(h)} (reconhecida)");
        }
        return (FamiliaSecaoViga.Poligonal, par, $"poligonal {NN(s.B)} × {NN(h)} (A = {NN(s.Area)} cm²)");
    }
}
