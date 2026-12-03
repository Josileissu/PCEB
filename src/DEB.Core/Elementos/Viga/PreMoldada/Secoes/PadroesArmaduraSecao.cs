using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Calculo;
using DEB.Core.Configuracao;
using DEB.Core.Geometria.Secao;
using DEB.Core.Pecas;

namespace DEB.Core.Elementos.Viga.PreMoldada.Secoes;

/// <summary>
/// Peça de armadura no plano da seção (D57): estribo fechado, estribo aberto em "C", estribo em U, grampo, perna única com ganchos,
/// barra de parede com gancho, barra do fundo com pernas. O eixo (cm, coordenadas da seção) é o que o desenho, o 3D e o comprimento usam.
/// </summary>
public sealed class PecaSecao
{
    /// <summary>Identificador estável no padrão ("estribo_alma", "estribo_I", "estribo_U"…): peças iguais repetidas têm o mesmo id.</summary>
    public string Id { get; set; } = "";
    /// <summary>Nome para a legenda e a prancha ("ESTRIBO DA ALMA", "PAR DE ESTRIBOS ABERTOS (C)"…).</summary>
    public string Nome { get; set; } = "";
    public List<(double Y, double Z)> Eixo { get; set; } = new List<(double, double)>();
    /// <summary>
    /// Linha da peça pela face do lado do concreto (a cobrimento da face; pedido do engenheiro, 27/11/2026): é o que o desenho 2D da seção
    /// mostra. O 3D e o comprimento usam o <see cref="Eixo"/>.
    /// </summary>
    public List<(double Y, double Z)> Face { get; set; } = new List<(double, double)>();
    public bool Fechada { get; set; }
    /// <summary>Ganchos de 135° nas pontas (estribo fechado, grampo, perna única).</summary>
    public bool Ganchos { get; set; }
    public double Bitola { get; set; }
    public string Aco { get; set; } = "CA-50";
    /// <summary>Quantas peças iguais a esta há na seção (o par de "C" conta 2 na relação; aqui cada C é uma peça com o mesmo id).</summary>
    public int Ramos { get; set; } = 2;
    /// <summary>Comprimento (cm) pelas regras do núcleo (<see cref="ComprimentoPorEixo"/>).</summary>
    public double Comprimento { get; set; }
}

/// <summary>Barra longitudinal na seção, com a função que ela tem no padrão.</summary>
public sealed class BarraPadrao
{
    public BarraPadrao(double y, double z, double bitola, string funcao) { Y = y; Z = z; Bitola = bitola; Funcao = funcao; }
    public double Y { get; }
    public double Z { get; }
    public double Bitola { get; }
    /// <summary>Inferior, Superior, Pele, Mesa, Aba, Parede.</summary>
    public string Funcao { get; }
}

/// <summary>Opções do padrão (cm, mm): cobrimentos, bitolas e quantidades — as da proposta do cálculo ou as do template.</summary>
public sealed class OpcoesPadraoSecao
{
    public double CobFundo { get; set; } = 2.5;
    public double CobTopo { get; set; } = 2.5;
    public double CobLateral { get; set; } = 2.5;
    public double PhiEstribo { get; set; } = 6.3;
    public string AcoEstribo { get; set; } = "CA-50";
    public double PhiInferior { get; set; } = 12.5;
    public int NInferior { get; set; } = 2;
    /// <summary>Barras da 2ª camada de baixo (0 = uma camada).</summary>
    public int NInferior2 { get; set; }
    public double PhiSuperior { get; set; } = 10;
    public int NSuperior { get; set; } = 2;
    public double PhiPele { get; set; } = 8;
    /// <summary>Barras de pele por face; negativo = pela NBR 6118 17.3.5.2.3 (h &gt; 60 cm: espaçamento ≤ 20 cm).</summary>
    public int NPele { get; set; } = -1;
    /// <summary>Longitudinais construtivas das mesas, abas e paredes.</summary>
    public double PhiMesa { get; set; } = 8;
    /// <summary>Cordoalhas a colocar na grade (0 = sem).</summary>
    public int NCordoalhas { get; set; }
    public double PhiCordoalha { get; set; } = 12.7;
    /// <summary>Quanto cada perna do par de "C" passa do eixo de simetria (traspasse no meio da mesa).</summary>
    public double TraspasseC { get; set; } = 5;
    /// <summary>
    /// Calha U (padrão do escritório, desenho do engenheiro): perna do gancho do U de contorno no topo da parede alta e da baixa (9 e 6 cm),
    /// perna do gancho das barras das paredes (6), a descida delas dentro do fundo (6) e a dobra para dentro (5), as pernas da barra do fundo (5).
    /// </summary>
    public double GanchoUAlta { get; set; } = 9;
    public double GanchoUBaixa { get; set; } = 6;
    public double GanchoParede { get; set; } = 6;
    public double PernaParedeU { get; set; } = 6;
    public double DobraParedeU { get; set; } = 5;
    public double PernaFundoU { get; set; } = 5;
    /// <summary>
    /// Cordoalhas já posicionadas pelo template (grade de 5 cm da tabela "Cordoalhas"): Y = distância ao eixo vertical da seção, Z = altura
    /// do centro, φ (mm). O padrão I põe as barras do fundo do talão entre as da 1ª fiada (desenho do engenheiro, 27/11/2026).
    /// </summary>
    public List<(double Y, double Z, double Phi)> CordoalhasDadas { get; set; } = new List<(double, double, double)>();
    public ConfiguracaoArmadura Cfg { get; set; }
    /// <summary>
    /// Altura da capa do 2º estágio (cm; 0 = sem): a armadura transversal que chega ao topo da peça sobe até o topo da capa menos o
    /// cobrimento (D63, item 12, estendido às seções poligonais no ajuste de 01/12/2026). As longitudinais ficam onde estão.
    /// </summary>
    public double Capa { get; set; }
    /// <summary>
    /// Estribo da nervura estreita do 2º estágio (D70, item 4 de 03/12/2026; null = sem): face externa (y das faces, nas coordenadas do
    /// contorno; z do fundo e do topo, acima do fundo da peça), bitola (mm) e aço. Com ele as peças do padrão não sobem (<see cref="Capa"/> = 0)
    /// e o padrão ganha a peça fechada "nervura" (<see cref="PadroesArmaduraSecao.IdNervura"/>).
    /// </summary>
    public (double Y0, double Y1, double Z0, double Z1, double Phi, string Aco)? Nervura { get; set; }

    /// <summary>
    /// Opções pelos valores do template (os da proposta do cálculo): cobrimentos, estribo, longitudinais (inferior em 1 ou 2 camadas,
    /// superior, pele) e cordoalhas (quantidade e bitola da tabela; <paramref name="comCordoalhas"/> = pôr na grade do padrão).
    /// </summary>
    public static OpcoesPadraoSecao DoTemplate(Motor.ValoresTemplate v, bool comCordoalhas = false, ConfiguracaoArmadura cfg = null)
    {
        var o = new OpcoesPadraoSecao
        {
            CobFundo = v.Numero("CobFundo"), CobTopo = v.Numero("CobTopo"), CobLateral = v.Numero("CobLateral"),
            NInferior = 0, PhiEstribo = v.Numero("EstBitola") > 0 ? v.Numero("EstBitola") : 6.3, AcoEstribo = string.IsNullOrWhiteSpace(v["EstAco"]) ? "CA-50" : v["EstAco"], Cfg = cfg,
            // D70: com a nervura estreita, as peças fecham no topo do polígono e a nervura leva o estribo dela
            Capa = TemplateVigaPreMoldada.CapaDosEstribos(v),
        };
        if (TemplateVigaPreMoldada.EstriboNervura(v) is { } en && TemplateVigaPreMoldada.SecaoPoligonalEm(v) is { } sp)
            o.Nervura = (sp.YMin + en.X0, sp.YMin + en.X0 + en.Largura, en.Y0, en.Y1, en.Bitola, string.IsNullOrWhiteSpace(en.Aco) ? "CA-50" : en.Aco);
        foreach (var l in v.Tabela("Longitudinais"))
        {
            string f = Motor.ValoresTemplate.Celula(l, 0);
            int q = (int)Math.Round(Motor.ValoresTemplate.NumeroCelula(l, 1, 0)), camada = (int)Math.Round(Motor.ValoresTemplate.NumeroCelula(l, 3, 1));
            double phi = Motor.ValoresTemplate.NumeroCelula(l, 2, 10);
            if (f.Equals(TemplateVigaPreMoldada.FInferior, StringComparison.OrdinalIgnoreCase)) { if (camada == 2) o.NInferior2 += q; else { o.NInferior += q; o.PhiInferior = phi; } }
            else if (f.Equals(TemplateVigaPreMoldada.FSuperior, StringComparison.OrdinalIgnoreCase)) { o.NSuperior = q; o.PhiSuperior = phi; }
            else if (f.Equals(TemplateVigaPreMoldada.FPele, StringComparison.OrdinalIgnoreCase)) { o.NPele = q; o.PhiPele = phi; }
        }
        // as cordoalhas da tabela, na grade do template (X = distância ao eixo, Y = altura): referência das barras do fundo da I
        if (!comCordoalhas && v.SimNao("Protendida"))
            foreach (var g in TemplateVigaPreMoldada.LerCordoalhas(v, new List<string>()))
                foreach (var q in g.Cordoalhas) o.CordoalhasDadas.Add((q.X, q.Y, g.Bitola));
        // sem inferior na lista (protendida só com cordoalhas): nenhuma inferior; os cantos do estribo ficam com as construtivas do padrão
        if (comCordoalhas && v.SimNao("Protendida"))
        {
            var cs = v.Tabela("Cordoalhas");
            o.NCordoalhas = cs.Sum(l => (int)Math.Round(Motor.ValoresTemplate.NumeroCelula(l, 1, 0)));
            if (cs.Count > 0) o.PhiCordoalha = Motor.ValoresTemplate.NumeroCelula(cs[0], 2, 12.7);
        }
        return o;
    }
}

/// <summary>Resultado do padrão numa seção: peças, barras, cordoalhas e avisos.</summary>
public sealed class ArranjoSecaoViga
{
    public FamiliaSecaoViga Familia { get; set; }
    /// <summary>Nome do padrão aplicado ("T: estribo da alma + estribo da mesa"…).</summary>
    public string Padrao { get; set; } = "";
    /// <summary>A família tem padrão (false = retangular equivalente da alma, com aviso).</summary>
    public bool TemPadrao { get; set; } = true;
    public List<PecaSecao> Pecas { get; } = new List<PecaSecao>();
    public List<BarraPadrao> Barras { get; } = new List<BarraPadrao>();
    /// <summary>Cordoalhas (centro) na grade de 5 cm, dentro do contorno deslocado.</summary>
    public List<(double Y, double Z)> Cordoalhas { get; } = new List<(double, double)>();
    public List<string> Avisos { get; } = new List<string>();
}

/// <summary>
/// Padrões de armadura por família de seção (D57, padrão do escritório): cada família gera as peças a partir do contorno deslocado
/// (cobrimento + estribo). T: estribo na alma e na mesa. T invertido, L e com aba: estribo na alma e na aba (D31). I: par de estribos
/// abertos espelhados (ramo reto numa face da alma, mesas pela borda oposta), longitudinais das mesas (sem grampos: correção do
/// engenheiro, 27/11/2026), pele na alma e cordoalhas na grade do talão. Calha U: barra vertical com gancho em cada parede, barra do fundo com pernas e o estribo em U de contorno inteiro.
/// Terça T: no vão, perna única com ganchos na alma; nas pontas cheias, estribo fechado. Retangular e trapezoidal: estribo fechado pelas
/// faces. Poligonal sem padrão: retangular equivalente da alma + aviso.
/// </summary>
public static class PadroesArmaduraSecao
{
    private static string N(double x) => Fmt.Virgula(x, "0.#");

    /// <summary>Id da peça do estribo da nervura estreita do 2º estágio (D70).</summary>
    public const string IdNervura = "nervura";

    public static ArranjoSecaoViga Montar(SecaoViga s, OpcoesPadraoSecao o = null)
    {
        o ??= new OpcoesPadraoSecao();
        var cfg = o.Cfg ?? new ConfiguracaoArmadura();
        var r = new ArranjoSecaoViga { Familia = s.Familia };
        var c = s.Contorno.Contorno;
        double t = o.PhiEstribo / 10;
        // eixo do estribo: cobrimento + φt/2 na normal de cada face; centro das barras: + φt + φ/2
        Func<(double Y, double Z), double> eixo = DeslocamentoPoligono.PorFace(o.CobFundo + t / 2, o.CobTopo + t / 2, o.CobLateral + t / 2);
        List<(double Y, double Z)> Eixo(IReadOnlyList<(double Y, double Z)> regiao) => DeslocamentoPoligono.ParaDentro(regiao, eixo);
        List<(double Y, double Z)> Barras(IReadOnlyList<(double Y, double Z)> regiao, double phi) =>
            DeslocamentoPoligono.ParaDentro(regiao, DeslocamentoPoligono.PorFace(o.CobFundo + t + phi / 20, o.CobTopo + t + phi / 20, o.CobLateral + t + phi / 20));
        // 2º estágio (D63, item 12): as peças que chegam ao topo da peça (o eixo a cobrimento + φt/2 do topo) sobem a altura da capa; o
        // contorno com o topo levantado dá o lado do concreto da linha pela face
        double capa = Math.Max(0, o.Capa), zSobe = s.H - o.CobTopo - t / 2 - 0.05;
        var cCapa = capa > 0 ? c.Select(q => q.Z >= s.H - 1e-6 ? (q.Y, q.Z + capa) : q).ToList() : c.ToList();

        PecaSecao Peca(string id, string nome, List<(double Y, double Z)> e, bool fechada, bool ganchos, double phi, int ramos, bool subir = true)
        {
            if (capa > 0 && subir) e = e.Select(q => q.Z >= zSobe ? (q.Y, q.Z + capa) : q).ToList();
            // sem trechos nulos (gancho de comprimento zero numa parede fina, pontos repetidos)
            e = e.Where((q, i) => i == 0 || Math.Abs(q.Y - e[i - 1].Y) > 0.05 || Math.Abs(q.Z - e[i - 1].Z) > 0.05).ToList();
            var p = new PecaSecao { Id = id, Nome = nome, Eixo = e, Fechada = fechada, Ganchos = ganchos, Bitola = phi, Aco = o.AcoEstribo, Ramos = ramos };
            p.Face = DeslocamentoPoligono.FaceDaBarra(e, fechada, phi / 20, cCapa, Math.Max(o.CobFundo, Math.Max(o.CobTopo, o.CobLateral)));
            try { p.Comprimento = ComprimentoPorEixo.Calcular(e.Select(q => (q.Y, q.Z, 0.0)).ToList(), fechada, phi, o.AcoEstribo, true, ganchos, cfg); }
            catch (ArgumentException) { p.Comprimento = DeslocamentoPoligono.Comprimento(e, fechada); }
            catch (ArithmeticException) { p.Comprimento = DeslocamentoPoligono.Comprimento(e, fechada); }
            r.Pecas.Add(p);
            return p;
        }
        bool Estribo(string id, string nome, IReadOnlyList<(double Y, double Z)> regiao)
        {
            var e = Eixo(regiao);
            if (!DeslocamentoPoligono.Valido(regiao, e)) { r.Avisos.Add($"{nome}: a região é estreita demais para o cobrimento e o estribo — sem esta peça."); return false; }
            Peca(id, nome, e, true, true, o.PhiEstribo, 2);
            return true;
        }
        void Fila(IReadOnlyList<(double Y, double Z)> a, IReadOnlyList<(double Y, double Z)> b, int n, double phi, string funcao, bool pontas = true)
        {
            // n barras de a até b (a e b = os cantos); sem as pontas: só as do meio
            var (ya, za) = a[0]; var (yb, zb) = b[0];
            if (n <= 0) return;
            if (pontas && n == 1) { r.Barras.Add(new BarraPadrao((ya + yb) / 2, (za + zb) / 2, phi, funcao)); return; }
            int k0 = pontas ? 0 : 1, k1 = pontas ? n - 1 : n, div = pontas ? n - 1 : n + 1;
            for (int k = k0; k <= k1; k++) r.Barras.Add(new BarraPadrao(ya + (yb - ya) * k / div, za + (zb - za) * k / div, phi, funcao));
        }
        // fila com n barras da lista e o mínimo do padrão (cantos do estribo, D31): as que passam da lista são construtivas ("Mesa"),
        // preenchidas de fora para dentro (as da lista nos cantos)
        void FilaMin((double Y, double Z) a, (double Y, double Z) b, int n, int nMin, double phi, string funcao)
        {
            int tot = Math.Max(n, nMin);
            if (tot <= 0) return;
            var ordem = new List<int>();
            for (int i = 0, j = tot - 1; i <= j; i++, j--) { ordem.Add(i); if (j != i) ordem.Add(j); }
            var lista = new HashSet<int>(ordem.Take(Math.Max(0, n)));
            for (int k = 0; k < tot; k++)
            {
                double s0 = tot == 1 ? 0.5 : (double)k / (tot - 1);
                bool daLista = lista.Contains(k);
                r.Barras.Add(new BarraPadrao(a.Y + (b.Y - a.Y) * s0, a.Z + (b.Z - a.Z) * s0, daLista ? phi : o.PhiMesa, daLista ? funcao : "Mesa"));
            }
        }
        (double Y, double Z) Canto(IReadOnlyList<(double Y, double Z)> pol, bool esquerda, bool cima) =>
            pol.OrderBy(q => (cima ? -q.Z : q.Z) + (esquerda ? q.Y : -q.Y) * 1e-3).First();
        int Pele(double hLivre) => o.NPele >= 0 ? o.NPele : s.H > 60 + 1e-9 ? Math.Max(1, (int)Math.Ceiling(hLivre / 20 - 1e-9) - 1) : 0;

        double yEixo = (s.YMin + s.YMax) / 2;
        switch (s.Familia)
        {
            case FamiliaSecaoViga.Retangular:
            case FamiliaSecaoViga.Trapezoidal:
            {
                r.Padrao = s.Familia == FamiliaSecaoViga.Retangular ? "retangular: estribo fechado" : "trapezoidal: estribo fechado pelas faces (cobrimento na normal, D31)";
                Estribo("estribo", "ESTRIBO", c);
                LongsDaRegiao(c);
                break;
            }
            case FamiliaSecaoViga.T:
            case FamiliaSecaoViga.TInvertido:
            case FamiliaSecaoViga.L:
            case FamiliaSecaoViga.ComAba:
            {
                var (alma, aba) = PartesComAba(s);
                if (alma == null) { SemPadrao("as partes da seção (alma e mesa/aba) não foram reconhecidas"); break; }
                bool mesaEmCima = s.Familia == FamiliaSecaoViga.T;
                r.Padrao = mesaEmCima ? "T: estribo na alma e estribo na mesa (D31)" : "estribo na alma e estribo na aba (D31)";
                var ra = DeslocamentoPoligono.RecortarFaixa(c, false, alma.Value.Y0, alma.Value.Y1);
                var rm = DeslocamentoPoligono.RecortarFaixa(c, true, aba.Value.Z0, aba.Value.Z1);
                Estribo("estribo", "ESTRIBO DA ALMA", ra);
                Estribo("estribo_mesa", mesaEmCima ? "ESTRIBO DA MESA" : "ESTRIBO DA ABA", rm);
                // inferiores no fundo da região mais larga embaixo; superiores no topo da alma; cantos da mesa/aba
                var bInf = Barras(mesaEmCima ? ra : (aba.Value.Z0 <= 1e-6 ? rm : ra), o.PhiInferior);
                var bSup = Barras(mesaEmCima ? rm : ra, o.PhiSuperior);
                LongsCantos(bInf, bSup);
                var bm = Barras(rm, o.PhiMesa);
                foreach (bool esq in new[] { true, false })
                    foreach (bool cima in new[] { true, false })
                    {
                        var q = Canto(bm, esq, cima);
                        if (r.Barras.All(b0 => Math.Abs(b0.Y - q.Y) > 1.5 || Math.Abs(b0.Z - q.Z) > 1.5)) r.Barras.Add(new BarraPadrao(q.Y, q.Z, o.PhiMesa, mesaEmCima ? "Mesa" : "Aba"));
                    }
                PeleNaRegiao(Barras(ra, o.PhiPele));
                break;
            }
            case FamiliaSecaoViga.I:
                PadraoI();
                break;
            case FamiliaSecaoViga.U:
                PadraoU();
                break;
            case FamiliaSecaoViga.TercaT:
                PadraoTerca();
                break;
            default:
                SemPadrao("seção poligonal sem padrão de estribo (D57: polígono genérico adiado até aparecer caso concreto)");
                break;
        }
        if (o.NCordoalhas > 0) Cordoalhas(s, o, r);
        // estribo da nervura estreita do 2º estágio (D70, item 4 de 03/12/2026): fechado, do fundo da peça ao topo do 2º estágio, na largura
        // limitada pela nervura e pela alma (TemplateVigaPreMoldada.EstriboNervura); o eixo a φ/2 da face externa
        if (o.Nervura is { } nv && nv.Y1 - nv.Y0 > nv.Phi / 10 + 0.1 && nv.Z1 - nv.Z0 > nv.Phi / 10 + 0.1)
        {
            double tn = nv.Phi / 20;
            var en = new List<(double Y, double Z)> { (nv.Y0 + tn, nv.Z0 + tn), (nv.Y1 - tn, nv.Z0 + tn), (nv.Y1 - tn, nv.Z1 - tn), (nv.Y0 + tn, nv.Z1 - tn) };
            var p = Peca(IdNervura, "ESTRIBO DA NERVURA", en, true, true, nv.Phi, 2, subir: false);
            p.Aco = nv.Aco;
            // a linha pela face (a cobrimento do concreto): o retângulo externo, como o estribo da nervura do template
            p.Face = new List<(double Y, double Z)> { (nv.Y0, nv.Z0), (nv.Y1, nv.Z0), (nv.Y1, nv.Z1), (nv.Y0, nv.Z1) };
        }
        return r;

        // ---------------- retangular equivalente (sem padrão) ----------------
        void SemPadrao(string motivo)
        {
            r.TemPadrao = false;
            double bw = s.LarguraAlma, y0 = s.CG.Y - bw / 2;
            r.Padrao = $"sem padrão: retangular equivalente da alma {N(bw)} × {N(s.H)}";
            r.Avisos.Add($"Seção {s.Descricao}: {motivo} — armadura pela retangular equivalente da alma ({N(bw)} × {N(s.H)}); conferir o detalhamento.");
            var ret = new List<(double Y, double Z)> { (y0, 0), (y0 + bw, 0), (y0 + bw, s.H), (y0, s.H) };
            Estribo("estribo", "ESTRIBO (RETANGULAR EQUIVALENTE)", ret);
            LongsDaRegiao(ret);
        }

        void LongsDaRegiao(IReadOnlyList<(double Y, double Z)> regiao) => LongsCantos(Barras(regiao, o.PhiInferior), Barras(regiao, o.PhiSuperior), regiao);

        void LongsCantos(List<(double Y, double Z)> bInf, List<(double Y, double Z)> bSup, IReadOnlyList<(double Y, double Z)> pele = null)
        {
            if (bInf.Count >= 3)
            {
                var ie = Canto(bInf, true, false); var id = Canto(bInf, false, false);
                FilaMin(ie, id, o.NInferior, 2, o.PhiInferior, "Inferior");
                if (o.NInferior2 > 0)
                {
                    double dz = o.PhiInferior / 10 + Math.Max(2, o.PhiInferior / 10);
                    Fila(new[] { (ie.Y, ie.Z + dz) }, new[] { (id.Y, id.Z + dz) }, Math.Max(2, o.NInferior2), o.PhiInferior, "Inferior");
                }
            }
            if (bSup.Count >= 3)
                FilaMin(Canto(bSup, true, true), Canto(bSup, false, true), o.NSuperior, 2, o.PhiSuperior, "Superior");
            if (pele != null) PeleNaRegiao(Barras(pele, o.PhiPele));
        }

        void PeleNaRegiao(List<(double Y, double Z)> bp)
        {
            if (bp.Count < 3) return;
            double zi = r.Barras.Where(b0 => b0.Funcao == "Inferior").Select(b0 => b0.Z).DefaultIfEmpty(bp.Min(q => q.Z)).Max();
            double zs = r.Barras.Where(b0 => b0.Funcao == "Superior").Select(b0 => b0.Z).DefaultIfEmpty(bp.Max(q => q.Z)).Min();
            int n = Pele(zs - zi);
            for (int k = 1; k <= n; k++)
            {
                double z = zi + (zs - zi) * k / (n + 1);
                var cs = new SecaoPoligonal { Contorno = bp.ToList() }.CortesHorizontais(z);
                if (cs.Count < 2) continue;
                r.Barras.Add(new BarraPadrao(cs[0], z, o.PhiPele, "Pele"));
                r.Barras.Add(new BarraPadrao(cs[cs.Count - 1], z, o.PhiPele, "Pele"));
            }
        }

        // ---------------- I: par de "C" espelhados, longitudinais das mesas (sem grampos), pele, cordoalhas no talão ----------------
        void PadraoI()
        {
            r.Padrao = "I: par de estribos espelhados (ramo reto numa face da alma, mesas até a borda oposta, chanfros nas mísulas), longitudinais nas mesas, pele na alma";
            var e = Eixo(c);
            if (!DeslocamentoPoligono.Valido(c, e)) { SemPadrao("a alma é estreita demais para o par de estribos"); return; }
            var pd = EstriboI(e, yEixo, true);
            var pe = pd == null ? null : EstriboI(e, yEixo, false);
            if (pd == null || pe == null) { SemPadrao("o contorno não tem as mesas e a alma de uma I"); return; }
            Peca("estribo_I", "PAR DE ESTRIBOS DA I", pd, false, false, o.PhiEstribo, 1);
            Peca("estribo_I", "PAR DE ESTRIBOS DA I", pe, false, false, o.PhiEstribo, 1);
            var bb = Barras(c, o.PhiMesa);
            var bSup = Barras(c, o.PhiSuperior); var bInf = Barras(c, o.PhiInferior);
            double zTopo = bSup.Max(q => q.Z), zFundo = bb.Min(q => q.Z);
            // mesa superior: cantos de cima e de baixo das pontas
            var cortTopo = new SecaoPoligonal { Contorno = bSup }.CortesHorizontais(zTopo - 1e-6);
            double hs = s.Parametro("hs", 10), hi = s.Parametro("hi", 10);
            double zTopoBaixo = s.H - hs + o.CobFundo + t + o.PhiMesa / 20;   // fiada de baixo da mesa superior, na altura da ponta
            double zFundoCima = hi - o.CobTopo - t - o.PhiMesa / 20;            // fiada de cima da mesa inferior
            var cTB = new SecaoPoligonal { Contorno = bb }.CortesHorizontais(Math.Min(zTopoBaixo, zTopo - 1));
            var cFC = new SecaoPoligonal { Contorno = bb }.CortesHorizontais(Math.Max(zFundoCima, zFundo + 1));
            if (cortTopo.Count >= 2)
            {
                // no mínimo 4 no topo pegando os cantos (D31)
                FilaMin((cortTopo[0], zTopo), (cortTopo[cortTopo.Count - 1], zTopo), o.NSuperior, 4, o.PhiSuperior, "Superior");
            }
            if (cTB.Count >= 2) { r.Barras.Add(new BarraPadrao(cTB[0], Math.Min(zTopoBaixo, zTopo - 1), o.PhiMesa, "Mesa")); r.Barras.Add(new BarraPadrao(cTB[cTB.Count - 1], Math.Min(zTopoBaixo, zTopo - 1), o.PhiMesa, "Mesa")); }
            double zInf = bInf.Min(q => q.Z);
            var cortFundo = new SecaoPoligonal { Contorno = bInf }.CortesHorizontais(zInf + 1e-6);
            // fundo do talão: com as cordoalhas do template, a camada inteira entre as da 1ª fiada (desenho do engenheiro, 27/11/2026); sem
            // elas, o mínimo de 4 pegando os cantos (D31)
            if (cortFundo.Count >= 2 && !FundoEntreCordoalhas())
                FilaMin((cortFundo[0], zInf), (cortFundo[cortFundo.Count - 1], zInf), o.NInferior, 4, o.PhiInferior, "Inferior");
            if (cFC.Count >= 2) { r.Barras.Add(new BarraPadrao(cFC[0], Math.Max(zFundoCima, zFundo + 1), o.PhiMesa, "Mesa")); r.Barras.Add(new BarraPadrao(cFC[cFC.Count - 1], Math.Max(zFundoCima, zFundo + 1), o.PhiMesa, "Mesa")); }
            // sem grampos nas mesas (correção do engenheiro, 27/11/2026: as N4/N5 com setas do desenho são longitudinais das mesas). Cada mesa
            // tem, além das pontas, uma barra junto a cada face da alma, no canto entre o ramo reto de um estribo e o chanfro do outro (o X)
            double dB = t / 2 + o.PhiMesa / 20;
            foreach (var (ramo, outro, sinal) in new[] { (pe, pd, 1.0), (pd, pe, -1.0) })
            {
                double y = ramo[3].Y + sinal * dB;   // ramo reto (o 4º vértice) + estribo/2 + φ/2, para dentro da alma
                (double Z, double Fator) NaReta((double Y, double Z) a, (double Y, double Z) b)
                {
                    double m = Math.Abs(b.Y - a.Y) < 1e-9 ? 0 : (b.Z - a.Z) / (b.Y - a.Y);
                    return (a.Z + m * (y - a.Y), Math.Sqrt(1 + m * m));
                }
                var (zs, fs) = NaReta(outro[0], outro[1]);                         // chanfro de cima do outro estribo
                var (zi, fi) = NaReta(outro[outro.Count - 2], outro[outro.Count - 1]);   // chanfro de baixo
                r.Barras.Add(new BarraPadrao(y, zs + dB * fs, o.PhiMesa, "Mesa"));
                r.Barras.Add(new BarraPadrao(y, zi - dB * fi, o.PhiMesa, "Mesa"));
            }
            // pele na alma, entre as mísulas
            double zA0 = hi + s.Parametro("mi"), zA1 = s.H - hs - s.Parametro("ms");
            var bp = Barras(c, o.PhiPele);
            int np = Pele(zA1 - zA0);
            for (int k = 1; k <= np; k++)
            {
                double z = zA0 + (zA1 - zA0) * k / (np + 1);
                var cs = new SecaoPoligonal { Contorno = bp }.CortesHorizontais(z);
                if (cs.Count < 2) continue;
                r.Barras.Add(new BarraPadrao(cs[0], z, o.PhiPele, "Pele")); r.Barras.Add(new BarraPadrao(cs[cs.Count - 1], z, o.PhiPele, "Pele"));
            }
        }

        // Barras do fundo do talão da I entre as cordoalhas da 1ª fiada (a mais baixa) do template, no passo da grade (5 cm): nos meios dos nós
        // dela, de face a face do talão (a quantidade sai da largura), cada uma com o espaço livre até as cordoalhas (2 cm e φ, NBR 9062 9.2.1).
        // As da lista ("Inferior") vão de fora para dentro; as outras são construtivas ("Mesa"). false = sem cordoalhas do template.
        bool FundoEntreCordoalhas()
        {
            if (o.CordoalhasDadas.Count == 0) return false;
            double passo = TemplateVigaPreMoldada.PassoGrade, z1 = o.CordoalhasDadas.Min(q => q.Z);
            double y1 = o.CordoalhasDadas.Where(q => Math.Abs(q.Z - z1) < 1e-6).Min(q => q.Y);
            double phiMax = Math.Max(o.PhiInferior, o.PhiMesa);
            var bm = Barras(c, phiMax);
            double zb = bm.Min(q => q.Z);
            var corte = new SecaoPoligonal { Contorno = bm }.CortesHorizontais(zb + 1e-6);
            if (corte.Count < 2) return false;
            double off = y1 + passo / 2, yLo = corte[0] - yEixo, yHi = corte[corte.Count - 1] - yEixo;
            double ZBarra(double phi) => s.Contorno.Contorno.Min(q => q.Z) + o.CobFundo + t + phi / 20;
            bool Livre(double y, double phi) => o.CordoalhasDadas.All(q =>
                Math.Sqrt((q.Y - y) * (q.Y - y) + (q.Z - ZBarra(phi)) * (q.Z - ZBarra(phi))) - q.Phi / 20 - phi / 20 >= Math.Max(2, Math.Max(q.Phi, phi) / 10) - 1e-9);
            var pos = new List<double>();
            for (double k = Math.Ceiling((yLo - off) / passo - 1e-9); off + k * passo <= yHi + 1e-9; k++)
            {
                double y = off + k * passo;
                if (Livre(y, phiMax)) pos.Add(y);
            }
            if (pos.Count == 0)
            {
                r.Avisos.Add($"Seção I: a 1ª fiada de cordoalhas (a {N(z1)} cm do fundo) não deixa o espaço livre para as barras do fundo do talão entre elas — o fundo fica com o mínimo de 4 barras; conferir.");
                return false;
            }
            // as da lista de fora para dentro (como a FilaMin)
            var ordem = new List<int>();
            for (int i = 0, j = pos.Count - 1; i <= j; i++, j--) { ordem.Add(i); if (j != i) ordem.Add(j); }
            var daLista = new HashSet<int>(ordem.Take(Math.Max(0, o.NInferior)));
            if (o.NInferior > pos.Count)
                r.Avisos.Add($"Seção I: {o.NInferior} barras inferiores na lista, mas o fundo do talão comporta {pos.Count} no passo de {N(passo)} cm entre as cordoalhas; conferir.");
            for (int k = 0; k < pos.Count; k++)
            {
                bool l = daLista.Contains(k);
                double phi = l ? o.PhiInferior : o.PhiMesa;
                r.Barras.Add(new BarraPadrao(yEixo + pos[k], ZBarra(phi), phi, l ? "Inferior" : "Mesa"));
            }
            return true;
        }

        // ---------------- calha U ----------------
        void PadraoU()
        {
            r.Padrao = "calha U: U de contorno pelas faces externas (N4), barra com ganchos na face interna de cada parede (N1, N2) e barra do fundo com pernas (N3)";
            double b = s.Parametro("b", s.B), hE = s.Parametro("hE", s.H), hD = s.Parametro("hD", s.H), hf = s.Parametro("hf", 10);
            double tT = s.Parametro("tTopo", 5), tB = s.Parametro("tBase", 8);
            double x0 = s.YMin;
            double cl = o.CobLateral + t / 2, cf = o.CobFundo + t / 2, ct = o.CobTopo + t / 2;
            if (tT < 2 * (o.CobLateral + t)) r.Avisos.Add($"Calha U: parede de {N(tT)} cm no topo — a barra da parede e o estribo em U ficam com menos que o cobrimento de um ao outro; conferir.");
            // gancho do topo: atravessa a parede (entre os cobrimentos) e desce pela outra face
            double g = Math.Max(0, tT - 2 * cl);
            bool esqAlta = hE >= hD;
            double legE = esqAlta ? o.GanchoUAlta : o.GanchoUBaixa, legD = esqAlta ? o.GanchoUBaixa : o.GanchoUAlta;
            // 2º estágio (D63, item 12): a parede que chega ao topo da seção (onde assenta a capa) leva o gancho para cima, a altura da capa
            double dE = capa > 0 && hE >= s.H - 1e-6 ? capa : 0, dD = capa > 0 && hD >= s.H - 1e-6 ? capa : 0;
            // N4: U de contorno pelas faces externas, com o gancho para dentro no topo de cada parede (horizontal e perna descendo)
            var u = new List<(double Y, double Z)>
            {
                (x0 + cl + g, hE + dE - ct - legE), (x0 + cl + g, hE + dE - ct), (x0 + cl, hE + dE - ct), (x0 + cl, cf), (x0 + b - cl, cf), (x0 + b - cl, hD + dD - ct),
                (x0 + b - cl - g, hD + dD - ct), (x0 + b - cl - g, hD + dD - ct - legD),
            };
            Peca("estribo_U", "ESTRIBO EM U (CONTORNO)", u, false, false, o.PhiEstribo, 2, subir: false);
            // N1/N2: face interna da parede (inclinada de tTopo a tBase); no topo o gancho atravessa a parede para fora e desce; embaixo a barra
            // desce mais 6 dentro do fundo e dobra 5 para dentro
            double Interna(double z, bool esq)
            {
                double w = tB + (tT - tB) * (z - hf) / Math.Max(1e-6, (esq ? hE : hD) - hf);
                return esq ? x0 + w - cl - t : x0 + b - w + cl + t;
            }
            double zc = hf - (o.CobTopo + t / 2);                  // nível do canto interno do fundo
            foreach (bool esq in new[] { true, false })
            {
                double hw = esq ? hE : hD, s1 = esq ? 1 : -1, dw = esq ? dE : dD;
                double zt = hw - ct - t;
                double yTop = Interna(zt, esq), yBot = Interna(hf, esq);
                double zb = Math.Max(cf + t, zc - o.PernaParedeU);
                // com a capa, o gancho sobe na vertical a partir do topo da parede (a face interna inclinada fica onde está)
                var p = new List<(double Y, double Z)> { (yTop - s1 * g, zt + dw - o.GanchoParede), (yTop - s1 * g, zt + dw), (yTop, zt + dw) };
                if (dw > 0) p.Add((yTop, zt));
                p.AddRange(new[] { (yBot, zc), (yBot, zb), (yBot + s1 * o.DobraParedeU, zb) });
                Peca(esq ? "parede_esq" : "parede_dir", esq ? "BARRA DA PAREDE ESQUERDA" : "BARRA DA PAREDE DIREITA", p, false, false, o.PhiEstribo, 1, subir: false);
                r.Barras.Add(new BarraPadrao(yTop - s1 * g / 2, zt + dw - t / 2 - o.PhiMesa / 20, o.PhiMesa, "Parede"));
            }
            // N3: camada de baixo do fundo, por dentro do U, de lado a lado, com pernas subindo nas pontas e a dobra para dentro
            double z3 = cf + t, y30 = x0 + cl + t, y31 = x0 + b - cl - t, pn = o.PernaFundoU;
            Peca("fundo", "BARRA DO FUNDO", new List<(double Y, double Z)> { (y30 + pn, z3 + pn), (y30, z3 + pn), (y30, z3), (y31, z3), (y31, z3 + pn), (y31 - pn, z3 + pn) }, false, false, o.PhiEstribo, 1, subir: false);
            // longitudinais nos cantos: os de baixo do U (inferiores) e os internos do fundo
            double zi = o.CobFundo + t + o.PhiInferior / 20;
            FilaMin((x0 + o.CobLateral + t + o.PhiInferior / 20, zi), (x0 + b - o.CobLateral - t - o.PhiInferior / 20, zi), o.NInferior, 2, o.PhiInferior, "Inferior");
            r.Barras.Add(new BarraPadrao(Interna(hf, true) + o.PhiMesa / 20 + t / 2, zc - t / 2 - o.PhiMesa / 20, o.PhiMesa, "Mesa"));
            r.Barras.Add(new BarraPadrao(Interna(hf, false) - o.PhiMesa / 20 - t / 2, zc - t / 2 - o.PhiMesa / 20, o.PhiMesa, "Mesa"));
        }

        // ---------------- terça T ----------------
        void PadraoTerca()
        {
            double ench = s.Parametro("enchimento");
            if (ench >= 0.5 - 1e-9)
            {
                // até o meio da transição: estribo fechado pelas faces da seção NESTE x — constante na ponta cheia e variável (VAR) na
                // transição (decisão do engenheiro, 27/11/2026)
                r.Padrao = ench >= 1 - 1e-9 ? "terça T, ponta cheia: estribo fechado pelas faces" : "terça T, transição: estribo fechado pelas faces (variável)";
                var env = DeslocamentoPoligono.Envoltoria(c);
                Estribo("estribo_ponta", "ESTRIBO DA PONTA", env);
                LongsDaRegiao(env);
                return;
            }
            r.Padrao = "terça T, vão: perna única com ganchos na alma (sem estribo fechado)";
            double yc = yEixo, zb = o.CobFundo + t / 2, zt = s.H - o.CobTopo - t / 2;
            Peca("perna", "PERNA ÚNICA COM GANCHOS", new List<(double, double)> { (yc, zb), (yc, zt) }, false, true, o.PhiEstribo, 1);
            // cordoalha (ou inferior) no pé da alma e fios na mesa
            if (o.NInferior > 0) r.Barras.Add(new BarraPadrao(yc, o.CobFundo + t + o.PhiInferior / 20, o.PhiInferior, "Inferior"));
            double hfp = s.Parametro("hfp", 3.5), bf = s.Parametro("bf", s.B);
            double zm = s.H - Math.Max(o.CobTopo + o.PhiMesa / 20, hfp / 2);
            r.Barras.Add(new BarraPadrao(s.YMin + bf / 2 - bf / 4, zm, o.PhiMesa, "Mesa"));
            r.Barras.Add(new BarraPadrao(s.YMin + bf / 2 + bf / 4, zm, o.PhiMesa, "Mesa"));
            double bwBase = s.Parametro("bwBase", 5);
            if (bwBase < 2 * (o.CobLateral + o.PhiInferior / 20))
                r.Avisos.Add($"Terça T: alma de {N(bwBase)} cm no pé — a barra do pé fica com {N(bwBase / 2 - o.PhiInferior / 20)} cm até a face (cobrimento {N(o.CobLateral)} cm); conferir.");
        }
    }

    /// <summary>Alma (faixa vertical) e mesa/aba (faixa horizontal) de T, T invertido, L e com aba: pelas faixas ou pelos parâmetros da aba.</summary>
    internal static ((double Y0, double Y1)? Alma, (double Z0, double Z1)? Aba) PartesComAba(SecaoViga s)
    {
        var f = s.Contorno.Faixas();
        if (f != null && f.Count == 2)
        {
            var (baixo, cima) = (f[0], f[1]);
            var (aba, alma) = baixo.Largura > cima.Largura ? (baixo, cima) : (cima, baixo);
            return ((alma.Y0, alma.Y1), (aba.Z0, aba.Z1));
        }
        if (s.Parametros.ContainsKey("abaAltura"))
        {
            double b = s.Parametro("bw"), base0 = s.Parametro("abaBase"), alt = s.Parametro("abaAltura");
            return ((0, b), (base0, base0 + alt));
        }
        return (null, null);
    }

    /// <summary>
    /// Uma das duas peças do estribo da I (D57, desenho do engenheiro): barra aberta com o ramo reto numa face da alma, de cima a baixo
    /// (atravessando as mesas), e as mesas pela borda OPOSTA. Sequência: começa no ramo reto na altura da mesa superior → chanfro subindo
    /// para fora (a reta da mísula do contorno deslocado, prolongada até o ramo reto) até a ponta da mesa oposta → lateral da mesa → horizontal
    /// do topo até o ramo reto → ramo reto descendo → horizontal do fundo até a ponta oposta → lateral da mesa inferior → chanfro voltando
    /// para dentro até o ramo reto. <paramref name="ramoDireito"/> = ramo reto na face direita (mesas pela esquerda); a outra é o espelho.
    /// As duas se cruzam em X nas mesas. null se o contorno não tem a forma de uma I.
    /// </summary>
    public static List<(double Y, double Z)> EstriboI(IReadOnlyList<(double Y, double Z)> e, double yc, bool ramoDireito)
    {
        double zTopo = e.Max(q => q.Z), zFundo = e.Min(q => q.Z), tol = 1e-6;
        Func<(double Y, double Z), bool> ladoRamo = ramoDireito ? (q => q.Y > yc + tol) : (q => q.Y < yc - tol);
        Func<(double Y, double Z), bool> ladoMesas = ramoDireito ? (q => q.Y < yc - tol) : (q => q.Y > yc + tol);
        var r0 = e.Where(ladoRamo).ToList(); var m0 = e.Where(ladoMesas).ToList();
        if (r0.Count < 3 || m0.Count < 3) return null;
        // face da alma do lado do ramo: o vértice mais perto do eixo
        double yRamo = ramoDireito ? r0.Min(q => q.Y) : r0.Max(q => q.Y);
        // do lado das mesas: ponta da mesa superior (embaixo), mísula de cima na alma, mísula de baixo na alma, ponta da mesa inferior (em cima)
        var intern = m0.Where(q => q.Z < zTopo - tol && q.Z > zFundo + tol).ToList();
        if (intern.Count < 2) return null;
        double yFaceM = ramoDireito ? intern.Max(q => q.Y) : intern.Min(q => q.Y);
        var naAlma = intern.Where(q => Math.Abs(q.Y - yFaceM) < 1e-6).ToList();
        var pontas = intern.Where(q => Math.Abs(q.Y - yFaceM) >= 1e-6).ToList();
        if (naAlma.Count < 1 || pontas.Count < 2) return null;
        var pS = pontas.OrderByDescending(q => q.Z).First();      // ponta da mesa superior, embaixo
        var pI = pontas.OrderBy(q => q.Z).First();                // ponta da mesa inferior, em cima
        var aS = naAlma.OrderByDescending(q => q.Z).First();      // fim da mísula de cima na alma
        var aI = naAlma.OrderBy(q => q.Z).First();                // fim da mísula de baixo na alma
        double yPontaS = pS.Y, yPontaI = pI.Y;
        // a reta da mísula prolongada até o ramo reto
        (double Y, double Z) Prolonga((double Y, double Z) a, (double Y, double Z) b)
        {
            double dy = b.Y - a.Y;
            if (Math.Abs(dy) < 1e-9) return (yRamo, b.Z);
            double t = (yRamo - a.Y) / dy;
            return (yRamo, a.Z + t * (b.Z - a.Z));
        }
        var cS = Prolonga(pS, aS); var cI = Prolonga(pI, aI);
        var l = new List<(double Y, double Z)>
        {
            cS, (yPontaS, pS.Z), (yPontaS, zTopo), (yRamo, zTopo), (yRamo, zFundo), (yPontaI, zFundo), (yPontaI, pI.Z), cI,
        };
        return l;
    }

    /// <summary>
    /// Meia volta do contorno (eixo do estribo) do lado esquerdo do eixo vertical <paramref name="yc"/>: do topo, pela esquerda, até o
    /// fundo, com as pernas de cima e de baixo passando do eixo <paramref name="traspasse"/> (a outra metade é o espelho). null se o
    /// contorno não corta o eixo exatamente em cima e embaixo.
    /// </summary>
    public static List<(double Y, double Z)> MeioContorno(IReadOnlyList<(double Y, double Z)> e, double yc, double traspasse)
    {
        int n = e.Count;
        var cortes = new List<(int I, double Z)>();
        for (int i = 0; i < n; i++)
        {
            var a = e[i]; var b = e[(i + 1) % n];
            if ((a.Y - yc) * (b.Y - yc) < 0) cortes.Add((i, a.Z + (yc - a.Y) / (b.Y - a.Y) * (b.Z - a.Z)));
        }
        if (cortes.Count != 2) return null;
        var topo = cortes.OrderByDescending(q => q.Z).First(); var fundo = cortes.OrderBy(q => q.Z).First();
        // anti-horário: o lado de cima vai da direita para a esquerda
        var l = new List<(double Y, double Z)> { (yc + traspasse, topo.Z) };
        for (int k = 1; k <= n; k++)
        {
            int i = (topo.I + k) % n;
            l.Add(e[i]);
            if (i == fundo.I) break;
        }
        l.Add((yc + traspasse, fundo.Z));
        return DeslocamentoPoligono.Limpar(l).Count == l.Count ? l : SemRepetidos(l);
    }

    private static List<(double Y, double Z)> SemRepetidos(List<(double Y, double Z)> l) =>
        l.Where((q, i) => i == 0 || Math.Abs(q.Y - l[i - 1].Y) > 1e-9 || Math.Abs(q.Z - l[i - 1].Z) > 1e-9).ToList();

    /// <summary>
    /// Cordoalhas na grade de 5 cm do escritório (1ª fiada a 5 cm do fundo, nós simétricos no eixo vertical, D55/VP-3) que cabem no contorno
    /// deslocado de cobrimento + estribo + φ/2, de baixo para cima e do meio para fora; avisa as que não couberem abaixo da meia altura.
    /// </summary>
    public static void Cordoalhas(SecaoViga s, OpcoesPadraoSecao o, ArranjoSecaoViga r)
    {
        double t = o.PhiEstribo / 10, rc = o.PhiCordoalha / 20, passo = TemplateVigaPreMoldada.PassoGrade;
        var dentro = DeslocamentoPoligono.ParaDentro(s.Contorno.Contorno, DeslocamentoPoligono.PorFace(o.CobFundo + t + rc, o.CobTopo + t + rc, o.CobLateral + t + rc));
        double yc = (s.YMin + s.YMax) / 2;
        int falta = o.NCordoalhas;
        // nó livre: dentro do contorno deslocado e com o espaço livre mínimo (2 cm e φ, NBR 9062 9.2.1) até as barras e as peças do padrão
        double folga = Math.Max(2, o.PhiCordoalha / 10);
        bool Livre(double y, double z)
        {
            if (!DeslocamentoPoligono.Dentro(dentro, y, z, 1e-6)) return false;
            foreach (var b in r.Barras) if (Math.Sqrt((b.Y - y) * (b.Y - y) + (b.Z - z) * (b.Z - z)) < rc + b.Bitola / 20 + folga - 1e-9) return false;
            foreach (var p in r.Pecas)
                if (DeslocamentoPoligono.DistanciaAoContorno(p.Fechada ? p.Eixo : p.Eixo.Concat(p.Eixo.AsEnumerable().Reverse().Skip(1).Take(Math.Max(0, p.Eixo.Count - 2))).ToList(), y, z) < rc + p.Bitola / 20 - 1e-6)
                    return false;
            return true;
        }
        for (int fiada = 1; falta > 0 && passo * fiada < s.H / 2 + 1e-6; fiada++)
        {
            double z = passo * fiada;
            // a maior quantidade (até o que falta) cuja grade simétrica da fiada fica toda livre: nós (i − (q − 1)/2)·5 cm, como o template
            int q = 0;
            for (int m = Math.Min(falta, 40); m >= 1 && q == 0; m--)
                if (Enumerable.Range(0, m).All(i => Livre(yc + (i - (m - 1) / 2.0) * passo, z))) q = m;
            if (q <= 0) continue;
            for (int i = 0; i < q; i++) r.Cordoalhas.Add((yc + (i - (q - 1) / 2.0) * passo, z));
            falta -= q;
        }
        if (falta > 0) r.Avisos.Add($"Cordoalhas: {falta} de {o.NCordoalhas} não cabem na grade de {N(passo)} cm abaixo da meia altura da seção — conferir o arranjo.");
    }
}
