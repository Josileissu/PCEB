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
    /// <summary>Altura do ponto de aplicação a partir do engaste (cm).</summary>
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

/// <summary>Entrada do método geral para o pilar em balanço (engastado na base, livre no topo).</summary>
public sealed class EntradaMetodoGeral
{
    /// <summary>Seção armada (contorno, barras e materiais; γc e γs do ELU).</summary>
    public SecaoArmada Secao { get; set; }
    /// <summary>Comprimento do balanço, do engaste ao topo (cm).</summary>
    public double L { get; set; }
    /// <summary>Cargas de cálculo (ELU) da combinação.</summary>
    public List<CargaPilar> Cargas { get; } = new List<CargaPilar>();
    /// <summary>Peso próprio de cálculo, distribuído (kN/cm); entra nos nós.</summary>
    public double PesoProprio { get; set; }
    /// <summary>Forças horizontais distribuídas de cálculo (kN/cm), ex. vento como carga por metro.</summary>
    public double QyDistribuida { get; set; }
    public double QzDistribuida { get; set; }
    /// <summary>Número de trechos da discretização da barra.</summary>
    public int Segmentos { get; set; } = 60;
    /// <summary>Desaprumo inicial θ1 (rad) em cada direção: deslocamento inicial θ1·x (NBR 6118 11.3.3.4.2).</summary>
    public double Theta1Y { get; set; }
    public double Theta1Z { get; set; }
    /// <summary>Rigidez à rotação da base (kN·cm/rad) para My e para Mz; infinito = engaste perfeito.</summary>
    public double RigidezBaseMy { get; set; } = double.PositiveInfinity;
    public double RigidezBaseMz { get; set; } = double.PositiveInfinity;
    /// <summary>Formulação com γf3 (15.3.1): 2ª ordem com as cargas divididas por γf3, efeitos multiplicados por γf3.</summary>
    public bool UsarGamaF3 { get; set; }
    public double GamaF3 { get; set; } = 1.1;
    /// <summary>Coeficiente de fluência φ; 0 = sem fluência. Com φ &gt; 0, informar os esforços da combinação quase permanente.</summary>
    public double Fi { get; set; }
    /// <summary>Força normal (kN) e momentos (kN·cm) da combinação quase permanente na base (15.8.4).</summary>
    public double NSg { get; set; }
    public double MSgY { get; set; }
    public double MSgZ { get; set; }
    /// <summary>αE do módulo de elasticidade (8.2.8): 1,2 basalto e diabásio; 1,0 granito e gnaisse; 0,9 calcário; 0,7 arenito.</summary>
    public double AlfaE { get; set; } = 1.0;
    /// <summary>Verificar a resistência (17.2, 0,85·fcd) nas seções críticas.</summary>
    public bool VerificarResistencia { get; set; } = true;
}

/// <summary>Resultado numa seção (nó) da barra. Unidades: kN, kN·cm, cm, 1/cm.</summary>
public sealed class SecaoMetodoGeral
{
    public double X { get; set; }
    public double N { get; set; }
    /// <summary>Momentos de 1ª ordem (sem deslocamentos nem imperfeições).</summary>
    public double My1 { get; set; }
    public double Mz1 { get; set; }
    /// <summary>Momentos totais (1ª + 2ª ordem, com imperfeição e fluência), já multiplicados por γf3 quando for o caso.</summary>
    public double MyTot { get; set; }
    public double MzTot { get; set; }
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

public sealed class ResultadoMetodoGeral
{
    /// <summary>Equilíbrio encontrado (sem perda de estabilidade nem esgotamento das seções na deformabilidade).</summary>
    public bool Convergiu { get; set; }
    public string Falha { get; set; }
    public int Iteracoes { get; set; }
    public List<SecaoMetodoGeral> Secoes { get; } = new List<SecaoMetodoGeral>();
    /// <summary>Esbeltez com le = 2L (balanço): λ = le/i, i do concreto bruto.</summary>
    public double LambdaY { get; set; }
    public double LambdaZ { get; set; }
    /// <summary>Excentricidades de fluência (15.8.4), cm: ecc,z (desloca em z, acompanha My) e ecc,y.</summary>
    public double EccZ { get; set; }
    public double EccY { get; set; }
    public double AproveitamentoMax => Secoes.Where(s => !double.IsNaN(s.Aproveitamento)).Select(s => s.Aproveitamento).DefaultIfEmpty(double.NaN).Max();
    public SecaoMetodoGeral Base => Secoes.FirstOrDefault();
    public SecaoMetodoGeral Topo => Secoes.LastOrDefault();
    public List<string> Avisos { get; } = new List<string>();
}

/// <summary>
/// Método geral da 2ª ordem local (NBR 6118:2023, 15.8.3.2) para o pilar em balanço, em flexão composta oblíqua:
/// barra discretizada em nós; em cada nó a curvatura sai do equilíbrio da seção real (fibras de concreto com o diagrama
/// parábola-retângulo de pico 1,10·fcd, que já inclui o efeito Rüsch, e aço elastoplástico com fyd — 15.3); a não linearidade
/// geométrica entra pelos momentos das cargas com a configuração deformada (P-Δ exato para pequenas rotações), com a
/// imperfeição inicial (desaprumo) e, com φ &gt; 0, a excentricidade de fluência de 15.8.4 como deslocamento inicial na forma
/// do 1º modo do balanço. As curvaturas são integradas duas vezes a partir do engaste (ou da mola da base) e o processo se
/// repete até os deslocamentos pararem de mudar. Sem equilíbrio (deslocamentos crescendo sem parar ou seção sem solução,
/// além de εcu ou de 10 ‰ no aço) = perda de estabilidade ou esgotamento. A resistência (17.2) é verificada depois, com
/// 0,85·fcd, nas seções críticas. Opção da formulação com γf3 (15.3.1).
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
        public SecaoDeformavel(SecaoArmada s, double fatorPico = 1.10)
        {
            F = FlexoCompressaoObliqua.Montar(s, 50, fatorPico);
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

    // ------------------------------------------------------------------ barra

    public static ResultadoMetodoGeral Calcular(EntradaMetodoGeral e)
    {
        if (e?.Secao?.Concreto == null) throw new ArgumentException("Seção não informada.");
        if (e.L <= 0) throw new ArgumentException("Comprimento do balanço deve ser positivo.");
        int n = Math.Max(4, e.Segmentos);
        double gf3 = e.UsarGamaF3 ? e.GamaF3 : 1.0;
        var r = new ResultadoMetodoGeral();
        var sec = new SecaoDeformavel(e.Secao, 1.10);
        var (ac, iy, iz) = sec.Bruto();
        double le = 2 * e.L;
        r.LambdaZ = le / Math.Sqrt(iy / ac);   // flexão por My (deslocamento em z): inércia Σ A·z²
        r.LambdaY = le / Math.Sqrt(iz / ac);
        if (r.LambdaY > 200 || r.LambdaZ > 200)
            r.Avisos.Add($"λ = {Math.Max(r.LambdaY, r.LambdaZ):0} > 200 (NBR 6118 15.8.1): fora do limite da norma para pilares.");

        // nós e cargas (cargas nodais equivalentes do peso próprio e das distribuídas)
        var x = Enumerable.Range(0, n + 1).Select(j => e.L * j / n).ToArray();
        var cargas = e.Cargas.Where(c => c.X >= -1e-9 && c.X <= e.L + 1e-6)
            .Select(c => new CargaPilar { X = c.X, N = c.N / gf3, Hy = c.Hy / gf3, Hz = c.Hz / gf3, My = (c.My + c.N * c.Ez) / gf3, Mz = (c.Mz + c.N * c.Ey) / gf3, Nome = c.Nome })
            .ToList();
        if (e.PesoProprio != 0 || e.QyDistribuida != 0 || e.QzDistribuida != 0)
            for (int j = 1; j <= n; j++)
            {
                // cada trecho é dividido entre os seus dois nós: o nó j recebe metade do trecho abaixo e metade do de cima
                // (a metade de baixo do primeiro trecho vai direto ao engaste e não gera momento)
                double t = 0.5 * (x[j] - x[j - 1]) + (j < n ? 0.5 * (x[j + 1] - x[j]) : 0);
                cargas.Add(new CargaPilar { X = x[j], N = e.PesoProprio * t / gf3, Hy = e.QyDistribuida * t / gf3, Hz = e.QzDistribuida * t / gf3, Nome = "distribuída" });
            }

        // imperfeição (desaprumo) e fluência como deslocamentos iniciais
        var v0 = x.Select(xx => e.Theta1Y * xx).ToArray();
        var w0 = x.Select(xx => e.Theta1Z * xx).ToArray();
        if (e.Fi > 0)
        {
            double eci = e.AlfaE * 5600 * Math.Sqrt(e.Secao.FckMPa) / 10; // kN/cm²
            double nsg = e.NSg;
            if (nsg <= 0) r.Avisos.Add("Fluência pedida sem NSg (combinação quase permanente): não considerada.");
            else
            {
                double Ecc(double msg, double ic, double theta)
                {
                    double ne = 10 * eci * ic / (le * le);
                    if (nsg >= ne) return double.PositiveInfinity;
                    double ea = theta * e.L;
                    return (Math.Abs(msg) / nsg + ea) * (Math.Exp(e.Fi * nsg / (ne - nsg)) - 1) * Math.Sign(msg == 0 ? 1 : msg);
                }
                r.EccZ = Ecc(e.MSgY, iy, e.Theta1Z);
                r.EccY = Ecc(e.MSgZ, iz, e.Theta1Y);
                if (double.IsInfinity(r.EccZ) || double.IsInfinity(r.EccY))
                {
                    r.Falha = "NSg ≥ Ne: perda de estabilidade pela fluência (15.8.4).";
                    return r;
                }
                for (int j = 0; j <= n; j++)
                {
                    double forma = 1 - Math.Cos(Math.PI * x[j] / (2 * e.L));
                    w0[j] += r.EccZ * forma; v0[j] += r.EccY * forma;
                }
            }
        }

        // esforços de 1ª ordem e acumulados por nó
        double[] nN = new double[n + 1], my1 = new double[n + 1], mz1 = new double[n + 1], vy = new double[n + 1], vz = new double[n + 1];
        for (int j = 0; j <= n; j++)
            foreach (var c in cargas)
            {
                if (c.X < x[j] - 1e-9) continue;
                double braco = c.X - x[j];
                nN[j] += c.N; my1[j] += c.My + c.Hz * braco; mz1[j] += c.Mz + c.Hy * braco;
                vy[j] += c.Hy; vz[j] += c.Hz;
            }

        // processo iterativo
        var v = new double[n + 1]; var w = new double[n + 1];
        var my = new double[n + 1]; var mz = new double[n + 1];
        var def = new Deformacao[n + 1];
        double Interp(double[] a, double xx)
        {
            if (xx <= 0) return a[0];
            if (xx >= e.L) return a[n];
            double p = xx / e.L * n; int i = Math.Min(n - 1, (int)p); double t = p - i;
            return a[i] * (1 - t) + a[i + 1] * t;
        }
        double alfa = 1.0, mudancaAnt = double.MaxValue;
        bool ok = false;
        int iter;
        for (iter = 1; iter <= 500; iter++)
        {
            var vt = v.Select((vv, j) => vv + v0[j]).ToArray();
            var wt = w.Select((ww, j) => ww + w0[j]).ToArray();
            for (int j = 0; j <= n; j++)
            {
                double ay = 0, az = 0;
                foreach (var c in cargas)
                {
                    if (c.X < x[j] - 1e-9) continue;
                    az += c.N * (Interp(wt, c.X) - wt[j]);
                    ay += c.N * (Interp(vt, c.X) - vt[j]);
                }
                my[j] = my1[j] + az; mz[j] = mz1[j] + ay;
            }
            var ky = new double[n + 1]; var kz = new double[n + 1];
            for (int j = 0; j <= n; j++)
            {
                var d = def[j];
                if (!sec.Resolver(nN[j], my[j], mz[j], ref d))
                {
                    r.Falha = $"Seção a {x[j]:0.#} cm sem equilíbrio na deformabilidade (esgotamento: εcu ou 10 ‰ no aço) — N = {nN[j] * gf3:0.#} kN.";
                    r.Iteracoes = iter;
                    Preencher(r, e, sec, x, nN, my1, mz1, my, mz, vy, vz, v, w, def, gf3, false);
                    return r;
                }
                def[j] = d; ky[j] = d.Ky; kz[j] = d.Kz;
            }
            // integração: rotação e deslocamento a partir da base
            var nv = new double[n + 1]; var nw = new double[n + 1];
            double rotZ = double.IsInfinity(e.RigidezBaseMy) ? 0 : my[0] / e.RigidezBaseMy;   // w'(0)
            double rotY = double.IsInfinity(e.RigidezBaseMz) ? 0 : mz[0] / e.RigidezBaseMz;   // v'(0)
            for (int j = 1; j <= n; j++)
            {
                double dx = x[j] - x[j - 1];
                double rz1 = rotZ + 0.5 * (ky[j - 1] + ky[j]) * dx, ry1 = rotY + 0.5 * (kz[j - 1] + kz[j]) * dx;
                nw[j] = nw[j - 1] + 0.5 * (rotZ + rz1) * dx; nv[j] = nv[j - 1] + 0.5 * (rotY + ry1) * dx;
                rotZ = rz1; rotY = ry1;
            }
            double mudanca = 0, escala = 1e-3;
            for (int j = 0; j <= n; j++)
            {
                mudanca = Math.Max(mudanca, Math.Max(Math.Abs(nw[j] - w[j]), Math.Abs(nv[j] - v[j])));
                escala = Math.Max(escala, Math.Max(Math.Abs(nw[j]), Math.Abs(nv[j])));
            }
            if (mudanca > mudancaAnt * 1.02 && iter > 3) alfa = Math.Max(0.2, alfa * 0.7);   // oscila: relaxa
            mudancaAnt = mudanca;
            for (int j = 0; j <= n; j++) { w[j] += alfa * (nw[j] - w[j]); v[j] += alfa * (nv[j] - v[j]); }
            if (escala > e.L / 5)
            {
                r.Falha = $"Deslocamento no topo passou de L/5 ({escala:0.#} cm): perda de estabilidade.";
                r.Iteracoes = iter;
                Preencher(r, e, sec, x, nN, my1, mz1, my, mz, vy, vz, v, w, def, gf3, false);
                return r;
            }
            if (mudanca < 1e-5 * escala + 1e-6) { ok = true; break; }
        }
        r.Iteracoes = Math.Min(iter, 500);
        if (!ok)
        {
            r.Falha = "Sem convergência em 500 iterações: equilíbrio no limite da estabilidade.";
            Preencher(r, e, sec, x, nN, my1, mz1, my, mz, vy, vz, v, w, def, gf3, false);
            return r;
        }
        r.Convergiu = true;
        Preencher(r, e, sec, x, nN, my1, mz1, my, mz, vy, vz, v, w, def, gf3, e.VerificarResistencia);
        return r;
    }

    private static void Preencher(ResultadoMetodoGeral r, EntradaMetodoGeral e, SecaoDeformavel sec, double[] x, double[] nN,
        double[] my1, double[] mz1, double[] my, double[] mz, double[] vy, double[] vz, double[] v, double[] w,
        Deformacao[] def, double gf3, bool verificar)
    {
        r.Secoes.Clear();
        for (int j = 0; j < x.Length; j++)
        {
            var ex = sec.Extremos(def[j]);
            r.Secoes.Add(new SecaoMetodoGeral
            {
                X = x[j], N = nN[j] * gf3, My1 = my1[j] * gf3, Mz1 = mz1[j] * gf3, MyTot = my[j] * gf3, MzTot = mz[j] * gf3,
                Vy = vy[j] * gf3, Vz = vz[j] * gf3, Ky = def[j].Ky, Kz = def[j].Kz, V = v[j], W = w[j], EpsConcreto = ex.Ec, EpsAco = ex.Es,
            });
        }
        if (!verificar) return;
        // seções verificadas: base, logo abaixo de cada nível de carga concentrada, maior momento total e a cada ~10 % da altura
        int n = x.Length - 1;
        var idx = new SortedSet<int> { 0 };
        foreach (var c in e.Cargas) { int j = (int)Math.Floor(c.X / e.L * n - 1e-9); if (j >= 0 && j < n) idx.Add(j); }
        int jm = 0; double mm = -1;
        for (int j = 0; j <= n; j++) { double m = Math.Sqrt(my[j] * my[j] + mz[j] * mz[j]); if (m > mm) { mm = m; jm = j; } }
        idx.Add(jm);
        for (int k = 1; k < 10; k++) idx.Add((int)Math.Round(n * k / 10.0));
        var cache = new Dictionary<long, List<(double My, double Mz)>>();
        foreach (int j in idx)
        {
            var s = r.Secoes[j];
            long chave = (long)Math.Round(s.N * 10);   // curvas por N com 0,1 kN de resolução
            if (!cache.TryGetValue(chave, out var curva)) cache[chave] = curva = FlexoCompressaoObliqua.Curva(e.Secao, s.N, 72);
            s.Aproveitamento = FlexoCompressaoObliqua.Aproveitamento(curva, s.N, s.MyTot, s.MzTot, e.Secao);
        }
    }
}
