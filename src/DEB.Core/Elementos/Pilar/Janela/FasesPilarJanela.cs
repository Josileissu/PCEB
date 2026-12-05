using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Pilar.Calculo;
using DEB.Core.Elementos.Pilar.PreMoldado;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Uma fase transitória calculada: esquema, diagrama de momento (característico, já com o coeficiente dinâmico) e verificações.</summary>
public sealed class FasePilar
{
    public string Nome { get; set; } = "";
    public string Esquema { get; set; } = "";
    /// <summary>Pontos de apoio/suspensão (cm a partir do pé); na montagem, o topo do cálice.</summary>
    public List<double> Apoios { get; } = new List<double>();
    public List<double> Reacoes { get; } = new List<double>();
    public double Coef { get; set; }
    public double Fcj { get; set; }
    /// <summary>Plano da flexão: 'y' = braço ao longo de h (Md,x), 'x' = ao longo de b (Md,y).</summary>
    public char Braco { get; set; }
    public double[] X { get; set; } = Array.Empty<double>();
    /// <summary>Momento característico com o coeficiente (kN·cm); positivo traciona a face de baixo.</summary>
    public double[] M { get; set; } = Array.Empty<double>();
    /// <summary>Normal característica e de cálculo (kN, compressão positiva; só na montagem) e o γ do momento.</summary>
    public double Nk { get; set; }
    public double Nd { get; set; }
    public double GamaM { get; set; } = 1;
    public double MMax => M.Length == 0 ? 0 : M.Max(v => Math.Abs(v));
    public double SigmaT { get; set; }
    public double SigmaC { get; set; }
    public double FctkInf { get; set; }
    public double Md { get; set; }
    public double Aproveitamento { get; set; }
    /// <summary>Só na montagem: o cálculo pelo método geral, a esbeltez e onde está a seção mais exigida.</summary>
    public CalculoJanelaPilar Montagem { get; set; }
    public double Lambda { get; set; }
    public string Onde { get; set; } = "";
}

/// <summary>
/// D75, etapa 3 (04/12/2026, fases transitórias; critérios combinados no requisito, seção 12.1): o pilar fora da posição final.
/// <list type="bullet">
/// <item>Desforma: deitado, pendurado nas duas alças do template (simétricas ao CG, a <c>AlcaPct</c> % das pontas), coeficiente 1,3, fcj do saque.</item>
/// <item>Transporte e estocagem: apoiado nos mesmos pontos, coeficiente 1,3, fcj da montagem.</item>
/// <item>Giro para a vertical: pé no chão e o pilar erguido pelo furo de montagem (ou pela alça de topo), coeficiente 1,3, fcj da montagem.</item>
/// <item>Montagem sem as vigas: em pé, engastado no cálice, peso próprio e vento de montagem (q·Ca na face), combinação de construção.</item>
/// </list>
/// Limites: σct ≤ fctk,inf,j (sem fissurar) e σc ≤ 0,7·fcj no Estádio I com o coeficiente dinâmico; ELU com γf das fases × coeficiente e a
/// armadura da janela no fcj da fase (flexão simples deitado; flexo-compressão na montagem). Os consolos entram como cargas concentradas.
/// </summary>
public static class FasesPilarJanela
{
    /// <summary>fctk,inf no fcj (NBR 6118 8.2.5), MPa.</summary>
    public static double FctkInf(double fcj) => 0.7 * (fcj <= 50 ? 0.3 * Math.Pow(fcj, 2.0 / 3) : 2.12 * Math.Log(1 + 0.11 * fcj));

    /// <summary>Peso dos consolos (kN) no centro de cada um (cm a partir do pé).</summary>
    public static List<(double Z, double P)> PesoConsolos(DadosPilarJanela d)
    {
        var r = new List<(double, double)>();
        foreach (var c in d.Consolos)
        {
            var t = DEB.Core.Elementos.Consolo.TipoConsolo.Obter(ConsolosPilarJanela.Catalogo, c.Tipo);
            if (t == null) continue;
            double vol = t.B * t.A * (t.H + Math.Min(t.H1, t.H)) / 2 / 1e6;    // m³ por face
            foreach (int _ in ConsolosPilarJanela.Faces(c.Faces)) r.Add((c.Cota - t.H / 2, vol * d.PesoEspecifico));
        }
        return r;
    }

    /// <summary>As alças (cm a partir do pé): simétricas ao CG do pilar com os consolos, pela regra do template.</summary>
    public static (double Z1, double Z2) Alcas(DadosPilarJanela d)
    {
        double volPilar = d.B * d.H * d.Comprimento / 1e6;
        var cons = PesoConsolos(d).Select(c => (c.P / d.PesoEspecifico, c.Z));
        double cg = TemplatePilarPreMoldado.AlturaCG(volPilar, d.Comprimento, cons);
        return TemplatePilarPreMoldado.PosicaoAlcas(d.Comprimento, cg, d.AlcaPct);
    }

    /// <summary>Viga deitada sobre dois pontos, peso próprio uniforme mais os consolos, tudo × coef: reações e momento (kN·cm).</summary>
    public static (double R1, double R2, double[] X, double[] M) DoisApoios(DadosPilarJanela d, double s1, double s2, double coef, int n = 200)
    {
        double L = d.Comprimento, q = d.PesoEspecifico * d.B * d.H / 1e6 * coef;    // kN/cm
        var pts = PesoConsolos(d).Select(c => (c.Z, c.P * coef)).ToList();
        double W = q * L + pts.Sum(p => p.Item2), Mo = q * L * L / 2 + pts.Sum(p => p.Item2 * p.Item1);   // momento em torno do pé
        double r2 = (Mo - W * s1) / (s2 - s1), r1 = W - r2;
        var xs = Enumerable.Range(0, n + 1).Select(i => L * i / n).Concat(new[] { s1, s2 }).Concat(pts.Select(p => p.Item1))
            .Where(x => x >= 0 && x <= L).Distinct().OrderBy(x => x).ToArray();
        // momento positivo = tração embaixo (vão), negativo = sobre os apoios (balanços)
        double Mx(double x) => r1 * Math.Max(0, x - s1) + r2 * Math.Max(0, x - s2) - q * x * x / 2 - pts.Sum(p => p.Item2 * Math.Max(0, x - p.Item1));
        return (r1, r2, xs, xs.Select(Mx).ToArray());
    }

    private static void Verificar(DadosPilarJanela d, FasePilar f)
    {
        double t = f.Braco == 'y' ? d.H : d.B, w = f.Braco == 'y' ? d.B : d.H;
        double W = w * t * t / 6, A = d.B * d.H;
        f.FctkInf = FctkInf(f.Fcj);
        // pilar protendido: a compressão P0 (no ato, centrada) entra nas tensões
        double p0 = ProtensaoPilarJanela.Calcular(d)?.P0 ?? 0;
        f.SigmaT = (f.MMax / W - (f.Nk + p0) / A) * 10;        // MPa, Estádio I
        f.SigmaC = (f.MMax / W + (f.Nk + p0) / A) * 10;
        f.Md = f.GamaM * f.MMax;
        var s = SecaoArmadaPilar.Retangular(d);
        s.FckMPa = f.Fcj;
        f.Aproveitamento = FlexoCompressaoObliqua.Aproveitamento(s, f.Nd, f.Braco == 'y' ? f.Md : 0, f.Braco == 'x' ? f.Md : 0);
    }

    public static List<FasePilar> Calcular(DadosPilarJanela d)
    {
        if (!EmendaPilarJanela.Ativa(d)) { var l = Deitadas(d, ""); l.Add(Montagem(d)); return l; }
        // pilar emendado: cada peça tem a sua desforma, transporte e giro; a inferior é montada sozinha (a superior vai escorada)
        var (inf, sup) = EmendaPilarJanela.Pecas(d);
        var r = Deitadas(inf, "Peça inferior: ");
        r.AddRange(Deitadas(sup, "Peça superior: "));
        var m = Montagem(inf);
        m.Nome = "Montagem da peça inferior (sem a superior e sem as vigas)";
        r.Add(m);
        return r;
    }

    private static List<FasePilar> Deitadas(DadosPilarJanela d, string prefixo)
    {
        var r = new List<FasePilar>();
        double L = d.Comprimento;
        var (z1, z2) = Alcas(d);
        char bracoAlca = d.AlcaFace == 1 || d.AlcaFace == 3 ? 'x' : 'y';

        FasePilar Deitado(string nome, string esquema, double s1, double s2, double coef, double fcj, char braco)
        {
            var (r1, r2, xs, ms) = DoisApoios(d, s1, s2, coef);
            var f = new FasePilar { Nome = prefixo + nome, Esquema = esquema, Coef = coef, Fcj = fcj, Braco = braco, X = xs, M = ms, GamaM = d.GamaFases };
            f.Apoios.Add(s1); f.Apoios.Add(s2); f.Reacoes.Add(r1); f.Reacoes.Add(r2);
            Verificar(d, f);
            return f;
        }
        r.Add(Deitado("Desforma", $"deitado, içado pelas alças a {Fmt.Virgula(z1, "0")} e {Fmt.Virgula(z2, "0")} cm do pé (face {d.AlcaFace} para cima)",
            z1, z2, d.CoefDesforma, d.FcjSaque, bracoAlca));
        r.Add(Deitado("Transporte e estocagem", $"deitado sobre calços sob as alças ({Fmt.Virgula(z1, "0")} e {Fmt.Virgula(z2, "0")} cm)",
            z1, z2, d.CoefTransporte, d.FcjMontagem, bracoAlca));
        // giro: o pé no chão e o ponto de içamento (furo, alça de topo ou, sem montagem, a alça de cima)
        bool furo = d.Montagem.StartsWith("Furo", StringComparison.OrdinalIgnoreCase), topo = d.Montagem.StartsWith("Alça", StringComparison.OrdinalIgnoreCase);
        double zi = furo ? L * (1 - d.FuroPct / 100) : topo ? L : z2;
        char bracoGiro = furo ? (d.FuroDir.StartsWith("1") ? 'y' : 'x') : bracoAlca;
        r.Add(Deitado("Giro para a vertical", furo ? $"pé no chão, içado pelo furo a {Fmt.Virgula(zi, "0")} cm do pé (eixo do furo nas faces {d.FuroDir})"
                : topo ? "pé no chão, içado pela alça de topo" : $"pé no chão, içado pela alça de cima ({Fmt.Virgula(zi, "0")} cm)",
            0, zi, d.CoefGiro, d.FcjMontagem, bracoGiro));
        return r;
    }

    /// <summary>
    /// Montagem sem as vigas: o mesmo pilar, só com o peso próprio (e o dos consolos, excêntrico) e o vento de montagem distribuído
    /// (q·Ca na face, em 10 cargas ao longo do trecho livre), livre no topo, fcj da montagem, sem fluência (curta duração); γg = γf das
    /// fases e γ do vento da combinação de construção. O método geral dá a 2ª ordem; vale o maior Md/MRd das seções críticas.
    /// </summary>
    public static FasePilar Montagem(DadosPilarJanela d)
    {
        var m = d.Copia();
        m.Fck = d.FcjMontagem; m.Fi = 0; m.PesoProprio = true;
        m.GamaG = d.GamaFases; m.GamaQ = d.GamaVentoMontagem;
        m.Niveis.Clear(); m.Cargas.Clear(); m.Consolos.Clear(); m.Zonas.Clear(); m.Ponte = PonteRolanteJanela.Nenhuma; m.Trrf = 0; m.Emenda = EmendaPilarJanela.Nenhuma;
        m.Niveis.Add(new NivelPilar { Nome = "topo (sem as vigas)", Cota = d.Comprimento });
        double lf = d.Comprimento - d.Embutimento;
        const int n = 10;
        for (int i = 0; i < n; i++)
        {
            double z = d.Embutimento + lf * (i + 0.5) / n, dz = lf / n;
            m.Cargas.Add(new CargaPilarJanela { Nome = "vento de montagem", Cota = z, Caso = CasoCargaPilar.VentoX, Hx = d.VentoMontagemQ * d.VentoMontagemCa * d.H / 1e4 * dz });
            m.Cargas.Add(new CargaPilarJanela { Nome = "vento de montagem", Cota = z, Caso = CasoCargaPilar.VentoY, Hy = d.VentoMontagemQ * d.VentoMontagemCa * d.B / 1e4 * dz });
        }
        foreach (var c in d.Consolos)
        {
            var t = DEB.Core.Elementos.Consolo.TipoConsolo.Obter(ConsolosPilarJanela.Catalogo, c.Tipo);
            if (t == null || c.Cota - t.H / 2 <= d.Embutimento) continue;
            foreach (int f in ConsolosPilarJanela.Faces(c.Faces))
            {
                var (dir, sg) = ConsolosPilarJanela.Direcao(f);
                double e = sg * ((dir == 'x' ? d.B : d.H) / 2 + t.A / 3);
                double p = t.B * t.A * (t.H + Math.Min(t.H1, t.H)) / 2 / 1e6 * d.PesoEspecifico;
                m.Cargas.Add(new CargaPilarJanela { Nome = "peso do consolo", Cota = c.Cota - t.H / 2, Caso = CasoCargaPilar.G, N = p, Ex = dir == 'x' ? e : 0, Ey = dir == 'y' ? e : 0 });
            }
        }
        var f0 = new FasePilar
        {
            Nome = "Montagem sem as vigas", Coef = 1, Fcj = d.FcjMontagem, Braco = 'y', GamaM = 1,
            Esquema = $"em pé no cálice, livre no topo; vento q = {Fmt.Virgula(d.VentoMontagemQ, "0.##")} kN/m², Ca = {Fmt.Virgula(d.VentoMontagemCa, "0.##")}; " +
                      $"γg = {Fmt.Virgula(d.GamaFases, "0.##")}, γvento = {Fmt.Virgula(d.GamaVentoMontagem, "0.##")}; método geral",
        };
        f0.Apoios.Add(d.Embutimento);
        try
        {
            var c = CalculoJanelaPilar.Rodar(m, false, semFases: true);
            f0.Montagem = c;
            f0.Aproveitamento = c.Elu.Any(e => !e.R.Convergiu) ? double.PositiveInfinity
                : c.SecoesCriticas.Select(s => s.Aproveitamento).DefaultIfEmpty(0).Max();
            var sc = c.SecoesCriticas.OrderByDescending(s => s.Aproveitamento).FirstOrDefault();
            if (sc != null) { f0.Nd = sc.Nd; f0.Md = Math.Sqrt(sc.Mx * sc.Mx + sc.My * sc.My); f0.Onde = $"{sc.Nome}, cota {Fmt.Virgula(sc.Cota, "0")}; {sc.Comb}"; }
            f0.Lambda = Math.Max(c.LambdaX, c.LambdaY);
        }
        catch (Exception ex) { f0.Aproveitamento = double.PositiveInfinity; f0.Onde = "sem cálculo: " + ex.Message; }
        return f0;
    }
}
