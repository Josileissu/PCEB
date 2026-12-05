using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Estribos;
using DEB.Core.Modelo;
using DEB.Core.Motor;
using DEB.Core.Normas;
using DEB.Core.Tabelas;
using DEB.Core.Documentacao;
using DEB.Core.Elementos.Consolo;
using DEB.Core.Normas.Verificacao;
using VP = DEB.Core.Normas.Verificacao.VerificacoesPilar;

namespace DEB.Core.Elementos.Pilar.PreMoldado;

/// <summary>
/// Etapa 2 do pilar (2026-10-29): armaduras — longitudinais (lista: cantos, "L", faces, feixes, redução com a altura), emendas
/// alternadas ou na mesma seção (ou barras em rolo), estribos por zona (lista + trecho corrente) com grampos, grampos U
/// no topo e na base, elevação das armaduras com as faixas, seções onde a composição muda, com as barras em ponto e as
/// indicações N (numeração automática), formas dos estribos e grampos, e a relação do aço do detalhamento.
/// </summary>
public sealed partial class TemplatePilarPreMoldado
{
    public const string SemEmendas = "Sem emendas (barras em rolo)", ComEmendas = "Com emendas";
    public const string Alternadas = "Alternadas", MesmaSecao = "Na mesma seção";

    private const string G7 = "07. Armadura longitudinal", G8 = "08. Emendas", G9 = "09. Estribos", G10 = "10. Grampos suplementares",
        G11 = "11. Grampos U (topo e base)";

    private static IEnumerable<ParametroTemplate> ParametrosArmadura() => new[]
    {
        P(G7, "LongAco", "Aço", "CA-50", tipo: TipoParametro.Opcao, opcoes: new[] { "CA-50", "CA-25" }),
        ParametroLongitudinais(),
        P(G7, "CantoEsp", "Canto em \"L\": distância entre eixos", "5", "cm", min: 2),
        P(G7, "DiamAgregado", "Diâmetro máximo do agregado", "19", "mm", min: 4),

        P(G8, "Emendas", "Emendas das longitudinais", ComEmendas, tipo: TipoParametro.Opcao, opcoes: new[] { ComEmendas, SemEmendas },
          descricao: "Com emendas: barras divididas no comprimento comercial, traspasse pela NBR 6118 e nunca menor que 45φ, " +
                     "com nota ao lado. Sem emendas: barras inteiras (em rolo)."),
        P(G8, "EmendaArranjo", "Emendas", Alternadas, tipo: TipoParametro.Opcao, opcoes: new[] { Alternadas, MesmaSecao }),
        P(G8, "Comercial", "Comprimento comercial das barras", "1200", "cm", min: 100),

        P(G9, "EstAco", "Aço", "CA-50", tipo: TipoParametro.Opcao, opcoes: new[] { "CA-50", "CA-60" }),
        P(G9, "EstBitola", "Trecho corrente: bitola", "6.3", "mm", TipoParametro.Bitola, 5, 16),
        P(G9, "EstEsp", "Trecho corrente: espaçamento", "15", "cm", min: 2),
        ParametroZonas(),

        P(G10, "GramposCorrente", "Grampos no trecho corrente", "Não", tipo: TipoParametro.SimNao,
          descricao: "Nas zonas da lista, os grampos são escolhidos em cada zona. Vale quando \"Suplementar no trecho corrente\" está vazio."),
        P(G10, "SuplementarCorrente", "Suplementar no trecho corrente", "", tipo: TipoParametro.Opcao, opcoes: new[] { "" }.Concat(SuplementaresPilar.Opcoes).ToArray(),
          descricao: "Contra a flambagem das longitudinais (NBR 6118 18.2.4): Sim = grampo central (padrão antigo); grampos nas barras sem " +
                     "proteção; estribos internos; losango (barra no meio de cada face). Vazio = segue \"Grampos no trecho corrente\"."),
        P(G10, "GrampoDirecoes", "Direções (1 = só x, 2 = x e y)", "2", tipo: TipoParametro.Inteiro, min: 1, max: 2),
        P(G10, "GrampoBitola", "Bitola", "6.3", "mm", TipoParametro.Bitola, 5, 16),

        P(G11, "UTopo", "U no topo", "Sim", tipo: TipoParametro.SimNao),
        P(G11, "UTopoBitola", "Topo: bitola", "12.5", "mm", TipoParametro.Bitola, 6.3, 25),
        P(G11, "UTopoQtd", "Topo: quantidade por direção", "3", tipo: TipoParametro.Inteiro, min: 1, max: 10),
        P(G11, "UTopoPerna", "Topo: comprimento das pernas", "88", "cm", min: 10),
        P(G11, "UBase", "U na base", "Sim", tipo: TipoParametro.SimNao),
        P(G11, "UBaseBitola", "Base: bitola", "12.5", "mm", TipoParametro.Bitola, 6.3, 25),
        P(G11, "UBaseQtd", "Base: quantidade por direção", "3", tipo: TipoParametro.Inteiro, min: 1, max: 10),
        P(G11, "UBasePerna", "Base: comprimento das pernas", "288", "cm", min: 10),
    };

    // ======================== cálculos (testáveis) ========================

    // cálculos da seção: em DEB.Core.Motor.SecaoBarras desde 2026-11-07 (o motor usa os mesmos); os nomes ficam aqui
    // porque os testes e o resto do pilar chamam por eles.

    /// <summary>
    /// <see cref="SecaoBarras.Posicoes(Geometria.Secao.SecaoTransversal, IReadOnlyDictionary{Geometria.Secao.ParteSecao, double}, double, double, int, double, double, int, int, double)"/>
    /// com a seção retangular b × h e os cobrimentos por face interna (cob[0…3]).
    /// </summary>
    public static List<BarraNaSecao> PosicoesBarras(double b, double h, double[] cob, double phiT, double phiCanto, int porCanto,
        double sCanto, double phiViz, int nFaceB, int nFaceH, double phiFace) =>
        SecaoBarras.Posicoes(Geometria.Secao.SecaoTransversal.Retangular(b, h), Geometria.Secao.FacesRetangulo.Cobrimentos(cob),
                             phiT, phiCanto, porCanto, sCanto, phiViz, nFaceB, nFaceH, phiFace).Barras;

    /// <summary><see cref="SecaoBarras.Traspasse"/>.</summary>
    public static double TraspassePilar(double bitola, string aco, double fck, bool mesmaSecao, TabelaBarras barras) =>
        SecaoBarras.Traspasse(bitola, aco, fck, mesmaSecao, barras);

    /// <summary><see cref="SecaoBarras.Pecas"/>.</summary>
    public static List<PecaBarra> Pecas(double ini, double fim, double comercial, double traspasse, double primeira) =>
        SecaoBarras.Pecas(ini, fim, comercial, traspasse, primeira);

    /// <summary><see cref="SecaoBarras.PrimeiraAlternada"/>.</summary>
    public static double PrimeiraAlternada(double comercial, double traspasse) => SecaoBarras.PrimeiraAlternada(comercial, traspasse);

    // ======================== desenho ========================

    private sealed class Grupo
    {
        public string Chave;            // linha da lista ("L1", "L2"…)
        public double Bitola;
        public LinhaLongitudinal Linha;
        public List<BarraNaSecao> Barras = new List<BarraNaSecao>();
    }

    /// <summary>Uma longitudinal desenhada na elevação (uma peça de uma linha, A ou B).</summary>
    private sealed class Longitudinal
    {
        public string Nome;
        public Grupo Grupo;
        public bool B;                  // grupo alternado
        public PecaBarra Peca;
        public int Quantidade;
    }

    /// <summary>Grampo U do topo ou da base (uma direção).</summary>
    private sealed class GrampoU
    {
        public string Nome;
        public bool Topo;
        public int Dir;
        public double W, Phi, Y1, Y2;
        public int Qtd;
    }

    private static void Aviso(ResultadoTemplate r, string s) { if (!r.Avisos.Contains(s)) r.Avisos.Add(s); }

    /// <summary>Desenha as armaduras a partir de <paramref name="x0"/>; devolve o x onde elas terminam.</summary>
    private double GerarArmaduras(Ctx c, ValoresTemplate v, ConfiguracaoArmadura cfg, double x0, double b, double h, double L, double ch)
    {
        var r = c.R;
        double hv = c.hV, hc = c.hC;
        var cob = Cobrimentos(v);
        string aco = v["LongAco"], acoEst = v["EstAco"];
        double sCanto = v.Numero("CantoEsp");
        double yIni = cob[5], yFim = L - cob[4];

        var linhas = LerLongitudinais(v, yIni, yFim, r.Avisos);
        if (linhas.Count == 0) { r.Avisos.Add("Sem armadura longitudinal: inclua as barras na lista \"Armadura por linha (longitudinais)\"."); return x0; }
        var zonas = LerZonas(v, yIni, yFim, L, r.Avisos);
        double phiT = zonas.Max(z => z.Bitola);
        var modeloArmadura = PilarPreMoldadoModelo.De(b, h, L, ch, cob, zonas, linhas, new List<ConsoloPilar>());
        var posicoes = modeloArmadura.PosicoesLongitudinais(sCanto, phiT).PorLinha;
        modeloArmadura.VerificarSuporteConsolos(r, v, posicoes);
        var grupos = linhas.Select(l => new Grupo { Chave = l.Chave, Bitola = l.Bitola, Linha = l, Barras = posicoes[l.Linha] }).ToList();
        bool emL = linhas.Any(l => l.Arranjo == ArrAoLado);
        double phiCanto = linhas.Where(l => l.Arranjo == ArrCantos).Select(l => l.Bitola).DefaultIfEmpty(10).Max();

        // ---------------- longitudinais: peças (emendas pelo comprimento comercial) ----------------
        bool emendas = v["Emendas"] == ComEmendas, mesma = v["EmendaArranjo"] == MesmaSecao;
        double comercialPar = v.Numero("Comercial") > 0 ? v.Numero("Comercial") : 1200;
        var longs = new List<Longitudinal>();
        foreach (var g in grupos)
        {
            double yA = g.Linha.Ini, yB = g.Linha.Fim;
            int nPos = g.Barras.Count, fx = g.Linha.Feixe;
            var info = cfg.Barras.Obter(g.Bitola, aco);
            double comercial = info != null && info.ComprimentoComercial > 0 ? Math.Min(info.ComprimentoComercial, comercialPar) : comercialPar;
            if (!emendas || yB - yA <= comercial)
            {
                if (!emendas && yB - yA > comercial && (info == null || info.Fabricacao != Fabricacao.Rolo))
                    Aviso(r, $"ø{Num(g.Bitola, "0.0")} sem emendas ({Num(yB - yA, "0.#")} cm): na tabela de bitolas ela é vendida em barras de " +
                             $"{Num(comercial, "0")} cm — confira a disponibilidade em rolo.");
                longs.Add(new Longitudinal { Grupo = g, Peca = new PecaBarra(yA, yB), Quantidade = nPos * fx });
                continue;
            }
            double lap = TraspassePilar(g.Bitola, aco, v.Numero("Fck"), mesma, cfg.Barras);
            foreach (var pe in SecaoBarras.Emendadas(yA, yB, nPos, comercial, lap, mesma))
                longs.Add(new Longitudinal { Grupo = g, B = pe.Alternada, Peca = pe.Peca, Quantidade = pe.Quantidade * fx });
        }

        // ---------------- elevação: uma coluna por arranjo (e lado A/B); as linhas do arranjo uma sobre a outra ----------------
        double x = x0;
        int seq = 0;
        var ordemArr = linhas.Select(l => l.Arranjo).Distinct().ToList();
        foreach (var coluna in longs.GroupBy(l => (l.Grupo.Linha.Arranjo, l.B)).OrderBy(gc => ordemArr.IndexOf(gc.Key.Arranjo)).ThenBy(gc => gc.Key.B))
        {
            var pecas = coluna.OrderBy(l => l.Peca.Ini).ThenBy(l => l.Grupo.Linha.Linha).ToList();
            for (int k = 0; k < pecas.Count; k++)
            {
                var l = pecas[k];
                l.Nome = $"long{++seq}";
                double xp = x + (k % 2) * 1.2 * hv; // peças emendadas lado a lado, para ver o traspasse
                r.Barras.Add(new BarraTemplate
                {
                    Nome = l.Nome, Vertices = { (xp, l.Peca.Ini), (xp, l.Peca.Fim) }, Bitola = l.Grupo.Bitola, Aco = aco,
                    Quantidade = l.Quantidade, Escala = c.escV,
                    // descrição na vertical, ao lado da barra (como no P61); a cota do comprimento fica do outro lado
                    PosicaoDescricao = (xp + 1.0 * hv, (l.Peca.Ini + l.Peca.Fim) / 2), RotacaoDescricao = Math.PI / 2,
                });
                if (k == 0) continue;
                var ant = pecas[k - 1];
                double a = l.Peca.Ini, bFim = ant.Peca.Fim;
                if (bFim - a < 1e-6) continue; // interrupção sem emenda (redução com a altura)
                // emenda entre duas linhas da lista (redução): o traspasse digitado tem de cobrir o da norma
                if (ant.Grupo != l.Grupo)
                {
                    double req = TraspassePilar(Math.Max(ant.Grupo.Bitola, l.Grupo.Bitola), aco, v.Numero("Fck"), true, cfg.Barras);
                    if (bFim - a < req - 1e-6)
                        Aviso(r, $"Emenda das longitudinais {ant.Grupo.Linha.Linha} e {l.Grupo.Linha.Linha} ({l.Grupo.Linha.Arranjo}): traspasse " +
                                 $"{Num(bFim - a, "0.#")} cm < {Num(req, "0")} cm (NBR 6118 na mesma seção, mín. 45ø).");
                }
                // emenda: só a cota do traspasse (a nota "EMENDA: TRASPASSE … AJUSTAR SE NECESSÁRIO" saiu a pedido do usuário, 2026-11-11)
                c.Cota(x + 3.6 * hv, a, x + 3.6 * hv, bFim, x + 4.6 * hv, (a + bFim) / 2, Math.PI / 2, c.escV);
            }
            x += 12 * hv;
        }
        // cordoalhas de pré-tração (D75): uma coluna, a peça toda (cortadas rente às faces do topo e da base), como na viga
        x = CordoalhasEmElevacao(c, v, b, h, L, x);

        // ---------------- grampos U (elevação) ----------------
        double wEst = b - cob[0] - cob[2], hEst = h - cob[1] - cob[3]; // medidas externas do estribo
        var us = new List<GrampoU>();
        foreach (var topo in new[] { true, false })
        {
            string k = topo ? "UTopo" : "UBase";
            if (!v.SimNao(k)) continue;
            double phiU = v.Numero(k + "Bitola"), perna = v.Numero(k + "Perna");
            int qtd = Math.Max(1, v.Inteiro(k + "Qtd"));
            // direção x: por dentro do estribo; direção y: dentro da primeira, afastada do canto
            double w1 = Math.Floor(wEst - 2 * phiT / 10 - phiU / 10);
            double recuo = emL ? sCanto : (phiCanto + phiU) / 10;
            double w2 = Math.Floor(hEst - 2 * phiT / 10 - phiU / 10 - 2 * recuo);
            for (int dir = 0; dir < 2; dir++)
            {
                double w = dir == 0 ? w1 : w2;
                string nome = $"U{(topo ? "topo" : "base")}{dir}";
                double y0 = topo ? yFim : yIni, s = topo ? -1 : 1;
                r.Barras.Add(new BarraTemplate
                {
                    Nome = nome, Vertices = { (x, y0 + s * perna), (x, y0), (x + w, y0), (x + w, y0 + s * perna) },
                    Bitola = phiU, Aco = aco, Quantidade = qtd, Escala = c.escV, Layer = "ARM-BARRA-2", // azul, como no P56
                    PosicaoDescricao = (x - 2.5 * hv, y0 + s * perna / 2), RotacaoDescricao = Math.PI / 2,
                });
                us.Add(new GrampoU { Nome = nome, Topo = topo, Dir = dir, W = w, Phi = phiU, Qtd = qtd,
                                     Y1 = topo ? yFim - perna : yIni, Y2 = topo ? yFim : yIni + perna });
                x += w + 8 * hv;
            }
        }
        if (us.Count > 0) x -= 8 * hv;

        // ---------------- estribos e grampos: formas (perto das seções) e faixas na elevação ----------------
        double xFx = x + 8 * hv;
        double xSec = xFx + 22 * hv;
        c.XFimFaixas = xFx + 12 * hv; // depois das faixas e das marcas dos cortes
        var estribosPorBitola = new Dictionary<double, string>();
        int dirsGr = Math.Max(1, Math.Min(2, v.Inteiro("GrampoDirecoes")));
        double phiGr = v.Numero("GrampoBitola");
        bool quadrado = Math.Abs(wEst - hEst) < 1e-6;
        var grampos = new List<string>();
        // formas: abaixo das seções (preenchidas depois de saber a altura das seções)
        var formas = new List<Action<double, double>>();
        foreach (var z in zonas)
        {
            if (estribosPorBitola.ContainsKey(z.Bitola)) continue;
            string nome = $"estribo{estribosPorBitola.Count}";
            estribosPorBitola[z.Bitola] = nome;
            double phi = z.Bitola;
            formas.Add((fx, fy) => r.Barras.Add(Estribo(cfg, nome, fx, fy, wEst, hEst, phi, acoEst, c.escC)));
        }
        bool Central(ZonaEstribo z) => z.Suplementar == TipoSuplementar.GrampoCentral;
        if (zonas.Any(Central))
        {
            int n = quadrado ? 1 : dirsGr;
            for (int d = 0; d < n; d++)
            {
                string nome = $"grampo{d}";
                double comp = d == 0 ? wEst : hEst;
                grampos.Add(nome);
                formas.Add((fx, fy) => r.Barras.Add(Grampo(cfg, nome, fx, fy, comp, phiGr, acoEst, c.escC)));
            }
        }
        // suplementares por tipo (D75): o arranjo de cada zona, pelas barras ativas no meio dela; uma forma por geometria e bitola
        var supZona = new Dictionary<ZonaEstribo, List<(string Nome, int Qtd)>>();
        var supFormas = new Dictionary<string, string>();
        List<(double X, double Y)> Pontos(List<BarraNaSecao> bs) => bs.Select(q => (q.X, q.Y)).ToList();
        List<BarraNaSecao> BarrasEm(double y) => linhas.Where(l => l.Ini <= y + 1e-6 && l.Fim >= y - 1e-6).SelectMany(l => posicoes[l.Linha]).ToList();
        foreach (var z in zonas.Where(q => q.Suplementar != TipoSuplementar.Nenhum && !Central(q)))
        {
            var bs = BarrasEm((z.Y1 + z.Y2) / 2);
            if (bs.Count < 4) continue;
            double phiLz = bs.Max(q => q.Bitola), phiZ = z.Bitola;
            var arr = SuplementaresPilar.Montar(z.Suplementar, Pontos(bs), phiZ);
            foreach (var a in arr.Avisos) Aviso(r, $"Zona \"{z.Nome}\": {a}");
            var l = new List<(string, int)>();
            foreach (var g in arr.Amarras.GroupBy(a => a.Forma + "|" + Num(phiZ, "0.0")))
            {
                if (!supFormas.TryGetValue(g.Key, out var nome))
                {
                    nome = $"suplementar{supFormas.Count}";
                    supFormas[g.Key] = nome;
                    var eixo = SuplementaresPilar.Eixo(g.First(), phiLz, phiZ);
                    string nm = nome; bool fechada = g.First().Fechada, emS = g.First().Tipo == TipoSuplementar.GrampoS;
                    double ox = eixo.Min(p => p.X), oy = eixo.Min(p => p.Y);
                    var rel = eixo.Select(p => (p.X - ox, p.Y - oy)).ToList();
                    formas.Add((fx, fy) => r.Barras.Add(fechada ? SuplementarFechado(cfg, nm, fx, fy, rel, phiZ, acoEst, c.escC)
                        : Grampo(cfg, nm, fx, fy, Math.Sqrt(Math.Pow(rel[1].Item1 - rel[0].Item1, 2) + Math.Pow(rel[1].Item2 - rel[0].Item2, 2)), phiZ, acoEst, c.escC, emS)));
                }
                l.Add((nome, g.Count()));
            }
            supZona[z] = l;
        }
        var comFaixa = zonas.Where(z => z.Y2 - z.Y1 >= 1e-6).ToList();
        for (int iz = 0; iz < comFaixa.Count; iz++)
        {
            var z = comFaixa[iz];
            // sem estribo repetido na divisa (D30): a faixa de uma zona que não é a última termina no seu último estribo
            bool ultima = iz == comFaixa.Count - 1 || Math.Abs(comFaixa[iz + 1].Y1 - z.Y2) > 1e-6;
            double y2 = FimDaFaixa(z, ultima, cfg);
            r.Faixas.Add(new FaixaTemplate
            {
                Barra = estribosPorBitola[z.Bitola], Tipo = TipoFaixa.Ortogonal, P1 = (xFx, z.Y1), P2 = (xFx, y2),
                Posicao = (xFx + 2 * hv, (z.Y1 + y2) / 2), Espacamento = z.Esp, Escala = c.escV, MostrarDiametro = false,
            });
            if (supZona.TryGetValue(z, out var sups))
                for (int d = 0; d < sups.Count; d++)
                    r.Faixas.Add(new FaixaTemplate
                    {
                        Barra = sups[d].Nome, Tipo = TipoFaixa.Ortogonal, P1 = (xFx + (3 + 2 * d) * hv, z.Y1), P2 = (xFx + (3 + 2 * d) * hv, y2),
                        Posicao = (xFx + (5.5 + 2 * d) * hv, (z.Y1 + y2) / 2), Espacamento = z.Esp, Escala = c.escV, MostrarDiametro = false,
                        MostrarComprimento = false, Repeticoes = sups[d].Qtd,
                    });
            if (!Central(z)) continue;
            for (int d = 0; d < grampos.Count; d++)
                r.Faixas.Add(new FaixaTemplate
                {
                    Barra = grampos[d], Tipo = TipoFaixa.Ortogonal, P1 = (xFx + (3 + 2 * d) * hv, z.Y1), P2 = (xFx + (3 + 2 * d) * hv, y2),
                    // 3,5 alturas da faixa do estribo: o comprimento dela (à direita da linha) e a descrição desta (à esquerda) não se tocam
                    Posicao = (xFx + (5.5 + 2 * d) * hv, (z.Y1 + y2) / 2), Espacamento = z.Esp, Escala = c.escV, MostrarDiametro = false,
                    MostrarComprimento = false, // o comprimento já está na faixa do estribo, ao lado
                    Repeticoes = quadrado ? dirsGr : 1,
                });
        }

        // ---------------- seções: uma por composição diferente (linhas ativas, estribo, grampos, U), de cima para baixo ----------------
        var cortes = Cortes(linhas, zonas, us, yIni, yFim);
        var modelo = new PilarPreMoldadoModelo
        {
            B = b, H = h, L = L, Chanfro = ch, Cobrimentos = cob, Zonas = zonas, Linhas = linhas,
        };
        modelo.VerificarArmadura(r, v);

        double yS = L + 10 * hv;
        foreach (var corte in cortes)
        {
            // marcas na elevação das armaduras (todos os trechos com esta composição)
            foreach (double yc in corte.Marcas)
                foreach (double xm in new[] { x0 - 2 * hv, xFx + 10 * hv })
                    c.MarcaCorte(corte.Id, xm, yc, hv);
            string id = corte.Id;
            // título
            double yt = yS;
            foreach (var t in c.Linhas($"SEÇÃO {id}-{id} - ARMADURA", $"SECTION {id}-{id} - REBAR")) { c.Texto(t, xSec, yt, 1.2 * hc); yt -= 2 * hc; }
            c.Texto($"ESC 1:{c.escC:0}", xSec, yt, 0.8 * hc);
            double sy0 = yt - 8 * hc - h, sx0 = xSec + 8 * hc;
            var ativas = linhas.Where(l => l.Ini <= corte.Y + 1e-6 && l.Fim >= corte.Y - 1e-6).ToList();
            var barras = ativas.SelectMany(l => posicoes[l.Linha]).ToList();
            var zona = zonas.First(z => z.Y1 <= corte.Y + 1e-6 && z.Y2 >= corte.Y - 1e-6);
            var usAtivos = us.Where(u => u.Y1 <= corte.Y + 1e-6 && u.Y2 >= corte.Y - 1e-6).ToList();
            // suplementares por tipo (D75): os da seção, pelas barras dela
            ArranjoSuplementar arrSec = null;
            if (zona.Suplementar != TipoSuplementar.Nenhum && !Central(zona) && barras.Count >= 4)
                arrSec = SuplementaresPilar.Montar(zona.Suplementar, Pontos(barras), zona.Bitola);
            VerificarSecao(r, b, h, barras, phiT, zona.Grampos, v.Numero("DiamAgregado"), arrSec, zona.Bitola);
            DesenharSecao(c, sx0, sy0, b, h, ch, cob, phiT, barras, longs, corte.Y, usAtivos, Central(zona) && grampos.Count > 0, dirsGr,
                arrSec?.Amarras.Select(a => SuplementaresPilar.Eixo(a, barras.Max(q => q.Bitola), zona.Bitola)).ToList());
            CordoalhasNaSecao(c, v, sx0, sy0, b, h, barras, id);
            yS = sy0 - (TemCordoalhas(v) ? 15 : 10) * hc;
        }

        // ---------------- formas dos estribos e grampos ----------------
        double fxCur = xSec + 8 * hc, fyCur = yS - 4 * hc, fxFim = fxCur;
        foreach (var f in formas)
        {
            f(fxCur, fyCur);
            fxFim = fxCur + Math.Max(wEst, hEst) + 4 * hc; // sem o espaço que sobra depois da última forma
            fxCur += Math.Max(wEst, hEst) + 12 * hc;
        }
        return Math.Max(xSec + b + 20 * hc, fxFim); // seção + etiquetas da direita
    }

    /// <summary>Seção a desenhar: número, altura do corte (o trecho mais longo) e as alturas de todos os trechos iguais.</summary>
    public sealed class CortePilar
    {
        public string Id { get; set; } = "";
        public double Y { get; set; }
        public List<double> Marcas { get; set; } = new List<double>();
        public string Assinatura { get; set; } = "";
    }

    /// <summary>
    /// Seções da armadura: o pilar é dividido onde muda a composição (linhas ativas, estribo e grampos da zona, grampos U); trechos
    /// de emenda entre linhas do mesmo arranjo e trechos com menos de 10 cm não ganham seção. Composições iguais repetem o número.
    /// Os grampos U não dividem trechos: entram na seção que os corta (e a distinguem de outra igual sem eles).
    /// </summary>
    private static List<CortePilar> Cortes(List<LinhaLongitudinal> linhas, List<ZonaEstribo> zonas, List<GrampoU> us, double yIni, double yFim)
    {
        var ys = new List<double> { yIni, yFim };
        ys.AddRange(linhas.SelectMany(l => new[] { l.Ini, l.Fim }));
        ys.AddRange(zonas.SelectMany(z => new[] { z.Y1, z.Y2 }));
        ys.AddRange(us.SelectMany(u => new[] { u.Y1, u.Y2 }));
        ys = ys.Where(y => y >= yIni - 1e-6 && y <= yFim + 1e-6).OrderBy(y => y).ToList();
        string Assinatura(double y)
        {
            var at = linhas.Where(l => l.Ini <= y && l.Fim >= y).ToList();
            if (at.GroupBy(l => l.Arranjo).Any(g => g.Count() > 1)) return null; // emenda entre linhas
            var z = zonas.FirstOrDefault(q => q.Y1 <= y && q.Y2 >= y);
            return string.Join(",", at.Select(l => l.Chave)) + "|" + (z == null ? "" : $"{z.Bitola}/{z.Suplementar}");
        }
        // trechos com a mesma composição, de baixo para cima
        var trechos = new List<(double a, double b, string sig)>();
        for (int i = 0; i + 1 < ys.Count; i++)
        {
            double a = ys[i], bb = ys[i + 1];
            if (bb - a < 1e-6) continue;
            string sig = Assinatura((a + bb) / 2);
            if (trechos.Count > 0 && sig != null && trechos[trechos.Count - 1].sig == sig && Math.Abs(trechos[trechos.Count - 1].b - a) < 1e-6)
                trechos[trechos.Count - 1] = (trechos[trechos.Count - 1].a, bb, sig);
            else trechos.Add((a, bb, sig));
        }
        var validos = trechos.Where(t => t.sig != null && t.b - t.a >= 10).ToList();
        if (validos.Count == 0) validos = trechos.Where(t => t.sig != null).OrderByDescending(t => t.b - t.a).Take(1).ToList();
        // os U que o meio do trecho corta distinguem seções iguais (topo × base), sem criar trechos novos
        validos = validos.Select(t => (t.a, t.b, sig: t.sig + "|" +
            string.Join(",", us.Where(u => u.Y1 <= (t.a + t.b) / 2 && u.Y2 >= (t.a + t.b) / 2).Select(u => u.Nome)))).ToList();
        var r = new List<CortePilar>();
        foreach (var t in validos.OrderByDescending(t => t.b)) // de cima para baixo: 1-1 no topo
        {
            var corte = r.FirstOrDefault(q => q.Assinatura == t.sig);
            if (corte == null)
            {
                corte = new CortePilar { Id = (r.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Assinatura = t.sig, Y = (t.a + t.b) / 2 };
                r.Add(corte);
            }
            else if (t.b - t.a > 0)
            {
                // o corte fica no trecho mais longo da composição
                var maior = validos.Where(q => q.sig == t.sig).OrderByDescending(q => q.b - q.a).First();
                corte.Y = (maior.a + maior.b) / 2;
            }
            corte.Marcas.Add((t.a + t.b) / 2);
        }
        // grampos U: aparecem na seção cujo corte os atravessa; se nenhum corte pega um U, o corte do trecho que mais o cobre vai para ele
        foreach (var u in us)
        {
            if (r.Any(q => q.Y >= u.Y1 - 1e-6 && q.Y <= u.Y2 + 1e-6)) continue;
            var melhor = validos.Select(t => (t, a: Math.Max(t.a, u.Y1), b: Math.Min(t.b, u.Y2))).Where(q => q.b - q.a > 1e-6)
                .OrderByDescending(q => q.b - q.a).FirstOrDefault();
            if (melhor.t.sig == null) continue;
            var corte = r.First(q => q.Assinatura == melhor.t.sig);
            double yNovo = (melhor.a + melhor.b) / 2;
            corte.Marcas[corte.Marcas.IndexOf(corte.Marcas.OrderBy(m => Math.Abs(m - corte.Y)).First())] = yNovo;
            corte.Y = yNovo;
        }
        return r;
    }

    /// <summary>Estribo fechado com ganchos de 135° (<see cref="KitDesenho.EstriboFechado"/>, comum ao pilar e ao consolo, D30).</summary>
    private static BarraTemplate Estribo(ConfiguracaoArmadura cfg, string nome, double x, double y, double w, double h, double phi, string aco, double escala) =>
        KitDesenho.EstriboFechado(cfg, nome, x, y, w, h, phi, aco, escala);

    /// <summary>Suplementar fechado (estribo interno ou losango) pelo eixo, com ganchos de 135° (a mesma regra do estribo do pilar).</summary>
    private static BarraTemplate SuplementarFechado(ConfiguracaoArmadura cfg, string nome, double x, double y, List<(double X, double Y)> eixo,
        double phi, string aco, double escala)
    {
        var poligono = eixo.Select(p => (x + p.X, y + p.Y)).ToList();
        var f = Estribos.GeradorEstribo.FechadoPadrao(poligono, phi, aco, cfg.Dobramento, FormatoSegmento.Gancho45);
        var bt = new BarraTemplate { Nome = nome, Bitola = phi, Aco = aco, Estribo = true, Escala = escala, Quantidade = 1 };
        bt.Vertices.AddRange(f.Vertices.Select(p => (p.X, p.Y)));
        bt.Formatos.AddRange(f.Formatos);
        foreach (var s in f.Sobrepostos) bt.Sobrepostos.Add(s);
        foreach (var s in f.Cotados) bt.Cotados.Add(s);
        return bt;
    }

    /// <summary>Grampo suplementar: reto (medida externa do estribo) com ganchos de 135° (45°) para dentro.</summary>
    private static BarraTemplate Grampo(ConfiguracaoArmadura cfg, string nome, double x, double y, double comp, double phi, string aco, double escala,
        bool emS = false)
    {
        double lg = cfg.Dobramento.ComprimentoGancho(FormatoSegmento.Gancho45, phi, aco, estribo: true);
        double d = lg * Math.Sqrt(0.5);
        var bt = new BarraTemplate { Nome = nome, Bitola = phi, Aco = aco, Estribo = true, Escala = escala, Quantidade = 1 };
        // em S ("caranguejo"): o gancho da segunda ponta vira para o outro lado
        bt.Vertices.AddRange(new[] { (x + d, y - d), (x, y), (x + comp, y), (x + comp - d, emS ? y + d : y - d) });
        bt.Formatos.AddRange(new[] { FormatoSegmento.Gancho45, FormatoSegmento.Linha, FormatoSegmento.Gancho45 });
        return bt;
    }

    /// <summary>Seção de armadura: forma, estribo, grampos, barras em ponto (diâmetro real, feixes) e indicações N.</summary>
    private static void DesenharSecao(Ctx c, double sx0, double sy0, double b, double h, double ch, double[] cob, double phiT,
        List<BarraNaSecao> barras, List<Longitudinal> longs, double yCorte, List<GrampoU> us, bool comGrampos, int dirsGr,
        List<List<(double X, double Y)>> suplementares = null)
    {
        var r = c.R;
        double hc = c.hC;
        // forma
        var forma = new ContornoTemplate { Fechado = true, Layer = "ARM-FORMA" };
        if (ch > 0)
            forma.Vertices.AddRange(new[] { (sx0 + ch, sy0), (sx0 + b - ch, sy0), (sx0 + b, sy0 + ch), (sx0 + b, sy0 + h - ch), (sx0 + b - ch, sy0 + h), (sx0 + ch, sy0 + h), (sx0, sy0 + h - ch), (sx0, sy0 + ch) });
        else forma.Vertices.AddRange(new[] { (sx0, sy0), (sx0 + b, sy0), (sx0 + b, sy0 + h), (sx0, sy0 + h) });
        r.Contornos.Add(forma);
        // estribo pela face, a cobrimento do concreto (como na viga; pedido do engenheiro, 27/11/2026 — antes pela linha de centro);
        // os grampos continuam entre os eixos do estribo
        double t = phiT / 20;
        double ex0 = sx0 + cob[2] + t, ex1 = sx0 + b - cob[0] - t, ey0 = sy0 + cob[1] + t, ey1 = sy0 + h - cob[3] - t;
        r.Contornos.Add(new ContornoTemplate { Vertices = { (ex0 - t, ey0 - t), (ex1 + t, ey0 - t), (ex1 + t, ey1 + t), (ex0 - t, ey1 + t) }, Fechado = true, Layer = "ARM-ESTRIBO-SECAO" });
        // suplementares por tipo (D75): pelo eixo da barra deles, encostados nas longitudinais
        foreach (var s in suplementares ?? new List<List<(double X, double Y)>>())
        {
            if (s.Count == 2) { c.Linha(sx0 + s[0].X, sy0 + s[0].Y, sx0 + s[1].X, sy0 + s[1].Y, "ARM-ESTRIBO-SECAO"); continue; }
            var ct = new ContornoTemplate { Fechado = true, Layer = "ARM-ESTRIBO-SECAO" };
            ct.Vertices.AddRange(s.Select(p => (sx0 + p.X, sy0 + p.Y)));
            r.Contornos.Add(ct);
        }
        if (comGrampos)
        {
            c.Linha(ex0, sy0 + h / 2, ex1, sy0 + h / 2, "ARM-ESTRIBO-SECAO");
            if (dirsGr > 1) c.Linha(sx0 + b / 2, ey0, sx0 + b / 2, ey1, "ARM-ESTRIBO-SECAO");
        }
        // barras em ponto; cada longitudinal ganha a sua indicação (como no P61), apontando a peça que passa no corte
        double xm = sx0 + b / 2;
        // rótulos laterais: (y desejado, pontos, barra, lado esquerdo?)
        var laterais = new List<(double Y, List<(double X, double Y)> pts, string barra, bool esq)>();
        foreach (var grupo in barras.GroupBy(x => x.Grupo))
        {
            int i = 0;
            foreach (var bs in grupo)
            {
                double px = sx0 + bs.X, py = sy0 + bs.Y;
                foreach (var (dx, dy) in CentrosFeixe(bs.Bitola, bs.Feixe))
                    r.Circulos.Add(new CirculoTemplate { X = px + dx, Y = py + dy, Raio = bs.Bitola / 20, Layer = "ARM-BARRA-SECAO" });
                // na alternância, metade das barras da linha é a "B"
                var candidatas = longs.Where(l => l.Grupo.Chave == grupo.Key && l.Peca.Ini <= yCorte + 1e-6 && l.Peca.Fim >= yCorte - 1e-6).ToList();
                var peca = candidatas.FirstOrDefault(l => l.B == (i % 2 == 1)) ?? candidatas.FirstOrDefault();
                if (peca != null) laterais.Add((py, new List<(double, double)> { (px, py) }, peca.Nome, px < xm));
                i++;
            }
        }
        // grampos U: pernas em ponto e o trecho reto em vista; UMA indicação por conjunto (com uma linha para cada U)
        foreach (var u in us)
        {
            double ru = u.Phi / 20;
            var pernas = new List<(double X, double Y)>();
            for (int k = 1; k <= u.Qtd; k++)
            {
                double desl = (k - (u.Qtd + 1) / 2.0) * 8 * ru;
                (double X, double Y) pa, pb;
                if (u.Dir == 0) { double y = sy0 + h / 2 + desl; pa = (xm - u.W / 2, y); pb = (xm + u.W / 2, y); }
                else { double xx = xm + desl; pa = (xx, sy0 + h / 2 + u.W / 2); pb = (xx, sy0 + h / 2 - u.W / 2); }
                // U em azul (layer das barras complementares), como no P56
                c.Linha(pa.X, pa.Y, pb.X, pb.Y, "ARM-BARRA-2");
                r.Circulos.Add(new CirculoTemplate { X = pa.X, Y = pa.Y, Raio = ru, Layer = "ARM-BARRA-2" });
                r.Circulos.Add(new CirculoTemplate { X = pb.X, Y = pb.Y, Raio = ru, Layer = "ARM-BARRA-2" });
                pernas.Add(pa);
            }
            if (u.Dir == 0) laterais.Add((pernas.Average(p => p.Y), pernas, u.Nome, true));
            else
                r.Faixas.Add(new FaixaTemplate
                {
                    Barra = u.Nome, Tipo = TipoFaixa.Indicacao, Referencias = pernas, Posicao = (xm, sy0 + h + 3 * hc), Escala = c.escC, Patamar = true,
                });
        }
        // barras de mesmo N do mesmo lado: UMA etiqueta com uma linha para cada barra (checagem de 2026-10-30)
        laterais = laterais.GroupBy(l => (l.barra, l.esq))
            .Select(g => (Y: g.Average(l => l.Y), pts: g.SelectMany(l => l.pts).ToList(), barra: g.Key.barra, esq: g.Key.esq)).ToList();
        // laterais: cada texto na altura da sua barra, afastado só o necessário para não encostar no vizinho
        double gap = 1.9 * hc; // com as etiquetas agrupadas, as do meio ficam juntas: um pouco mais de folga
        foreach (var lado in laterais.GroupBy(l => l.esq))
        {
            var lista = lado.OrderByDescending(l => l.Y).ToList();
            var ys = lista.Select(l => l.Y).ToArray();
            for (int k = 1; k < ys.Length; k++) ys[k] = Math.Min(ys[k], ys[k - 1] - gap);      // de cima para baixo
            for (int k = ys.Length - 2; k >= 0; k--) ys[k] = Math.Max(ys[k], ys[k + 1] + gap); // e de volta
            // recentra o conjunto na seção (o deslocamento médio vai a zero)
            double ajuste = lista.Select((l, k) => l.Y - ys[k]).Average();
            double tx = lado.Key ? sx0 - 4 * hc : sx0 + b + 4 * hc;
            for (int k = 0; k < lista.Count; k++)
                r.Faixas.Add(new FaixaTemplate
                {
                    Barra = lista[k].barra, Tipo = TipoFaixa.Indicacao, Referencias = lista[k].pts, Posicao = (tx, ys[k] + ajuste), Escala = c.escC,
                    Patamar = true, // "N12 ——" como no P56
                });
        }
    }

    /// <summary>
    /// Consolos (NBR 9062, 7.3; Etapa 2 das verificações): uma vez por tipo usado no pilar, pelas regras únicas do núcleo
    /// (<see cref="VerificacoesConsolo"/>). Cobrimento do consolo = o menor das faces do pilar.
    /// </summary>
    private static void VerificarConsolos(ResultadoTemplate r, ValoresTemplate v, List<ConsoloPilar> consolos, double[] cob)
    {
        var lista = new ListaVerificacoes();
        foreach (var k in consolos.GroupBy(x => (x.Tipo, x.Apoio?.Tipo, x.Apoio?.Comprimento, x.Apoio?.Largura, x.Apoio?.Afastamento)).Select(g => g.First()))
        {
            var dados = new DadosConsolo
            {
                Nome = k.Tipo, B = k.B, A = k.A, H = k.H, H1 = k.H1, Cob = cob.Take(4).Min(),
                TirN = k.TirN, TirPhi = k.TirPhi, TirAlca = k.Laco, CostN = k.CostN, CostPhi = k.CostPhi, VertN = k.VertN, VertPhi = k.VertPhi,
                FckMPa = v.Numero("Fck"), FykMPa = TabelasNbr.Fyk(v["LongAco"]), Apoio = k.Apoio,
            };
            foreach (var x in VerificacoesConsolo.Verificar(dados)) lista.Add(x);
        }
        foreach (var a in lista.Avisos()) Aviso(r, a);
        r.Verificacoes.Juntar(lista);
    }


    /// <summary>
    /// Verificações de cada seção (cada composição diferente, inclusive os trechos de emenda): espaçamentos, taxa geométrica e
    /// grampos para barras longe do canto — regras únicas do núcleo (<see cref="VP"/>).
    /// </summary>
    private static void VerificarSecao(ResultadoTemplate r, double b, double h, List<BarraNaSecao> barras, double phiT, bool grampos, double diamAg,
        ArranjoSuplementar sup = null, double phiZona = 0)
    {
        if (barras.Count < 2) return;
        var lista = new ListaVerificacoes();
        double menor = Math.Min(b, h);
        // feixe: diâmetro equivalente φ√n
        double Eq(BarraNaSecao x) => x.Bitola * Math.Sqrt(x.Feixe);
        double phiMax = barras.Max(Eq);
        double pior = double.MaxValue, maiorEixo = 0;
        foreach (var a in barras)
        {
            var viz = barras.Where(x => !(x.X == a.X && x.Y == a.Y))
                .Select(x => (d: Math.Sqrt((x.X - a.X) * (x.X - a.X) + (x.Y - a.Y) * (x.Y - a.Y)), x)).OrderBy(p => p.d).First();
            pior = Math.Min(pior, viz.d - RaioFeixe(a.Bitola, a.Feixe) - RaioFeixe(viz.x.Bitola, viz.x.Feixe));
            maiorEixo = Math.Max(maiorEixo, viz.d);
        }
        lista.Add(VP.EspacamentoLivre(pior * 10, phiMax, diamAg), false);
        lista.Add(VP.EspacamentoEixos(maiorEixo * 10, menor * 10), false);
        // taxa geométrica da seção (nas emendas as duas barras estão na seção: P8 conta a sobreposição)
        double asMm2 = barras.Sum(x => x.Feixe * Math.PI * x.Bitola * x.Bitola / 4), acMm2 = b * h * 100;
        lista.Add(VP.TaxaMinima(asMm2, acMm2), false);
        lista.Add(VP.TaxaMaxima(asMm2, acMm2), false);
        // proteção contra flambagem: barras a mais de 20 φt de um canto pedem grampo
        var cantos = barras.Where(x => x.Arranjo == ArrCantos).ToList();
        if (sup != null)
            // suplementar por tipo (D75): a regra completa da 18.2.4 (SuplementaresPilar), com o estribo da zona
            lista.Add(VP.ProtecaoFlambagem(sup.Desprotegidas.Count > 0), false);
        else if (cantos.Count > 0 && !grampos)
            lista.Add(VP.ProtecaoFlambagem(barras.Where(x => x.Arranjo != ArrCantos)
                .Any(x => cantos.Min(cn => Math.Max(Math.Abs(cn.X - x.X), Math.Abs(cn.Y - x.Y))) > 20 * phiT / 10 + 1e-6)), false);
        foreach (var m in lista.Avisos()) Aviso(r, m);
        r.Verificacoes.Juntar(lista);
    }
}
