using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;
using DEB.Core.Elementos.Viga.PreMoldada.Calculo.Protensao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Uma seção x do campo de tensões (D74). kN, cm, kN·m (momentos), kN/cm² (tensões), cm²/m (estribos).</summary>
public sealed class EstacaoCampo
{
    /// <summary>Posição (cm, da ponta esquerda).</summary>
    public double X;
    /// <summary>Esforços de cálculo do ELU usados (os do cálculo): Md (+ traciona a base) e Md− (negativo), kN·m; Vd com sinal, kN; Td, kN·m.</summary>
    public double Md, MdNeg, Vd, Td;
    /// <summary>Braço de alavanca do estado último (cm): banzo comprimido ↔ tirante, o do MRd da armadura adotada.</summary>
    public double Z;
    /// <summary>Braço efetivo (cm): z; na protendida, onde a protensão sozinha já passa de Md/z, a linha de pressões desce (Md/Fc).</summary>
    public double ZEfetivo;
    /// <summary>Profundidade da zona comprimida no estado último (cm, do topo) e cotas (cm, do fundo) da resultante de compressão e do tirante.</summary>
    public double AlturaBanzo, ZBanzo, ZTirante;
    /// <summary>Compressão no banzo Fc = Md/z (na protendida, o maior entre Md/z e a protensão Pd) e a do estado último FcR (kN).</summary>
    public double Fc, FcR;
    /// <summary>Tensão média no banzo Fc/A e o limite (a do estado último: αc·fcd no bloco retangular; Cc/A na protendida), kN/cm².</summary>
    public double SigmaC, LimiteC;
    /// <summary>
    /// Tirante inferior (kN): a demanda com a decalagem aℓ (envoltória de Md/z deslocada de aℓ; no nó do apoio, Rst = (aℓ/d)·Vd da
    /// verificação de ancoragem), sem a decalagem (Md/z) e a resistência (As·fyd; na protendida, MRd/z com a tensão de cada cordoalha limitada
    /// pela ancoragem — a força disponível cresce da ponta; no nó do apoio, Fp + As·fyd).
    /// </summary>
    public double Fs, FsSemDecalagem, FsR;
    /// <summary>Parcela da protensão no tirante (kN): 0,9·P∞ das cordoalhas abaixo do CG (γp = 0,9 do ELU, com a transferência); 0 na armada.</summary>
    public double Pd;
    /// <summary>Decalagem usada (cm).</summary>
    public double Al;
    /// <summary>Nó do apoio (a demanda do tirante é a força de ancoragem Rst).</summary>
    public bool NoApoio;
    /// <summary>Bielas da alma: σcw = |Vd|/(bw·0,9d·sen θ·cos θ) e o limite fcd2 = 0,60·αv2·fcd (o mesmo do VRd2), kN/cm²; bw e d (cm).</summary>
    public double SigmaCw, LimiteCw, Bw, D;
    /// <summary>Parcela do concreto Vc e a dos estribos Vsw = Vd − Vc (modelo I), kN.</summary>
    public double Vc, Vsw;
    /// <summary>Estribos (cm²/m): o necessário e o adotado da fase que governa.</summary>
    public double AswNec, AswAdotado;
    /// <summary>Estribo adotado na seção: bitola (mm), espaçamento (cm) e ramos.</summary>
    public double EstriboBitola, EstriboEsp;
    public int EstriboRamos;
    /// <summary>
    /// Tirante superior do momento negativo (kN): demanda |Md−|/z e resistência (NaN = sem armadura para ele); cota da armadura (cm, do fundo da
    /// peça): a superior da peça ou, com capa, a negativa da ligação na capa (D73, item 7).
    /// </summary>
    public double FsSup, FsSupR, ZTiranteSup;
    /// <summary>Aproveitamentos (demanda/resistência): banzo, tirante, bielas (com a torção, 17.7.2.2), estribos e tirante superior.</summary>
    public double UsoBanzo, UsoTirante, UsoBiela, UsoEstribo, UsoTiranteSup = double.NaN;
}

/// <summary>Leque (campo em leque) num apoio ou sob uma carga concentrada: posição, sentido em que abre (+1 para a direita) e a força (kN).</summary>
public sealed class LequeCampo
{
    public double X, Forca;
    public bool Apoio;
    public int Sentido;
}

/// <summary>Carga concentrada desenhada (de cálculo, kN).</summary>
public sealed class CargaCampo
{
    public double X, Fd, G, Q;
}

/// <summary>
/// Um dente Gerber no campo de tensões (D74): o modelo de bielas e tirantes do cálculo (<see cref="BielasTirantesDente"/>, passo 7, fase final),
/// com os aproveitamentos de cada barra e nó pelas mesmas verificações (K10, K11, K43 a K46).
/// </summary>
public sealed class DenteCampo
{
    public bool Esquerda;
    public string Nome = "", Fase = "";
    public BielasTirantesDente.Resultado R;
    /// <summary>Altura do dente e da viga (com a capa na fase final), comprimento do dente, suspensão (do 1º ao último estribo) e apoio (cm).</summary>
    public double AlturaDente, AlturaViga, CompDente, XSuspIni, XSuspFim, CompApoio;
    /// <summary>Armaduras adotadas (cm²) e as resistências (kN).</summary>
    public double AsTirante, AsSuspensao, TiranteR, SuspensaoR;
    public double UsoTirante, UsoSuspensao, UsoBielaAB, UsoNoA, UsoNoB, UsoBielaCE;
}

/// <summary>Ponta com a ancoragem da protensão (região D): transferência, espalhamento e fretagem (do cálculo da protensão).</summary>
public sealed class PontaProtensaoCampo
{
    public bool Esquerda;
    /// <summary>Maior ℓbpt das cordoalhas do tirante (cm), x do fim da transferência mais afastado da ponta e a fretagem (kN, cm², cm).</summary>
    public double Lbpt, XFimTransferencia, ForcaFretagem, AsFretagem, ZonaFretagem;
}

/// <summary>Cordoalhas de um grupo para o desenho: cota (cm do fundo), trecho e isolamentos (cm) e a força P∞ no meio (kN).</summary>
public sealed class CordoalhaCampo
{
    public double Y, Ini, Fim, IsolE, IsolD, Lbpt, PInfMeio;
    public int Quantidade;
    public double Bitola;
    public bool NoTirante;
}

/// <summary>O campo de tensões de um modelo (armada: a envoltória do cálculo; protendida: cada modelo de ligação).</summary>
public sealed class CampoTensoesModelo
{
    public string Nome = "";
    public bool Protendida;
    /// <summary>Geometria (cm): comprimento, apoios, alturas (peça e total com o 2º estágio), dentes.</summary>
    public double L, Xa, Xb, HPeca, HTotal, CompDenteE, CompDenteD, AlturaDenteE, AlturaDenteD;
    /// <summary>Trecho com o campo contínuo da alma (cm): entre os apoios; com dente, a partir da linha da suspensão.</summary>
    public double X0, X1;
    /// <summary>θ das bielas (rad) e as resistências (kN/cm²): fcd, fcd2 = 0,60·αv2·fcd, fyd, fywd; αv2.</summary>
    public double Theta = Math.PI / 4, Fcd, Fcd2, Fyd, Fywd, Alfav2;
    /// <summary>Armadura do tirante inferior (texto) e a decalagem do cálculo (cm).</summary>
    public string TextoTirante = "", TextoEstribos = "";
    public double Al;
    /// <summary>Carga distribuída de cálculo (kN/m) e as concentradas.</summary>
    public double CargaDistribuida;
    public List<CargaCampo> Cargas { get; } = new List<CargaCampo>();
    public List<EstacaoCampo> Estacoes { get; } = new List<EstacaoCampo>();
    public List<LequeCampo> Leques { get; } = new List<LequeCampo>();
    public List<DenteCampo> Dentes { get; } = new List<DenteCampo>();
    public List<PontaProtensaoCampo> PontasProtensao { get; } = new List<PontaProtensaoCampo>();
    public List<CordoalhaCampo> Cordoalhas { get; } = new List<CordoalhaCampo>();
    /// <summary>Hipóteses e simplificações (texto da aba e da D74).</summary>
    public List<string> Hipoteses { get; } = new List<string>();
    /// <summary>Seções de conferência da tabela (índices de <see cref="Estacoes"/>) com o nome.</summary>
    public List<(int I, string Nome)> Conferencia { get; } = new List<(int, string)>();

    public double UsoMax(Func<EstacaoCampo, double> f) => Estacoes.Select(f).Where(u => !double.IsNaN(u)).DefaultIfEmpty(0).Max();
}

/// <summary>
/// Campo de tensões da viga no ELU (D74, pedido do engenheiro de 04/12/2026: "diagrama de campos de tensões (CSFM?) para a viga e também
/// para a não protendida"): um modelo de campos de tensões DESCONTÍNUOS de equilíbrio (teorema do limite inferior), montado com os números
/// do cálculo — não é o CSFM (Compatible Stress Field Method), que resolve a compatibilidade de deformações por elementos finitos não lineares.
/// Treliça de Mörsch, modelo I da NBR 6118 (θ = 45°, 17.4.2.2): banzo comprimido com a zona comprimida do estado último da armadura adotada,
/// tirante inferior com Md/z e a decalagem aℓ (17.4.2.2 c; no nó do apoio, Rst = (aℓ/d)·Vd, 18.3.2.4), campo paralelo de bielas na alma
/// (σcw = Vd/(bw·0,9d·sen θ·cos θ) contra fcd2 = 0,60·αv2·fcd — o mesmo limite do VRd2), estribos (o Asw/s do cálculo × o adotado), leques nos
/// apoios e sob as cargas concentradas e, nos dentes Gerber, o modelo de bielas e tirantes do passo 7. Na protendida, a protensão entra como
/// ação: 0,9·P∞ no tirante (com a transferência ao longo de ℓbpt), a linha de pressões onde a protensão sozinha passa de Md/z e a tensão de
/// cada cordoalha limitada pela ancoragem (a resistência do tirante cresce da ponta). Todas as contas são as dos passos (D26): nada recalculado
/// por outro caminho.
/// </summary>
public static class CamposTensoesViga
{
    /// <summary>θ das bielas: 45°, o do modelo I do cálculo (cortante e torção).</summary>
    public const double Theta = Math.PI / 4;

    /// <summary>Os campos de tensões do cálculo: na armada, um (a envoltória que o cálculo usa); na protendida, um por modelo de ligação.</summary>
    public static List<CampoTensoesModelo> Montar(ResultadoCalculoViga r)
    {
        var l = new List<CampoTensoesModelo>();
        var c = r?.Contexto;
        if (c == null || r.Inferior == null && (r.Protensao == null || r.Protensao.Modelos.Count == 0)) return l;
        var rp = r.Protensao;
        if (rp != null && rp.Modelos.Count > 0)
            foreach (var m in rp.Modelos) l.Add(Protendida(c, rp, m));
        else l.Add(Armada(c));
        return l;
    }

    private static double A(double phiMm) => CalculoViga.A(phiMm);
    private static string N(double v, string f = "0.##") => Fmt.Virgula(v, f);

    // ------------------------------------------------------------------ comum

    private static CampoTensoesModelo Base(ContextoCalculoViga c, string nome, bool protendida, double hTotal)
    {
        var r = c.R; var k = c.Coef;
        var cm = new CampoTensoesModelo
        {
            Nome = nome, Protendida = protendida, L = c.L, Xa = c.Xa, Xb = c.Xb, HPeca = c.H, HTotal = hTotal,
            CompDenteE = c.ExtremidadeE.CompDente, CompDenteD = c.ExtremidadeD.CompDente,
            AlturaDenteE = c.ExtremidadeE.TemDente ? c.ExtremidadeE.Dente.Altura : 0, AlturaDenteD = c.ExtremidadeD.TemDente ? c.ExtremidadeD.Dente.Altura : 0,
            Fcd = c.Fcd, Alfav2 = c.Alfav2, Fcd2 = 0.6 * c.Alfav2 * c.Fcd, Fyd = c.Fyd, Fywd = c.Fywd,
            CargaDistribuida = k.GamaG * c.GTotal + k.GamaQ * c.QTotal,
        };
        foreach (var q in c.Cargas.Concentradas.Where(q => q.X > 1e-6 && q.X < c.L - 1e-6))
            cm.Cargas.Add(new CargaCampo { X = q.X, G = q.G, Q = q.Q, Fd = k.GamaG * q.G + k.GamaQ * q.Q });
        cm.X0 = c.Xa; cm.X1 = c.Xb;
        foreach (var bd in r.BielasDentes)
        {
            var q = bd.R;
            var d = new DenteCampo
            {
                Esquerda = bd.Esquerda, Nome = bd.Nome, Fase = bd.Fase, R = q, AlturaDente = bd.AlturaDente, AlturaViga = bd.AlturaViga, CompDente = bd.CompDente,
                XSuspIni = bd.XSuspIni, XSuspFim = bd.XSuspFim, CompApoio = bd.CompApoio, AsTirante = bd.AsTirante, AsSuspensao = bd.AsSuspensao,
                TiranteR = bd.AsTirante * bd.Fyd, SuspensaoR = bd.AsSuspensao * Math.Min(bd.Fywd, 43.5),
            };
            double Uso(int i) => q.Concreto[i].Tensao / q.Concreto[i].Limite;
            d.UsoTirante = d.TiranteR > 0 ? q.Tirante / d.TiranteR : 9;                     // K46
            d.UsoSuspensao = d.SuspensaoR > 0 ? q.Suspensao / d.SuspensaoR : 9;             // K10 (As,nec/As,adot)
            d.UsoNoA = Math.Max(Uso(0), Uso(1));                                            // K43
            d.UsoBielaAB = Uso(2);                                                          // K11
            d.UsoNoB = q.CabeBanzo ? Uso(3) : 9;                                            // K44
            d.UsoBielaCE = Uso(4);                                                          // K45
            cm.Dentes.Add(d);
            // o campo contínuo da alma começa na linha da suspensão (nó C): antes dela vale o modelo do dente
            double xs = q.NoC.X;
            if (bd.Esquerda) cm.X0 = Math.Max(cm.X0, xs); else cm.X1 = Math.Min(cm.X1, c.L - xs);
        }
        return cm;
    }

    /// <summary>Valor de uma série (x, v) em x por interpolação linear; fora dela, 0.</summary>
    private static double Interp(IList<(double X, double V)> s, double x)
    {
        if (s.Count == 0 || x < s[0].X - 1e-9 || x > s[s.Count - 1].X + 1e-9) return 0;
        for (int i = 1; i < s.Count; i++)
            if (x <= s[i].X + 1e-9)
            {
                double d = s[i].X - s[i - 1].X;
                return d > 1e-12 ? s[i - 1].V + (s[i].V - s[i - 1].V) * (x - s[i - 1].X) / d : Math.Max(s[i - 1].V, s[i].V);
            }
        return s[s.Count - 1].V;
    }

    /// <summary>
    /// Envoltória decalada (17.4.2.2 c): o maior valor de <paramref name="m"/> entre x − aℓ e x + aℓ (pontos da série e as duas pontas da janela,
    /// interpoladas) — o diagrama de Md/z deslocado de aℓ para o lado desfavorável.
    /// </summary>
    private static double Decalado(IList<(double X, double V)> m, double x, double al)
    {
        double v = Math.Max(Interp(m, x - al), Interp(m, x + al));
        foreach (var p in m) if (p.X >= x - al - 1e-9 && p.X <= x + al + 1e-9) v = Math.Max(v, p.V);
        return v;
    }

    private static void Estribos(ContextoCalculoViga c, EstacaoCampo e, double vd, Func<int, double, (double Tem, double Nec, double TemT, double NecT)> calc)
    {
        var r = c.R;
        var (n, s) = PassoCisalhamento.EstriboAdotadoEm(r, e.X);
        e.EstriboRamos = n; e.EstriboEsp = s; e.EstriboBitola = r.EstBitola;
        if (!(s > 0) || !(r.EstBitola > 0)) { e.UsoEstribo = double.NaN; return; }
        var (tem, nec, temT, necT) = calc(n, s);
        double uF = tem > 0 ? nec / tem : 9, uT = temT > 0 ? necT / temT : 0;
        if (uT > uF) { e.UsoEstribo = uT; e.AswNec = necT * 100; e.AswAdotado = temT * 100; }
        else { e.UsoEstribo = uF; e.AswNec = nec * 100; e.AswAdotado = tem * 100; }
        if (double.IsInfinity(e.UsoEstribo) || double.IsNaN(e.UsoEstribo)) e.UsoEstribo = 9;
    }

    private static void Leques(ContextoCalculoViga c, CampoTensoesModelo cm, double vdE, double vdD)
    {
        if (!c.ExtremidadeE.TemDente) cm.Leques.Add(new LequeCampo { X = c.Xa, Apoio = true, Sentido = +1, Forca = vdE });
        if (!c.ExtremidadeD.TemDente) cm.Leques.Add(new LequeCampo { X = c.Xb, Apoio = true, Sentido = -1, Forca = vdD });
        foreach (var q in cm.Cargas.Where(q => q.X > cm.X0 + 1e-6 && q.X < cm.X1 - 1e-6))
            cm.Leques.Add(new LequeCampo { X = q.X, Apoio = false, Sentido = 0, Forca = q.Fd });
    }

    /// <summary>Seções de conferência: apoios, d dos apoios, quartos, meio, Md máximo, cargas concentradas e o fim da zona das pontas.</summary>
    private static void Conferencia(ContextoCalculoViga c, CampoTensoesModelo cm, double d, IEnumerable<(double X, string Nome)> extras)
    {
        var alvo = new List<(double X, string Nome)>
        {
            (cm.X0, cm.X0 > c.Xa + 1e-6 ? "suspensão do dente (esq.)" : "apoio esquerdo"), (cm.X0 + d, "d do apoio esq."),
            (c.Xa + (c.Xb - c.Xa) / 4, "¼ do vão"), ((c.Xa + c.Xb) / 2, "meio do vão"), (c.Xa + 3 * (c.Xb - c.Xa) / 4, "¾ do vão"),
            (cm.X1 - d, "d do apoio dir."), (cm.X1, cm.X1 < c.Xb - 1e-6 ? "suspensão do dente (dir.)" : "apoio direito"),
        };
        alvo.AddRange(extras);
        alvo.AddRange(cm.Cargas.Select(q => (q.X, "carga concentrada")));
        var r = c.R;
        if (r.ZonaPonta > 0) { alvo.Add((r.XZonaE, "fim da zona das pontas")); alvo.Add((r.XZonaD, "fim da zona das pontas")); }
        var usados = new HashSet<int>();
        foreach (var (x, nome) in alvo.Where(a => a.X >= cm.X0 - 1e-6 && a.X <= cm.X1 + 1e-6).OrderBy(a => a.X))
        {
            int i = Enumerable.Range(0, cm.Estacoes.Count).OrderBy(j => Math.Abs(cm.Estacoes[j].X - x)).FirstOrDefault();
            if (cm.Estacoes.Count == 0 || !usados.Add(i)) continue;
            cm.Conferencia.Add((i, nome));
        }
        cm.Conferencia.Sort((a, b) => a.I.CompareTo(b.I));
    }

    // ------------------------------------------------------------------ armada

    private static CampoTensoesModelo Armada(ContextoCalculoViga c)
    {
        var r = c.R; var mat = c.Material; var sec = c.SecaoComposta;
        double d = c.AlturaUtil, hTot = sec.H, fyd = c.Fyd, fywd = c.Fywd;
        var cm = Base(c, r.ModelosAnalise != null ? $"Envoltória do cálculo ({r.ModelosAnalise})" : "Biapoiada (cargas digitadas)", false, hTot);
        double As = r.Inferior.Area;
        var eu = sec.EstadoResistente(mat, As, d);     // o mesmo estado do MRd (passo 3)
        double z = eu.Z, zs = hTot - d, zc = hTot - eu.T;
        cm.Al = r.Al;
        cm.TextoTirante = $"{r.Inferior.Texto} = {N(As)} cm² (As·fyd = {N(As * fyd, "0")} kN)";
        cm.TextoEstribos = r.ZonaPonta > 0
            ? $"ø{N(r.EstBitola, "0.#")} c/{N(r.EspPonta, "0.#")} ({r.RamosPonta} ramos) nas pontas e c/{N(r.EspVao, "0.#")} ({r.RamosVao} ramos) no vão"
            : $"ø{N(r.EstBitola, "0.#")} c/{N(r.EspVao, "0.#")} ({r.RamosVao} ramos)";
        var mPos = r.Diagrama.Select(p => (p.X, V: Math.Max(0, p.Md))).OrderBy(p => p.X).ToList();
        var mNeg = r.DiagramaNegativo.Select(p => (p.X, V: -p.Md)).OrderBy(p => p.X).ToList();
        bool torcao = c.SecaoTorcao != null && r.TRd2 > 0;
        // tirante superior do negativo (D51): as negativas que cobrem x ou, sem elas no lado, a superior existente (não somam, decisão do usuário)
        double phiSup = c.Padrao.Where(q => q.Funcao == TemplateVigaPreMoldada.FSuperior).Select(q => q.Bitola).DefaultIfEmpty(10).Max();
        double AsSupEm(double x, out double phi)
        {
            bool esq = x <= c.L / 2;
            var ngs = r.Negativas.Where(q => (q.Lado == "esquerda") == esq).ToList();
            phi = ngs.Count > 0 ? ngs.Max(q => q.Bitola) : phiSup;
            if (ngs.Count == 0) return c.AsSupPadrao;
            return ngs.Where(q => x >= q.Ini - 1e-6 && x <= q.Fim + 1e-6).Sum(q => q.N * A(q.Bitola));
        }
        var pts = r.Diagrama.Where(p => p.X >= cm.X0 - 1e-6 && p.X <= cm.X1 + 1e-6).OrderBy(p => p.X).ToList();
        if (pts.Count == 0 || pts[0].X > cm.X0 + 1e-6) pts.Insert(0, (cm.X0, Interp(mPos, cm.X0), r.Diagrama.OrderBy(p => Math.Abs(p.X - cm.X0)).First().Vd));
        if (pts[pts.Count - 1].X < cm.X1 - 1e-6) pts.Add((cm.X1, Interp(mPos, cm.X1), r.Diagrama.OrderBy(p => Math.Abs(p.X - cm.X1)).First().Vd));
        for (int j = 0; j < pts.Count; j++)
        {
            var p = pts[j];
            var e = new EstacaoCampo { X = p.X, Md = p.Md, Vd = p.Vd, Z = z, ZEfetivo = z, AlturaBanzo = eu.Bloco, ZBanzo = zc, ZTirante = zs, Bw = r.Bw, D = d, Al = r.Al };
            bool apE = !c.ExtremidadeE.TemDente && Math.Abs(p.X - c.Xa) < 1e-6, apD = !c.ExtremidadeD.TemDente && Math.Abs(p.X - c.Xb) < 1e-6;
            // nos apoios: o Vd do cálculo junto ao apoio (VdE, VdD), o mesmo de K5, K6 e K8
            double vd = apE ? r.VdE : apD ? r.VdD : Math.Abs(p.Vd);
            if (apE) e.Vd = r.VdE; else if (apD) e.Vd = -r.VdD;
            double mp = Math.Max(0, p.Md);
            // banzo comprimido: Fc = Md/z contra a força do bloco do estado último (Rcc) — σc/αc·fcd = Fc/Rcc
            e.Fc = mp * 100 / z; e.FcR = eu.Rcc; e.UsoBanzo = e.Fc / e.FcR;
            e.SigmaC = eu.ABloco > 0 ? e.Fc / eu.ABloco : 0; e.LimiteC = eu.TensaoBloco;
            // tirante: Md/z com a decalagem; no nó do apoio, Rst = (aℓ/d)·Vd (K8)
            e.FsSemDecalagem = e.Fc;
            e.Fs = Decalado(mPos, p.X, r.Al) * 100 / z;
            e.FsR = As * fyd;
            if (apE || apD)
            {
                double al = Cisalhamento.Decalagem(vd, r.Vc, d);
                e.Fs = Cisalhamento.AsNoApoio(al, d, vd, fyd) * fyd; e.Al = al; e.NoApoio = true;
            }
            e.UsoTirante = e.Fs / e.FsR;
            // bielas: σcw com z = 0,9d e θ = 45° contra fcd2 (σcw/fcd2 = Vd/VRd2); com a torção, a interação 17.7.2.2
            double zv = 0.9 * d;
            e.SigmaCw = vd / (r.Bw * zv * Math.Sin(Theta) * Math.Cos(Theta)); e.LimiteCw = cm.Fcd2;
            e.Td = c.TdEm(p.X) / 100;
            e.UsoBiela = torcao ? TorcaoViga.InteracaoBielas(vd, r.VRd2, c.TdEm(p.X), r.TRd2 * 100) : e.SigmaCw / e.LimiteCw;
            e.Vc = r.Vc; e.Vsw = Cisalhamento.AswPorCortante(vd, r.Vc, d, fywd) * 0.9 * d * fywd;
            Estribos(c, e, vd, (n, s) => { var q = PassoCisalhamento.EstribosEm(c, vd, p.X, n, r.EstBitola, s); return (q.TemFinal, q.NecFinal, q.TemTrans, q.NecTrans); });
            // negativo (ligação semirrígida): tirante no topo
            double mn = Interp(mNeg, p.X);
            if (mn > 1e-9)
            {
                e.MdNeg = -mn;
                double asS, dn;
                if (c.Capa > 0)
                {
                    // D73 (item 7): com capa, a negativa da ligação é a armadura da capa — a área proposta na ponta (K22) e d do fundo da peça
                    // até ela, compressão no fundo da peça (a conta do passo 5b)
                    string lado = p.X <= c.L / 2 ? "esquerda" : "direita";
                    asS = r.NegativasNaCapa.Where(q => q.Lado == lado).Select(q => q.AsNec).DefaultIfEmpty(0).First();
                    dn = c.H + c.Capa - PassoNegativa.CobrimentoNaCapa(c);
                }
                else
                {
                    asS = AsSupEm(p.X, out double phi);
                    dn = c.H - c.CobTopo - c.BitolaEstriboCm - phi / 20;
                }
                double zn = c.SecaoPeca.EstadoResistente(mat, Math.Max(asS, 1e-6), dn, topo: false).Z;
                e.ZTiranteSup = dn;
                e.FsSup = Decalado(mNeg, p.X, r.Al) * 100 / zn;
                e.FsSupR = asS * fyd;
                e.UsoTiranteSup = e.FsSupR > 0 ? e.FsSup / e.FsSupR : 9;
            }
            cm.Estacoes.Add(e);
        }
        Leques(c, cm, r.VdE, r.VdD);
        Conferencia(c, cm, d, new[] { (r.XMdMax, "Md máximo") });
        cm.Hipoteses.Add($"Banzo comprimido: a zona comprimida do estado último da armadura adotada — bloco retangular λx = {N(eu.Bloco, "0.0")} cm " +
                         $"(x = {N(eu.X, "0.0")} cm), tensão αc·fcd{(eu.TensaoBloco < mat.AlfaC * mat.Fcd - 1e-12 ? "·0,9" : "")} = {N(eu.TensaoBloco * 10, "0.00")} MPa; " +
                         $"braço z = d − t = {N(d, "0.0")} − {N(eu.T, "0.0")} = {N(z, "0.0")} cm (o do MRd = {N(eu.MRd / 100, "0.0")} kN·m, passo 3). " +
                         "A altura do banzo é a mesma no vão todo; a tensão varia com Fc = Md/z.");
        cm.Hipoteses.Add($"Tirante: Fs = Md/z com a decalagem aℓ = {N(r.Al, "0.0")} cm (17.4.2.2 c: a envoltória de Md/z deslocada de aℓ); " +
                         (cm.Dentes.Count < 2 ? "no nó do apoio de ponta reta, Rst = (aℓ/d)·Vd (18.3.2.4, a força da verificação de ancoragem K8); " : "") +
                         (cm.Dentes.Count > 0 ? "na ponta com dente, o tirante começa no nó C do modelo do dente (linha da suspensão); " : "") +
                         "resistência As·fyd (barras retas até as pontas).");
        cm.Hipoteses.Add($"Alma: campo paralelo de bielas a θ = 45° (modelo I), σcw = Vd/(bw·0,9d·sen θ·cos θ), bw = {N(r.Bw, "0.#")} cm, d = {N(d, "0.0")} cm, " +
                         $"contra fcd2 = 0,60·αv2·fcd = {N(cm.Fcd2 * 10, "0.00")} MPa — σcw/fcd2 = Vd/VRd2 (VRd2 = {N(r.VRd2, "0.0")} kN, K5)" +
                         (torcao ? $"; com a torção, Vd/VRd2 + Td/TRd2 (TRd2 = {N(r.TRd2, "0.00")} kN·m, K14)." : "."));
        cm.Hipoteses.Add($"Estribos: Vsw = Vd − Vc (Vc = {N(r.Vc, "0.0")} kN: a parcela do concreto do modelo I, mecanismo complementar à treliça); o Asw/s " +
                         "necessário em cada seção é o do cálculo (cortante + torção + suspensão da aba, mínimo; com a capa, também a fase transitória) contra o " +
                         $"adotado: {cm.TextoEstribos}.");
        if (c.Capa > 0) cm.Hipoteses.Add($"2º estágio: fase final com a seção composta (capa/2º estágio de {N(c.Capa, "0.#")} cm; d com a capa), a do cálculo.");
        if (mNeg.Count > 0)
            cm.Hipoteses.Add(c.Capa > 0 ? "Momento negativo (ligação semirrígida): o tirante superior é a negativa da ligação na capa (D73) — a área proposta em cada ponta " +
                                          $"(K22, a conferir no detalhe do capeamento), d = {N(c.H + c.Capa - PassoNegativa.CobrimentoNaCapa(c), "0.0")} cm do fundo da " +
                                          "peça, compressão no fundo da peça; |Md−|/z decalado."
                                        : "Momento negativo (ligação semirrígida): tirante superior com as negativas da proposta (ou a superior existente), |Md−|/z decalado.");
        return cm;
    }

    // ------------------------------------------------------------------ protendida

    private static CampoTensoesModelo Protendida(ContextoCalculoViga c, ResultadoProtensao rp, ProtensaoModelo m)
    {
        var r = c.R; var ct = m.Contas; var S = rp.Secao; var C = m.SecaoFinal;
        double hTot = C?.H ?? S.H, fyd = c.Fyd, fywd = c.Fywd;
        var cm = Base(c, m.Nome, true, hTot);
        // D73 (A3.4): o cisalhamento da viga vale da face do recorte do dente para dentro (no dente, o modelo do dente)
        cm.X0 = Math.Max(cm.X0, m.XIniCortante); cm.X1 = Math.Min(cm.X1, m.XFimCortante);
        cm.Fcd = ct?.Fcd ?? c.Fcd; cm.Alfav2 = ct?.Alfav2 ?? c.Alfav2; cm.Fcd2 = 0.6 * cm.Alfav2 * cm.Fcd;
        cm.TextoEstribos = r.ZonaPonta > 0
            ? $"ø{N(r.EstBitola, "0.#")} c/{N(r.EspPonta, "0.#")} ({r.RamosPonta} ramos) nas pontas e c/{N(r.EspVao, "0.#")} ({r.RamosVao} ramos) no vão"
            : $"ø{N(r.EstBitola, "0.#")} c/{N(r.EspVao, "0.#")} ({r.RamosVao} ramos)";
        double asPas = rp.Passiva?.As ?? 0;
        // cordoalhas do tirante: as abaixo do CG da peça (as mesmas da taxa mínima, KP33)
        var noTirante = Enumerable.Range(0, rp.Grupos.Count).Select(g => rp.Grupos[g].Y < S.Yc).ToArray();
        for (int g = 0; g < rp.Grupos.Count; g++)
        {
            var gr = rp.Grupos[g];
            cm.Cordoalhas.Add(new CordoalhaCampo
            {
                Y = gr.Y, Ini = gr.Ini, Fim = gr.Fim, IsolE = gr.IsolE, IsolD = gr.IsolD, Lbpt = gr.Lbpt, Quantidade = gr.Quantidade, Bitola = gr.Bitola,
                PInfMeio = g < m.Grupos.Count ? m.Grupos[g].PInf[m.IMeio] : 0, NoTirante = noTirante[g],
            });
        }
        double apTir = rp.Grupos.Where((g, i) => noTirante[i]).Sum(g => g.Ap);
        cm.TextoTirante = $"cordoalhas abaixo do CG: Ap = {N(apTir)} cm²" + (asPas > 0 ? $" + passiva As = {N(asPas)} cm²" : "");
        int n = m.X.Length, ps = Math.Max(1, ct?.PassoFlexao ?? 1);
        // o estado último da seção (o mesmo que a estação usa no cálculo: a resolvida mais próxima); junto da ponta, sem cordoalha ancorada, o
        // estado pode não ter braço (MRd ≤ 0): vale o da resolvida mais próxima que tenha
        bool Valido(DetalheFlexao d) => d != null && d.Cc > 1e-9 && d.MRd > 1e-9;
        DetalheFlexao Det(int i)
        {
            if (ct == null || ct.Flexao.Count == 0) return null;
            int i0 = i / ps * ps, i1 = Math.Min(n - 1, i0 + ps);
            int k = i == i0 || i1 == i0 ? i0 : (double)(i - i0) / (i1 - i0) < 0.5 ? i0 : i1;
            if (ct.Flexao.TryGetValue(k, out var d) && Valido(d)) return d;
            return ct.Flexao.Where(kv => Valido(kv.Value)).OrderBy(kv => Math.Abs(kv.Key - i)).Select(kv => kv.Value).FirstOrDefault();
        }
        double Largura(double y) => y <= S.H ? S.Largura(Math.Min(y, S.H)) : C != null ? C.LarguraSegundoEstagio(y) : 0;
        double AreaZona(double htop, double xc)
        {
            double a = 0; int nf = 60; double dz = xc / nf;
            for (int f = 0; f < nf; f++) a += Largura(htop - (f + 0.5) * dz) * dz;
            return a;
        }
        double Pd(int i) => 0.9 * Enumerable.Range(0, Math.Min(m.Grupos.Count, noTirante.Length)).Where(g => noTirante[g]).Sum(g => m.Grupos[g].PInf[i]);
        int ia = Enumerable.Range(0, n).OrderBy(i => Math.Abs(m.X[i] - m.Xa)).First(), ib = Enumerable.Range(0, n).OrderBy(i => Math.Abs(m.X[i] - m.Xb)).First();
        var mPos = Enumerable.Range(0, n).Select(i => (X: m.X[i], V: Math.Max(0, m.MSd[i]))).ToList();
        var mNeg = Enumerable.Range(0, n).Select(i => (X: m.X[i], V: Math.Max(0, -m.MSdNeg[i]))).ToList();
        bool torcao = c.SecaoTorcao != null && r.TRd2 > 0;
        double alMax = 0;
        for (int i = 0; i < n; i++)
        {
            double x = m.X[i];
            if (x < cm.X0 - 1e-6 || x > cm.X1 + 1e-6) continue;
            var det = Det(i);
            double dSh = m.AlturaUtil[i], vd = m.VSd[i];
            double htop = det?.Htop ?? hTot;
            double z = det != null && det.Cc > 1e-9 ? det.MRd / det.Cc : 0.9 * dSh;
            double tc = det != null && det.Cc > 1e-9 ? det.Mc / det.Cc : 0.1 * htop;
            var e = new EstacaoCampo { X = x, Md = m.MSd[i], Vd = vd, Z = z, AlturaBanzo = Math.Min(det?.X ?? 0.2 * htop, htop), ZTirante = htop - tc - z, Bw = m.Bw[i], D = dSh };
            e.ZBanzo = e.ZTirante + z;
            // a protensão como ação: 0,9·P∞ no tirante (com a transferência); o tirante nunca perde a protensão — onde Md/z < Pd a linha de pressões desce
            e.Pd = Pd(i);
            double mp = Math.Max(0, m.MSd[i]) * 100;
            e.FsSemDecalagem = Math.Max(mp / z, e.Pd);
            e.Fc = e.FsSemDecalagem; e.ZEfetivo = e.Fc > 1e-9 ? mp / e.Fc : z;
            e.ZBanzo = e.ZTirante + e.ZEfetivo;
            e.FcR = m.MRd[i] * 100 / z; e.UsoBanzo = e.FcR > 0 ? e.Fc / e.FcR : 9;
            double aZ = AreaZona(htop, e.AlturaBanzo);
            e.SigmaC = aZ > 0 ? e.Fc / aZ : 0; e.LimiteC = aZ > 0 ? e.FcR / aZ : 0;
            // tirante: Md/z decalado (aℓ da seção, a mesma conta da ancoragem) contra MRd/z (tensões de cada cordoalha limitadas pela ancoragem)
            double al = Cisalhamento.Decalagem(vd, m.Vc[i], dSh);
            alMax = Math.Max(alMax, al);
            e.Al = al;
            e.Fs = Math.Max(Decalado(mPos, x, al) * 100 / z, e.Pd);
            e.FsR = e.FcR;
            var ext = i == ia ? c.ExtremidadeE : i == ib ? c.ExtremidadeD : null;
            if (ext != null && !ext.TemDente)
            {
                // nó do apoio (18.3.2.4 b, KP31): Rst = (aℓ/d)·Vd contra as cordoalhas aderentes (Fp) + a passiva
                var anc = i == ia ? m.AncoragemE : m.AncoragemD;
                e.Fs = anc.Rst; e.FsR = anc.Fp + asPas * fyd; e.NoApoio = true;
            }
            e.UsoTirante = e.FsR > 0 ? e.Fs / e.FsR : 9;
            // bielas: σcw/fcd2 = VSd/VRd2 (KP26)
            double zv = 0.9 * dSh;
            e.SigmaCw = vd / (m.Bw[i] * zv * Math.Sin(Theta) * Math.Cos(Theta)); e.LimiteCw = cm.Fcd2;
            e.Td = c.TdEm(x) / 100;
            e.UsoBiela = torcao ? TorcaoViga.InteracaoBielas(vd, m.VRd2[i], c.TdEm(x), r.TRd2 * 100) : e.SigmaCw / e.LimiteCw;
            e.Vc = m.Vc[i]; e.Vsw = Cisalhamento.AswPorCortante(vd, m.Vc[i], dSh, fywd) * 0.9 * dSh * fywd;
            // estribos: a MESMA conta da KP27 (D73: máx(mínimo; cortante + torção) + suspensão; Vc com M0 e o MSd,máx do semitramo)
            var (aswV, aswMin) = ResultadoProtensao.AswParcelasDe(m, x);
            Estribos(c, e, vd, (nr, s) =>
            {
                var q = PassoCisalhamento.EstribosComProtensaoEm(c, aswV, aswMin, x, nr, r.EstBitola, s);
                return (q.Tem, q.Cabe ? q.Nec : double.PositiveInfinity, 0, 0);
            });
            // só com as verificações do negativo (D73, complemento f: o trecho de apoio, da ponta ao eixo, não conta)
            if (m.MSdNeg[i] < -1e-9 && m.MRdNeg != null)
            {
                e.MdNeg = m.MSdNeg[i];
                if (m.DNegativaCapa > 0)
                {
                    // D73 (item 7): com capa, a negativa da ligação na capa — a área proposta pela KP24 (a maior As,nec− dos x), d do fundo da
                    // peça; uso = As,nec(x)/As proposta; z ≈ 0,9·d só para desenhar a força
                    double asProp = m.AsNecNeg.Where(a => !double.IsNaN(a) && !double.IsInfinity(a)).DefaultIfEmpty(0).Max(), zn = 0.9 * m.DNegativaCapa;
                    e.ZTiranteSup = m.DNegativaCapa;
                    e.FsSup = Decalado(mNeg, x, al) * 100 / zn;
                    e.FsSupR = asProp * fyd;
                    e.UsoTiranteSup = asProp > 0 && !double.IsInfinity(m.AsNecNeg[i]) ? m.AsNecNeg[i] / asProp : 9;
                }
                else
                {
                    // sem capa: tirante superior |MSd−| contra MRd− (KP23), com z ≈ 0,9·d− (só para desenhar a força)
                    double dn = S.H - (rp.Passiva?.CsSup ?? 4), zn = 0.9 * dn;
                    e.ZTiranteSup = dn;
                    e.FsSup = Decalado(mNeg, x, al) * 100 / zn;
                    e.FsSupR = m.MRdNeg != null ? m.MRdNeg[i] * 100 / zn : double.NaN;
                    e.UsoTiranteSup = double.IsNaN(e.FsSupR) ? double.NaN : e.FsSupR > 0 ? -m.MSdNeg[i] * 100 / zn / e.FsSupR : 9;
                }
            }
            cm.Estacoes.Add(e);
        }
        cm.Al = alMax;
        // pontas: transferência e espalhamento da protensão (região D) e a fretagem do cálculo
        foreach (bool esq in new[] { true, false })
        {
            var ext = esq ? c.ExtremidadeE : c.ExtremidadeD;
            var gt = rp.Grupos.Where((g, i) => noTirante[i]).ToList();
            if (gt.Count == 0) continue;
            cm.PontasProtensao.Add(new PontaProtensaoCampo
            {
                Esquerda = esq, Lbpt = gt.Max(g => g.Lbpt),
                XFimTransferencia = esq ? gt.Max(g => g.FimTransfE) : gt.Min(g => g.FimTransfD),
                ForcaFretagem = rp.ForcaFretagem, AsFretagem = rp.AsFretagem, ZonaFretagem = rp.ZonaFretagem,
            });
        }
        Leques(c, cm, m.VSd[ia], m.VSd[ib]);
        int iMax = Enumerable.Range(0, n).OrderByDescending(i => m.MSd[i]).First();
        var extras = new List<(double, string)> { (m.X[iMax], "MSd máximo") };
        foreach (var p in cm.PontasProtensao) extras.Add((p.XFimTransferencia, "fim da transferência (ℓbpt)"));
        Conferencia(c, cm, m.AlturaUtil[m.IMeio], extras);
        cm.Hipoteses.Add("A protensão entra como ação: 0,9·P∞ das cordoalhas abaixo do CG no tirante (γp = 0,9 do ELU, como o cálculo; com a rampa da transferência " +
                         "ao longo de ℓbpt). Onde a protensão sozinha passa de Md/z, a compressão do concreto é Fc = Pd e a resultante dela desce (linha de pressões: " +
                         "braço Md/Pd < z) — é ali que a protensão se espalha (bielas de espalhamento, região D da ponta).");
        cm.Hipoteses.Add("Banzo comprimido e tirante: o estado último de cada seção (o do MRd, passo P7): z = MRd/Cc, a zona comprimida x e a tensão de cada cordoalha " +
                         "limitada pela ancoragem (9.4.5) — a resistência do tirante MRd/z cresce da ponta. Tirante com Md/z decalado de aℓ = d·Vd/(2·(Vd − Vc)) " +
                         "(17.4.2.2 c); no nó do apoio, Rst = (aℓ/d)·Vd contra Fp + As·fyd (18.3.2.4 b, KP31).");
        cm.Hipoteses.Add($"Alma: bielas a θ = 45° (modelo I), σcw = VSd/(bw·0,9d·sen θ·cos θ) contra fcd2 = 0,60·αv2·fcd = {N(cm.Fcd2 * 10, "0.00")} MPa — " +
                         "σcw/fcd2 = VSd/VRd2 (KP26). Estribos: Vsw = VSd − Vc (Vc com M0 e o MSd,máx do semitramo, 17.4.2.2 b); Asw/s = máx(mínimo; cortante + " +
                         $"torção) + suspensão, a mesma conta da KP27, contra o adotado: {cm.TextoEstribos}. Alma só da face do recorte do dente para dentro (D73).");
        if (C != null && C.H > S.H + 1e-9) cm.Hipoteses.Add($"2º estágio: fase final com a seção composta (altura {N(C.H, "0.#")} cm), a do ELU do cálculo.");
        if (m.MRdNeg != null && mNeg.Any(q => q.V > 1e-9))
            cm.Hipoteses.Add(m.DNegativaCapa > 0
                ? "Momento negativo (semirrígido): o tirante superior é a negativa da ligação na capa (D73), a área proposta pela KP24 (a conferir no detalhe do " +
                  $"capeamento), d = {N(m.DNegativaCapa, "0.0")} cm do fundo da peça; uso = As,nec(x)/As proposta; o braço 0,9·d é só para desenhar a força."
                : "Momento negativo (semirrígido): tirante superior com |MSd−| e o MRd− do cálculo (KP23); o braço 0,9·d− é só para desenhar a força.");
        return cm;
    }
}

/// <summary>O modelo de bielas e tirantes de um dente Gerber guardado pelo passo 7 (fase final) para o campo de tensões (D74).</summary>
internal sealed class BielasDenteCalculado
{
    public bool Esquerda;
    public string Nome = "", Fase = "";
    public BielasTirantesDente.Resultado R;
    public double AsTirante, AsSuspensao, AlturaDente, CompDente, AlturaViga, Fyd, Fywd, XSuspIni, XSuspFim, CompApoio;
}
