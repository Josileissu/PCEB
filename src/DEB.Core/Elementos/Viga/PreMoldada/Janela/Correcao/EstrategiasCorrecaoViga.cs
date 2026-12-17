using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada.Janela;

/// <summary>
/// Uma estratégia de correção: muda um dado da viga em passos (1 = a menor mudança). <see cref="Aplicar"/> altera a viga no passo
/// pedido e devolve o resumo da mudança, ou null quando o passo passa do limite da estratégia.
/// </summary>
public sealed class EstrategiaCorrecao
{
    public string Id { get; set; } = "";
    public string Titulo { get; set; } = "";
    /// <summary>Assuntos das verificações em que a estratégia é tentada (<see cref="EstrategiasCorrecaoViga.Assunto"/>).</summary>
    public string[] Assuntos { get; set; } = new string[0];
    public int Passos { get; set; } = 1;
    /// <summary>O efeito não cresce sempre com o passo (posição das alças): testa passo a passo em vez de bisseção.</summary>
    public bool Varredura { get; set; }
    public Func<DadosVigaJanela, bool> Vale { get; set; } = _ => true;
    public Func<DadosVigaJanela, int, string> Aplicar { get; set; }
}

/// <summary>
/// Catálogo das estratégias do botão "Corrigir" (D63, item 1). O cálculo já dimensiona a armadura sozinho; o que sobra em NÃO ATENDE
/// pede mudança de seção, material, protensão, içamento ou do mínimo de armadura que o engenheiro fixou — é isso que as estratégias
/// mudam. Cada uma é tentada só nos assuntos em que faz sentido; a verificação de assunto desconhecido tenta todas.
/// </summary>
public static class EstrategiasCorrecaoViga
{
    // assuntos das verificações (pelo grupo)
    public const string Flexao = "flexao", Cortante = "cortante", Torcao = "torcao", Servico = "servico", Icamento = "icamento", Ato = "ato",
        TensoesServico = "tensoes", Ancoragem = "ancoragem", Negativa = "negativa", Aba = "aba", Capa = "capa", Estabilidade = "estabilidade",
        Cobrimento = "cobrimento", Longitudinal = "longitudinal", Estribos = "estribos", Dente = "dente", Outro = "outro";

    /// <summary>Assunto da verificação pelo código e pelo grupo dela.</summary>
    public static string Assunto(string codigo, string grupo)
    {
        string g = (grupo ?? "").ToLowerInvariant();
        bool Tem(params string[] ps) => ps.Any(p => g.Contains(p));
        if (Tem("cobrimento")) return Cobrimento;
        if (Tem("dente", "consolo", "fretagem")) return Dente;
        if (Tem("içamento")) return Icamento;
        if (Tem("ato da protensão", "tensões no aço", "concretagem")) return Ato;
        if (Tem("protensão — serviço")) return codigo == "KP19" ? Servico : TensoesServico;
        if (Tem("flexão")) return Flexao;
        if (Tem("cisalhamento")) return Cortante;
        if (Tem("torção")) return Torcao;
        if (Tem("serviço", "deformação")) return Servico;
        if (Tem("ancoragem")) return Ancoragem;
        if (Tem("negativa")) return Negativa;
        if (Tem("aba")) return Aba;
        if (Tem("capa")) return Capa;
        if (Tem("estabilidade")) return Estabilidade;
        if (Tem("longitudinal")) return Longitudinal;
        if (Tem("estribo")) return Estribos;
        return Outro;
    }

    /// <summary>As estratégias a tentar para a verificação, na ordem do catálogo.</summary>
    public static IEnumerable<EstrategiaCorrecao> Para(string codigo, string grupo)
    {
        string a = Assunto(codigo, grupo);
        return Todas.Where(e => a == Outro || e.Assuntos.Contains(a));
    }

    public static readonly IReadOnlyList<EstrategiaCorrecao> Todas = Montar();

    // ------------------------------------------------------------------ leitura e escrita dos valores

    private static double Num(DadosVigaJanela d, string nome) => d.Valores.Numero(nome);
    private static string T(double x) => Fmt.Virgula(x, "0.##");
    private static void Def(DadosVigaJanela d, string nome, double x) => d.Valores[nome] = Fmt.N(x, "0.##");

    /// <summary>Soma <paramref name="passo"/>·k ao parâmetro, até <paramref name="max"/>; resumo "rótulo: a → b un".</summary>
    private static string Somar(DadosVigaJanela d, string nome, int k, double passo, double max, string rotulo, string un)
    {
        double a = Num(d, nome), b = a + passo * k;
        if (passo > 0 ? b > max + 1e-9 : b < max - 1e-9) return null;
        Def(d, nome, b);
        return $"{rotulo}: {T(a)} → {T(b)} {un}";
    }

    private static bool Igual(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string[] Celulas(string[] l, int n)
    {
        var r = l.Select(c => c ?? "").ToList();
        while (r.Count < n) r.Add("");
        return r.ToArray();
    }

    // ------------------------------------------------------------------ longitudinais (o mínimo que a proposta respeita)

    private const int ColQtd = 1, ColBitola = 2, ColCamada = 3;

    /// <summary>Linha da função na 1ª camada (a que recebe as barras a mais); -1 se não há.</summary>
    private static int LinhaLong(List<string[]> t, string funcao)
    {
        int i = t.FindIndex(l => Igual(ValoresTemplate.Celula(l, 0), funcao) && ValoresTemplate.NumeroCelula(l, ColCamada, 1) <= 1);
        return i >= 0 ? i : t.FindIndex(l => Igual(ValoresTemplate.Celula(l, 0), funcao));
    }

    private static string DescLong(string[] l) => l == null ? "sem barra fixada"
        : $"{ValoresTemplate.Celula(l, ColQtd)} ø{T(ValoresTemplate.NumeroCelula(l, ColBitola))}";

    /// <summary>k barras a mais na função (sem linha: 2 ø12,5 + k − 1).</summary>
    private static string MaisBarras(DadosVigaJanela d, string funcao, int k, string rotulo)
    {
        var t = d.Valores.Tabela("Longitudinais");
        int i = LinhaLong(t, funcao);
        string antes = DescLong(i >= 0 ? t[i] : null);
        if (i < 0) { t.Insert(0, new[] { funcao, (1 + k).ToString(), "12.5", "1", "0", "0", "", "" }); i = 0; }
        else
        {
            var l = Celulas(t[i], 8);
            l[ColQtd] = ((int)ValoresTemplate.NumeroCelula(l, ColQtd) + k).ToString();
            t[i] = l;
        }
        d.Valores["Longitudinais"] = ValoresTemplate.JuntarTabela(t);
        return $"{rotulo} mínima: {antes} → {DescLong(t[i])}";
    }

    /// <summary>k bitolas acima na função (a linha tem de existir).</summary>
    private static string BitolaAcima(DadosVigaJanela d, string funcao, int k, string rotulo)
    {
        var t = d.Valores.Tabela("Longitudinais");
        int i = LinhaLong(t, funcao);
        if (i < 0) return null;
        var l = Celulas(t[i], 8);
        double phi = ValoresTemplate.NumeroCelula(l, ColBitola);
        var acima = CalculoViga.BitolasLong.Where(b => b > phi + 1e-6).ToList();
        if (k > acima.Count) return null;
        string antes = DescLong(l);
        l[ColBitola] = Fmt.N(acima[k - 1]);
        t[i] = l;
        d.Valores["Longitudinais"] = ValoresTemplate.JuntarTabela(t);
        return $"{rotulo} mínima: {antes} → {DescLong(l)}";
    }

    private static bool ComCapa(DadosVigaJanela d) => d.Valores.SimNao("SegEstagio");

    // ------------------------------------------------------------------ cordoalhas (Fiada | Qtd | Bitola | IsolE | IsolD | Força)

    private const int CFiada = 0, CQtd = 1, CBit = 2, CIsolE = 3, CIsolD = 4, CForca = 5;

    private static List<string[]> Cordoalhas(DadosVigaJanela d) => d.Valores.Tabela("Cordoalhas").Select(l => Celulas(l, 6)).ToList();
    private static int Qtd(string[] l) => (int)ValoresTemplate.NumeroCelula(l, CQtd);
    private static bool Isolada(string[] l) => ValoresTemplate.NumeroCelula(l, CIsolE) > 0 || ValoresTemplate.NumeroCelula(l, CIsolD) > 0;
    private static string DescCord(List<string[]> t) => t.Count == 0 ? "sem cordoalhas" : string.Join(" + ", t.Select(l =>
        $"{Qtd(l)} ø{T(ValoresTemplate.NumeroCelula(l, CBit))} na fiada {T(ValoresTemplate.NumeroCelula(l, CFiada))}" +
        (Isolada(l) ? $" (isoladas {T(ValoresTemplate.NumeroCelula(l, CIsolE))}/{T(ValoresTemplate.NumeroCelula(l, CIsolD))} cm)" : "")));

    private static string Gravar(DadosVigaJanela d, List<string[]> antes, List<string[]> t, string rotulo)
    {
        d.Valores["Cordoalhas"] = ValoresTemplate.JuntarTabela(t);
        return $"{rotulo}: {DescCord(antes)} → {DescCord(t)}";
    }

    /// <summary>Linha da fiada mais baixa, de preferência sem isolamento.</summary>
    private static int LinhaDeBaixo(List<string[]> t) => t.Count == 0 ? -1 : Enumerable.Range(0, t.Count)
        .OrderBy(i => ValoresTemplate.NumeroCelula(t[i], CFiada)).ThenBy(i => Isolada(t[i]) ? 1 : 0).First();

    private static string MaisCordoalhas(DadosVigaJanela d, int k)
    {
        var t = Cordoalhas(d); var antes = Cordoalhas(d);
        int i = LinhaDeBaixo(t);
        if (i < 0) return null;
        t[i][CQtd] = (Qtd(t[i]) + k).ToString();
        return Gravar(d, antes, t, "Cordoalhas");
    }

    private static string MenosCordoalhas(DadosVigaJanela d, int k)
    {
        var t = Cordoalhas(d); var antes = Cordoalhas(d);
        if (t.Sum(Qtd) - k < 1) return null;
        for (int q = 0; q < k; q++)
        {
            // tira da linha com mais cordoalhas (das de baixo primeiro)
            int i = Enumerable.Range(0, t.Count).OrderByDescending(j => Qtd(t[j])).ThenBy(j => ValoresTemplate.NumeroCelula(t[j], CFiada)).First();
            t[i][CQtd] = (Qtd(t[i]) - 1).ToString();
        }
        t.RemoveAll(l => Qtd(l) <= 0);
        return Gravar(d, antes, t, "Cordoalhas");
    }

    /// <summary>Cordoalhas junto do topo (fiada a 5 cm do topo, na grade de 5 cm): k + 1 cordoalhas iguais às de baixo.</summary>
    private static string CordoalhasNoTopo(DadosVigaJanela d, int k)
    {
        var t = Cordoalhas(d); var antes = Cordoalhas(d);
        int i = LinhaDeBaixo(t);
        if (i < 0) return null;
        int fiada = (int)Math.Floor((Num(d, "H") - 5) / 5 + 1e-9);
        if (fiada <= t.Max(l => ValoresTemplate.NumeroCelula(l, CFiada))) return null;
        t.Add(new[] { fiada.ToString(), (k + 1).ToString(), t[i][CBit], "0", "0", t[i][CForca] });
        return Gravar(d, antes, t, "Cordoalhas no topo");
    }

    /// <summary>
    /// Isolamento nas pontas, 50 cm por passo: aumenta o das linhas já isoladas; sem linha isolada, separa parte das cordoalhas da
    /// linha de baixo (1 em 2 ou 3, 2 em 4 a 7, 4 em 8 ou mais) e isola.
    /// </summary>
    private static string Isolar(DadosVigaJanela d, int k)
    {
        var t = Cordoalhas(d); var antes = Cordoalhas(d);
        double comp = 50.0 * k;
        if (comp > Num(d, "L") / 4 + 1e-9) return null;
        if (t.Any(Isolada))
        {
            foreach (var l in t.Where(Isolada))
            {
                l[CIsolE] = Fmt.N(ValoresTemplate.NumeroCelula(l, CIsolE) + comp);
                l[CIsolD] = Fmt.N(ValoresTemplate.NumeroCelula(l, CIsolD) + comp);
            }
            return Gravar(d, antes, t, "Isolamento nas pontas");
        }
        int i = LinhaDeBaixo(t);
        if (i < 0 || Qtd(t[i]) < 2) return null;
        int n = Qtd(t[i]) >= 8 ? 4 : Qtd(t[i]) >= 4 ? 2 : 1;
        var nova = (string[])t[i].Clone();
        nova[CQtd] = n.ToString(); nova[CIsolE] = Fmt.N(comp); nova[CIsolD] = Fmt.N(comp);
        t[i][CQtd] = (Qtd(t[i]) - n).ToString();
        t.Insert(i + 1, nova);
        return Gravar(d, antes, t, "Isolamento nas pontas");
    }

    private static string MenosForca(DadosVigaJanela d, int k)
    {
        var t = Cordoalhas(d);
        if (t.Count == 0) return null;
        double f0 = t.Max(l => ValoresTemplate.NumeroCelula(l, CForca)), f1 = f0 - 0.5 * k;
        if (f1 < 8 - 1e-9) return null;
        foreach (var l in t) l[CForca] = Fmt.N(Math.Min(ValoresTemplate.NumeroCelula(l, CForca), f1), "0.##");
        d.Valores["Cordoalhas"] = ValoresTemplate.JuntarTabela(t);
        return $"Força de protensão por cordoalha: {T(f0)} → {T(f1)} tf";
    }

    // ------------------------------------------------------------------ demais mudanças

    private static string Ramos(DadosVigaJanela d, int k)
    {
        int a = Math.Max(TemplateVigaPreMoldada.RamosEstribo(d.Valores, true), TemplateVigaPreMoldada.RamosEstribo(d.Valores, false)), b = a + 2 * k;
        if (b > 6) return null;
        d.Valores[TemplateVigaPreMoldada.ParRamosPonta] = b.ToString();
        d.Valores[TemplateVigaPreMoldada.ParRamosVao] = b.ToString();
        return $"Estribos: {a} → {b} ramos";
    }

    private static readonly string[] Cobrimentos = { "CobFundo", "CobTopo", "CobLateral", "CobPontas" };

    private static string CobrimentoMaior(DadosVigaJanela d, int k)
    {
        double a = Cobrimentos.Min(n => Num(d, n)), b = a + 0.5 * k;
        if (b > 5 + 1e-9) return null;
        foreach (string n in Cobrimentos) if (Num(d, n) < b) Def(d, n, b);
        return $"Cobrimento: {T(a)} → {T(b)} cm (fundo, topo, laterais e pontas)";
    }

    private static readonly double[] Agregados = { 25, 19, 12.5, 9.5 };

    private static string AgregadoMenor(DadosVigaJanela d, int k)
    {
        double a = Num(d, "DiamAgregado");
        var menores = Agregados.Where(x => x < a - 1e-6).ToList();
        if (k > menores.Count) return null;
        Def(d, "DiamAgregado", menores[k - 1]);
        return $"Diâmetro máximo do agregado: {T(a)} → {T(menores[k - 1])} mm";
    }

    private static string FcjSaque(DadosVigaJanela d, int k)
    {
        double a = Num(d, "FcjSaque"), b = a + 2.5 * k;
        if (b > Num(d, "Fck") + 1e-9) return null;
        Def(d, "FcjSaque", b);
        if (Num(d, "FcjMontagem") > 0 && Num(d, "FcjMontagem") < b) Def(d, "FcjMontagem", b);
        return $"fcj no saque: {T(a)} → {T(b)} MPa";
    }

    /// <summary>Porta-estribo (a armadura superior da peça com capa): o k-ésimo arranjo de 2 a 4 barras de ø5 a ø10 com mais área que o atual.</summary>
    private static string PortaEstriboMaior(DadosVigaJanela d, int k)
    {
        int n0 = d.Valores.Inteiro("PortaEstriboQtd");
        double phi0 = Num(d, "PortaEstriboBitola"), a0 = n0 * CalculoViga.A(phi0);
        var maiores = (from phi in new[] { 5, 6.3, 8, 10 } from n in new[] { 2, 3, 4 }
                       where n * CalculoViga.A(phi) > a0 + 1e-6 orderby n * CalculoViga.A(phi), n select (n, phi)).ToList();
        if (k > maiores.Count) return null;
        var (n1, phi1) = maiores[k - 1];
        d.Valores["PortaEstriboQtd"] = n1.ToString();
        Def(d, "PortaEstriboBitola", phi1);
        return $"Porta-estribo: {n0} ø{T(phi0)} → {n1} ø{T(phi1)}";
    }

    private static string Alcas(DadosVigaJanela d, int k, double passo)
    {
        if (!d.Valores.SimNao("Alcas") || Num(d, "AlcaX1") > 0 || Num(d, "AlcaX2") > 0) return null;
        return Somar(d, "AlcaPct", k, passo, passo > 0 ? 30 : 5, "Alças: distância às pontas", "% do comprimento");
    }

    // ------------------------------------------------------------------ ligação semirrígida (D76)

    /// <summary>αR das duas pontas ± k·passo, dentro de [0,02; 0,85]; null fora da faixa ou sem o modelo semirrígido.</summary>
    private static string AlfaR(DadosVigaJanela d, int k, double passo)
    {
        var e = d.Entrada;
        if (!e.Semirrigido) return null;
        double a0 = e.AlfaRE, b0 = e.AlfaRD, a1 = Math.Round(a0 + k * passo, 3), b1 = Math.Round(b0 + k * passo, 3);
        if (a1 < 0.02 || b1 < 0.02 || a1 > 0.85 || b1 > 0.85) return null;
        e.AlfaRE = a1; e.AlfaRD = b1;
        return Math.Abs(a0 - b0) < 1e-9 ? $"αR da ligação: {T(a0)} → {T(a1)}" : $"αR da ligação: {T(a0)}/{T(b0)} → {T(a1)}/{T(b1)}";
    }

    // ------------------------------------------------------------------ catálogo

    private static List<EstrategiaCorrecao> Montar()
    {
        bool Alma(DadosVigaJanela d) => !d.Poligonal;                 // b e h só valem na seção do template (alma + aba)
        bool Prot(DadosVigaJanela d) => d.Protendida;
        bool TemAba(DadosVigaJanela d) => !d.Poligonal && d.Forma != "ret";
        EstrategiaCorrecao E(string id, string titulo, int passos, Func<DadosVigaJanela, int, string> aplicar, params string[] assuntos) =>
            new EstrategiaCorrecao { Id = id, Titulo = titulo, Passos = passos, Aplicar = aplicar, Assuntos = assuntos };
        EstrategiaCorrecao Se(EstrategiaCorrecao e, Func<DadosVigaJanela, bool> vale, bool varredura = false) { e.Vale = vale; e.Varredura = varredura; return e; }

        return new List<EstrategiaCorrecao>
        {
            // D76 (K52): o αR adotado na análise até o da ligação (a negativa proposta muda junto); o modelo rotulado na envoltória
            Se(E("alfaR+", "αR adotado maior", 40, (d, k) => AlfaR(d, k, 0.02), Negativa), d => d.Entrada.Semirrigido, varredura: true),
            Se(E("alfaR-", "αR adotado menor", 40, (d, k) => AlfaR(d, k, -0.02), Negativa), d => d.Entrada.Semirrigido, varredura: true),
            Se(E("rotulado", "Modelo rotulado na envoltória", 1, (d, k) => { d.Entrada.Rotulado = true; return "Modelo rotulado ligado na envoltória"; }, Negativa),
                d => !d.Entrada.Rotulado),
            // armadura passiva: o mínimo fixado pelo engenheiro (a proposta do cálculo parte dele)
            E("inf+", "Mais barras na armadura inferior", 8, (d, k) => MaisBarras(d, TemplateVigaPreMoldada.FInferior, k, "Armadura inferior"),
                Flexao, Servico, Ancoragem, Ato, Longitudinal),
            E("infø", "Bitola maior na armadura inferior", 4, (d, k) => BitolaAcima(d, TemplateVigaPreMoldada.FInferior, k, "Armadura inferior"),
                Flexao, Ancoragem, Ato, Longitudinal),
            Se(E("sup+", "Mais barras na armadura superior", 6, (d, k) => MaisBarras(d, TemplateVigaPreMoldada.FSuperior, k, "Armadura superior"),
                Icamento, Ato, Negativa, Flexao), d => TemplateVigaPreMoldada.SuperiorNaPeca(d.Valores)),
            Se(E("supø", "Bitola maior na armadura superior", 4, (d, k) => BitolaAcima(d, TemplateVigaPreMoldada.FSuperior, k, "Armadura superior"),
                Icamento, Ato, Negativa, Flexao), d => TemplateVigaPreMoldada.SuperiorNaPeca(d.Valores)),
            Se(E("pe", "Porta-estribo maior", 11, PortaEstriboMaior, Icamento, Ato), ComCapa),
            // estribos
            E("ramos", "Mais ramos nos estribos", 2, Ramos, Cortante, Estribos, Torcao),
            // protensão
            Se(E("cord+", "Mais cordoalhas", 8, MaisCordoalhas, Flexao, Servico, TensoesServico, Ancoragem), Prot),
            Se(E("cord-", "Menos cordoalhas", 6, MenosCordoalhas, Icamento, Ato, TensoesServico, Flexao), Prot),
            Se(E("cordtopo", "Cordoalhas junto do topo", 3, CordoalhasNoTopo, Icamento, Ato, TensoesServico), Prot),
            Se(E("isolar", "Isolar cordoalhas nas pontas", 8, Isolar, Icamento, Ato, TensoesServico), Prot, varredura: true),
            Se(E("forca-", "Menor força de protensão por cordoalha", 8, MenosForca, Icamento, Ato, TensoesServico), Prot),
            // içamento e produção
            Se(E("alcas-", "Alças mais perto das pontas", 6, (d, k) => Alcas(d, k, -2.5), Icamento), d => true, varredura: true),
            Se(E("alcas+", "Alças mais longe das pontas", 4, (d, k) => Alcas(d, k, 2.5), Icamento), d => true, varredura: true),
            E("fcj", "Sacar a peça com fcj maior", 8, FcjSaque, Icamento, Ato),
            Se(E("fcjmont", "Montar a peça com fcj maior", 6, (d, k) => Somar(d, "FcjMontagem", k, 2.5, Num(d, "Fck"), "fcj na montagem", "MPa"), Ato, Servico),
                d => Num(d, "FcjMontagem") > 0),
            // seção e material
            Se(E("h", "Aumentar a altura da viga", 10, (d, k) => Somar(d, "H", k, 5, 300, "Altura h", "cm"),
                Flexao, Cortante, Torcao, Servico, Icamento, Ato, TensoesServico, Negativa, Longitudinal, Dente), Alma),
            Se(E("b", "Aumentar a largura da viga", 8, (d, k) => Somar(d, "B", k, 5, 150, "Largura b", "cm"),
                Flexao, Cortante, Torcao, Servico, Ato, TensoesServico, Negativa, Capa, Estabilidade, Longitudinal, Estribos, Dente), Alma),
            E("fck", "Aumentar o fck", 6, (d, k) => Somar(d, "Fck", k, 5, 90, "fck", "MPa"),
                Flexao, Cortante, Torcao, Servico, TensoesServico, Ancoragem, Negativa, Aba, Capa, Dente),
            Se(E("abah", "Aumentar a altura da aba", 8, (d, k) => Somar(d, "AbaAltura", k, 2.5, Num(d, "H"), "Altura da aba", "cm"), Aba), TemAba),
            E("apoio", "Aumentar o comprimento do apoio", 6, (d, k) => Somar(d, "ApoioComp", k, 2.5, 40, "Comprimento do apoio", "cm"), Dente, Ancoragem),
            // cobrimento e agregado
            E("cob", "Aumentar o cobrimento", 7, CobrimentoMaior, Cobrimento),
            Se(E("ac", "Concreto com a/c ≤ 0,45", 1, (d, k) => { d.Valores["AguaCimento045"] = "Sim"; return "Relação a/c ≤ 0,45: Não → Sim"; }, Cobrimento),
                d => !d.Valores.SimNao("AguaCimento045")),
            E("agregado", "Agregado graúdo menor", 3, AgregadoMenor, Cobrimento, Longitudinal),
        };
    }
}
