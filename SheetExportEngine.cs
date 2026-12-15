using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;

namespace BCCPlugIn
{
    public static class SheetExportEngine
    {
        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Лист";
            char[] invalidChars = Path.GetInvalidFileNameChars();
            foreach (char c in invalidChars)
            {
                name = name.Replace(c, '_');
            }
            return name.Trim();
        }

        public static string BuildFileName(SheetExportItem item, Document doc, UnifiedExportProfile profile)
        {
            if (item == null) return "Лист";

            List<string> parts = new List<string>();
            string projectName = string.Empty;
            try
            {
                if (doc?.ProjectInformation != null)
                {
                    projectName = doc.ProjectInformation.Name ?? string.Empty;
                }
            }
            catch { }

            string dateStr = DateTime.Now.ToString("yyyy-MM-dd");

            if (profile?.NamingSegments != null)
            {
                foreach (var seg in profile.NamingSegments)
                {
                    if (seg == null) continue;
                    string val = string.Empty;
                    switch (seg.ParameterType)
                    {
                        case NamingParameterType.SheetNumber:
                            val = item.SheetNumber ?? string.Empty;
                            break;
                        case NamingParameterType.SheetName:
                            val = item.SheetName ?? string.Empty;
                            break;
                        case NamingParameterType.Discipline:
                            val = item.Discipline ?? string.Empty;
                            break;
                        case NamingParameterType.CurrentRevision:
                            val = item.CurrentRevision ?? string.Empty;
                            break;
                        case NamingParameterType.ProjectName:
                            val = projectName;
                            break;
                        case NamingParameterType.Date:
                            val = dateStr;
                            break;
                        case NamingParameterType.CustomText:
                            val = seg.CustomValue ?? string.Empty;
                            break;
                    }

                    if (!string.IsNullOrEmpty(val))
                    {
                        parts.Add($"{(seg.Prefix ?? "")}{val}{(seg.Suffix ?? "")}");
                    }
                }
            }

            if (parts.Count == 0)
            {
                return SanitizeFileName($"{(item.SheetNumber ?? "")} - {(item.SheetName ?? "Лист")}");
            }

            string separator = profile?.NamingSeparator ?? " - ";
            string combined = string.Join(separator, parts);
            return SanitizeFileName(combined);
        }

        public static void ExportPdf(Document doc, List<SheetExportItem> items, string outputDir, PdfExportSettings settings,
            UnifiedExportProfile profile, Action<string, double> onProgress)
        {
            if (items == null || items.Count == 0) return;
            outputDir = Path.GetFullPath(outputDir);
            Directory.CreateDirectory(outputDir);
            if (settings.UseNativeEngine)
                ExportPdfNative(doc, items, outputDir, settings, profile, onProgress);
            else
                GostPdfBatch.Export(doc, items, outputDir, settings, profile, onProgress);
        }

        internal static string[] PdfPaths(Document doc, List<SheetExportItem> items, string outputDir,
            PdfExportSettings settings, UnifiedExportProfile profile)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = settings.CombineSheets
                ? new[] { settings.CombinedFileName }
                : items.Select(i => BuildFileName(i, doc, profile)).ToArray();
            var destinations = new List<string>();
            foreach (var name in names)
            {
                var stem = SanitizeFileName(name).TrimEnd(' ', '.');
                if (stem.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    stem = stem.Substring(0, stem.Length - 4).TrimEnd(' ', '.');
                if (string.IsNullOrWhiteSpace(stem)) stem = "Лист";
                if (System.Text.RegularExpressions.Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase)) stem = "_" + stem;
                int maxLength = Math.Min(210, 240 - outputDir.Length);
                if (maxLength < 10) throw new IOException("Выберите папку с более коротким путём.");
                if (stem.Length > maxLength) stem = stem.Substring(0, maxLength).TrimEnd(' ', '.');
                int suffix = 1;
                string path = Path.Combine(outputDir, stem + ".pdf");
                while (taken.Contains(path) || File.Exists(path) || Directory.Exists(path))
                    path = Path.Combine(outputDir, $"{stem} ({++suffix}).pdf");
                taken.Add(path);
                destinations.Add(path);
            }
            return destinations.ToArray();
        }

        public static void ExportPdfNative(Document doc, List<SheetExportItem> items, string outputDir, PdfExportSettings settings, UnifiedExportProfile profile, Action<string, double> onProgress)
        {
            if (items == null || items.Count == 0) return;

            void Export() => WriteNativePdf(doc, items, outputDir, settings, profile, onProgress);
            if (System.Drawing.Printing.PrinterSettings.InstalledPrinters.Count == 0) Export();
            else GostPdfSheetPrinter.WithTemporarySettings(doc, _ => Export());
        }

        private static void WriteNativePdf(Document doc, List<SheetExportItem> items, string outputDir,
            PdfExportSettings settings, UnifiedExportProfile profile, Action<string, double> onProgress)
        {
            var viewIds = items.Select(i => i.SheetId).ToList();
            var paths = PdfPaths(doc, items, outputDir, settings, profile);

            using (Transaction trans = new Transaction(doc, "BIMBCC PDF Sanitization"))
            {
                trans.Start();
                if (settings.SanitizeQuotesAndSymbols)
                {
                    QuoteSanitizer.SanitizeDocument(doc, viewIds);
                    doc.Regenerate();
                }

                using var pdfOptions = new PDFExportOptions
                {
                    Combine = true, // Revit respects FileName only in combined mode, even for one sheet.
                    PaperFormat = ExportPaperFormat.Default, // Auto-crop to exact titleblock dimensions!
                    PaperPlacement = PaperPlacementType.Center,
                    ZoomType = ZoomType.Zoom,
                    ZoomPercentage = 100,
                    ColorDepth = settings.ColorDepth,
                    AlwaysUseRaster = settings.AlwaysUseRaster,
                    ExportQuality = settings.AlwaysUseRaster ? PDFExportQualityType.DPI300 : settings.ExportQuality,
                    HideReferencePlane = settings.HideReferencePlane,
                    HideUnreferencedViewTags = settings.HideUnreferencedViewTags,
                    HideScopeBoxes = settings.HideScopeBoxes,
                    HideCropBoundaries = settings.HideCropBoundaries,
                    MaskCoincidentLines = settings.MaskCoincidentLines,
                    ReplaceHalftoneWithThinLines = false,
                    StopOnError = false
                };

                if (settings.CombineSheets)
                {
                    pdfOptions.FileName = Path.GetFileNameWithoutExtension(paths[0]);
                    onProgress?.Invoke("Экспорт объединенного PDF документа...", 50);
                    if (!doc.Export(outputDir, viewIds, pdfOptions)) throw new IOException("Revit не создал общий PDF.");
                }
                else
                {
                    int total = items.Count;
                    for (int i = 0; i < total; i++)
                    {
                        var item = items[i];
                        string baseName = Path.GetFileNameWithoutExtension(paths[i]);
                        pdfOptions.FileName = baseName;

                        double pct = ((double)(i + 1) / total) * 100;
                        onProgress?.Invoke($"Экспорт PDF ({i + 1} из {total}): {baseName}...", pct);

                        var singleIdList = new List<ElementId> { item.SheetId };
                        if (!doc.Export(outputDir, singleIdList, pdfOptions)) throw new IOException($"Revit не создал PDF листа {item.SheetNumber}.");
                    }
                }

                trans.RollBack(); // Revert any sanitized parameters in memory
            }
        }

        public static void ExportDwg(Document doc, List<SheetExportItem> items, string outputDir, DwgExportSettings settings, UnifiedExportProfile profile, Action<string, double> onProgress)
        {
            if (items == null || items.Count == 0) return;

            DWGExportOptions dwgOptions = new DWGExportOptions
            {
                MergedViews = settings.MergeViewsAndXrefs,
                TargetUnit = ExportUnit.Millimeter,
                Colors = ExportColorMode.TrueColor
            };

            // Version mapping
            if (settings.AutoCADVersion.Contains("2013")) dwgOptions.FileVersion = ACADVersion.R2013;
            else if (settings.AutoCADVersion.Contains("2010")) dwgOptions.FileVersion = ACADVersion.R2010;
            else if (settings.AutoCADVersion.Contains("2007")) dwgOptions.FileVersion = ACADVersion.R2007;
            else dwgOptions.FileVersion = ACADVersion.R2018;

            int total = items.Count;
            for (int i = 0; i < total; i++)
            {
                var item = items[i];
                string baseName = BuildFileName(item, doc, profile);
                double pct = ((double)(i + 1) / total) * 100;
                onProgress?.Invoke($"Экспорт DWG ({i + 1} из {total}): {baseName}...", pct);

                var singleIdList = new List<ElementId> { item.SheetId };
                doc.Export(outputDir, baseName, singleIdList, dwgOptions);
            }
        }

        public static void ExportDwf(Document doc, List<SheetExportItem> items, string outputDir, DwfExportSettings settings, UnifiedExportProfile profile, Action<string, double> onProgress)
        {
            if (items == null || items.Count == 0) return;

            int total = items.Count;
            for (int i = 0; i < total; i++)
            {
                var item = items[i];
                string baseName = BuildFileName(item, doc, profile);
                double pct = ((double)(i + 1) / total) * 100;
                onProgress?.Invoke($"Экспорт DWF ({i + 1} из {total}): {baseName}...", pct);

                ViewSet singleViewSet = new ViewSet();
                if (doc.GetElement(item.SheetId) is ViewSheet vs) singleViewSet.Insert(vs);

                if (settings.UseDwfX)
                {
                    DWFXExportOptions dwfxOptions = new DWFXExportOptions
                    {
                        ExportObjectData = settings.ExportElementData,
                        MergedViews = true
                    };
                    doc.Export(outputDir, baseName, singleViewSet, dwfxOptions);
                }
                else
                {
                    DWFExportOptions dwfOptions = new DWFExportOptions
                    {
                        ExportObjectData = settings.ExportElementData,
                        MergedViews = true
                    };
                    doc.Export(outputDir, baseName, singleViewSet, dwfOptions);
                }
            }
        }

        public static void ExportImages(Document doc, List<SheetExportItem> items, string outputDir, ImageExportSettings settings, UnifiedExportProfile profile, Action<string, double> onProgress)
        {
            if (items == null || items.Count == 0) return;

            ImageFileType format = ImageFileType.PNG;
            if (settings.ImageFormat.Equals("JPEG", StringComparison.OrdinalIgnoreCase) ||
                settings.ImageFormat.Equals("JPG", StringComparison.OrdinalIgnoreCase))
                format = ImageFileType.JPEGLossless;
            else if (settings.ImageFormat.Equals("TIFF", StringComparison.OrdinalIgnoreCase))
                format = ImageFileType.TIFF;
            else if (settings.ImageFormat.Equals("BMP", StringComparison.OrdinalIgnoreCase))
                format = ImageFileType.BMP;

            ImageResolution res = ImageResolution.DPI_300;
            if (settings.DPI <= 72) res = ImageResolution.DPI_72;
            else if (settings.DPI <= 150) res = ImageResolution.DPI_150;
            else if (settings.DPI >= 600) res = ImageResolution.DPI_600;

            int total = items.Count;
            for (int i = 0; i < total; i++)
            {
                var item = items[i];
                string baseName = BuildFileName(item, doc, profile);
                string fullPath = Path.Combine(outputDir, baseName);

                double pct = ((double)(i + 1) / total) * 100;
                onProgress?.Invoke($"Экспорт изображений ({i + 1} из {total}): {baseName}...", pct);

                ImageExportOptions imgOptions = new ImageExportOptions
                {
                    ExportRange = ExportRange.SetOfViews,
                    FilePath = fullPath,
                    HLRandWFViewsFileType = format,
                    ShadowViewsFileType = format,
                    ImageResolution = res,
                    ZoomType = ZoomFitType.Zoom,
                    Zoom = 100
                };
                imgOptions.SetViewsAndSheets(new List<ElementId> { item.SheetId });

                doc.ExportImage(imgOptions);
            }
        }
    }
}
