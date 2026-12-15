using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    public partial class DuctSplitterWindow : Window
    {
        private readonly Document _doc;
        private readonly UIDocument _uidoc;
        private bool _isInitialized = false;

        public DuctSplitterWindow(Document doc, UIDocument uidoc)
        {
            _doc = doc;
            _uidoc = uidoc;

            InitializeComponent();

            PopulateSystems();
            AutoDetectScope();
            _isInitialized = true;
            UpdateDuctCount();
        }

        private void PopulateSystems()
        {
            try
            {
                if (_doc == null) return;
                var systems = DuctSplitterEngine.GetMechanicalSystemNames(_doc);
                SystemComboBox.ItemsSource = systems;
                if (systems.Count > 0) SystemComboBox.SelectedIndex = 0;
            }
            catch { }
        }

        private void AutoDetectScope()
        {
            try
            {
                if (_uidoc != null && _doc != null)
                {
                    var sel = _uidoc.Selection?.GetElementIds();
                    int ductSelCount = 0;
                    if (sel != null && sel.Count > 0)
                    {
                        foreach (var id in sel)
                        {
                            var elem = _doc.GetElement(id);
                            if (elem is Autodesk.Revit.DB.Mechanical.Duct)
                            {
                                ductSelCount++;
                            }
                        }
                    }

                    if (ductSelCount > 0)
                    {
                        ScopeSelectionRadio.IsChecked = true;
                        ScopeSelectionRadio.Content = $"Выбранные воздуховоды ({ductSelCount} шт.)";
                    }
                    else
                    {
                        ScopeActiveViewRadio.IsChecked = true;
                    }
                }
                else
                {
                    ScopeActiveViewRadio.IsChecked = true;
                }
            }
            catch
            {
                ScopeActiveViewRadio.IsChecked = true;
            }
        }

        private DuctSplitterOptions BuildOptions()
        {
            var options = new DuctSplitterOptions();

            if (SegmentLengthTextBox != null &&
                double.TryParse(SegmentLengthTextBox.Text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double segLen) && segLen > 0)
            {
                options.SegmentLengthMm = segLen;
            }

            if (MinLastSegmentTextBox != null &&
                double.TryParse(MinLastSegmentTextBox.Text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double minLast) && minLast >= 0)
            {
                options.MinLastSegmentMm = minLast;
            }

            if (EvenSegmentsRadio?.IsChecked == true) options.SplitMode = DuctSplitMode.EvenSegments;
            else if (BothEndsRadio?.IsChecked == true) options.SplitMode = DuctSplitMode.BothEnds;
            else options.SplitMode = DuctSplitMode.FixedLength;

            if (ScopeSelectionRadio?.IsChecked == true) options.Scope = DuctSplitScope.Selection;
            else if (ScopeActiveViewRadio?.IsChecked == true) options.Scope = DuctSplitScope.ActiveView;
            else options.Scope = DuctSplitScope.EntireProject;

            options.IncludeRectangular = RectangularCheckBox?.IsChecked == true;
            options.IncludeRound = RoundCheckBox?.IsChecked == true;
            options.IncludeOval = OvalCheckBox?.IsChecked == true;

            options.SystemFilter = SystemComboBox?.SelectedItem as string ?? "Все системы";

            return options;
        }

        private void UpdateDuctCount()
        {
            if (!_isInitialized || _doc == null) return;

            try
            {
                var options = BuildOptions();
                var ducts = DuctSplitterEngine.GetDucts(_doc, _uidoc, options);
                if (StatusTextBlock != null)
                {
                    StatusTextBlock.Text = $"Воздуховодов для обработки: {ducts.Count} шт.";
                }
            }
            catch
            {
                if (StatusTextBlock != null)
                {
                    StatusTextBlock.Text = "Готов к работе.";
                }
            }
        }

        private void PresetLength_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag != null)
            {
                SegmentLengthTextBox.Text = btn.Tag.ToString();
                UpdateDuctCount();
            }
        }

        private void ScopeRadio_Checked(object sender, RoutedEventArgs e)
        {
            UpdateDuctCount();
        }

        private void Filter_Changed(object sender, RoutedEventArgs e)
        {
            UpdateDuctCount();
        }

        private void SystemComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateDuctCount();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Execute_Click(object sender, RoutedEventArgs e)
        {
            var options = BuildOptions();
            if (options.SegmentLengthMm <= 0)
            {
                MessageBox.Show(this, "Пожалуйста, укажите корректную длину сегмента (> 0 мм).", "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var ducts = DuctSplitterEngine.GetDucts(_doc, _uidoc, options);
            if (ducts.Count == 0)
            {
                MessageBox.Show(this, "Не найдено воздуховодов, соответствующих выбранным критериям и фильтрам.", "Информация", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SplitProgressBar.Visibility = System.Windows.Visibility.Visible;
            SplitProgressBar.IsIndeterminate = true;
            StatusTextBlock.Text = $"Разрезка {ducts.Count} воздуховодов...";

            try
            {
                using (Transaction tx = new Transaction(_doc, "BIMBCC: Разрезка воздуховодов"))
                {
                    tx.Start();

                    var result = DuctSplitterEngine.SplitDucts(_doc, ducts, options);

                    if (result.TotalCutsCount > 0)
                    {
                        tx.Commit();
                        SplitProgressBar.Visibility = System.Windows.Visibility.Collapsed;

                        string msg = $"Разрезка успешно завершена!\n\nОбработано воздуховодов: {result.ProcessedDuctsCount}\nВыполнено разрезов с установкой соединителей: {result.TotalCutsCount}";
                        if (result.Errors.Count > 0)
                        {
                            msg += $"\n\nПредупреждения ({result.Errors.Count}):\n" + string.Join("\n", result.Errors.Take(5));
                        }

                        MessageBox.Show(this, msg, "BIMBCC | Разрезка воздуховодов", MessageBoxButton.OK, MessageBoxImage.Information);
                        Close();
                    }
                    else
                    {
                        tx.RollBack();
                        SplitProgressBar.Visibility = System.Windows.Visibility.Collapsed;
                        StatusTextBlock.Text = "Разрезка не выполнена.";

                        string msg = "Ни один воздуховод не был разрезан (возможно, их длина меньше заданной длины сегмента).";
                        if (result.Errors.Count > 0)
                        {
                            msg += "\n\nОшибки:\n" + string.Join("\n", result.Errors);
                        }
                        MessageBox.Show(this, msg, "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            }
            catch (Exception ex)
            {
                SplitProgressBar.Visibility = System.Windows.Visibility.Collapsed;
                StatusTextBlock.Text = "Ошибка выполнения.";
                MessageBox.Show(this, $"Критическая ошибка при разрезке воздуховодов:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
