using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class SheetExportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (commandData?.Application == null)
                {
                    TaskDialog.Show("Ошибка", "Не удалось получить объект приложения Revit.");
                    return Result.Failed;
                }

                UIApplication uiapp = commandData.Application;
                UIDocument uidoc = uiapp.ActiveUIDocument;
                Document doc = uidoc?.Document;

                if (doc == null || doc.IsFamilyDocument)
                {
                    TaskDialog.Show("BIMBCC | Экспорт листов", "Для экспорта листов откройте проект Revit.");
                    return Result.Cancelled;
                }

                SheetExportWindow window = new SheetExportWindow(uiapp);
                if (uiapp.MainWindowHandle != IntPtr.Zero)
                {
                    try
                    {
                        WindowInteropHelper helper = new WindowInteropHelper(window);
                        helper.Owner = uiapp.MainWindowHandle;
                    }
                    catch { }
                }

                return window.ShowDialog() == true ? Result.Succeeded : Result.Cancelled;
            }
            catch (Exception ex)
            {
                message = "Не удалось открыть экспорт листов BIMBCC. " + ex.Message;
                return Result.Failed;
            }
        }
    }
}
