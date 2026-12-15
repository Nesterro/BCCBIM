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

                if (doc == null)
                {
                    TaskDialog.Show("Ошибка", "Нет активного документа Revit. Пожалуйста, откройте проект перед запуском экспорта.");
                    return Result.Failed;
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

                window.ShowDialog();
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Ошибка BIMBCC ProSheets", $"Произошла ошибка при запуске модуля:\n\n{ex.Message}\n\nСтек вызова:\n{ex.StackTrace}");
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
