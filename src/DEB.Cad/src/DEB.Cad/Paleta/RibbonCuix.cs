#if GSTARCAD
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text;
using DEB.Cad.Infra;

namespace DEB.Cad.Paleta;

/// <summary>
/// Aba "PCEB" na ribbon do GstarCAD (D78). O GstarCAD não tem a API de ribbon do AutoCAD (<c>Autodesk.Windows</c>): a ribbon dele só
/// aceita arquivo de menu. O plugin então GERA um menu parcial (<c>%AppData%\PCEB\DEB.Cad\ribbon\pceb.cuix</c>) a partir de
/// <see cref="CatalogoComandos"/> — os mesmos painéis, botões e listas (▾) da aba do AutoCAD, com os ícones de <see cref="IconesPceb"/>
/// gravados dentro do arquivo — e o carrega como grupo de menus "PCEB". A cada build nova do plugin o arquivo é refeito e recarregado.
/// O GstarCAD anota o menu parcial no menu principal do perfil (gcad.cuix: a linha do arquivo e a aba no espaço de trabalho) e por
/// isso a aba volta sozinha nas aberturas seguintes; antes da 1ª carga fica uma cópia do menu principal (<c>.antes_pceb</c>).
/// Um CUIX é um zip de partes XML; sondado no GstarCAD 2021 em 07/12/2026.
/// </summary>
internal static class RibbonCuix
{
    public const string Grupo = "PCEB";
    public const string IdAba = "PCEB_ABA";

    public static string Caminho => Path.Combine(Log.PastaDados, "ribbon", "pceb.cuix");

    // a build do plugin que gerou o arquivo (o catálogo e os ícones só mudam com ela): evita desenhar os ícones a cada abertura
    private static string CaminhoBuild => Caminho + ".build";

    /// <summary>Gera o menu (se a build mudou) e carrega o grupo, se ainda não está carregado. Falha não derruba o CAD: vai para o log.</summary>
    public static void Garantir()
    {
        try
        {
            string build = typeof(RibbonCuix).Module.ModuleVersionId.ToString();
            bool emDia = File.Exists(Caminho) && File.Exists(CaminhoBuild) && File.ReadAllText(CaminhoBuild).Trim() == build;
            object grupos = Grupos();
            object grupo = Achar(grupos);
            if (grupo != null && emDia) return;
            if (grupo != null) Chamar(grupo, "Unload");
            if (!emDia)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Caminho));
                File.WriteAllBytes(Caminho, Gerar());
                File.WriteAllText(CaminhoBuild, build);
            }
            GuardarMenuPrincipal();
            Chamar(grupos, "Load", Caminho);
            Log.Info($"Ribbon: aba PCEB carregada ({Caminho}{(emDia ? "" : ", arquivo refeito")}).");
        }
        catch (Exception ex) { Log.Erro("Ribbon", (ex as TargetInvocationException)?.InnerException ?? ex); }
    }

    /// <summary>
    /// Retira a aba (ARMRIBBON): descarrega o grupo de menus — o GstarCAD tira a referência dele do menu principal do perfil — e apaga
    /// o arquivo gerado. Sem o plugin (desinstalado) basta o arquivo não existir: o GstarCAD ignora o menu parcial que não acha.
    /// </summary>
    public static void Remover()
    {
        try
        {
            object grupo = Achar(Grupos());
            if (grupo != null) Chamar(grupo, "Unload");
            foreach (var arq in new[] { Caminho, CaminhoBuild })
                if (File.Exists(arq)) File.Delete(arq);
            Log.Info("Ribbon: aba PCEB retirada.");
        }
        catch (Exception ex) { Log.Erro("Ribbon: retirar", (ex as TargetInvocationException)?.InnerException ?? ex); }
    }

    /// <summary>O grupo de menus PCEB está carregado no GstarCAD?</summary>
    public static bool Carregado
    {
        get
        {
            try { return Achar(Grupos()) != null; }
            catch { return false; }
        }
    }

    // ---- COM (MenuGroups), por reflexão: sem a biblioteca de tipos do GstarCAD ----

    private static object Grupos() => Ler(CadApp.AcadApplication, "MenuGroups");

    private static object Achar(object grupos)
    {
        int n = Convert.ToInt32(Ler(grupos, "Count"));
        for (int i = 0; i < n; i++)
        {
            object g = Chamar(grupos, "Item", i);
            if (string.Equals(Ler(g, "Name") as string, Grupo, StringComparison.OrdinalIgnoreCase)) return g;
        }
        return null;
    }

    private static object Ler(object o, string propriedade) =>
        o.GetType().InvokeMember(propriedade, BindingFlags.GetProperty, null, o, null);

    private static object Chamar(object o, string metodo, params object[] args) =>
        o.GetType().InvokeMember(metodo, BindingFlags.InvokeMethod | BindingFlags.GetProperty, null, o, args);

    /// <summary>Cópia do menu principal do perfil antes da 1ª carga (a carga acrescenta nele a referência do menu parcial).</summary>
    private static void GuardarMenuPrincipal()
    {
        try
        {
            string menu = Convert.ToString(CadApp.GetSystemVariable("MENUNAME"));
            if (string.IsNullOrEmpty(menu)) return;
            if (!File.Exists(menu)) menu += ".cuix";
            string copia = menu + ".antes_pceb";
            if (File.Exists(menu) && !File.Exists(copia)) File.Copy(menu, copia);
        }
        catch (Exception ex) { Log.Erro("Ribbon: cópia do menu principal", ex); }
    }

    // ---- o arquivo ----

    private const string Cab = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n";
    private const string Ns = "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"";
    private const string Rev = "<ModifiedRev MajorVersion=\"19\" MinorVersion=\"0\" UserVersion=\"1\"/>";

    // raízes que o GstarCAD espera achar no pacote, vazias aqui (só a ribbon e os comandos dela têm conteúdo)
    private static readonly string[] Vazias =
    {
        "AcceleratorRoot", "OverrideRoot", "MouseButtonRoot", "PopMenuRoot", "ToolbarRoot", "DoubleClickRoot", "QuickPropertiesRoot",
        "RolloverTooltipRoot", "QuickAccessToolbarRoot", "ToolPanelRoot", "PanelSetRoot", "ScreenMenuRoot", "ImageMenuRoot",
        "TabletMenuRoot", "DigitizerButtonRoot", "LSPFiles",
    };

    private static string X(string s) => SecurityElement.Escape(s ?? "");

    /// <summary>Nome do ícone do comando dentro do arquivo (o GstarCAD acha a imagem pelo nome, na raiz do pacote).</summary>
    public static string NomeIcone(string cmd, int px) => $"pceb_{cmd.ToLowerInvariant()}_{px}.png";

    /// <summary>O conteúdo do menu parcial: as partes XML e os ícones (16 e 32 px) de todos os comandos do catálogo.</summary>
    public static byte[] Gerar()
    {
        var partes = new List<(string Nome, byte[] Dados)>();
        void Xml(string nome, string texto) => partes.Add((nome, new UTF8Encoding(false).GetBytes(texto)));

        Xml("Header.cui", Cab + $"<CustSection {Ns}>\n  <FileVersion MajorVersion=\"0\" MinorVersion=\"6\" IncrementalVersion=\"1\" UserVersion=\"0\" />\n" +
            "  <Header>\n    <CommonConfiguration>\n      <CommonItems>\n        <ModifiedRev MajorVersion=\"18\" MinorVersion=\"0\" UserVersion=\"0\" />\n" +
            "      </CommonItems>\n    </CommonConfiguration>\n  </Header>\n</CustSection>\n");
        Xml("WorkspaceRoot.cui", Cab + $"<WorkspaceRoot {Ns}>\n  <WorkspaceConfigRoot />\n</WorkspaceRoot>\n");
        Xml("MenuGroup.cui", Macros());
        Xml("RibbonRoot.cui", Ribbon());
        foreach (var raiz in Vazias) Xml(raiz + ".cui", Cab + $"<{raiz} {Ns} />\n");

        var cui = partes.Select(p => p.Nome).ToList();
        const string data = "2026-12-07T00:00:00.0000000-03:00";
        Xml("Menu_Package_Info.xml", Cab + "<MenuPackageParts>\n" +
            string.Concat(cui.Concat(new[] { "Menu_Package_Info.xml" }).Select(n => $"  <PartData PartData_Name=\"/{n}\" PartData_Modified=\"{data}\" />\n")) +
            "</MenuPackageParts>\n");
        Xml("[Content_Types].xml", Cab + "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"cui\" ContentType=\"text/xml\" /><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\" />" +
            "<Default Extension=\"xml\" ContentType=\"text/xml\" /></Types>");
        Xml("_rels/.rels", Cab + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            string.Concat(cui.Select((n, i) => $"<Relationship Type=\"CUI\" Target=\"/{n}\" Id=\"R{i + 1:x16}\" />")) + "</Relationships>");

        foreach (var b in CatalogoComandos.Todos)
            foreach (int px in new[] { 16, 32 })
                partes.Add((NomeIcone(b.Cmd, px), IconesPceb.Png(b.Cmd, px)));

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var (nome, dados) in partes)
            {
                var e = zip.CreateEntry(nome, CompressionLevel.Optimal);
                using var s = e.Open();
                s.Write(dados, 0, dados.Length);
            }
        return ms.ToArray();
    }

    /// <summary>Os comandos: um macro por botão (cancela o comando em andamento e chama o ARM*), com a dica e os ícones.</summary>
    private static string Macros()
    {
        var sb = new StringBuilder(Cab).Append($"<MenuGroup {Ns} Name=\"{Grupo}\" DisplayName=\"{Grupo}\">\n  <MacroGroup Name=\"PcebMacros\" Citizen=\"A\">\n");
        foreach (var b in CatalogoComandos.Todos)
            sb.Append($"    <MenuMacro UID=\"PCEB_MM_{b.Cmd}\">\n      <Macro type=\"Any\">\n")
              .Append("        <Revision MajorVersion=\"16\" MinorVersion=\"2\" UserVersion=\"0\" />\n        <ModifiedRev MajorVersion=\"18\" MinorVersion=\"0\" UserVersion=\"0\" />\n")
              .Append($"        <Name xlate=\"true\" UID=\"PCEB_XN_{b.Cmd}\">{X(b.Rotulo)}</Name>\n        <Command>^C^C{b.Cmd}</Command>\n")
              .Append($"        <HelpString xlate=\"true\" UID=\"PCEB_XH_{b.Cmd}\">{X(b.Dica)}</HelpString>\n")
              .Append($"        <SmallImage Name=\"{NomeIcone(b.Cmd, 16)}\" />\n        <LargeImage Name=\"{NomeIcone(b.Cmd, 32)}\" />\n      </Macro>\n    </MenuMacro>\n");
        return sb.Append("  </MacroGroup>\n</MenuGroup>\n").ToString();
    }

    /// <summary>
    /// A aba: um painel por grupo do catálogo, com o botão grande e os outros em colunas de três — soltos ou em lista (▾), que entra
    /// onde aparece o 1º botão dela (a mesma arrumação da aba do AutoCAD, <c>RibbonPceb</c>).
    /// </summary>
    private static string Ribbon()
    {
        string Botao(BotaoComando b, bool grande) =>
            $"<RibbonCommandButton UID=\"PCEB_RB_{b.Cmd}\" Id=\"AcRibbonCommandButton\" Text=\"{X(b.Rotulo)}\" ButtonStyle=\"{(grande ? "LargeWithText" : "SmallWithText")}\" " +
            $"MenuMacroID=\"PCEB_MM_{b.Cmd}\" KeyTip=\"\"><TooltipTitle xlate=\"true\" UID=\"PCEB_XT_{b.Cmd}\">{X(b.Rotulo)}</TooltipTitle>{Rev}</RibbonCommandButton>";

        var paineis = new StringBuilder();
        var refs = new StringBuilder();
        int n = 0;
        foreach (var g in CatalogoComandos.Grupos)
        {
            n++;
            var itens = new List<string>();
            var listas = new HashSet<string>();
            foreach (var b in g.Botoes.Where(x => !x.Grande))
            {
                if (b.Lista.Length == 0) { itens.Add(Botao(b, false)); continue; }
                if (!listas.Add(b.Lista)) continue;
                var daLista = g.Botoes.Where(x => x.Lista == b.Lista).ToList();
                // DropDownNoFollow: o clique abre a lista e o botão continua com o nome e o ícone da lista (o do 1º comando)
                itens.Add($"<RibbonSplitButton UID=\"PCEB_SB_{n}_{listas.Count}\" Id=\"AcRibbonSplitButton\" Text=\"{X(b.Lista)}\" KeyTip=\"\" " +
                    $"SmallImage=\"{NomeIcone(daLista[0].Cmd, 16)}\" LargeImage=\"{NomeIcone(daLista[0].Cmd, 32)}\" Behavior=\"DropDownNoFollow\" " +
                    $"ListStyle=\"IconText\" ButtonStyle=\"SmallWithText\" Grouping=\"false\">{Rev}{string.Concat(daLista.Select(x => Botao(x, false)))}</RibbonSplitButton>");
            }
            paineis.Append($"    <RibbonPanelSource UID=\"PCEB_PAINEL_{n}\" Text=\"{X(g.Titulo)}\" HiddenInEditor=\"false\" KeyTip=\"\">\n      {Rev}\n")
                   .Append($"      <Name xlate=\"true\" UID=\"PCEB_XP_{n}\">{X(g.Titulo)}</Name>\n      <RibbonRow UID=\"PCEB_RW_{n}\">{Rev}\n");
            foreach (var b in g.Botoes.Where(x => x.Grande)) paineis.Append("        ").Append(Botao(b, true)).Append('\n');
            for (int i = 0; i < itens.Count; i += 3)
            {
                paineis.Append($"        <RibbonRowPanel UID=\"PCEB_RP_{n}_{i / 3 + 1}\" ResizeStyle=\"None\" ResizePriority=\"100\" TopJustify=\"True\">{Rev}\n");
                for (int k = i; k < Math.Min(i + 3, itens.Count); k++)
                    paineis.Append($"          <RibbonRow UID=\"PCEB_RW_{n}_{k + 1}\">{Rev}{itens[k]}</RibbonRow>\n");
                paineis.Append("        </RibbonRowPanel>\n");
            }
            paineis.Append("      </RibbonRow>\n    </RibbonPanelSource>\n");
            refs.Append($"      <RibbonPanelSourceReference UID=\"PCEB_REF_{n}\" PanelId=\"PCEB_PAINEL_{n}\" ResizeStyle=\"Default\">{Rev}</RibbonPanelSourceReference>\n");
        }
        return Cab + $"<RibbonRoot>\n  <RibbonPanelSourceCollection {Ns}>\n{paineis}  </RibbonPanelSourceCollection>\n  <RibbonTabSourceCollection>\n" +
            $"    <RibbonTabSource Text=\"PCEB\" UID=\"{IdAba}\" KeyTip=\"\" WorkspaceBehavior=\"AddTabOnly\">\n      {Rev}\n" +
            $"      <Name xlate=\"true\" UID=\"PCEB_XA\">PCEB</Name>\n{refs}    </RibbonTabSource>\n  </RibbonTabSourceCollection>\n  <RibbonTabSelectors/>\n</RibbonRoot>\n";
    }
}
#endif
