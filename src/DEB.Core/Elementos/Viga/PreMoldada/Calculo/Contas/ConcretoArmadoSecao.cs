using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using DEB.Core.Geometria.Secao;
using DEB.Core.Pecas;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Concreto armado na seção da viga como polígono (D57): flexão no ELU com o diagrama retangular integrado em faixas b(z) (a mesma
/// leitura de larguras da protensão, <see cref="Protensao.PerfilLarguras"/>), bw do cortante, estádio II e a seção da torção. A seção
/// retangular é o caso particular: as contas usam as fórmulas fechadas de antes (<see cref="Flexao"/>), sem nenhuma diferença.
/// Unidades: cm, kN, kN/cm², kN·cm.
/// </summary>
public sealed class ConcretoArmadoSecao
{
    private readonly List<(double Z, double B)> _pts;   // perfil b(z), z a partir do fundo

    public ConcretoArmadoSecao(SecaoViga secao)
    {
        Secao = secao ?? throw new ArgumentNullException(nameof(secao));
        Retangular = secao.Retangular;
        H = secao.H; B = secao.B;
        _pts = secao.Perfil.Pontos.Select(p => (p.Y, p.B)).ToList();
    }

    /// <summary>
    /// Seção composta com a capa (2º estágio) de altura <paramref name="capa"/> e largura <paramref name="bCapa"/> sobre o topo: só o perfil
    /// b(z) cresce (flexão); a inércia, a torção e o estádio II usam a peça. Retangular com a capa da largura dela = retângulo b × (h + capa).
    /// </summary>
    public ConcretoArmadoSecao(SecaoViga secao, double capa, double bCapa) : this(secao)
    {
        if (capa <= 0) return;
        _pts.Add((H, bCapa)); _pts.Add((H + capa, bCapa));
        Retangular = Retangular && Math.Abs(bCapa - B) < 1e-9;
        H += capa;
    }

    /// <summary>
    /// Seção composta com o 2º estágio em camadas sobre o topo, de baixo para cima (altura, largura): D70 — a nervura b,2ºestágio × h,laje e
    /// a mesa bf × e,laje (<see cref="CapaViga.Camadas"/>). Uma camada só = o construtor de antes.
    /// </summary>
    public ConcretoArmadoSecao(SecaoViga secao, IEnumerable<(double Altura, double Largura)> camadas) : this(secao)
    {
        foreach (var (hc, bc) in camadas)
        {
            if (hc <= 0) continue;
            _pts.Add((H, bc)); _pts.Add((H + hc, bc));
            Retangular = Retangular && Math.Abs(bc - B) < 1e-9;
            H += hc;
        }
    }

    /// <summary>Conferência (testes): a mesma seção, mas integrada em faixas mesmo quando é retangular (sem as fórmulas fechadas).</summary>
    public static ConcretoArmadoSecao PorIntegracao(SecaoViga secao) => new ConcretoArmadoSecao(secao) { Retangular = false };

    /// <summary>Seção retangular b × h (o cálculo de antes).</summary>
    public static ConcretoArmadoSecao Retangulo(double b, double h) => new ConcretoArmadoSecao(SecaoViga.Retangulo(b, h));

    public SecaoViga Secao { get; }
    public bool Retangular { get; private set; }
    public double H { get; private set; }
    /// <summary>Largura da caixa (na retangular, b).</summary>
    public double B { get; }
    public double Ac => Secao.Area;

    /// <summary>Largura na altura z (a partir do fundo).</summary>
    public double Largura(double z)
    {
        if (Retangular) return z >= -1e-9 && z <= H + 1e-9 ? B : 0;
        for (int i = 0; i < _pts.Count - 1; i++)
        {
            double z0 = _pts[i].Z, z1 = _pts[i + 1].Z;
            if (z1 > z0 && z >= z0 - 1e-9 && z <= z1 + 1e-9) return _pts[i].B + (_pts[i + 1].B - _pts[i].B) * (Math.Min(Math.Max(z, z0), z1) - z0) / (z1 - z0);
        }
        return 0;
    }

    /// <summary>Área e momento estático (em torno de z = 0) da parte da seção entre z = a e z = b (trapézios exatos).</summary>
    public (double A, double S) Faixa(double a, double b)
    {
        if (b < a) (a, b) = (b, a);
        double area = 0, s = 0;
        for (int i = 0; i < _pts.Count - 1; i++)
        {
            double z0 = _pts[i].Z, z1 = _pts[i + 1].Z;
            if (z1 - z0 <= 1e-12) continue;
            double lo = Math.Max(a, z0), hi = Math.Min(b, z1);
            if (hi <= lo) continue;
            double b0 = _pts[i].B + (_pts[i + 1].B - _pts[i].B) * (lo - z0) / (z1 - z0);
            double b1 = _pts[i].B + (_pts[i + 1].B - _pts[i].B) * (hi - z0) / (z1 - z0);
            double dz = hi - lo;
            area += (b0 + b1) / 2 * dz;
            s += dz * (b0 * (2 * lo + hi) + b1 * (lo + 2 * hi)) / 6;
        }
        return (area, s);
    }

    /// <summary>
    /// Bloco comprimido de profundidade y a partir da borda comprimida (topo ou fundo): área e distância do centroide à borda.
    /// </summary>
    public (double A, double T) Bloco(double y, bool topo)
    {
        if (y <= 0) return (0, 0);
        var (a, s) = topo ? Faixa(H - y, H) : Faixa(0, y);
        if (a <= 1e-12) return (0, 0);
        double zc = s / a;
        return (a, topo ? H - zc : zc);
    }

    /// <summary>
    /// Fator da tensão do bloco (NBR 6118, 17.2.2 e): 1 se a largura, medida paralelamente à linha neutra, não diminui da linha neutra para
    /// a borda comprimida; 0,9 no caso contrário.
    /// </summary>
    public double FatorBloco(double x, bool topo)
    {
        if (Retangular || x <= 0) return 1;
        int n = 24;
        double bLn = Largura(topo ? H - x : x), ant = bLn;
        for (int i = 1; i <= n; i++)
        {
            double t = x - x * i / n;   // da linha neutra até a borda
            double bb = Largura(topo ? H - t : t);
            if (bb < ant - 1e-6) return 0.9;
            ant = bb;
        }
        return 1;
    }

    /// <summary>
    /// Armadura de flexão para <paramref name="md"/> (kN·cm, módulo), com a compressão no topo (momento positivo) ou no fundo (negativo):
    /// As tracionada a d da borda comprimida e As' a d' dela (armadura dupla além do x/d limite, 14.6.4.3). Retangular = <see cref="Flexao.Armadura"/>.
    /// </summary>
    public (double As, double AsCompr, double X, double XsobreD) Armadura(Flexao mat, double md, double d, double dLinha, bool topo = true)
    {
        if (Retangular) return mat.Armadura(md, B, d, dLinha);
        if (md <= 0 || d <= 0) return (0, 0, 0, 0);
        double xl = mat.XdLim * d;
        double M(double x) { var (a, t) = Bloco(mat.Lambda * x, topo); return mat.AlfaC * FatorBloco(x, topo) * mat.Fcd * a * (d - t); }
        double C(double x) => mat.AlfaC * FatorBloco(x, topo) * mat.Fcd * Bloco(mat.Lambda * x, topo).A;
        double mlim = M(xl);
        if (md <= mlim)
        {
            double lo = 0, hi = xl;
            for (int i = 0; i < 100 && hi - lo > 1e-10 * d; i++) { double m = (lo + hi) / 2; if (M(m) < md) lo = m; else hi = m; }
            double x = (lo + hi) / 2;
            return (C(x) / mat.Fyd, 0, x, x / d);
        }
        double asl = (md - mlim) / (mat.Fyd * Math.Max(1, d - dLinha));
        return (C(xl) / mat.Fyd + asl, asl, xl, mat.XdLim);
    }

    /// <summary>Momento resistente (kN·cm) só com a armadura tracionada As, a linha neutra limitada ao x/d de ductilidade.</summary>
    public double MRd(Flexao mat, double As, double d, bool topo = true) => EstadoResistente(mat, As, d, topo).MRd;

    /// <summary>
    /// O estado último do <see cref="MRd"/> (as mesmas contas; D74, campos de tensões): linha neutra, bloco comprimido (profundidade λx, área
    /// e centroide), força Rcc = mín(As·fyd; C(x)), braço z = d − t e a tensão do bloco αc·fcd (× 0,9 quando a largura diminui para a borda).
    /// </summary>
    public EstadoUltimoFlexao EstadoResistente(Flexao mat, double As, double d, bool topo = true)
    {
        if (Retangular) return mat.EstadoResistente(As, B, d);
        double T = As * mat.Fyd, xl = mat.XdLim * d;
        double C(double x) => mat.AlfaC * FatorBloco(x, topo) * mat.Fcd * Bloco(mat.Lambda * x, topo).A;
        double xx = xl;
        if (C(xl) > T)
        {
            double lo = 0, hi = xl;
            for (int i = 0; i < 100 && hi - lo > 1e-10 * d; i++) { double m = (lo + hi) / 2; if (C(m) < T) lo = m; else hi = m; }
            xx = (lo + hi) / 2;
        }
        var (a, t) = Bloco(mat.Lambda * xx, topo);
        double rcc = Math.Min(T, C(xx));
        return new EstadoUltimoFlexao
        {
            X = xx, Bloco = mat.Lambda * xx, ABloco = a, T = t, Rcc = rcc, Z = d - t, MRd = rcc * (d - t),
            TensaoBloco = mat.AlfaC * FatorBloco(xx, topo) * mat.Fcd,
        };
    }

    /// <summary>
    /// bw do cortante (D57): a menor largura entre a linha neutra (x a partir do topo) e a armadura tracionada (d a partir do topo).
    /// Retangular: b.
    /// </summary>
    public double BwEntre(double x, double d)
    {
        if (Retangular) return B;
        double z1 = H - Math.Max(0, Math.Min(x, d)), z0 = Math.Max(0, H - d), m = double.MaxValue;
        for (int i = 0; i <= 40; i++) { double z = z0 + (z1 - z0) * i / 40; double w = Largura(z); if (w > 1e-9) m = Math.Min(m, w); }
        foreach (var p in _pts) if (p.Z >= z0 - 1e-9 && p.Z <= z1 + 1e-9 && p.B > 1e-9) m = Math.Min(m, p.B);
        return m < double.MaxValue ? m : Secao.LarguraAlma;
    }

    /// <summary>Inércia bruta (cm⁴) e CG (cm do fundo) pelo perfil b(z) — na composta, com a capa.</summary>
    public (double I, double Zg) BrutaPerfil()
    {
        var (_, zg, i) = Protensao.PerfilLarguras.Propriedades(_pts);
        return (i, zg);
    }

    /// <summary>Inércia bruta (cm⁴) e distância do CG à borda tracionada (fundo no momento positivo).</summary>
    public (double Ic, double Yt) Bruta(bool topoComprimido = true) =>
        Retangular ? (B * Math.Pow(H, 3) / 12, H / 2) : (Secao.Inercia, topoComprimido ? Secao.CG.Z : H - Secao.CG.Z);

    /// <summary>
    /// Estádio II puro (compressão no topo): linha neutra x pela igualdade dos momentos estáticos ∫b(t)(x − t)dt = αe·As·(d − x) e a
    /// inércia fissurada (cm⁴). Retangular: a fórmula fechada de antes.
    /// </summary>
    public (double X, double I) EstadioII(double ae, double As, double d)
    {
        if (Retangular)
        {
            double aa = ae * As, x = (-aa + Math.Sqrt(aa * aa + 2 * B * aa * d)) / B;
            return (x, B * x * x * x / 3 + aa * (d - x) * (d - x));
        }
        // ∫b·(x − t) dt − αe·As·(d − x), t = H − z
        double F(double x) { var (a, s) = Faixa(H - x, H); return a * x - (a * H - s) - ae * As * (d - x); }
        double lo = 0, hi = Math.Min(d, H);
        for (int i = 0; i < 100; i++) { double m = (lo + hi) / 2; if (F(m) < 0) lo = m; else hi = m; }
        double xx = (lo + hi) / 2;
        // inércia do bloco comprimido em torno da linha neutra: ∫ b(z)·(z − zLN)² dz, por faixas finas
        double zl = H - xx, i2 = 0; int n = 200;
        for (int k = 0; k < n; k++)
        {
            double za = zl + xx * k / n, zb = zl + xx * (k + 1) / n;
            var (a, s) = Faixa(za, zb);
            double zc = a > 0 ? s / a : (za + zb) / 2, w = zb - za;
            i2 += a * ((zc - zl) * (zc - zl) + w * w / 12);
        }
        return (xx, i2 + ae * As * (d - xx) * (d - xx));
    }

    /// <summary>
    /// Seção resistente à torção (NBR 6118, 17.5.1.4.1): seção poligonal convexa cheia → seção vazada equivalente com he = A/u (entre 2c1 e
    /// A/u; abaixo de 2c1, Ae pelos eixos das barras dos cantos), Ae e ue pela linha média da parede (o contorno deslocado para dentro).
    /// Retangular: <see cref="TorcaoViga.Secao"/>. Seção não convexa: null (vale 17.5.1.4.2, <see cref="RetangulosTorcao"/>).
    /// </summary>
    public SecaoTorcao Torcao(double c1)
    {
        if (Retangular) return TorcaoViga.Secao(B, H, c1);
        var c = Secao.Contorno.Contorno;
        if (!Convexo(c)) return null;
        double au = Secao.Area / Secao.Perimetro;
        var s = new SecaoTorcao { B = B, H = H, C1 = c1, A = Secao.Area, U = Secao.Perimetro };
        double dist;
        if (au >= 2 * c1 - 1e-9) { s.He = au; dist = au / 2; }
        else { s.PelosCantos = true; dist = c1; s.He = au; }
        var m = DeslocamentoPoligono.ParaDentro(c, dist);
        if (!DeslocamentoPoligono.Valido(c, m)) return null;
        double ae = Math.Abs(DeslocamentoPoligono.AreaComSinal(m)), ue = DeslocamentoPoligono.Comprimento(m, true);
        // a SecaoTorcao guarda Ae e ue por dois "lados" equivalentes (retângulo de mesma área e perímetro)
        double disc = Math.Max(0, ue * ue / 4 - 4 * ae);
        s.LadoB = (ue / 2 - Math.Sqrt(disc)) / 2; s.LadoH = (ue / 2 + Math.Sqrt(disc)) / 2;
        return s;
    }

    /// <summary>
    /// Seção composta de retângulos (NBR 6118, 17.5.1.4.2): os retângulos da família (alma na altura toda; mesas, abas, paredes) e a
    /// parcela de cada um, TSd,i = TSd·ai³·bi/Σ(aj³·bj) (ai = menor lado). Vazio quando a família não tem decomposição (poligonal).
    /// </summary>
    public List<(string Nome, double B, double H, double Parcela)> RetangulosTorcao()
    {
        var s = Secao; var r = new List<(string, double, double)>();
        double P(string k) => s.Parametro(k);
        switch (s.Familia)
        {
            case FamiliaSecaoViga.T:
                // gerador (bf) ou reconhecida pela D28 (ae e ad)
                r.Add(("alma", P("bw"), P("h") - P("hf"))); r.Add(("mesa", P("bf") > 0 ? P("bf") : P("bw") + P("ae") + P("ad"), P("hf"))); break;
            case FamiliaSecaoViga.TInvertido: case FamiliaSecaoViga.L: case FamiliaSecaoViga.ComAba:
                r.Add(("alma", P("bw"), P("h")));
                if (P("aba") > 0) for (int i = 0; i < Math.Max(1, (int)P("abaLados")); i++) r.Add(("aba", P("aba"), P("abaAltura")));
                else if (P("ba") > 0) r.Add(("aba", P("ba"), P("hf")));                                         // L da D28
                else { if (P("ae") > 0) r.Add(("aba", P("ae"), P("hf"))); if (P("ad") > 0) r.Add(("aba", P("ad"), P("hf"))); }   // T invertido da D28
                break;
            case FamiliaSecaoViga.I:
                r.Add(("alma", P("bw"), P("h") - P("hs") - P("hi")));
                r.Add(("mesa superior", P("bs"), P("hs") + P("ms")));
                r.Add(("mesa inferior", P("bi"), P("hi") + P("mi"))); break;
            case FamiliaSecaoViga.U:
                r.Add(("fundo", P("b"), P("hf")));
                r.Add(("parede esquerda", (P("tTopo") + P("tBase")) / 2, P("hE") - P("hf")));
                r.Add(("parede direita", (P("tTopo") + P("tBase")) / 2, P("hD") - P("hf"))); break;
            case FamiliaSecaoViga.TercaT:
                r.Add(("alma", (P("bwTopo") + P("bwBase")) / 2, P("h") - P("hf"))); r.Add(("mesa", P("bf"), (P("hf") + P("hfp")) / 2)); break;
            default: return new List<(string, double, double, double)>();
        }
        r = r.Where(q => q.Item2 > 0 && q.Item3 > 0).ToList();
        double K((string, double B, double H) q) { double a = Math.Min(q.B, q.H), b = Math.Max(q.B, q.H); return a * a * a * b; }
        double soma = r.Sum(K);
        return r.Select(q => (q.Item1, q.Item2, q.Item3, soma > 0 ? K(q) / soma : 0)).ToList();
    }

    /// <summary>Polígono convexo (todas as viradas para o mesmo lado)?</summary>
    public static bool Convexo(IReadOnlyList<(double Y, double Z)> c)
    {
        var p = DeslocamentoPoligono.Limpar(c);
        int sinal = 0;
        for (int i = 0; i < p.Count; i++)
        {
            var a = p[i]; var b = p[(i + 1) % p.Count]; var d = p[(i + 2) % p.Count];
            double cr = (b.Y - a.Y) * (d.Z - b.Z) - (b.Z - a.Z) * (d.Y - b.Y);
            if (Math.Abs(cr) < 1e-9) continue;
            int s = Math.Sign(cr);
            if (sinal == 0) sinal = s; else if (s != sinal) return false;
        }
        return true;
    }
}
