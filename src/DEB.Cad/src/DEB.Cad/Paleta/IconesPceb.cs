#if AUTOCAD || GSTARCAD
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

namespace DEB.Cad.Paleta;

/// <summary>
/// Ícones dos comandos do PCEB (D78): vetoriais (WPF), desenhados aqui — sem arquivos de imagem —, na identidade PCEB: quadrado verde
/// mata com o desenho em branco e o elemento principal em ipê; um selo ipê no canto diz a ação (inserir, atualizar, bloquear…).
/// Grade de 32 × 32; o tamanho pequeno (16) é o mesmo desenho, com traço um pouco mais grosso.
/// </summary>
internal static class IconesPceb
{
    private static readonly Color Mata = Color.FromRgb(0x12, 0x3a, 0x2c), Ipe = Color.FromRgb(0xe3, 0xa9, 0x2b),
        Branco = Color.FromRgb(0xf4, 0xf1, 0xe8);

    // partes do desenho: 'w' traço branco, 'y' traço ipê, 'm' traço mata, 'W' preenchido branco, 'Y' preenchido ipê,
    // 'C' preenchido branco translúcido (concreto), 'L' preenchido mata translúcido (lente), 'T' texto branco centrado
    private sealed class Desenho
    {
        public readonly List<(char Tipo, string Caminho)> Partes = new List<(char, string)>();
        public string Selo = "";
        public Desenho P(char tipo, string caminho) { Partes.Add((tipo, caminho)); return this; }
        public Desenho S(string selo) { Selo = selo; return this; }
        public Desenho Copia(string selo) { var d = new Desenho { Selo = selo }; d.Partes.AddRange(Partes); return d; }
    }

    private static Desenho D() => new Desenho();

    // bases reaproveitadas
    private static Desenho Tabela() => D().P('w', "M6,8 L26,8 L26,24 L6,24 Z M6,13 L26,13 M13,8 L13,24 M6,18.5 L26,18.5");
    private static Desenho Documento() => D().P('w', "M9,5 L20,5 L25,10 L25,27 L9,27 Z M20,5 L20,10 L25,10").P('y', "M12,15 L22,15 M12,19 L22,19 M12,23 L18,23");
    private static Desenho Viga() => D().P('y', "M5,12 L27,12 L27,18 L5,18 Z").P('w', "M8,18 L6,23 L10,23 Z M24,18 L22,23 L26,23 Z");
    private static Desenho Corte() => D().P('w', "M8,16 L24,16").P('y', "M6,9 L6,23 M26,9 L26,23").P('Y', "M6,9 L11,9 L6,13 Z M26,23 L21,23 L26,19 Z");

    private static readonly Dictionary<string, Desenho> Desenhos = new Dictionary<string, Desenho>
    {
        // barras
        ["ARMBARRA"] = D().P('y', "M8,10 L8,22 L24,22 L24,10"),
        ["ARMCONVERTER"] = D().P('w', "M5,10 L12,10 M11,16 L17,16 M15,14 L17,16 L15,18").P('y', "M21,9 L21,23 L27,23"),
        ["ARMRECONHECER"] = D().P('w', "M19,13 A6,6 0 1 1 7,13 A6,6 0 1 1 19,13 M17.5,17.5 L25,25").P('y', "M10,13 L16,13"),
        ["ARMOFFSET"] = D().P('w', "M7,25 L7,7 L25,7").P('y', "M12,25 L12,12 L25,12"),
        ["ARMPROP"] = D().P('w', "M14,9 L25,9 M14,16 L25,16 M14,23 L25,23").P('y', "M7,9 L10,9 M7,16 L10,16 M7,23 L10,23"),
        ["ARMEDITSEG"] = D().P('y', "M5,23 L16,11 L27,23").P('W', "M13.5,8.5 L18.5,8.5 L18.5,13.5 L13.5,13.5 Z"),
        ["ARMRECOTA"] = D().P('y', "M6,21 L26,21").P('w', "M6,12 L26,12 M6,8.5 L6,15.5 M26,8.5 L26,15.5"),
        ["ARMREBATER"] = D().P('y', "M8,25 L8,11 L15,11").P('w', "M18,9 A9,9 0 0 1 25,18 M22,16.5 L25,19 L27.5,15.5"),
        ["ARMDIVIDIR"] = D().P('y', "M5,13 L19,13 M13,19 L27,19").P('w', "M13,9 L13,23 M19,9 L19,23"),
        ["ARMPOLILINHA"] = D().P('y', "M5,9 L5,23 L11,23").P('w', "M14,16 L20,16 M18,14 L20,16 L18,18 M22,9 L22,23 L28,23"),
        ["ARMTEXTOPADRAO"] = D().P('w', "M7,8 L19,8 M13,8 L13,24").P('y', "M17,17 L26,17 M17,21 L26,21 M17,25 L23,25"),
        // estribos, treliças, telas
        ["ARMESTRIBO"] = D().P('y', "M9,7 L23,7 L23,25 L9,25 Z M9,7 L14,12 M9,7 L14,7"),
        ["ARMESTRIBOREP"] = D().P('y', "M7,8 L7,24 M13,8 L13,24 M19,8 L19,24 M25,8 L25,24").P('w', "M5,27 L27,27"),
        ["ARMTRELICA"] = D().P('w', "M5,22 L27,22 M5,10 L27,10").P('y', "M5,22 L9,10 L13,22 L17,10 L21,22 L25,10"),
        ["ARMTELA"] = D().P('w', "M6,10 L26,10 M6,16 L26,16 M6,22 L26,22").P('y', "M10,6 L10,26 M16,6 L16,26 M22,6 L22,26"),
        // faixas e cortes
        ["ARMFAIXAORT"] = D().P('y', "M7,7 L7,25 M11.5,7 L11.5,25 M16,7 L16,25").P('w', "M22,9 L22,23 M20,9 L24,9 M20,23 L24,23"),
        ["ARMFAIXAALI"] = D().P('y', "M6,14 L14,6 M10,20 L18,12 M14,26 L22,18").P('w', "M21,27 L27,21 M19.5,25.5 L22.5,28.5 M25.5,19.5 L28.5,22.5"),
        ["ARMCORTECOTAORT"] = Corte().P('w', "M10,26 L22,26 M10,24 L10,28 M22,24 L22,28"),
        ["ARMCORTECOTAALI"] = Corte().P('w', "M9,27 L23,23"),
        ["ARMCORTECHAMADA"] = Corte().P('w', "M16,16 L20,26 L26,26"),
        ["ARMCORTECHAMADAARCO"] = D().P('w', "M7,23 A11,11 0 0 1 25,23").P('y', "M5,10 L5,25 M27,10 L27,25"),
        ["ARMCHAMADA"] = D().P('w', "M8,24 L16,12 L26,12 M17,8 L26,8").P('Y', "M5.5,21.5 L10.5,21.5 L10.5,26.5 L5.5,26.5 Z"),
        ["ARMINDICACAO"] = D().P('w', "M8,24 L22,10 M15,10 L22,10 L22,17").P('y', "M6,27 L14,27"),
        // relação do aço
        ["ARMRAINSERIR"] = Tabela().S("mais"),
        ["ARMRAATUALIZAR"] = Tabela().S("atualizar"),
        ["ARMRAPARCIAL"] = Tabela().S("menos"),
        ["ARMRAASSOCIAR"] = Tabela().S("ligar"),
        ["ARMRABLOQUEAR"] = Tabela().S("cadeado"),
        ["ARMCORTEDOBRA"] = D().P('y', "M6,22 L6,9 L17,9 L23,15").P('w', "M11,25 L26,25 M11,20 L19,20 M22,20 L26,20"),
        // detalhamentos
        ["ARMTEMPLATE"] = Documento(),
        ["ARMDETCRIAR"] = D().P('w', "M7,7 L23,7 L23,23 L7,23 Z").P('y', "M11,11 L19,11 L19,19 L11,19 Z").S("mais"),
        ["ARMDETGERENCIAR"] = D().P('w', "M12,8 L26,8 M12,14 L26,14 M12,20 L26,20 M12,26 L26,26").P('Y', "M5,6 L9,6 L9,10 L5,10 Z M5,12 L9,12 L9,16 L5,16 Z M5,18 L9,18 L9,22 L5,22 Z M5,24 L9,24 L9,28 L5,28 Z"),
        ["ARMCONSOLOS"] = D().P('w', "M9,4 L9,28 M17,4 L17,13 M17,22 L17,28").P('y', "M17,13 L26,13 L26,17 L17,22"),
        // um dente de verdade, com o G da Gerber escondido na coroa
        ["ARMDENTES"] = D().P('W', "M8.5,9 Q8.5,4.5 12,4.5 Q14.2,4.5 16,6 Q17.8,4.5 20,4.5 Q23.5,4.5 23.5,9 Q23.5,14 21.8,17 L20.8,25.5 Q20.2,28 18.7,25.8 L16.9,19.6 Q16,18 15.1,19.6 L13.3,25.8 Q11.8,28 11.2,25.5 L10.2,17 Q8.5,14 8.5,9 Z")
                           .P('m', "M18.6,8.6 A3,3 0 1 0 19,11.4 L16.6,11.4"),
        // chapa embutida na face do concreto, com os pinos de ancoragem dentro da peça
        ["ARMINSERTOS"] = D().P('C', "M4,12 L28,12 L28,28 L4,28 Z").P('w', "M4,12 L28,12")
                             .P('Y', "M8.5,9 L23.5,9 L23.5,12.5 L8.5,12.5 Z M10,21 L14,21 L14,23.5 L10,23.5 Z M18,21 L22,21 L22,23.5 L18,23.5 Z")
                             .P('y', "M12,12.5 L12,21.5 M20,12.5 L20,21.5"),
        ["ARMRESERVATORIO"] = D().P('w', "M6,8 L6,26 L26,26 L26,8").P('y', "M6,15 Q11,12 16,15 T26,15"),
        ["ARMTEMPLATEIMPORTAR"] = Documento().S("baixar"),
        ["ARMTEMPLATEEXPORTAR"] = Documento().S("subir"),
        // vigas e pilares
        ["ARMVIGAJANELA"] = D().P('w', "M4,6 L28,6 L28,26 L4,26 Z M4,10 L28,10").P('y', "M8,16 L24,16 L24,21 L8,21 Z"),
        // a lupa analisando a viga (a viga atrás, o diagrama visto pela lente)
        ["ARMVIGAANALISE"] = D().P('y', "M3,7 L25,7 L25,12 L3,12 Z").P('w', "M5,12 L3.5,16 L6.5,16 Z")
                                .P('L', "M25.5,17 A7,7 0 1 1 11.5,17 A7,7 0 1 1 25.5,17 Z").P('w', "M25.5,17 A7,7 0 1 1 11.5,17 A7,7 0 1 1 25.5,17 M23.5,22.5 L28.5,27.5")
                                .P('w', "M14,16 Q18.5,23.5 23,16"),
        ["ARMVIGAATUALIZAR"] = Viga().S("atualizar"),
        ["ARMVIGACOPIAR"] = Viga().S("copiar"),
        ["ARMPILARJANELA"] = D().P('w', "M4,6 L28,6 L28,26 L4,26 Z M4,10 L28,10").P('y', "M14,13 L18,13 L18,26 L14,26 Z M18,16 L22,16 L18,19"),
        // geral
        ["ARMCONFIG"] = D().P('w', "M16,4.5 L16,9 M16,23 L16,27.5 M4.5,16 L9,16 M23,16 L27.5,16 M7.9,7.9 L11,11 M21,21 L24.1,24.1 M7.9,24.1 L11,21 M21,11 L24.1,7.9")
                           .P('y', "M22,16 A6,6 0 1 1 10,16 A6,6 0 1 1 22,16"),
        ["ARMPALETA"] = D().P('w', "M8,5 L24,5 L24,27 L8,27 Z M8,9 L24,9").P('y', "M11,14 L21,14 M11,18 L21,18 M11,22 L17,22"),
        ["ARMPALETARAPIDA"] = D().P('w', "M13,10 L27,10 L27,24 L13,24 Z").P('y', "M16,15 L24,15 M16,19 L22,19").P('W', "M4,4 L8.5,15 L10,11 L14,9.5 Z"),
        ["ARMUNIDADES"] = D().P('w', "M4,12 L28,12 L28,20 L4,20 Z").P('y', "M8,12 L8,16 M12,12 L12,15 M16,12 L16,16 M20,12 L20,15 M24,12 L24,16"),
        ["ARMLAYERS"] = D().P('y', "M16,5 L27,11 L16,17 L5,11 Z").P('w', "M5,16 L16,22 L27,16 M5,21 L16,27 L27,21"),
        ["ARMIMPORTARCAD"] = Documento().S("baixar"),
        ["ARMIMPORTARPECAS"] = D().P('y', "M5,9 L21,9 L21,14 L5,14 Z").P('w', "M8,14 L8,25 M18,14 L18,25").S("baixar"),
        ["ARMPDFLOTE"] = D().P('T', "pdf"),
        ["ARMACEITES"] = Documento().S("visto"),
        ["ARMQUADROVERIF"] = Tabela().S("visto"),
        ["ARMSOBRE"] = D().P('y', "M27,16 A11,11 0 1 1 5,16 A11,11 0 1 1 27,16").P('w', "M16,14 L16,23").P('W', "M14.5,8.5 L17.5,8.5 L17.5,11.5 L14.5,11.5 Z"),
    };

    // selos: símbolo em mata sobre o círculo ipê do canto (centro 24,24)
    private static readonly Dictionary<string, string> Selos = new Dictionary<string, string>
    {
        ["mais"] = "M24,20.5 L24,27.5 M20.5,24 L27.5,24",
        ["menos"] = "M20.5,24 L27.5,24",
        ["atualizar"] = "M27.2,24 A3.2,3.2 0 1 1 24,20.8 M23.2,19.3 L24.6,20.8 L23.2,22.3",
        ["cadeado"] = "M21.3,23.3 L26.7,23.3 L26.7,27.3 L21.3,27.3 Z M22.6,23.3 L22.6,21.8 A1.4,1.4 0 0 1 25.4,21.8 L25.4,23.3",
        ["ligar"] = "M21,27 L27,21 M20.6,24.4 L19.8,25.2 A1.9,1.9 0 0 0 22.8,28.2 L23.6,27.4 M24.4,20.6 L25.2,19.8 A1.9,1.9 0 0 1 28.2,22.8 L27.4,23.6",
        ["baixar"] = "M24,20 L24,27.5 M21,24.8 L24,27.8 L27,24.8",
        ["subir"] = "M24,28 L24,20.5 M21,23.2 L24,20.2 L27,23.2",
        ["copiar"] = "M20.8,22.6 L25,22.6 L25,27.4 L20.8,27.4 Z M23,20.6 L27.2,20.6 L27.2,25.2",
        ["visto"] = "M20.8,24.2 L23.2,26.6 L27.4,21.6",
    };

    private static readonly Dictionary<(string, int), ImageSource> Cache = new Dictionary<(string, int), ImageSource>();

    /// <summary>O ícone do comando no tamanho pedido (16 ou 32); comando sem desenho → o quadrado com as iniciais não existe: volta o da Barra.</summary>
    public static ImageSource Icone(string cmd, int px)
    {
        if (Cache.TryGetValue((cmd, px), out var img)) return img;
        if (!Desenhos.TryGetValue(cmd ?? "", out var d)) d = Desenhos["ARMBARRA"];
        double traco = px <= 16 ? 2.7 : 2.2;
        var g = new DrawingGroup();
        // fundo transparente 32 × 32 (fixa os limites) e o quadrado mata
        g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 32, 32))));
        g.Children.Add(new GeometryDrawing(new SolidColorBrush(Mata), null, new RectangleGeometry(new Rect(1, 1, 30, 30), 5, 5)));
        Pen Caneta(Color c, double w) => new Pen(new SolidColorBrush(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        foreach (var (tipo, caminho) in d.Partes)
        {
            var geo = tipo == 'T' ? Texto(caminho) : Geometry.Parse(caminho);
            switch (tipo)
            {
                case 'w': g.Children.Add(new GeometryDrawing(null, Caneta(Branco, traco), geo)); break;
                case 'y': g.Children.Add(new GeometryDrawing(null, Caneta(Ipe, traco), geo)); break;
                case 'W': g.Children.Add(new GeometryDrawing(new SolidColorBrush(Branco), null, geo)); break;
                case 'Y': g.Children.Add(new GeometryDrawing(new SolidColorBrush(Ipe), null, geo)); break;
                case 'm': g.Children.Add(new GeometryDrawing(null, Caneta(Mata, traco), geo)); break;
                case 'C': g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(70, Branco.R, Branco.G, Branco.B)), null, geo)); break;
                case 'L': g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(200, Mata.R, Mata.G, Mata.B)), null, geo)); break;
                case 'T': g.Children.Add(new GeometryDrawing(new SolidColorBrush(Branco), null, geo)); break;
            }
        }
        if (d.Selo.Length > 0 && Selos.TryGetValue(d.Selo, out var selo))
        {
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Ipe), new Pen(new SolidColorBrush(Mata), 1.4), new EllipseGeometry(new Point(24, 24), 6.8, 6.8)));
            g.Children.Add(new GeometryDrawing(null, Caneta(Mata, px <= 16 ? 2.0 : 1.6), Geometry.Parse(selo)));
        }
        g.Transform = new ScaleTransform(px / 32.0, px / 32.0);
        var di = new DrawingImage(g);
        di.Freeze();
        Cache[(cmd, px)] = di;
        return di;
    }

    /// <summary>O ícone em PNG (fundo transparente), para o menu da ribbon do GstarCAD — lá a ribbon só aceita arquivo de imagem.</summary>
    public static byte[] Png(string cmd, int px)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawImage(Icone(cmd, px), new Rect(0, 0, px, px));
        var bmp = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new System.IO.MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Texto em negrito, centrado no quadrado (ex.: "pdf").</summary>
    private static Geometry Texto(string texto)
    {
        var ft = new FormattedText(texto, System.Globalization.CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 15, Brushes.White, 1.0);
        var geo = ft.BuildGeometry(new Point(0, 0));
        var b = geo.Bounds;
        geo.Transform = new TranslateTransform(16 - (b.Left + b.Width / 2), 16 - (b.Top + b.Height / 2));
        return geo;
    }

    /// <summary>Comandos com desenho próprio (o autoteste confere que todo botão do catálogo tem o seu).</summary>
    public static bool TemDesenho(string cmd) => Desenhos.ContainsKey(cmd ?? "");
}
#endif
