using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// Abertura de fissuras (17.3.3.2), combinação frequente, estádio II com αe = 15, por grupo de cordoalhas.
internal sealed partial class CalculoModeloProtensao
{
    private double[] sBenv, sTenv, wkArr;
    private double Ec2, wkCrit;
    private int iW, nFalta;
    private string grW = "";

    private void Fissuras()
    {
        sBenv = EnvT(CombinacaoProtensao.Frequente, t => t.Base);
        // D73 (complemento e): com capa, o negativo fissura a capa — vale a fibra mais tracionada entre o topo da peça e o topo da capa
        sTenv = EnvT(CombinacaoProtensao.Frequente, t => t.TopoCapa == null ? t.Topo : t.Topo.Zip(t.TopoCapa, Math.Max).ToArray());
        Ec2 = Es / 15;
        wkArr = Enumerable.Repeat(double.NaN, n).ToArray();
        wkCrit = 0; iW = iMid; nFalta = 0; grW = "";
        List<FissuraCamada> camW = new List<FissuraCamada>();
        for (int i = 0; i <= NU; i += 10)
        {
            if (i == 0 || i == NU) { wkArr[i] = 0; continue; }
            var c1 = Fissura(i, false);
            if (c1.Falta) nFalta++;
            if (sTenv[i] > fctf) { var c2 = Fissura(i, true); if (c2.Falta) nFalta++; if (!double.IsNaN(c2.Wk) && (double.IsNaN(c1.Wk) || c2.Wk > c1.Wk)) c1 = c2; }
            wkArr[i] = c1.Wk;
            if (!double.IsNaN(c1.Wk) && c1.Wk > wkCrit) { wkCrit = c1.Wk; iW = i; grW = c1.Grupo; camW = c1.Camadas; }
        }
        m.FissuraCritica = camW;
        if (NU % 10 != 0) wkArr[NU] = 0;
        for (int i = 0; i < n; i++)
            if (double.IsNaN(wkArr[i]) && i % 10 != 0) { int i0 = i - i % 10, i1 = Math.Min(NU, i0 + 10); wkArr[i] = wkArr[i0] + (wkArr[i1] - wkArr[i0]) * (i - i0) / (i1 - i0); }
        m.Wk = wkArr;
    }

    /// <summary>Largura homogeneizada na cota y da seção composta (a capa entra com n = Ecs,capa/Ecs).</summary>
    private double Bw2(double y) => y <= S.H ? S.Largura(Math.Min(y, S.H)) : c.NL * C.LarguraSegundoEstagio(y);

    /// <summary>Bitola (mm) suposta para a negativa da ligação na capa (D73: a mesma ø10 da posição, csCapa).</summary>
    private const double PhiNegativaCapa = 10;

    /// <summary>Largura real (não homogeneizada) na cota y: a peça ou o 2º estágio.</summary>
    private double LarguraReal(double y) => y <= S.H ? S.Largura(Math.Min(y, S.H)) : C.LarguraSegundoEstagio(y);

    /// <summary>wk na estação i (momento positivo ou negativo): a maior entre as camadas que controlam a fissuração.</summary>
    private (double Wk, bool Falta, string Grupo, List<FissuraCamada> Camadas) Fissura(int i, bool neg)
    {
        var camadas = new List<FissuraCamada>();
        double MGh = Mg1[i] + MgL[i] + Mg2[i] + Mhi[i];
        double Mtot = neg ? -(MGh + psi1 * Math.Min(Mq[i], 0)) : MGh + psi1 * Math.Max(Mq[i], 0);
        double sB = neg ? sTenv[i] : sBenv[i];
        if (!(sB > fctf)) return (0, false, "", camadas);
        double Ht = C.H;
        double DOf(double y) => neg ? y : Ht - y;
        var aco = new List<(double A, double D, double E, double Phi, double Eta, bool Ctrl, int Nb, double Y, string Nome)>();
        double Pd = 0, PdD = 0;
        for (int g = 0; g < ng; g++)
        {
            var gr = gs[g]; double ag = Af[g][i];
            aco.Add((ag, DOf(gr.Y), Ep, gr.Bitola, 1.2, true, gr.Quantidade, gr.Y, $"cordoalhas do grupo {gr.Linha}"));
            double scp = PInf[i] / A + PeInf[i] * ey[g] / I;
            double pdg = ag * sInf[g][i] + Ep / Ecs * ag * scp;
            Pd += pdg; PdD += pdg * DOf(gr.Y);
        }
        double phiS = pas.BitolaMm, aB = Math.PI * phiS * phiS / 400;
        if (pas.As > 0) aco.Add((pas.As, DOf(ys), Es, phiS, 2.25, !neg, Math.Max(1, (int)Math.Round(pas.As / aB)), ys, "armadura passiva inferior"));
        // D73 (complemento e): com capa, a fissuração do negativo usa a mesma armadura do ELU negativo (KP24) — a negativa da ligação proposta na
        // capa (a maior As,nec−), a csCapa do topo do 2º estágio, ø10 (a hipótese da posição); o porta-estribo da peça não entra, como no ELU
        double asCapa = comp && neg && AsNecN != null ? AsNecN.Where(q => !double.IsNaN(q) && !double.IsInfinity(q)).DefaultIfEmpty(0).Max() : 0;
        if (asCapa > 0)
        {
            double yC = C.H - csCapa, aC = Math.PI * PhiNegativaCapa * PhiNegativaCapa / 400;
            aco.Add((asCapa, DOf(yC), Es, PhiNegativaCapa, 2.25, true, Math.Max(1, (int)Math.Round(asCapa / aC)), yC, "negativa da ligação na capa (proposta, KP24)"));
        }
        else if (pas.AsSup > 0) aco.Add((pas.AsSup, DOf(S.H - csSup), Es, phiS, 2.25, neg, Math.Max(1, (int)Math.Round(pas.AsSup / aB)), S.H - csSup, "armadura passiva superior"));
        double dp = Pd > 0 ? PdD / Pd : 0;
        const int NZ = 160;
        (double F, double G) FG(double xn)
        {
            double Fc = 0, Gc = 0, dz = Math.Min(xn, Ht) / NZ;
            for (int f = 0; f < NZ; f++) { double z = (f + 0.5) * dz, w = Bw2(neg ? z : Ht - z) * (xn - z) * dz; Fc += w; Gc += w * z; }
            double Fs = 0, Gs = 0;
            foreach (var sv in aco) { Fs += sv.E * sv.A * (sv.D - xn); Gs += sv.E * sv.A * (sv.D - xn) * sv.D; }
            return (Ec2 * Fc - Fs, Gs - Ec2 * Gc);
        }
        double Hx(double xn) { var q = FG(xn); return q.G * Pd - (Mtot - Pd * dp) * q.F; }
        double lo = 0.1, hi = Ht, hLo = Hx(lo), hHi = Hx(hi);
        if (hLo * hHi > 0) return (0, true, "", camadas);
        for (int it = 0; it < 60; it++) { double md = 0.5 * (lo + hi), hm = Hx(md); if (hm * hLo > 0) { lo = md; hLo = hm; } else hi = md; }
        double xnF = 0.5 * (lo + hi); var fg = FG(xnF);
        double kap = Pd > 0 ? Pd / fg.F : Mtot / fg.G;
        double wk = double.NaN; string nome = "";
        foreach (var sv in aco.Where(q => q.Ctrl && q.A > 0))
        {
            double sig = sv.E * kap * (sv.D - xnF);
            if (!(sig > 0)) continue;
            double phc = sv.Phi / 10, faceD = neg ? Ht - sv.Y : sv.Y;
            double hcr = Math.Min(faceD, 7.5 * phc) + 7.5 * phc, bLarg = LarguraReal(sv.Y), bcr = Math.Min(bLarg > 0 ? bLarg : 0.1, sv.Nb * 15 * phc);
            double rho = sv.A / (hcr * bcr), bas = sv.Phi / (12.5 * sv.Eta) * sig / sv.E;
            double w1 = bas * 3 * sig / fctm, w2 = bas * (4 / rho + 45), w = Math.Min(w1, w2);
            camadas.Add(new FissuraCamada
            {
                Nome = sv.Nome, X = x[i], SigmaS = sig * 10, Acr = hcr * bcr, Rho = rho, Wk = w, Negativo = neg,
                Phi = sv.Phi, Eta1 = sv.Eta, Es = sv.E * 10, Fctm = fctm * 10, Wk1 = w1, Wk2 = w2,
            });
            if (double.IsNaN(wk) || w > wk) { wk = w; nome = sv.Nome; }
        }
        return (wk, double.IsNaN(wk), nome, camadas);
    }
}
