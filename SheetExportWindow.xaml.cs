using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Visibility = System.Windows.Visibility;

namespace BCCPlugIn
{
    public partial class SheetExportWindow : Window
    {
        private readonly Document _doc;
        private readonly UIApplication _uiApp;
        private readonly bool _gostAvailable;
        private bool _isInitialized = false;
        private bool _changingSelection;
        private bool _exporting;
        public ObservableCollection<SheetExportItem> AllSheets { get; set; } = new ObservableCollection<SheetExportItem>();
        public ObservableCollection<SheetExportItem> FilteredSheets { get; set; } = new ObservableCollection<SheetExportItem>();

        public SheetExportWindow(UIApplication uiapp)
        {
            _uiApp = uiapp;
            _doc = uiapp?.ActiveUIDocument?.Document;

            InitializeComponent();
            SetWindowIcon();

            _gostAvailable = GostPdfSheetPrinter.IsAvailable;
            GostPdfOption.IsEnabled = _gostAvailable;
            CmbPdfEngine.SelectedIndex = _gostAvailable ? 1 : 0;
            LoadSheets();
            PopulateDisciplines();
            SetDefaultOutputDir();
            _isInitialized = true;
            UpdateExportOptions();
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
                .Where(s => !s.IsTemplate && !s.IsPlaceholder && s.CanBePrinted)
                .OrderBy(s => s.SheetNumber)
                .ToList();

            AllSheets.Clear();
            var uiDoc = _uiApp.ActiveUIDocument;
            var selectedIds = new HashSet<ElementId>(uiDoc.Selection.GetElementIds());
            selectedIds.IntersectWith(sheets.Select(s => s.Id));
            if (selectedIds.Count == 0 && uiDoc.ActiveView is ViewSheet current)
                selectedIds.Add(current.Id);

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
                    IsSelected = selectedIds.Contains(s.Id),
                    SheetId = s.Id,
                    SheetNumber = s.SheetNumber ?? string.Empty,
                    SheetName = s.Name ?? string.Empty,
                    Discipline = GetSheetDiscipline(s),
                    CurrentRevision = revStr
                };

                DetectSheetDimensions(s, item);

                item.PropertyChanged += (sender, e) =>
                {
                    if (!_changingSelection && e.PropertyName == nameof(SheetExportItem.IsSelected))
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
                if (p != null && p.StorageType == StorageType.String && p.HasValue && !string.IsNullOrWhiteSpace(p.AsString()))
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

        private static void DetectSheetDimensions(ViewSheet sheet, SheetExportItem item)
        {
            var bounds = sheet.Outline;
            double w = UnitUtils.ConvertFromInternalUnits(bounds.Max.U - bounds.Min.U, UnitTypeId.Millimeters);
            double h = UnitUtils.ConvertFromInternalUnits(bounds.Max.V - bounds.Min.V, UnitTypeId.Millimeters);
            item.WidthMm = w;
            item.HeightMm = h;
            item.Orientation = w >= h ? "Альбомная" : "Книжная";
            item.PaperSizeName = FormatHelper.GetPaperFormatName(w, h);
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
            ApplyFilter();
        }

        private void CmbPdfEngine_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitialized) UpdateExportOptions();
        }

        private void PdfCombineRadio_Changed(object sender, RoutedEventArgs e)
        {
            if (_isInitialized) UpdateExportOptions();
        }

        private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
        {
            ChangeVisibleSelection(true);
        }

        private void BtnUnselectAll_Click(object sender, RoutedEventArgs e)
        {
            ChangeVisibleSelection(false);
        }

        private void BtnInvertSelection_Click(object sender, RoutedEventArgs e)
        {
            ChangeVisibleSelection(null);
        }

        private void ChangeVisibleSelection(bool? selected)
        {
            _changingSelection = true;
            try
            {
                foreach (var sheet in FilteredSheets)
                    sheet.IsSelected = selected ?? !sheet.IsSelected;
            }
            finally
            {
                _changingSelection = false;
                UpdateSelectionSummary();
            }
        }

        private void UpdateSelectionSummary()
        {
            if (AllSheets == null) return;
            int selectedCount = AllSheets.Count(s => s.IsSelected);
            int total = AllSheets.Count;
            if (TxtSelectionSummary != null)
            {
                int hidden = selectedCount - FilteredSheets.Count(s => s.IsSelected);
                TxtSelectionSummary.Text = $"Выбрано {selectedCount} из {total}" +
                    (hidden > 0 ? $" · вне фильтра {hidden}" : "");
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
            profile.Pdf.ColorDepth = CmbPdfColor.SelectedIndex == 1 ? ColorDepthType.GrayScale
                : CmbPdfColor.SelectedIndex == 2 ? ColorDepthType.BlackLine : ColorDepthType.Color;
            profile.Pdf.SanitizeQuotesAndSymbols = profile.Pdf.UseNativeEngine && ChkPdfSanitizeQuotes.IsChecked == true;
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
            if (_isInitialized) UpdateExportOptions();
        }

        private void UpdateExportOptions()
        {
            bool gost = CmbPdfEngine.SelectedIndex == 1;
            bool combine = RadPdfCombine.IsChecked == true;
            PnlCombinedName.Visibility = combine ? Visibility.Visible : Visibility.Collapsed;
            ChkPdfSanitizeQuotes.IsEnabled = !gost;
            ChkPdfSanitizeQuotes.Visibility = gost ? Visibility.Collapsed : Visibility.Visible;

            var formats = new List<string>();
            if (ChkExportPdf.IsChecked == true)
            {
                formats.Add((gost ? "PDF для ГОСТ" : "PDF Revit") + (combine ? " · один файл" : " · по листам"));
                TxtExportHint.Text = gost
                    ? "Формат и ориентация подбираются для каждого листа. До конца экспорта не отправляйте другие задания в PDF24."
                    : _gostAvailable
                        ? "Для GOST Common и ISOCPEUR выберите «PDF для ГОСТ» на вкладке «Форматы экспорта»."
                        : "PDF24 недоступен. Встроенный экспорт Revit может исказить символы в GOST Common и ISOCPEUR.";
            }
            else
            {
                TxtExportHint.Text = "Отметьте листы и выберите папку сохранения.";
            }
            if (ChkExportDwg.IsChecked == true) formats.Add("DWG");
            if (ChkExportDwf.IsChecked == true) formats.Add("DWF / DWFx");
            if (ChkExportImg.IsChecked == true) formats.Add("Изображения");
            TxtStatus.Text = formats.Count == 0 ? "Выберите формат экспорта" : string.Join("   /   ", formats);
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
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_exporting) e.Cancel = true;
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

            int totalOperations = 0;
            if (profile.Pdf.IsEnabled) totalOperations++;
            if (profile.Dwg.IsEnabled) totalOperations++;
            if (profile.Dwf.IsEnabled) totalOperations++;
            if (profile.Img.IsEnabled) totalOperations++;

            var progress = new ProgressWindow { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            progress.SetHeaderTitle("Экспорт листов");
            progress.Closing += (s, args) => args.Cancel = _exporting;
            int completed = 0;
            void Report(string status, double percent)
            {
                double withinStep = Math.Max(0, Math.Min(100, percent));
                progress.UpdateProgress(status, (completed * 100 + withinStep) / totalOperations);
            }

            // Keep ShowDialog active so a retry remains in the original Revit command.
            _exporting = true;
            ExportContent.IsEnabled = false;
            Exception failure = null;
            try
            {
                progress.Show();
                if (profile.Pdf.IsEnabled)
                {
                    Report(profile.Pdf.UseNativeEngine ? "Экспорт PDF из Revit…" : "Подготовка печати через PDF24…", 0);
                    SheetExportEngine.ExportPdf(_doc, selectedItems, outDir, profile.Pdf, profile, Report);
                    completed++;
                }

                if (profile.Dwg.IsEnabled)
                {
                    Report("Экспорт в DWG…", 0);
                    SheetExportEngine.ExportDwg(_doc, selectedItems, outDir, profile.Dwg, profile, Report);
                    completed++;
                }

                if (profile.Dwf.IsEnabled)
                {
                    Report("Экспорт в DWF…", 0);
                    SheetExportEngine.ExportDwf(_doc, selectedItems, outDir, profile.Dwf, profile, Report);
                    completed++;
                }

                if (profile.Img.IsEnabled)
                {
                    Report("Экспорт изображений…", 0);
                    SheetExportEngine.ExportImages(_doc, selectedItems, outDir, profile.Img, profile, Report);
                    completed++;
                }
                progress.UpdateProgress("Экспорт завершён", 100);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                _exporting = false;
                progress.Close();
                ExportContent.IsEnabled = true;
            }

            if (failure != null)
            {
                MessageBox.Show(this, failure.Message, "BIMBCC | Ошибка экспорта", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var openFolder = MessageBox.Show(this,
                $"Экспорт завершён. Листов в комплекте — {selectedItems.Count}.\n{TxtStatus.Text}\n\n{outDir}\n\nОткрыть папку с файлами?",
                "BIMBCC | Экспорт листов", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (openFolder == MessageBoxResult.Yes)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = outDir,
                        UseShellExecute = true
                    });
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "Не удалось открыть папку", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            DialogResult = true;
        }
    }

    internal static class FormatHelper
    {
        public static string GetPaperFormatName(double widthMm, double heightMm)
        {
            double maxDim = Math.Max(widthMm, heightMm);
            double minDim = Math.Min(widthMm, heightMm);

            bool Matches(double shortSide, double longSide) =>
                Math.Abs(minDim - shortSide) <= 1.5 && Math.Abs(maxDim - longSide) <= 1.5;
            if (Matches(210, 297)) return "A4";
            if (Matches(297, 420)) return "A3";
            if (Matches(420, 594)) return "A2";
            if (Matches(594, 841)) return "A1";
            if (Matches(841, 1189)) return "A0";
            if (Matches(297, 630)) return "A4×3";
            if (Matches(297, 841)) return "A4×4";
            if (Matches(420, 891)) return "A3×3";
            if (Matches(420, 1189)) return "A3×4";

            return $"{widthMm:0.#}×{heightMm:0.#}";
        }
    }
}
