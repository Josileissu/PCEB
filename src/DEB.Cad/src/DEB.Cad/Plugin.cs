using System;
using System.IO;
using DEB.Cad.Barra;
using DEB.Cad.Infra;
using DEB.Cad.Overrules;
using DEB.Core.Configuracao;

[assembly: Rt.ExtensionApplication(typeof(DEB.Cad.Plugin))]
[assembly: Rt.CommandClass(typeof(DEB.Cad.Comandos))]

namespace DEB.Cad;

/// <summary>Entrada do plugin: carrega a configuração, registra o Overrule e liga o sincronizador.</summary>
public sealed class Plugin : Rt.IExtensionApplication
{
    public static ConfiguracaoArmadura Config { get; private set; } = new ConfiguracaoArmadura();

    public static string CaminhoConfig => Path.Combine(Log.PastaDados, "config.json");

    public static string Versao => typeof(Plugin).Assembly.GetName().Version.ToString(3);

    public void Initialize()
    {
        try
        {
            Demo.Iniciar();
            Pdf.Pdf24.RestaurarPendente(); // ARMPDFLOTE interrompido (CAD fechado no meio): devolve a configuração da PDF24
            Pdf.PlotadorPdf.GarantirPcebAoCarregar(); // PCEB.ctb na pasta de estilos antes da 1ª leitura da lista (o CAD guarda a lista)
            try { Layers.GarantirArquivo(); } catch (Exception ex) { Log.Erro("layers.csv", ex); }
            RecarregarConfig();
            // templates de elementos (docs/TEMPLATES.md)
            Core.Motor.CatalogoTemplates.Registrar(new Core.Elementos.Fundacao.BaseReservatorio.TemplateBaseReservatorio());
            Core.Motor.CatalogoTemplates.Registrar(new Core.Elementos.Pilar.PreMoldado.TemplatePilarPreMoldado());
            Core.Motor.CatalogoTemplates.Registrar(new Core.Elementos.Reservatorio.TemplateReservatorio());
            // blocos pelo motor de detalhamento (2026-11-07): mesma janela e modelos do template antigo; perfil e receita do
            // usuário em %AppData%\PCEB\Perfis e \Receitas (sem arquivo = fábrica); origem gravada no detalhamento
            // blocos: uma entrada por número de estacas e variante (pedido do usuário, 2026-11-08)
            foreach (var bv in Core.Motor.Fundacoes.TemplateBlocoVariante.Todas(
                         Core.Motor.Perfis.RepositorioPerfis.PastaPadrao(), Core.Motor.Receitas.RepositorioReceitas.PastaPadrao()))
                Core.Motor.CatalogoTemplates.Registrar(bv);
            Core.Motor.CatalogoTemplates.Registrar(new Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada());
            // modelos dos templates (PADRÃO + elementos salvos): carregados a cada abertura do GstarCAD
            try { ModelosTemplates.Carregar(); } catch (Exception ex) { Log.Erro("Modelos dos templates", ex); }
            DesenhoArmadura.Registrar();
            var dm = CadApp.DocumentManager;
            foreach (Document d in dm) Sincronizador.Anexar(d);
            dm.DocumentCreated += (s, e) => Sincronizador.Anexar(e.Document);
            dm.DocumentToBeDestroyed += (s, e) => Sincronizador.Desanexar(e.Document);
            Log.Info($"Plugin {Versao} carregado.");
            dm.MdiActiveDocument?.Editor.WriteMessage(
                $"\nArmadura {Versao} carregado. Comandos: ARMBARRA, ARMCONVERTER, ARMPALETA, ARMPROP, ARMEDITSEG, " +
                "ARMRAINSERIR, ARMRAATUALIZAR, ARMCONFIG, ARMSOBRE.\n");
            if (Demo.Ativa)
                dm.MdiActiveDocument?.Editor.WriteMessage("\n" + (Demo.Expirada ? Demo.Mensagem : Demo.TextoRestante) + "\n");
#if GSTARCAD
            // sugestões da linha de comando (AUTOCOMPLETE) do GstarCAD: lista fixa em alias.pgc
            try
            {
                int novos = Autocompletar.Garantir();
                if (novos > 0)
                    dm.MdiActiveDocument?.Editor.WriteMessage(
                        $"\nArmadura: {novos} comando(s) incluído(s) nas sugestões da linha de comando — valem a partir da próxima abertura do GstarCAD.\n");
            }
            catch (Exception ex) { Log.Erro("Autocompletar", ex); }
#endif
            if (Config.MostrarPaleta)
            {
                try { Paleta.PaletaArmadura.Mostrar(); }
                catch (Exception ex) { Log.Erro("Abrir paleta", ex); }
            }
            if (Config.MostrarComandos)
            {
                try { Paleta.PainelComandos.Mostrar(); }
                catch (Exception ex) { Log.Erro("Abrir paleta de comandos", ex); }
            }
#if AUTOCAD
            // aba PCEB na ribbon (D78): montada pelo plugin, sem CUIX
            try { Paleta.RibbonPceb.Iniciar(); }
            catch (Exception ex) { Log.Erro("Ribbon", ex); }
#elif GSTARCAD
            // aba PCEB na ribbon (D78): o GstarCAD só aceita arquivo de menu — o plugin gera e carrega o dele
            if (Config.MostrarRibbon) Paleta.RibbonCuix.Garantir();
#endif
        }
        catch (Exception ex)
        {
            Log.Erro("Initialize", ex);
        }
    }

    public void Terminate()
    {
        try
        {
            DesenhoArmadura.Remover();
            Sincronizador.DesanexarTodos();
            SalvarConfig();
        }
        catch (Exception ex) { Log.Erro("Terminate", ex); }
    }

    public static void RecarregarConfig()
    {
        ConfigDesenho.Versao++;
        Config = ConfiguracaoArmadura.Carregar(CaminhoConfig, aviso =>
        {
            Log.Info(aviso);
            CadApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n" + aviso);
        });
        ConfigDesenho.EsquecerTodos(); // relê as configurações dos desenhos com os correntes novos
        // catálogo de consolos padrão do template do pilar pré-moldado (ARMCONSOLOS)
        Core.Elementos.Pilar.PreMoldado.TemplatePilarPreMoldado.Catalogo = Config.Consolos;
        Core.Elementos.Pilar.PreMoldado.TemplatePilarPreMoldado.CatalogoInsertos = Config.Insertos;
        Core.Elementos.Viga.PreMoldada.TemplateVigaPreMoldada.CatalogoDentes = Config.Dentes; // ARMDENTES
    }

    public static void SalvarConfig()
    {
        ConfigDesenho.Versao++;   // as cópias com as unidades de cada desenho são refeitas
        try { Config.Salvar(CaminhoConfig); }
        catch (Exception ex) { Log.Erro("SalvarConfig", ex); }
    }
}
