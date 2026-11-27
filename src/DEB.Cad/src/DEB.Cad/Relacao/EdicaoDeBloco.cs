using System;
using System.Collections.Generic;
using System.Linq;
using DEB.Cad.Infra;

namespace DEB.Cad.Relacao;

/// <summary>
/// Bloco em edição no editor de bloco (BEDIT) ou no lugar (REFEDIT). Nesse modo a atualização automática da RA (REGEN,
/// QSAVE…) trata só o bloco em edição (pedido do usuário, 27/11/2026): números e descrições só das barras dele e só as
/// relações do aço que o listam (RA parcial do bloco ou de um bloco que o contém, regra de <see cref="ServicoRA.Escopo"/>).
/// <para>Como cada CAD guarda o que está em edição (conferido no GstarCAD 2021, 27/11/2026):</para>
/// <list type="bullet">
/// <item>Editor de bloco, BLOCKEDITOR = 1. GstarCAD: o espaço atual continua sendo o *Model_Space, que passa a ter CÓPIAS
/// do conteúdo do bloco; o modelo de verdade vai para um bloco anônimo (*U) sem inserções até o BCLOSE. O bloco é achado
/// pelo GUID das barras (as cópias mantêm o GUID; ver o Sincronizador). AutoCAD: o espaço atual é a própria definição.</item>
/// <item>REFEDIT, REFEDITNAME = nome do bloco. O conjunto de trabalho vira cópias no espaço atual (a definição continua com
/// as originais até o REFCLOSE). A API da transação longa é interna no GstarCAD 2021: as cópias são achadas pelo GUID.</item>
/// </list>
/// As cópias entram no lugar do conteúdo da definição na coleta da RA, para a numeração e as quantidades saírem como ficarão
/// depois de salvar o bloco.
/// </summary>
internal sealed class EdicaoDeBloco
{
    /// <summary>"editor de bloco" ou "REFEDIT".</summary>
    public string Modo = "";
    /// <summary>Nome da definição em edição ("" = não identificado: a RA não é atualizada).</summary>
    public string Bloco = "";
    /// <summary>A definição (BTR) em edição.</summary>
    public ObjectId Definicao = ObjectId.Null;
    /// <summary>Entidades do espaço atual que são o conteúdo em edição do bloco (vazio = o conteúdo é a própria definição).</summary>
    public HashSet<ObjectId> Conteudo = new HashSet<ObjectId>();
    /// <summary>Entidades da definição que têm cópia em <see cref="Conteudo"/> (não entram na coleta).</summary>
    public HashSet<ObjectId> Substituidas = new HashSet<ObjectId>();
    /// <summary>Editor de bloco do GstarCAD: a definição inteira é substituída pelo <see cref="Conteudo"/>.</summary>
    public bool SubstituiTudo;
    /// <summary>Editor de bloco do GstarCAD: o modelo de verdade guardado num bloco anônimo (visitado como um layout).</summary>
    public List<ObjectId> RaizesExtras = new List<ObjectId>();

    public bool Identificado => !Definicao.IsNull;
    public string Descricao => Identificado ? $"{Modo} {Bloco}" : $"{Modo}, bloco não identificado";

    /// <summary>A barra é do bloco em edição (pode ser escrita)?</summary>
    public bool Contem(Entity e) => Conteudo.Count > 0 ? Conteudo.Contains(e.ObjectId) : e.OwnerId == Definicao;

    private static object Variavel(string nome)
    {
        try { return CadApp.GetSystemVariable(nome); }
        catch (Exception) { return null; } // variável que o CAD não conhece
    }

    /// <summary>Barras (id → GUID) de uma definição ou espaço.</summary>
    private static Dictionary<ObjectId, Guid> Barras(Transaction tr, BlockTableRecord btr)
    {
        var r = new Dictionary<ObjectId, Guid>();
        foreach (ObjectId id in btr)
            if (id.ObjectClass.IsDerivedFrom(Rt.RXClass.GetClass(typeof(Polyline)))
                && tr.GetObject(id, OpenMode.ForRead) is Polyline pl && XDataCad.LerBarra(pl) is { } d)
                r[id] = d.Id;
        return r;
    }

    /// <summary>O bloco em edição, ou null fora desses modos.</summary>
    public static EdicaoDeBloco Detectar(Document doc, Transaction tr) => Detectar(doc.Database, tr);

    /// <summary>O bloco em edição no desenho (o ativo: as variáveis BLOCKEDITOR e REFEDITNAME são dele), ou null fora desses modos.</summary>
    public static EdicaoDeBloco Detectar(Database db, Transaction tr)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        var esp = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
        if (Convert.ToInt32(Variavel("BLOCKEDITOR") ?? 0) != 0)
        {
            var r = new EdicaoDeBloco { Modo = "editor de bloco" };
            if (!esp.IsLayout)
            {
                r.Bloco = esp.Name;
                r.Definicao = esp.ObjectId;
                return r;
            }
            // GstarCAD: cópias no modelo; a definição é a que tem as barras com os mesmos GUIDs
            var guids = new HashSet<Guid>(Barras(tr, esp).Values);
            int melhor = 0;
            var anonimos = new List<BlockTableRecord>();
            foreach (ObjectId bid in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                if (btr.IsLayout || btr.IsFromExternalReference || btr.IsDependent) continue;
                if (btr.IsAnonymous) { anonimos.Add(btr); continue; }
                if (guids.Count == 0) continue;
                int n = Barras(tr, btr).Values.Count(guids.Contains);
                if (n > melhor) { melhor = n; r.Definicao = bid; r.Bloco = btr.Name; }
            }
            if (!r.Identificado) return r;
            foreach (ObjectId id in esp) r.Conteudo.Add(id);
            r.SubstituiTudo = true;
            // o modelo guardado: bloco anônimo sem inserções; o mais novo (criado pelo BEDIT), de preferência com o bloco inserido
            var guardados = anonimos.Where(a => a.GetBlockReferenceIds(true, false).Count == 0).ToList();
            bool InsereODefinido(BlockTableRecord a)
            {
                foreach (ObjectId id in a)
                    if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br && br.BlockTableRecord == r.Definicao) return true;
                return false;
            }
            var guardado = guardados.Where(InsereODefinido).OrderByDescending(a => a.Handle.Value).FirstOrDefault()
                           ?? guardados.OrderByDescending(a => a.Handle.Value).FirstOrDefault();
            if (guardado != null) r.RaizesExtras.Add(guardado.ObjectId);
            return r;
        }
        string nome = Variavel("REFEDITNAME") as string;
        if (string.IsNullOrWhiteSpace(nome)) return null;
        var e = new EdicaoDeBloco { Modo = "REFEDIT" };
        if (!bt.Has(nome)) return e;
        e.Bloco = nome;
        e.Definicao = bt[nome];
        // conjunto de trabalho: as cópias no espaço atual das barras da definição (mesmo GUID)
        var originais = Barras(tr, (BlockTableRecord)tr.GetObject(e.Definicao, OpenMode.ForRead));
        var porGuid = originais.GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.Select(kv => kv.Key).ToList());
        foreach (var kv in Barras(tr, esp))
            if (porGuid.TryGetValue(kv.Value, out var orig))
            {
                e.Conteudo.Add(kv.Key);
                e.Substituidas.UnionWith(orig);
            }
        return e;
    }
}
