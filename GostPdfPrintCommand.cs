using System;
using System.IO;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    [Transaction(TransactionMode.Manual)]
    public sealed class GostPdfPrintCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var application = commandData.Application;
            var sheet = application.ActiveUIDocument?.ActiveView as ViewSheet;
            if (sheet == null || sheet.IsPlaceholder || !sheet.CanBePrinted)
            {
                TaskDialog.Show("Печать PDF для ГОСТ", "Откройте лист, доступный для печати.");
                return Result.Cancelled;
            }

            var title = $"{sheet.SheetNumber} - {sheet.Name}";
            foreach (char invalid in Path.GetInvalidFileNameChars())
                title = title.Replace(invalid, '_');

            using (var dialog = new SaveFileDialog
            {
                Title = "Печать листа через PDF24",
                FileName = title,
                Filter = "Документ PDF (*.pdf)|*.pdf",
                DefaultExt = "pdf",
                AddExtension = true,
                RestoreDirectory = true
            })
            {
                if (dialog.ShowDialog(new RevitWindow(application.MainWindowHandle)) != DialogResult.OK)
                    return Result.Cancelled;

                try
                {
                    GostPdfSheetPrinter.Print(sheet, dialog.FileName);
                    return Result.Succeeded;
                }
                catch (Exception error)
                {
                    message = error.Message;
                    return Result.Failed;
                }
            }
        }

        private sealed class RevitWindow : IWin32Window
        {
            public RevitWindow(IntPtr handle) => Handle = handle;
            public IntPtr Handle { get; }
        }
    }
}
