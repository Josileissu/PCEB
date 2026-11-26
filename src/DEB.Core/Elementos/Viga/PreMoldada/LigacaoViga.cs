using System;
using System.Collections.Generic;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Motor;
using DEB.Core.Documentacao;

namespace DEB.Core.Elementos.Viga.PreMoldada;

/// <summary>
/// Ligação por cantoneira para solda nas pontas (etapa 4, 2026-11-08), no padrão da prancha 1071 (VT-1, CAN-03): uma
/// cantoneira em cada canto lateral da face da ponta, perto do topo; a prancha da viga só a representa (retângulo na
/// elevação, L na planta), cota a posição e a altura e põe o nome — a peça é detalhada à parte e não entra na relação do aço.
/// </summary>
public sealed partial class TemplateVigaPreMoldada
{
    private static IEnumerable<ParametroTemplate> ParametrosCantoneira() => new[]
    {
        P(G3, "CantE", "Cantoneira para solda na ponta esquerda", "Não", tipo: TipoParametro.SimNao,
          descricao: "Uma cantoneira em cada canto lateral da face da ponta, perto do topo (como a CAN-03 da prancha 1071)."),
        P(G3, "CantD", "Cantoneira para solda na ponta direita", "Não", tipo: TipoParametro.SimNao),
        P(G3, "CantNome", "Cantoneira: nome", "CAN-03", tipo: TipoParametro.Texto),
        P(G3, "CantAlt", "Cantoneira: altura", "12", "cm", min: 1),
        P(G3, "CantTopo", "Cantoneira: distância ao topo", "5", "cm", min: 0),
        P(G3, "CantAba", "Cantoneira: aba", "5", "cm", min: 1),
        P(G3, "CantInfE", "Cantoneira inferior no dente esquerdo", "Não", tipo: TipoParametro.SimNao,
          descricao: "Inserto no canto de baixo da viga, junto da face do recorte do dente Gerber, soldado em obra à cantoneira do consolo."),
        P(G3, "CantInfD", "Cantoneira inferior no dente direito", "Não", tipo: TipoParametro.SimNao),
        P(G3, "CantInfNome", "Cantoneira inferior: nome", "CANT-1", tipo: TipoParametro.Texto),
        P(G3, "CantInfAba", "Cantoneira inferior: aba", "6.35", "cm", min: 1),
        P(G3, "CantInfEsp", "Cantoneira inferior: espessura", "0.635", "cm", min: 0.1),
        P(G3, "CantInfComp", "Cantoneira inferior: comprimento (na largura da viga)", "14", "cm", min: 1),
        P(G3, "CantInfAco", "Cantoneira inferior: aço", "ASTM A572 Gr50", tipo: TipoParametro.Texto),
        P(G3, "CantInfGrampoQtd", "Cantoneira inferior: grampos", "2", min: 0),
        P(G3, "CantInfGrampoBitola", "Cantoneira inferior: bitola dos grampos", "12.5", "mm", min: 0),
        P(G3, "CantInfGrampoPerna", "Cantoneira inferior: perna dos grampos", "45", "cm", min: 0),
    };

    private static bool TemCantoneira(ValoresTemplate v, bool esquerda) => v.SimNao(esquerda ? "CantE" : "CantD");

    /// <summary>Avisa a cantoneira que não cabe na face da ponta (no dente, a face tem a altura do dente).</summary>
    private static void ValidarCantoneiras(ValoresTemplate v, double b, double h, ExtremidadeViga e, ExtremidadeViga d, List<string> avisos)
    {
        foreach (var (x, esq, lado) in new[] { (e, true, "esquerda"), (d, false, "direita") })
        {
            if (!TemCantoneira(v, esq)) continue;
            double face = x.TemDente ? x.Dente.Altura : h;
            if (v.Numero("CantTopo") + v.Numero("CantAlt") > face + 1e-6)
                avisos.Add($"Cantoneira da ponta {lado}: distância ao topo + altura passa da face da ponta ({Num(face, "0.#")} cm).");
            if (2 * v.Numero("CantAba") > b + 1e-6)
                avisos.Add($"Cantoneira da ponta {lado}: as duas abas ({Num(v.Numero("CantAba"), "0.#")} cm) passam da largura da viga.");
        }
    }

    /// <summary>Elevação: retângulo da aba junto da face da ponta, cotas topo → cantoneira → altura e o nome com linha de chamada.</summary>
    private static void CantoneirasEmElevacao(Ctx c, ValoresTemplate v, double L, double yT)
    {
        double hv = c.hV, esc = c.escV, alt = v.Numero("CantAlt"), dt = v.Numero("CantTopo"), aba = v.Numero("CantAba");
        foreach (var esq in new[] { true, false })
        {
            if (!TemCantoneira(v, esq)) continue;
            double x0 = esq ? 0 : L - aba, x1 = esq ? aba : L, y1 = yT - dt, y0 = y1 - alt, xf = esq ? 0 : L;
            c.Retangulo(x0, y0, x1, y1, "ARM-INSERTO");
            // cotas por fora, depois da cadeia das alturas da ponta; cada uma numa coluna (em 1:50 os textos não cabem entre as linhas)
            double s = esq ? -1 : 1;
            c.Cota(xf, y1, xf, y0, xf + s * 7.5 * hv, (y1 + y0) / 2, Math.PI / 2, esc);
            if (dt > 0) c.Cota(xf, yT, xf, y1, xf + s * 10 * hv, (yT + y1) / 2, Math.PI / 2, esc);
            Rotulo(c, v["CantNome"], esq, new[] { ((x0 + x1) / 2, (y0 + y1) / 2) }, xf, yT + 5 * hv);
        }
    }

    /// <summary>Planta: um L em cada canto lateral da face da ponta e o nome com uma linha para cada uma.</summary>
    private static void CantoneirasEmPlanta(Ctx c, ValoresTemplate v, double b, double L, double yP)
    {
        double hv = c.hV, aba = v.Numero("CantAba"), t = Math.Min(1, aba / 5);   // espessura só de representação
        foreach (var esq in new[] { true, false })
        {
            if (!TemCantoneira(v, esq)) continue;
            double xf = esq ? 0 : L, s = esq ? 1 : -1;
            var pontas = new List<(double, double)>();
            foreach (var (yc, sy) in new[] { (yP, 1.0), (yP + b, -1.0) })
            {
                // aba na face da ponta (ao longo de b) e aba na face lateral (ao longo de L), por dentro do concreto
                c.R.Contornos.Add(new ContornoTemplate
                {
                    Fechado = true, Layer = "ARM-INSERTO",
                    Vertices = { (xf, yc), (xf + s * aba, yc), (xf + s * aba, yc + sy * t), (xf + s * t, yc + sy * t), (xf + s * t, yc + sy * aba), (xf, yc + sy * aba) },
                });
                pontas.Add((xf + s * t / 2, yc + sy * aba / 2));
            }
            Rotulo(c, v["CantNome"], esq, pontas, xf, yP + b + 5 * hv, 7);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Cantoneira inferior do dente Gerber (D52, 26/11/2026): inserto no canto de baixo da seção cheia, junto da face do recorte,
    // de frente para a cantoneira igual do consolo embutido; as duas são soldadas entre si em obra. Cada grampo é uma barra
    // soldável dobrada em V, soldada por dentro da cantoneira, com as duas pernas abertas em leque para dentro da viga.
    // A prancha da viga representa a peça (elevações e planta), põe o nome e descreve o inserto numa nota; não entra na RA.
    // -----------------------------------------------------------------------------------------------------------------

    /// <summary>Inclinação (graus, com o fundo da viga) das duas pernas do grampo da cantoneira inferior.</summary>
    public const double CantInfAnguloBaixo = 12, CantInfAnguloCima = 25;

    private static bool TemCantInf(ValoresTemplate v, bool esquerda) => v.SimNao(esquerda ? "CantInfE" : "CantInfD");

    /// <summary>Cantoneira inferior pedida e possível: só existe em ponta com dente Gerber.</summary>
    private static bool TemCantInf(ValoresTemplate v, bool esquerda, ExtremidadeViga x) => x.TemDente && TemCantInf(v, esquerda);

    private static bool TemGrampoCantInf(ValoresTemplate v) =>
        v.Inteiro("CantInfGrampoQtd") > 0 && v.Numero("CantInfGrampoBitola") > 0 && v.Numero("CantInfGrampoPerna") > 0;

    /// <summary>Pontos do grampo na elevação, em coordenadas locais (x a partir da face do recorte para dentro da viga, y acima do
    /// fundo): ponta da perna de cima, as duas soldas junto da aba vertical e a ponta da perna de baixo.</summary>
    public static List<(double X, double Y)> GrampoCantInf(double esp, double phiMm, double perna)
    {
        double phi = phiMm / 10, x0 = esp + phi / 2, y0 = esp + phi / 2, y1 = y0 + 2 * phi;
        double a0 = CantInfAnguloBaixo * Math.PI / 180, a1 = CantInfAnguloCima * Math.PI / 180;
        return new List<(double X, double Y)>
        {
            (x0 + perna * Math.Cos(a1), y1 + perna * Math.Sin(a1)), (x0, y1), (x0, y0), (x0 + perna * Math.Cos(a0), y0 + perna * Math.Sin(a0)),
        };
    }

    /// <summary>Posição dos grampos ao longo da cantoneira (cm da ponta dela): em quartos (2 grampos em 14 cm = 3,5 | 7 | 3,5).</summary>
    public static List<double> PosicoesGramposCantInf(double comp, int n)
    {
        var r = new List<double>();
        for (int i = 0; i < n; i++) r.Add(comp * (2 * i + 1) / (2.0 * n));
        return r;
    }

    private static void ValidarCantInf(ValoresTemplate v, double b, double h, double L, ExtremidadeViga e, ExtremidadeViga d, List<string> avisos)
    {
        foreach (var (x, esq, lado) in new[] { (e, true, "esquerda"), (d, false, "direita") })
        {
            if (!TemCantInf(v, esq)) continue;
            if (!x.TemDente) { avisos.Add($"Cantoneira inferior da ponta {lado}: a ponta não tem dente Gerber (a cantoneira não foi desenhada)."); continue; }
            double aba = v.Numero("CantInfAba");
            if (v.Numero("CantInfComp") > b + 1e-6)
                avisos.Add($"Cantoneira inferior da ponta {lado}: o comprimento ({Num(v.Numero("CantInfComp"), "0.#")} cm) passa da largura da viga.");
            if (aba > x.Recorte(h) + 1e-6)
                avisos.Add($"Cantoneira inferior da ponta {lado}: a aba ({Num(aba, "0.##")} cm) passa da altura do recorte ({Num(x.Recorte(h), "0.#")} cm).");
            if (!TemGrampoCantInf(v)) continue;
            var g = GrampoCantInf(v.Numero("CantInfEsp"), v.Numero("CantInfGrampoBitola"), v.Numero("CantInfGrampoPerna"));
            if (g[0].Y > h - v.Numero("CobTopo") + 1e-6 || x.CompDente + g[3].X > L - v.Numero("CobPontas") + 1e-6)
                avisos.Add($"Cantoneira inferior da ponta {lado}: a perna do grampo ({Num(v.Numero("CantInfGrampoPerna"), "0.#")} cm) não cabe dentro da viga.");
        }
    }

    /// <summary>Elevação (forma e armaduras): o L no canto de baixo junto da face do recorte e os grampos em leque; com
    /// <paramref name="rotulo"/>, o nome com a linha de chamada no vazio do recorte. <paramref name="yB"/> = fundo da viga.</summary>
    private static void CantInfEmElevacao(Ctx c, ValoresTemplate v, double L, ExtremidadeViga e, ExtremidadeViga d, double yB, bool rotulo)
    {
        double hv = c.hV, aba = v.Numero("CantInfAba"), t = Math.Min(v.Numero("CantInfEsp"), aba / 2);
        foreach (var (x, esq) in new[] { (e, true), (d, false) })
        {
            if (!TemCantInf(v, esq, x)) continue;
            double xc = esq ? x.CompDente : L - x.CompDente, s = esq ? 1 : -1;
            c.R.Contornos.Add(new ContornoTemplate
            {
                Fechado = true, Layer = "ARM-INSERTO",
                Vertices = { (xc, yB), (xc + s * aba, yB), (xc + s * aba, yB + t), (xc + s * t, yB + t), (xc + s * t, yB + aba), (xc, yB + aba) },
            });
            if (TemGrampoCantInf(v))
            {
                var k = new ContornoTemplate { Layer = "ARM-INSERTO" };
                foreach (var (gx, gy) in GrampoCantInf(t, v.Numero("CantInfGrampoBitola"), v.Numero("CantInfGrampoPerna"))) k.Vertices.Add((xc + s * gx, yB + gy));
                c.R.Contornos.Add(k);
            }
            if (!rotulo) continue;
            // nome logo abaixo do fundo da viga, para o lado do vão (fora da ponta ficam as cadeias de cotas e a marca do corte)
            string nome = v["CantInfNome"] ?? "";
            double w = Math.Max(4, 0.65 * hv * nome.Length + hv), y = yB - 2.2 * hv;
            double xa = xc + s * (aba + 1.5 * hv), xb = xa + s * w;
            c.Texto(nome, (xa + xb) / 2, y + 0.4 * hv, 0.9 * hv, 1, 0, "ARM-INSERTO");
            c.Linha(xa, y, xb, y, "ARM-INSERTO");
            c.Linha(xa, y, xc + s * aba / 2, yB + t / 2, "ARM-INSERTO");
        }
    }

    /// <summary>Planta: a cantoneira (no fundo da viga) centrada na largura, em linha de oculto, com as pernas dos grampos.</summary>
    private static void CantInfEmPlanta(Ctx c, ValoresTemplate v, double b, double L, ExtremidadeViga e, ExtremidadeViga d, double yP)
    {
        double aba = v.Numero("CantInfAba"), comp = Math.Min(v.Numero("CantInfComp"), b);
        foreach (var (x, esq) in new[] { (e, true), (d, false) })
        {
            if (!TemCantInf(v, esq, x)) continue;
            double xc = esq ? x.CompDente : L - x.CompDente, s = esq ? 1 : -1, y0 = yP + (b - comp) / 2;
            c.Retangulo(Math.Min(xc, xc + s * aba), y0, Math.Max(xc, xc + s * aba), y0 + comp, "ARM-FURO-OCULTO");
            if (!TemGrampoCantInf(v)) continue;
            double alc = GrampoCantInf(v.Numero("CantInfEsp"), v.Numero("CantInfGrampoBitola"), v.Numero("CantInfGrampoPerna"))[3].X;
            foreach (double yg in PosicoesGramposCantInf(comp, v.Inteiro("CantInfGrampoQtd")))
                c.Linha(xc, y0 + yg, xc + s * alc, y0 + yg, "ARM-FURO-OCULTO");
        }
    }

    /// <summary>Texto da nota que descreve o inserto (perfil, aço, comprimento, grampos e a solda de obra).</summary>
    public static (string Pt, string En) NotaCantInf(ValoresTemplate v)
    {
        string nome = v["CantInfNome"], aco = v["CantInfAco"];
        double aba = v.Numero("CantInfAba") * 10, esp = v.Numero("CantInfEsp") * 10, comp = v.Numero("CantInfComp");
        int n = v.Inteiro("CantInfGrampoQtd");
        double phi = v.Numero("CantInfGrampoBitola"), perna = v.Numero("CantInfGrampoPerna");
        bool gr = TemGrampoCantInf(v);
        string pt = $"{nome}: CANTONEIRA L {Num(aba, "0.##")} x {Num(esp, "0.##")} mm ({aco}), C = {Num(comp, "0.#")} cm"
            + (gr ? $", COM {n} GRAMPO{(n > 1 ? "S" : "")} ø{Num(phi, "0.0")} (CA-50 SOLDÁVEL) DE 2 PERNAS DE {Num(perna, "0.#")} cm" : "")
            + "; SOLDAR EM OBRA À CANTONEIRA DO CONSOLO;";
        string en = FormattableString.Invariant($"{nome}: ANGLE L {aba:0.##} x {esp:0.##} mm ({aco}), L = {comp:0.#} cm")
            + (gr ? FormattableString.Invariant($", WITH {n} HAIRPIN{(n > 1 ? "S" : "")} ø{phi:0.0} (WELDABLE CA-50) WITH 2 LEGS OF {perna:0.#} cm") : "")
            + "; FIELD WELD TO THE CORBEL ANGLE;";
        return (pt, en);
    }

    /// <summary>Nome da peça fora da ponta (acima), com patamar e uma linha até cada peça.</summary>
    private static void Rotulo(Ctx c, string nome, bool esq, IEnumerable<(double X, double Y)> alvos, double xf, double y, double afast = 3)
    {
        double hv = c.hV, w = Math.Max(4, 0.65 * hv * (nome ?? "").Length + hv);
        double xa = esq ? xf - afast * hv : xf + afast * hv, xb = esq ? xa - w : xa + w;   // patamar sob o texto
        c.Texto(nome ?? "", (xa + xb) / 2, y + 0.4 * hv, 0.9 * hv, 1, 0, "ARM-INSERTO");
        c.Linha(xa, y, xb, y, "ARM-INSERTO");
        foreach (var (x, yy) in alvos) c.Linha(xa, y, x, yy, "ARM-INSERTO");
    }
}
