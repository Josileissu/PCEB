#if AUTOCAD
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Autodesk.Windows;
using DEB.Cad.Infra;

namespace DEB.Cad.Paleta;

/// <summary>
/// Aba "PCEB" na ribbon do AutoCAD (D78, pedido do engenheiro em 05/12/2026), montada pelo plugin ao carregar — sem arquivo de menu
/// (CUIX) para instalar. Os painéis e botões vêm de <see cref="CatalogoComandos"/> (a lista do painel de comandos ARMCOMANDOS): botão
/// grande para o principal de cada painel, os outros pequenos em colunas de três, e listas (▾) para os comandos agrupados. Cada botão
/// só chama o comando ARM* (pelo mesmo caminho do painel de comandos: cancela o comando em andamento antes). GstarCAD e ZWCAD: depois.
/// </summary>
internal static class RibbonPceb
{
    public const string IdAba = "PCEB_ABA";
    private static bool _iniciado;

    /// <summary>Monta a aba quando a ribbon existir; refaz se o espaço de trabalho trocar (a ribbon é recriada).</summary>
    public static void Iniciar()
    {
        if (_iniciado) return;
        _iniciado = true;
        if (ComponentManager.Ribbon != null) Garantir();
        else ComponentManager.ItemInitialized += AoIniciarItem;
        CadApp.SystemVariableChanged += (s, e) =>
        {
            if (string.Equals(e.Name, "WSCURRENT", StringComparison.OrdinalIgnoreCase)) Garantir();
        };
    }

    private static void AoIniciarItem(object sender, RibbonItemEventArgs e)
    {
        if (ComponentManager.Ribbon == null) return;
        ComponentManager.ItemInitialized -= AoIniciarItem;
        Garantir();
    }

    /// <summary>A aba do PCEB na ribbon (null = ainda não montada ou ribbon fechada).</summary>
    public static RibbonTab Aba => ComponentManager.Ribbon?.Tabs.FirstOrDefault(t => t.Id == IdAba);

    /// <summary>Acrescenta a aba, se ainda não está lá. Falha não derruba o CAD: só vai para o log.</summary>
    public static void Garantir()
    {
        try
        {
            var r = ComponentManager.Ribbon;
            if (r == null || Aba != null) return;
            r.Tabs.Add(MontarAba());
            Log.Info("Ribbon: aba PCEB montada.");
        }
        catch (Exception ex) { Log.Erro("Ribbon", ex); }
    }

    private static readonly ICommand Manipulador = new ExecutarComando();

    private static RibbonTab MontarAba()
    {
        var aba = new RibbonTab { Title = "PCEB", Id = IdAba };
        int n = 0;
        foreach (var g in CatalogoComandos.Grupos)
        {
            var src = new RibbonPanelSource { Title = g.Titulo, Id = "PCEB_PAINEL_" + (++n) };
            foreach (var b in g.Botoes.Where(x => x.Grande)) src.Items.Add(Botao(b, true));
            // os pequenos, na ordem: soltos e listas (a lista entra onde aparece o 1º botão dela)
            var itens = new List<RibbonItem>();
            var listas = new HashSet<string>();
            foreach (var b in g.Botoes.Where(x => !x.Grande))
            {
                if (b.Lista.Length == 0) { itens.Add(Botao(b, false)); continue; }
                if (!listas.Add(b.Lista)) continue;
                itens.Add(Lista(b.Lista, g.Botoes.Where(x => x.Lista == b.Lista).ToList()));
            }
            // colunas de até três itens
            for (int i = 0; i < itens.Count; i += 3)
            {
                var col = new RibbonRowPanel();
                for (int k = i; k < Math.Min(i + 3, itens.Count); k++)
                {
                    if (k > i) col.Items.Add(new RibbonRowBreak());
                    col.Items.Add(itens[k]);
                }
                src.Items.Add(col);
            }
            aba.Panels.Add(new RibbonPanel { Source = src });
        }
        return aba;
    }

    private static RibbonToolTip Dica(BotaoComando b) => new RibbonToolTip { Title = b.Rotulo, Content = b.Dica, Command = b.Cmd };

    private static RibbonButton Botao(BotaoComando b, bool grande)
    {
        var bt = new RibbonButton
        {
            Text = b.Rotulo,
            Id = "PCEB_" + b.Cmd,
            ShowText = true,
            ShowImage = true,
            Image = IconesPceb.Icone(b.Cmd, 16),
            LargeImage = IconesPceb.Icone(b.Cmd, 32),
            Size = grande ? RibbonItemSize.Large : RibbonItemSize.Standard,
            Orientation = grande ? System.Windows.Controls.Orientation.Vertical : System.Windows.Controls.Orientation.Horizontal,
            CommandHandler = Manipulador,
            CommandParameter = b.Cmd,
            ToolTip = Dica(b),
        };
        return bt;
    }

    private static RibbonSplitButton Lista(string nome, List<BotaoComando> botoes)
    {
        var sb = new RibbonSplitButton
        {
            Text = nome,
            Id = "PCEB_LISTA_" + nome,
            ShowText = true,
            ShowImage = true,
            Image = IconesPceb.Icone(botoes[0].Cmd, 16),
            LargeImage = IconesPceb.Icone(botoes[0].Cmd, 32),
            Size = RibbonItemSize.Standard,
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            IsSplit = false,                       // o clique abre a lista; nenhum comando "padrão" escondido
            IsSynchronizedWithCurrentItem = false, // o botão continua com o nome da lista
            ListImageSize = RibbonImageSize.Standard,
            CommandHandler = Manipulador,
        };
        foreach (var b in botoes) sb.Items.Add(Botao(b, false));
        return sb;
    }

    /// <summary>Contagem para o autoteste: botões de comando (soltos e dentro das listas) e listas, na aba montada.</summary>
    public static (int Botoes, int Listas, List<string> Comandos) Contar()
    {
        var cmds = new List<string>(); int listas = 0;
        void Item(RibbonItem it)
        {
            switch (it)
            {
                case RibbonSplitButton sb: listas++; foreach (var x in sb.Items) Item(x); break;
                case RibbonRowPanel rp: foreach (var x in rp.Items) Item(x); break;
                case RibbonButton b when b.CommandParameter is string c: cmds.Add(c); break;
            }
        }
        var aba = Aba;
        if (aba != null) foreach (var p in aba.Panels) foreach (var it in p.Source.Items) Item(it);
        return (cmds.Count, listas, cmds);
    }

    /// <summary>O clique: o parâmetro é o comando (string) ou o próprio botão (item de lista).</summary>
    private sealed class ExecutarComando : ICommand
    {
#pragma warning disable CS0067 // o ICommand pede o evento; o botão fica sempre habilitado
        public event EventHandler CanExecuteChanged;
#pragma warning restore CS0067
        public bool CanExecute(object parameter) => true;

        public void Execute(object parameter)
        {
            string cmd = parameter as string ?? (parameter as RibbonCommandItem)?.CommandParameter as string;
            if (string.IsNullOrEmpty(cmd)) return;
            PainelComandos.Executar(cmd);
        }
    }
}
#endif
