using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Core.Elementos.Pilar.PreMoldado;
using DEB.Core.Configuracao;
using DEB.Core.Motor;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>
/// D75, etapa 3: os dados da janela viram os valores do template do pilar pré-moldado (PP-1), para a folha mostrada na janela e para o
/// "Colocar no CAD" (o mesmo modelo nas duas, D26). O que a janela não tem (grampos U, emendas por traspasse das
/// longitudinais) fica com o padrão do template; a junta entre peças e as cordoalhas vêm da janela (05/12) e é ajustado depois no próprio detalhamento; os consolos vêm da janela e os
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
        // emenda e protensão (D75, 05/12): a junta, as barras ancoradas e as chapas; as cordoalhas nos cortes e o quadro de peça protendida
        v["Emenda"] = EmendaPilarJanela.Ativa(d) ? d.Emenda : TemplatePilarPreMoldado.JuntaNenhuma;
        v["EmendaCota"] = Fmt.N(d.EmendaCota, "0.#"); v["EmendaNx"] = Fmt.N(d.EmendaNx, "0"); v["EmendaNy"] = Fmt.N(d.EmendaNy, "0");
        v["EmendaPhi"] = Fmt.N(d.EmendaPhi, "0.##"); v["EmendaA"] = Fmt.N(d.EmendaA, "0.##"); v["EmendaAncoragem"] = Fmt.N(d.EmendaAncoragem, "0.#");
        v["EmendaFckGraute"] = Fmt.N(d.EmendaFckGraute, "0.#"); v["EmendaChapaLarg"] = Fmt.N(d.EmendaChapaLarg, "0.##"); v["EmendaChapaEsp"] = Fmt.N(d.EmendaChapaEsp, "0.##");
        v["EmendaChapaFy"] = Fmt.N(d.EmendaChapaFy, "0"); v["EmendaSoldaBarra"] = Fmt.N(d.EmendaSoldaBarra, "0.#"); v["EmendaSoldaChapas"] = Fmt.N(d.EmendaSoldaChapas, "0.#");
        v["EmendaFilete"] = Fmt.N(d.EmendaFilete, "0.#");
        v["Protensao"] = ProtensaoPilarJanela.Ativa(d) ? TemplatePilarPreMoldado.ProtCordoalhas : TemplatePilarPreMoldado.ProtNenhuma;
        v["ProtPhi"] = Fmt.N(d.ProtPhi, "0.#"); v["ProtNx"] = Fmt.N(d.ProtNx, "0"); v["ProtNy"] = Fmt.N(d.ProtNy, "0"); v["ProtA"] = Fmt.N(d.ProtA, "0.##");
        v["ProtSigmaPi"] = Fmt.N(d.ProtSigmaPi, "0"); v["ProtLiberacaoGradual"] = d.ProtLiberacaoGradual ? "Sim" : "Não";
        // ligações com as vigas por nível (mesmas cotas dos níveis)
        v["Ligacoes"] = ValoresTemplate.JuntarTabela(d.Niveis
            .Where(n => !string.IsNullOrEmpty(n.Ligacao) && n.Ligacao != LigacoesPilarJanela.Nenhuma && n.Cota > d.Embutimento && n.Cota <= d.Comprimento + 1e-6)
            .OrderBy(n => n.Cota)
            .Select(n => new[] { Fmt.N((n.Cota - d.Embutimento) / 100.0, "0.00#"), n.Ligacao, n.LigInterface ?? "Rugosa", Fmt.N(n.LigAs, "0.###") }));
        return v;
    }

    /// <summary>
    /// O caminho inverso (D75, ler os pilares PP-1 do desenho): os valores de um detalhamento do template do pilar viram os dados da
    /// janela — geometria, materiais, interface, níveis (cotas em m a partir da cota da base), armadura, estribos, zonas, consolos e
    /// fases. O template não guarda travamentos, cargas nem a análise: os níveis entram livres e as cargas ficam para digitar. A
    /// armadura por linha que não for "uma bitola com barras por face" (bitolas mistas, feixes, trechos, ao lado dos cantos, faces
    /// isoladas) entra aproximada, com aviso.
    /// </summary>
    public static DadosPilarJanela DeValores(ValoresTemplate v, List<string> avisos)
    {
        var d = new DadosPilarJanela();
        string nome = v["Nome"].Trim();
        d.Nome = nome.Length > 0 ? nome : "P1";
        d.Quantidade = Math.Max(1, v.Inteiro("Quantidade"));
        double Num(string k, double padrao) { double x = v.Numero(k); return v[k].Trim().Length > 0 && x > 0 ? x : padrao; }
        d.B = Num("B", d.B); d.H = Num("H", d.H); d.Comprimento = Num("L", d.Comprimento); d.Embutimento = Num("Lemb", d.Embutimento);
        if (v["Interface"].Trim().Length > 0) d.Interface = v["Interface"].Trim();
        d.Cobrimento = Num("CobFace1", d.Cobrimento);
        d.Fck = Num("Fck", d.Fck);
        if (v.Numero("PesoEspecifico") > 0) d.PesoEspecifico = Math.Round(v.Numero("PesoEspecifico") * 9.80665 / 1000, 2);
        d.PhiT = Num("EstBitola", d.PhiT); d.St = Num("EstEsp", d.St);
        d.FcjSaque = Num("FcjSaque", d.FcjSaque); d.FcjMontagem = Num("FcjMontagem", d.FcjMontagem);
        d.AlcaFace = (int)Math.Round(Num("AlcaFace", d.AlcaFace)); d.AlcaPct = Num("AlcaPct", d.AlcaPct);
        if (v["Montagem"].Trim().Length > 0) d.Montagem = v["Montagem"].Trim();
        d.FuroPct = Num("FuroPct", d.FuroPct);
        if (v["FuroDir"].Trim().Length > 0) d.FuroDir = v["FuroDir"].Trim();
        // níveis: cota em m (a base do pilar está na CotaBase); entram livres — o template não sabe dos travamentos
        double cotaBase = v["CotaBase"].Trim().Length > 0 ? v.Numero("CotaBase") : -d.Embutimento / 100;
        foreach (var n in TemplatePilarPreMoldado.LerNiveis(v["Niveis"]))
        {
            double z = (n.Cota - cotaBase) * 100;
            if (z <= d.Embutimento + 1 || z > d.Comprimento + 1e-6) continue;
            d.Niveis.Add(new NivelPilar { Nome = n.NomePT, Cota = Math.Round(z, 1) });
        }
        d.Niveis.Add(new NivelPilar { Nome = "topo", Cota = d.Comprimento });
        // ligações com as vigas: no nível da mesma cota (ou num nível novo)
        foreach (var l in v.Tabela("Ligacoes"))
        {
            string tipo = ValoresTemplate.Celula(l, 1);
            if (tipo != LigacoesPilarJanela.Chumbador && tipo != LigacoesPilarJanela.Cantoneira && tipo != LigacoesPilarJanela.BarraPassante) continue;
            double z = Math.Round((ValoresTemplate.NumeroCelula(l, 0) - cotaBase) * 100, 1);
            var n = d.Niveis.FirstOrDefault(q => Math.Abs(q.Cota - z) < 1);
            if (n == null) { n = new NivelPilar { Nome = "ligação", Cota = z }; d.Niveis.Add(n); }
            n.Ligacao = tipo; n.LigInterface = ValoresTemplate.Celula(l, 2).Length > 0 ? ValoresTemplate.Celula(l, 2) : "Rugosa"; n.LigAs = ValoresTemplate.NumeroCelula(l, 3);
        }
        d.Niveis.Sort((a, b) => a.Cota.CompareTo(b.Cota));
        // armadura por linha → uma bitola e barras por face
        var linhas = ArmaduraPorLinha.Ler(v.Tabela("Longitudinais"), 0, d.Comprimento, avisos);
        var cantos = linhas.FirstOrDefault(l => l.Arranjo == ArmaduraPorLinha.Cantos);
        if (cantos != null)
        {
            d.PhiL = cantos.Bitola;
            d.Nx = 2 + linhas.Where(l => l.Arranjo == ArmaduraPorLinha.Faces24).Select(l => l.PorFace).DefaultIfEmpty(0).Max();
            d.Ny = 2 + linhas.Where(l => l.Arranjo == ArmaduraPorLinha.Faces13).Select(l => l.PorFace).DefaultIfEmpty(0).Max();
            bool simples = linhas.All(l => (l.Arranjo == ArmaduraPorLinha.Cantos || l.Arranjo == ArmaduraPorLinha.Faces24 || l.Arranjo == ArmaduraPorLinha.Faces13)
                                           && Math.Abs(l.Bitola - d.PhiL) < 1e-6 && l.Feixe <= 1)
                           && linhas.GroupBy(l => l.Arranjo).All(g => g.Count() == 1);
            if (!simples) avisos.Add($"{d.Nome}: a armadura por linha do desenho tem bitolas mistas, feixes, trechos ou arranjos que a janela não tem — entrou como {SecaoArmadaPilar.NumeroBarras(d)} φ{Fmt.Virgula(d.PhiL, "0.#")} (confira).");
        }
        else avisos.Add($"{d.Nome}: sem a linha de cantos na armadura do desenho — ficou a armadura padrão da janela.");
        // zonas de estribos: medidas da base ou do topo
        foreach (var l in v.Tabela("ZonasEstribos"))
        {
            double phi = ValoresTemplate.NumeroCelula(l, 4), esp = ValoresTemplate.NumeroCelula(l, 5);
            if (phi <= 0 || esp <= 0) continue;
            bool topo = ValoresTemplate.Celula(l, 1).Equals("Topo", StringComparison.OrdinalIgnoreCase);
            d.Zonas.Add(new ZonaEstriboJanela
            {
                Nome = ValoresTemplate.Celula(l, 0), Ref = topo ? "topo" : "pe", De = ValoresTemplate.NumeroCelula(l, 2), Ate = ValoresTemplate.NumeroCelula(l, 3),
                PhiT = phi, S = esp, Suplementar = ValoresTemplate.Celula(l, 6).Length == 0 ? TipoSuplementar.GrampoCentral : SuplementaresPilar.Ler(ValoresTemplate.Celula(l, 6)),
            });
        }
        if (v["SuplementarCorrente"].Trim().Length > 0) d.SupCorrente = SuplementaresPilar.Ler(v["SuplementarCorrente"]);
        // consolos: tipo, faces ("1,3"), topo a partir da base (cm) e deslocamento
        foreach (var l in v.Tabela("Consolos"))
        {
            string tipo = ValoresTemplate.Celula(l, 0);
            if (tipo.Length == 0) continue;
            d.Consolos.Add(new ConsoloJanela
            {
                Tipo = tipo, Faces = new string(ValoresTemplate.Celula(l, 1).Where(ch => ch >= '1' && ch <= '4').ToArray()),
                Cota = ValoresTemplate.NumeroCelula(l, 2), Desl = ValoresTemplate.NumeroCelula(l, 3),
            });
        }
        // emenda e protensão
        if (v["Emenda"] == TemplatePilarPreMoldado.JuntaChapas || v["Emenda"] == TemplatePilarPreMoldado.JuntaBainhas)
        {
            d.Emenda = v["Emenda"];
            d.EmendaCota = Num("EmendaCota", d.EmendaCota); d.EmendaNx = (int)Math.Round(Num("EmendaNx", d.EmendaNx)); d.EmendaNy = (int)Math.Round(Num("EmendaNy", d.EmendaNy));
            d.EmendaPhi = Num("EmendaPhi", d.EmendaPhi); d.EmendaA = Num("EmendaA", d.EmendaA); d.EmendaAncoragem = Num("EmendaAncoragem", d.EmendaAncoragem);
            d.EmendaFckGraute = Num("EmendaFckGraute", d.EmendaFckGraute); d.EmendaChapaLarg = Num("EmendaChapaLarg", d.EmendaChapaLarg);
            d.EmendaChapaEsp = Num("EmendaChapaEsp", d.EmendaChapaEsp); d.EmendaChapaFy = Num("EmendaChapaFy", d.EmendaChapaFy);
            d.EmendaSoldaBarra = Num("EmendaSoldaBarra", d.EmendaSoldaBarra); d.EmendaSoldaChapas = Num("EmendaSoldaChapas", d.EmendaSoldaChapas);
            d.EmendaFilete = Num("EmendaFilete", d.EmendaFilete);
        }
        if (v["Protensao"] == TemplatePilarPreMoldado.ProtCordoalhas)
        {
            d.Protensao = ProtensaoPilarJanela.Cordoalhas;
            d.ProtPhi = Num("ProtPhi", d.ProtPhi); d.ProtNx = (int)Math.Round(Num("ProtNx", d.ProtNx)); d.ProtNy = (int)Math.Round(Num("ProtNy", d.ProtNy));
            d.ProtA = Num("ProtA", d.ProtA); d.ProtSigmaPi = Num("ProtSigmaPi", d.ProtSigmaPi); d.ProtLiberacaoGradual = v.SimNao("ProtLiberacaoGradual");
        }
        return d;
    }

    /// <summary>
    /// Pilar do modelo (Revit, D75 item 5): o grupo levantado como na exportação para o CAD (<see cref="DEB.Core.Intercambio.PilarPeca"/>) vira
    /// os valores do PP-1 (<see cref="DEB.Core.Intercambio.ConversorPilarPeca"/>, consolos pelo catálogo) e daí os dados da janela. O que o
    /// modelo não informa (níveis, embutimento) não é inventado: sem níveis fica só o topo; sem embutimento, o da janela, com aviso.
    /// </summary>
    public static DadosPilarJanela DePeca(DEB.Core.Intercambio.PilarPeca p, List<string> avisos)
    {
        var t = new TemplatePilarPreMoldado();
        var baseV = new ValoresTemplate(t.Parametros);
        baseV["Niveis"] = ""; baseV["Insertos"] = "";
        // o modelo não tem armadura: a padrão da janela (e não a do template, que tem bitolas mistas)
        var pad = new DadosPilarJanela();
        baseV["Longitudinais"] = ValoresTemplate.JuntarTabela(ArmaduraPorLinha.DaArmaduraSimples(pad.PhiL, pad.Nx, pad.Ny).Select(l => l.Celulas()));
        var v = DEB.Core.Intercambio.ConversorPilarPeca.Valores(p, baseV, TemplatePilarPreMoldado.Catalogo, avisos);
        if (!p.Embutimento.HasValue) { v["Lemb"] = Fmt.N(new DadosPilarJanela().Embutimento, "0.##"); avisos.Add($"{p.Marca}: o modelo não informa o embutimento — ficou o padrão da janela."); }
        var d = DeValores(v, avisos);
        d.Id = "r:" + p.Marca;
        return d;
    }

    /// <summary>A folha do PP-1 gerada com os valores da janela.</summary>
    public static ResultadoTemplate Gerar(DadosPilarJanela d, ConfiguracaoArmadura cfg = null) =>
        new TemplatePilarPreMoldado().Gerar(Valores(d), cfg ?? new ConfiguracaoArmadura());
}
