using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Viga.PreMoldada;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Pilar.PreMoldado;

/// <summary>
/// D75 (05/12/2026): a junta entre as duas peças de um pilar emendado e a pré-tração com cordoalhas, na folha PP-1. Os mesmos dados
/// da janela de pilar (que verifica a junta e a protensão); aqui só o desenho: a junta e as barras ancoradas nas vistas, as
/// cordoalhas na elevação e nos cortes da armadura (e na relação do aço), as notas e o quadro de produção de peça protendida. Sem emenda e sem protensão, nada muda.
/// </summary>
public sealed partial class TemplatePilarPreMoldado
{
    public const string JuntaNenhuma = "Nenhuma", JuntaChapas = "Chapas", JuntaBainhas = "Bainhas";
    public const string ProtNenhuma = "Nenhuma", ProtCordoalhas = "Cordoalhas";
    private const string G21 = "17. Emenda (junta entre peças)", G22 = "18. Protensão (pré-tração)";

    private static readonly ParametroTemplate[] ParametrosJuntaProtensao =
    {
        P(G21, "Emenda", "Emenda do pilar", JuntaNenhuma, tipo: TipoParametro.Opcao, opcoes: new[] { JuntaNenhuma, JuntaChapas, JuntaBainhas },
          descricao: "Chapas: barras CA-50 soldável ancoradas em cada peça e soldadas em chapas de canto, soldadas entre si na obra. Bainhas: barras de espera grauteadas."),
        P(G21, "EmendaCota", "Cota da junta (da base)", "600", "cm", min: 0),
        P(G21, "EmendaNx", "Barras por face em x (com os cantos)", "2", min: 2),
        P(G21, "EmendaNy", "Barras por face em y (com os cantos)", "2", min: 2),
        P(G21, "EmendaPhi", "Bitola das barras", "25", "mm", min: 5),
        P(G21, "EmendaA", "Eixo das barras à face", "6", "cm", min: 1),
        P(G21, "EmendaAncoragem", "Comprimento ancorado em cada peça", "100", "cm", min: 0),
        P(G21, "EmendaFckGraute", "fck do graute", "50", "MPa", min: 10),
        P(G21, "EmendaChapaLarg", "Chapa: largura", "15", "cm", min: 1),
        P(G21, "EmendaChapaEsp", "Chapa: espessura", "12.5", "mm", min: 1),
        P(G21, "EmendaChapaFy", "Chapa: fy", "250", "MPa", min: 100),
        P(G21, "EmendaSoldaBarra", "Solda barra–chapa: cordão por barra", "20", "cm", min: 0),
        P(G21, "EmendaSoldaChapas", "Solda entre chapas: cordão por canto", "30", "cm", min: 0),
        P(G21, "EmendaFilete", "Perna do filete (E70)", "8", "mm", min: 1),

        P(G22, "Protensao", "Protensão", ProtNenhuma, tipo: TipoParametro.Opcao, opcoes: new[] { ProtNenhuma, ProtCordoalhas }),
        P(G22, "ProtPhi", "Cordoalha CP-190 RB", "12.7", "mm", tipo: TipoParametro.Opcao, opcoes: new[] { "9.5", "11", "12.7", "15.2" }),
        P(G22, "ProtNx", "Cordoalhas por face em x (com os cantos)", "2", min: 2),
        P(G22, "ProtNy", "Cordoalhas por face em y (com os cantos)", "2", min: 2),
        P(G22, "ProtA", "Eixo das cordoalhas à face", "5", "cm", min: 1),
        P(G22, "ProtSigmaPi", "σpi na pista", "1450", "MPa", min: 0),
        P(G22, "ProtLiberacaoGradual", "Liberação gradual", "Sim", tipo: TipoParametro.Opcao, opcoes: new[] { "Sim", "Não" }),
    };

    /// <summary>
    /// Centros (cm, origem no canto; X ao longo de b) de um arranjo no contorno: <paramref name="nx"/> por face paralela a x e
    /// <paramref name="ny"/> por face paralela a y, contando os cantos, com o eixo a <paramref name="a"/> das faces. Barras da junta
    /// e cordoalhas usam o mesmo arranjo (janela e folha).
    /// </summary>
    public static List<(double X, double Y)> PosicoesContorno(double b, double h, double a, int nx, int ny)
    {
        double x0 = a, x1 = b - a, y0 = a, y1 = h - a;
        nx = Math.Max(2, nx); ny = Math.Max(2, ny);
        var l = new List<(double, double)>();
        for (int i = 0; i < nx; i++) { double x = x0 + (x1 - x0) * i / (nx - 1); l.Add((x, y0)); l.Add((x, y1)); }
        for (int j = 1; j < ny - 1; j++) { double y = y0 + (y1 - y0) * j / (ny - 1); l.Add((x0, y)); l.Add((x1, y)); }
        return l;
    }

    private static bool TemJunta(ValoresTemplate v) => v["Emenda"] == JuntaChapas || v["Emenda"] == JuntaBainhas;
    private static bool TemCordoalhas(ValoresTemplate v) => v["Protensao"] == ProtCordoalhas;

    private static List<(double X, double Y)> Cordoalhas(ValoresTemplate v, double b, double h) =>
        TemCordoalhas(v) ? PosicoesContorno(b, h, v.Numero("ProtA"), v.Inteiro("ProtNx"), v.Inteiro("ProtNy")) : new List<(double, double)>();

    /// <summary>Junta nas quatro vistas: a linha da junta, as barras ancoradas de cada lado (tracejadas), a cota da base e o nome.</summary>
    private static void DesenharJuntaNasVistas(Ctx c, ValoresTemplate v, double[] xs, double[] larguras, double b, double h, double L, double xFimVistas)
    {
        if (!TemJunta(v)) return;
        double hv = c.hV, z = v.Numero("EmendaCota"), anc = Math.Max(0, v.Numero("EmendaAncoragem")), a = v.Numero("EmendaA");
        double lemb = Math.Max(0, v.Numero("Lemb"));
        if (z <= lemb + 1e-6 || z >= L - 1e-6) { c.R.Avisos.Add($"Emenda a {Num(z, "0.#")} cm da base: fora do trecho entre o cálice e o topo — não desenhada."); return; }
        if (TemCordoalhas(v)) c.R.Avisos.Add("Pilar emendado e protendido: a pré-tração não atravessa a junta (confira a protensão de cada peça).");
        double y1 = Math.Max(0, z - anc), y2 = Math.Min(L, z + anc);
        for (int i = 0; i < 4; i++)
        {
            double x0 = xs[i], w = larguras[i];
            c.Linha(x0, z, x0 + w, z);
            // barras da face vista: as da face paralela a x mostram nx barras ao longo de b; as outras, ny ao longo de h
            int n = Math.Abs(w - b) < 1e-6 ? Math.Max(2, v.Inteiro("EmendaNx")) : Math.Max(2, v.Inteiro("EmendaNy"));
            for (int k = 0; k < n; k++)
            {
                double x = x0 + a + (w - 2 * a) * k / (n - 1);
                c.Tracejada(x, y1, x, y2, 12, 6, "ARM-BARRA-2");
            }
        }
        c.Cota(xs[1], 0, xs[1], z, xs[1] - 7 * hv, z / 2, Math.PI / 2, c.escV);
        double yN = z + 0.4 * hv;
        foreach (var t in c.Linhas($"JUNTA GRAUTEADA (fck ≥ {Num(v.Numero("EmendaFckGraute"), "0")} MPa)", $"GROUTED JOINT (fck ≥ {Inv(v.Numero("EmendaFckGraute"), "0")} MPa)").Reverse())
        { c.Texto(t, xFimVistas + 2 * hv, yN, 0.8 * hv); yN += 1.3 * 0.8 * hv; }
    }

    /// <summary>Cordoalhas num corte da armadura (círculos azuis, como na viga) e a indicação abaixo dele.</summary>
    private static void CordoalhasNaSecao(Ctx c, ValoresTemplate v, double sx0, double sy0, double b, double h, List<BarraNaSecao> barras, string idCorte)
    {
        var ps = Cordoalhas(v, b, h);
        if (ps.Count == 0) return;
        double phi = v.Numero("ProtPhi"), raio = Math.Max(phi / 20, 0.3);
        // espaço livre entre cordoalha e barra passiva: ≥ máx(2 cm; φ; 1,2·dmáx) (NBR 6118, 18.3.2.2)
        double dmax = v.Numero("DiamAgregado") > 0 ? v.Numero("DiamAgregado") : 19;
        int juntas = ps.Count(p => (barras ?? new List<BarraNaSecao>()).Any(bs =>
        {
            double livre = Math.Sqrt((bs.X - p.X) * (bs.X - p.X) + (bs.Y - p.Y) * (bs.Y - p.Y)) - (bs.Bitola + phi) / 20;
            return livre < Math.Max(2, Math.Max(Math.Max(bs.Bitola, phi) / 10, 1.2 * dmax / 10)) - 1e-6;
        }));
        if (juntas > 0)
            c.R.Avisos.Add($"Seção {idCorte}-{idCorte}: {juntas} cordoalha(s) sem o espaço livre mínimo até as barras passivas (máx(2 cm; φ; 1,2·dmáx), NBR 6118 18.3.2.2) — mude o eixo das cordoalhas ou o arranjo.");
        foreach (var (x, y) in ps) c.R.Circulos.Add(new CirculoTemplate { X = sx0 + x, Y = sy0 + y, Raio = raio, Layer = "ARM-CORDOALHA" });
        double yt = sy0 - 6 * c.hC;
        foreach (var t in c.Linhas($"{ps.Count} CORDOALHAS φ{Num(phi, "0.#")} CP-190 RB", $"{ps.Count} STRANDS φ{Inv(phi, "0.#")} CP-190 RB"))
        { c.Texto(t, sx0 + b / 2, yt, 0.8 * c.hC, 1, layer: "ARM-TEXTO-FORMA"); yt -= 1.3 * c.hC; }
    }

    /// <summary>Cordoalhas na elevação da armadura: uma barra CP-190 da base ao topo (entra na relação do aço). Devolve o x seguinte.</summary>
    private static double CordoalhasEmElevacao(Ctx c, ValoresTemplate v, double b, double h, double L, double x)
    {
        int n = Cordoalhas(v, b, h).Count;
        if (n == 0) return x;
        double hv = c.hV;
        c.R.Barras.Add(new BarraTemplate
        {
            Nome = "cord1", Vertices = { (x, 0), (x, L) }, Bitola = v.Numero("ProtPhi"), Aco = "CP-190", Quantidade = n, Escala = c.escV,
            Layer = "ARM-CORDOALHA", PosicaoDescricao = (x + 1.0 * hv, L / 2), RotacaoDescricao = Math.PI / 2,
        });
        return x + 12 * hv;
    }

    /// <summary>Notas da junta e da protensão (numeradas a partir de <paramref name="n"/>).</summary>
    private static (List<string> Pt, List<string> En) NotasJuntaProtensao(ValoresTemplate v, double b, double h, int n)
    {
        var pt = new List<string>(); var en = new List<string>();
        if (TemJunta(v))
        {
            int nb = PosicoesContorno(b, h, 1, v.Inteiro("EmendaNx"), v.Inteiro("EmendaNy")).Count;
            string phi = Num(v.Numero("EmendaPhi"), "0.#"), phiE = Inv(v.Numero("EmendaPhi"), "0.#");
            pt.Add($"{n}) EMENDA A {Num(v.Numero("EmendaCota"), "0.#")} cm DA BASE: {nb} BARRAS φ{phi} CA-50 SOLDÁVEL, ℓ = {Num(v.Numero("EmendaAncoragem"), "0")} cm EM CADA PEÇA;");
            en.Add($"{n}) SPLICE AT {Inv(v.Numero("EmendaCota"), "0.#")} cm FROM THE BASE: {nb} BARS φ{phiE} WELDABLE CA-50, ℓ = {Inv(v.Numero("EmendaAncoragem"), "0")} cm IN EACH PIECE;");
            if (v["Emenda"] == JuntaChapas)
            {
                pt.Add($"    SOLDADAS EM 4 CHAPAS DE CANTO {Num(v.Numero("EmendaChapaLarg"), "0.#")} cm × {Num(v.Numero("EmendaChapaEsp"), "0.#")} mm (fy = {Num(v.Numero("EmendaChapaFy"), "0")} MPa), CORDÃO DE {Num(v.Numero("EmendaSoldaBarra"), "0.#")} cm POR BARRA;");
                pt.Add($"    CHAPAS DAS DUAS PEÇAS SOLDADAS NA OBRA: CORDÃO DE {Num(v.Numero("EmendaSoldaChapas"), "0.#")} cm POR CANTO, FILETE {Num(v.Numero("EmendaFilete"), "0.#")} mm (E70);");
                en.Add($"    WELDED TO 4 CORNER PLATES {Inv(v.Numero("EmendaChapaLarg"), "0.#")} cm × {Inv(v.Numero("EmendaChapaEsp"), "0.#")} mm (fy = {Inv(v.Numero("EmendaChapaFy"), "0")} MPa), {Inv(v.Numero("EmendaSoldaBarra"), "0.#")} cm WELD PER BAR;");
                en.Add($"    PLATES OF BOTH PIECES FIELD-WELDED: {Inv(v.Numero("EmendaSoldaChapas"), "0.#")} cm WELD PER CORNER, {Inv(v.Numero("EmendaFilete"), "0.#")} mm FILLET (E70);");
            }
            else
            {
                pt.Add("    BARRAS DE ESPERA EM BAINHAS DA OUTRA PEÇA;");
                en.Add("    STARTER BARS IN SLEEVES OF THE OTHER PIECE;");
            }
            pt.Add($"    JUNTA E BAINHAS GRAUTEADAS COM fck ≥ {Num(v.Numero("EmendaFckGraute"), "0")} MPa; ESCORAR A PEÇA SUPERIOR ATÉ A CURA DO GRAUTE;");
            en.Add($"    JOINT AND SLEEVES GROUTED WITH fck ≥ {Inv(v.Numero("EmendaFckGraute"), "0")} MPa; PROP THE UPPER PIECE UNTIL THE GROUT CURES;");
            n++;
        }
        if (TemCordoalhas(v))
        {
            int nc = Cordoalhas(v, b, h).Count;
            double phi = v.Numero("ProtPhi"), sig = v.Numero("ProtSigmaPi"), ptf = sig * TemplateVigaPreMoldada.AreaCordoalha(phi) / 10 / TemplateVigaPreMoldada.KnPorTf;
            bool grad = v.SimNao("ProtLiberacaoGradual");
            pt.Add($"{n}) PROTENSÃO: {nc} CORDOALHAS φ{Num(phi, "0.#")} mm CP-190 RB, σpi = {Num(sig, "0")} MPa ({Num(ptf, "0.0")} tf POR CORDOALHA);");
            pt.Add($"    LIBERAÇÃO {(grad ? "GRADUAL" : "SÚBITA")} COM fcj ≥ {Num(v.Numero("FcjSaque"), "0.#")} MPa;");
            en.Add($"{n}) PRESTRESS: {nc} STRANDS φ{Inv(phi, "0.#")} mm CP-190 RB, σpi = {Inv(sig, "0")} MPa ({Inv(ptf, "0.0")} tf PER STRAND);");
            en.Add($"    {(grad ? "GRADUAL" : "SUDDEN")} RELEASE AT fcj ≥ {Inv(v.Numero("FcjSaque"), "0.#")} MPa;");
        }
        return (pt, en);
    }

    private static string Inv(double x, string f) => x.ToString(f, CultureInfo.InvariantCulture);
}
