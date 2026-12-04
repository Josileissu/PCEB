using System.Collections.Generic;

namespace DEB.Core.Elementos.Pilar.Janela;

/// <summary>Pilares de exemplo da janela (demonstração e testes): um de galpão em balanço e um de dois pavimentos travado.</summary>
public static class ExemplosJanelaPilar
{
    public static List<DadosPilarJanela> Pilares() => new List<DadosPilarJanela> { Galpao(), Pavimentos() };

    /// <summary>Pilar de galpão: 50 × 50, 10 m acima do cálice, vigas articuladas (balanço), reação excêntrica no consolo, vento em x e y e ponte rolante.</summary>
    public static DadosPilarJanela Galpao()
    {
        var d = new DadosPilarJanela { Id = "P1", Nome = "P1", Quantidade = 4, Tipologia = TipologiaPilar.Galpao, B = 50, H = 50, Comprimento = 1080, Embutimento = 80,
                                       PhiL = 20, Nx = 4, Ny = 4, PhiT = 6.3, St = 15, Fck = 40 };
        d.Niveis.Add(new NivelPilar { Nome = "cobertura", Cota = 1080 });
        d.Niveis.Add(new NivelPilar { Nome = "viga de fechamento", Cota = 640 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga de cobertura", Cota = 1080, Caso = CasoCargaPilar.G, N = 120, Ey = 12 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga de cobertura", Cota = 1080, Caso = CasoCargaPilar.Q, N = 35, Ey = 12 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga de fechamento", Cota = 640, Caso = CasoCargaPilar.G, N = 25, Ex = 20 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "vento", Cota = 1080, Caso = CasoCargaPilar.VentoX, Hx = 6 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "vento", Cota = 640, Caso = CasoCargaPilar.VentoX, Hx = 7 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "vento", Cota = 1080, Caso = CasoCargaPilar.VentoY, Hy = 4 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "vento", Cota = 640, Caso = CasoCargaPilar.VentoY, Hy = 5 });
        // ponte rolante de 10 t (calculada pela NBR 8800 anexo B): trilho a 700 cm do pé, na face +x, a 45 cm do eixo do pilar
        d.Ponte = PonteRolanteJanela.Calculada; d.PonteCota = 700; d.PonteFace = 3; d.PonteExc = 45;
        Estribos(d);
        return d;
    }

    /// <summary>Pilar de dois pavimentos: 30 × 50, laje intermediária travando em y e mola em x, topo travado nas duas direções.</summary>
    public static DadosPilarJanela Pavimentos()
    {
        var d = new DadosPilarJanela { Id = "P2", Nome = "P2", Quantidade = 2, Tipologia = TipologiaPilar.Edificio, B = 30, H = 50, Comprimento = 960, Embutimento = 60,
                                       PhiL = 20, Nx = 2, Ny = 4, PhiT = 6.3, St = 20, Fck = 40 };
        d.Niveis.Add(new NivelPilar { Nome = "1º piso", Cota = 510, TravX = TravamentoPilar.Mola, KX = 30, TravY = TravamentoPilar.Fixo });
        d.Niveis.Add(new NivelPilar { Nome = "cobertura", Cota = 960, TravX = TravamentoPilar.Fixo, TravY = TravamentoPilar.Fixo });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga V3", Cota = 510, Caso = CasoCargaPilar.G, N = 380, Ex = 27 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga V3", Cota = 510, Caso = CasoCargaPilar.Q, N = 160, Ex = 27 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga V8", Cota = 960, Caso = CasoCargaPilar.G, N = 220, Ex = 27 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "viga V8", Cota = 960, Caso = CasoCargaPilar.Q, N = 60, Ex = 27 });
        d.Cargas.Add(new CargaPilarJanela { Nome = "vento", Cota = 510, Caso = CasoCargaPilar.VentoX, Hx = 12 });
        Estribos(d);
        // zona no nível do 1º piso (viga apoiada): 30 cm abaixo e acima, mais densa
        d.Trrf = 60;
        d.Zonas.Add(new ZonaEstriboJanela { Nome = "1º piso", Ref = "1º piso", De = -30, Ate = 30, PhiT = 8, S = 10, Suplementar = d.SupCorrente });
        // consolo de topo da viga V8 (excentricidade 27 cm na face +x de 30 cm: a = 12 cm), trapezoidal do catálogo
        if (ConsolosPilarJanela.Catalogo.Count > 2)
            d.Consolos.Add(new ConsoloJanela { Tipo = ConsolosPilarJanela.Catalogo[2].Nome, Faces = "3", Cota = 960, Desl = 0 });
        return d;
    }

    /// <summary>Zonas padrão (base e topo) e o suplementar mínimo do trecho corrente.</summary>
    private static void Estribos(DadosPilarJanela d)
    {
        d.SupCorrente = EstribosPilarJanela.SuplementarMinimo(d, d.PhiT);
        d.Zonas.AddRange(EstribosPilarJanela.Padrao(d));
    }
}
