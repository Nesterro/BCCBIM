using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    public partial class SheetExportWindow : Window
    {
        private readonly Document _doc;
        private readonly UIApplication _uiApp;
        private bool _isInitialized = false;
        public ObservableCollection<SheetExportItem> AllSheets { get; set; } = new ObservableCollection<SheetExportItem>();
        public ObservableCollection<SheetExportItem> FilteredSheets { get; set; } = new ObservableCollection<SheetExportItem>();

        public SheetExportWindow(UIApplication uiapp)
        {
            _uiApp = uiapp;
            _doc = uiapp?.ActiveUIDocument?.Document;

            InitializeComponent();
            SetWindowIcon();

            LoadSheets();
            PopulateDisciplines();
            SetDefaultOutputDir();
            _isInitialized = true;
            UpdateNamingPreviews();
            UpdateSelectionSummary();
        }

        private void SetWindowIcon()
        {
            try
            {
                var assembly = System.Reflection.Assembly.GetExecutingAssembly();
                using (var stream = assembly.GetManifestResourceStream("BCCPlugIn.Resources.pdf_export_icon.png"))
                {
                    if (stream != null)
                    {
                        var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(stream, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                        this.Icon = decoder.Frames[0];
                    }
                }
            }
            catch { }
        }

        private void LoadSheets()
        {
            if (_doc == null) return;

            var sheets = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => !s.IsTemplate && !s.IsAssemblyView)
                .OrderBy(s => s.SheetNumber)
                .ToList();

            AllSheets.Clear();

            foreach (var s in sheets)
            {
                string revStr = string.Empty;
                try
                {
                    ElementId revId = s.GetCurrentRevision();
                    if (revId != null && revId != ElementId.InvalidElementId)
                    {
                        Revision rev = _doc.GetElement(revId) as Revision;
                        revStr = rev?.RevisionNumber ?? rev?.SequenceNumber.ToString() ?? string.Empty;
                    }
                }
                catch { }

                var item = new SheetExportItem
                {
                    SheetId = s.Id,
                    SheetNumber = s.SheetNumber ?? string.Empty,
                    SheetName = s.Name ?? string.Empty,
                    Discipline = GetSheetDiscipline(s),
                    CurrentRevision = revStr
                };

                // Detect paper dimensions from title block
                DetectSheetDimensions(s, item);

                item.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == nameof(SheetExportItem.IsSelected))
                    {
                        UpdateSelectionSummary();
                    }
                };

                AllSheets.Add(item);
            }

            ApplyFilter();
        }

        private string GetSheetDiscipline(ViewSheet sheet)
        {
            string[] paramNames = new[] { "Раздел проекта", "Комплект чертежей", "Назначение вида", "Штамп Раздел", "ADSK_Штамп Раздел проекта", "Discipline" };
            foreach (var name in paramNames)
            {
                var p = sheet.LookupParameter(name);
                if (p != null && p.HasValue && !string.IsNullOrWhiteSpace(p.AsString()))
                {
                    return p.AsString().Trim();
                }
            }

            // Fallback: extract letters from SheetNumber (e.g. "АР-01", "ОВ1")
            string num = sheet.SheetNumber;
            if (!string.IsNullOrEmpty(num))
            {
                string letters = new string(num.TakeWhile(c => char.IsLetter(c) || c == '-').ToArray()).Trim('-');
                if (!string.IsNullOrEmpty(letters)) return letters;
            }

            return "Общие";
        }

        private void DetectSheetDimensions(ViewSheet sheet, SheetExportItem item)
        {
            try
            {
                var titleBlocks = new FilteredElementCollector(sheet.Document, sheet.Id)
                    .OfCategory(BuiltInCategory.OST_TitleBlocks)
                    .OfClass(typeof(FamilyInstance))
                    .Cast<FamilyInstance>()
                    .ToList();

                foreach (var tb in titleBlocks)
                {
                    Parameter pW = tb.get_Parameter(BuiltInParameter.SHEET_WIDTH);
                    Parameter pH = tb.get_Parameter(BuiltInParameter.SHEET_HEIGHT);
                    if (pW != null && pH != null)
                    {
                        double w = pW.AsDouble() * 304.8;
                        double h = pH.AsDouble() * 304.8;
                        item.WidthMm = w;
                        item.HeightMm = h;
                        item.Orientation = w >= h ? "Альбомная" : "Книжная";
                        item.PaperSizeName = FormatHelper.GetPaperFormatName(w, h);
                        break;
                    }
                }
            }
            catch { }
        }

        private void PopulateDisciplines()
        {
            var disciplines = AllSheets
                .Select(s => s.Discipline)
                .Where(d => !string.IsNullOrEmpty(d))
                .Distinct()
                .OrderBy(d => d)
                .ToList();

            List<string> options = new List<string> { "Все разделы" };
            options.AddRange(disciplines);

            CmbDisciplineFilter.ItemsSource = options;
            CmbDisciplineFilter.SelectedIndex = 0;
        }

        private void SetDefaultOutputDir()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string projectFolder = Path.Combine(desktop, "BIMBCC_Export");
            TxtOutputDir.Text = projectFolder;
        }

        private void ApplyFilter()
        {
            if (AllSheets == null || FilteredSheets == null) return;
            string query = TxtSearchFilter?.Text?.Trim().ToLower() ?? string.Empty;
            string selectedDiscipline = CmbDisciplineFilter?.SelectedItem as string ?? "Все разделы";

            FilteredSheets.Clear();

            foreach (var item in AllSheets)
            {
                bool matchesQuery = string.IsNullOrEmpty(query) ||
                                    (item.SheetNumber != null && item.SheetNumber.ToLower().Contains(query)) ||
                                    (item.SheetName != null && item.SheetName.ToLower().Contains(query));

                bool matchesDiscipline = selectedDiscipline == "Все разделы" || item.Discipline == selectedDiscipline;

                if (matchesQuery && matchesDiscipline)
                {
                    FilteredSheets.Add(item);
                }
            }

            if (GridSheets != null)
            {
                GridSheets.ItemsSource = FilteredSheets;
            }
            UpdateSelectionSummary();
        }

        private void TxtSearchFilter_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_isInitialized) return;
            ApplyFilter();
        }

        private void CmbDisciplineFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            string selectedDiscipline = CmbDisciplineFilter?.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedDiscipline))
            {
                if (selectedDiscipline == "Все разделы")
                {
                    foreach (var item in AllSheets) item.IsSelected = true;
                }
                else
                {
                    foreach (var item in AllSheets)
                    {
                        item.IsSelected = (item.Discipline == selectedDiscipline);
                    }
                }
            }
            ApplyFilter();
        }

        private void PdfCombineRadio_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isInitialized || PnlCombinedName == null) return;
            PnlCombinedName.Visibility = (RadPdfCombine?.IsChecked == true) ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        }

        private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (FilteredSheets == null) return;
            foreach (var s in FilteredSheets) s.IsSelected = true;
            UpdateSelectionSummary();
        }

        private void BtnUnselectAll_Click(object sender, RoutedEventArgs e)
        {
            if (FilteredSheets == null) return;
            foreach (var s in FilteredSheets) s.IsSelected = false;
            UpdateSelectionSummary();
        }

        private void BtnInvertSelection_Click(object sender, RoutedEventArgs e)
        {
            if (FilteredSheets == null) return;
            foreach (var s in FilteredSheets) s.IsSelected = !s.IsSelected;
            UpdateSelectionSummary();
        }

        private void UpdateSelectionSummary()
        {
            if (AllSheets == null) return;
            int selectedCount = AllSheets.Count(s => s.IsSelected);
            int total = AllSheets.Count;
            if (TxtSelectionSummary != null)
            {
                TxtSelectionSummary.Text = $"Выбрано: {selectedCount} из {total} листов";
            }
        }

        private UnifiedExportProfile BuildProfile()
        {
            var profile = new UnifiedExportProfile
            {
                OutputDirectory = TxtOutputDir?.Text?.Trim() ?? string.Empty,
                NamingSeparator = GetCurrentSeparator()
            };

            profile.NamingSegments.Clear();
            if (ChkNameSheetNumber?.IsChecked == true) profile.NamingSegments.Add(new NamingRuleSegment { ParameterType = NamingParameterType.SheetNumber });
            if (ChkNameSheetName?.IsChecked == true) profile.NamingSegments.Add(new NamingRuleSegment { ParameterType = NamingParameterType.SheetName });
            if (ChkNameDiscipline?.IsChecked == true) profile.NamingSegments.Add(new NamingRuleSegment { ParameterType = NamingParameterType.Discipline });
            if (ChkNameRevision?.IsChecked == true) profile.NamingSegments.Add(new NamingRuleSegment { ParameterType = NamingParameterType.CurrentRevision });
            if (ChkNameProjectName?.IsChecked == true) profile.NamingSegments.Add(new NamingRuleSegment { ParameterType = NamingParameterType.ProjectName });
            if (ChkNameDate?.IsChecked == true) profile.NamingSegments.Add(new NamingRuleSegment { ParameterType = NamingParameterType.Date });

            // PDF Settings
            profile.Pdf.IsEnabled = ChkExportPdf?.IsChecked == true;
            profile.Pdf.UseNativeEngine = CmbPdfEngine?.SelectedIndex == 0;
            profile.Pdf.CombineSheets = RadPdfCombine?.IsChecked == true;
            string customCombined = TxtCombinedPdfName?.Text?.Trim();
            profile.Pdf.CombinedFileName = !string.IsNullOrEmpty(customCombined) ? customCombined : "Комплект чертежей";
            profile.Pdf.ColorDepth = CmbPdfColor != null ? (ColorDepthType)Math.Max(0, CmbPdfColor.SelectedIndex) : ColorDepthType.Color;
            profile.Pdf.SanitizeQuotesAndSymbols = ChkPdfSanitizeQuotes?.IsChecked == true;
            profile.Pdf.HideCropBoundaries = ChkPdfHideCrop?.IsChecked == true;
            profile.Pdf.HideReferencePlane = ChkPdfHideRefPlanes?.IsChecked == true;
            profile.Pdf.HideUnreferencedViewTags = ChkPdfHideTags?.IsChecked == true;

            // DWG Settings
            profile.Dwg.IsEnabled = ChkExportDwg?.IsChecked == true;
            profile.Dwg.AutoCADVersion = (CmbDwgVersion?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "AutoCAD 2018";
            profile.Dwg.MergeViewsAndXrefs = ChkDwgMergeXrefs?.IsChecked == true;
            profile.Dwg.ExportViewsOnSheets = ChkDwgExportViews?.IsChecked == true;

            // DWF Settings
            profile.Dwf.IsEnabled = ChkExportDwf?.IsChecked == true;
            profile.Dwf.UseDwfX = RadDwfx?.IsChecked == true;
            profile.Dwf.ExportElementData = ChkDwfElementData?.IsChecked == true;

            // IMG Settings
            profile.Img.IsEnabled = ChkExportImg?.IsChecked == true;
            profile.Img.ImageFormat = (CmbImgFormat?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "PNG";
            int dpi = 300;
            if (CmbImgDpi?.SelectedIndex == 0) dpi = 150;
            else if (CmbImgDpi?.SelectedIndex == 2) dpi = 600;
            profile.Img.DPI = dpi;

            return profile;
        }

        private string GetCurrentSeparator()
        {
            if (CmbSeparator == null) return " - ";
            switch (CmbSeparator.SelectedIndex)
            {
                case 1: return "_";
                case 2: return " ";
                case 3: return ".";
                default: return " - ";
            }
        }

        private void UpdateNamingPreviews()
        {
            if (!_isInitialized || AllSheets == null) return;
            var profile = BuildProfile();

            foreach (var item in AllSheets)
            {
                item.PreviewFileName = SheetExportEngine.BuildFileName(item, _doc, profile);
            }

            if (AllSheets.Count > 0 && TxtSampleFileName != null)
            {
                TxtSampleFileName.Text = $"{AllSheets[0].PreviewFileName}.pdf";
            }
        }

        private void NamingOption_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isInitialized) return;
            UpdateNamingPreviews();
        }

        private void CmbSeparator_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized) return;
            UpdateNamingPreviews();
        }

        private void FormatCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!_isInitialized) return;
            int formatCount = (ChkExportPdf?.IsChecked == true ? 1 : 0) +
                              (ChkExportDwg?.IsChecked == true ? 1 : 0) +
                              (ChkExportDwf?.IsChecked == true ? 1 : 0) +
                              (ChkExportImg?.IsChecked == true ? 1 : 0);
            if (TxtStatus != null)
            {
                TxtStatus.Text = $"Выбрано форматов для экспорта: {formatCount}";
            }
        }

        private void BtnBrowseOutput_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Выберите папку для сохранения экспортированных файлов";
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    TxtOutputDir.Text = dialog.SelectedPath;
                }
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            var selectedItems = AllSheets.Where(s => s.IsSelected).ToList();
            if (selectedItems.Count == 0)
            {
                MessageBox.Show("Пожалуйста, выберите хотя бы один лист для экспорта.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var profile = BuildProfile();
            if (!profile.Pdf.IsEnabled && !profile.Dwg.IsEnabled && !profile.Dwf.IsEnabled && !profile.Img.IsEnabled)
            {
                MessageBox.Show("Пожалуйста, включите хотя бы один формат экспорта (PDF, DWG, DWF или Изображения).", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string outDir = profile.OutputDirectory;
            if (string.IsNullOrWhiteSpace(outDir))
            {
                MessageBox.Show("Пожалуйста, укажите папку для сохранения файлов.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!Directory.Exists(outDir))
            {
                try { Directory.CreateDirectory(outDir); }
                catch (Exception ex)
                {
                    MessageBox.Show($"Не удалось создать папку:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            Hide();

            var progress = new ProgressWindow();
            progress.SetHeaderTitle("Экспорт листов (ProSheets)");
            var progressHelper = new System.Windows.Interop.WindowInteropHelper(progress);
            progressHelper.Owner = _uiApp.MainWindowHandle;
            progress.Show();

            int totalOperations = 0;
            if (profile.Pdf.IsEnabled) totalOperations++;
            if (profile.Dwg.IsEnabled) totalOperations++;
            if (profile.Dwf.IsEnabled) totalOperations++;
            if (profile.Img.IsEnabled) totalOperations++;

            try
            {
                if (profile.Pdf.IsEnabled)
                {
                    progress.UpdateProgress("Экспорт в PDF...", 10);
                    SheetExportEngine.ExportPdfNative(_doc, selectedItems, outDir, profile.Pdf, profile, (msg, pct) =>
                    {
                        progress.UpdateProgress(msg, pct);
                    });
                }

                if (profile.Dwg.IsEnabled)
                {
                    progress.UpdateProgress("Экспорт в DWG...", 40);
                    SheetExportEngine.ExportDwg(_doc, selectedItems, outDir, profile.Dwg, profile, (msg, pct) =>
                    {
                        progress.UpdateProgress(msg, pct);
                    });
                }

                if (profile.Dwf.IsEnabled)
                {
                    progress.UpdateProgress("Экспорт в DWF...", 70);
                    SheetExportEngine.ExportDwf(_doc, selectedItems, outDir, profile.Dwf, profile, (msg, pct) =>
                    {
                        progress.UpdateProgress(msg, pct);
                    });
                }

                if (profile.Img.IsEnabled)
                {
                    progress.UpdateProgress("Экспорт изображений...", 90);
                    SheetExportEngine.ExportImages(_doc, selectedItems, outDir, profile.Img, profile, (msg, pct) =>
                    {
                        progress.UpdateProgress(msg, pct);
                    });
                }

                progress.Close();

                var openFolderResult = MessageBox.Show(
                    $"Экспорт успешно завершен!\n\nЭкспортировано листов: {selectedItems.Count}\n\nОткрыть папку с файлами?",
                    "BIMBCC | Экспорт листов",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information
                );

                if (openFolderResult == MessageBoxResult.Yes)
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = outDir,
                            UseShellExecute = true
                        });
                    }
                    catch { }
                }

                Close();
            }
            catch (Exception ex)
            {
                progress.Close();
                MessageBox.Show($"Произошла ошибка при экспорте:\n{ex.Message}", "Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
                Show();
            }
        }
    }

    internal static class FormatHelper
    {
        public static string GetPaperFormatName(double widthMm, double heightMm)
        {
            double maxDim = Math.Max(widthMm, heightMm);
            double minDim = Math.Min(widthMm, heightMm);

            if (Math.Abs(minDim - 210) < 15 && Math.Abs(maxDim - 297) < 15) return "A4";
            if (Math.Abs(minDim - 297) < 15 && Math.Abs(maxDim - 420) < 15) return "A3";
            if (Math.Abs(minDim - 420) < 15 && Math.Abs(maxDim - 594) < 15) return "A2";
            if (Math.Abs(minDim - 594) < 15 && Math.Abs(maxDim - 841) < 15) return "A1";
            if (Math.Abs(minDim - 841) < 15 && Math.Abs(maxDim - 1189) < 15) return "A0";

            if (Math.Abs(minDim - 297) < 15 && Math.Abs(maxDim - 630) < 15) return "A4x3";
            if (Math.Abs(minDim - 297) < 15 && Math.Abs(maxDim - 841) < 15) return "A4x4";
            if (Math.Abs(minDim - 420) < 15 && Math.Abs(maxDim - 841) < 15) return "A3x3";
            if (Math.Abs(minDim - 420) < 15 && Math.Abs(maxDim - 1189) < 15) return "A3x4";

            return $"{Math.Round(maxDim)}x{Math.Round(minDim)}";
        }
    }
}
