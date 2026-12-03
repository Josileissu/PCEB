using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Configuracao;
using DEB.Core.Elementos.Pilar.PreMoldado.Modelo3D;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Viga.PreMoldada.Modelo3D;

/// <summary>
/// Barras 3D da viga pré-moldada (D40) a partir dos MESMOS valores e regras do template do CAD (D26: um modelo só para o desenho
/// do CAD, a prévia e o Revit): longitudinais (<see cref="TemplateVigaPreMoldada.LerLongitudinais"/> e
/// <see cref="TemplateVigaPreMoldada.PontosNaSecao"/>), estribos por zona (<see cref="TemplateVigaPreMoldada.ZonasEstribos"/>),
/// dente Gerber do catálogo (estribos do dente, suspensão, tirante, grampo e costura), barra transversal soldada na ponta da
/// inferior, porta-estribo do 2º estágio e alças de cordoalha.
/// Sistema local da viga: A ao longo (ponta esquerda em 0), B na largura, C para cima (fundo da alma em <c>z0</c>); pés, como o
/// modelo 3D do pilar (<see cref="BarDef"/>). A alma começa em <c>y0</c> (a aba fica fora dela).
/// Aba e ressalto: as mesmas funções da seção do CAD. Ainda não entram (avisos): reforço das aberturas e protensão — continuam só no CAD.
/// </summary>
public static class VigaRebarLayout
{
    private static double Ft(double cm) => U_.Mm(cm * 10);
    private static Loc P(double x, double y, double z) => new Loc(Ft(x), Ft(y), Ft(z));

    public static List<BarDef> Compute(ValoresTemplate v, ConfiguracaoArmadura cfg, double y0, double z0, List<string> avisos = null,
        IReadOnlyList<TipoDente> catalogo = null)
    {
        avisos ??= new List<string>();
        cfg ??= new ConfiguracaoArmadura();
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        var bars = new List<BarDef>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobL = v.Numero("CobLateral"), cobP = v.Numero("CobPontas");
        double phiT = v.Numero("EstBitola"), t = phiT / 10;
        string acoL = v["LongAco"], acoT = v["EstAco"];
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, lixo);
        double capa = TemplateVigaPreMoldada.Capa(v);
        var longs = TemplateVigaPreMoldada.LerLongitudinais(v, L, cobP, e, d, avisos);

        // ---------------- longitudinais ----------------
        // a barra soldada da 1ª camada inferior: uma por ponta, na maior bitola da camada (solda todas as barras dela)
        var lSolda = longs.Where(o => o.Inferior && o.Camada == 1).OrderByDescending(o => o.Bitola).FirstOrDefault();
        foreach (var l in longs)
        {
            double s = l.Inferior ? 1 : -1;
            foreach (var (px, pz) in TemplateVigaPreMoldada.PontosNaSecao(l, b, h, cobF, cobT, cobL, phiT, longs))
            {
                double y = y0 + px, z = z0 + pz;
                // barra abaixo do fundo do dente (pele, 2ª camada): para na face do recorte, a cobrimento — senão sai do concreto
                double ini = l.Ini, fim = l.Fim;
                if (e.TemDente && pz < h - e.Dente.Altura + cobF) ini = Math.Max(ini, e.CompDente + cobP);
                if (d.TemDente && pz < h - d.Dente.Altura + cobF) fim = Math.Min(fim, L - d.CompDente - cobP);
                if (fim - ini < 10) continue;
                var pts = new List<Loc>();
                if (l.DobraE > 0 && ini == l.Ini) pts.Add(P(ini, y, z + s * l.DobraE));
                pts.Add(P(ini, y, z));
                pts.Add(P(fim, y, z));
                if (l.DobraD > 0 && fim == l.Fim) pts.Add(P(fim, y, z + s * l.DobraD));
                bars.Add(new BarDef { Role = BarRole.Longitudinal, DiameterMm = l.Bitola, Steel = acoL, Points = pts, Normal = Loc.UnitB });
            }
            // barra transversal soldada nas pontas da 1ª camada inferior (NBR 9062 7.4/7.5)
            if (l == lSolda && v.SimNao("InfSoldada"))
            {
                double z = z0 + cobF + t + l.Bitola / 20 + l.Bitola / 10;   // logo acima da camada (encostada nas barras)
                foreach (double x in new[] { l.Ini + l.Bitola / 20, l.Fim - l.Bitola / 20 })
                    bars.Add(new BarDef
                    {
                        Role = BarRole.BeamWelded, DiameterMm = l.Bitola, Steel = acoL, Normal = Loc.UnitA,
                        Points = { P(x, y0 + cobL + t, z), P(x, y0 + b - cobL - t, z) },
                    });
            }
        }

        // porta-estribo do 2º estágio (na capa, cantos de cima do estribo, por dentro); com a nervura mais estreita que a peça (D70,
        // 03/12/2026), nos cantos de cima do estribo da nervura
        var en = TemplateVigaPreMoldada.EstriboNervura(v);
        int nPorta = capa > 0 ? Math.Max(0, v.Inteiro("PortaEstriboQtd")) : 0;
        if (nPorta > 0)
        {
            double rp = v.Numero("PortaEstriboBitola") / 20, zp = z0 + h + capa - cobT - t - rp;
            double ya = y0 + cobL + t + rp, yb = y0 + b - cobL - t - rp;
            if (en != null) { ya = y0 + en.X0 + en.Bitola / 10 + rp; yb = y0 + en.X0 + en.Largura - en.Bitola / 10 - rp; zp = z0 + h + capa - cobT - en.Bitola / 10 - rp; }
            for (int i = 0; i < nPorta; i++)
            {
                double y = nPorta == 1 ? (ya + yb) / 2 : ya + i * (yb - ya) / (nPorta - 1);
                bars.Add(new BarDef { Role = BarRole.Longitudinal, DiameterMm = v.Numero("PortaEstriboBitola"), Steel = acoL, Normal = Loc.UnitB,
                                      Points = { P(cobP, y, zp), P(L - cobP, y, zp) } });
            }
        }

        // ---------------- estribos da alma, por zona ----------------
        var zonas = TemplateVigaPreMoldada.ZonasEstribos(v, cfg, L, e, d);
        var abs = TemplateVigaPreMoldada.LerAberturas(v, h, L, e, d, lixo);
        if (abs.Count > 0)
        {
            zonas = TemplateVigaPreMoldada.ZonasComAberturas(v, cfg, zonas, abs);
            avisos.Add($"{abs.Count} abertura(s) na alma: os estribos curtos e as barras de reforço ainda não são criados no Revit (ficam no detalhamento do CAD).");
        }
        if (v.SimNao("Protendida")) avisos.Add("Viga protendida: as cordoalhas não são criadas no Revit (o cálculo e a armação no Revit são só de concreto armado).");
        double ya0 = y0 + cobL + t / 2, ya1 = y0 + b - cobL - t / 2, za0 = z0 + cobF + t / 2;
        double za1 = z0 + h + TemplateVigaPreMoldada.CapaDosEstribos(v) - cobT - t / 2;   // nervura estreita (D70): o da peça fica nela
        bool aberto = TemplateVigaPreMoldada.EstriboDaPecaAberto(v);   // nervura estreita: sempre fechado (D70, 04/12/2026)
        bool duplo = TemplateVigaPreMoldada.EstriboDaPecaDuplo(v);     // D72: aberto, com os retornos e os ganchos a 45° no desenho da barra
        bool fechado = !aberto && !duplo;
        // ponta das pernas do aberto: a saliência acima do topo; com 2º estágio, o topo da capa menos o cobrimento (D63, item 12)
        double zAberto = z0 + TemplateVigaPreMoldada.TopoEstribo(v, h);
        // eixos dos ramos do estribo de face externa em x0 e largura w (seção); null = o estribo de 2 ramos da largura toda
        List<Loc> Estribo(double x, (double X0, double W)? e0 = null)
        {
            double ea = e0 is { } q ? y0 + q.X0 + t / 2 : ya0, eb = e0 is { } q2 ? y0 + q2.X0 + q2.W - t / 2 : ya1;
            if (aberto) return new List<Loc> { P(x, ea, zAberto), P(x, ea, za0), P(x, eb, za0), P(x, eb, zAberto) };
            if (duplo)
            {
                // D72 (decisões de 03/12/2026): os dois retornos até o eixo da perna do outro lado (largura inteira), o de baixo (da perna
                // direita) um φ abaixo do de cima, e os ganchos a 45° (dobra de 135°) para dentro, no eixo: ponta + raio do pino + φ/2
                double g = (TemplateVigaPreMoldada.GanchoDuplo(v, cfg) - t / 2) * Math.Sqrt(0.5), zb = za1 - t;
                return new List<Loc>
                {
                    P(x, ea + g, zb - g), P(x, ea, zb), P(x, eb, zb), P(x, eb, za0), P(x, ea, za0), P(x, ea, za1),
                    P(x, eb, za1), P(x, eb - g, za1 - g),
                };
            }
            return new List<Loc> { P(x, ea, za0), P(x, eb, za0), P(x, eb, za1), P(x, ea, za1) };
        }
        foreach (var z in zonas)
        {
            if (z.Contada > 0) continue;   // estribos curtos das aberturas (ver aviso)
            // 4/6 ramos (D63, item 5): estribos iguais sobrepostos, um conjunto por estribo da seção
            foreach (var est in TemplateVigaPreMoldada.ArranjoEstribos(v, z.Ramos, b, h, longs).Estribos)
                AdicionarConjuntos(bars, z.Posicoes, x => new BarDef
                {
                    Role = BarRole.Stirrup, DiameterMm = phiT, Steel = acoT, Points = Estribo(x, est), Closed = fechado, Hooks135 = fechado, Normal = Loc.UnitA,
                });
        }
        // estribo da nervura (D70, 03/12/2026): fechado, na largura da nervura, do fundo da peça ao topo do 2º estágio, nas posições do estribo
        // da peça (ou no espaçamento próprio) e com a bitola própria, se houver
        foreach (var z in TemplateVigaPreMoldada.ZonasNervura(en, zonas, cfg))
        {
            if (z.Contada > 0) continue;
            double tn = en.Bitola / 10, na = y0 + en.X0 + tn / 2, nb = y0 + en.X0 + en.Largura - tn / 2, nz0 = z0 + en.Y0 + tn / 2, nz1 = z0 + en.Y1 - tn / 2;
            AdicionarConjuntos(bars, z.Posicoes, x => new BarDef
            {
                Role = BarRole.Stirrup, DiameterMm = en.Bitola, Steel = en.Aco, Closed = true, Hooks135 = true, Normal = Loc.UnitA,
                Points = { P(x, na, nz0), P(x, nb, nz0), P(x, nb, nz1), P(x, na, nz1) },
            });
        }

        // consolo lateral para outra viga: estribos de suspensão EXTRAS da alma no trecho do consolo (os mesmos da elevação do CAD)
        var abaC = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, null);
        int nExtra = abaC.Existe && abaC.Consolo ? Math.Max(0, v.Inteiro("ConsoloSuspQtd")) : 0;
        double x0c = abaC.Ini + cobP, x1c = abaC.Fim - cobP;
        if (nExtra > 0 && x1c > x0c)
        {
            // os ramos da zona do consolo (D63, item 5)
            var zc = zonas.FirstOrDefault(q => (x0c + x1c) / 2 >= q.X1 - 1e-6 && (x0c + x1c) / 2 <= q.X2 + 1e-6);
            foreach (var est in TemplateVigaPreMoldada.ArranjoEstribos(v, zc?.Ramos ?? 2, b, h, longs).Estribos)
                AdicionarConjuntos(bars, nExtra == 1 ? new List<double> { (x0c + x1c) / 2 } : Enumerable.Range(0, nExtra).Select(i => x0c + i * (x1c - x0c) / (nExtra - 1)).ToList(),
                    x => new BarDef { Role = BarRole.Stirrup, DiameterMm = phiT, Steel = acoT, Points = Estribo(x, est), Closed = fechado, Hooks135 = fechado, Normal = Loc.UnitA });
        }

        // ---------------- aba e ressalto (as mesmas funções da seção do CAD) ----------------
        AbaERessalto(bars, v, cfg, b, h, L, y0, z0, e, d, avisos);

        // ---------------- dentes Gerber (catálogo) e grampos da cantoneira inferior ----------------
        bars.AddRange(BarrasDosDentes(v, catalogo, y0, z0));

        // ---------------- alças de cordoalha (CP-190) ----------------
        if (v.SimNao("Alcas"))
        {
            double emb = TemplateVigaPreMoldada.EmbutimentoAlcaViga(v), acima = v.Numero("AlcaAcima"), ent = v.Numero("AlcaEntre"), pe = v.Numero("AlcaPe");
            double phiA = v.Numero("AlcaBitola");
            int pernas = Math.Max(1, v.Inteiro("AlcaPernas"));
            double zPe = z0 + h - Math.Min(emb, h - cobF), zTopo = z0 + h + acima;
            foreach (double xc in TemplateVigaPreMoldada.PosicaoAlcas(v, b, L, e, d))
                for (int k = 0; k < pernas; k++)
                {
                    double y = y0 + b / 2 + (k - (pernas - 1) / 2.0) * Math.Max(2.5, phiA / 10 + 1.5);
                    double xa = xc - ent / 2, xz = xc + ent / 2;
                    var bd = new BarDef { Role = BarRole.LiftLoop, DiameterMm = phiA, Steel = "CP-190", Normal = Loc.UnitB };
                    if (pe > 0) bd.Points.Add(P(xa - pe, y, zPe));
                    bd.Points.Add(P(xa, y, zPe));
                    bd.Points.Add(P(xa, y, zTopo - ent / 2));
                    bd.ArcMid[bd.Points.Count - 1] = P(xc, y, zTopo);
                    bd.Points.Add(P(xz, y, zTopo - ent / 2));
                    bd.Points.Add(P(xz, y, zPe));
                    if (pe > 0) bd.Points.Add(P(xz + pe, y, zPe));
                    bars.Add(bd);
                }
        }
        return bars;
    }

    /// <summary>
    /// Armadura dos dentes Gerber (catálogo) nas MESMAS posições da folha do CAD (<see cref="TemplateVigaPreMoldada"/>, DenteViga.cs):
    /// estribos do dente e suspensão; tirante junto da face de baixo do dente, sobre o apoio (<see cref="TemplateVigaPreMoldada.AlturaTirante"/>,
    /// NBR 9062 Fig. 23), com a barra transversal soldada na ponta; costura em U horizontal nos níveis de
    /// <see cref="TemplateVigaPreMoldada.NiveisCostura"/> (2/3·d acima do tirante), fechada na ponta; grampo em U no fundo da viga, do canto do
    /// recorte para dentro (traspassa a inferior; D51); e os grampos da cantoneira inferior (inserto do canto do recorte). Separado para a
    /// seção poligonal (D57), que tem outro arranjo no vão mas o mesmo dente (largura total da seção, como a folha).
    /// </summary>
    public static List<BarDef> BarrasDosDentes(ValoresTemplate v, IReadOnlyList<TipoDente> catalogo = null, double y0 = 0, double z0 = 0)
    {
        catalogo ??= TemplateVigaPreMoldada.CatalogoDentes;
        var bars = new List<BarDef>();
        double b = v.Numero("B"), h = v.Numero("H"), L = v.Numero("L");
        double cobF = v.Numero("CobFundo"), cobT = v.Numero("CobTopo"), cobL = v.Numero("CobLateral"), cobP = v.Numero("CobPontas");
        double t = v.Numero("EstBitola") / 10;
        string acoL = v["LongAco"], acoT = v["EstAco"];
        var lixo = new List<string>();
        var e = TemplateVigaPreMoldada.LerExtremidade(v, true, catalogo, lixo);
        var d = TemplateVigaPreMoldada.LerExtremidade(v, false, catalogo, lixo);
        // topo (face) dos estribos do dente e da suspensão: com 2º estágio, o topo da capa menos o cobrimento (D63, item 12)
        double zTopoT = z0 + TemplateVigaPreMoldada.TopoTransversal(v, h);
        foreach (var (x, esq) in new[] { (e, true), (d, false) })
        {
            if (!x.TemDente) continue;
            var dt = x.Dente;
            double zDente = z0 + h - dt.Altura;   // fundo do dente
            double sg = esq ? 1 : -1, xb = esq ? cobP : L - cobP;
            if (dt.EstGerberQtd > 0 && dt.EstGerberBitola > 0)
            {
                double tg = dt.EstGerberBitola / 10;
                AdicionarConjuntos(bars, TemplateVigaPreMoldada.PosicoesGerber(dt, cobP, esq, L), xx => new BarDef
                {
                    Role = BarRole.BeamGerber, DiameterMm = dt.EstGerberBitola, Steel = acoT, Closed = true, Hooks135 = true, Normal = Loc.UnitA,
                    Points = { P(xx, y0 + cobL + tg / 2, zDente + cobF + tg / 2), P(xx, y0 + b - cobL - tg / 2, zDente + cobF + tg / 2),
                               P(xx, y0 + b - cobL - tg / 2, zTopoT - tg / 2), P(xx, y0 + cobL + tg / 2, zTopoT - tg / 2) },
                });
            }
            if (dt.SuspQtd > 0 && dt.SuspBitola > 0)
            {
                double ts = dt.SuspBitola / 10;
                AdicionarConjuntos(bars, TemplateVigaPreMoldada.PosicoesSuspensao(dt, cobP, esq, L, x.TrechoSuspensao), xx => new BarDef
                {
                    Role = BarRole.BeamHanger, DiameterMm = dt.SuspBitola, Steel = acoT, Closed = true, Hooks135 = true, Normal = Loc.UnitA,
                    Points = { P(xx, y0 + cobL + ts / 2, z0 + cobF + ts / 2), P(xx, y0 + b - cobL - ts / 2, z0 + cobF + ts / 2),
                               P(xx, y0 + b - cobL - ts / 2, zTopoT - ts / 2), P(xx, y0 + cobL + ts / 2, zTopoT - ts / 2) },
                });
            }
            // estribo da nervura estreita no trecho do dente (D70, 03/12/2026: "param no topo da capa"): um em cada posição do estribo do
            // dente (do fundo do dente) e da suspensão (do fundo da peça), até o topo do 2º estágio — os do dente e da suspensão fecham na peça
            if (TemplateVigaPreMoldada.EstriboNervura(v) is { } en)
            {
                double tn = en.Bitola / 10, na = y0 + en.X0 + tn / 2, nb = y0 + en.X0 + en.Largura - tn / 2, nz1 = z0 + en.Y1 - tn / 2;
                void Nervura(IReadOnlyList<double> xs, double nz0) => AdicionarConjuntos(bars, xs, xx => new BarDef
                {
                    Role = BarRole.Stirrup, DiameterMm = en.Bitola, Steel = en.Aco, Closed = true, Hooks135 = true, Normal = Loc.UnitA,
                    Points = { P(xx, na, nz0), P(xx, nb, nz0), P(xx, nb, nz1), P(xx, na, nz1) },
                });
                if (dt.EstGerberQtd > 0 && dt.EstGerberBitola > 0) Nervura(TemplateVigaPreMoldada.PosicoesGerber(dt, cobP, esq, L), zDente + cobF + tn / 2);
                if (dt.SuspQtd > 0 && dt.SuspBitola > 0) Nervura(TemplateVigaPreMoldada.PosicoesSuspensao(dt, cobP, esq, L, x.TrechoSuspensao), z0 + en.Y0 + tn / 2);
            }
            // tirante: uma camada junto da face de baixo do dente (sobre o apoio), dentro do estribo do dente, da ponta (a cobrimento) até
            // TiranteComp — a altura e as posições na largura da SEÇÃO X-X do CAD (DenteNaSecao)
            double tgc = dt.EstGerberQtd > 0 ? dt.EstGerberBitola / 10 : 0;
            double yl = y0 + cobL + tgc, yr = y0 + b - cobL - tgc;
            if (dt.TiranteQtd > 0 && dt.TiranteBitola > 0)
            {
                double rt = dt.TiranteBitola / 20, zt = zDente + TemplateVigaPreMoldada.AlturaTirante(dt, cobF);
                int nt = dt.TiranteQtd;
                for (int i = 0; i < nt; i++)
                {
                    double y = nt == 1 ? (yl + yr) / 2 : yl + rt + i * (yr - yl - 2 * rt) / (nt - 1);
                    bars.Add(new BarDef { Role = BarRole.BeamTie, DiameterMm = dt.TiranteBitola, Steel = acoL, Normal = Loc.UnitB,
                                          Points = { P(xb, y, zt), P(xb + sg * dt.TiranteComp, y, zt) } });
                }
                // barra transversal soldada na ponta do tirante (mesmo φ), por cima dele (embaixo fica o cobrimento)
                bars.Add(new BarDef { Role = BarRole.BeamWelded, DiameterMm = dt.TiranteBitola, Steel = acoL, Normal = Loc.UnitA,
                                      Points = { P(xb + sg * rt, yl, zt + 2 * rt), P(xb + sg * rt, yr, zt + 2 * rt) } });
            }
            // costura: U horizontais fechados na ponta, pernas entrando na viga, um por nível (2/3·d acima do tirante)
            if (dt.CosturaQtd > 0 && dt.CosturaBitola > 0)
            {
                double r = dt.CosturaBitola / 20;
                foreach (double hc in TemplateVigaPreMoldada.NiveisCostura(dt, cobT, cobF))
                    bars.Add(U(BarRole.BeamStitch, dt.CosturaBitola, acoL, xb, sg, dt.CosturaPerna, yl + r, yr - r, zDente + hc));
            }
            // grampo: U no fundo da viga, fechado no canto do recorte (a cobrimento da face) e as pernas entrando na viga, por dentro do
            // estribo da alma; o 1º na altura da elevação do CAD e os outros empilhados acima dele (até 4 U junto do fundo, CalculoViga)
            if (dt.GrampoQtd > 0 && dt.GrampoBitola > 0)
            {
                double r = dt.GrampoBitola / 20, xg = esq ? x.CompDente + cobP : L - x.CompDente - cobP;
                double zg = z0 + cobF + t + r, passo = 2 * r + 2;
                for (int i = 0; i < dt.GrampoQtd; i++)
                    bars.Add(U(BarRole.BeamHairpin, dt.GrampoBitola, acoL, xg, sg, dt.GrampoPerna, y0 + cobL + t + r, y0 + b - cobL - t - r, zg + i * passo));
            }
            // grampos da cantoneira inferior (inserto no canto do recorte): em leque, no plano da elevação, distribuídos na cantoneira
            if (TemplateVigaPreMoldada.TemCantInf(v, esq, x) && TemplateVigaPreMoldada.TemGrampoCantInf(v))
            {
                var g = TemplateVigaPreMoldada.GrampoCantInf(TemplateVigaPreMoldada.PerfilCantInf(v).Esp, v.Numero("CantInfGrampoBitola"), v.Numero("CantInfGrampoPerna"));
                double comp = Math.Min(v.Numero("CantInfComp"), b), xc = esq ? x.CompDente : L - x.CompDente;
                foreach (double yg in TemplateVigaPreMoldada.PosicoesGramposCantInf(comp, v.Inteiro("CantInfGrampoQtd")))
                {
                    double y = y0 + (b - comp) / 2 + yg;
                    var bd = new BarDef { Role = BarRole.BeamHairpin, DiameterMm = v.Numero("CantInfGrampoBitola"), Steel = acoL, Normal = Loc.UnitB };
                    foreach (var (gx, gz) in g) bd.Points.Add(P(xc + sg * gx, y, z0 + gz));
                    bars.Add(bd);
                }
            }
        }
        return bars;
    }

    /// <summary>U horizontal (grampo, costura): fechado em <paramref name="xb"/>, pernas de comprimento <paramref name="perna"/> no sentido <paramref name="sg"/>.</summary>
    private static BarDef U(BarRole role, double phi, string aco, double xb, double sg, double perna, double ya, double yb, double z) => new BarDef
    {
        Role = role, DiameterMm = phi, Steel = aco, Normal = Loc.UnitC,
        Points = { P(xb + sg * perna, ya, z), P(xb, ya, z), P(xb, yb, z), P(xb + sg * perna, yb, z) },
    };

    /// <summary>
    /// Armadura da aba (grampo ou estribo fechado da aba e as longitudinais da ponta) e do ressalto (estribo até o fundo, construtivas
    /// e a barra em L de ligação com a capa), pelas mesmas funções da SEÇÃO - ARMADURA do CAD. A seção do CAD olha a viga com o
    /// lado esquerdo (y maior) à esquerda: x da seção → y = y0 + b − x. No trecho do dente, o que desceria abaixo do fundo do dente
    /// para nele (estribo do ressalto, perna da ligação) ou fica de fora (grampo da aba que passa pelo recorte), com aviso.
    /// </summary>
    private static void AbaERessalto(List<BarDef> bars, ValoresTemplate v, ConfiguracaoArmadura cfg, double b, double h, double L,
        double y0, double z0, ExtremidadeViga e, ExtremidadeViga d, List<string> avisos)
    {
        double cobF = v.Numero("CobFundo"), cobP = v.Numero("CobPontas");
        string acoL = v["LongAco"], acoT = v["EstAco"];
        Loc S(double x, (double X, double Y) q) => P(x, y0 + b - q.X, z0 + q.Y);
        // fundo do concreto em x (o dente sobe o fundo)
        double Fundo(double x) => e.TemDente && x < e.CompDente ? h - e.Dente.Altura : d.TemDente && x > L - d.CompDente ? h - d.Dente.Altura : 0;

        var aba = TemplateVigaPreMoldada.LerAba(v, h, L, e, d, null);
        if (aba.Existe)
        {
            var xs = TemplateVigaPreMoldada.PosicoesEstribosAba(v, cfg, aba);
            double phi = v.Numero("AbaEstBitola"), r = phi / 20;
            int fora = 0;
            void Estribos(List<(double X, double Y)> pol, bool fechado)
            {
                if (pol == null) return;
                double yMin = pol.Min(q => q.Y) - r;
                var ok = xs.Where(x => yMin >= Fundo(x) + cobF / 2).ToList();
                fora += xs.Count - ok.Count;
                AdicionarConjuntos(bars, ok, x => new BarDef
                {
                    Role = fechado ? BarRole.BeamLedge : BarRole.BeamLedgeHairpin, DiameterMm = phi, Steel = acoT, Normal = Loc.UnitA,
                    Closed = fechado, Hooks135 = fechado, Points = pol.Select(q => S(x, q)).ToList(),
                });
            }
            if (TemplateVigaPreMoldada.EstriboNaAba(v, aba))
            {
                if (aba.Direita) Estribos(TemplateVigaPreMoldada.PoligonoEstriboProprioAba(v, aba, b, 0, 0, true), true);
                if (aba.Esquerda) Estribos(TemplateVigaPreMoldada.PoligonoEstriboProprioAba(v, aba, b, 0, 0, false), true);
            }
            else if (TemplateVigaPreMoldada.GrampoUnicoNaAba(v, aba))
                Estribos(TemplateVigaPreMoldada.PoligonoGrampoUnicoAba(v, aba, b, 0, 0), false);   // D63: uma barra para as duas abas
            else if (TemplateVigaPreMoldada.GrampoNaAba(v, aba))
            {
                if (aba.Direita) Estribos(TemplateVigaPreMoldada.PoligonoGrampoAba(v, aba, b, 0, 0, true), false);
                if (aba.Esquerda) Estribos(TemplateVigaPreMoldada.PoligonoGrampoAba(v, aba, b, 0, 0, false), false);
            }
            else Estribos(TemplateVigaPreMoldada.PoligonoEstriboAba(v, aba, b, 0, 0), true);
            if (fora > 0) avisos.Add($"Aba: {fora} grampo(s)/estribo(s) da aba no trecho do dente desceriam abaixo do recorte e não foram criados — conferir.");
            double x0 = aba.Ini + cobP, x1 = aba.Fim - cobP;
            if (x1 - x0 >= 10)
                foreach (var q in TemplateVigaPreMoldada.PontosLongAba(v, aba, b, 0, 0))
                    bars.Add(new BarDef { Role = BarRole.BeamLedgeBar, DiameterMm = v.Numero("AbaLongBitola"), Steel = acoL, Normal = Loc.UnitB,
                                          Points = { S(x0, q), S(x1, q) } });
        }

        var rs = TemplateVigaPreMoldada.LerRessalto(v, b, h, null);
        if (!rs.Existe) return;
        // estribo do ressalto: do fundo (ou do fundo do dente) ao topo do ressalto
        double phiR = v.Numero("RessEstBitola"), tR = phiR / 20;
        var (bx1, by1, bx2, by2) = TemplateVigaPreMoldada.CaixaEstriboRessalto(v, rs, b, h, 0, 0);
        if (bx2 - bx1 > 2 && by2 - by1 > 2)
        {
            var xs = TemplateVigaPreMoldada.PosicoesAoLongo(v, cfg, L, phiR, v.Numero("RessEstEsp"));
            foreach (var grupo in xs.GroupBy(Fundo))
            {
                double yb = Math.Max(by1, grupo.Key + cobF + tR);
                if (by2 - yb < 2) continue;
                AdicionarConjuntos(bars, grupo.ToList(), x => new BarDef
                {
                    Role = BarRole.BeamUpstand, DiameterMm = phiR, Steel = acoT, Normal = Loc.UnitA, Closed = true, Hooks135 = true,
                    Points = { S(x, (bx1, yb)), S(x, (bx2, yb)), S(x, (bx2, by2)), S(x, (bx1, by2)) },
                });
            }
            foreach (var q in TemplateVigaPreMoldada.PontosLongRessalto(v, rs, b, h, 0, 0))
                bars.Add(new BarDef { Role = BarRole.BeamUpstandBar, DiameterMm = v.Numero("RessLongBitola"), Steel = acoL, Normal = Loc.UnitB,
                                      Points = { S(cobP, q), S(L - cobP, q) } });
        }
        // ligação com a capa (L): perna vertical no ressalto e na alma, perna horizontal saindo para a capa
        double phiL = v.Numero("LigCapaBitola");
        var l = TemplateVigaPreMoldada.PoligonoLigacaoCapa(v, rs, b, h, 0, 0);
        foreach (var grupo in TemplateVigaPreMoldada.PosicoesAoLongo(v, cfg, L, phiL, v.Numero("LigCapaEsp")).GroupBy(Fundo))
        {
            double yPe = Math.Max(l[0].Y, grupo.Key + cobF + phiL / 20);
            if (l[1].Y - yPe < 5) continue;
            AdicionarConjuntos(bars, grupo.ToList(), x => new BarDef
            {
                Role = BarRole.BeamTopping, DiameterMm = phiL, Steel = acoL, Normal = Loc.UnitA,
                Points = { S(x, (l[0].X, yPe)), S(x, l[1]), S(x, l[2]) },
            });
        }
    }

    /// <summary>Posições ao longo da viga → conjuntos do Revit: trechos de espaçamento constante viram um conjunto com quantidade.</summary>
    private static void AdicionarConjuntos(List<BarDef> bars, IReadOnlyList<double> xs, Func<double, BarDef> criar)
    {
        var l = xs.OrderBy(x => x).ToList();
        int i = 0;
        while (i < l.Count)
        {
            int j = i + 1;
            double s = j < l.Count ? l[j] - l[i] : 0;
            while (j + 1 < l.Count && Math.Abs(l[j + 1] - l[j] - s) < 0.05) j++;
            if (j >= l.Count) j = l.Count - 1;
            int n = s > 0 ? j - i + 1 : 1;
            var bd = criar(l[i]);
            bd.Count = n;
            bd.Spacing = n > 1 ? Ft(s) : 0;
            bars.Add(bd);
            i += n;
        }
    }

    /// <summary>Gira o conjunto 180° em torno do eixo vertical da peça (peça igual, girada em relação à representante).</summary>
    public static List<BarDef> Girar180(IEnumerable<BarDef> bars, double comprimentoFt, double larguraFt)
    {
        Loc G(Loc p) => new Loc(comprimentoFt - p.A, larguraFt - p.B, p.C);
        Loc Gd(Loc d) => new Loc(-d.A, -d.B, d.C);
        return bars.Select(b =>
        {
            var n = new BarDef
            {
                Role = b.Role, DiameterMm = b.DiameterMm, Steel = b.Steel, Closed = b.Closed, Hooks135 = b.Hooks135, Count = b.Count,
                Spacing = b.Spacing, Points = b.Points.Select(G).ToList(), Normal = Gd(b.Normal),
                ArcMid = b.ArcMid.ToDictionary(kv => kv.Key, kv => G(kv.Value)),
            };
            return n;
        }).ToList();
    }
}
