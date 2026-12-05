using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Uma verificação da emenda já calculada (a janela a põe no grupo "Emenda").</summary>
public sealed class ItemEmenda
{
    public string Item { get; set; } = "";
    public string Valor { get; set; } = "";
    public string Limite { get; set; } = "";
    public string Situacao { get; set; } = "ok";
    public string Referencia { get; set; } = "";
    public string Solicitacao { get; set; } = "";
}

/// <summary>
/// D75, pilar emendado (04/12/2026; requisito 11.5). Uma emenda horizontal numa cota (cm a partir do pé), entre a peça inferior e a
/// superior. Depois de grauteada, a emenda é contínua (o modelo do pilar não muda); na seção da junta só trabalham as barras que a
/// atravessam (barras grauteadas em bainhas, ou as barras de ancoragem das chapas soldadas), com o concreto no menor fck entre o do
/// pilar e o do graute. Verificações:
/// <list type="bullet">
/// <item>flexo-compressão oblíqua da junta com os esforços do método geral na cota (todas as combinações ELU);</item>
/// <item>ancoragem das barras no graute: lb = φ/4 · fyd/fbd, fbd = 2,25·η2·η3·fctd do graute (NBR 6118 9.4.2.4), boa aderência;</item>
/// <item>chapas soldadas (o mínimo, pelo engenheiro em 05/12/2026: chapa com CA-50 soldável soldado e ancorado no concreto; a junta não
/// depende do atrito): solda de cada barra na chapa para As·fyd, solda entre as chapas das duas peças por canto (tração das barras do
/// canto + Vd/4) e escoamento da chapa (NBR 8800, E70, γw2 = 1,35) [conferir];</item>
/// <item>bainhas grauteadas (alternativa): cisalhamento por atrito na junta, Vd ≤ μ·(As·fyd + Nd,mín) ≤ 0,25·fcd·Ac (μ editável) [conferir];</item>
/// <item>fases: desforma, transporte e giro de cada peça; montagem da inferior sozinha (método geral) e o escoramento da superior até o
/// graute curar (força do vento de montagem numa escora a 2/3 da altura, critério adotado).</item>
/// </list>
/// </summary>
public static class EmendaPilarJanela
{
    public const string Nenhuma = "Nenhuma", Bainhas = "Bainhas", Chapas = "Chapas";

    public static bool Ativa(DadosPilarJanela d) => d.Emenda == Bainhas || d.Emenda == Chapas;

    /// <summary>Seção da junta: o concreto da seção no menor fck (pilar/graute) e só as barras da emenda.</summary>
    public static Calculo.SecaoArmada Secao(DadosPilarJanela d)
    {
        var s = new Calculo.SecaoArmada
        {
            Concreto = DEB.Core.Pecas.SecaoPoligonal.Retangulo(d.B, d.H), FckMPa = Math.Min(d.Fck, d.EmendaFckGraute), FykMPa = d.Fyk, GamaC = d.GamaC, GamaS = d.GamaS,
        };
        foreach (var (y, z) in Barras(d)) s.Barras.Add((y, z, d.EmendaPhi));
        return s;
    }

    /// <summary>Centros das barras da emenda (cm, origem no canto): nx por face paralela a x, ny por face paralela a y, eixo a "a" das faces.</summary>
    public static List<(double Y, double Z)> Barras(DadosPilarJanela d)
    {
        double a = d.EmendaA, y0 = a, y1 = d.B - a, z0 = a, z1 = d.H - a;
        int nx = Math.Max(2, d.EmendaNx), ny = Math.Max(2, d.EmendaNy);
        var l = new List<(double, double)>();
        for (int i = 0; i < nx; i++) { double y = y0 + (y1 - y0) * i / (nx - 1); l.Add((y, z0)); l.Add((y, z1)); }
        for (int j = 1; j < ny - 1; j++) { double z = z0 + (z1 - z0) * j / (ny - 1); l.Add((y0, z)); l.Add((y1, z)); }
        return l;
    }

    public static int NumeroBarras(DadosPilarJanela d) => 2 * Math.Max(2, d.EmendaNx) + 2 * (Math.Max(2, d.EmendaNy) - 2);

    /// <summary>fctd (kN/cm²) pelo fck (MPa).</summary>
    public static double Fctd(double fck, double gamaC) => (fck <= 50 ? 0.21 * Math.Pow(fck, 2.0 / 3) : 0.7 * 2.12 * Math.Log(1 + 0.11 * fck)) / gamaC / 10;

    /// <summary>Comprimento de ancoragem básico (cm), barra nervurada em boa aderência (NBR 6118 9.4.2.4).</summary>
    public static double Lb(double phiMm, double fck, double fyk, double gamaC, double gamaS)
    {
        double eta3 = phiMm < 32 ? 1.0 : (132 - phiMm) / 100;
        double fbd = 2.25 * 1.0 * eta3 * Fctd(fck, gamaC);
        double lb = phiMm / 10 / 4 * (fyk / gamaS / 10) / fbd;
        return lb;
    }

    /// <summary>As peças: a inferior (do pé à emenda) e a superior (da emenda ao topo), como dados próprios para as fases.</summary>
    public static (DadosPilarJanela Inferior, DadosPilarJanela Superior) Pecas(DadosPilarJanela d)
    {
        double z = d.EmendaCota;
        DadosPilarJanela Peca(bool inf)
        {
            var p = d.Copia();
            p.Emenda = Nenhuma; p.Trrf = 0; p.Ponte = PonteRolanteJanela.Nenhuma;
            p.Comprimento = inf ? z : d.Comprimento - z;
            if (!inf) p.Embutimento = 0;
            p.Consolos.Clear(); p.Niveis.Clear(); p.Cargas.Clear(); p.Zonas.Clear();
            foreach (var c in d.Consolos)
            {
                bool abaixo = c.Cota <= z + 1e-6;
                if (abaixo != inf) continue;
                p.Consolos.Add(new ConsoloJanela { Tipo = c.Tipo, Faces = c.Faces, Cota = inf ? c.Cota : c.Cota - z, Desl = c.Desl });
            }
            return p;
        }
        return (Peca(true), Peca(false));
    }

    /// <summary>As verificações da junta com os resultados ELU do pilar inteiro.</summary>
    public static List<ItemEmenda> Verificar(DadosPilarJanela d, IReadOnlyList<ResultadoCombinacaoPilar> elu)
    {
        var r = new List<ItemEmenda>();
        if (!Ativa(d)) return r;
        string F(double v, int c = 2) => Fmt.Virgula(v, c == 0 ? "0" : "0." + new string('#', c));
        double x = d.EmendaCota - d.Embutimento;
        var sec = Secao(d);
        int n = NumeroBarras(d);
        double asE = n * Math.PI * d.EmendaPhi * d.EmendaPhi / 400, fyd = d.Fyk / d.GamaS / 10;
        string tipo = d.Emenda == Bainhas ? $"{n} φ{F(d.EmendaPhi, 1)} grauteadas em bainhas" : $"{n} φ{F(d.EmendaPhi, 1)} de ancoragem das chapas soldadas";
        string junta = $"junta a {F(d.EmendaCota, 0)} cm do pé; {tipo}; graute fck {F(d.EmendaFckGraute, 0)} MPa";

        // 1) flexo-compressão oblíqua da junta
        double apMax = -1, nMin = double.MaxValue, vMax = 0; string onde = "", ondeV = "";
        foreach (var e in elu.Where(e => e.R.Secoes.Count > 0))
        {
            var s = e.R.Secoes.OrderBy(t => Math.Abs(t.X - x)).First();
            double a = Calculo.FlexoCompressaoObliqua.Aproveitamento(sec, s.N, s.MyTot, s.MzTot);
            if (a > apMax) { apMax = a; onde = $"{e.Comb.Nome}: Nd = {F(s.N, 1)} kN, Md,x = {F(s.MyTot / 100, 2)}, Md,y = {F(s.MzTot / 100, 2)} kN·m"; }
            nMin = Math.Min(nMin, s.N);
            double v = Math.Sqrt(s.Vy * s.Vy + s.Vz * s.Vz);
            if (v > vMax) { vMax = v; ondeV = e.Comb.Nome; }
        }
        if (apMax < 0) return r;
        bool conv = elu.All(e => e.R.Convergiu);
        r.Add(new ItemEmenda
        {
            Item = "Junta: Md/MRd só com as barras da emenda", Valor = F(apMax), Limite = "≤ 1,00", Situacao = apMax <= 1 + 1e-9 && conv ? "ok" : "nao",
            Referencia = "NBR 6118 17.2; NBR 9062 (ligações)", Solicitacao = junta + "; " + onde,
        });

        // 2) ancoragem das barras no graute (e o traspasse em cada peça)
        double lb = Lb(d.EmendaPhi, d.EmendaFckGraute, d.Fyk, d.GamaC, d.GamaS);
        double lbMin = Math.Max(0.3 * lb, Math.Max(10 * d.EmendaPhi / 10, 10));
        double lbNec = Math.Max(lb, lbMin);
        double l0 = 2.0 * Lb(d.EmendaPhi, d.Fck, d.Fyk, d.GamaC, d.GamaS);
        r.Add(new ItemEmenda
        {
            Item = d.Emenda == Bainhas ? "Ancoragem das barras na bainha grauteada" : "Ancoragem das barras das chapas no concreto",
            Valor = F(d.EmendaAncoragem, 0) + " cm", Limite = $"≥ lb = {F(lbNec, 0)} cm (fbd do {(d.Emenda == Bainhas ? "graute" : "concreto")})",
            Situacao = d.EmendaAncoragem >= lbNec - 1e-9 ? "ok" : "nao", Referencia = "NBR 6118 9.4.2.4 e 9.4.2.5 (boa aderência, As,calc = As,ef)",
            Solicitacao = $"traspasse com as longitudinais em cada peça: l0 = 2,0·lb = {F(l0, 0)} cm (NBR 6118 9.5.2.2, todas as barras na mesma seção) — conferir no detalhamento",
        });
        if (d.Emenda == Chapas)
        {
            // as barras das chapas ancoram no concreto da peça, não no graute
            r[r.Count - 1].Limite = $"≥ lb = {F(Math.Max(Lb(d.EmendaPhi, d.Fck, d.Fyk, d.GamaC, d.GamaS), lbMin), 0)} cm (fbd do concreto)";
            r[r.Count - 1].Situacao = d.EmendaAncoragem >= Math.Max(Lb(d.EmendaPhi, d.Fck, d.Fyk, d.GamaC, d.GamaS), lbMin) - 1e-9 ? "ok" : "nao";
        }

        double ac = d.B * d.H, fcd = Math.Min(d.Fck, d.EmendaFckGraute) / d.GamaC / 10;
        if (d.Emenda == Bainhas)
        {
            // 3) bainhas grauteadas: a junta de graute por cisalhamento-atrito
            double vrd = Math.Min(d.EmendaMu * (asE * fyd + Math.Max(0, nMin)), 0.25 * fcd * ac);
            r.Add(new ItemEmenda
            {
                Item = $"Junta: cisalhamento por atrito (μ = {F(d.EmendaMu, 2)})", Valor = F(vMax, 1) + " kN",
                Limite = $"≤ μ·(As·fyd + Nd,mín) = {F(vrd, 1)} kN (≤ 0,25·fcd·Ac)", Situacao = vMax <= vrd + 1e-9 ? "ok" : "nao",
                Referencia = "NBR 9062 (cisalhamento-atrito) [conferir]",
                Solicitacao = $"As = {F(asE)} cm², Nd,mín = {F(nMin, 1)} kN (a menor normal das combinações, com o maior V); {ondeV}",
            });
            return r;
        }
        // 3) chapas soldadas (uma por canto, CA-50 soldável soldado na chapa e ancorado no concreto): a solda de cada barra leva As·fyd
        // (a junta não depende do atrito); filete E70 (fw = 485 MPa), Fw,Rd = 0,6·fw·(0,707·a)·ℓ/γw2, γw2 = 1,35 (NBR 8800 6.2.5) [conferir]
        double fw = 48.5, garganta = 0.707 * d.EmendaFilete / 10;
        double FwRd(double l) => 0.6 * fw * garganta * l / 1.35;
        double fb = Math.PI * d.EmendaPhi * d.EmendaPhi / 400 * fyd;
        int nPorChapa = (int)Math.Ceiling(n / 4.0);
        double t = nPorChapa * fb, vCanto = vMax / 4, rc = Math.Sqrt(t * t + vCanto * vCanto);
        string fil = $"filete {F(d.EmendaFilete, 1)} mm, E70";
        r.Add(new ItemEmenda
        {
            Item = "Solda de cada barra na chapa", Valor = $"As·fyd = {F(fb, 1)} kN", Limite = $"≤ Fw,Rd = {F(FwRd(d.EmendaSoldaBarra), 1)} kN",
            Situacao = fb <= FwRd(d.EmendaSoldaBarra) + 1e-9 ? "ok" : "nao", Referencia = "NBR 8800 6.2.5 (filete; γw2 = 1,35) [conferir]",
            Solicitacao = $"cordão total de {F(d.EmendaSoldaBarra, 0)} cm por barra, {fil}; CA-50 soldável",
        });
        r.Add(new ItemEmenda
        {
            Item = "Solda entre as chapas das duas peças (por canto)", Valor = $"{F(rc, 1)} kN", Limite = $"≤ Fw,Rd = {F(FwRd(d.EmendaSoldaChapas), 1)} kN",
            Situacao = rc <= FwRd(d.EmendaSoldaChapas) + 1e-9 ? "ok" : "nao", Referencia = "NBR 8800 6.2.5 [conferir]",
            Solicitacao = $"tração {F(t, 1)} kN ({nPorChapa} barra(s) no canto, As·fyd) e cortante {F(vCanto, 1)} kN (Vd,máx/4; {ondeV}); cordão de {F(d.EmendaSoldaChapas, 0)} cm, {fil}",
        });
        double npl = d.EmendaChapaLarg * d.EmendaChapaEsp / 10 * d.EmendaChapaFy / 10 / 1.10;
        r.Add(new ItemEmenda
        {
            Item = "Chapa: escoamento da seção bruta", Valor = $"{F(t, 1)} kN", Limite = $"≤ b·t·fy/1,10 = {F(npl, 1)} kN",
            Situacao = t <= npl + 1e-9 ? "ok" : "nao", Referencia = "NBR 8800 5.2.2",
            Solicitacao = $"chapa {F(d.EmendaChapaLarg, 0)} × {F(d.EmendaChapaEsp, 1)} mm, fy = {F(d.EmendaChapaFy, 0)} MPa",
        });
        return r;
    }

    /// <summary>
    /// Escoramento da peça superior até o graute curar: apoiada na junta, sem rigidez à flexão; o vento de montagem (q·Ca na face) é
    /// levado por uma escora a 2/3 da altura da peça (critério adotado): F = γ·Hv·(L/2)/(2L/3).
    /// </summary>
    public static ItemEmenda Escoramento(DadosPilarJanela d)
    {
        double ls = d.Comprimento - d.EmendaCota;
        double hx = d.VentoMontagemQ * d.VentoMontagemCa * d.H / 1e4 * ls, hy = d.VentoMontagemQ * d.VentoMontagemCa * d.B / 1e4 * ls;
        double h = Math.Max(hx, hy), f = d.GamaVentoMontagem * h * 0.75;
        string F(double v, int c) => Fmt.Virgula(v, c == 0 ? "0" : "0." + new string('#', c));
        return new ItemEmenda
        {
            Item = "Montagem da peça superior: escoramento até o graute curar", Valor = $"F = {F(f, 1)} kN por direção",
            Limite = "escora a 2/3 da altura da peça", Situacao = "conf", Referencia = "critério adotado (requisito 11.5)",
            Solicitacao = $"peça superior de {F(ls, 0)} cm; vento de montagem q = {F(d.VentoMontagemQ, 2)} kN/m², Ca = {F(d.VentoMontagemCa, 2)}, Hv = {F(h, 1)} kN; γ = {F(d.GamaVentoMontagem, 2)}",
        };
    }

    public static IEnumerable<string> Validar(DadosPilarJanela d)
    {
        if (!Ativa(d)) yield break;
        if (d.EmendaCota <= d.Embutimento + 1e-6 || d.EmendaCota >= d.Comprimento - 1e-6) yield return "Emenda: cota fora do trecho acima do cálice.";
        if (d.EmendaNx < 2 || d.EmendaNy < 2) yield return "Emenda: pelo menos 2 barras por face.";
        if (d.EmendaPhi <= 0 || d.EmendaAncoragem <= 0 || d.EmendaFckGraute <= 0 || d.EmendaMu <= 0) yield return "Emenda: bitola, ancoragem, fck do graute e μ devem ser positivos.";
        if (2 * d.EmendaA >= Math.Min(d.B, d.H)) yield return "Emenda: as barras não cabem na seção.";
        foreach (var c in d.Consolos)
        {
            var t = DEB.Core.Elementos.Consolo.TipoConsolo.Obter(ConsolosPilarJanela.Catalogo, c.Tipo);
            if (t != null && c.Cota - t.H < d.EmendaCota - 1e-6 && c.Cota > d.EmendaCota + 1e-6) yield return $"Emenda: a junta corta o consolo a {c.Cota:0.#} cm.";
        }
    }
}
