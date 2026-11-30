using System;
using System.Collections.Generic;
using DEB.Core.Configuracao;
using DEB.Core.Documentacao;
using DEB.Core.Motor;
using DEB.Core.Motor.Entrada;
using DEB.Core.Motor.Fundacoes;
using DEB.Core.Motor.Perfis;
using DEB.Core.Motor.Prancha;

namespace DEB.Core.Elementos.Fundacao.Bloco;

/// <summary>
/// Prévia do bloco sobre estacas (D26): elemento → motor → modelo → prancha. A prévia e o resultado saem do mesmo modelo;
/// a interface (Revit/CAD) apenas mostra e aplica. Avisos de validação não bloqueiam.
/// </summary>
public sealed class PreviaBlocoEstacas
{
    public ElementoBloco Elemento { get; private set; }
    public ModeloArmadura Modelo { get; private set; }
    public ResultadoTemplate Resultado { get; private set; }
    public List<string> Avisos { get; } = new List<string>();

    /// <summary>Fluxo da janela do template: valores → elemento + sobreposições do perfil → motor → prancha.</summary>
    public PreviaBlocoEstacas(ValoresTemplate valores, ConfiguracaoArmadura cfg)
    {
        if (valores == null) throw new ArgumentNullException(nameof(valores));

        var perfil = PerfisFabrica.Obter(PerfisFabrica.IdBlocoPadrao) ?? new PerfilDetalhamento();
        var elemento = ConversorBloco.DeValores(valores, out var sobreposicoes);
        sobreposicoes.AplicarEm(perfil);
        Iniciar(elemento, perfil, cfg);
    }

    /// <summary>Fluxo direto sobre o elemento já convertido; perfil nulo = perfil de fábrica.</summary>
    public PreviaBlocoEstacas(ElementoBloco elemento, PerfilDetalhamento perfil, ConfiguracaoArmadura cfg)
    {
        Iniciar(elemento ?? new ElementoBloco(), perfil ?? PerfisFabrica.Obter(PerfisFabrica.IdBlocoPadrao), cfg);
    }

    private void Iniciar(ElementoBloco elemento, PerfilDetalhamento perfil, ConfiguracaoArmadura cfg)
    {
        Elemento = elemento;
        perfil ??= new PerfilDetalhamento { TipoElemento = ElementoBloco.TipoId };
        cfg ??= new ConfiguracaoArmadura();

        var motor = new MotorBlocoEstacas(cfg);
        Modelo = motor.Gerar(Elemento, perfil, new List<Sobrescrita>());

        foreach (var a in Modelo.Avisos)
            if (!Avisos.Contains(a)) Avisos.Add(a);

        var gerador = new GeradorPrancha(cfg);
        Resultado = gerador.Gerar(Elemento, Modelo, perfil);

        foreach (var a in Resultado.Avisos)
            if (!Avisos.Contains(a)) Avisos.Add(a);
    }

    /// <summary>True quando o modelo e a prancha foram gerados (avisos de validação não bloqueiam).</summary>
    public bool Valido => Elemento != null && Modelo != null && Resultado != null;

    /// <summary>Avisos de validação do modelo (geometria, cálice e NBR 9062), sem repetir os da prancha.</summary>
    public IReadOnlyList<string> Validar() => Modelo?.Avisos ?? new List<string>();
}
