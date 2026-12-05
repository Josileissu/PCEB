using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DEB.Core.Persistencia;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Tipo de uso do pilar: muda o limite do deslocamento do topo (D75, 2ª rodada, item 4).</summary>
public enum TipologiaPilar { Galpao, Edificio }

/// <summary>Caso de carga de uma linha da tabela de cargas.</summary>
public enum CasoCargaPilar { G, Q, VentoX, VentoY }

/// <summary>Travamento lateral numa direção, num nível: solto, preso ou por mola (kN/cm).</summary>
public enum TravamentoPilar { Livre, Fixo, Mola }

/// <summary>Ligação da base no topo do cálice/fundação.</summary>
public enum BasePilar { Engaste, Rotula, Mola }

/// <summary>
/// Nível do pilar (piso, viga, cobertura) com o travamento em cada direção. Cota a partir do pé do pilar (cm), como no desenho;
/// x é a direção da largura b e y a da altura h da seção.
/// </summary>
public sealed class NivelPilar
{
    public string Nome { get; set; } = "";
    public double Cota { get; set; }
    public TravamentoPilar TravX { get; set; } = TravamentoPilar.Livre;
    public TravamentoPilar TravY { get; set; } = TravamentoPilar.Livre;
    /// <summary>Rigidez da mola (kN/cm) em cada direção, quando o travamento é por mola.</summary>
    public double KX { get; set; }
    public double KY { get; set; }
    /// <summary>Ligação com a viga no nível (ver LigacoesPilarJanela): Nenhuma, Chumbador, Cantoneira ou BarraPassante; interface,
    /// área de aço (cm²) e fyk (MPa) digitados.</summary>
    public string Ligacao { get; set; } = "Nenhuma";
    public string LigInterface { get; set; } = "Rugosa";
    public double LigAs { get; set; }
    public double LigFyk { get; set; } = 500;
}

/// <summary>
/// Zona de estribos da janela (D75, etapa 3): o trecho é medido a partir de uma referência — o pé do pilar ("pe"), o topo ("topo",
/// medindo para baixo) ou um nível pelo nome (de/até podem ser negativos: abaixo do nível) — com a bitola, o espaçamento e o
/// suplementar contra a flambagem das longitudinais. Fora das zonas vale o trecho corrente (φt, s e o suplementar corrente).
/// </summary>
public sealed class ZonaEstriboJanela
{
    public string Nome { get; set; } = "";
    public string Ref { get; set; } = "pe";
    public double De { get; set; }
    public double Ate { get; set; }
    public double PhiT { get; set; } = 8;
    public double S { get; set; } = 10;
    public PreMoldado.TipoSuplementar Suplementar { get; set; }
}

/// <summary>
/// Carga característica num ponto do pilar (kN, cm): força vertical N (compressão +) com excentricidades ex, ey (o momento N·e de
/// uma viga apoiada no consolo) e forças horizontais Hx, Hy. No vento, as forças são as do sentido +; a janela gera também o sentido −.
/// </summary>
public sealed class CargaPilarJanela
{
    public double Cota { get; set; }
    public CasoCargaPilar Caso { get; set; }
    public double N { get; set; }
    public double Ex { get; set; }
    public double Ey { get; set; }
    public double Hx { get; set; }
    public double Hy { get; set; }
    public string Nome { get; set; } = "";
}

/// <summary>
/// Os dados de um pilar na janela de análise (D75): o mesmo conjunto que o CAD/Revit lê e que o projeto da janela grava.
/// Unidades internas: cm, kN, MPa. Seção retangular b (em x) × h (em y), armadura simétrica: nx barras em cada face paralela a x
/// (contando os cantos) e ny em cada face paralela a y.
/// </summary>
public sealed class DadosPilarJanela
{
    public string Id { get; set; } = "";
    public string Nome { get; set; } = "P1";
    public int Quantidade { get; set; } = 1;
    public TipologiaPilar Tipologia { get; set; } = TipologiaPilar.Galpao;
    // geometria
    public double B { get; set; } = 40;
    public double H { get; set; } = 40;
    /// <summary>Comprimento total da peça (cm), do pé ao topo.</summary>
    public double Comprimento { get; set; } = 1000;
    /// <summary>Embutimento no cálice (cm): a análise começa no topo do cálice.</summary>
    public double Embutimento { get; set; } = 80;
    public BasePilar Base { get; set; } = BasePilar.Engaste;
    /// <summary>Interface do pé do pilar com o cálice (a do template PP-1): chaves de cisalhamento, rugosa ou lisa.</summary>
    public string Interface { get; set; } = PreMoldado.TemplatePilarPreMoldado.Chaves;
    /// <summary>Mola de giro da base (kN·cm/rad), nas duas direções, quando a base é semirrígida.</summary>
    public double KBase { get; set; } = 1e7;
    // materiais
    public double Fck { get; set; } = 40;
    public double Fyk { get; set; } = 500;
    public double Cobrimento { get; set; } = 2.5;
    public double GamaC { get; set; } = 1.4;
    public double GamaS { get; set; } = 1.15;
    /// <summary>αE do módulo (8.2.8): 1,0 granito/gnaisse.</summary>
    public double AlfaE { get; set; } = 1.0;
    // armadura
    public double PhiL { get; set; } = 16;
    public int Nx { get; set; } = 3;
    public int Ny { get; set; } = 3;
    public double PhiT { get; set; } = 6.3;
    public double St { get; set; } = 15;
    /// <summary>Suplementar contra a flambagem no trecho corrente (NBR 6118 18.2.4).</summary>
    public PreMoldado.TipoSuplementar SupCorrente { get; set; }
    /// <summary>Zonas de estribos (base, topo, níveis…); o resto do pilar recebe o trecho corrente.</summary>
    public List<ZonaEstriboJanela> Zonas { get; } = new List<ZonaEstriboJanela>();
    /// <summary>Consolos (catálogo do ARMCONSOLOS); a carga de cada face vem das cargas no nível dele.</summary>
    public List<ConsoloJanela> Consolos { get; } = new List<ConsoloJanela>();
    // análise
    public double GamaG { get; set; } = 1.4;
    public double GamaQ { get; set; } = 1.4;
    public double Psi0Q { get; set; } = 0.7;
    public double Psi2Q { get; set; } = 0.4;
    public double Psi0V { get; set; } = 0.6;
    public double Psi1V { get; set; } = 0.3;
    /// <summary>Coeficiente de fluência φ (0 = sem fluência; a NBR exige para λ &gt; 90).</summary>
    public double Fi { get; set; } = 2.0;
    /// <summary>Imperfeição local θ1 (rad); 0 = pela norma, 1/(100√H) entre 1/300 e 1/200 com H em metros.</summary>
    public double Theta1 { get; set; }
    public bool UsarGamaF3 { get; set; }
    public bool PesoProprio { get; set; } = true;
    public double PesoEspecifico { get; set; } = 25;   // kN/m³

    // ---- fases transitórias (D75, 04/12/2026): valores de partida combinados no requisito (seção 12.1), editáveis ----
    /// <summary>fcj no saque (desforma) e na montagem (transporte, giro e montagem), MPa — os mesmos do template PP-1.</summary>
    public double FcjSaque { get; set; } = 30;
    public double FcjMontagem { get; set; } = 35;
    /// <summary>Face das alças (1 a 4, a de cima com o pilar deitado) e distância delas às pontas (% do comprimento, simétricas ao CG).</summary>
    public int AlcaFace { get; set; } = 2;
    public double AlcaPct { get; set; } = 20;
    /// <summary>Montagem por "Furo" (a FuroPct % do comprimento a partir do topo, atravessando as faces FuroDir), "Alça de topo" ou "Nenhuma".</summary>
    public string Montagem { get; set; } = "Furo";
    public double FuroPct { get; set; } = 30;
    public string FuroDir { get; set; } = "1-3";
    /// <summary>Coeficientes dinâmicos sobre o peso próprio (NBR 9062 5.3.2.2) e γf das fases (combinação de construção, NBR 8681).</summary>
    public double CoefDesforma { get; set; } = 1.3;
    public double CoefTransporte { get; set; } = 1.3;
    public double CoefGiro { get; set; } = 1.3;
    public double GamaFases { get; set; } = 1.3;
    /// <summary>Montagem sem as vigas: pressão de vento (kN/m²), coeficiente de arrasto e γ do vento na combinação de construção.</summary>
    public double VentoMontagemQ { get; set; } = 0.5;
    public double VentoMontagemCa { get; set; } = 2.0;
    public double GamaVentoMontagem { get; set; } = 1.2;
    // ---- ponte rolante (D75, 04/12/2026; ver PonteRolanteJanela) ----
    /// <summary>"Nenhuma", "Calculada" (NBR 8800 anexo B) ou "Fabricante" (reações digitadas).</summary>
    public string Ponte { get; set; } = PonteRolanteJanela.Nenhuma;
    /// <summary>Topo do trilho (cm a partir do pé), face da viga de rolamento (1 a 4) e distância do eixo do trilho ao eixo do pilar (cm).</summary>
    public double PonteCota { get; set; } = 700;
    public int PonteFace { get; set; } = 3;
    public double PonteExc { get; set; } = 45;
    /// <summary>Capacidade (carga içada), peso da ponte sem o carro e peso do carro com o gancho (kN).</summary>
    public double PonteCapacidade { get; set; } = 100;
    public double PontePeso { get; set; } = 60;
    public double PonteCarro { get; set; } = 15;
    /// <summary>Vão da ponte e aproximação mínima do gancho ao trilho (cm).</summary>
    public double PonteVao { get; set; } = 1800;
    public double PonteAprox { get; set; } = 80;
    /// <summary>Rodas por lado, distância entre elas e vão da viga de rolamento (distância entre pilares), cm.</summary>
    public int PonteRodas { get; set; } = 2;
    public double PonteDistRodas { get; set; } = 300;
    public double PonteVaoViga { get; set; } = 600;
    /// <summary>Impacto vertical (fração): 0,25 cabine ou controle remoto, 0,10 botoeira pendente.</summary>
    public double PonteImpacto { get; set; } = 0.25;
    /// <summary>O pilar recebe a frenagem longitudinal (sem contraventamento longitudinal).</summary>
    public bool PonteLongitudinal { get; set; } = true;
    /// <summary>Reações do fabricante no pilar (kN, características, sem impacto) e frenagens.</summary>
    public double PonteRMax { get; set; }
    public double PonteRMin { get; set; }
    public double PonteHT { get; set; }
    public double PonteHL { get; set; }
    /// <summary>ψ da ponte rolante (NBR 8800 Tab. 2: cargas móveis, pontes rolantes 1,0 / 0,8 / 0,5).</summary>
    public double Psi0P { get; set; } = 1.0;
    public double Psi1P { get; set; } = 0.8;
    public double Psi2P { get; set; } = 0.5;
    // ---- incêndio (D75, 04/12/2026; NBR 15200, ver IncendioPilarJanela) ----
    /// <summary>TRRF (min, NBR 14432); 0 = sem verificação em situação de incêndio.</summary>
    public double Trrf { get; set; }
    /// <summary>Faces expostas ao fogo ("1234" = todas; 1 = −x, 2 = −y, 3 = +x, 4 = +y).</summary>
    public string FacesFogo { get; set; } = "1234";
    /// <summary>γg e γq da combinação excepcional (NBR 6118 Tab. 11.1).</summary>
    public double GamaGFogo { get; set; } = 1.2;
    public double GamaQFogo { get; set; } = 1.0;
    // ---- emenda (D75, 04/12/2026; ver EmendaPilarJanela) ----
    /// <summary>Tipo da emenda: Nenhuma, Bainhas (barras grauteadas em bainhas) ou Chapas (chapas soldadas).</summary>
    public string Emenda { get; set; } = "Nenhuma";
    /// <summary>Cota da junta (cm, do pé).</summary>
    public double EmendaCota { get; set; } = 600;
    /// <summary>Barras que atravessam a junta: por face em x e em y (com os cantos), bitola (mm) e eixo à face (cm).</summary>
    public int EmendaNx { get; set; } = 2;
    public int EmendaNy { get; set; } = 2;
    public double EmendaPhi { get; set; } = 25;
    public double EmendaA { get; set; } = 6;
    /// <summary>Comprimento ancorado de cada barra (cm): dentro da bainha, ou da barra da chapa no concreto.</summary>
    public double EmendaAncoragem { get; set; } = 100;
    public double EmendaFckGraute { get; set; } = 50;
    /// <summary>Coeficiente de atrito da junta (0,6 lisa; 1,0 rugosa).</summary>
    public double EmendaMu { get; set; } = 0.6;
    /// <summary>Chapas soldadas (uma por canto): espessura (mm), largura (cm), fy (MPa); cordão de solda de cada barra na chapa e entre as
    /// chapas das duas peças (comprimento total, cm) e perna do filete (mm); eletrodo E70 (fw = 485 MPa).</summary>
    public double EmendaChapaEsp { get; set; } = 12.5;
    public double EmendaChapaLarg { get; set; } = 15;
    public double EmendaChapaFy { get; set; } = 250;
    public double EmendaSoldaBarra { get; set; } = 20;
    public double EmendaSoldaChapas { get; set; } = 30;
    public double EmendaFilete { get; set; } = 8;
    // ---- protensão (D75, 04/12/2026; ver ProtensaoPilarJanela) ----
    /// <summary>Nenhuma ou Cordoalhas (pré-tração, arranjo simétrico no contorno).</summary>
    public string Protensao { get; set; } = "Nenhuma";
    public double ProtPhi { get; set; } = 12.7;
    public int ProtNx { get; set; } = 2;
    public int ProtNy { get; set; } = 2;
    /// <summary>Eixo das cordoalhas à face (cm).</summary>
    public double ProtA { get; set; } = 5;
    /// <summary>Tensão inicial na pista (MPa).</summary>
    public double ProtSigmaPi { get; set; } = 1450;
    public double ProtUmidade { get; set; } = 70;
    public bool ProtLiberacaoGradual { get; set; }
    public List<NivelPilar> Niveis { get; } = new List<NivelPilar>();
    public List<CargaPilarJanela> Cargas { get; } = new List<CargaPilarJanela>();

    /// <summary>Altura analisada: do topo do cálice ao topo (cm).</summary>
    public double LAnalise => Comprimento - Embutimento;

    public DadosPilarJanela Copia() => ContratoJanelaPilar.DeJson(ContratoJanelaPilar.ParaJson(this));

    /// <summary>Erros de entrada (lista vazia = ok).</summary>
    public List<string> Validar()
    {
        var e = new List<string>();
        if (B < 10 || H < 10) e.Add("Seção: b e h devem ter pelo menos 10 cm.");
        if (Comprimento <= 0) e.Add("Comprimento deve ser positivo.");
        if (Embutimento < 0 || Embutimento >= Comprimento) e.Add("Embutimento deve ficar entre 0 e o comprimento.");
        if (Fck < 20 || Fck > 90) e.Add("fck entre 20 e 90 MPa.");
        if (Fyk <= 0) e.Add("fyk deve ser positivo.");
        if (Nx < 2 || Ny < 2) e.Add("Pelo menos 2 barras por face.");
        if (PhiL <= 0 || PhiT <= 0 || St <= 0) e.Add("Bitolas e espaçamento devem ser positivos.");
        if (2 * (Cobrimento + PhiT / 10) + PhiL / 10 >= Math.Min(B, H)) e.Add("Cobrimento e bitolas não cabem na seção.");
        if (GamaC < 1 || GamaS < 1) e.Add("γc e γs devem ser ≥ 1.");
        foreach (var c in Cargas)
            if (c.Cota < Embutimento - 1e-6 || c.Cota > Comprimento + 1e-6) e.Add($"Carga \"{c.Nome}\" a {c.Cota:0.#} cm fora do trecho acima do cálice ({Embutimento:0.#} a {Comprimento:0.#}).");
        foreach (var n in Niveis)
            if (n.Cota <= Embutimento + 1e-6 || n.Cota > Comprimento + 1e-6) e.Add($"Nível \"{n.Nome}\" a {n.Cota:0.#} cm fora do trecho acima do cálice.");
        e.AddRange(ConsolosPilarJanela.Validar(this));
        e.AddRange(PonteRolanteJanela.Validar(this));
        e.AddRange(IncendioPilarJanela.Validar(this));
        e.AddRange(EmendaPilarJanela.Validar(this));
        e.AddRange(ProtensaoPilarJanela.Validar(this));
        e.AddRange(LigacoesPilarJanela.Validar(this));
        if (FcjSaque <= 0 || FcjMontagem <= 0) e.Add("fcj do saque e da montagem devem ser positivos.");
        if (AlcaPct < 5 || AlcaPct > 45) e.Add("Alças: distância às pontas entre 5 % e 45 % do comprimento.");
        if (AlcaFace < 1 || AlcaFace > 4) e.Add("Alças: face de 1 a 4.");
        if (FuroPct < 5 || FuroPct > 50) e.Add("Furo de montagem: distância ao topo entre 5 % e 50 % do comprimento.");
        foreach (var z in Zonas)
            if (z.PhiT <= 0 || z.S <= 0) e.Add($"Zona de estribos \"{z.Nome}\": bitola e espaçamento devem ser positivos.");
        return e;
    }

    /// <summary>Seção armada da janela (coordenadas da seção: y = x da janela, z = y da janela; origem no canto).</summary>
    public Calculo.SecaoArmada Secao() => SecaoArmadaPilar.Retangular(this);
}

/// <summary>A seção armada montada dos dados, com a posição das barras.</summary>
public static class SecaoArmadaPilar
{
    public static Calculo.SecaoArmada Retangular(DadosPilarJanela d, double gamaC = double.NaN, double gamaS = double.NaN)
    {
        var s = new Calculo.SecaoArmada
        {
            Concreto = Pecas.SecaoPoligonal.Retangulo(d.B, d.H), FckMPa = d.Fck, FykMPa = d.Fyk,
            GamaC = double.IsNaN(gamaC) ? d.GamaC : gamaC, GamaS = double.IsNaN(gamaS) ? d.GamaS : gamaS,
        };
        foreach (var (y, z) in Barras(d)) s.Barras.Add((y, z, d.PhiL));
        ProtensaoPilarJanela.NaSecao(d, s);
        return s;
    }

    /// <summary>Centros das barras longitudinais (cm, origem no canto da seção): nx em cada face paralela a x, ny em cada face paralela a y.</summary>
    public static List<(double Y, double Z)> Barras(DadosPilarJanela d)
    {
        double a = d.Cobrimento + d.PhiT / 10 + d.PhiL / 20;
        double y0 = a, y1 = d.B - a, z0 = a, z1 = d.H - a;
        var l = new List<(double, double)>();
        for (int i = 0; i < d.Nx; i++) { double y = y0 + (y1 - y0) * i / (d.Nx - 1); l.Add((y, z0)); l.Add((y, z1)); }
        for (int j = 1; j < d.Ny - 1; j++) { double z = z0 + (z1 - z0) * j / (d.Ny - 1); l.Add((y0, z)); l.Add((y1, z)); }
        return l;
    }

    public static int NumeroBarras(DadosPilarJanela d) => 2 * d.Nx + 2 * (d.Ny - 2);
}

/// <summary>Contrato JSON dos dados do pilar (página ⇄ núcleo ⇄ projeto salvo). Campos ausentes ficam com o padrão.</summary>
public static class ContratoJanelaPilar
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static ValorJson ParaJson(DadosPilarJanela d)
    {
        var o = ValorJson.NovoObjeto();
        o.Definir("id", d.Id).Definir("nome", d.Nome).Definir("quantidade", d.Quantidade).Definir("tipologia", d.Tipologia.ToString())
         .Definir("b", d.B).Definir("h", d.H).Definir("comprimento", d.Comprimento).Definir("embutimento", d.Embutimento)
         .Definir("base", d.Base.ToString()).Definir("kBase", d.KBase).Definir("interface", d.Interface)
         .Definir("fck", d.Fck).Definir("fyk", d.Fyk).Definir("cobrimento", d.Cobrimento).Definir("gamaC", d.GamaC).Definir("gamaS", d.GamaS).Definir("alfaE", d.AlfaE)
         .Definir("phiL", d.PhiL).Definir("nx", d.Nx).Definir("ny", d.Ny).Definir("phiT", d.PhiT).Definir("st", d.St)
         .Definir("supCorrente", d.SupCorrente.ToString())
         .Definir("gamaG", d.GamaG).Definir("gamaQ", d.GamaQ).Definir("psi0Q", d.Psi0Q).Definir("psi2Q", d.Psi2Q).Definir("psi0V", d.Psi0V).Definir("psi1V", d.Psi1V)
         .Definir("fi", d.Fi).Definir("theta1", d.Theta1).Definir("usarGamaF3", d.UsarGamaF3).Definir("pesoProprio", d.PesoProprio).Definir("pesoEspecifico", d.PesoEspecifico);
        o.Definir("fcjSaque", d.FcjSaque).Definir("fcjMontagem", d.FcjMontagem).Definir("alcaFace", d.AlcaFace).Definir("alcaPct", d.AlcaPct)
         .Definir("montagem", d.Montagem).Definir("furoPct", d.FuroPct).Definir("furoDir", d.FuroDir).Definir("coefDesforma", d.CoefDesforma)
         .Definir("coefTransporte", d.CoefTransporte).Definir("coefGiro", d.CoefGiro).Definir("gamaFases", d.GamaFases)
         .Definir("ventoMontagemQ", d.VentoMontagemQ).Definir("ventoMontagemCa", d.VentoMontagemCa).Definir("gamaVentoMontagem", d.GamaVentoMontagem);
        o.Definir("ponte", d.Ponte).Definir("ponteCota", d.PonteCota).Definir("ponteFace", d.PonteFace).Definir("ponteExc", d.PonteExc)
         .Definir("ponteCapacidade", d.PonteCapacidade).Definir("pontePeso", d.PontePeso).Definir("ponteCarro", d.PonteCarro).Definir("ponteVao", d.PonteVao)
         .Definir("ponteAprox", d.PonteAprox).Definir("ponteRodas", d.PonteRodas).Definir("ponteDistRodas", d.PonteDistRodas).Definir("ponteVaoViga", d.PonteVaoViga)
         .Definir("ponteImpacto", d.PonteImpacto).Definir("ponteLongitudinal", d.PonteLongitudinal).Definir("ponteRMax", d.PonteRMax).Definir("ponteRMin", d.PonteRMin)
         .Definir("ponteHT", d.PonteHT).Definir("ponteHL", d.PonteHL).Definir("psi0P", d.Psi0P).Definir("psi1P", d.Psi1P).Definir("psi2P", d.Psi2P);
        o.Definir("trrf", d.Trrf).Definir("facesFogo", d.FacesFogo).Definir("gamaGFogo", d.GamaGFogo).Definir("gamaQFogo", d.GamaQFogo);
        o.Definir("emenda", d.Emenda).Definir("emendaCota", d.EmendaCota).Definir("emendaNx", d.EmendaNx).Definir("emendaNy", d.EmendaNy)
         .Definir("emendaPhi", d.EmendaPhi).Definir("emendaA", d.EmendaA).Definir("emendaAncoragem", d.EmendaAncoragem)
         .Definir("emendaFckGraute", d.EmendaFckGraute).Definir("emendaMu", d.EmendaMu)
         .Definir("emendaChapaEsp", d.EmendaChapaEsp).Definir("emendaChapaLarg", d.EmendaChapaLarg).Definir("emendaChapaFy", d.EmendaChapaFy)
         .Definir("emendaSoldaBarra", d.EmendaSoldaBarra).Definir("emendaSoldaChapas", d.EmendaSoldaChapas).Definir("emendaFilete", d.EmendaFilete);
        o.Definir("protensao", d.Protensao).Definir("protPhi", d.ProtPhi).Definir("protNx", d.ProtNx).Definir("protNy", d.ProtNy).Definir("protA", d.ProtA)
         .Definir("protSigmaPi", d.ProtSigmaPi).Definir("protUmidade", d.ProtUmidade).Definir("protLiberacaoGradual", d.ProtLiberacaoGradual);
        var nv = ValorJson.NovaLista();
        foreach (var n in d.Niveis)
            nv.Adicionar(ValorJson.NovoObjeto().Definir("nome", n.Nome).Definir("cota", n.Cota).Definir("travX", n.TravX.ToString()).Definir("travY", n.TravY.ToString())
                .Definir("kx", n.KX).Definir("ky", n.KY).Definir("ligacao", n.Ligacao).Definir("ligInterface", n.LigInterface)
                .Definir("ligAs", n.LigAs).Definir("ligFyk", n.LigFyk));
        o.Definir("niveis", nv);
        var cs = ValorJson.NovaLista();
        foreach (var c in d.Cargas)
            cs.Adicionar(ValorJson.NovoObjeto().Definir("nome", c.Nome).Definir("cota", c.Cota).Definir("caso", c.Caso.ToString()).Definir("n", c.N)
                .Definir("ex", c.Ex).Definir("ey", c.Ey).Definir("hx", c.Hx).Definir("hy", c.Hy));
        o.Definir("cargas", cs);
        var zs = ValorJson.NovaLista();
        foreach (var z in d.Zonas)
            zs.Adicionar(ValorJson.NovoObjeto().Definir("nome", z.Nome).Definir("ref", z.Ref).Definir("de", z.De).Definir("ate", z.Ate)
                .Definir("phiT", z.PhiT).Definir("s", z.S).Definir("sup", z.Suplementar.ToString()));
        o.Definir("zonas", zs);
        var co = ValorJson.NovaLista();
        foreach (var c in d.Consolos)
            co.Adicionar(ValorJson.NovoObjeto().Definir("tipo", c.Tipo).Definir("faces", c.Faces).Definir("cota", c.Cota).Definir("desl", c.Desl));
        o.Definir("consolos", co);
        return o;
    }

    public static DadosPilarJanela DeJson(ValorJson o)
    {
        var d = new DadosPilarJanela();
        if (o == null || !o.EhObjeto) return d;
        string T(string k, string p) => o[k] != null && o[k].Tipo == TipoJson.Texto ? o[k].Texto : p;
        double N(ValorJson v, string k, double p) => v[k] == null ? p : v[k].Tipo == TipoJson.Numero ? v[k].Numero
            : v[k].Tipo == TipoJson.Texto && double.TryParse(v[k].Texto.Replace(',', '.'), NumberStyles.Float, Inv, out var x) ? x : p;
        bool B(string k, bool p) => o[k] != null && o[k].Tipo == TipoJson.Booleano ? o[k].Booleano : p;
        E Enum<E>(ValorJson v, string k, E p) where E : struct => v[k] != null && v[k].Tipo == TipoJson.Texto && System.Enum.TryParse<E>(v[k].Texto, true, out var r) ? r : p;
        d.Id = T("id", ""); d.Nome = T("nome", d.Nome); d.Quantidade = Math.Max(1, (int)Math.Round(N(o, "quantidade", 1)));
        d.Tipologia = Enum(o, "tipologia", d.Tipologia);
        d.B = N(o, "b", d.B); d.H = N(o, "h", d.H); d.Comprimento = N(o, "comprimento", d.Comprimento); d.Embutimento = N(o, "embutimento", d.Embutimento);
        d.Base = Enum(o, "base", d.Base); d.KBase = N(o, "kBase", d.KBase); d.Interface = T("interface", d.Interface);
        d.Fck = N(o, "fck", d.Fck); d.Fyk = N(o, "fyk", d.Fyk); d.Cobrimento = N(o, "cobrimento", d.Cobrimento);
        d.GamaC = N(o, "gamaC", d.GamaC); d.GamaS = N(o, "gamaS", d.GamaS); d.AlfaE = N(o, "alfaE", d.AlfaE);
        d.PhiL = N(o, "phiL", d.PhiL); d.Nx = (int)Math.Round(N(o, "nx", d.Nx)); d.Ny = (int)Math.Round(N(o, "ny", d.Ny));
        d.PhiT = N(o, "phiT", d.PhiT); d.St = N(o, "st", d.St); d.SupCorrente = Enum(o, "supCorrente", d.SupCorrente);
        d.GamaG = N(o, "gamaG", d.GamaG); d.GamaQ = N(o, "gamaQ", d.GamaQ); d.Psi0Q = N(o, "psi0Q", d.Psi0Q); d.Psi2Q = N(o, "psi2Q", d.Psi2Q);
        d.Psi0V = N(o, "psi0V", d.Psi0V); d.Psi1V = N(o, "psi1V", d.Psi1V);
        d.Fi = N(o, "fi", d.Fi); d.Theta1 = N(o, "theta1", d.Theta1); d.UsarGamaF3 = B("usarGamaF3", d.UsarGamaF3);
        d.PesoProprio = B("pesoProprio", d.PesoProprio); d.PesoEspecifico = N(o, "pesoEspecifico", d.PesoEspecifico);
        d.FcjSaque = N(o, "fcjSaque", d.FcjSaque); d.FcjMontagem = N(o, "fcjMontagem", d.FcjMontagem);
        d.AlcaFace = (int)Math.Round(N(o, "alcaFace", d.AlcaFace)); d.AlcaPct = N(o, "alcaPct", d.AlcaPct);
        d.Montagem = o["montagem"]?.Texto ?? d.Montagem; d.FuroPct = N(o, "furoPct", d.FuroPct); d.FuroDir = o["furoDir"]?.Texto ?? d.FuroDir;
        d.CoefDesforma = N(o, "coefDesforma", d.CoefDesforma); d.CoefTransporte = N(o, "coefTransporte", d.CoefTransporte);
        d.CoefGiro = N(o, "coefGiro", d.CoefGiro); d.GamaFases = N(o, "gamaFases", d.GamaFases);
        d.VentoMontagemQ = N(o, "ventoMontagemQ", d.VentoMontagemQ); d.VentoMontagemCa = N(o, "ventoMontagemCa", d.VentoMontagemCa);
        d.GamaVentoMontagem = N(o, "gamaVentoMontagem", d.GamaVentoMontagem);
        d.Ponte = T("ponte", d.Ponte); d.PonteCota = N(o, "ponteCota", d.PonteCota); d.PonteFace = (int)Math.Round(N(o, "ponteFace", d.PonteFace));
        d.PonteExc = N(o, "ponteExc", d.PonteExc); d.PonteCapacidade = N(o, "ponteCapacidade", d.PonteCapacidade); d.PontePeso = N(o, "pontePeso", d.PontePeso);
        d.PonteCarro = N(o, "ponteCarro", d.PonteCarro); d.PonteVao = N(o, "ponteVao", d.PonteVao); d.PonteAprox = N(o, "ponteAprox", d.PonteAprox);
        d.PonteRodas = (int)Math.Round(N(o, "ponteRodas", d.PonteRodas)); d.PonteDistRodas = N(o, "ponteDistRodas", d.PonteDistRodas);
        d.PonteVaoViga = N(o, "ponteVaoViga", d.PonteVaoViga); d.PonteImpacto = N(o, "ponteImpacto", d.PonteImpacto);
        d.PonteLongitudinal = B("ponteLongitudinal", d.PonteLongitudinal); d.PonteRMax = N(o, "ponteRMax", d.PonteRMax); d.PonteRMin = N(o, "ponteRMin", d.PonteRMin);
        d.PonteHT = N(o, "ponteHT", d.PonteHT); d.PonteHL = N(o, "ponteHL", d.PonteHL);
        d.Psi0P = N(o, "psi0P", d.Psi0P); d.Psi1P = N(o, "psi1P", d.Psi1P); d.Psi2P = N(o, "psi2P", d.Psi2P);
        d.Trrf = N(o, "trrf", d.Trrf); d.FacesFogo = T("facesFogo", d.FacesFogo); d.GamaGFogo = N(o, "gamaGFogo", d.GamaGFogo); d.GamaQFogo = N(o, "gamaQFogo", d.GamaQFogo);
        d.Emenda = T("emenda", d.Emenda); d.EmendaCota = N(o, "emendaCota", d.EmendaCota);
        d.EmendaNx = (int)Math.Round(N(o, "emendaNx", d.EmendaNx)); d.EmendaNy = (int)Math.Round(N(o, "emendaNy", d.EmendaNy));
        d.EmendaPhi = N(o, "emendaPhi", d.EmendaPhi); d.EmendaA = N(o, "emendaA", d.EmendaA); d.EmendaAncoragem = N(o, "emendaAncoragem", d.EmendaAncoragem);
        d.EmendaFckGraute = N(o, "emendaFckGraute", d.EmendaFckGraute); d.EmendaMu = N(o, "emendaMu", d.EmendaMu);
        d.EmendaChapaEsp = N(o, "emendaChapaEsp", d.EmendaChapaEsp); d.EmendaChapaLarg = N(o, "emendaChapaLarg", d.EmendaChapaLarg);
        d.EmendaChapaFy = N(o, "emendaChapaFy", d.EmendaChapaFy); d.EmendaSoldaBarra = N(o, "emendaSoldaBarra", d.EmendaSoldaBarra);
        d.EmendaSoldaChapas = N(o, "emendaSoldaChapas", d.EmendaSoldaChapas); d.EmendaFilete = N(o, "emendaFilete", d.EmendaFilete);
        d.Protensao = T("protensao", d.Protensao); d.ProtPhi = N(o, "protPhi", d.ProtPhi);
        d.ProtNx = (int)Math.Round(N(o, "protNx", d.ProtNx)); d.ProtNy = (int)Math.Round(N(o, "protNy", d.ProtNy)); d.ProtA = N(o, "protA", d.ProtA);
        d.ProtSigmaPi = N(o, "protSigmaPi", d.ProtSigmaPi); d.ProtUmidade = N(o, "protUmidade", d.ProtUmidade);
        d.ProtLiberacaoGradual = B("protLiberacaoGradual", d.ProtLiberacaoGradual);
        if (o["niveis"] != null && o["niveis"].EhLista)
            foreach (var v in o["niveis"].Itens)
                d.Niveis.Add(new NivelPilar
                {
                    Nome = v["nome"]?.Texto ?? "", Cota = N(v, "cota", 0), TravX = Enum(v, "travX", TravamentoPilar.Livre), TravY = Enum(v, "travY", TravamentoPilar.Livre),
                    KX = N(v, "kx", 0), KY = N(v, "ky", 0),
                    Ligacao = v["ligacao"]?.Texto ?? "Nenhuma", LigInterface = v["ligInterface"]?.Texto ?? "Rugosa",
                    LigAs = N(v, "ligAs", 0), LigFyk = N(v, "ligFyk", 500),
                });
        if (o["cargas"] != null && o["cargas"].EhLista)
            foreach (var v in o["cargas"].Itens)
                d.Cargas.Add(new CargaPilarJanela
                {
                    Nome = v["nome"]?.Texto ?? "", Cota = N(v, "cota", 0), Caso = Enum(v, "caso", CasoCargaPilar.G), N = N(v, "n", 0),
                    Ex = N(v, "ex", 0), Ey = N(v, "ey", 0), Hx = N(v, "hx", 0), Hy = N(v, "hy", 0),
                });
        if (o["zonas"] != null && o["zonas"].EhLista)
            foreach (var v in o["zonas"].Itens)
                d.Zonas.Add(new ZonaEstriboJanela
                {
                    Nome = v["nome"]?.Texto ?? "", Ref = v["ref"]?.Texto ?? "pe", De = N(v, "de", 0), Ate = N(v, "ate", 0),
                    PhiT = N(v, "phiT", 8), S = N(v, "s", 10), Suplementar = Enum(v, "sup", PreMoldado.TipoSuplementar.Nenhum),
                });
        if (o["consolos"] != null && o["consolos"].EhLista)
            foreach (var v in o["consolos"].Itens)
                d.Consolos.Add(new ConsoloJanela { Tipo = v["tipo"]?.Texto ?? "", Faces = v["faces"]?.Texto ?? "1", Cota = N(v, "cota", 0), Desl = N(v, "desl", 0) });
        return d;
    }
}
