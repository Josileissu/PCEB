using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using DEB.Core.Elementos.Pilar.Calculo;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>
/// Uma combinação do pilar: fatores de cada caso (o do vento com o sinal do sentido) e a direção/sinal da imperfeição local.
/// ELU com os materiais de cálculo; ELS frequente com γ = 1 e sem imperfeição.
/// </summary>
public sealed class CombinacaoPilar
{
    public string Nome { get; set; }
    public bool Els { get; set; }
    public double FG { get; set; }
    public double FQ { get; set; }
    public double FVx { get; set; }
    public double FVy { get; set; }
    /// <summary>Fator da ponte rolante e a situação dela (reação máxima/mínima e frenagens); null = sem a ponte.</summary>
    public double FP { get; set; }
    public SituacaoPonte Ponte { get; set; }
    /// <summary>Combinação excepcional do incêndio: seção reduzida e barras aquecidas (NBR 15200), γ = 1,0.</summary>
    public bool Fogo { get; set; }
    /// <summary>Direção da imperfeição local ('x' ou 'y') e o sinal.</summary>
    public char ImpDir { get; set; } = 'x';
    public int ImpSinal { get; set; } = 1;
}

public sealed class ResultadoCombinacaoPilar
{
    public CombinacaoPilar Comb { get; set; }
    public ResultadoMetodoGeral R { get; set; }
}

/// <summary>Uma linha das verificações: valor × limite, situação (ok, nao, conf) e a referência.</summary>
public sealed class VerificacaoPilar
{
    public string Grupo { get; set; }
    public string Item { get; set; }
    public string Solicitacao { get; set; } = "";
    public string Valor { get; set; }
    public string Limite { get; set; }
    public string Situacao { get; set; }
    public string Referencia { get; set; } = "";
}

/// <summary>Seção crítica mostrada na coluna das seções: a combinação que mais a aproveita e o diagrama de interação no Nd dela.</summary>
public sealed class SecaoCriticaPilar
{
    public string Nome { get; set; }
    public double Cota { get; set; }
    public string Comb { get; set; }
    public double Nd { get; set; }
    /// <summary>Md,x = momento em torno do eixo x (flete no plano yz, com δy); Md,y = em torno do eixo y (plano xz, com δx). kN·cm.</summary>
    public double Mx { get; set; }
    public double My { get; set; }
    public double Aproveitamento { get; set; }
    /// <summary>Curva resistente (Mx, My) no Nd da seção, 0,85·fcd (17.2).</summary>
    public List<(double Mx, double My)> Curva { get; } = new List<(double, double)>();
}

/// <summary>
/// O pilar calculado pela janela (D75): combinações ELU e ELS geradas dos casos, método geral (15.8.3.2) em cada uma — sempre —, a
/// envoltória, as seções críticas com o diagrama de interação, cisalhamento, detalhamento (18.4) e deslocamento do topo.
/// Convenção da janela (do engenheiro, 04/12/2026): x na direção de b, y na de h; Md,x = momento em torno do eixo x e Md,y em torno do
/// eixo y, então δx (plano xz, o vento em x) anda com Md,y e δy (plano yz) com Md,x. Na seção do <see cref="MetodoGeral"/>: y = x da
/// janela, z = y da janela (My da seção ↔ Md,x, Mz da seção ↔ Md,y, V ↔ δx, W ↔ δy).
/// </summary>
public sealed class CalculoJanelaPilar
{
    public DadosPilarJanela Dados { get; private set; }
    public List<ResultadoCombinacaoPilar> Elu { get; } = new List<ResultadoCombinacaoPilar>();
    public List<ResultadoCombinacaoPilar> Els { get; } = new List<ResultadoCombinacaoPilar>();
    /// <summary>Combinações em situação de incêndio (NBR 15200), fora da envoltória da temperatura ambiente.</summary>
    public List<ResultadoCombinacaoPilar> Fogo { get; } = new List<ResultadoCombinacaoPilar>();
    /// <summary>Campo térmico, seção reduzida e método analítico do incêndio; null sem TRRF.</summary>
    public IncendioPilar Incendio { get; private set; }
    public List<VerificacaoPilar> Verificacoes { get; } = new List<VerificacaoPilar>();
    public List<SecaoCriticaPilar> SecoesCriticas { get; } = new List<SecaoCriticaPilar>();
    public List<string> Avisos { get; } = new List<string>();
    public double Theta1 { get; private set; }
    public bool ComFluencia { get; private set; }
    public double NSg { get; private set; }
    public double LambdaX { get; private set; }
    public double LambdaY { get; private set; }
    public double LimiteDesl { get; private set; }
    public long Milissegundos { get; private set; }
    /// <summary>Elementos da barra por combinação (a janela usa menos que o padrão do motor para responder rápido).</summary>
    public const int Segmentos = 40;
    /// <summary>Faixas da seção em fibras (24 dá diferença abaixo de 0,3 % nos exemplos conferidos com 50).</summary>
    public const int Faixas = 24;

    /// <summary>Número com vírgula e até c casas (sem zeros à direita).</summary>
    internal static string Vg(double x, int c) => Fmt.Virgula(x, c == 0 ? "0" : "0." + new string('#', c));

    public int NaoAtendidas => Verificacoes.Count(v => v.Situacao == "nao");
    public string Situacao => NaoAtendidas > 0 ? "NÃO ATENDE" : Verificacoes.Any(v => v.Situacao == "conf") ? "ATENÇÃO" : "OK";

    /// <summary>Busca de armadura: as combinações sem equilíbrio desistem cedo (<see cref="EntradaMetodoGeral.DesistirCedo"/>).</summary>
    public bool DesistirCedo { get; private set; }

    public static CalculoJanelaPilar Rodar(DadosPilarJanela dados) => Rodar(dados, false);

    public static CalculoJanelaPilar Rodar(DadosPilarJanela dados, bool desistirCedo) => Rodar(dados, desistirCedo, false);

    /// <summary><paramref name="semFases"/>: sem as fases transitórias (o cálculo da montagem, que é ele mesmo uma fase).</summary>
    public static CalculoJanelaPilar Rodar(DadosPilarJanela dados, bool desistirCedo, bool semFases)
    {
        var sw = Stopwatch.StartNew();
        var erros = dados.Validar();
        if (erros.Count > 0) throw new ArgumentException(string.Join(" ", erros));
        var c = new CalculoJanelaPilar { Dados = dados.Copia(), DesistirCedo = desistirCedo, SemFases = semFases };
        c.Calcular();
        c.Milissegundos = sw.ElapsedMilliseconds;
        return c;
    }

    private CargasPonte _ponte; private bool _ponteLida;
    /// <summary>As cargas da ponte rolante neste pilar (null sem ponte).</summary>
    public CargasPonte Ponte { get { if (!_ponteLida) { _ponte = PonteRolanteJanela.Cargas(Dados); _ponteLida = true; } return _ponte; } }

    private bool Tem(CasoCargaPilar k) => Dados.Cargas.Any(x => x.Caso == k && (x.N != 0 || x.Hx != 0 || x.Hy != 0));

    /// <summary>As combinações da NBR 8681 com os casos presentes; vento nos dois sentidos de cada direção.</summary>
    public List<CombinacaoPilar> Combinacoes()
    {
        var d = Dados; var l = new List<CombinacaoPilar>();
        bool q = Tem(CasoCargaPilar.Q), vx = Tem(CasoCargaPilar.VentoX), vy = Tem(CasoCargaPilar.VentoY);
        string G(double f) => f == 1 ? "g" : Vg(f, 2) + "·g";
        string Q(double f) => Vg(f, 2) + "·q";
        // sem vento: g + q, com a imperfeição em cada direção (o sinal do momento de 1ª ordem)
        foreach (char dir in new[] { 'x', 'y' })
            l.Add(new CombinacaoPilar { Nome = $"{G(d.GamaG)}{(q ? " + " + Q(d.GamaQ) : "")} (imperf. {dir})", FG = d.GamaG, FQ = q ? d.GamaQ : 0, ImpDir = dir, ImpSinal = SinalSemVento(dir) });
        foreach (var (dir, tem) in new[] { ('x', vx), ('y', vy) })
        {
            if (!tem) continue;
            foreach (int s in new[] { 1, -1 })
            {
                string v = $"v{(s > 0 ? "+" : "−")}{dir}";
                double fv(double f) => s * f;
                l.Add(Vento($"{G(d.GamaG)} + {Vg(d.GamaQ, 2)}·{v}{(q ? " + " + Q(d.GamaQ * d.Psi0Q) : "")}", d.GamaG, q ? d.GamaQ * d.Psi0Q : 0, fv(d.GamaQ), dir, s));
                if (q) l.Add(Vento($"{G(d.GamaG)} + {Q(d.GamaQ)} + {Vg(d.GamaQ * d.Psi0V, 2)}·{v}", d.GamaG, d.GamaQ, fv(d.GamaQ * d.Psi0V), dir, s));
                l.Add(Vento($"g + {Vg(d.GamaQ, 2)}·{v} (g favorável)", 1.0, 0, fv(d.GamaQ), dir, s));
                // ELS frequente: g + ψ1·v + ψ2·q
                l.Add(new CombinacaoPilar
                {
                    Nome = $"ELS: g + {Vg(d.Psi1V, 2)}·{v}{(q ? " + " + Q(d.Psi2Q) : "")}", Els = true, FG = 1, FQ = q ? d.Psi2Q : 0,
                    FVx = dir == 'x' ? s * d.Psi1V : 0, FVy = dir == 'y' ? s * d.Psi1V : 0, ImpDir = dir, ImpSinal = s,
                });
            }
        }
        // ponte rolante (ψ da NBR 8800 Tab. 2): principal; com o vento na direção da frenagem e no mesmo sentido, nas duas ordens; ELS frequente
        foreach (var s in PonteRolanteJanela.Situacoes(Ponte))
        {
            char dir = s.SinalT != 0 ? Ponte.DirT : s.SinalL != 0 ? Ponte.DirL : Ponte.DirT;
            int sh = s.SinalT != 0 ? s.SinalT : s.SinalL;
            bool vento = dir == 'x' ? vx : vy;
            string p = $"ponte ({s.Nome})";
            CombinacaoPilar K(string nome, double g, double fq, double fp, double fv, bool els = false)
            {
                var k = new CombinacaoPilar { Nome = nome, Els = els, FG = g, FQ = fq, FP = fp, Ponte = s, ImpDir = dir,
                                              FVx = dir == 'x' ? fv : 0, FVy = dir == 'y' ? fv : 0 };
                k.ImpSinal = sh != 0 ? sh : SinalMomento(dir, k);
                return k;
            }
            l.Add(K($"{G(d.GamaG)} + {Vg(d.GamaQ, 2)}·{p}{(q ? " + " + Q(d.GamaQ * d.Psi0Q) : "")}", d.GamaG, q ? d.GamaQ * d.Psi0Q : 0, d.GamaQ, 0));
            if (vento && sh != 0)
            {
                string v = $"v{(sh > 0 ? "+" : "−")}{dir}";
                // com ψ0 da ponte ≥ 1 a ponte principal com ψ0·vento fica coberta pelo vento principal com ψ0·ponte (mesmo sentido)
                if (d.Psi0P < 1 - 1e-9)
                l.Add(K($"{G(d.GamaG)} + {Vg(d.GamaQ, 2)}·{p} + {Vg(d.GamaQ * d.Psi0V, 2)}·{v}{(q ? " + " + Q(d.GamaQ * d.Psi0Q) : "")}",
                        d.GamaG, q ? d.GamaQ * d.Psi0Q : 0, d.GamaQ, sh * d.GamaQ * d.Psi0V));
                l.Add(K($"{G(d.GamaG)} + {Vg(d.GamaQ, 2)}·{v} + {Vg(d.GamaQ * d.Psi0P, 2)}·{p}{(q ? " + " + Q(d.GamaQ * d.Psi0Q) : "")}",
                        d.GamaG, q ? d.GamaQ * d.Psi0Q : 0, d.GamaQ * d.Psi0P, sh * d.GamaQ));
            }
            l.Add(K($"ELS: g + {Vg(d.Psi1P, 2)}·{p}{(q ? " + " + Q(d.Psi2Q) : "")}", 1, q ? d.Psi2Q : 0, d.Psi1P, 0, true));
        }
        return l;
    }

    /// <summary>Sinal do momento de 1ª ordem na base, na direção dada, com os fatores da combinação (a ponte incluída).</summary>
    private int SinalMomento(char dir, CombinacaoPilar k)
    {
        double m = 0;
        foreach (var c in CargasDaCombinacao(k))
            m += c.F * (dir == 'x' ? c.C.N * c.C.Ex + c.C.Hx * (c.C.Cota - Dados.Embutimento) : c.C.N * c.C.Ey + c.C.Hy * (c.C.Cota - Dados.Embutimento));
        return m < 0 ? -1 : 1;
    }

    /// <summary>As cargas da combinação com o fator de cada uma (as da janela e as da ponte, estas sempre presentes para os nós serem os mesmos).</summary>
    /// <summary>As cargas da janela na combinação, com o fator de cada uma (as da ponte entram pela situação).</summary>
    public IEnumerable<(CargaPilarJanela C, double F)> CargasNaCombinacao(CombinacaoPilar k) => CargasDaCombinacao(k);

    private IEnumerable<(CargaPilarJanela C, double F)> CargasDaCombinacao(CombinacaoPilar k)
    {
        foreach (var c in Dados.Cargas)
            yield return (c, c.Caso == CasoCargaPilar.G ? k.FG : c.Caso == CasoCargaPilar.Q ? k.FQ : c.Caso == CasoCargaPilar.VentoX ? k.FVx : k.FVy);
        if (Ponte != null)
            foreach (var c in PonteRolanteJanela.CargasDaSituacao(Dados, Ponte, k.Ponte))
                yield return (c, k.Ponte == null ? 0 : k.FP);
    }

    private static CombinacaoPilar Vento(string nome, double g, double q, double v, char dir, int s) => new CombinacaoPilar
    {
        Nome = nome, FG = g, FQ = q, FVx = dir == 'x' ? v : 0, FVy = dir == 'y' ? v : 0, ImpDir = dir, ImpSinal = s,
    };

    /// <summary>Sinal do momento de 1ª ordem na base sem vento (excentricidades e forças horizontais de g e q), na direção dada.</summary>
    private int SinalSemVento(char dir)
    {
        double m = 0;
        foreach (var c in Dados.Cargas.Where(c => c.Caso == CasoCargaPilar.G || c.Caso == CasoCargaPilar.Q))
            m += dir == 'x' ? c.N * c.Ex + c.Hx * (c.Cota - Dados.Embutimento) : c.N * c.Ey + c.Hy * (c.Cota - Dados.Embutimento);
        return m < 0 ? -1 : 1;
    }

    /// <summary>θ1 da imperfeição local (11.3.3.4.2): 1/(100√H), H em metros, entre 1/300 e 1/200; ou o valor dado.</summary>
    public static double Theta1Norma(double hCm) => Math.Max(1.0 / 300, Math.Min(1.0 / 200, 1 / (100 * Math.Sqrt(Math.Max(hCm / 100, 1e-6)))));

    /// <summary>Entrada do método geral para a combinação (as cargas todas, mesmo com fator 0, para os nós serem os mesmos).</summary>
    public EntradaMetodoGeral Entrada(CombinacaoPilar k, bool fluencia)
    {
        var d = Dados;
        var sec = k.Fogo ? Incendio.Secao : k.Els ? SecaoArmadaPilar.Retangular(d, 1.0, 1.0) : d.Secao();
        // no incêndio as cargas continuam no eixo original: a excentricidade passa a contar do CG da seção reduzida
        double dy = k.Fogo ? Incendio.DCgY : 0, dz = k.Fogo ? Incendio.DCgZ : 0;
        var e = new EntradaMetodoGeral
        {
            Secao = sec, L = d.LAnalise, Vinculacao = Vinculacao.Personalizada, Segmentos = Segmentos, Faixas = Faixas, AlfaE = d.AlfaE,
            UsarGamaF3 = !k.Els && !k.Fogo && d.UsarGamaF3, VerificarResistencia = !k.Els, DesistirCedo = DesistirCedo,
        };
        Vinculo Giro = d.Base == BasePilar.Engaste ? Vinculo.Fixo : d.Base == BasePilar.Rotula ? Vinculo.Livre : Vinculo.Mola;
        e.Apoios.Add(new ApoioPilar { X = 0, Nome = "base", GiroMy = Giro, GiroMz = Giro, KGiroMy = d.KBase, KGiroMz = d.KBase });
        foreach (var n in d.Niveis)
        {
            Vinculo V(TravamentoPilar t) => t == TravamentoPilar.Fixo ? Vinculo.Fixo : t == TravamentoPilar.Mola ? Vinculo.Mola : Vinculo.Livre;
            e.Apoios.Add(new ApoioPilar
            {
                X = n.Cota - d.Embutimento, Nome = string.IsNullOrWhiteSpace(n.Nome) ? $"nível {Vg(n.Cota, 1)}" : n.Nome,
                DeslY = V(n.TravX), KY = n.KX, DeslZ = V(n.TravY), KZ = n.KY,
            });
        }
        foreach (var (c, f) in CargasDaCombinacao(k))
        {
            e.Cargas.Add(new CargaPilar { X = c.Cota - d.Embutimento, N = f * c.N, Ey = c.Ex - dy, Ez = c.Ey - dz, Hy = f * c.Hx, Hz = f * c.Hy, Nome = c.Nome });
        }
        if (d.PesoProprio) e.PesoProprio = k.FG * d.PesoEspecifico * d.B * d.H / 1e6;
        if (!k.Els)
        {
            if (k.ImpDir == 'x') e.Theta1Y = k.ImpSinal * Theta1; else e.Theta1Z = k.ImpSinal * Theta1;
        }
        if (fluencia && !k.Els)
        {
            e.Fi = d.Fi; e.NSg = NSg; e.MSgY = _mSgY; e.MSgZ = _mSgZ;
        }
        return e;
    }

    private double _mSgY, _mSgZ;

    private void Calcular()
    {
        var d = Dados;
        Theta1 = d.Theta1 > 0 ? d.Theta1 : Theta1Norma(d.LAnalise);
        LimiteDesl = d.LAnalise / (d.Tipologia == TipologiaPilar.Edificio ? 1700.0 : 300.0);
        // combinação quase permanente (g + ψ2·q, sem imperfeição): esbeltez e esforços para a fluência (15.8.4)
        var qp = new CombinacaoPilar { Nome = "quase permanente", FG = 1, FQ = d.Psi2Q };
        if (Ponte != null) { qp.FP = d.Psi2P; qp.Ponte = new SituacaoPonte { Max = true }; }
        var eqp = Entrada(qp, false); eqp.Theta1Y = eqp.Theta1Z = 0; eqp.VerificarResistencia = false;
        var rqp = MetodoGeral.Calcular(eqp);
        LambdaX = rqp.LambdaY; LambdaY = rqp.LambdaZ;
        if (d.Fi > 0 && Math.Max(LambdaX, LambdaY) > 90)
        {
            if (rqp.Secoes.Count == 0) Avisos.Add("Combinação quase permanente sem equilíbrio: fluência não considerada.");
            else
            {
                ComFluencia = true;
                NSg = rqp.Base.N;
                double Max(Func<SecaoMetodoGeral, double> f) { var s = rqp.Secoes.OrderByDescending(x => Math.Abs(f(x))).First(); return f(s); }
                _mSgY = Max(s => s.My1); _mSgZ = Max(s => s.Mz1);
            }
        }
        // as combinações são independentes: em paralelo, na ordem da lista
        var ks = Combinacoes();
        var rs = new ResultadoMetodoGeral[ks.Count];
        System.Threading.Tasks.Parallel.For(0, ks.Count, i => rs[i] = MetodoGeral.Calcular(Entrada(ks[i], ComFluencia)));
        for (int i = 0; i < ks.Count; i++)
        {
            (ks[i].Els ? Els : Elu).Add(new ResultadoCombinacaoPilar { Comb = ks[i], R = rs[i] });
            foreach (var a in rs[i].Avisos) if (!Avisos.Contains(a)) Avisos.Add(a);
        }
        // incêndio (NBR 15200): seção reduzida pela isoterma de 500 °C, combinação excepcional sem vento, imperfeição em x e em y
        Incendio = IncendioPilarJanela.Calcular(d, LambdaX, LambdaY);
        if (Incendio != null && Incendio.AreaReduzida > 0)
        {
            var (fg, fq, fp) = IncendioPilarJanela.Fatores(d);
            bool q = Tem(CasoCargaPilar.Q);
            var kf = new List<CombinacaoPilar>();
            foreach (char dir in new[] { 'x', 'y' })
            {
                var k = new CombinacaoPilar
                {
                    Nome = $"incêndio {Vg(d.Trrf, 0)} min: {Vg(fg, 2)}·g{(q ? $" + {Vg(fq, 2)}·q" : "")}{(Ponte != null ? $" + {Vg(fp, 2)}·ponte (Rmáx)" : "")} (imperf. {dir})",
                    Fogo = true, FG = fg, FQ = q ? fq : 0, ImpDir = dir,
                };
                if (Ponte != null) { k.FP = fp; k.Ponte = new SituacaoPonte { Max = true }; }
                k.ImpSinal = SinalMomento(dir, k);
                kf.Add(k);
            }
            var rf = new ResultadoMetodoGeral[kf.Count];
            System.Threading.Tasks.Parallel.For(0, kf.Count, i => rf[i] = MetodoGeral.Calcular(Entrada(kf[i], ComFluencia)));
            for (int i = 0; i < kf.Count; i++) Fogo.Add(new ResultadoCombinacaoPilar { Comb = kf[i], R = rf[i] });
        }
        Criticas();
        Verificar();
    }

    // ------------------------------------------------------------------ seções críticas

    private void Criticas()
    {
        var d = Dados;
        // só as combinações em equilíbrio (a que falhou já aparece nas verificações); sem nenhuma, o estado alcançado de todas
        var ok = Elu.Where(e => e.R.Convergiu).ToList();
        if (ok.Count == 0) ok = Elu.Where(e => e.R.Secoes.Count > 0).ToList();
        if (ok.Count == 0) return;
        var xs = ok[0].R.Secoes.Select(s => s.X).ToList();
        var alvos = new List<(string Nome, int I)> { ("topo do cálice", 0) };
        foreach (var n in d.Niveis.OrderBy(n => n.Cota))
            alvos.Add((string.IsNullOrWhiteSpace(n.Nome) ? $"nível {Vg(n.Cota, 1)}" : n.Nome, Indice(xs, n.Cota - d.Embutimento)));
        // a seção mais aproveitada de toda a envoltória
        int iMax = 0; double aMax = -1;
        foreach (var e in ok)
            for (int i = 0; i < e.R.Secoes.Count; i++) { double a = e.R.Secoes[i].Aproveitamento; if (!double.IsNaN(a) && a > aMax) { aMax = a; iMax = i; } }
        alvos.Add(("mais solicitada", iMax));
        var cache = new Dictionary<long, List<(double My, double Mz)>>();
        var sec = d.Secao();
        foreach (var (nome, i) in alvos.GroupBy(a => a.I).Select(g => g.First()).OrderBy(a => a.I))
        {
            ResultadoCombinacaoPilar pior = null; double ap = -1;
            foreach (var e in ok)
            {
                var s = e.R.Secoes[i];
                double a = double.IsNaN(s.Aproveitamento) ? FlexoCompressaoObliqua.Aproveitamento(sec, s.N, s.MyTot, s.MzTot) : s.Aproveitamento;
                if (a > ap) { ap = a; pior = e; }
            }
            var sp = pior.R.Secoes[i];
            var sc = new SecaoCriticaPilar { Nome = nome, Cota = sp.X + d.Embutimento, Comb = pior.Comb.Nome, Nd = sp.N, Mx = sp.MyTot, My = sp.MzTot, Aproveitamento = ap };
            long ch = (long)Math.Round(sp.N);
            if (!cache.TryGetValue(ch, out var curva)) cache[ch] = curva = FlexoCompressaoObliqua.Curva(sec, sp.N, 72);
            foreach (var (my, mz) in curva) sc.Curva.Add((my, mz));
            SecoesCriticas.Add(sc);
        }
    }

    private static int Indice(List<double> xs, double x)
    {
        int b = 0; double m = double.MaxValue;
        for (int i = 0; i < xs.Count; i++) { double t = Math.Abs(xs[i] - x); if (t < m) { m = t; b = i; } }
        return b;
    }

    // ------------------------------------------------------------------ verificações

    private void V(string grupo, string item, string valor, string limite, string sit, string refer, string solic = "")
        => Verificacoes.Add(new VerificacaoPilar { Grupo = grupo, Item = item, Valor = valor, Limite = limite, Situacao = sit, Referencia = refer, Solicitacao = solic });

    private static string S(bool ok) => ok ? "ok" : "nao";

    private void Verificar()
    {
        var d = Dados;
        string F(double v, int c = 2) => Vg(v, c);
        // 2ª ordem: equilíbrio em todas as combinações ELU
        foreach (var e in Elu)
            if (!e.R.Convergiu)
                V("2ª ordem (método geral)", "Equilíbrio na combinação", $"{F(e.R.FatorCarga * 100, 0)} % da carga", "100 %", "nao", "NBR 6118 15.8.3.2", e.Comb.Nome);
        if (Elu.All(e => e.R.Convergiu))
            V("2ª ordem (método geral)", "Equilíbrio em todas as combinações ELU", $"{Elu.Count} de {Elu.Count}", "todas", "ok", "NBR 6118 15.8.3.2");
        double lam = Math.Max(LambdaX, LambdaY);
        V("2ª ordem (método geral)", "Esbeltez λx · λy", $"{F(LambdaX, 0)} · {F(LambdaY, 0)}", "≤ 200", lam <= 200 ? (lam > 140 ? "conf" : "ok") : "nao",
          "NBR 6118 15.8.1" + (lam > 140 ? " (λ > 140: γn1 e método geral obrigatório)" : ""));
        V("2ª ordem (método geral)", "Fluência (15.8.4)", ComFluencia ? $"φ = {F(d.Fi, 1)}, NSg = {F(NSg, 0)} kN" : "não considerada",
          lam > 90 ? "obrigatória (λ > 90)" : "λ ≤ 90: dispensável", lam > 90 && !ComFluencia ? "nao" : "ok", "NBR 6118 15.8.4");
        // flexo-compressão oblíqua
        var sc = SecoesCriticas.OrderByDescending(s => s.Aproveitamento).FirstOrDefault();
        if (sc != null)
            V("Flexo-compressão oblíqua", "Aproveitamento máximo Md/MRd", F(sc.Aproveitamento), "≤ 1,00", sc.Aproveitamento <= 1 ? "ok" : "nao", "NBR 6118 17.2",
              $"{sc.Nome}, cota {F(sc.Cota, 0)}; {sc.Comb}");
        // armadura longitudinal
        double ac = d.B * d.H, asl = d.Secao().As, fyd = d.Fyk / d.GamaS / 10;
        double ndMax = Elu.SelectMany(e => e.R.Secoes).Select(s => s.N).DefaultIfEmpty(0).Max();
        double asMin = Math.Max(0.15 * ndMax / fyd, 0.004 * ac);
        V("Armadura longitudinal", "As,mín = máx(0,15·Nd/fyd; 0,4 % Ac)", F(asl) + " cm²", F(asMin) + " cm²", S(asl >= asMin - 1e-9), "NBR 6118 17.3.5.3.1");
        V("Armadura longitudinal", "As,máx = 8 % Ac (com as emendas)", F(asl) + " cm²", F(0.08 * ac) + " cm²", S(asl <= 0.08 * ac), "NBR 6118 17.3.5.3.2");
        V("Armadura longitudinal", "φℓ ≥ 10 mm e ≤ b/8", F(d.PhiL, 1) + " mm", $"10 a {F(Math.Min(d.B, d.H) * 10 / 8, 1)} mm",
          S(d.PhiL >= 10 && d.PhiL <= Math.Min(d.B, d.H) * 10 / 8), "NBR 6118 18.4.2.1");
        double a = d.Cobrimento + d.PhiT / 10 + d.PhiL / 20;
        double ex = (d.B - 2 * a) / (d.Nx - 1), ey = (d.H - 2 * a) / (d.Ny - 1), eixoMax = Math.Max(ex, ey), livre = Math.Min(ex, ey) - d.PhiL / 10;
        double livreMin = Math.Max(2.0, Math.Max(d.PhiL / 10, 1.2 * 1.9));
        V("Armadura longitudinal", "Espaçamento livre entre barras", F(livre, 1) + " cm", "≥ " + F(livreMin, 1) + " cm (brita 1)", S(livre >= livreMin - 1e-9), "NBR 6118 18.4.2.2");
        double eixoLim = Math.Min(40, 2 * Math.Min(d.B, d.H));
        V("Armadura longitudinal", "Espaçamento máximo entre eixos", F(eixoMax, 1) + " cm", "≤ " + F(eixoLim, 1) + " cm", S(eixoMax <= eixoLim + 1e-9), "NBR 6118 18.4.2.2");
        // estribos: cada trecho (zonas e corrente) — bitola, espaçamento e a proteção das longitudinais contra a flambagem
        double phiTMin = Math.Max(5, d.PhiL / 4), sMax = Math.Min(20, Math.Min(Math.Min(d.B, d.H), 12 * d.PhiL / 10));
        Trechos = EstribosPilarJanela.Trechos(d, Avisos);
        foreach (var tr in Trechos)
        {
            string onde = $"{tr.Nome}: {F(tr.Y1, 0)} a {F(tr.Y2, 0)} cm";
            V("Estribos", $"φt ≥ máx(5 mm; φℓ/4) — {tr.Nome}", F(tr.PhiT, 1) + " mm", "≥ " + F(phiTMin, 1) + " mm", S(tr.PhiT >= phiTMin - 1e-9), "NBR 6118 18.4.3", onde);
            V("Estribos", $"s ≤ mín(20 cm; menor dimensão; 12·φℓ) — {tr.Nome}", F(tr.S, 1) + " cm", "≤ " + F(sMax, 1) + " cm", S(tr.S <= sMax + 1e-9), "NBR 6118 18.4.3", onde);
            var arr = tr.Arranjo;
            string sup = PreMoldado.SuplementaresPilar.Texto(tr.Suplementar);
            V("Estribos", $"Proteção contra a flambagem das longitudinais — {tr.Nome}",
              arr.SemSuplementar == 0 ? "todas pelo estribo" : $"{arr.SemSuplementar} sem o estribo; suplementar: {(tr.Suplementar == PreMoldado.TipoSuplementar.GrampoCentral ? "grampo central" : sup.ToLowerInvariant())}" +
                                      (arr.Desprotegidas.Count > 0 ? $"; {arr.Desprotegidas.Count} sem proteção" : ""),
              "até 20φt do canto (máx. 2) ou suplementar", S(arr.Desprotegidas.Count == 0), "NBR 6118 18.2.4", onde);
            foreach (var m in arr.Avisos) Avisos.Add($"Estribos {tr.Nome}: {m}");
        }
        // dimensões
        double bMin = Math.Min(d.B, d.H);
        V("Dimensões", "Menor dimensão da seção", F(bMin, 0) + " cm", "≥ 19 cm (14 a 19 com γn)", bMin >= 19 ? "ok" : bMin >= 14 ? "conf" : "nao", "NBR 6118 13.2.3");
        // cisalhamento nas duas direções
        Cisalhamento('x'); Cisalhamento('y');
        // fases transitórias: desforma, transporte, giro e montagem sem as vigas
        Fases = SemFases ? new List<FasePilar>() : FasesPilarJanela.Calcular(d);
        foreach (var f in Fases)
        {
            if (f.Montagem != null || f.Nome.StartsWith("Montagem"))
            {
                // montagem: ELU pelo método geral (2ª ordem); a fissuração com o vento não é limite (só na desforma e no içamento)
                V("Fases transitórias", $"{f.Nome}: Md/MRd (método geral, fcj = {F(f.Fcj, 0)})",
                  double.IsInfinity(f.Aproveitamento) ? "sem equilíbrio" : $"{F(f.Aproveitamento, 2)} (λ = {F(f.Lambda, 0)})", "≤ 1,00",
                  S(f.Aproveitamento <= 1 + 1e-9), "NBR 6118 15.8.3.2 e 17.2; NBR 8681 (construção)", f.Esquema + (f.Onde.Length > 0 ? "; " + f.Onde : ""));
                continue;
            }
            string onde = f.Esquema + (f.Reacoes.Count == 2 ? $"; reações {F(f.Reacoes[0], 1)} e {F(f.Reacoes[1], 1)} kN (× {F(f.Coef, 2)})" : "") +
                          (f.Nk > 0 ? $"; N = {F(f.Nk, 1)} kN" : "");
            string pl = f.Braco == 'y' ? "Md,x" : "Md,y";
            V("Fases transitórias", $"{f.Nome}: σct ≤ fctk,inf,j (sem fissurar)", F(f.SigmaT, 2) + " MPa", $"≤ {F(f.FctkInf, 2)} MPa (fcj = {F(f.Fcj, 0)})",
              S(f.SigmaT <= f.FctkInf + 1e-9), "critério adotado (requisito 12.1); NBR 6118 8.2.5", onde);
            V("Fases transitórias", $"{f.Nome}: σc ≤ 0,7·fcj", F(f.SigmaC, 2) + " MPa", $"≤ {F(0.7 * f.Fcj, 1)} MPa", S(f.SigmaC <= 0.7 * f.Fcj + 1e-9),
              "critério adotado (requisito 12.1)", onde);
            V("Fases transitórias", $"{f.Nome}: {pl} ≤ MRd com a armadura (fcj)", $"{pl} = {F(f.Md / 100, 2)} kN·m; Md/MRd = {F(f.Aproveitamento, 2)}", "≤ 1,00",
              S(f.Aproveitamento <= 1 + 1e-9), "NBR 6118 17.2; NBR 9062 5.3", onde);
        }
        // consolos (NBR 9062 7.3): cada face com a carga reconhecida no nível dele
        Consolos = ConsolosPilarJanela.Calcular(d);
        foreach (var k in Consolos)
        {
            string nome = $"Consolo {k.Indice} ({k.Tipo.Nome}), face {k.Carga.Face}";
            if (k.Resultado == null)
            {
                V("Consolos", nome + ": carga", "nenhuma carga reconhecida", $"vertical a até {F(ConsolosPilarJanela.ToleranciaCota, 0)} cm do topo, fora da face", "conf",
                  "dados da janela", $"topo a {F(k.Consolo.Cota, 0)} cm");
                continue;
            }
            string solic = $"Vg {F(k.Carga.Vg, 1)} + Vq {F(k.Carga.Vq, 1)} kN, a = {F(k.Carga.A, 1)} cm ({string.Join(", ", k.Carga.Nomes)})";
            foreach (var x in k.Resultado.Verificacoes)
                V("Consolos", $"{nome}: {x.Descricao}", x.Valor, x.Limite,
                  x.Situacao == DEB.Core.Normas.Verificacao.SituacaoVerificacao.Ok ? "ok" : x.Situacao == DEB.Core.Normas.Verificacao.SituacaoVerificacao.Conferir ? "conf" : "nao",
                  x.Referencia, solic);
        }
        // ponte rolante: as cargas que chegam ao pilar, o deslocamento no nível do trilho e a fadiga (ainda não)
        if (Ponte != null)
        {
            var pc = Ponte;
            V("Ponte rolante", d.Ponte == PonteRolanteJanela.Fabricante ? "Cargas no pilar (fabricante, com o impacto)" : "Cargas no pilar (calculadas, com o impacto)",
              $"Rmáx {F(pc.RMax, 1)} · Rmín {F(pc.RMin, 1)} · HT {F(pc.HT, 1)} · HL {F(pc.HL, 1)} kN", $"trilho a {F(d.PonteCota, 0)} cm, face {d.PonteFace}, e = {F(d.PonteExc, 1)} cm",
              "ok", d.Ponte == PonteRolanteJanela.Fabricante ? "dados do fabricante" : "NBR 8800 anexo B [conferir]", string.Join("; ", pc.Memoria));
            double hTr = d.PonteCota - d.Embutimento, lim = Math.Min(hTr / 400, 5.0);
            foreach (char dir in new[] { pc.DirT, pc.DirL })
            {
                if (Els.Count == 0) break;
                if (Els.Any(e => !e.R.Convergiu)) { V("Ponte rolante", $"Deslocamento no nível do trilho δ{dir}", "sem equilíbrio", F(lim * 10, 1) + " mm", "nao", "critério adotado"); break; }
                double dd = 0; string onde = "";
                foreach (var e in Els)
                {
                    var s = e.R.Secoes.OrderBy(x => Math.Abs(x.X - hTr)).FirstOrDefault();
                    if (s == null) continue;
                    double v = Math.Abs(dir == 'x' ? s.V : s.W);
                    if (v > dd) { dd = v; onde = e.Comb.Nome; }
                }
                V("Ponte rolante", $"Deslocamento no nível do trilho δ{dir} ({(dir == pc.DirT ? "transversal" : "longitudinal")})", F(dd * 10, 1) + " mm",
                  $"≤ {F(lim * 10, 1)} mm = mín(H/400; 50 mm), H = {F(hTr, 0)} cm", S(dd <= lim + 1e-9), "critério adotado (ref. NBR 8800 anexo C)", onde);
            }
            V("Ponte rolante", "Fadiga do pilar e do consolo da ponte", "não verificada nesta versão", "NBR 6118 cap. 23", "conf", "NBR 6118 23");
        }
        // incêndio (NBR 15200): método simplificado com a seção reduzida e o método geral; o analítico quando cabe
        if (Incendio != null)
        {
            var inc = Incendio;
            string mem = string.Join("; ", inc.Memoria);
            if (Fogo.Count == 0)
                V("Incêndio", $"TRRF {F(d.Trrf, 0)} min: seção reduzida", "nula (o núcleo passa de 500 °C)", "> 0", "nao", "NBR 15200 8.4", mem);
            else
            {
                var semEq = Fogo.FirstOrDefault(e => !e.R.Convergiu);
                var pior = Fogo.OrderByDescending(e => e.R.Convergiu ? e.R.AproveitamentoMax : double.MaxValue).First();
                double ap = pior.R.AproveitamentoMax;
                V("Incêndio", $"TRRF {F(d.Trrf, 0)} min: Md/MRd com a seção reduzida (isoterma de 500 °C) e as barras aquecidas",
                  semEq != null ? $"sem equilíbrio ({F(semEq.R.FatorCarga * 100, 0)} % da carga)" : F(ap, 2), "≤ 1,00",
                  semEq == null && ap <= 1 + 1e-9 ? "ok" : "nao", "NBR 15200 8.1 e 8.4; isoterma de 500 °C [conferir]", pior.Comb.Nome + "; " + mem);
            }
            if (inc.TrfAnalitico.HasValue)
                V("Incêndio", "Método analítico: TRF ≥ TRRF (μfi = 0,7)", F(inc.TrfAnalitico.Value, 0) + " min", "≥ " + F(d.Trrf, 0) + " min",
                  S(inc.TrfAnalitico.Value >= d.Trrf - 1e-9), "NBR 15200 8.3");
        }
        // interfaces: o embutimento no cálice pela interface do pé e as ligações com as vigas nos níveis (05/12/2026)
        foreach (var x in LigacoesPilarJanela.Verificar(this)) V("Cálice e ligações", x.Item, x.Valor, x.Limite, x.Situacao, x.Referencia, x.Solicitacao);
        // emenda (requisito 11.5): a junta só com as barras que a atravessam, a ancoragem, o atrito e o escoramento da peça de cima
        if (EmendaPilarJanela.Ativa(d))
        {
            foreach (var x in EmendaPilarJanela.Verificar(d, Elu)) V("Emenda", x.Item, x.Valor, x.Limite, x.Situacao, x.Referencia, x.Solicitacao);
            if (!SemFases) { var x = EmendaPilarJanela.Escoramento(d); V("Emenda", x.Item, x.Valor, x.Limite, x.Situacao, x.Referencia, x.Solicitacao); }
        }
        // protensão (requisito 11.6): força e perdas, a ancoragem no topo do cálice e antes das alças; o ELU já tem Ap + As na seção
        Protensao = ProtensaoPilarJanela.Calcular(d);
        foreach (var x in ProtensaoPilarJanela.Verificar(d, Protensao, Elu)) V("Protensão", x.Item, x.Valor, x.Limite, x.Situacao, x.Referencia, x.Solicitacao);
        if (Protensao != null && Incendio != null) Avisos.Add("Incêndio: as cordoalhas não entram na seção reduzida (armadura ativa aquecida ainda não incluída).");
        // deslocamento do topo (ELS frequente)
        if (Els.Count == 0)
            V("ELS", "Deslocamento do topo", "sem vento nem ponte", "—", "ok", "NBR 6118 13.3");
        else
            foreach (char dir in new[] { 'x', 'y' })
            {
                var l = Els.Where(e => e.Comb.ImpDir == dir).ToList();
                if (l.Count == 0) continue;
                if (l.Any(e => !e.R.Convergiu)) { V("ELS", $"Deslocamento do topo δ{dir}", "sem equilíbrio", F(LimiteDesl * 10, 1) + " mm", "nao", "NBR 6118 13.3"); continue; }
                var pior = l.OrderByDescending(e => Math.Abs(dir == 'x' ? e.R.Topo.V : e.R.Topo.W)).First();
                double dd = Math.Abs(dir == 'x' ? pior.R.Topo.V : pior.R.Topo.W);
                string crit = d.Tipologia == TipologiaPilar.Edificio ? "H/1700 (NBR 6118 Tab. 13.3)" : "H/300 (critério adotado, ref. NBR 8800 anexo C)";
                V("ELS", $"Deslocamento do topo δ{dir}", F(dd * 10, 1) + " mm", F(LimiteDesl * 10, 1) + " mm = " + crit, S(dd <= LimiteDesl), "NBR 6118 13.3", pior.Comb.Nome);
            }
    }

    /// <summary>Protensão calculada (null sem cordoalhas).</summary>
    public ProtensaoPilar Protensao { get; private set; }

    /// <summary>Sem as fases transitórias (cálculo interno da montagem).</summary>
    public bool SemFases { get; private set; }

    /// <summary>Fases transitórias calculadas.</summary>
    public List<FasePilar> Fases { get; private set; } = new List<FasePilar>();

    /// <summary>Consolos calculados (uma linha por face).</summary>
    public List<ConsolosPilarJanela.Calculado> Consolos { get; private set; } = new List<ConsolosPilarJanela.Calculado>();

    /// <summary>Trechos de estribos (zonas e corrente) com os suplementares.</summary>
    public List<TrechoEstriboPilar> Trechos { get; private set; } = new List<TrechoEstriboPilar>();

    private void Cisalhamento(char dir)
    {
        var d = Dados;
        // força na direção x: alma = h, altura útil na direção de b
        double bw = dir == 'x' ? d.H : d.B, hh = dir == 'x' ? d.B : d.H;
        double dUtil = hh - (d.Cobrimento + d.PhiT / 10 + d.PhiL / 20);
        double fcd = d.Fck / d.GamaC / 10, fctd = (d.Fck <= 50 ? 0.21 * Math.Pow(d.Fck, 2.0 / 3) : 0.7 * 2.12 * Math.Log(1 + 0.11 * d.Fck)) / d.GamaC / 10;
        double vrd2 = 0.27 * (1 - d.Fck / 250) * fcd * bw * dUtil;
        double vc = 0.6 * fctd * bw * dUtil;
        double fywd = Math.Min(d.Fyk / d.GamaS, 435) / 10;
        double vsd = 0; string onde = "";
        foreach (var e in Elu.Where(e => e.R.Secoes.Count > 0))
            foreach (var s in e.R.Secoes)
            {
                double v = Math.Abs(dir == 'x' ? s.Vy : s.Vz);
                if (v > vsd) { vsd = v; onde = $"cota {Vg(s.X + d.Embutimento, 0)}; {e.Comb.Nome}"; }
            }
        string F(double v) => Vg(v, 1);
        V("Cisalhamento (modelo I)", $"Vsd,{dir} ≤ VRd2 (biela)", F(vsd) + " kN", F(vrd2) + " kN", S(vsd <= vrd2), "NBR 6118 17.4.2.2", onde);
        // estribos de cada trecho contra o maior Vsd dentro dele (2 ramos; os suplementares não entram, a favor da segurança)
        var lista = Trechos.Count > 0 ? Trechos : new List<TrechoEstriboPilar> { new TrechoEstriboPilar { Nome = "corrente", Y1 = 0, Y2 = d.Comprimento, PhiT = d.PhiT, S = d.St } };
        (double Raz, TrechoEstriboPilar T, double V, double Cap, string Onde) pior = (-1, null, 0, 0, "");
        foreach (var tr in lista)
        {
            double vt = 0; string ot = "";
            foreach (var e in Elu.Where(e => e.R.Secoes.Count > 0))
                foreach (var s in e.R.Secoes)
                {
                    double y = s.X + d.Embutimento;
                    if (y < tr.Y1 - 1e-6 || y > tr.Y2 + 1e-6) continue;
                    double v = Math.Abs(dir == 'x' ? s.Vy : s.Vz);
                    if (v > vt) { vt = v; ot = $"{tr.Nome}, cota {Vg(y, 0)}; {e.Comb.Nome}"; }
                }
            if (ot.Length == 0) continue;
            double vsw = 2 * Math.PI * tr.PhiT * tr.PhiT / 400 / tr.S * 0.9 * dUtil * fywd;
            double raz = vt / (vc + vsw);
            if (raz > pior.Raz) pior = (raz, tr, vt, vc + vsw, ot);
        }
        if (pior.T != null)
            V("Cisalhamento (modelo I)", $"Vsd,{dir} ≤ Vc + Vsw (estribos ∅{Vg(pior.T.PhiT, 1)} c/{Vg(pior.T.S, 0)}, 2 ramos; o trecho mais exigido)",
              F(pior.V) + " kN", F(pior.Cap) + " kN", S(pior.V <= pior.Cap), "NBR 6118 17.4.2.2 (Vc sem o acréscimo da compressão)", pior.Onde);
    }
}
