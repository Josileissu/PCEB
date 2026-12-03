using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Secoes;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao.CalculoProtensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

// Flechas (17.3.2): curvaturas integradas e corrigidas para zero nos apoios; rigidez equivalente onde fissura (quase permanente).
internal sealed partial class CalculoModeloProtensao
{
    private void Flechas()
    {
        double EcsJ = TabelasProtensao.AlfaI(c.Fck) * Ecij;
        var fatorEq = FatoresDeRigidez(out bool fissF);
        double[] kAto = new double[n], kQP = new double[n], kQ = new double[n];
        for (int i = 0; i < n; i++)
        {
            kAto[i] = (Mg1Ato[i] - Pe0[i]) / (EcsJ * S.I);   // peça isostática no ato
            double pm = Mg1[i] + (esc ? 0 : MgL[i]) + Mhi[i] - PeInf[i], cp = Mg2[i] + (esc ? MgL[i] : 0);
            double kPerm = (pm / S.I + cp / C.I) / Ecs, kq = Mq[i] / (Ecs * C.I);
            kQP[i] = (kPerm + psi2 * kq) * fatorEq[i];
            kQ[i] = kq * fatorEq[i];
        }
        m.FlechaAto = Flecha.PorCurvatura(x, kAto, ia, ib);
        m.FlechaImediata = Flecha.PorCurvatura(x, kQP, ia, ib);
        m.FlechaInfinita = m.FlechaImediata.Select(a => a * (1 + c.PhiF)).ToArray();
        m.FlechaVariavel = Flecha.PorCurvatura(x, kQ, ia, ib);
        if (fissF) c.R.Avisos.Add("Há fissuração na combinação quase permanente: a flecha usa a rigidez equivalente de 17.3.2.1.1 (avaliação aproximada).");
    }

    /// <summary>Ic/Ieq por estação: 1 onde a quase permanente não fissura; rigidez equivalente de 17.3.2.1.1 onde fissura.</summary>
    private double[] FatoresDeRigidez(out bool fissF)
    {
        var fatorEq = Enumerable.Repeat(1.0, n).ToArray();
        fissF = false;
        for (int i = 0; i < n; i++)
        {
            double sB = st[CombinacaoProtensao.QuasePermanente].Base[i], fctDef = c.AlfaF * fctm;
            if (!(sB > fctDef)) continue;
            fissF = true;
            double sP = PInf[i] / A + PeInf[i] / S.Wi, ratio = Math.Min(1, Math.Max(0, (fctDef + sP) / (sB + sP)));
            double I2 = InerciaEstadioII(i);
            double r3 = ratio * ratio * ratio, Ieq = Math.Min(C.I, r3 * C.I + (1 - r3) * I2);
            fatorEq[i] = C.I / Ieq;
        }
        return fatorEq;
    }

    /// <summary>Inércia da seção composta fissurada (estádio II puro, homogeneizada em Ecs) na estação i (cm⁴).</summary>
    private double InerciaEstadioII(int i)
    {
        double Ht = C.H;
        var aS = new List<(double A, double D, double Nn)>();
        for (int g = 0; g < ng; g++) aS.Add((Af[g][i], Ht - gs[g].Y, Ep / Ecs));
        aS.Add((pas.As, Ht - ys, Es / Ecs));
        double Fx(double xn)
        {
            double f = 0, dz = Math.Min(xn, Ht) / 60;
            for (int q = 0; q < 60; q++) { double z = (q + 0.5) * dz; f += Bw2(Ht - z) * (xn - z) * dz; }
            foreach (var s in aS) f -= s.Nn * s.A * (s.D - xn);
            return f;
        }
        double lo = 0.1, hi = Ht;
        for (int it = 0; it < 40; it++) { double md = 0.5 * (lo + hi); if (Fx(md) > 0) hi = md; else lo = md; }
        double xn2 = 0.5 * (lo + hi), dz2 = Math.Min(xn2, Ht) / 60, I2 = 0;
        for (int q = 0; q < 60; q++) { double z = (q + 0.5) * dz2; I2 += Bw2(Ht - z) * (xn2 - z) * (xn2 - z) * dz2; }
        foreach (var s in aS) I2 += s.Nn * s.A * (s.D - xn2) * (s.D - xn2);
        return I2;
    }
}
