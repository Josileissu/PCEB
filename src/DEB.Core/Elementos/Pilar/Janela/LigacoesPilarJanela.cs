using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.PreMoldado;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>
/// D75, interfaces concreto–concreto e ligações do pilar com as vigas (05/12/2026, engenheiro: "juntas com chave de cisalhamento, rugosa
/// ou lisa é no pé do pilar na região de embutimento em um cálice — ou na interface com outras vigas"; "a armadura é digitada, porém pode
/// ser de vários tipos, cantoneira soldada, chumbador, e quando em segundo estágio barra passante").
/// <list type="bullet">
/// <item>Cálice: a interface do pé do pilar (chaves, rugosa ou lisa, a mesma do template PP-1) define o embutimento mínimo (NBR 9062,
/// cálice: lisa 1,5h com Md/(Nd·h) ≤ 0,15 a 2,0h com ≥ 2,0; rugosa ou com chaves 1,2h a 1,6h; interpolado; ≥ 40 cm) [conferir], em cada
/// direção com a combinação ELU mais exigente no topo do cálice (h = dimensão no plano do momento).</item>
/// <item>Ligação com a viga em cada nível: tipo (chumbador, cantoneira soldada ou barra passante do 2º estágio), interface, área de aço e
/// fyk digitados. A força horizontal da ligação é a do travamento (reação do método geral, com a 2ª ordem) somada às cargas horizontais
/// aplicadas na cota (vêm pela viga), por direção, na pior combinação ELU. Resistências [conferir]: chumbador = cisalhamento-atrito
/// μ·(As·fyd + 0,9·Ng) com Ng a vertical permanente da viga no apoio; cantoneira soldada = 0,6·A·fyd (corte do aço); barra passante =
/// tirante A·fyd. μ pela interface: lisa 0,6, rugosa 1,0, chaves 1,4 (critério adotado, a conferir na NBR 9062).</item>
/// </list>
/// </summary>
public static class LigacoesPilarJanela
{
    public const string Nenhuma = "Nenhuma", Chumbador = "Chumbador", Cantoneira = "Cantoneira", BarraPassante = "BarraPassante";

    public static string NomeLigacao(string t) => t == Chumbador ? "chumbador" : t == Cantoneira ? "cantoneira soldada" : t == BarraPassante ? "barra passante (2º estágio)" : "nenhuma";

    /// <summary>Coeficiente de atrito pela interface (critério adotado, a conferir na NBR 9062).</summary>
    /// <summary>
    /// μ do cisalhamento-atrito na interface pilar–viga: 0,6 lisa, 1,0 rugosa, 1,4 chaves. São os do ACI 318 (22.9.4.2: não rugosa,
    /// rugosa intencional, monolítica); a NBR 9062 não dá μ para essa ligação (o 0,3/0,6 de 7.7.3.2 é do cálice). Conferência de 05/12.
    /// </summary>
    public static double Mu(string interf) => interf == TemplatePilarPreMoldado.Lisa ? 0.6 : interf == TemplatePilarPreMoldado.Rugosa ? 1.0 : 1.4;

    /// <summary>Embutimento mínimo relativo (ℓemb/h) pela NBR 9062 para a razão Md/(Nd·h) e a interface.</summary>
    public static double FatorEmbutimento(double razao, string interf)
    {
        // NBR 9062:2017, tab. 15: lisas ou rugosas 1,5h → 2,0h; com chaves de cisalhamento 1,2h → 1,6h
        bool chaves = interf == TemplatePilarPreMoldado.Chaves;
        double a = chaves ? 1.2 : 1.5, b = chaves ? 1.6 : 2.0;
        if (razao <= 0.15) return a;
        if (razao >= 2.0) return b;
        return a + (b - a) * (razao - 0.15) / (2.0 - 0.15);
    }

    /// <summary>Embutimento mínimo (cm) e onde ele governa, pelas combinações ELU no topo do cálice.</summary>
    public static (double Lemb, string Onde) EmbutimentoMinimo(DadosPilarJanela d, IReadOnlyList<ResultadoCombinacaoPilar> elu)
    {
        double lmin = 40; string onde = "mínimo de 40 cm";
        foreach (var e in elu.Where(e => e.R.Secoes.Count > 0))
        {
            var s = e.R.Secoes[0];
            // Md,x (MyTot, braço ao longo de h) e Md,y (MzTot, braço ao longo de b)
            foreach (var (m, h, nome) in new[] { (Math.Abs(s.MyTot), d.H, "Md,x"), (Math.Abs(s.MzTot), d.B, "Md,y") })
            {
                double razao = s.N > 1e-6 ? m / (s.N * h) : (m > 1e-6 ? double.PositiveInfinity : 0);
                // pilar tracionado: 2,0h sempre (NBR 9062:2017, 7.7.2.2)
                double l = (s.N < -1e-6 ? 2.0 : FatorEmbutimento(razao, d.Interface)) * h;
                if (l > lmin) { lmin = l; onde = $"{nome} = {Fmt.Virgula(m / 100, "0.##")} kN·m, Nd = {Fmt.Virgula(s.N, "0.#")} kN, Md/(Nd·h) = {(double.IsInfinity(razao) ? "∞" : Fmt.Virgula(razao, "0.00"))}, h = {Fmt.Virgula(h, "0")} cm; {e.Comb.Nome}"; }
            }
        }
        return (lmin, onde);
    }

    /// <summary>Força horizontal de cálculo (kN) na ligação do nível, por direção, e a combinação que governa.</summary>
    public static (double Hx, double Hy, double Ng, string Onde) ForcaNaLigacao(CalculoJanelaPilar c, NivelPilar n)
    {
        var d = c.Dados;
        double x = n.Cota - d.Embutimento, hx = 0, hy = 0; string onde = "";
        foreach (var e in c.Elu.Where(e => e.R.Secoes.Count > 0))
        {
            var ra = e.R.Reacoes.Where(r => Math.Abs(r.X - x) < 1).ToList();
            double rx = ra.Sum(r => Math.Abs(r.Ry)), ry = ra.Sum(r => Math.Abs(r.Rz));
            double ax = 0, ay = 0;
            foreach (var (k, f) in c.CargasNaCombinacao(e.Comb))
                if (Math.Abs(k.Cota - n.Cota) < 1) { ax += Math.Abs(f * k.Hx); ay += Math.Abs(f * k.Hy); }
            double vx = rx + ax, vy = ry + ay;
            if (Math.Max(vx, vy) > Math.Max(hx, hy)) onde = e.Comb.Nome;
            hx = Math.Max(hx, vx); hy = Math.Max(hy, vy);
        }
        double ng = d.Cargas.Where(k => k.Caso == CasoCargaPilar.G && Math.Abs(k.Cota - n.Cota) < 1).Sum(k => k.N);
        return (hx, hy, ng, onde);
    }

    public static List<ItemEmenda> Verificar(CalculoJanelaPilar c)
    {
        var d = c.Dados;
        var r = new List<ItemEmenda>();
        string F(double v, string f = "0.#") => Fmt.Virgula(v, f);
        // cálice: embutimento pela interface
        var (lemb, onde) = EmbutimentoMinimo(d, c.Elu);
        r.Add(new ItemEmenda
        {
            Item = $"Cálice: embutimento (interface {d.Interface.ToLowerInvariant()})", Valor = F(d.Embutimento, "0") + " cm", Limite = $"≥ {F(lemb, "0")} cm",
            Situacao = d.Embutimento >= lemb - 1e-6 ? "ok" : "nao", Referencia = "NBR 9062:2017, 7.7.2 e tab. 15 (1,5h–2,0h lisa ou rugosa; 1,2h–1,6h chaves; mín. 40 cm)", Solicitacao = onde,
        });
        // tração no pé: interface lisa não é permitida (7.7.2.2)
        var tracao = c.Elu.Where(e => e.R.Secoes.Count > 0 && e.R.Secoes[0].N < -1e-6).OrderBy(e => e.R.Secoes[0].N).FirstOrDefault();
        if (tracao != null)
            r.Add(new ItemEmenda
            {
                Item = "Cálice: pilar tracionado — interface", Valor = d.Interface, Limite = "rugosa ou chaves; Lemb = 2,0h",
                Situacao = d.Interface == TemplatePilarPreMoldado.Lisa ? "nao" : "ok", Referencia = "NBR 9062:2017, 7.7.2.2",
                Solicitacao = $"Nd = {F(tracao.R.Secoes[0].N)} kN (tração); {tracao.Comb.Nome}",
            });
        // ligações com as vigas
        foreach (var n in d.Niveis.Where(n => !string.IsNullOrEmpty(n.Ligacao) && n.Ligacao != Nenhuma).OrderBy(n => n.Cota))
        {
            var (hx, hy, ng, ondeL) = ForcaNaLigacao(c, n);
            double hd = Math.Sqrt(hx * hx + hy * hy), fyd = n.LigFyk / d.GamaS / 10, mu = Mu(n.LigInterface);
            double vrd; string form;
            if (n.Ligacao == Chumbador) { vrd = mu * (n.LigAs * fyd + 0.9 * ng); form = $"μ·(As·fyd + 0,9·Ng) = {F(mu, "0.0")}·({F(n.LigAs, "0.00")}·{F(fyd * 10, "0")}/10 + 0,9·{F(ng)})"; }
            else if (n.Ligacao == Cantoneira) { vrd = 0.6 * n.LigAs * fyd; form = $"0,6·A·fyd (corte do aço) = 0,6·{F(n.LigAs, "0.00")}·{F(fyd * 10, "0")}/10"; }
            else { vrd = n.LigAs * fyd; form = $"A·fyd (tirante) = {F(n.LigAs, "0.00")}·{F(fyd * 10, "0")}/10"; }
            string nome = string.IsNullOrWhiteSpace(n.Nome) ? $"nível {F(n.Cota, "0")}" : n.Nome;
            r.Add(new ItemEmenda
            {
                Item = $"Ligação com a viga — {nome}: {NomeLigacao(n.Ligacao)}, interface {n.LigInterface.ToLowerInvariant()}", Valor = $"Hd = {F(hd)} kN",
                Limite = $"≤ {F(vrd)} kN", Situacao = hd <= vrd + 1e-6 ? "ok" : "nao", Referencia = n.Ligacao == Chumbador ? "cisalhamento-atrito, ACI 318 22.9 (a NBR 9062 não traz fórmula; μ das chaves = o do monolítico) [conferir]"
                    : n.Ligacao == Cantoneira ? "corte do aço, NBR 8800 (0,6·fy·A, com γ = 1,15 em vez de 1,10); a solda da cantoneira não é verificada [conferir]"
                    : "tração da barra passante (A·fyd); ancoragem nas peças não verificada [conferir]",
                Solicitacao = $"Hd,x {F(hx)} e Hd,y {F(hy)} kN (travamento com a 2ª ordem + cargas horizontais da cota){(ondeL.Length > 0 ? "; " + ondeL : "")}; {form}" +
                              (n.Ligacao == Chumbador ? $"; Ng = {F(ng)} kN" : ""),
            });
        }
        return r;
    }

    public static IEnumerable<string> Validar(DadosPilarJanela d)
    {
        foreach (var n in d.Niveis.Where(n => !string.IsNullOrEmpty(n.Ligacao) && n.Ligacao != Nenhuma))
            if (n.LigAs <= 0 || n.LigFyk <= 0) yield return $"Nível \"{n.Nome}\": ligação com a viga sem a área de aço ou o fyk.";
    }
}
