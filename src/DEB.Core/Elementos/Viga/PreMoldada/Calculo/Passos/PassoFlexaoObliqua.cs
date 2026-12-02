using System;
using DEB.Core.Documentacao;
using static DEB.Core.Elementos.Viga.PreMoldada.Calculo.CalculoViga;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo.Passos;

/// <summary>
/// Passo 3b — flexão oblíqua (D57): ELU da seção poligonal com a armadura proposta pela integração biaxial (linha neutra inclinada,
/// parábola-retângulo, NBR 6118 17.2 e 8.2.10.1; <see cref="Pilar.Calculo.FlexoCompressaoObliqua"/>, N = 0): o Md vertical do vão e o
/// Md lateral das cargas horizontais (biapoiada no vão de cálculo). Aproveitamento = |Md|/|MRd| na direção do momento atuante (o pior
/// dos dois sentidos da carga lateral). Só com a opção ligada nas cargas.
/// </summary>
internal static class PassoFlexaoObliqua
{
    public static void Executar(ContextoCalculoViga c)
    {
        if (!c.Cargas.FlexaoObliqua) return;
        var r = c.R; var cargas = c.Cargas; var k = c.Coef;
        double cobF = c.CobFundo, cobT = c.CobTopo, cobL = c.CobLateral, phiT = c.BitolaEstriboCm;
        var m = new PassoMemoria { Titulo = "3b. Flexão oblíqua — linha neutra inclinada (NBR 6118, 17.2; D57)" };
        if (c.Protendida || r.Inferior == null)
        {
            r.Avisos.Add(c.Protendida ? "Flexão oblíqua: não implementada para a viga protendida (D57) — conferir à parte."
                                      : "Flexão oblíqua: sem armadura inferior proposta, não verificada.");
            return;
        }
        var s = c.SecaoPeca.Secao;
        var sa = new Pilar.Calculo.SecaoArmada
        {
            Concreto = s.Contorno, FckMPa = c.Fck, FykMPa = Normas.Verificacao.TabelasNbr.Fyk(c.AcoLongitudinal), GamaC = k.GamaC, GamaS = k.GamaS,
        };
        void Fila(double z, int n, double phi, bool topo)
        {
            if (n <= 0) return;
            var cortes = s.Contorno.CortesHorizontais(z);
            if (cortes.Count < 2) return;
            double y0 = cortes[0] + cobL + phiT + phi / 20, y1 = cortes[cortes.Count - 1] - cobL - phiT - phi / 20;
            for (int i = 0; i < n; i++) sa.Barras.Add((n == 1 ? (y0 + y1) / 2 : y0 + (y1 - y0) * i / (n - 1), z, phi));
        }
        double pc = r.Inferior.Bitola / 10, z1 = cobF + phiT + pc / 2;
        Fila(z1, r.Inferior.N1, r.Inferior.Bitola, false);
        Fila(z1 + pc + Math.Max(2, pc), r.Inferior.N2, r.Inferior.Bitola, false);
        Fila(s.H - cobT - phiT - r.Superior.Bitola / 20, r.Superior.N, r.Superior.Bitola, true);
        double vao = r.Vao, mdLat = (k.GamaG * cargas.LateralG + k.GamaQ * cargas.LateralQ) / 100 * vao * vao / 8;   // kN·cm
        double myd = r.MdMax * 100;
        var curva = Pilar.Calculo.FlexoCompressaoObliqua.Curva(sa, 0);
        double ap = Math.Max(Pilar.Calculo.FlexoCompressaoObliqua.Aproveitamento(curva, 0, myd, mdLat),
                             Pilar.Calculo.FlexoCompressaoObliqua.Aproveitamento(curva, 0, myd, -mdLat));
        double th = 0.5 * Math.Atan2(-2 * s.Iyz, s.Inercia - s.Iz) * 180 / Math.PI;
        m.Linhas.Add($"Seção {s.Descricao}: Iy = {N(s.Inercia, "0")} cm⁴, Iz = {N(s.Iz, "0")} cm⁴, Iyz = {N(s.Iyz, "0")} cm⁴ → " +
                     $"eixos principais a {N(th, "0.0")}° da horizontal" +
                     (s.Assimetrica ? " (seção assimétrica: a linha neutra inclina mesmo com a carga vertical)." : "."));
        m.Linhas.Add($"Md vertical = {N(r.MdMax, "0.0")} kN·m; " +
                     $"Md lateral = (γg·{N(cargas.LateralG, "0.00")} + γq·{N(cargas.LateralQ, "0.00")}) kN/m · ℓ²/8 = " +
                     $"{N(mdLat / 100, "0.0")} kN·m (vão ℓ = {N(vao, "0")} cm).");
        m.Linhas.Add($"Integração biaxial do polígono com {sa.Barras.Count} barras (parábola-retângulo, 0,85·fcd; aço elastoplástico), " +
                     $"girando a linha neutra: |Md|/|MRd| = {N(ap, "0.00")} na direção do momento atuante.");
        r.Memoria.Add(m);
        r.AproveitamentoObliqua = ap;
        r.Verificacoes.Add(K("K36", "Flexão", "Flexão oblíqua no ELU (linha neutra inclinada, integração biaxial do polígono)",
            $"|Md|/|MRd| = {N(ap, "0.00")}",
            "≤ 1", ap > 1 + 1e-9, "NBR 6118, 17.2", dica: "Aumente a armadura inferior ou trave a viga lateralmente."));
    }
}
