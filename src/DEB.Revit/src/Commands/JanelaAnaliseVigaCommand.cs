using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DEB.Core.Elementos.Viga.PreMoldada.Janela;
using DEB.Revit.Vigas;

namespace DEB.Revit.Commands
{
    /// <summary>
    /// "Análise de viga" (D56): a janela de análise de viga comum ao CAD e ao Revit (página do núcleo no WebView2), com as vigas
    /// pré-moldadas do modelo (o levantamento do comando "Vigas pré-moldadas", D40). Não escreve no modelo: aplicar a partir da janela
    /// ainda não está decidido no Revit (botão desabilitado com a explicação).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class JanelaAnaliseVigaCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication uiapp = commandData.Application;
            Document doc = uiapp.ActiveUIDocument?.Document;
            try
            {
                var win = new JanelaAnaliseViga(new ServicoJanelaViga(new HospedeiroRevit(doc)), doc?.Title);
                new WindowInteropHelper(win) { Owner = uiapp.MainWindowHandle };
                win.ShowDialog();
                if (win.Erro != null) { TaskDialog.Show("Análise de viga", win.Erro); return Result.Failed; }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Análise de viga", "Não foi possível abrir a janela: " + ex.Message);
                return Result.Failed;
            }
        }
    }
}
