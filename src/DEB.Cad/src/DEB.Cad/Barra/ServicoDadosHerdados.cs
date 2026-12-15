using System;
using DEB.Cad.Infra;
using DEB.Core.Configuracao;
using DEB.Core.Persistencia;

namespace DEB.Cad.Barra;

/// <summary>
/// Barra de volta a geometria comum (D82). O EXPLODE do CAD copia o XData da polilinha para cada LINE/ARC que sobra: sem
/// limpar, o ARMCONVERTER as ignorava ("já tem dados") e o PEDIT as devolvia como armadura, com a barra ou o vínculo antigos.
/// </summary>
internal static class ServicoDadosHerdados
{
    /// <summary>
    /// LINE/ARC com dados de barra ou de rebatida: só existe como resto de EXPLODE (barra e rebatida são sempre polilinhas).
    /// As linhas que são do plugin (chamada da faixa, desenho da treliça/tela) têm outro tipo e ficam de fora.
    /// </summary>
    public static bool Tem(DBObject o)
    {
        if (!(o is Line || o is Arc)) return false;
        var t = XDataCad.Tipo(o);
        return t == TipoParte.Barra || t == TipoParte.Rebatida;
    }

    /// <summary>Tira os dados herdados da linha/arco. Retorna se havia o que tirar.</summary>
    public static bool Limpar(DBObject o)
    {
        if (!Tem(o)) return false;
        if (!o.IsWriteEnabled) o.UpgradeOpen();
        XDataCad.Remover(o);
        return true;
    }

    /// <summary>
    /// Barra → polilinha comum, inteira e no lugar: apaga descrição, cotas, faixas, rebatidas e desenho gerado (as partes que
    /// o EXPLODE e o ERASE também apagam) e tira os dados da polilinha. Retorna false se não for barra.
    /// </summary>
    public static bool SoltarBarra(Transaction tr, Polyline pl)
    {
        if (XDataCad.Tipo(pl) != TipoParte.Barra) return false;
        var d = XDataCad.LerBarra(pl);
        ServicoBarra.ApagarPartes(tr, pl.Database, d, XDataCad.Hex(pl.ObjectId));
        if (!pl.IsWriteEnabled) pl.UpgradeOpen();
        XDataCad.Remover(pl);
        return true;
    }

    /// <summary>Rebatida → polilinha comum: a barra dela fica como está e deixa de listá-la.</summary>
    public static bool SoltarRebatida(Transaction tr, Polyline reb, ConfiguracaoArmadura cfg)
    {
        if (XDataCad.Tipo(reb) != TipoParte.Rebatida) return false;
        var barra = ServicoRebatida.BarraDaRebatida(tr, reb);
        if (!reb.IsWriteEnabled) reb.UpgradeOpen();
        XDataCad.Remover(reb);
        if (barra != null) ServicoBarra.Atualizar(tr, barra, cfg);
        return true;
    }
}
