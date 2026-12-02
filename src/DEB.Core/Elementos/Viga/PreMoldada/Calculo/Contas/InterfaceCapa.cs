using DEB.Core.Normas.Verificacao;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>Cisalhamento na interface entre a viga pré-moldada e o concreto moldado no local (NBR 9062, 6.3.3), superfície áspera.</summary>
public static class InterfaceCapa
{
    /// <summary>Tensão solicitante: τsd = Fmd/(av·b) (kN/cm²), com av do momento nulo ao máximo.</summary>
    public static double TensaoSolicitante(double fmd, double av, double b) => fmd / (av * b);

    /// <summary>fctd do concreto mais fraco (kN/cm²): 0,7·fctm/γc, com fck em MPa.</summary>
    public static double Fctd(double fck, double gamaC) => 0.7 * TabelasNbr.Fctm(fck) / 10 / gamaC;

    /// <summary>βs e βc da Tabela 10 para a taxa As/(b·s) em %: interpolação entre 0,2 % e 0,5 %.</summary>
    public static (double Bs, double Bc) Beta(double rhoPct) =>
        rhoPct <= 0.2 ? (0, 0.3) : rhoPct >= 0.5 ? (0.9, 0.6) : (0.9 * (rhoPct - 0.2) / 0.3, 0.3 + 0.3 * (rhoPct - 0.2) / 0.3);

    /// <summary>τRd = βs·As·fyd/(b·s) + βc·fctd (kN/cm²), com As (cm²) atravessando a interface a cada s (cm).</summary>
    public static double TensaoResistente(double asAtravessa, double b, double s, double fyd, double fctd)
    {
        var (bs, bc) = Beta(asAtravessa / (b * s) * 100);
        return bs * asAtravessa * fyd / (b * s) + bc * fctd;
    }

    /// <summary>Teto da tensão na interface: 0,25·fcd.</summary>
    public static double Limite(double fcd) => 0.25 * fcd;
}
