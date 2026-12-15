using System;
using System.Collections.Generic;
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

        internal static bool IsAvailable
        {
            get
            {
                try { return new WindowsPrinterSettings { PrinterName = PdfPrinterName }.IsValid; }
                catch { return false; }
            }
        }

        private sealed class Job
        {
            public ViewSheet Sheet;
            public RevitPaperSize Paper;
            public double Width, Height;
            public bool Landscape => Width > Height;
        }

        private static List<Job> Prepare(Document doc, List<SheetExportItem> items, PrintManager manager)
        {
            var windowsPrinter = new WindowsPrinterSettings { PrinterName = PdfPrinterName };
            if (!windowsPrinter.IsValid)
                throw new InvalidOperationException("Принтер PDF24 не найден в Windows.");

            var papers = windowsPrinter.PaperSizes.Cast<WindowsPaperSize>()
                .OrderBy(p => p.Width > p.Height).ToList();
            var revitPapers = manager.PaperSizes.Cast<RevitPaperSize>().ToList();
            var jobs = new List<Job>();
            var errors = new List<string>();
            foreach (var item in items)
            {
                var sheet = doc.GetElement(item.SheetId) as ViewSheet;
                if (sheet == null || sheet.IsPlaceholder || !sheet.CanBePrinted)
                {
                    errors.Add($"Лист {item.SheetNumber} недоступен для печати.");
                    continue;
                }
                var bounds = sheet.Outline;
                double width = UnitUtils.ConvertFromInternalUnits(bounds.Max.U - bounds.Min.U, UnitTypeId.Millimeters);
                double height = UnitUtils.ConvertFromInternalUnits(bounds.Max.V - bounds.Min.V, UnitTypeId.Millimeters);
                var paper = papers.Where(p => MatchesSheet(p, width, height))
                    .Select(p => revitPapers.FirstOrDefault(r =>
                        string.Equals(r.Name.Trim(), p.PaperName.Trim(), StringComparison.OrdinalIgnoreCase)))
                    .FirstOrDefault(p => p != null);
                if (paper == null)
                    errors.Add($"Лист {sheet.SheetNumber} — в PDF24 нет формата {width:0.#} × {height:0.#} мм.");
                else
                    jobs.Add(new Job { Sheet = sheet, Paper = paper, Width = width, Height = height });
            }
            if (errors.Count > 0)
                throw new InvalidOperationException("Печать не начата. Проверьте форматы в драйвере PDF24 или снимите выбор с этих листов.\n" +
                    string.Join("\n", errors.Take(12)) + (errors.Count > 12 ? $"\nИ ещё {errors.Count - 12}." : ""));
            return jobs;
        }

        internal static void Print(Document doc, List<SheetExportItem> items, PdfExportSettings settings,
            string[] paths, Action<string, double> onProgress)
        {
            WithTemporarySettings(doc, manager =>
            {
                manager.SelectNewPrintDriver(PdfPrinterName);
                if (!string.Equals(manager.PrinterName, PdfPrinterName, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Revit не смог выбрать принтер PDF24.");
                var jobs = Prepare(doc, items, manager);
                manager.PrintRange = PrintRange.Current;
                manager.PrintToFile = true;
                if (manager.CopyNumber > 1) manager.CopyNumber = 1;
                using (new Pdf24AutoSave(Path.GetDirectoryName(paths[0])))
                {
                    Job previous = null;
                    for (int i = 0; i < jobs.Count; ++i)
                    {
                        var job = jobs[i];
                        var label = $"PDF24 • {i+1} из {jobs.Count} • Лист {job.Sheet.SheetNumber} • {job.Width:0.#} × {job.Height:0.#} мм";
                        double percent = 90.0 * i / jobs.Count;
                        onProgress?.Invoke(label, percent);
                        try
                        {
                            if (previous == null || previous.Paper.Name != job.Paper.Name || previous.Landscape != job.Landscape)
                                ConfigurePaper(doc, manager.PrintSetup, job.Paper, job.Landscape, settings);
                            manager.PrintToFileName = paths[i];
                            manager.Apply();
                            var submitted = DateTime.UtcNow;
                            if (!manager.SubmitPrint(job.Sheet))
                                throw new InvalidOperationException("Revit не отправил лист в PDF24.");
                            GostPdfBatch.WaitForPdf(paths[i], submitted, recovering =>
                                onProgress?.Invoke(recovering ? label + " • Сохранение через DocTool" : label, percent));
                            previous = job;
                        }
                        catch (Exception e)
                        {
                            throw new InvalidOperationException($"{label}\n{e.Message}", e);
                        }
                    }
                }
            });
        }

        // Both Revit's native PDF export and SubmitPrint change global, in-session settings.
        internal static void WithTemporarySettings(Document doc, Action<PrintManager> action)
        {
            using (var manager = doc.PrintManager)
            using (var group = new TransactionGroup(doc, "Временные настройки печати BIMBCC"))
            {
                var original = new PrintState(manager);
                if (group.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Revit не смог открыть временную настройку печати.");
                try
                {
                    action(manager);
                }
                finally
                {
                    try { original.Restore(doc, manager); }
                    finally
                    {
                        if (group.RollBack() != TransactionStatus.RolledBack)
                            throw new InvalidOperationException("Revit не отменил временные настройки печати.");
                    }
                }
            }
        }

        private static void ConfigurePaper(Document document, PrintSetup setup, RevitPaperSize paper, bool landscape, PdfExportSettings settings)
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
                parameters.ColorDepth = settings.ColorDepth;
                parameters.HideReforWorkPlanes = settings.HideReferencePlane;
                parameters.HideUnreferencedViewTags = settings.HideUnreferencedViewTags;
                parameters.HideCropBoundaries = settings.HideCropBoundaries;
                parameters.HideScopeBoxes = settings.HideScopeBoxes;
                parameters.MaskCoincidentLines = settings.MaskCoincidentLines;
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
            private readonly int copies;
            private readonly ColorDepthType color;
            private readonly bool planes, tags, crop, scope, mask;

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
                copies = manager.CopyNumber;
                color = parameters.ColorDepth;
                planes = parameters.HideReforWorkPlanes;
                tags = parameters.HideUnreferencedViewTags;
                crop = parameters.HideCropBoundaries;
                scope = parameters.HideScopeBoxes;
                mask = parameters.MaskCoincidentLines;
            }

            public void Restore(Document document, PrintManager manager)
            {
                if (!string.Equals(manager.PrinterName, printer, StringComparison.OrdinalIgnoreCase))
                    manager.SelectNewPrintDriver(printer);
                manager.PrintRange = range;
                if (copies > 0 && manager.CopyNumber != copies) manager.CopyNumber = copies;
                if (!string.IsNullOrEmpty(output) && manager.PrintToFileName != output)
                    manager.PrintToFileName = output;
                manager.PrintToFile = printToFile;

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
                    parameters.ColorDepth = color;
                    parameters.HideReforWorkPlanes = planes;
                    parameters.HideUnreferencedViewTags = tags;
                    parameters.HideCropBoundaries = crop;
                    parameters.HideScopeBoxes = scope;
                    parameters.MaskCoincidentLines = mask;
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
