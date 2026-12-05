using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Pilar.Calculo;

/// <summary>
/// Carga num nível do pilar, de cálculo. Unidades: kN, kN·cm e cm. A força vertical N é de compressão (para baixo) positiva;
/// Hy e Hz são forças horizontais nas direções y e z da seção; My e Mz seguem a convenção da seção (My comprime o lado +z,
/// Mz comprime o lado +y). A excentricidade (Ey, Ez) da força vertical vira momento N·e (reação de viga num consolo).
/// </summary>
public sealed class CargaPilar
{
    /// <summary>Altura do ponto de aplicação a partir da base (cm).</summary>
    public double X { get; set; }
    public double N { get; set; }
    public double Hy { get; set; }
    public double Hz { get; set; }
    public double My { get; set; }
    public double Mz { get; set; }
    public double Ey { get; set; }
    public double Ez { get; set; }
    public string Nome { get; set; }
}

/// <summary>Como um apoio prende o pilar numa direção: solto, preso (indeslocável) ou por uma mola (rigidez dada).</summary>
public enum Vinculo { Livre, Fixo, Mola }

/// <summary>Vinculações prontas; <see cref="Vinculacao.Personalizada"/> usa a lista de apoios da entrada.</summary>
public enum Vinculacao { Balanco, Biapoiado, EngasteApoio, BiEngastado, Personalizada }

/// <summary>
/// Apoio do pilar numa altura X (cm), por direção: deslocamento lateral em y e em z (travamento por viga, laje ou contraventamento)
/// e giro (My: giro que acompanha o deslocamento em z; Mz: em y). Mola: kN/cm no deslocamento, kN·cm/rad no giro. Na base
/// (X = 0) o deslocamento lateral é sempre preso; o giro define engaste, rótula ou ligação semirrígida (mola).
/// </summary>
public sealed class ApoioPilar
{
    public double X { get; set; }
    public Vinculo DeslY { get; set; } = Vinculo.Livre;
    public Vinculo DeslZ { get; set; } = Vinculo.Livre;
    public Vinculo GiroMy { get; set; } = Vinculo.Livre;
    public Vinculo GiroMz { get; set; } = Vinculo.Livre;
    public double KY { get; set; }
    public double KZ { get; set; }
    public double KGiroMy { get; set; }
    public double KGiroMz { get; set; }
    public string Nome { get; set; }

    /// <summary>Travamento lateral nas duas direções (viga/laje indeslocável); com k &gt; 0, mola nas duas direções.</summary>
    public static ApoioPilar Travamento(double x, double k = 0, string nome = null) => new ApoioPilar
    {
        X = x, Nome = nome, KY = k, KZ = k,
        DeslY = k > 0 ? Vinculo.Mola : Vinculo.Fixo, DeslZ = k > 0 ? Vinculo.Mola : Vinculo.Fixo,
    };
}

/// <summary>Entrada do método geral: pilar com a vinculação escolhida (balanço por padrão) e as cargas de cálculo.</summary>
public sealed class EntradaMetodoGeral
{
    /// <summary>Seção armada (contorno, barras e materiais; γc e γs do ELU).</summary>
    public SecaoArmada Secao { get; set; }
    /// <summary>Comprimento do pilar, da base (engaste, rótula ou mola) ao topo (cm).</summary>
    public double L { get; set; }
    /// <summary>Vinculação pronta; com <see cref="Vinculacao.Personalizada"/> valem só os <see cref="Apoios"/>.</summary>
    public Vinculacao Vinculacao { get; set; } = Vinculacao.Balanco;
    /// <summary>Apoios a mais (travamentos intermediários, molas do pórtico) ou todos, na vinculação personalizada.</summary>
    public List<ApoioPilar> Apoios { get; } = new List<ApoioPilar>();
    /// <summary>Cargas de cálculo (ELU) da combinação.</summary>
    public List<CargaPilar> Cargas { get; } = new List<CargaPilar>();
    /// <summary>Peso próprio de cálculo, distribuído (kN/cm); entra nos nós.</summary>
    public double PesoProprio { get; set; }
    /// <summary>Forças horizontais distribuídas de cálculo (kN/cm).</summary>
    public double QyDistribuida { get; set; }
    public double QzDistribuida { get; set; }
    /// <summary>Número de elementos da barra.</summary>
    public int Segmentos { get; set; } = 60;
    /// <summary>Faixas da seção em fibras na deformabilidade (50 = referência; menos faixas, mais rápido).</summary>
    public int Faixas { get; set; } = 50;
    /// <summary>
    /// Desistência rápida quando não há equilíbrio (busca de armadura): o incremento de carga não é dividido abaixo de 5 % e o Newton
    /// para em 25 iterações. Quando converge, o resultado é o mesmo do modo normal.
    /// </summary>
    public bool DesistirCedo { get; set; }
    /// <summary>
    /// θ1 (rad) da imperfeição local em cada direção (NBR 6118 11.3.3.4.2): no trecho em balanço acima do último travamento,
    /// desaprumo θ1·(x − x0); em cada trecho entre travamentos, falta de retilineidade senoidal com flecha θ1·ℓ/2 no meio.
    /// </summary>
    public double Theta1Y { get; set; }
    public double Theta1Z { get; set; }
    /// <summary>Formulação com γf3 (15.3.1): 2ª ordem com as cargas divididas por γf3, efeitos multiplicados por γf3.</summary>
    public bool UsarGamaF3 { get; set; }
    public double GamaF3 { get; set; } = 1.1;
    /// <summary>Coeficiente de fluência φ; 0 = sem fluência. Com φ &gt; 0, informar os esforços da combinação quase permanente.</summary>
    public double Fi { get; set; }
    /// <summary>Força normal (kN) e momentos (kN·cm) da combinação quase permanente (15.8.4).</summary>
    public double NSg { get; set; }
    public double MSgY { get; set; }
    public double MSgZ { get; set; }
    /// <summary>αE do módulo de elasticidade (8.2.8): 1,2 basalto e diabásio; 1,0 granito e gnaisse; 0,9 calcário; 0,7 arenito.</summary>
    public double AlfaE { get; set; } = 1.0;
    /// <summary>Verificar a resistência (17.2, 0,85·fcd) nas seções críticas.</summary>
    public bool VerificarResistencia { get; set; } = true;

    /// <summary>Apoios efetivos: os da vinculação pronta mais os da lista (na personalizada, só a lista; sem base, base engastada).</summary>
    public List<ApoioPilar> ApoiosEfetivos()
    {
        var l = new List<ApoioPilar>();
        ApoioPilar Base(Vinculo giro) => new ApoioPilar { X = 0, DeslY = Vinculo.Fixo, DeslZ = Vinculo.Fixo, GiroMy = giro, GiroMz = giro, Nome = "base" };
        ApoioPilar Topo(Vinculo giro) => new ApoioPilar { X = L, DeslY = Vinculo.Fixo, DeslZ = Vinculo.Fixo, GiroMy = giro, GiroMz = giro, Nome = "topo" };
        switch (Vinculacao)
        {
            case Vinculacao.Balanco: l.Add(Base(Vinculo.Fixo)); break;
            case Vinculacao.Biapoiado: l.Add(Base(Vinculo.Livre)); l.Add(Topo(Vinculo.Livre)); break;
            case Vinculacao.EngasteApoio: l.Add(Base(Vinculo.Fixo)); l.Add(Topo(Vinculo.Livre)); break;
            case Vinculacao.BiEngastado: l.Add(Base(Vinculo.Fixo)); l.Add(Topo(Vinculo.Fixo)); break;
        }
        l.AddRange(Apoios);
        if (!l.Any(a => a.X <= 1e-9)) l.Insert(0, Base(Vinculo.Fixo));
        // a base nunca desloca lateralmente
        foreach (var a in l.Where(a => a.X <= 1e-9)) { a.DeslY = Vinculo.Fixo; a.DeslZ = Vinculo.Fixo; }
        return l.OrderBy(a => a.X).ToList();
    }
}

/// <summary>Resultado numa seção (nó) da barra. Unidades: kN, kN·cm, cm, 1/cm.</summary>
public sealed class SecaoMetodoGeral
{
    public double X { get; set; }
    public double N { get; set; }
    /// <summary>Momentos de 1ª ordem (mesmos apoios e materiais, sem P-Δ nem imperfeições).</summary>
    public double My1 { get; set; }
    public double Mz1 { get; set; }
    /// <summary>Momentos totais (1ª + 2ª ordem, com imperfeição e fluência), já multiplicados por γf3 quando for o caso.</summary>
    public double MyTot { get; set; }
    public double MzTot { get; set; }
    /// <summary>Cortantes totais (derivada dos momentos totais).</summary>
    public double Vy { get; set; }
    public double Vz { get; set; }
    /// <summary>Curvaturas (1/cm): κy liga-se a My (deslocamento w, em z), κz a Mz (deslocamento v, em y).</summary>
    public double Ky { get; set; }
    public double Kz { get; set; }
    /// <summary>Deslocamentos por deformação (cm), sem a imperfeição inicial.</summary>
    public double V { get; set; }
    public double W { get; set; }
    /// <summary>Maior encurtamento do concreto e maior alongamento do aço na deformabilidade (positivos).</summary>
    public double EpsConcreto { get; set; }
    public double EpsAco { get; set; }
    /// <summary>|Md|/|MRd| (17.2) na direção do momento total; NaN onde não verificado.</summary>
    public double Aproveitamento { get; set; } = double.NaN;
}

/// <summary>Reação de um apoio (kN, kN·cm), com os efeitos de 2ª ordem: é a força que o travamento precisa resistir.</summary>
public sealed class ReacaoApoio
{
    public double X { get; set; }
    public string Nome { get; set; }
    public double Ry { get; set; }
    public double Rz { get; set; }
    public double My { get; set; }
    public double Mz { get; set; }
}

public sealed class ResultadoMetodoGeral
{
    /// <summary>Equilíbrio encontrado (sem perda de estabilidade nem esgotamento das seções na deformabilidade).</summary>
    public bool Convergiu { get; set; }
    public string Falha { get; set; }
    /// <summary>Fração das cargas de cálculo em que houve equilíbrio (1 quando convergiu).</summary>
    public double FatorCarga { get; set; }
    public int Iteracoes { get; set; }
    public List<SecaoMetodoGeral> Secoes { get; } = new List<SecaoMetodoGeral>();
    public List<ReacaoApoio> Reacoes { get; } = new List<ReacaoApoio>();
    /// <summary>Maior esbeltez por direção, com o le de cada trecho (balanço acima do último travamento: 2ℓ; entre travamentos: ℓ).</summary>
    public double LambdaY { get; set; }
    public double LambdaZ { get; set; }
    /// <summary>Maior excentricidade de fluência (15.8.4) por direção, cm.</summary>
    public double EccZ { get; set; }
    public double EccY { get; set; }
    public double AproveitamentoMax => Secoes.Where(s => !double.IsNaN(s.Aproveitamento)).Select(s => s.Aproveitamento).DefaultIfEmpty(double.NaN).Max();
    public SecaoMetodoGeral Base => Secoes.FirstOrDefault();
    public SecaoMetodoGeral Topo => Secoes.LastOrDefault();
    /// <summary>Seção mais próxima da altura x.</summary>
    public SecaoMetodoGeral Em(double x) => Secoes.OrderBy(s => Math.Abs(s.X - x)).FirstOrDefault();
    public List<string> Avisos { get; } = new List<string>();
}

/// <summary>
/// Método geral da 2ª ordem local (NBR 6118:2023, 15.8.3.2) para o pilar com qualquer vinculação — balanço, biapoiado,
/// engaste-apoio, biengastado ou apoios dados (travamentos por nível, fixos ou por mola, giro da base engastado, rotulado ou
/// semirrígido) —, em flexão composta oblíqua. Barra em elementos de Hermite (deslocamento cúbico) com 3 pontos de Gauss; em cada
/// ponto, momentos e rigidez tangente saem da seção real (fibras de concreto com a parábola-retângulo de pico 1,10·fcd, que já
/// inclui o efeito Rüsch, e aço elastoplástico com fyd — 15.3) para a força normal do ponto; a não linearidade geométrica entra
/// pela matriz geométrica de cada elemento (P-Δ). As cargas sobem em incrementos, com Newton em cada um; a imperfeição local e a
/// fluência de 15.8.4 entram como deformada inicial sem tensão. Sem equilíbrio (Newton sem convergir no menor incremento, matriz
/// tangente que deixa de ser positiva definida ou seção além de εcu ou de 10 ‰ no aço) = perda de estabilidade ou esgotamento,
/// com a fração da carga alcançada. A resistência (17.2) é verificada depois, com 0,85·fcd, nas seções críticas. Opção da
/// formulação com γf3 (15.3.1). As reações dos apoios saem com a 2ª ordem (forças nos travamentos).
/// </summary>
public static class MetodoGeral
{
    private const double EpsSuLimite = 0.010;

    // ------------------------------------------------------------------ seção: esforços × deformações

    /// <summary>Estado de deformação da seção: ε(y, z) = ε0 + κy·z + κz·y (compressão positiva; y, z em relação ao CG).</summary>
    internal struct Deformacao
    {
        public double E0, Ky, Kz;
    }

    internal sealed class SecaoDeformavel
    {
        public readonly FlexoCompressaoObliqua.Fibras F;
        public readonly double EpsCu;
        public SecaoDeformavel(SecaoArmada s, double fatorPico = 1.10, int faixas = 50)
        {
            F = FlexoCompressaoObliqua.Montar(s, Math.Max(8, faixas), fatorPico);
            double fck = s.FckMPa;
            EpsCu = fck <= 50 ? 0.0035 : (2.6 + 35 * Math.Pow((90 - fck) / 100, 4)) / 1000;
        }

        private double DSc(double e)
        {
            if (e <= 0 || e >= F.Ec2) return 0;
            return F.N * F.Fcd / F.Ec2 * Math.Pow(1 - e / F.Ec2, F.N - 1);
        }

        /// <summary>Esforços (N, My, Mz) e a matriz tangente 3×3 para a deformação d.</summary>
        public (double N, double My, double Mz) Esforcos(Deformacao d, double[,] k = null)
        {
            double n = 0, my = 0, mz = 0;
            if (k != null) Array.Clear(k, 0, 9);
            for (int i = 0; i < F.A.Length; i++)
            {
                double y = F.Y[i], z = F.Z[i], e = d.E0 + d.Ky * z + d.Kz * y;
                if (e <= 0) continue;
                double s = FlexoCompressaoObliqua.Sc(F, e), a = F.A[i];
                double fo = s * a; n += fo; my += fo * z; mz += fo * y;
                if (k != null) Somar(k, DSc(e) * a, y, z);
            }
            for (int i = 0; i < F.Bas.Length; i++)
            {
                double y = F.By[i], z = F.Bz[i], e = d.E0 + d.Ky * z + d.Kz * y, a = F.Bas[i];
                double ss = F.Es * e, et = F.Es;
                if (ss > F.Fyd) { ss = F.Fyd; et = 0; } else if (ss < -F.Fyd) { ss = -F.Fyd; et = 0; }
                double s = ss - FlexoCompressaoObliqua.Sc(F, e);
                double fo = s * a; n += fo; my += fo * z; mz += fo * y;
                if (k != null) Somar(k, (et - DSc(e)) * a, y, z);
            }
            // cordoalhas: tração = εpnd − ε; força (compressão +) = −σp − σc do concreto deslocado
            for (int i = 0; i < F.Pa.Length; i++)
            {
                double y = F.Py[i], z = F.Pz[i], e = d.E0 + d.Ky * z + d.Kz * y, a = F.Pa[i], et = F.Pe0[i] - e;
                double sp = FlexoCompressaoObliqua.Sp(F, et), epy = F.Fpyd / F.Ep;
                double dsp = et <= epy ? F.Ep : et < 0.035 ? (F.Fptd - F.Fpyd) / (0.035 - epy) : 0;
                double fo = (-sp - FlexoCompressaoObliqua.Sc(F, e)) * a; n += fo; my += fo * z; mz += fo * y;
                if (k != null) Somar(k, (dsp - DSc(e)) * a, y, z);
            }
            return (n, my, mz);
        }

        private static void Somar(double[,] k, double ea, double y, double z)
        {
            k[0, 0] += ea; k[0, 1] += ea * z; k[0, 2] += ea * y;
            k[1, 1] += ea * z * z; k[1, 2] += ea * z * y; k[2, 2] += ea * y * y;
            k[1, 0] = k[0, 1]; k[2, 0] = k[0, 2]; k[2, 1] = k[1, 2];
        }

        /// <summary>Deformações extremas: maior encurtamento do concreto (nos vértices) e maior alongamento das barras.</summary>
        public (double Ec, double Es) Extremos(Deformacao d)
        {
            double ec = double.MinValue, es = 0;
            for (int i = 0; i < F.Vy.Length; i++) ec = Math.Max(ec, d.E0 + d.Ky * F.Vz[i] + d.Kz * F.Vy[i]);
            for (int i = 0; i < F.Bas.Length; i++) es = Math.Max(es, -(d.E0 + d.Ky * F.Bz[i] + d.Kz * F.By[i]));
            // nas cordoalhas, o acréscimo de alongamento além do pré-alongamento (17.2.2: 10 ‰)
            for (int i = 0; i < F.Pa.Length; i++) es = Math.Max(es, -(d.E0 + d.Ky * F.Pz[i] + d.Kz * F.Py[i]));
            return (ec, es);
        }

        /// <summary>
        /// Deformação que equilibra (n, my, mz), por Newton com a tangente e busca linear, a partir de <paramref name="d"/>.
        /// Falso se não houver equilíbrio dentro dos limites de deformação (εcu no concreto, 10 ‰ no aço).
        /// </summary>
        public bool Resolver(double n, double my, double mz, ref Deformacao d)
        {
            var k = new double[3, 3];
            double escN = Math.Max(1, Math.Abs(n)), escM = Math.Max(1, Math.Sqrt(my * my + mz * mz)) + escN;
            for (int it = 0; it < 80; it++)
            {
                var r = Esforcos(d, k);
                double r0 = n - r.N, r1 = my - r.My, r2 = mz - r.Mz;
                double erro = Math.Abs(r0) / escN + (Math.Abs(r1) + Math.Abs(r2)) / escM;
                if (erro < 1e-7)
                {
                    var x = Extremos(d);
                    return x.Ec <= EpsCu * 1.0001 && x.Es <= EpsSuLimite * 1.0001;
                }
                // regularização mínima: a tangente pode ficar quase singular no patamar
                double reg = 1e-9 * (k[0, 0] + 1);
                k[0, 0] += reg; k[1, 1] += reg * 100; k[2, 2] += reg * 100;
                if (!Resolver3(k, r0, r1, r2, out var dx)) return false;
                // busca linear pela norma do resíduo
                double passo = 1, erro0 = erro;
                var tent = d;
                for (int b = 0; b < 25; b++)
                {
                    tent = new Deformacao { E0 = d.E0 + passo * dx[0], Ky = d.Ky + passo * dx[1], Kz = d.Kz + passo * dx[2] };
                    var rt = Esforcos(tent);
                    double et = Math.Abs(n - rt.N) / escN + (Math.Abs(my - rt.My) + Math.Abs(mz - rt.Mz)) / escM;
                    if (et < erro0) break;
                    passo *= 0.5;
                }
                d = tent;
                if (Math.Abs(d.E0) > 0.1 || Math.Abs(d.Ky) > 0.01 || Math.Abs(d.Kz) > 0.01) return false;
            }
            return false;
        }

        private static bool Resolver3(double[,] a, double b0, double b1, double b2, out double[] x)
        {
            x = new double[3];
            double det = a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0])
                       + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
            if (Math.Abs(det) < 1e-300 || double.IsNaN(det)) return false;
            x[0] = (b0 * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (b1 * a[2, 2] - a[1, 2] * b2) + a[0, 2] * (b1 * a[2, 1] - a[1, 1] * b2)) / det;
            x[1] = (a[0, 0] * (b1 * a[2, 2] - a[1, 2] * b2) - b0 * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0]) + a[0, 2] * (a[1, 0] * b2 - b1 * a[2, 0])) / det;
            x[2] = (a[0, 0] * (a[1, 1] * b2 - b1 * a[2, 1]) - a[0, 1] * (a[1, 0] * b2 - b1 * a[2, 0]) + b0 * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0])) / det;
            return true;
        }

        /// <summary>Área e inércias do concreto bruto (cm², cm⁴) em relação ao CG: Iy = Σ A·z², Iz = Σ A·y².</summary>
        public (double A, double Iy, double Iz) Bruto()
        {
            double a = 0, iy = 0, iz = 0;
            for (int i = 0; i < F.A.Length; i++) { a += F.A[i]; iy += F.A[i] * F.Z[i] * F.Z[i]; iz += F.A[i] * F.Y[i] * F.Y[i]; }
            return (a, iy, iz);
        }
    }

    /// <summary>Relação momento-curvatura (15.3.1) para N fixo, numa direção (θ = 0: My; θ = 90°: Mz): pontos (κ, M) até o esgotamento.</summary>
    public static List<(double Kappa, double M)> MomentoCurvatura(SecaoArmada s, double n, double anguloGraus = 0, int pontos = 40, double fatorPico = 1.10)
    {
        var sec = new SecaoDeformavel(s, fatorPico);
        double c = Math.Cos(anguloGraus * Math.PI / 180), sn = Math.Sin(anguloGraus * Math.PI / 180);
        var l = new List<(double, double)> { (0, 0) };
        var d = new Deformacao();
        if (!sec.Resolver(n, 0, 0, ref d)) return l;
        // sobe o momento em passos de ~MRd/pontos até não haver solução; perto do fim o passo é dividido ao meio
        var mrd = FlexoCompressaoObliqua.Resistente(s, n, anguloGraus * Math.PI / 180);
        double mEst = mrd == null ? Math.Max(1, Math.Abs(n)) * 10 : Math.Sqrt(mrd.Value.My * mrd.Value.My + mrd.Value.Mz * mrd.Value.Mz);
        double m = 0, passo = Math.Max(1e-3, 1.3 * mEst / pontos);
        var ult = d;
        for (int i = 0; i < 400; i++)
        {
            var t = ult;
            if (sec.Resolver(n, (m + passo) * c, (m + passo) * sn, ref t))
            {
                m += passo; ult = t;
                l.Add((c * t.Ky + sn * t.Kz, m));
            }
            else if (passo < 1e-3 * Math.Max(1, m)) break;
            else passo *= 0.5;
        }
        return l;
    }

    // ------------------------------------------------------------------ seção dada a curvatura

    /// <summary>
    /// Para N e as curvaturas (κy, κz) dados: acha ε0 (Newton com salvaguarda por bisseção — N interno não decresce com ε0) e
    /// devolve os momentos e a rigidez tangente à flexão condensada (2×2) na força normal constante. Falso se a seção não
    /// equilibra N com essas curvaturas.
    /// </summary>
    private static bool PorCurvatura(SecaoDeformavel sec, double n, double ky, double kz, ref double e0,
        out double my, out double mz, out double kyy, out double kyz, out double kzz)
    {
        my = mz = kyy = kyz = kzz = 0;
        var k = new double[3, 3];
        double lo = -0.05, hi = 0.05;
        if (sec.Esforcos(new Deformacao { E0 = hi, Ky = ky, Kz = kz }).N < n) return false;
        if (sec.Esforcos(new Deformacao { E0 = lo, Ky = ky, Kz = kz }).N > n) return false;
        double x = e0 > lo && e0 < hi ? e0 : 0, tol = 1e-9 * Math.Max(1, Math.Abs(n));
        (double N, double My, double Mz) r = default;
        for (int it = 0; it < 100; it++)
        {
            r = sec.Esforcos(new Deformacao { E0 = x, Ky = ky, Kz = kz }, k);
            double res = r.N - n;
            if (Math.Abs(res) < tol) break;
            if (res > 0) hi = x; else lo = x;
            double nx = k[0, 0] > 1e-12 ? x - res / k[0, 0] : double.NaN;
            if (double.IsNaN(nx) || nx <= lo || nx >= hi) nx = 0.5 * (lo + hi);
            x = nx;
            if (hi - lo < 1e-14) { r = sec.Esforcos(new Deformacao { E0 = x, Ky = ky, Kz = kz }, k); break; }
        }
        e0 = x; my = r.My; mz = r.Mz;
        if (k[0, 0] > 1e-12)
        {
            kyy = k[1, 1] - k[0, 1] * k[0, 1] / k[0, 0];
            kyz = k[1, 2] - k[0, 1] * k[0, 2] / k[0, 0];
            kzz = k[2, 2] - k[0, 2] * k[0, 2] / k[0, 0];
        }
        else { kyy = k[1, 1]; kyz = k[1, 2]; kzz = k[2, 2]; }
        return true;
    }

    // ------------------------------------------------------------------ barra

    private static readonly double[] GaussXi = { 0.5 - 0.5 * Math.Sqrt(0.6), 0.5, 0.5 + 0.5 * Math.Sqrt(0.6) };
    private static readonly double[] GaussW = { 5.0 / 18, 8.0 / 18, 5.0 / 18 };

    /// <summary>Derivadas segundas das funções de Hermite (deslocamento, giro, deslocamento, giro) em ξ, para o comprimento h.</summary>
    private static void B(double xi, double h, double[] b)
    {
        b[0] = (-6 + 12 * xi) / (h * h); b[1] = (-4 + 6 * xi) / h; b[2] = (6 - 12 * xi) / (h * h); b[3] = (-2 + 6 * xi) / h;
    }

    /// <summary>Modelo montado: nós, elementos, cargas nodais, normais, graus de liberdade presos e molas.</summary>
    private sealed class Modelo
    {
        public double[] X;               // nós
        public double[] NElem;           // normal de cada elemento (cargas no topo do elemento e acima), compressão +
        public double[] NNo;             // normal logo abaixo de cada nó
        public double[] F;               // cargas nodais (gl: 4j = w, 4j+1 = θ (My), 4j+2 = v, 4j+3 = ψ (Mz))
        public double[] U0;              // deformada inicial (imperfeição + fluência), mesmos gl
        public bool[] Preso;
        public double[] Mola;
        public List<(ApoioPilar Apoio, int No)> Apoios = new List<(ApoioPilar, int)>();
        public List<int> NosDeCarga = new List<int>();
        public int Nos => X.Length;
        public int Gl => 4 * X.Length;
    }

    private static Modelo Montar(EntradaMetodoGeral e, List<ApoioPilar> apoios, List<CargaPilar> cargas, double ppD, double qyD, double qzD)
    {
        var m = new Modelo();
        int alvo = Math.Max(4, e.Segmentos);
        var xs = Enumerable.Range(0, alvo + 1).Select(j => e.L * j / alvo).ToList();
        xs.AddRange(cargas.Select(c => Math.Max(0, Math.Min(e.L, c.X))));
        xs.AddRange(apoios.Select(a => Math.Max(0, Math.Min(e.L, a.X))));
        xs.Sort();
        var nos = new List<double>();
        foreach (var x in xs) if (nos.Count == 0 || x - nos[nos.Count - 1] > 1e-6 * e.L) nos.Add(x);
        m.X = nos.ToArray();
        int nn = m.Nos, ne = nn - 1;
        int No(double x) { int b = 0; double d = double.MaxValue; for (int j = 0; j < nn; j++) { double dd = Math.Abs(m.X[j] - x); if (dd < d) { d = dd; b = j; } } return b; }
        m.F = new double[m.Gl]; m.U0 = new double[m.Gl]; m.Preso = new bool[m.Gl]; m.Mola = new double[m.Gl];
        var nVert = new double[nn];
        foreach (var c in cargas)
        {
            int j = No(c.X);
            nVert[j] += c.N;
            m.F[4 * j] += c.Hz; m.F[4 * j + 1] += c.My + c.N * c.Ez; m.F[4 * j + 2] += c.Hy; m.F[4 * j + 3] += c.Mz + c.N * c.Ey;
            if (!m.NosDeCarga.Contains(j)) m.NosDeCarga.Add(j);
        }
        // distribuídas: metade de cada elemento em cada nó (a metade de baixo do primeiro vai direto à base)
        for (int i = 0; i < ne; i++)
        {
            double h = m.X[i + 1] - m.X[i];
            foreach (int j in new[] { i, i + 1 })
            {
                nVert[j] += ppD * h / 2;
                m.F[4 * j] += qzD * h / 2; m.F[4 * j + 2] += qyD * h / 2;
            }
        }
        m.NElem = new double[ne]; m.NNo = new double[nn];
        for (int j = nn - 1; j >= 0; j--) m.NNo[j] = nVert[j] + (j < nn - 1 ? m.NNo[j + 1] : 0);
        for (int i = 0; i < ne; i++) m.NElem[i] = m.NNo[i + 1];
        foreach (var a in apoios)
        {
            int j = No(a.X);
            m.Apoios.Add((a, j));
            void Aplicar(Vinculo v, double k, int g) { if (v == Vinculo.Fixo) m.Preso[g] = true; else if (v == Vinculo.Mola && k > 0) m.Mola[g] += k; }
            Aplicar(a.DeslZ, a.KZ, 4 * j); Aplicar(a.GiroMy, a.KGiroMy, 4 * j + 1);
            Aplicar(a.DeslY, a.KY, 4 * j + 2); Aplicar(a.GiroMz, a.KGiroMz, 4 * j + 3);
        }
        return m;
    }

    /// <summary>
    /// Trechos de uma direção para a imperfeição, a fluência e a esbeltez: entre travamentos fixos (ℓ, contraventado) e o trecho
    /// em balanço acima do último travamento, quando o topo não é travado (2ℓ).
    /// </summary>
    private static List<(double X0, double X1, bool Balanco)> Trechos(List<ApoioPilar> apoios, double l, bool direcaoZ)
    {
        var trav = apoios.Where(a => (direcaoZ ? a.DeslZ : a.DeslY) == Vinculo.Fixo).Select(a => a.X).Distinct().OrderBy(x => x).ToList();
        var t = new List<(double, double, bool)>();
        for (int i = 0; i + 1 < trav.Count; i++) if (trav[i + 1] - trav[i] > 1e-6) t.Add((trav[i], trav[i + 1], false));
        double ult = trav.Count > 0 ? trav[trav.Count - 1] : 0;
        if (l - ult > 1e-6) t.Add((ult, l, true));
        return t;
    }

    /// <summary>Soma à deformada inicial a forma de cada trecho: desaprumo no balanço, senoide entre travamentos (amplitude no meio).</summary>
    private static void SomarForma(Modelo m, List<(double X0, double X1, bool Balanco)> trechos, Func<(double X0, double X1, bool Balanco), double> amplitude, int gl)
    {
        foreach (var t in trechos)
        {
            double a = amplitude(t), l = t.X1 - t.X0;
            if (a == 0) continue;
            for (int j = 0; j < m.Nos; j++)
            {
                double x = m.X[j];
                if (x < t.X0 - 1e-9 || x > t.X1 + 1e-9) continue;
                double s = (x - t.X0) / l;
                if (t.Balanco) { m.U0[4 * j + gl] += a * s; m.U0[4 * j + gl + 1] += a / l; }
                else
                {
                    // nos nós comuns a dois trechos a senoide vale zero; o giro fica com o trecho em que o nó é interno ou o de baixo
                    m.U0[4 * j + gl] += a * Math.Sin(Math.PI * s);
                    if (x < t.X1 - 1e-9) m.U0[4 * j + gl + 1] += a * Math.PI / l * Math.Cos(Math.PI * s);
                }
            }
        }
    }

    /// <summary>Estado montado num deslocamento: resíduo, tangente e forças internas dos elementos (para reações e momentos).</summary>
    private sealed class Estado
    {
        public double[] R, Fint;
        public double[,] K;
        public double[][] E0;     // ε0 em cada ponto de Gauss (partida do próximo Newton)
        public bool SecaoFalhou;
    }

    private static Estado Avaliar(Modelo m, SecaoDeformavel sec, double[] u, double lam, bool geometria, Estado ant)
    {
        int gl = m.Gl, ne = m.Nos - 1;
        var st = new Estado { R = new double[gl], Fint = new double[gl], K = new double[gl, gl], E0 = new double[ne][] };
        var b = new double[4];
        int[] iw = new int[4], iv = new int[4];
        for (int el = 0; el < ne; el++)
        {
            double h = m.X[el + 1] - m.X[el], n = lam * m.NElem[el];
            int j = el;
            iw[0] = 4 * j; iw[1] = 4 * j + 1; iw[2] = 4 * j + 4; iw[3] = 4 * j + 5;
            iv[0] = 4 * j + 2; iv[1] = 4 * j + 3; iv[2] = 4 * j + 6; iv[3] = 4 * j + 7;
            st.E0[el] = new double[3];
            for (int g = 0; g < 3; g++)
            {
                B(GaussXi[g], h, b);
                double ky = 0, kz = 0;
                for (int a = 0; a < 4; a++) { ky += b[a] * u[iw[a]]; kz += b[a] * u[iv[a]]; }
                double e0 = ant?.E0[el][g] ?? 0;
                if (!PorCurvatura(sec, n, ky, kz, ref e0, out var my, out var mz, out var kyy, out var kyz, out var kzz))
                {
                    st.SecaoFalhou = true; return st;
                }
                st.E0[el][g] = e0;
                double w = GaussW[g] * h;
                for (int a = 0; a < 4; a++)
                {
                    st.Fint[iw[a]] += w * b[a] * my; st.Fint[iv[a]] += w * b[a] * mz;
                    for (int c = 0; c < 4; c++)
                    {
                        st.K[iw[a], iw[c]] += w * b[a] * kyy * b[c];
                        st.K[iv[a], iv[c]] += w * b[a] * kzz * b[c];
                        st.K[iw[a], iv[c]] += w * b[a] * kyz * b[c];
                        st.K[iv[a], iw[c]] += w * b[a] * kyz * b[c];
                    }
                }
            }
            if (!geometria || n == 0) continue;
            // matriz geométrica (compressão n > 0 tira rigidez): −n/(30h)·G, nos dois planos, sobre u + u0
            double f = -n / (30 * h);
            double[,] G = { { 36, 3 * h, -36, 3 * h }, { 3 * h, 4 * h * h, -3 * h, -h * h }, { -36, -3 * h, 36, -3 * h }, { 3 * h, -h * h, -3 * h, 4 * h * h } };
            foreach (var idx in new[] { iw, iv })
                for (int a = 0; a < 4; a++)
                    for (int c = 0; c < 4; c++)
                    {
                        double kg = f * G[a, c];
                        st.K[idx[a], idx[c]] += kg;
                        st.Fint[idx[a]] += kg * (u[idx[c]] + m.U0[idx[c]]);
                    }
        }
        for (int i = 0; i < gl; i++)
        {
            st.Fint[i] += m.Mola[i] * u[i];
            st.K[i, i] += m.Mola[i];
            st.R[i] = lam * m.F[i] - st.Fint[i];
        }
        for (int i = 0; i < gl; i++)
            if (m.Preso[i])
            {
                st.R[i] = 0;
                for (int c = 0; c < gl; c++) { st.K[i, c] = 0; st.K[c, i] = 0; }
                st.K[i, i] = 1;
            }
        return st;
    }

    /// <summary>LDLᵀ em banda (meia largura 7); devolve falso se algum pivô não for positivo (perda de estabilidade).</summary>
    private static bool ResolverBanda(double[,] k, double[] r, out double[] x)
    {
        int n = r.Length, bw = 7;
        var l = new double[n, n];
        var d = new double[n];
        x = null;
        for (int j = 0; j < n; j++)
        {
            double s = k[j, j];
            for (int q = Math.Max(0, j - bw); q < j; q++) s -= l[j, q] * l[j, q] * d[q];
            if (!(s > 1e-12 * Math.Max(1, Math.Abs(k[j, j])))) return false;
            d[j] = s;
            for (int i = j + 1; i <= Math.Min(n - 1, j + bw); i++)
            {
                double t = k[i, j];
                for (int q = Math.Max(0, i - bw); q < j; q++) t -= l[i, q] * l[j, q] * d[q];
                l[i, j] = t / s;
            }
        }
        var y = new double[n];
        for (int i = 0; i < n; i++) { double t = r[i]; for (int q = Math.Max(0, i - bw); q < i; q++) t -= l[i, q] * y[q]; y[i] = t; }
        x = new double[n];
        for (int i = n - 1; i >= 0; i--) { double t = y[i] / d[i]; for (int q = i + 1; q <= Math.Min(n - 1, i + bw); q++) t -= l[q, i] * x[q]; x[i] = t; }
        return true;
    }

    /// <summary>Incrementos de carga com Newton; devolve a fração alcançada (1 = toda a carga) e o deslocamento.</summary>
    private static (double Lam, double[] U, Estado St, int Iter, string Falha) Resolver(Modelo m, SecaoDeformavel sec, bool geometria, double l, bool cedo = false)
    {
        var u = new double[m.Gl];
        double lam = 0, dlam = 0.25;
        Estado ult = null;
        int total = 0;
        string falha = null;
        while (lam < 1 - 1e-12)
        {
            double alvo = Math.Min(1, lam + dlam);
            var ut = (double[])u.Clone();
            Estado st = ult;
            bool ok = false;
            for (int it = 0; it < (cedo ? 25 : 60); it++)
            {
                total++;
                st = Avaliar(m, sec, ut, alvo, geometria, st);
                if (st.SecaoFalhou) { falha = "seção sem equilíbrio da força normal"; break; }
                if (!ResolverBanda(st.K, st.R, out var du)) { falha = "matriz tangente não positiva (instabilidade)"; break; }
                double maxDu = 0;
                for (int i = 0; i < du.Length; i++) { ut[i] += du[i]; maxDu = Math.Max(maxDu, Math.Abs(du[i]) * (i % 2 == 1 ? l : 1)); }
                if (maxDu > l) { falha = "deslocamentos crescendo sem limite"; break; }
                if (maxDu < 1e-9 * l) { ok = true; break; }
            }
            if (ok)
            {
                // confere o estado final (resíduo e pivôs positivos)
                st = Avaliar(m, sec, ut, alvo, geometria, st);
                if (!st.SecaoFalhou && ResolverBanda(st.K, st.R, out _))
                {
                    u = ut; lam = alvo; ult = st; falha = null;
                    dlam = Math.Min(0.5, dlam * 1.5);
                    continue;
                }
                falha = "equilíbrio instável";
            }
            dlam /= 2;
            if (dlam < (cedo ? 0.05 : 2e-3)) break;
        }
        return (lam, u, ult, total, lam >= 1 - 1e-12 ? null : falha ?? "sem convergência");
    }

    public static ResultadoMetodoGeral Calcular(EntradaMetodoGeral e)
    {
        if (e?.Secao?.Concreto == null) throw new ArgumentException("Seção não informada.");
        if (e.L <= 0) throw new ArgumentException("Comprimento do pilar deve ser positivo.");
        double gf3 = e.UsarGamaF3 ? e.GamaF3 : 1.0;
        var r = new ResultadoMetodoGeral();
        var sec = new SecaoDeformavel(e.Secao, 1.10, e.Faixas);
        var (ac, iy, iz) = sec.Bruto();
        var apoios = e.ApoiosEfetivos();
        var cargas = e.Cargas.Where(c => c.X >= -1e-9 && c.X <= e.L + 1e-6)
            .Select(c => new CargaPilar { X = c.X, N = c.N / gf3, Hy = c.Hy / gf3, Hz = c.Hz / gf3, My = c.My / gf3, Mz = c.Mz / gf3, Ey = c.Ey, Ez = c.Ez, Nome = c.Nome })
            .ToList();
        var m = Montar(e, apoios, cargas, e.PesoProprio / gf3, e.QyDistribuida / gf3, e.QzDistribuida / gf3);

        // sem nenhuma restrição lateral ou de giro numa direção, a barra é um mecanismo
        bool Mecanismo(int gd, int gg) => !Enumerable.Range(0, m.Nos).Any(j => m.Preso[4 * j + gg] || m.Mola[4 * j + gg] > 0)
            && Enumerable.Range(0, m.Nos).Count(j => m.Preso[4 * j + gd] || m.Mola[4 * j + gd] > 0) < 2;
        if (Mecanismo(0, 1) || Mecanismo(2, 3)) { r.Falha = "Vinculação insuficiente: o pilar é um mecanismo (precisa de engaste ou de dois apoios por direção)."; return r; }

        // esbeltez por trecho e direção
        var trZ = Trechos(apoios, e.L, true); var trY = Trechos(apoios, e.L, false);
        double Le((double X0, double X1, bool Balanco) t) => (t.Balanco ? 2 : 1) * (t.X1 - t.X0);
        r.LambdaZ = trZ.Select(t => Le(t) / Math.Sqrt(iy / ac)).DefaultIfEmpty(0).Max();
        r.LambdaY = trY.Select(t => Le(t) / Math.Sqrt(iz / ac)).DefaultIfEmpty(0).Max();
        if (Math.Max(r.LambdaY, r.LambdaZ) > 200)
            r.Avisos.Add($"λ = {Math.Max(r.LambdaY, r.LambdaZ):0} > 200 (NBR 6118 15.8.1): fora do limite da norma para pilares.");

        // imperfeição local: desaprumo no balanço (θ1·ℓ no topo do trecho), falta de retilineidade entre travamentos (θ1·ℓ/2)
        SomarForma(m, trZ, t => e.Theta1Z * (t.Balanco ? 1 : 0.5) * (t.X1 - t.X0), 0);
        SomarForma(m, trY, t => e.Theta1Y * (t.Balanco ? 1 : 0.5) * (t.X1 - t.X0), 2);
        // fluência (15.8.4) como deformada inicial a mais, por trecho
        if (e.Fi > 0)
        {
            if (e.NSg <= 0) r.Avisos.Add("Fluência pedida sem NSg (combinação quase permanente): não considerada.");
            else
            {
                double eci = e.AlfaE * 5600 * Math.Sqrt(e.Secao.FckMPa) / 10, nsg = e.NSg;
                bool estavel = true;
                double Ecc((double X0, double X1, bool Balanco) t, double msg, double ic, double theta)
                {
                    double le = Le(t), ne = 10 * eci * ic / (le * le);
                    if (nsg >= ne) { estavel = false; return 0; }
                    double ea = theta * (t.Balanco ? 1 : 0.5) * (t.X1 - t.X0);
                    return (Math.Abs(msg) / nsg + Math.Abs(ea)) * (Math.Exp(e.Fi * nsg / (ne - nsg)) - 1) * (msg < 0 ? -1 : 1);
                }
                SomarForma(m, trZ, t => { double v = Ecc(t, e.MSgY, iy, e.Theta1Z); r.EccZ = Math.Max(r.EccZ, Math.Abs(v)); return v; }, 0);
                SomarForma(m, trY, t => { double v = Ecc(t, e.MSgZ, iz, e.Theta1Y); r.EccY = Math.Max(r.EccY, Math.Abs(v)); return v; }, 2);
                if (!estavel) { r.Falha = "NSg ≥ Ne num trecho: perda de estabilidade pela fluência (15.8.4)."; return r; }
            }
        }

        // 1ª ordem: mesmos apoios e materiais, sem P-Δ e sem deformada inicial
        var mPrim = CopiaSemU0(m);
        var prim = Resolver(mPrim, sec, false, e.L);
        var seg = Resolver(m, sec, true, e.L, e.DesistirCedo);
        r.Iteracoes = seg.Iter;
        r.FatorCarga = seg.Lam;
        if (seg.Falha != null)
        {
            r.Falha = $"Sem equilíbrio com {seg.Lam * 100:0} % das cargas de cálculo ({seg.Falha}): perda de estabilidade ou esgotamento.";
            if (seg.St != null) Preencher(r, e, m, sec, seg.U, seg.St, seg.Lam, mPrim, prim, gf3, false);
            return r;
        }
        Preencher(r, e, m, sec, seg.U, seg.St, 1, mPrim, prim, gf3, e.VerificarResistencia);
        r.Convergiu = string.IsNullOrEmpty(r.Falha);
        return r;
    }

    /// <summary>Momentos de extremidade de cada elemento a partir das forças internas (material + geometria) do elemento.</summary>
    private static (double[] MyI, double[] MyJ, double[] MzI, double[] MzJ) MomentosElementos(Modelo m, SecaoDeformavel sec, double[] u, Estado st, double lam, bool geometria)
    {
        int ne = m.Nos - 1;
        var myI = new double[ne]; var myJ = new double[ne]; var mzI = new double[ne]; var mzJ = new double[ne];
        var b = new double[4];
        for (int el = 0; el < ne; el++)
        {
            double h = m.X[el + 1] - m.X[el], n = lam * m.NElem[el];
            int j = el;
            int[] iw = { 4 * j, 4 * j + 1, 4 * j + 4, 4 * j + 5 }, iv = { 4 * j + 2, 4 * j + 3, 4 * j + 6, 4 * j + 7 };
            var fw = new double[4]; var fv = new double[4];
            for (int g = 0; g < 3; g++)
            {
                B(GaussXi[g], h, b);
                double ky = 0, kz = 0;
                for (int a = 0; a < 4; a++) { ky += b[a] * u[iw[a]]; kz += b[a] * u[iv[a]]; }
                double e0 = st?.E0[el][g] ?? 0;
                PorCurvatura(sec, n, ky, kz, ref e0, out var my, out var mz, out _, out _, out _);
                double w = GaussW[g] * h;
                for (int a = 0; a < 4; a++) { fw[a] += w * b[a] * my; fv[a] += w * b[a] * mz; }
            }
            if (geometria && n != 0)
            {
                double f = -n / (30 * h);
                double[,] G = { { 36, 3 * h, -36, 3 * h }, { 3 * h, 4 * h * h, -3 * h, -h * h }, { -36, -3 * h, 36, -3 * h }, { 3 * h, -h * h, -3 * h, 4 * h * h } };
                for (int a = 0; a < 4; a++)
                    for (int c = 0; c < 4; c++)
                    {
                        fw[a] += f * G[a, c] * (u[iw[c]] + m.U0[iw[c]]);
                        fv[a] += f * G[a, c] * (u[iv[c]] + m.U0[iv[c]]);
                    }
            }
            // momento interno: −f(giro do nó i) no início, +f(giro do nó j) no fim
            myI[el] = -fw[1]; myJ[el] = fw[3]; mzI[el] = -fv[1]; mzJ[el] = fv[3];
        }
        return (myI, myJ, mzI, mzJ);
    }

    private static void Preencher(ResultadoMetodoGeral r, EntradaMetodoGeral e, Modelo m, SecaoDeformavel sec, double[] u, Estado st,
        double lam, Modelo mPrim, (double Lam, double[] U, Estado St, int Iter, string Falha) prim, double gf3, bool verificar)
    {
        r.Secoes.Clear(); r.Reacoes.Clear();
        int nn = m.Nos, ne = nn - 1;
        var tot = MomentosElementos(m, sec, u, st, lam, true);
        (double[] MyI, double[] MyJ, double[] MzI, double[] MzJ) pri = default;
        if (prim.St != null) pri = MomentosElementos(mPrim, sec, prim.U, prim.St, prim.Lam, false);
        double Escolher(double[] mi, double[] mj, int j)
        {
            // no nó: o maior em módulo entre o fim do elemento de baixo e o início do de cima (salto de momento aplicado)
            double a = j > 0 ? mj[j - 1] : double.NaN, b = j < ne ? mi[j] : double.NaN;
            if (double.IsNaN(a)) return b; if (double.IsNaN(b)) return a;
            return Math.Abs(a) >= Math.Abs(b) ? a : b;
        }
        var b4 = new double[4];
        for (int j = 0; j < nn; j++)
        {
            // curvatura no nó: média das extremidades dos elementos vizinhos
            double ky = 0, kz = 0; int c = 0;
            foreach (var (el, xi) in new[] { (j - 1, 1.0), (j, 0.0) })
            {
                if (el < 0 || el >= ne) continue;
                double h = m.X[el + 1] - m.X[el];
                B(xi, h, b4);
                int k0 = 4 * el;
                ky += b4[0] * u[k0] + b4[1] * u[k0 + 1] + b4[2] * u[k0 + 4] + b4[3] * u[k0 + 5];
                kz += b4[0] * u[k0 + 2] + b4[1] * u[k0 + 3] + b4[2] * u[k0 + 6] + b4[3] * u[k0 + 7];
                c++;
            }
            ky /= c; kz /= c;
            double e0 = 0, nNo = lam * m.NNo[j];
            PorCurvatura(sec, nNo, ky, kz, ref e0, out _, out _, out _, out _, out _);
            var ex = sec.Extremos(new Deformacao { E0 = e0, Ky = ky, Kz = kz });
            double vy = 0, vz = 0;
            int elV = Math.Min(j, ne - 1);
            { double h = m.X[elV + 1] - m.X[elV]; vz = (tot.MyJ[elV] - tot.MyI[elV]) / h; vy = (tot.MzJ[elV] - tot.MzI[elV]) / h; }
            r.Secoes.Add(new SecaoMetodoGeral
            {
                X = m.X[j], N = nNo * gf3,
                MyTot = Escolher(tot.MyI, tot.MyJ, j) * gf3, MzTot = Escolher(tot.MzI, tot.MzJ, j) * gf3,
                My1 = pri.MyI == null ? double.NaN : Escolher(pri.MyI, pri.MyJ, j) * gf3,
                Mz1 = pri.MzI == null ? double.NaN : Escolher(pri.MzI, pri.MzJ, j) * gf3,
                Vy = -vy * gf3, Vz = -vz * gf3, Ky = ky, Kz = kz, W = u[4 * j], V = u[4 * j + 2], EpsConcreto = ex.Ec, EpsAco = ex.Es,
            });
            if (ex.Ec > sec.EpsCu * 1.0001 || ex.Es > EpsSuLimite * 1.0001)
                r.Falha ??= $"Seção a {m.X[j]:0.#} cm além do limite de deformação (εc = {ex.Ec * 1000:0.00} ‰, εs = {ex.Es * 1000:0.00} ‰): esgotamento.";
        }
        // reações do apoio sobre o pilar: força interna menos carga externa nos graus presos; na mola, −k·u
        foreach (var (a, j) in m.Apoios)
        {
            double R(int g) => (m.Preso[g] ? st.Fint[g] - lam * m.F[g] : -m.Mola[g] * u[g]) * gf3;
            r.Reacoes.Add(new ReacaoApoio { X = m.X[j], Nome = a.Nome, Rz = R(4 * j), My = R(4 * j + 1), Ry = R(4 * j + 2), Mz = R(4 * j + 3) });
        }
        if (!verificar) return;
        var idx = new SortedSet<int> { 0, nn - 1 };
        foreach (int j in m.NosDeCarga) { idx.Add(j); if (j > 0) idx.Add(j - 1); }
        foreach (var (_, j) in m.Apoios) idx.Add(j);
        int jm = 0; double mm = -1;
        for (int j = 0; j < nn; j++) { var s = r.Secoes[j]; double v = Math.Sqrt(s.MyTot * s.MyTot + s.MzTot * s.MzTot); if (v > mm) { mm = v; jm = j; } }
        idx.Add(jm);
        for (int k = 1; k < 10; k++) idx.Add(r.Secoes.Select((s, i) => (Math.Abs(s.X - e.L * k / 10), i)).Min().i);
        var cache = new Dictionary<long, List<(double My, double Mz)>>();
        foreach (int j in idx)
        {
            var s = r.Secoes[j];
            long chave = (long)Math.Round(s.N * 10);
            if (!cache.TryGetValue(chave, out var curva)) cache[chave] = curva = FlexoCompressaoObliqua.Curva(e.Secao, s.N, 72);
            s.Aproveitamento = FlexoCompressaoObliqua.Aproveitamento(curva, s.N, s.MyTot, s.MzTot, e.Secao);
        }
    }

    private static Modelo CopiaSemU0(Modelo m) => new Modelo
    {
        X = m.X, NElem = m.NElem, NNo = m.NNo, F = m.F, U0 = new double[m.Gl], Preso = m.Preso, Mola = m.Mola, Apoios = m.Apoios, NosDeCarga = m.NosDeCarga,
    };
}
