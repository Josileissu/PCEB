using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Configuracao;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>
/// D75, etapa 3: os dados da janela viram os valores do template do pilar pré-moldado (PP-1), para a folha mostrada na janela e para o
/// "Colocar no CAD" (o mesmo modelo nas duas, D26). O que a janela não tem (zonas de estribos, grampos U, emendas,
/// furo de montagem, alças) fica com o padrão do template e é ajustado depois no próprio detalhamento; os consolos vêm da janela e os
/// insertos saem vazios.
/// As zonas de estribos e os suplementares vêm da janela (a lista dela substitui a do template).
/// </summary>
public static class FolhaPilarJanela
{
    /// <summary>
    /// Valores do PP-1. Cotas: a cota 0,00 fica no topo do cálice (base do pilar = −embutimento); os níveis da janela, medidos do pé do
    /// pilar, viram cotas em metros (o topo o template marca sozinho). Armadura: cantos + faces pela mesma regra da especificação simples
    /// (<see cref="ArmaduraPorLinha.DaArmaduraSimples"/>: barras por face paralela a x = faces 2 e 4, paralela a y = faces 1 e 3).
    /// </summary>
    public static ValoresTemplate Valores(DadosPilarJanela d)
    {
        var t = new TemplatePilarPreMoldado();
        var v = new ValoresTemplate(t.Parametros);
        v["Nome"] = string.IsNullOrWhiteSpace(d.Nome) ? "P1" : d.Nome.Trim();
        v["Quantidade"] = Fmt.N(Math.Max(1, d.Quantidade));
        v["B"] = Fmt.N(d.B, "0.##");
        v["H"] = Fmt.N(d.H, "0.##");
        v["L"] = Fmt.N(d.Comprimento, "0.##");
        v["Lemb"] = Fmt.N(d.Embutimento, "0.##");
        v["Interface"] = d.Interface;
        v["CotaBase"] = Fmt.N(-d.Embutimento / 100.0, "0.00#");
        var niveis = d.Niveis
            .Where(n => n.Cota > d.Embutimento + 1 && n.Cota < d.Comprimento - 1)
            .OrderBy(n => n.Cota)
            .Select(n => new[] { (n.Nome ?? "").Trim(), "", Fmt.N((n.Cota - d.Embutimento) / 100.0, "0.00#") });
        v["Niveis"] = ValoresTemplate.JuntarTabela(niveis);
        foreach (var f in new[] { "CobFace1", "CobFace2", "CobFace3", "CobFace4", "CobTopo", "CobBase" })
            v[f] = Fmt.N(d.Cobrimento, "0.##");
        v["Fck"] = Fmt.N(d.Fck, "0.##");
        v["PesoEspecifico"] = Fmt.N(d.PesoEspecifico * 1000 / 9.80665, "0");
        v["Longitudinais"] = ValoresTemplate.JuntarTabela(
            ArmaduraPorLinha.DaArmaduraSimples(d.PhiL, d.Nx, d.Ny).Select(l => l.Celulas()));
        v["EstBitola"] = Fmt.N(d.PhiT, "0.##");
        v["EstEsp"] = Fmt.N(d.St, "0.##");
        // zonas de estribos da janela (D75): medidas do pé, que é a base do template; o suplementar de cada uma e o do trecho corrente
        v["SuplementarCorrente"] = SuplementaresPilar.Texto(d.SupCorrente);
        v["ZonasEstribos"] = ValoresTemplate.JuntarTabela(d.Zonas.Select(z => (z, iv: EstribosPilarJanela.Intervalo(d, z))).Where(q => q.iv != null)
            .Select(q => new[] { string.IsNullOrWhiteSpace(q.z.Nome) ? "zona" : q.z.Nome.Trim(), "Base", Fmt.N(q.iv.Value.Y1, "0.#"), Fmt.N(q.iv.Value.Y2, "0.#"),
                                 Fmt.N(q.z.PhiT, "0.##"), Fmt.N(q.z.S, "0.##"), SuplementaresPilar.Texto(q.z.Suplementar) }));
        // a janela ainda não tem consolos nem insertos: a folha sai sem eles (os exemplos do template ficam de fora); furo de montagem,
        // alças, grampos U e zonas de estribos seguem o padrão do escritório que o template já traz
        // consolos da janela (D75): tipo, faces, base → topo e deslocamento; apoio sem informação
        v["Consolos"] = ValoresTemplate.JuntarTabela(ConsolosPilarJanela.LinhasTemplate(d));
        v["Insertos"] = "";
        // fases transitórias (D75): fcj, alças e montagem da janela
        v["FcjSaque"] = Fmt.N(d.FcjSaque, "0.#"); v["FcjMontagem"] = Fmt.N(d.FcjMontagem, "0.#");
        v["AlcaFace"] = Fmt.N(d.AlcaFace, "0"); v["AlcaPct"] = Fmt.N(d.AlcaPct, "0.#");
        v["Montagem"] = d.Montagem; v["FuroPct"] = Fmt.N(d.FuroPct, "0.#"); v["FuroDir"] = d.FuroDir;
        return v;
    }

    /// <summary>A folha do PP-1 gerada com os valores da janela.</summary>
    public static ResultadoTemplate Gerar(DadosPilarJanela d, ConfiguracaoArmadura cfg = null) =>
        new TemplatePilarPreMoldado().Gerar(Valores(d), cfg ?? new ConfiguracaoArmadura());
}
