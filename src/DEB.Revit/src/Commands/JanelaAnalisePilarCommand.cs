using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DEB.Core.Elementos.Pilar.Janela;
using DEB.Revit.Pilares;

namespace DEB.Revit.Commands
{
    /// <summary>
    /// "Análise de pilar" (D75, item 5): a janela de análise de pilar comum ao CAD e ao Revit (página do núcleo no WebView2), com os
    /// pilares pré-moldados do modelo. Não escreve no modelo (aplicar a partir da janela ainda não está decidido no Revit).
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class JanelaAnalisePilarCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIApplication uiapp = commandData.Application;
            Document doc = uiapp.ActiveUIDocument?.Document;
            try
            {
                var win = new JanelaAnalisePilar(new ServicoJanelaPilar(new HospedeiroRevitPilar(doc)), doc?.Title);
                new WindowInteropHelper(win) { Owner = uiapp.MainWindowHandle };
                win.ShowDialog();
                if (win.Erro != null) { TaskDialog.Show("Análise de pilar", win.Erro); return Result.Failed; }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Análise de pilar", "Não foi possível abrir a janela: " + ex.Message);
                return Result.Failed;
            }
        }
    }
}
