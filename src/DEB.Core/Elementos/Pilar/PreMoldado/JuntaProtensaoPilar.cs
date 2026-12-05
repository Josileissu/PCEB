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
    private const string G21 = "17. Emenda (junta entre peças)", G22 = "18. Protensão (pré-tração)", G23 = "19. Ligações com as vigas";
    public const string LigChumbador = "Chumbador", LigCantoneira = "Cantoneira", LigBarraPassante = "BarraPassante";

    private static string NomeLig(string t, bool en) => t == LigChumbador ? (en ? "DOWEL" : "CHUMBADOR") : t == LigCantoneira ? (en ? "WELDED ANGLE" : "CANTONEIRA SOLDADA")
        : (en ? "THROUGH BAR (2ND STAGE)" : "BARRA PASSANTE (2º ESTÁGIO)");
    private static string NomeInterface(string i, bool en) => i == Chaves ? (en ? "SHEAR KEYS" : "CHAVES DE CISALHAMENTO") : i == Lisa ? (en ? "SMOOTH" : "LISA") : (en ? "ROUGH" : "RUGOSA");

    /// <summary>Ligações da tabela que caem dentro do pilar: (y a partir da base em cm, tipo, interface, As).</summary>
    private static List<(double Y, string Tipo, string Interface, double As)> Ligacoes(ValoresTemplate v, double L, List<string> avisos)
    {
        var r = new List<(double, string, string, double)>();
        double cotaBase = v.Numero("CotaBase");
        foreach (var l in v.Tabela("Ligacoes"))
        {
            double y = (ValoresTemplate.NumeroCelula(l, 0) - cotaBase) * 100;
            string tipo = ValoresTemplate.Celula(l, 1);
            if (tipo != LigChumbador && tipo != LigCantoneira && tipo != LigBarraPassante) continue;
            if (y <= 1e-6 || y > L + 1e-6) { avisos.Add($"Ligação com a viga a {FormatarCota(ValoresTemplate.NumeroCelula(l, 0))}: fora do pilar — não desenhada."); continue; }
            r.Add((y, tipo, ValoresTemplate.Celula(l, 2), ValoresTemplate.NumeroCelula(l, 3)));
        }
        return r.OrderByDescending(q => q.Item1).ToList();
    }

    /// <summary>Indicação de cada ligação com a viga ao lado das vistas, sobre a linha do nível.</summary>
    private static void LigacoesNasVistas(Ctx c, ValoresTemplate v, double L, double xFimVistas)
    {
        foreach (var (y, tipo, interf, As) in Ligacoes(v, L, c.R.Avisos))
        {
            double yt = y + 0.4 * c.hV + (c.Idioma == IdiomaDesenho.PTEN ? 1.3 * 0.8 * c.hV : 0);
            foreach (var t in c.Linhas($"LIGAÇÃO: {NomeLig(tipo, false)} (As = {Num(As, "0.00")} cm²), INTERFACE {NomeInterface(interf, false)}",
                                       $"CONNECTION: {NomeLig(tipo, true)} (As = {Inv(As, "0.00")} cm²), {NomeInterface(interf, true)} INTERFACE"))
            { c.Texto(t, xFimVistas + 2 * c.hV, yt, 0.8 * c.hV); yt -= 1.3 * 0.8 * c.hV; }
        }
    }

    /// <summary>
    /// Detalhe da emenda com chapas, 1:20 (tamanho real, textos na escala): elevação do canto com as duas peças, a junta, as chapas de canto
    /// (cantoneira de abas iguais à largura da chapa, rente às faces), as barras soldadas a elas e ancoradas em cada peça, as soldas; e a
    /// planta do canto com a chapa e as barras. As barras entram na relação do aço (as das duas peças). Devolve o x à direita do detalhe.
    /// Hipótese de desenho (05/12, sem modelo do escritório): barras no canto interno da cantoneira, ⌈n/4⌉ por canto, chapa com altura
    /// do cordão por barra + 5 cm, junta de 2 cm.
    /// </summary>
    private static double DetalheEmenda(Ctx c, ValoresTemplate v, double x0, double yTopo)
    {
        if (v["Emenda"] != JuntaChapas) return x0;
        var r = c.R;
        double esc = 20, ht = Ht(c, esc), hv = c.hV;
        double larg = v.Numero("EmendaChapaLarg"), t = v.Numero("EmendaChapaEsp") / 10, phi = v.Numero("EmendaPhi"), anc = v.Numero("EmendaAncoragem");
        double sb = v.Numero("EmendaSoldaBarra"), sc = v.Numero("EmendaSoldaChapas"), fil = v.Numero("EmendaFilete");
        int nb = PosicoesContorno(v.Numero("B"), v.Numero("H"), 1, v.Inteiro("EmendaNx"), v.Inteiro("EmendaNy")).Count, porCanto = (nb + 3) / 4;
        double hp = sb + 5, g = 2;
        // título
        double yt = yTopo;
        foreach (var s in c.Linhas("DETALHE DA EMENDA (CANTO)", "SPLICE DETAIL (CORNER)")) { c.Texto(s, x0, yt, 1.3 * ht); yt -= 2 * ht; }
        c.Texto("ESC. 1:20", x0, yt, 0.8 * ht);
        // elevação: a face vista com o canto à esquerda; junta em yJ
        double xa = x0 + 6 * ht, w = larg + 15, yJ = yt - 6 * ht - anc - 5;
        double yb0 = yJ - anc - 8, yc1 = yJ + g + anc + 8;
        c.Linha(xa, yb0, xa, yJ); c.Linha(xa, yJ, xa + w, yJ);                          // peça inferior: canto e topo
        c.Linha(xa, yJ + g, xa, yc1); c.Linha(xa, yJ + g, xa + w, yJ + g);              // peça superior: canto e base
        c.Tracejada(xa + w, yb0, xa + w, yc1, 4, 2, "ARM-DETALHE");                     // limite do recorte
        // chapas (aba vista) rente à face, uma em cada peça
        foreach (var (y1, y2) in new[] { (yJ - hp, yJ), (yJ + g, yJ + g + hp) })
            r.Contornos.Add(new ContornoTemplate { Fechado = true, Layer = "ARM-INSERTO", Vertices = { (xa, y1), (xa + larg, y1), (xa + larg, y2), (xa, y2) } });
        // barras: por trás da chapa (tracejadas na chapa), ancoradas em cada peça; a de baixo vai para a relação do aço com as duas peças
        double xb = xa + t + phi / 20;
        string aco = string.IsNullOrWhiteSpace(v["LongAco"]) ? "CA-50" : v["LongAco"];
        r.Barras.Add(new BarraTemplate
        {
            Nome = "emenda", Vertices = { (xb, yJ - 1), (xb, yJ - 1 - anc) }, Bitola = phi, Aco = aco, Quantidade = 2 * nb, Escala = esc, Layer = "ARM-BARRA",
            PosicaoDescricao = (xa + larg + 2 * ht, yJ - hp - 2 - (anc - hp) / 2), RotacaoDescricao = Math.PI / 2,
        });
        c.Linha(xb, yJ + g + 1, xb, yJ + g + 1 + anc, "ARM-BARRA");
        // cotas: ancoragem, altura da chapa, largura da chapa
        c.Cota(xa + w + 2, yJ - 1 - anc, xa + w + 2, yJ - 1, xa + w + 2 + 2.5 * ht, yJ - 1 - anc / 2, Math.PI / 2, esc);
        c.Cota(xa + w + 2, yJ + g, xa + w + 2, yJ + g + hp, xa + w + 2 + 2.5 * ht, yJ + g + hp / 2, Math.PI / 2, esc);
        c.Cota(xa, yc1, xa + larg, yc1, xa + larg / 2, yc1 + 2 * ht, 0, esc);
        // indicações (coluna à direita, de cima para baixo, cada uma com a linha de chamada até o que indica)
        double xTx = xa + w + 2 + 6 * ht, yTx = yJ + g + hp, hTx = 0.8 * ht;
        void Indicar(string pt, string en, double alvoX, double alvoY)
        {
            var ls = c.Linhas(pt, en).ToList();
            double y0 = yTx;
            foreach (var q in ls) { c.Texto(q, xTx, yTx, hTx); yTx -= 1.3 * hTx; }
            c.Linha(xTx - 0.3 * ht, y0 + 0.3 * hTx, alvoX, alvoY, "ARM-DETALHE");
            yTx -= 1.5 * hTx;
        }
        Indicar($"SOLDA NA OBRA ENTRE AS CHAPAS: {Num(sc, "0.#")} cm POR CANTO, FILETE {Num(fil, "0.#")} mm (E70)",
                $"FIELD WELD BETWEEN PLATES: {Inv(sc, "0.#")} cm PER CORNER, {Inv(fil, "0.#")} mm FILLET (E70)", xa + larg / 2, yJ + g / 2);
        Indicar($"JUNTA {Num(g, "0")} cm GRAUTEADA (fck ≥ {Num(v.Numero("EmendaFckGraute"), "0")} MPa)",
                $"{Inv(g, "0")} cm GROUTED JOINT (fck ≥ {Inv(v.Numero("EmendaFckGraute"), "0")} MPa)", xa + w - 3, yJ + g / 2);
        Indicar($"CHAPA DE CANTO {Num(larg, "0.#")} + {Num(larg, "0.#")} cm × {Num(t * 10, "0.#")} mm, h = {Num(hp, "0.#")} cm (fy = {Num(v.Numero("EmendaChapaFy"), "0")} MPa)",
                $"CORNER PLATE {Inv(larg, "0.#")} + {Inv(larg, "0.#")} cm × {Inv(t * 10, "0.#")} mm, h = {Inv(hp, "0.#")} cm (fy = {Inv(v.Numero("EmendaChapaFy"), "0")} MPa)", xa + larg, yJ - hp / 3);
        Indicar($"SOLDA BARRA–CHAPA: CORDÃO {Num(sb, "0.#")} cm POR BARRA", $"BAR–PLATE WELD: {Inv(sb, "0.#")} cm PER BAR", xb, yJ - 2 * hp / 3);
        double xFim = xTx + 60 * 0.8 * ht * 0.75;
        // planta do canto: as duas abas da chapa rente às faces e as barras no canto interno
        double px = xa, py = yb0 - 14 * ht - larg - 5;
        double yPl = py + larg + 9 + 3 * ht;
        foreach (var s in c.Linhas("PLANTA DO CANTO", "CORNER PLAN")) { c.Texto(s, px, yPl, 1.0 * ht); yPl -= 1.6 * ht; }
        c.Linha(px, py, px, py + larg + 8); c.Linha(px, py, px + larg + 8, py);
        r.Contornos.Add(new ContornoTemplate { Fechado = true, Layer = "ARM-INSERTO",
            Vertices = { (px, py), (px + larg, py), (px + larg, py + t), (px + t, py + t), (px + t, py + larg), (px, py + larg) } });
        for (int k = 0; k < porCanto; k++)
        {
            // a 1ª no canto; as outras ao longo das abas, alternando
            double d = (k + 1) / 2 * (phi / 10 + 2);
            double bx = px + t + phi / 20 + (k % 2 == 1 ? d : 0), by = py + t + phi / 20 + (k % 2 == 0 && k > 0 ? d : 0);
            r.Circulos.Add(new CirculoTemplate { X = bx, Y = by, Raio = phi / 20, Layer = "ARM-BARRA-SECAO" });
        }
        c.Cota(px, py - 2, px + larg, py - 2, px + larg / 2, py - 2 - 2 * ht, 0, esc);
        c.Texto($"{porCanto} φ{Num(phi, "0.#")} / {(c.Idioma == IdiomaDesenho.EN ? "CORNER" : "CANTO")}", px + larg + 3, py + t + 1, 0.8 * ht);
        c.Texto($"e = {Num(t * 10, "0.#")} mm", px + larg + 3, py - 1.5 * ht, 0.8 * ht);
        return Math.Max(xFim, xa + w + 20);
    }

    private static void NotaLigacoes(ValoresTemplate v, double L, List<string> pt, List<string> en, ref int n)
    {
        var ls = Ligacoes(v, L, new List<string>());
        if (ls.Count == 0) return;
        pt.Add($"{n}) LIGAÇÕES COM AS VIGAS (VER AS INDICAÇÕES NOS NÍVEIS):");
        en.Add($"{n}) BEAM CONNECTIONS (SEE THE LEVEL MARKS):");
        foreach (var q in ls)
        {
            pt.Add($"    {FormatarCota(v.Numero("CotaBase") + q.Y / 100)}: {NomeLig(q.Tipo, false)}, As = {Num(q.As, "0.00")} cm², INTERFACE {NomeInterface(q.Interface, false)};");
            en.Add($"    {FormatarCota(v.Numero("CotaBase") + q.Y / 100)}: {NomeLig(q.Tipo, true)}, As = {Inv(q.As, "0.00")} cm², {NomeInterface(q.Interface, true)} INTERFACE;");
        }
        n++;
    }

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

        new ParametroTemplate
        {
            Grupo = G23, Nome = "Ligacoes", Rotulo = "Ligações com as vigas", Tipo = TipoParametro.Tabela, NomeItem = "ligação", Padrao = "",
            Descricao = "Uma linha por nível com ligação: cota (m), tipo (chumbador, cantoneira soldada ou barra passante no 2º estágio), interface e a armadura (cm²).",
            Colunas =
            {
                new ColunaTabela { Nome = "Cota", Rotulo = "Cota (m)", Tipo = TipoParametro.Numero, Padrao = "0.00", Largura = 80 },
                new ColunaTabela { Nome = "Tipo", Rotulo = "Tipo", Tipo = TipoParametro.Opcao, Opcoes = { LigChumbador, LigCantoneira, LigBarraPassante }, Padrao = LigChumbador, Largura = 110 },
                new ColunaTabela { Nome = "Interface", Rotulo = "Interface", Tipo = TipoParametro.Opcao, Opcoes = { Lisa, Rugosa, Chaves }, Padrao = Rugosa, Largura = 120 },
                new ColunaTabela { Nome = "As", Rotulo = "Armadura (cm²)", Tipo = TipoParametro.Numero, Padrao = "0", Largura = 90 },
            },
        },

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
                pt.Add($"    SOLDADAS EM 4 CHAPAS DE CANTO (ABAS DE {Num(v.Numero("EmendaChapaLarg"), "0.#")} cm) × {Num(v.Numero("EmendaChapaEsp"), "0.#")} mm (fy = {Num(v.Numero("EmendaChapaFy"), "0")} MPa), CORDÃO DE {Num(v.Numero("EmendaSoldaBarra"), "0.#")} cm POR BARRA;");
                pt.Add($"    CHAPAS DAS DUAS PEÇAS SOLDADAS NA OBRA: CORDÃO DE {Num(v.Numero("EmendaSoldaChapas"), "0.#")} cm POR CANTO, FILETE {Num(v.Numero("EmendaFilete"), "0.#")} mm (E70);");
                en.Add($"    WELDED TO 4 CORNER PLATES ({Inv(v.Numero("EmendaChapaLarg"), "0.#")} cm LEGS) × {Inv(v.Numero("EmendaChapaEsp"), "0.#")} mm (fy = {Inv(v.Numero("EmendaChapaFy"), "0")} MPa), {Inv(v.Numero("EmendaSoldaBarra"), "0.#")} cm WELD PER BAR;");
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
            n++;
        }
        NotaLigacoes(v, v.Numero("L"), pt, en, ref n);
        return (pt, en);
    }

    private static string Inv(double x, string f) => x.ToString(f, CultureInfo.InvariantCulture);
}
