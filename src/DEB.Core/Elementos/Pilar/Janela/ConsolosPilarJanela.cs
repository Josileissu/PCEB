using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Elementos.Consolo;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Consolo da janela: tipo do catálogo (ARMCONSOLOS), faces apresentadas ("1", "1 e 3"…), topo a partir do pé, deslocamento.</summary>
public sealed class ConsoloJanela
{
    public string Tipo { get; set; } = "";
    public string Faces { get; set; } = "1";
    /// <summary>Topo do consolo, cm a partir do pé do pilar (a mesma medida "base → topo" do template PP-1).</summary>
    public double Cota { get; set; }
    public double Desl { get; set; }
}

/// <summary>A carga de uma face de consolo, reconhecida nas cargas da janela.</summary>
public sealed class CargaFaceConsolo
{
    public int Face { get; set; }
    public double Vg { get; set; }
    public double Vq { get; set; }
    /// <summary>Força horizontal variável característica (frenagem transversal da ponte rolante), kN.</summary>
    public double Hq { get; set; }
    /// <summary>Distância da carga à face do pilar (cm), pela excentricidade.</summary>
    public double A { get; set; }
    public List<string> Nomes { get; } = new List<string>();
}

/// <summary>
/// D75, etapa 3 (04/12/2026, consolos): os consolos da janela pelo catálogo do ARMCONSOLOS (mesma lista e mesmas faces do template
/// PP-1: 1 = −x, 2 = −y, 3 = +x, 4 = +y). A carga de cada face sai sozinha das cargas da janela: as verticais a até
/// <see cref="ToleranciaCota"/> do topo do consolo cuja excentricidade cai fora daquela face (|e| maior que a meia dimensão); a = |e| − meia
/// dimensão. O cálculo é o do consolo do projeto (<see cref="CalculoConsolo"/>, NBR 9062 7.3), com a armadura do tipo do catálogo.
/// </summary>
public static class ConsolosPilarJanela
{
    public const double ToleranciaCota = 30;

    public static IReadOnlyList<TipoConsolo> Catalogo => TemplatePilarPreMoldado.Catalogo;

    /// <summary>Faces apresentadas (1 a 4) do texto ("1", "1 e 3", "2,4").</summary>
    public static List<int> Faces(string s) => (s ?? "").Split(new[] { ',', ';', ' ', '/', 'e', 'E', '+' }, StringSplitOptions.RemoveEmptyEntries)
        .Select(x => int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0)
        .Where(n => n >= 1 && n <= 4).Distinct().OrderBy(n => n).ToList();

    /// <summary>Direção e sinal da face: 1 = −x, 3 = +x, 2 = −y, 4 = +y.</summary>
    public static (char Dir, int Sinal) Direcao(int face) => face switch { 1 => ('x', -1), 3 => ('x', 1), 2 => ('y', -1), _ => ('y', 1) };

    /// <summary>A carga de uma face: as verticais no nível do consolo que caem fora dela.</summary>
    public static CargaFaceConsolo Carga(DadosPilarJanela d, ConsoloJanela c, int face)
    {
        var (dir, sg) = Direcao(face);
        double meia = (dir == 'x' ? d.B : d.H) / 2;
        var r = new CargaFaceConsolo { Face = face };
        double soma = 0, momento = 0;
        foreach (var q in d.Cargas)
        {
            if (q.Caso != CasoCargaPilar.G && q.Caso != CasoCargaPilar.Q) continue;
            if (Math.Abs(q.Cota - c.Cota) > ToleranciaCota || Math.Abs(q.N) < 1e-9) continue;
            double e = dir == 'x' ? q.Ex : q.Ey;
            if (e * sg <= meia + 1e-6) continue;
            if (q.Caso == CasoCargaPilar.G) r.Vg += q.N; else r.Vq += q.N;
            soma += Math.Abs(q.N); momento += Math.Abs(q.N) * (Math.Abs(e) - meia);
            if (!r.Nomes.Contains(q.Nome)) r.Nomes.Add(q.Nome);
        }
        // ponte rolante: a reação máxima (com o impacto) e a frenagem transversal, se o trilho cai neste consolo e nesta face
        var p = PonteRolanteJanela.Cargas(d);
        if (p != null && d.PonteFace == face && Math.Abs(d.PonteCota - c.Cota) <= ToleranciaCota && p.RMax > 0)
        {
            r.Vq += p.RMax; r.Hq += p.HT;
            soma += p.RMax; momento += p.RMax * Math.Max(0, d.PonteExc - meia);
            r.Nomes.Add("ponte rolante");
        }
        r.A = soma > 0 ? momento / soma : 0;
        return r;
    }

    /// <summary>Geometria e armadura do tipo, para o cálculo.</summary>
    public static DadosConsolo Dados(DadosPilarJanela d, ConsoloJanela c, TipoConsolo t, int face) => new DadosConsolo
    {
        Nome = $"{t.Nome}, face {face}, topo a {Fmt.Virgula(c.Cota, "0.#")} cm",
        B = t.B, A = t.A, H = t.H, H1 = Math.Min(t.H1, t.H), Cob = d.Cobrimento,
        TirN = Math.Max(1, t.TirN), TirPhi = t.TirPhi, TirAlca = t.Laco, CostN = t.CostN, CostPhi = t.CostPhi,
        VertN = t.VertN, VertPhi = t.VertPhi, FckMPa = d.Fck, FykMPa = d.Fyk,
    };

    /// <summary>Erros de dados dos consolos (tipo, faces, cota).</summary>
    public static IEnumerable<string> Validar(DadosPilarJanela d)
    {
        int k = 0;
        foreach (var c in d.Consolos)
        {
            k++;
            var t = TipoConsolo.Obter(Catalogo, c.Tipo);
            var fs = Faces(c.Faces);
            if (t == null) yield return $"Consolo {k}: tipo \"{c.Tipo}\" não existe no catálogo (ARMCONSOLOS).";
            else if (fs.Count == 0) yield return $"Consolo {k}: nenhuma face válida (1 a 4).";
            else if (t.Duplo && !((fs.Contains(1) && fs.Contains(3)) || (fs.Contains(2) && fs.Contains(4))))
                yield return $"Consolo {k}: o tipo \"{t.Nome}\" é duplo e precisa de duas faces opostas (1 e 3 ou 2 e 4).";
            else if (t != null && (c.Cota - t.H < d.Embutimento - 1e-6 || c.Cota > d.Comprimento + 1e-6))
                yield return $"Consolo {k}: fora do trecho acima do cálice (topo a {Fmt.Virgula(c.Cota, "0.#")} cm do pé).";
        }
    }

    /// <summary>Resultado do cálculo de uma face (para o relatório e o desenho).</summary>
    public sealed class Calculado
    {
        public int Indice { get; set; }
        public ConsoloJanela Consolo { get; set; }
        public TipoConsolo Tipo { get; set; }
        public CargaFaceConsolo Carga { get; set; }
        public ResultadoConsolo Resultado { get; set; }
    }

    /// <summary>Calcula cada face com carga; as faces sem carga ficam sem resultado (avisadas por quem chama).</summary>
    public static List<Calculado> Calcular(DadosPilarJanela d)
    {
        var r = new List<Calculado>();
        int k = 0;
        foreach (var c in d.Consolos)
        {
            k++;
            var t = TipoConsolo.Obter(Catalogo, c.Tipo);
            if (t == null) continue;
            foreach (int f in Faces(c.Faces))
            {
                var q = Carga(d, c, f);
                var it = new Calculado { Indice = k, Consolo = c, Tipo = t, Carga = q };
                if (q.Vg + q.Vq > 1e-9)
                    it.Resultado = CalculoConsolo.Calcular(Dados(d, c, t, f), new CargaConsolo { Vg = q.Vg, Vq = q.Vq, Hq = q.Hq, A = q.A, Origem = string.Join(", ", q.Nomes) });
                r.Add(it);
            }
        }
        return r;
    }

    /// <summary>Linhas da tabela "Consolos" do template PP-1 (tipo, faces, base → topo, deslocamento; apoio sem informação).</summary>
    public static IEnumerable<string[]> LinhasTemplate(DadosPilarJanela d) => d.Consolos
        .Where(c => TipoConsolo.Obter(Catalogo, c.Tipo) != null && Faces(c.Faces).Count > 0)
        .Select(c => new[]
        {
            c.Tipo, string.Join(",", Faces(c.Faces)),
            Fmt.N(c.Cota, "0.#"), Fmt.N(c.Desl, "0.#"), DEB.Core.Intercambio.ApoioPeca.Opcoes[0], "", "", "", "",
        });
}
