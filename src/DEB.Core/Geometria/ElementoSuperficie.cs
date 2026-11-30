using System;
using System.Collections.Generic;
using System.Linq;

namespace DEB.Core.Geometria;

/// <summary>
/// Elemento de superfície genérico (laje, painel, chapa, parede): contorno em planta, espessura e aberturas. A geometria
/// genérica (D28) trata a peça como superfície + espessura; a paginação e as armaduras são aplicadas sobre ela.
/// </summary>
public sealed class ElementoSuperficie
{
    /// <summary>Contorno em planta (anti-horário), em cm.</summary>
    public List<(double X, double Y)> Contorno { get; set; } = new List<(double, double)>();
    /// <summary>Aberturas (furos, shafts), cada uma com seu contorno.</summary>
    public List<List<(double X, double Y)>> Aberturas { get; set; } = new List<List<(double, double)>>();
    /// <summary>Espessura (cm).</summary>
    public double Espessura { get; set; }

    /// <summary>Área líquida (cm²): contorno menos aberturas.</summary>
    public double Area()
    {
        double a = AreaPoligono(Contorno);
        foreach (var ab in Aberturas) a -= AreaPoligono(ab);
        return Math.Max(0, a);
    }

    /// <summary>Perímetro do contorno (cm).</summary>
    public double Perimetro() => PerimetroPoligono(Contorno);

    /// <summary>Volume (m³): área líquida × espessura.</summary>
    public double Volume() => Area() * Espessura / 1e6;

    private static double AreaPoligono(List<(double X, double Y)> p)
    {
        if (p == null || p.Count < 3) return 0;
        double s = 0;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            s += (p[j].X + p[i].X) * (p[j].Y - p[i].Y);
        return Math.Abs(s) / 2;
    }

    private static double PerimetroPoligono(List<(double X, double Y)> p)
    {
        if (p == null || p.Count < 2) return 0;
        double s = 0;
        for (int i = 0; i < p.Count; i++)
        {
            var a = p[i]; var b = p[(i + 1) % p.Count];
            s += Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        }
        return s;
    }
}

/// <summary>
/// Sólido extrudado genérico (bloco, fundação, muro): base (superfície) extrudada na altura. A geometria genérica (D28)
/// trata a peça como base + altura; os detalhes são features sobre ela.
/// </summary>
public sealed class SolidoExtrudado
{
    public ElementoSuperficie Base { get; set; }
    public double Altura { get; set; }

    /// <summary>Volume (m³): área da base × altura.</summary>
    public double Volume() => (Base?.Area() ?? 0) * Altura / 1e6;
}
