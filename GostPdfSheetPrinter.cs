using System;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using RevitTransaction = Autodesk.Revit.DB.Transaction;
using RevitPaperSize = Autodesk.Revit.DB.PaperSize;
using WindowsPaperSize = System.Drawing.Printing.PaperSize;
using WindowsPrinterSettings = System.Drawing.Printing.PrinterSettings;

namespace BCCPlugIn
{
    internal static class GostPdfSheetPrinter
    {
        private const string PdfPrinterName = "PDF24";
        private const double PaperToleranceMillimeters = 1.5;

        public static void Print(ViewSheet sheet, string outputPath)
        {
            if (sheet == null)
                throw new ArgumentNullException(nameof(sheet));
            if (sheet.IsPlaceholder || !sheet.CanBePrinted)
                throw new InvalidOperationException("Этот лист недоступен для печати.");

            outputPath = Path.GetFullPath(outputPath);
            if (!string.Equals(Path.GetExtension(outputPath), ".pdf", StringComparison.OrdinalIgnoreCase)
                || !Directory.Exists(Path.GetDirectoryName(outputPath)))
                throw new ArgumentException("Укажите файл PDF в существующей папке.", nameof(outputPath));

            var windowsPrinter = new WindowsPrinterSettings { PrinterName = PdfPrinterName };
            if (!windowsPrinter.IsValid)
                throw new InvalidOperationException("Принтер PDF24 не найден в Windows.");

            var bounds = sheet.Outline;
            double width = UnitUtils.ConvertFromInternalUnits(bounds.Max.U - bounds.Min.U, UnitTypeId.Millimeters);
            double height = UnitUtils.ConvertFromInternalUnits(bounds.Max.V - bounds.Min.V, UnitTypeId.Millimeters);
            var matchingPapers = windowsPrinter.PaperSizes.Cast<WindowsPaperSize>()
                .Where(p => MatchesSheet(p, width, height))
                .OrderBy(p => p.Width > p.Height)
                .Select(p => p.PaperName.Trim())
                .ToArray();

            if (matchingPapers.Length == 0)
                throw NoMatchingPaper(width, height);

            using (var manager = sheet.Document.PrintManager)
            using (var group = new TransactionGroup(sheet.Document, "Печать листа через PDF24"))
            {
                var original = new PrintState(manager);
                bool submitted = false;
                Exception printError = null;
                if (group.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Revit не смог открыть временную настройку печати.");

                try
                {
                    manager.SelectNewPrintDriver(PdfPrinterName);
                    if (!string.Equals(manager.PrinterName, PdfPrinterName, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Revit не смог выбрать принтер PDF24.");

                    var paper = matchingPapers.Select(name => FindPaper(manager, name))
                        .FirstOrDefault(p => p != null);
                    if (paper == null)
                        throw NoMatchingPaper(width, height);

                    manager.PrintRange = PrintRange.Current;
                    manager.PrintToFile = true;
                    manager.PrintToFileName = outputPath;
                    ConfigurePaper(sheet.Document, manager.PrintSetup, paper, width > height);
                    manager.Apply();
                    submitted = manager.SubmitPrint(sheet);
                    if (!submitted)
                        throw new InvalidOperationException("Revit не отправил лист в PDF24.");
                }
                catch (Exception error)
                {
                    printError = error;
                    throw;
                }
                finally
                {
                    try
                    {
                        try
                        {
                            original.Restore(sheet.Document, manager);
                        }
                        finally
                        {
                            if (group.RollBack() != TransactionStatus.RolledBack)
                                throw new InvalidOperationException("Revit не отменил временные настройки печати.");
                        }
                    }
                    catch (Exception restoreError)
                    {
                        string status = submitted ? "Лист отправлен в PDF24." : "Лист не отправлен в PDF24.";
                        var details = printError == null
                            ? restoreError
                            : new AggregateException(printError, restoreError);
                        throw new InvalidOperationException(
                            $"{status} Не удалось восстановить настройки печати Revit. {restoreError.Message}",
                            details);
                    }
                }
            }
        }

        private static void ConfigurePaper(Document document, PrintSetup setup, RevitPaperSize paper, bool landscape)
        {
            using (var transaction = new RevitTransaction(document, "Временный формат листа PDF24"))
            {
                transaction.Start();
                setup.CurrentPrintSetting = setup.InSession;
                var parameters = setup.CurrentPrintSetting.PrintParameters;
                parameters.PageOrientation = landscape ? PageOrientationType.Landscape : PageOrientationType.Portrait;
                parameters.PaperSize = paper;
                parameters.ZoomType = ZoomType.Zoom;
                parameters.Zoom = 100;
                parameters.PaperPlacement = PaperPlacementType.Center;
                parameters.HiddenLineViews = HiddenLineViewsType.VectorProcessing;
                SaveTemporarySettings(setup);
                if (transaction.Commit() != TransactionStatus.Committed)
                    throw new InvalidOperationException("Revit не применил выбранный формат листа.");
            }
        }

        private static void SaveTemporarySettings(PrintSetup setup)
        {
            if (!setup.SaveAs("BCC PDF24 " + Guid.NewGuid().ToString("N")))
                throw new InvalidOperationException("Revit не сохранил временную настройку печати.");
        }

        private static bool MatchesSheet(WindowsPaperSize paper, double width, double height)
        {
            const double millimetersPerHundredthInch = 0.254;
            double shortSide = Math.Min(paper.Width, paper.Height) * millimetersPerHundredthInch;
            double longSide = Math.Max(paper.Width, paper.Height) * millimetersPerHundredthInch;
            return Math.Abs(shortSide - Math.Min(width, height)) <= PaperToleranceMillimeters
                && Math.Abs(longSide - Math.Max(width, height)) <= PaperToleranceMillimeters;
        }

        private static InvalidOperationException NoMatchingPaper(double width, double height) =>
            new InvalidOperationException(
                $"PDF24 не предлагает формат {width:0.#} × {height:0.#} мм. Выберите этот формат в драйвере PDF24.");

        private static RevitPaperSize FindPaper(PrintManager manager, string name) =>
            manager.PaperSizes.Cast<RevitPaperSize>().FirstOrDefault(p =>
                string.Equals(p.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));

        private sealed class PrintState
        {
            private readonly string printer;
            private readonly PrintRange range;
            private readonly bool printToFile;
            private readonly string output;
            private readonly IPrintSetting setting;
            private readonly string paper;
            private readonly PageOrientationType orientation;
            private readonly ZoomType zoomType;
            private readonly int? zoom;
            private readonly PaperPlacementType? placement;
            private readonly HiddenLineViewsType graphics;

            public PrintState(PrintManager manager)
            {
                printer = manager.PrinterName;
                range = manager.PrintRange;
                printToFile = manager.PrintToFile;
                output = manager.PrintToFileName;
                var setup = manager.PrintSetup;
                setting = setup.CurrentPrintSetting;
                var parameters = setup.InSession.PrintParameters;
                paper = parameters.PaperSize?.Name;
                orientation = parameters.PageOrientation;
                zoomType = parameters.ZoomType;
                if (zoomType == ZoomType.Zoom)
                {
                    zoom = parameters.Zoom;
                    placement = parameters.PaperPlacement;
                }
                graphics = parameters.HiddenLineViews;
            }

            public void Restore(Document document, PrintManager manager)
            {
                if (!string.Equals(manager.PrinterName, printer, StringComparison.OrdinalIgnoreCase))
                    manager.SelectNewPrintDriver(printer);
                manager.PrintRange = range;
                manager.PrintToFile = printToFile;
                if (printToFile && !string.IsNullOrEmpty(output))
                    manager.PrintToFileName = output;

                using (var transaction = new RevitTransaction(document, "Восстановление настроек печати"))
                {
                    transaction.Start();
                    var setup = manager.PrintSetup;
                    setup.CurrentPrintSetting = setup.InSession;
                    var parameters = setup.CurrentPrintSetting.PrintParameters;
                    parameters.PageOrientation = orientation;
                    var oldPaper = paper == null ? null : FindPaper(manager, paper);
                    if (oldPaper != null)
                        parameters.PaperSize = oldPaper;
                    parameters.ZoomType = zoomType;
                    if (zoom.HasValue)
                    {
                        parameters.Zoom = zoom.Value;
                        parameters.PaperPlacement = placement.Value;
                    }
                    parameters.HiddenLineViews = graphics;
                    SaveTemporarySettings(setup);
                    setup.CurrentPrintSetting = setting;
                    if (transaction.Commit() != TransactionStatus.Committed)
                        throw new InvalidOperationException("Revit не вернул исходную конфигурацию печати.");
                }
                manager.Apply();
            }
        }
    }
}
