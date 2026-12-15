using System;
using System.Linq;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    [Transaction(TransactionMode.Manual)]
    public sealed class SystemSchemesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var application = commandData.Application;
            var document = application.ActiveUIDocument?.Document;
            if (document == null || document.IsFamilyDocument)
            {
                TaskDialog.Show("3D-схемы систем", "Откройте проект Revit.");
                return Result.Cancelled;
            }

            try
            {
                var systems = new FilteredElementCollector(document)
                    .OfClass(typeof(MechanicalSystem)).Cast<MEPSystem>()
                    .Concat(new FilteredElementCollector(document).OfClass(typeof(PipingSystem)).Cast<MEPSystem>())
                    .OrderBy(system => system.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                if (systems.Count == 0)
                {
                    TaskDialog.Show("3D-схемы систем", "В проекте нет систем вентиляции или трубопроводов.");
                    return Result.Cancelled;
                }

                var window = new SystemSchemesWindow(systems);
                new WindowInteropHelper(window).Owner = application.MainWindowHandle;
                if (window.ShowDialog() != true)
                    return Result.Cancelled;

                var selected = window.SelectedSystems;
                using (var transaction = new Transaction(document, "Создание 3D-схем систем"))
                {
                    transaction.Start();
                    var generator = new SystemSchemeGenerator(document);
                    foreach (var system in selected)
                        generator.Generate(system);
                    if (transaction.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit не сохранил схемы систем.");
                }

                TaskDialog.Show("3D-схемы систем", $"Готово 3D-видов: {selected.Count}. Откройте их в диспетчере проекта.");
                return Result.Succeeded;
            }
            catch (Exception error)
            {
                message = error.Message;
                return Result.Failed;
            }
        }
    }
}
