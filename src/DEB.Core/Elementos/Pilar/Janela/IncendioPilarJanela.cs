using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.Calculo;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Campo de temperaturas da seção (°C) numa malha de células, origem no canto (y = x da janela, z = y da janela).</summary>
public sealed class CampoTermico
{
    public int Ny { get; set; }
    public int Nz { get; set; }
    public double Dy { get; set; }
    public double Dz { get; set; }
    public double[,] T { get; set; }
    public double Minutos { get; set; }

    /// <summary>Temperatura num ponto (cm), interpolada entre os centros das células.</summary>
    public double Em(double y, double z)
    {
        double fy = Math.Max(0, Math.Min(Ny - 1, y / Dy - 0.5)), fz = Math.Max(0, Math.Min(Nz - 1, z / Dz - 0.5));
        int i = Math.Min(Ny - 2, (int)Math.Floor(fy)), j = Math.Min(Nz - 2, (int)Math.Floor(fz));
        if (Ny < 2 || Nz < 2) return T[0, 0];
        double u = fy - i, v = fz - j;
        return T[i, j] * (1 - u) * (1 - v) + T[i + 1, j] * u * (1 - v) + T[i, j + 1] * (1 - u) * v + T[i + 1, j + 1] * u * v;
    }
}

/// <summary>O resultado do incêndio no pilar: campo térmico, seção reduzida, barras aquecidas e o método analítico (8.3).</summary>
public sealed class IncendioPilar
{
    public double Trrf { get; set; }
    public CampoTermico Campo { get; set; }
    /// <summary>Contorno da seção reduzida (isoterma de 500 °C, cm na origem da seção) e a área dela.</summary>
    public List<(double Y, double Z)> Reduzida { get; } = new List<(double, double)>();
    public double AreaReduzida { get; set; }
    /// <summary>Profundidade da isoterma de 500 °C no meio de cada face exposta (1 a 4, cm; 0 = não exposta).</summary>
    public double[] A500 { get; } = new double[5];
    /// <summary>Barras: posição, temperatura e ks,θ (compressão, Tabela 2).</summary>
    public List<(double Y, double Z, double Theta, double Ks)> Barras { get; } = new List<(double, double, double, double)>();
    public SecaoArmada Secao { get; set; }
    /// <summary>Deslocamento do CG da seção reduzida em relação ao original (cm, y e z da seção).</summary>
    public double DCgY { get; set; }
    public double DCgZ { get; set; }
    /// <summary>Método analítico (8.3): TRF (min), ou null fora dos limites (o motivo em <see cref="AnaliticoFora"/>).</summary>
    public double? TrfAnalitico { get; set; }
    public string AnaliticoFora { get; set; } = "";
    public List<string> Memoria { get; } = new List<string>();
}

/// <summary>
/// D75, incêndio (NBR 15200:2012), 04/12/2026. Método simplificado (8.4) com a seção reduzida (8.4 c, "métodos que consideram a seção
/// de concreto reduzida"): o campo de temperaturas da seção é calculado (diferenças finitas, incêndio-padrão ISO 834 nas faces
/// expostas, fluxo de calor do anexo F, propriedades térmicas do anexo C), o concreto acima de 500 °C é desprezado e o resto fica com
/// a resistência à temperatura ambiente (isoterma de 500 °C, EN 1992-1-2 anexo B.1 [conferir]); cada barra entra com ks,θ da Tabela 2
/// (compressão, a favor da segurança). γm = 1,0 (6.2.3). A verificação é o método geral com 2ª ordem na combinação excepcional (8.1),
/// sem vento: γg·g + γq·0,7·ψ2·q (ψ2 reduzido por 0,7, NBR 8681). O 0,85 do concreto foi mantido (a norma dispensa; a favor da segurança).
/// O método analítico (8.3) aparece quando os limites dele são atendidos (nós fixos, ℓef,fi ≤ 6 m, e ≤ 0,15 b…), com μfi = 0,7 [conferir].
/// </summary>
public static class IncendioPilarJanela
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CampoTermico> Campos = new System.Collections.Concurrent.ConcurrentDictionary<string, CampoTermico>();

    /// <summary>Faces expostas: "1234" (todas), ou só algumas (1 = −x, 2 = −y, 3 = +x, 4 = +y). As outras trocam calor com 20 °C (α = 9 W/m²°C).</summary>
    public static bool Exposta(string faces, int f) => (faces ?? "").Contains(f.ToString());

    /// <summary>Incêndio-padrão ISO 834 (NBR 5628): θg = 20 + 345·log10(8t + 1), t em minutos.</summary>
    public static double Iso834(double tMin) => 20 + 345 * Math.Log10(8 * tMin + 1);

    /// <summary>kc,θ do concreto silicoso (Tabela 1).</summary>
    public static double Kc(double t) => Tab(t, new[] { 20.0, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000, 1100, 1200 },
                                               new[] { 1.0, 1.0, 0.95, 0.85, 0.75, 0.60, 0.45, 0.30, 0.15, 0.08, 0.04, 0.01, 0 });

    /// <summary>ks,θ do aço CA-50/CA-60 comprimido (Tabela 2, coluna 4).</summary>
    public static double KsCompressao(double t) => Tab(t, new[] { 20.0, 100, 200, 300, 400, 500, 600, 700, 800, 900, 1000, 1100, 1200 },
                                                       new[] { 1.0, 1.0, 0.89, 0.78, 0.67, 0.56, 0.33, 0.10, 0.08, 0.06, 0.04, 0.02, 0 });

    private static double Tab(double t, double[] x, double[] y)
    {
        if (t <= x[0]) return y[0];
        for (int i = 1; i < x.Length; i++)
            if (t <= x[i]) return y[i - 1] + (y[i] - y[i - 1]) * (t - x[i - 1]) / (x[i] - x[i - 1]);
        return y[y.Length - 1];
    }

    // ------------------------------------------------------------------ propriedades térmicas (anexo C), SI

    /// <summary>Condutividade (W/m°C), C.3.</summary>
    public static double Lambda(double t) { double u = t / 100; return 1.36 - 0.136 * u + 0.0057 * u * u; }

    /// <summary>Calor específico (J/kg°C), C.2, com o pico da umidade de 1,5 % (1 470 J/kg°C entre 100 e 115 °C) [conferir a umidade].</summary>
    public static double Cp(double t)
    {
        if (t <= 100) return 900;
        if (t <= 115) return 1470;
        if (t <= 200) return 1470 - (1470 - 1000) * (t - 115) / 85;
        if (t <= 400) return 1000 + (t - 200) / 2;
        return 1100;
    }

    /// <summary>Densidade (kg/m³), C.4, a partir de ρ(20 °C): a do concreto da janela (peso específico 25 kN/m³ → 2 500 kg/m³, pedido do
    /// engenheiro em 05/12/2026).</summary>
    public static double Rho(double t, double r = 2500)
    {
        if (t <= 115) return r;
        if (t <= 200) return r * (1 - 0.02 * (t - 115) / 85);
        if (t <= 400) return r * (0.98 - 0.03 * (t - 200) / 200);
        return r * (0.95 - 0.07 * (t - 400) / 800);
    }

    /// <summary>
    /// Campo de temperaturas aos <paramref name="minutos"/> (diferenças finitas explícitas, células de ~0,5 cm). Face exposta: fluxo do
    /// anexo F (αc = 25 W/m²°C, εres = 0,7) com a temperatura da superfície obtida da meia célula; face não exposta: α = 9 W/m²°C a 20 °C.
    /// </summary>
    public static CampoTermico Temperaturas(double bCm, double hCm, string faces, double minutos, double rho20 = 2500)
    {
        int ny = Math.Max(4, Math.Min(160, (int)Math.Round(bCm / 0.5))), nz = Math.Max(4, Math.Min(160, (int)Math.Round(hCm / 0.5)));
        double dy = bCm / ny / 100, dz = hCm / nz / 100;      // m
        var t = new double[ny, nz];
        for (int i = 0; i < ny; i++) for (int j = 0; j < nz; j++) t[i, j] = 20;
        var nv = new double[ny, nz];
        bool e1 = Exposta(faces, 1), e2 = Exposta(faces, 2), e3 = Exposta(faces, 3), e4 = Exposta(faces, 4);
        const double sigma = 5.67e-8, eps = 0.7, ac = 25, aFrio = 9;
        double tempo = 0, fim = minutos * 60;
        // fluxo que entra pela face de uma célula (W por metro de pilar), meia célula de condução em série com a superfície
        double Fluxo(double tc, double lado, double meia, bool exposta, double tg)
        {
            double lam = Lambda(tc), gs = lam / meia, ts = tc;
            for (int it = 0; it < 3; it++)
            {
                double h = exposta ? ac + sigma * eps * ((tg + 273) * (tg + 273) + (ts + 273) * (ts + 273)) * ((tg + 273) + (ts + 273)) : aFrio;
                double ta = exposta ? tg : 20;
                ts = (h * ta + gs * tc) / (h + gs);
            }
            return gs * (ts - tc) * lado;
        }
        while (tempo < fim - 1e-9)
        {
            // passo estável: C/(soma das condutâncias) da célula mais exigida (o contorno usa a condutância da meia célula)
            double dtMax = double.MaxValue;
            for (int i = 0; i < ny; i++)
                for (int j = 0; j < nz; j++)
                {
                    double tc = t[i, j], lam = Lambda(tc), c = Rho(tc, rho20) * Cp(tc) * dy * dz;
                    double g = 2 * lam * dz / dy + 2 * lam * dy / dz;
                    if (i == 0 || i == ny - 1) g += 2 * lam * dz / dy;
                    if (j == 0 || j == nz - 1) g += 2 * lam * dy / dz;
                    dtMax = Math.Min(dtMax, c / g);
                }
            double dt = Math.Min(0.9 * dtMax, fim - tempo);
            double tg = Iso834((tempo + dt / 2) / 60);
            for (int i = 0; i < ny; i++)
                for (int j = 0; j < nz; j++)
                {
                    double tc = t[i, j], q = 0;
                    if (i > 0) q += 0.5 * (Lambda(tc) + Lambda(t[i - 1, j])) * (t[i - 1, j] - tc) * dz / dy;
                    else q += Fluxo(tc, dz, dy / 2, e1, tg);
                    if (i < ny - 1) q += 0.5 * (Lambda(tc) + Lambda(t[i + 1, j])) * (t[i + 1, j] - tc) * dz / dy;
                    else q += Fluxo(tc, dz, dy / 2, e3, tg);
                    if (j > 0) q += 0.5 * (Lambda(tc) + Lambda(t[i, j - 1])) * (t[i, j - 1] - tc) * dy / dz;
                    else q += Fluxo(tc, dy, dz / 2, e2, tg);
                    if (j < nz - 1) q += 0.5 * (Lambda(tc) + Lambda(t[i, j + 1])) * (t[i, j + 1] - tc) * dy / dz;
                    else q += Fluxo(tc, dy, dz / 2, e4, tg);
                    nv[i, j] = tc + q * dt / (Rho(tc, rho20) * Cp(tc) * dy * dz);
                }
            var tmp = t; t = nv; nv = tmp;
            tempo += dt;
        }
        return new CampoTermico { Ny = ny, Nz = nz, Dy = bCm / ny, Dz = hCm / nz, T = t, Minutos = minutos };
    }

    /// <summary>O incêndio do pilar no TRRF dos dados; null quando TRRF = 0.</summary>
    public static IncendioPilar Calcular(DadosPilarJanela d, double lambdaX = 0, double lambdaY = 0)
    {
        if (d.Trrf <= 0) return null;
        var r = new IncendioPilar { Trrf = d.Trrf };
        // o campo só depende da seção, das faces e do tempo (a busca de armadura roda o mesmo pilar muitas vezes)
        double rho20 = d.PesoEspecifico * 100;                  // kN/m³ → kg/m³ (25 → 2 500)
        string chave = $"{Fmt.N(d.B, "0.###")}|{Fmt.N(d.H, "0.###")}|{d.FacesFogo}|{Fmt.N(d.Trrf, "0.###")}|{Fmt.N(rho20, "0")}";
        var c = r.Campo = Campos.GetOrAdd(chave, _ => Temperaturas(d.B, d.H, d.FacesFogo, d.Trrf, rho20));
        double b = d.B, h = d.H;
        // isoterma de 500 °C por raios a partir do centro: o primeiro ponto a 500 °C (ou a borda)
        double yc = b / 2, zc = h / 2;
        if (c.Em(yc, zc) >= 500)
            r.Memoria.Add("o centro da seção passa de 500 °C: seção reduzida nula");
        else
        {
            const int nr = 144;
            for (int k = 0; k < nr; k++)
            {
                double a = 2 * Math.PI * k / nr, cy = Math.Cos(a), cz = Math.Sin(a);
                double tMax = Math.Min(cy > 1e-12 ? (b - yc) / cy : cy < -1e-12 ? -yc / cy : double.MaxValue,
                                       cz > 1e-12 ? (h - zc) / cz : cz < -1e-12 ? -zc / cz : double.MaxValue);
                double passo = Math.Min(c.Dy, c.Dz) / 4, s = 0, ant = c.Em(yc, zc);
                double achado = tMax;
                for (s = passo; s <= tMax + 1e-9; s += passo)
                {
                    double tt = c.Em(yc + s * cy, zc + s * cz);
                    if (tt >= 500) { achado = s - passo + passo * (500 - ant) / Math.Max(1e-9, tt - ant); break; }
                    ant = tt;
                }
                r.Reduzida.Add((yc + achado * cy, zc + achado * cz));
            }
        }
        var pol = new Pecas.SecaoPoligonal { Contorno = r.Reduzida.ToList() };
        r.AreaReduzida = r.Reduzida.Count >= 3 ? Math.Abs(pol.Area) : 0;
        // profundidade da isoterma no meio de cada face exposta
        for (int f = 1; f <= 4; f++)
        {
            if (!Exposta(d.FacesFogo, f)) continue;
            double prof = 0, passo = 0.05;
            for (double s = 0; s <= (f % 2 == 1 ? b : h) / 2; s += passo)
            {
                double y = f == 1 ? s : f == 3 ? b - s : b / 2, z = f == 2 ? s : f == 4 ? h - s : h / 2;
                if (c.Em(y, z) < 500) { prof = s; break; }
                prof = s;
            }
            r.A500[f] = prof;
        }
        // seção do cálculo: a reduzida, as barras com ks,θ (área × ks), γ = 1,0
        var sec = new SecaoArmada { Concreto = pol, FckMPa = d.Fck, FykMPa = d.Fyk, GamaC = 1.0, GamaS = 1.0 };
        foreach (var (y, z) in SecaoArmadaPilar.Barras(d))
        {
            double th = c.Em(y, z), ks = KsCompressao(th);
            r.Barras.Add((y, z, th, ks));
            if (ks > 1e-6) sec.Barras.Add((y, z, d.PhiL * Math.Sqrt(ks)));
        }
        r.Secao = sec;
        if (r.AreaReduzida > 0) { var cg = pol.CG; r.DCgY = cg.Y - b / 2; r.DCgZ = cg.Z - h / 2; }
        string F(double v, string f = "0.#") => Fmt.Virgula(v, f);
        r.Memoria.Add($"incêndio-padrão ISO 834 por {F(d.Trrf, "0")} min (θg = {F(Iso834(d.Trrf), "0")} °C), faces expostas {string.Join(", ", Enumerable.Range(1, 4).Where(f => Exposta(d.FacesFogo, f)))}");
        r.Memoria.Add($"isoterma de 500 °C a {string.Join(" · ", Enumerable.Range(1, 4).Where(f => r.A500[f] > 0).Select(f => $"face {f}: {F(r.A500[f] * 10, "0")} mm"))}; " +
                      $"seção reduzida {F(r.AreaReduzida, "0")} de {F(b * h, "0")} cm²");
        var bq = r.Barras.OrderByDescending(x => x.Theta).First();
        r.Memoria.Add($"barras: θ de {F(r.Barras.Min(x => x.Theta), "0")} a {F(bq.Theta, "0")} °C, ks,θ de {F(r.Barras.Min(x => x.Ks), "0.00")} a {F(r.Barras.Max(x => x.Ks), "0.00")}; " +
                      $"As,θ = {F(sec.As, "0.00")} de {F(SecaoArmadaPilar.NumeroBarras(d) * Math.PI * d.PhiL * d.PhiL / 400, "0.00")} cm²");
        Analitico(d, r, lambdaX, lambdaY);
        return r;
    }

    /// <summary>Método analítico (8.3), quando os limites dele valem. ℓef,fi = ℓe da temperatura ambiente (λ·i do cálculo quase permanente).</summary>
    private static void Analitico(DadosPilarJanela d, IncendioPilar r, double lambdaX, double lambdaY)
    {
        double bMm = Math.Min(d.B, d.H) * 10, hMm = Math.Max(d.B, d.H) * 10;
        double c1 = (d.Cobrimento + d.PhiT / 10 + d.PhiL / 20) * 10;
        double ac = d.B * d.H, asT = SecaoArmadaPilar.NumeroBarras(d) * Math.PI * d.PhiL * d.PhiL / 400;
        double lefX = lambdaX * d.B / Math.Sqrt(12) / 100, lefY = lambdaY * d.H / Math.Sqrt(12) / 100, lef = Math.Max(lefX, lefY);
        double bl = hMm <= 1.5 * bMm ? 2 * bMm * hMm / (bMm + hMm) : 1.2 * bMm;
        // excentricidade de 1ª ordem sem vento (g + q característicos, no topo do cálice)
        double n = 0, mx = 0, my = 0;
        foreach (var k in d.Cargas.Where(k => k.Caso == CasoCargaPilar.G || k.Caso == CasoCargaPilar.Q))
        { n += k.N; mx += k.N * k.Ex + k.Hx * (k.Cota - d.Embutimento); my += k.N * k.Ey + k.Hy * (k.Cota - d.Embutimento); }
        double e = n > 1e-9 ? Math.Max(Math.Abs(mx), Math.Abs(my)) / n : 0;
        var fora = new List<string>();
        if (d.Niveis.Count == 0 || d.Niveis.Any(x => x.TravX != TravamentoPilar.Fixo || x.TravY != TravamentoPilar.Fixo)) fora.Add("pilar não contraventado (nós fixos)");
        if (lef > 6 + 1e-9) fora.Add($"ℓef,fi = {Fmt.Virgula(lef, "0.0")} m > 6 m");
        if (asT / ac > 0.04 + 1e-12) fora.Add("As/Ac > 4 %");
        if (c1 < 25 - 1e-9 || c1 > 80 + 1e-9) fora.Add($"c1 = {Fmt.Virgula(c1, "0")} mm fora de 25 a 80 mm");
        if (bl < 190 - 1e-9) fora.Add($"b' = {Fmt.Virgula(bl, "0")} mm < 190 mm");
        if (e > 0.15 * bMm / 10 + 1e-9) fora.Add($"e = {Fmt.Virgula(e, "0.0")} cm > 0,15·b");
        if (fora.Count > 0) { r.AnaliticoFora = string.Join("; ", fora); return; }
        const double mu = 0.7;
        double rMu = 83 * (1 - mu), ra = 1.60 * (c1 - 30), rl = 9.60 * (5 - Math.Max(2, lef)), rb = bl > 450 ? 40.5 : 0.09 * bl;
        double rn = SecaoArmadaPilar.NumeroBarras(d) > 4 ? 12 : 0;
        double soma = rMu + ra + rl + rb + rn;
        r.TrfAnalitico = soma <= 0 ? 0 : 120 * Math.Pow(soma / 120, 1.8);
    }

    /// <summary>Combinação excepcional do incêndio (8.1): γg·g + γq·0,7·ψ2·q, sem vento; a ponte (se houver) com 0,7·ψ2 e a reação máxima.</summary>
    public static (double G, double Q, double P) Fatores(DadosPilarJanela d)
        => (d.GamaGFogo, d.GamaQFogo * 0.7 * d.Psi2Q, d.GamaQFogo * 0.7 * d.Psi2P);

    public static IEnumerable<string> Validar(DadosPilarJanela d)
    {
        if (d.Trrf < 0 || d.Trrf > 240) yield return "Incêndio: TRRF de 0 a 240 min.";
        if (d.Trrf > 0 && !Enumerable.Range(1, 4).Any(f => Exposta(d.FacesFogo, f))) yield return "Incêndio: pelo menos uma face exposta ao fogo.";
    }
}
