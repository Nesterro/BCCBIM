using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;

namespace BCCPlugIn
{
    public partial class LandXmlImportWindow : Window
    {
        private readonly Document _doc;
        private string _loadedFilePath = "";
        private LandXmlUnitMode _detectedUnit = LandXmlUnitMode.Meters;
        private ObservableCollection<LandXmlSurfaceItem> _surfaces = new ObservableCollection<LandXmlSurfaceItem>();

        public LandXmlImportWindow(Document doc)
        {
            InitializeComponent();
            _doc = doc;

            PopulateToposolidTypesAndLevels();
            SurfacesDataGrid.ItemsSource = _surfaces;
        }

        private void PopulateToposolidTypesAndLevels()
        {
            try
            {
                var types = LandXmlImportEngine.GetToposolidTypes(_doc);
                ToposolidTypeComboBox.ItemsSource = types;
                if (types.Count > 0) ToposolidTypeComboBox.SelectedIndex = 0;

                var levels = LandXmlImportEngine.GetLevels(_doc);
                LevelComboBox.ItemsSource = levels;
                if (levels.Count > 0) LevelComboBox.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Ошибка загрузки типов Toposolid и уровней:\n{ex.Message}", "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BrowseXml_Click(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog ofd = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Файлы LandXML (*.xml;*.landxml)|*.xml;*.landxml|Все файлы (*.*)|*.*",
                Title = "Выберите файл LandXML из Autodesk Civil 3D"
            };

            if (ofd.ShowDialog() == true)
            {
                LoadLandXmlFile(ofd.FileName);
            }
        }

        private void LoadLandXmlFile(string filePath)
        {
            try
            {
                _loadedFilePath = filePath;
                XmlFilePathTextBox.Text = filePath;
                ProgressStatusTextBlock.Text = "Анализ файла LandXML...";

                var (parsedSurfaces, detectedUnit) = LandXmlParser.Parse(filePath);
                _detectedUnit = detectedUnit;

                _surfaces.Clear();
                foreach (var surf in parsedSurfaces)
                {
                    surf.PropertyChanged += (s, e) => UpdateSurfacesCount();
                    _surfaces.Add(surf);
                }

                UpdateSurfacesCount();

                string unitName = detectedUnit == LandXmlUnitMode.Millimeters ? "Миллиметры" :
                                 detectedUnit == LandXmlUnitMode.Feet ? "Футы" : "Метры";
                ProgressStatusTextBlock.Text = $"Найдено поверхностей: {_surfaces.Count}. Определенные единицы: {unitName}.";

                if (_surfaces.Count == 0)
                {
                    MessageBox.Show(this, "В выбранном XML-файле не обнаружено элементов <Surface> с координатами точек.", "Информация", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Ошибка чтения LandXML:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                ProgressStatusTextBlock.Text = "Ошибка загрузки файла.";
            }
        }

        private void ImportTypeRadio_Checked(object sender, RoutedEventArgs e)
        {
            if (ToposolidSettingsBorder == null) return;

            bool isToposolid = ToposolidRadio?.IsChecked == true;
            ToposolidSettingsBorder.Visibility = isToposolid ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        }

        private void SurfaceCheckBox_Click(object sender, RoutedEventArgs e)
        {
            UpdateSurfacesCount();
        }

        private void SelectAllSurfaces_Click(object sender, RoutedEventArgs e)
        {
            foreach (var s in _surfaces) s.IsSelected = true;
            UpdateSurfacesCount();
        }

        private void DeselectAllSurfaces_Click(object sender, RoutedEventArgs e)
        {
            foreach (var s in _surfaces) s.IsSelected = false;
            UpdateSurfacesCount();
        }

        private void UpdateSurfacesCount()
        {
            int selected = _surfaces.Count(s => s.IsSelected);
            SurfacesCountTextBlock.Text = $"Выбрано: {selected} из {_surfaces.Count}";
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Execute_Click(object sender, RoutedEventArgs e)
        {
            var selectedSurfaces = _surfaces.Where(s => s.IsSelected).ToList();
            if (selectedSurfaces.Count == 0)
            {
                MessageBox.Show(this, "Пожалуйста, выберите хотя бы одну поверхность для импорта.", "Предупреждение", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Parse options
            LandXmlImportOptions options = new LandXmlImportOptions
            {
                FilePath = _loadedFilePath,
                ImportType = ToposolidRadio.IsChecked == true ? LandXmlImportType.Toposolid : LandXmlImportType.DirectShapeMesh,
                SimplifyPoints = SimplifyPointsCheckBox.IsChecked == true
            };

            // Toposolid Type & Level
            if (options.ImportType == LandXmlImportType.Toposolid)
            {
                var selectedType = ToposolidTypeComboBox.SelectedItem as ToposolidType;
                var selectedLevel = LevelComboBox.SelectedItem as Level;

                if (selectedType != null) options.ToposolidTypeId = selectedType.Id;
                if (selectedLevel != null) options.LevelId = selectedLevel.Id;
            }

            // Coordinate Origin
            switch (CoordOriginComboBox.SelectedIndex)
            {
                case 1:
                    options.CoordMode = LandXmlCoordinateMode.ProjectBasePoint;
                    break;
                case 2:
                    options.CoordMode = LandXmlCoordinateMode.SurveyPoint;
                    break;
                default:
                    options.CoordMode = LandXmlCoordinateMode.InternalOrigin;
                    break;
            }

            // Coordinate Order
            options.CoordOrder = CoordOrderComboBox.SelectedIndex == 1
                ? LandXmlCoordinateOrder.NorthingEasting
                : LandXmlCoordinateOrder.EastingNorthing;

            // Units
            switch (UnitsComboBox.SelectedIndex)
            {
                case 1:
                    options.UnitMode = LandXmlUnitMode.Meters;
                    break;
                case 2:
                    options.UnitMode = LandXmlUnitMode.Millimeters;
                    break;
                case 3:
                    options.UnitMode = LandXmlUnitMode.Feet;
                    break;
                default:
                    options.UnitMode = LandXmlUnitMode.Auto;
                    break;
            }

            // Elevation Offset
            if (double.TryParse(ElevationOffsetTextBox.Text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double elevOffset))
            {
                options.ElevationOffsetMeters = elevOffset;
            }

            ProgressStatusTextBlock.Text = "Создание элементов топографии в Revit...";
            ImportProgressBar.Value = 20;

            try
            {
                using (Transaction tx = new Transaction(_doc, "BIMBCC: Импорт топографии LandXML"))
                {
                    tx.Start();

                    var (successCount, errors) = LandXmlImportEngine.ImportSurfaces(_doc, selectedSurfaces, options, _detectedUnit);

                    ImportProgressBar.Value = 100;

                    if (successCount > 0)
                    {
                        tx.Commit();
                        ProgressStatusTextBlock.Text = $"Готово! Создано поверхностей: {successCount}.";

                        string summary = $"Успешно импортировано поверхностей в проект: {successCount} из {selectedSurfaces.Count}.";
                        if (errors.Count > 0)
                        {
                            summary += $"\n\nПредупреждения:\n" + string.Join("\n", errors);
                        }

                        MessageBox.Show(this, summary, "BIMBCC | Импорт топографии", MessageBoxButton.OK, MessageBoxImage.Information);
                        Close();
                    }
                    else
                    {
                        tx.RollBack();
                        ProgressStatusTextBlock.Text = "Ошибка импорта.";
                        string errMsg = string.Join("\n", errors);
                        MessageBox.Show(this, $"Не удалось импортировать поверхности:\n{errMsg}", "Ошибка импорта", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                ProgressStatusTextBlock.Text = "Ошибка при выполнении.";
                MessageBox.Show(this, $"Критическая ошибка при создании топографии:\n{ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
