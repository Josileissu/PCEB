using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Elementos.Viga.PreMoldada.Calculo;

/// <summary>
/// Rigidez secante à flexão negativa da ligação viga-pilar com armadura de continuidade no local (NBR 9062:2017, 5.1.2.10 e Tabela 1)
/// e o fator de restrição αR que ela dá (5.1.2.3). D76 (05/12/2026), opção (a) da D73-g: o programa só confere — o αR da análise
/// continua dado de entrada; a conta mostra o αR que a armadura proposta na capa dá contra o adotado.
/// Unidades: As em cm², d, La, Lef em cm, ϕ em mm, Es em kN/cm², (EI)sec em kN·cm²; Rsec em kN·cm/rad.
/// </summary>
public static class RigidezLigacaoNegativa
{
    /// <summary>Módulo de elasticidade do aço passivo (NBR 6118, 8.3.5), kN/cm².</summary>
    public const double Es = 21000;

    /// <summary>Uma tipologia da Tabela 1: k, Led = n·ϕ (+ La) e, na 4, o αR fixo.</summary>
    public sealed class Tipologia
    {
        public string Id { get; set; } = "";
        public string Rotulo { get; set; } = "";
        public double K { get; set; }
        /// <summary>Led = NPhi·ϕ + (SomaLa ? La : 0).</summary>
        public double NPhi { get; set; }
        public bool SomaLa { get; set; } = true;
        /// <summary>Tipologia 4: αR = 0,85 direto (atendendo 5.1.2.8), sem a conta do Rsec.</summary>
        public double? AlfaRFixo { get; set; }
    }

    /// <summary>Tabela 1 da NBR 9062:2017 (a 6 em duas linhas: continuidade com bainha grauteada ou com luvas).</summary>
    public static readonly IReadOnlyList<Tipologia> Tipologias = new[]
    {
        new Tipologia { Id = "1", Rotulo = "Tipologia 1 — bainha corrugada no pilar, junta horizontal grauteada ou neoprene com chumbador", K = 0.75, NPhi = 25 },
        new Tipologia { Id = "2", Rotulo = "Tipologia 2 — bainha corrugada no pilar, positiva por chapas soldadas", K = 1.0, NPhi = 20 },
        new Tipologia { Id = "3", Rotulo = "Tipologia 3 — luvas rosqueadas, junta horizontal grauteada ou neoprene com chumbador", K = 0.75, NPhi = 30 },
        new Tipologia { Id = "4", Rotulo = "Tipologia 4 — luvas rosqueadas, positiva por chapas soldadas (αR = 0,85)", AlfaRFixo = 0.85 },
        new Tipologia { Id = "5", Rotulo = "Tipologia 5 — luvas rosqueadas, positiva por dispositivo parafusado no pilar", K = 0.85, NPhi = 30 },
        new Tipologia { Id = "6B", Rotulo = "Tipologia 6 — consolo metálico embutido, continuidade com bainha grauteada", K = 0.75, NPhi = 25, SomaLa = false },
        new Tipologia { Id = "6L", Rotulo = "Tipologia 6 — consolo metálico embutido, continuidade com luvas rosqueadas", K = 0.75, NPhi = 30, SomaLa = false },
    };

    /// <summary>A tipologia pelo id ("1"…"5", "6B", "6L"); null = não conferir.</summary>
    public static Tipologia Achar(string id) =>
        string.IsNullOrWhiteSpace(id) ? null : Tipologias.FirstOrDefault(t => string.Equals(t.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Resultado da conta de uma ponta.</summary>
    public sealed class Conta
    {
        public Tipologia Tipologia { get; set; }
        public double Led { get; set; }
        public double Rsec { get; set; }
        public double AlfaR { get; set; }
    }

    /// <summary>
    /// Led (cm), Rsec = k·As·Es·d²/Led (kN·cm/rad) e αR = [1 + 3·(EI)sec/(Rsec·Lef)]⁻¹. Na tipologia 4, αR = 0,85 e Rsec pelo αR.
    /// </summary>
    public static Conta Calcular(Tipologia t, double asCm2, double dCm, double phiMm, double laCm, double eiSec, double lef)
    {
        if (t == null) throw new ArgumentNullException(nameof(t));
        if (t.AlfaRFixo is double af)
            return new Conta { Tipologia = t, AlfaR = af, Rsec = AnaliseViga.RsecPorAlfaR(af, eiSec, lef) };
        double led = t.NPhi * phiMm / 10 + (t.SomaLa ? Math.Max(0, laCm) : 0);
        if (!(asCm2 > 0) || !(dCm > 0) || !(led > 0) || !(eiSec > 0) || !(lef > 0)) return new Conta { Tipologia = t, Led = led };
        double rsec = t.K * asCm2 * Es * dCm * dCm / led;
        return new Conta { Tipologia = t, Led = led, Rsec = rsec, AlfaR = 1 / (1 + 3 * eiSec / (rsec * lef)) };
    }
}
