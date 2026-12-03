using System;
using System.Collections.Generic;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Modelo de bielas e tirantes do dente Gerber (D61, pedido do engenheiro, 30/11/2026): confere o CONCRETO do dente, que o cálculo
/// simplificado da NBR 9062 7.4 (dente como consolo + suspensão) não verifica. Treliça isostática, num plano (largura b):
/// <code>
///            Ctop ←───── B ─────────── (banzo comprimido)
///                     ╱ │
///          biela AB  ╱  │ suspensão S = Fd (tirante vertical no centro dos estribos de suspensão)
///                   ╱   │
///   Hd ← A ───T────╂─── │ ──→ (tirante ancorado além da suspensão, 7.4.4.2)
///        ↑ Fd           │ ╲
///   (apoio)             C  ╲ biela CE (45°) para dentro da viga
///                       └── Tinf = Fd·cot 45° (inferior + grampo do canto)
/// </code>
/// Nós: A = apoio no nível do tirante (CCT); B = topo do dente na linha da suspensão (CCT: banzo + biela + suspensão);
/// C = fundo da viga na linha da suspensão (CTT: suspensão + inferior + biela CE). Resistências da NBR 6118, 22.3.2:
/// fcd1 = 0,85·αv2·fcd (só bielas), fcd2 = 0,60·αv2·fcd (biela atravessada por tirantes; nó com 2 ou mais tirantes),
/// fcd3 = 0,72·αv2·fcd (nó com um tirante). Coordenadas em cm: x a partir da ponta da viga, y a partir da face de baixo do dente.
/// </summary>
public static class BielasTirantesDente
{
    public sealed class Entrada
    {
        public double Fd { get; set; }            // reação vertical de cálculo (kN)
        public double Hd { get; set; }            // força horizontal no apoio (kN), para fora
        public double B { get; set; }             // largura (cm)
        public double AlturaDente { get; set; }   // hd (cm)
        public double CompDente { get; set; }     // comprimento do dente (cm)
        public double AlturaViga { get; set; }    // H (cm)
        public double DVig { get; set; }          // altura útil da viga (cm, do topo)
        public double XApoio { get; set; }        // eixo do apoio a partir da ponta (cm)
        public double CompApoio { get; set; }     // comprimento do aparelho de apoio na direção da viga (cm)
        public double YTirante { get; set; }      // eixo do tirante acima da face de baixo do dente (cm)
        public double XSuspIni { get; set; }      // 1º estribo de suspensão (cm, da ponta)
        public double XSuspFim { get; set; }      // último estribo de suspensão (cm, da ponta)
        public double Fcd { get; set; }           // kN/cm²
        public double Fck { get; set; }           // MPa
        public double Fyd { get; set; }           // kN/cm²
        public double AsTirante { get; set; }     // cm² adotados
        public double AsSuspensao { get; set; }   // cm² adotados (todos os ramos)
    }

    public sealed class Verificacao
    {
        public string Nome { get; set; } = "";
        public double Forca { get; set; }         // kN
        public double Largura { get; set; }       // cm (no plano)
        public double Tensao { get; set; }        // kN/cm²
        public double Limite { get; set; }        // kN/cm²
        public string Regra { get; set; } = "";
        public bool Atende => ToleranciaVerificacao.Atende(Tensao, Limite, true);   // D73: a tolerância única
    }

    public sealed class Resultado
    {
        public double Theta1 { get; set; }        // inclinação da biela AB (rad)
        public double Z { get; set; }             // braço no dente: yB − yA (cm)
        public double A { get; set; }             // distância horizontal A → B (cm)
        public double C { get; set; }             // altura do banzo comprimido no topo do dente (cm)
        public double Tirante { get; set; }       // T = Fd·cot θ1 + Hd (kN)
        public double Biela { get; set; }         // Fd / sen θ1 (kN)
        public double Banzo { get; set; }         // Fd·cot θ1 (kN)
        public double Suspensao { get; set; }     // Fd (kN)
        public double BielaCE { get; set; }       // Fd·√2 (kN)
        public double Inferior { get; set; }      // Fd·cot 45° (kN)
        public (double X, double Y) NoA { get; set; }
        public (double X, double Y) NoB { get; set; }
        public (double X, double Y) NoC { get; set; }
        public double Fcd1 { get; set; }
        public double Fcd2 { get; set; }
        public double Fcd3 { get; set; }
        public bool CabeBanzo { get; set; } = true;   // o banzo comprimido não invade a zona do tirante
        public List<Verificacao> Concreto { get; } = new List<Verificacao>();
        public bool ConcretoAtende => CabeBanzo && Concreto.TrueForAll(c => c.Atende);
    }

    public static Resultado Calcular(Entrada e)
    {
        var r = new Resultado();
        double av2 = 1 - e.Fck / 250;
        r.Fcd1 = 0.85 * av2 * e.Fcd; r.Fcd2 = 0.60 * av2 * e.Fcd; r.Fcd3 = 0.72 * av2 * e.Fcd;
        double b = Math.Max(e.B, 1e-6), hd = e.AlturaDente, fd = Math.Max(0, e.Fd);
        double xS = (e.XSuspIni + e.XSuspFim) / 2, lH = Math.Max(e.XSuspFim - e.XSuspIni, 0);
        // o aparelho de apoio fica inteiro sob o dente: o centro do nó A pelo menos a meio comprimento do apoio da ponta
        double xA = Math.Max(e.XApoio, Math.Max(e.CompApoio, 0) / 2), yA = e.YTirante;
        double a = Math.Max(xS - xA, 1e-3);
        // banzo comprimido no topo do dente, com a tensão do nó B (CCT): c = Fd·cot θ1 / (fcd3·b); θ1 depende de c (iteração)
        double c = 0.2 * hd;
        for (int i = 0; i < 30; i++)
        {
            double z0 = Math.Max(hd - c / 2 - yA, 1e-3);
            double cNovo = fd * a / z0 / (r.Fcd3 * b);
            if (Math.Abs(cNovo - c) < 1e-6) { c = cNovo; break; }
            c = cNovo;
        }
        double z = hd - c / 2 - yA;
        r.CabeBanzo = z > 1e-6 && c <= hd - 2 * yA + 1e-9;
        z = Math.Max(z, 1e-3);
        r.C = c; r.Z = z; r.A = a;
        r.Theta1 = Math.Atan2(z, a);
        double s1 = Math.Sin(r.Theta1), c1 = Math.Cos(r.Theta1);
        r.NoA = (xA, yA); r.NoB = (xS, hd - c / 2);
        double yC = hd - e.DVig;                       // eixo da inferior, abaixo do dente (negativo)
        r.NoC = (xS, yC);
        r.Biela = fd / s1; r.Banzo = fd * a / z; r.Tirante = r.Banzo + Math.Max(0, e.Hd);
        r.Suspensao = fd; r.BielaCE = fd * Math.Sqrt(2); r.Inferior = fd;

        double u = 2 * yA;                              // altura do nó A (o tirante no meio dela)
        double lp = Math.Max(e.CompApoio, 1e-3);
        double wA = lp * s1 + u * c1, wB = c * c1 + lH * s1;
        r.Concreto.Add(V("Apoio (nó A, CCT): Fd na área do aparelho de apoio", fd, lp, b, r.Fcd3, "fcd3 = 0,72·αv2·fcd"));
        r.Concreto.Add(V("Biela AB no nó A (CCT)", r.Biela, wA, b, r.Fcd3, "fcd3 = 0,72·αv2·fcd"));
        r.Concreto.Add(V("Biela AB atravessada pela costura (região com tração transversal)", r.Biela, Math.Min(wA, wB), b, r.Fcd2, "fcd2 = 0,60·αv2·fcd"));
        r.Concreto.Add(V("Nó B (CCT): banzo comprimido no topo do dente", r.Banzo, c, b, r.Fcd3, "fcd3 = 0,72·αv2·fcd"));
        double uC = 2 * (e.AlturaViga - e.DVig), wC = uC * Math.Sqrt(0.5) + lH * Math.Sqrt(0.5);
        r.Concreto.Add(V("Biela CE no nó C (CTT: suspensão + inferior)", r.BielaCE, wC, b, r.Fcd2, "fcd2 = 0,60·αv2·fcd"));
        return r;
    }

    private static Verificacao V(string nome, double f, double w, double b, double lim, string regra) =>
        new Verificacao { Nome = nome, Forca = f, Largura = w, Tensao = f / (Math.Max(w, 1e-6) * b), Limite = lim, Regra = regra };
}
