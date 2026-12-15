using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class LandXmlImportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                var uiapp = commandData.Application;
                var uidoc = uiapp.ActiveUIDocument;
                var doc = uidoc?.Document;

                if (doc == null)
                {
                    TaskDialog.Show("BIMBCC", "Откройте проект Revit перед запуском импорта топографии.");
                    return Result.Cancelled;
                }

                if (doc.IsFamilyDocument)
                {
                    TaskDialog.Show("BIMBCC", "Импорт топографии LandXML доступен только в проектах Revit (.rvt).");
                    return Result.Cancelled;
                }

                var window = new LandXmlImportWindow(doc);
                window.ShowDialog();

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                TaskDialog.Show("Ошибка", $"Не удалось открыть окно импорта топографии:\n{ex.Message}");
                return Result.Failed;
            }
        }
    }
}
