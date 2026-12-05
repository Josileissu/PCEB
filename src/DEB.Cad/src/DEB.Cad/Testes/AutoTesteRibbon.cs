#if AUTOCAD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DEB.Cad.Infra;
using DEB.Cad.Paleta;

[assembly: Rt.CommandClass(typeof(DEB.Cad.Testes.AutoTesteRibbon))]

namespace DEB.Cad.Testes;

/// <summary>
/// Autoteste da aba PCEB da ribbon (D78), numa instância NOVA do AutoCAD: todo botão do catálogo chama um comando que existe e tem
/// ícone próprio; a aba montada tem todos os botões e as listas; um clique (o manipulador do botão ARMPALETA) executa o comando — duas
/// vezes, para a paleta voltar como estava. Salva a captura da janela (ribbon_pceb.png) e a folha dos ícones (ribbon_icones.png)
/// ao lado do DWG de saída. Uso: tools\autoteste_autocad.ps1 -Comando ARMTESTERIBBON.
/// </summary>
public sealed class AutoTesteRibbon
{
    private static readonly StringBuilder Rel = new StringBuilder();
    private static int _ok, _falhas;
    private static bool _paletaAntes;

    private static void Checar(bool cond, string descricao)
    {
        if (cond) _ok++; else _falhas++;
        Rel.AppendLine((cond ? "[OK]    " : "[FALHA] ") + descricao);
    }

    private static void Gravar(string fase)
    {
        Directory.CreateDirectory(Log.PastaLogs);
        File.WriteAllText(Path.Combine(Log.PastaLogs, "autoteste.txt"),
            $"Autoteste da ribbon {DateTime.Now:yyyy-MM-dd HH:mm:ss} ({fase}) — {_ok} ok, {_falhas} falha(s)\r\n" + Rel, Encoding.UTF8);
    }

    private static string PastaSaida()
    {
        string s = Environment.GetEnvironmentVariable("ARM_AUTOTESTE_SAIDA");
        return string.IsNullOrEmpty(s) ? Log.PastaLogs : Path.GetDirectoryName(s);
    }

    [Rt.CommandMethod("ARMTESTERIBBON")]
    public void Ribbon() => Comandos.Executar("ARMTESTERIBBON", (doc, ed, db, cfg) =>
    {
        if (AppDomain.CurrentDomain.GetData("PCEB.ARMTESTERIBBON") != null) return;
        AppDomain.CurrentDomain.SetData("PCEB.ARMTESTERIBBON", true);
        Rel.Clear(); _ok = _falhas = 0;

        // 1. o catálogo: comandos que existem e ícones próprios
        var definidos = new HashSet<string>(typeof(AutoTesteRibbon).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            .SelectMany(m => m.GetCustomAttributes<Rt.CommandMethodAttribute>())
            .Select(a => a.GlobalName), StringComparer.OrdinalIgnoreCase);
        var todos = CatalogoComandos.Todos.ToList();
        var semComando = todos.Where(b => !definidos.Contains(b.Cmd)).Select(b => b.Cmd).ToList();
        Checar(semComando.Count == 0, $"{todos.Count} botões no catálogo, todos com comando registrado" + (semComando.Count > 0 ? ": faltam " + string.Join(", ", semComando) : ""));
        var semIcone = todos.Where(b => !IconesPceb.TemDesenho(b.Cmd)).Select(b => b.Cmd).ToList();
        Checar(semIcone.Count == 0, "todos com ícone próprio" + (semIcone.Count > 0 ? ": faltam " + string.Join(", ", semIcone) : ""));
        var repetidos = todos.GroupBy(b => b.Cmd).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Checar(repetidos.Count == 0, "nenhum comando repetido" + (repetidos.Count > 0 ? ": " + string.Join(", ", repetidos) : ""));
        Checar(CatalogoComandos.Grupos.All(g => g.Botoes.Count(b => b.Grande) == 1), "um botão grande por painel");

        // 2. a aba
        RibbonPceb.Garantir();
        var aba = RibbonPceb.Aba;
        Checar(aba != null, "aba PCEB na ribbon" + (Autodesk.Windows.ComponentManager.Ribbon == null ? " (ribbon fechada nesta instância)" : ""));
        if (aba != null)
        {
            var (botoes, listas, cmds) = RibbonPceb.Contar();
            int listasEsperadas = CatalogoComandos.Grupos.Sum(g => g.Botoes.Where(b => b.Lista.Length > 0).Select(b => b.Lista).Distinct().Count());
            Checar(botoes == todos.Count && cmds.OrderBy(x => x).SequenceEqual(todos.Select(b => b.Cmd).OrderBy(x => x)),
                $"aba com os {todos.Count} botões do catálogo ({botoes} montados)");
            Checar(listas == listasEsperadas, $"{listas} listas (▾), esperadas {listasEsperadas}");
            Checar(aba.Panels.Count == CatalogoComandos.Grupos.Count, $"{aba.Panels.Count} painéis: {string.Join(", ", aba.Panels.Select(p => p.Source.Title))}");
            aba.IsActive = true;
        }
        SalvarIcones(Path.Combine(PastaSaida(), "ribbon_icones.png"));
        Checar(File.Exists(Path.Combine(PastaSaida(), "ribbon_icones.png")), "folha dos ícones salva (ribbon_icones.png)");

        // 3. o clique: o manipulador do botão ARMPALETA (o mesmo caminho do clique do mouse)
        _paletaAntes = PaletaArmadura.Visivel;
        Clicar("ARMPALETA");
        Gravar("antes do clique");
        Depois(2500, () =>
        {
            Checar(PaletaArmadura.Visivel != _paletaAntes, $"clique no botão Paleta prop. executou o ARMPALETA (paleta {(_paletaAntes ? "fechou" : "abriu")})");
            Clicar("ARMPALETA");
            Depois(2500, () =>
            {
                Checar(PaletaArmadura.Visivel == _paletaAntes, "2º clique devolveu a paleta como estava");
                string png = Path.Combine(PastaSaida(), "ribbon_pceb.png");
                try { CapturarJanela(CadApp.MainWindow.Handle, png); } catch (Exception ex) { Log.Erro("captura da ribbon", ex); }
                Checar(File.Exists(png) && new FileInfo(png).Length > 20000, "captura da janela com a aba PCEB (ribbon_pceb.png)");
                Gravar("fim");
                Log.Info($"autoteste: ARMTESTERIBBON fim ({_ok} ok, {_falhas} falha(s))");
                CadApp.DocumentManager.MdiActiveDocument?.SendStringToExecute("ARMTESTEFIM\n", true, false, true);
            });
        });
    }, suspender: false);

    private static void Clicar(string cmd)
    {
        var bt = Botao(cmd);
        if (bt?.CommandHandler == null) { Checar(false, $"botão {cmd} na aba"); return; }
        bt.CommandHandler.Execute(bt.CommandParameter);
    }

    private static Autodesk.Windows.RibbonButton Botao(string cmd)
    {
        Autodesk.Windows.RibbonButton achado = null;
        void Item(Autodesk.Windows.RibbonItem it)
        {
            if (achado != null) return;
            switch (it)
            {
                case Autodesk.Windows.RibbonSplitButton sb: foreach (var x in sb.Items) Item(x); break;
                case Autodesk.Windows.RibbonRowPanel rp: foreach (var x in rp.Items) Item(x); break;
                case Autodesk.Windows.RibbonButton b when (b.CommandParameter as string) == cmd: achado = b; break;
            }
        }
        var aba = RibbonPceb.Aba;
        if (aba != null) foreach (var p in aba.Panels) foreach (var it in p.Source.Items) Item(it);
        return achado;
    }

    private static void Depois(int ms, Action acao)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (s, e) =>
        {
            t.Stop();
            try { acao(); } catch (Exception ex) { Checar(false, "passo do autoteste: " + ex.Message); Gravar("erro"); }
        };
        t.Start();
    }

    /// <summary>Folha com os ícones (32 e 16 px, ampliados 2×) e o comando de cada um, para conferir o desenho.</summary>
    private static void SalvarIcones(string arq)
    {
        var todos = CatalogoComandos.Todos.ToList();
        const int col = 4, w = 300, h = 84, esc = 2;
        int linhas = (todos.Count + col - 1) / col;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, col * w, linhas * h));
            var fonte = new Typeface("Segoe UI");
            for (int i = 0; i < todos.Count; i++)
            {
                double x = i % col * w + 8, y = i / col * h + 8;
                dc.DrawImage(IconesPceb.Icone(todos[i].Cmd, 32), new Rect(x, y, 32 * esc, 32 * esc));
                dc.DrawImage(IconesPceb.Icone(todos[i].Cmd, 16), new Rect(x + 72, y + 16, 16 * esc, 16 * esc));
                var ft = new FormattedText($"{todos[i].Rotulo}\n{todos[i].Cmd}", System.Globalization.CultureInfo.InvariantCulture,
                    System.Windows.FlowDirection.LeftToRight, fonte, 13, Brushes.Black, 1.0);
                dc.DrawText(ft, new Point(x + 112, y + 14));
            }
        }
        var bmp = new RenderTargetBitmap(col * w, linhas * h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(arq));
        using var fs = File.Create(arq);
        enc.Save(fs);
    }

    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Retangulo r);
    [StructLayout(LayoutKind.Sequential)] private struct Retangulo { public int L, T, R, B; }

    /// <summary>A janela do AutoCAD por PrintWindow (sem mexer no mouse nem na tela do usuário).</summary>
    private static void CapturarJanela(IntPtr hwnd, string arq)
    {
        GetWindowRect(hwnd, out var r);
        int w = r.R - r.L, h = r.B - r.T;
        using var bmp = new System.Drawing.Bitmap(w, h);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            IntPtr hdc = g.GetHdc();
            try { PrintWindow(hwnd, hdc, 2); } finally { g.ReleaseHdc(hdc); }
        }
        bmp.Save(arq, System.Drawing.Imaging.ImageFormat.Png);
    }
}
#endif
