using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    public class App : IExternalApplication
    {
        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                // Create Ribbon Tab
                string tabName = "BIMBCC";
                try
                {
                    application.CreateRibbonTab(tabName);
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException)
                {
                    // Tab already exists
                }

                string thisAssemblyPath = Assembly.GetExecutingAssembly().Location;
                Assembly assembly = Assembly.GetExecutingAssembly();

                // Icon helper function for 32x32 (Ribbon) and 16x16 (Quick Access Toolbar)
                Func<string, bool, BitmapImage> getIcon = (name, isSmall) =>
                    GetEmbeddedImage(assembly, $"BCCPlugIn.Resources.{name}{(isSmall ? "_small" : "")}.png");

                // ----------------------------------------------------
                // 1. Panel "Экспорт"
                // ----------------------------------------------------
                string exportPanelName = "Экспорт";
                RibbonPanel exportPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == exportPanelName)
                                       ?? application.CreateRibbonPanel(tabName, exportPanelName);

                PushButtonData sheetExportButtonData = new PushButtonData("BccSheetExportButton", "Экспорт\nлистов", thisAssemblyPath, typeof(SheetExportCommand).FullName)
                {
                    ToolTip = "Пакетный экспорт листов в PDF, DWG, DWF и растровые изображения без искажения шрифтов (аналог DiRoots ProSheets).",
                    LargeImage = getIcon("pdf_export_icon", false),
                    Image = getIcon("pdf_export_icon", true)
                };
                exportPanel.AddItem(sheetExportButtonData);

                PushButtonData gostPdfButton = new PushButtonData("BccGostPdfPrintButton", "PDF для\nГОСТ", thisAssemblyPath, typeof(GostPdfPrintCommand).FullName)
                {
                    ToolTip = "Печать открытого листа через PDF24 для корректного отображения символов в GOST Common и ISOCPEUR.",
                    LargeImage = getIcon("pdf_export_icon", false),
                    Image = getIcon("pdf_export_icon", true)
                };
                exportPanel.AddItem(gostPdfButton);

                PushButtonData schedulePackButtonData = new PushButtonData("BccSchedulePackButton", "Пакет\nспецификаций", thisAssemblyPath, typeof(SchedulePackCommand).FullName)
                {
                    ToolTip = "Пакетный экспорт спецификаций проекта в CSV / TXT формат.",
                    LargeImage = getIcon("schedule_pack_icon", false),
                    Image = getIcon("schedule_pack_icon", true)
                };
                exportPanel.AddItem(schedulePackButtonData);

                PushButtonData landXmlButtonData = new PushButtonData("BccLandXmlButton", "Топография\nCivil XML", thisAssemblyPath, typeof(LandXmlImportCommand).FullName)
                {
                    ToolTip = "Импорт рельефа и поверхностей из XML (LandXML Autodesk Civil 3D) в Toposolid или 3D TIN сетку.",
                    LargeImage = getIcon("cad_manager_icon", false),
                    Image = getIcon("cad_manager_icon", true)
                };
                exportPanel.AddItem(landXmlButtonData);

                // ----------------------------------------------------
                // 2. Panel "Моделирование"
                // ----------------------------------------------------
                string modelPanelName = "Моделирование";
                RibbonPanel modelPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == modelPanelName)
                                      ?? application.CreateRibbonPanel(tabName, modelPanelName);

                PushButtonData hangersButtonData = new PushButtonData("BccHangersButton", "Расстановка\nкрепежа", thisAssemblyPath, typeof(HangersCommand).FullName)
                {
                    ToolTip = "Автоматическая расстановка крепежа для инженерных сетей с заданным шагом.",
                    LargeImage = getIcon("hangers_icon", false),
                    Image = getIcon("hangers_icon", true)
                };
                modelPanel.AddItem(hangersButtonData);

                PushButtonData ductSplitterButtonData = new PushButtonData("BccDuctSplitterButton", "Разрезка\nвоздуховодов", thisAssemblyPath, typeof(DuctSplitterCommand).FullName)
                {
                    ToolTip = "Автоматическая разрезка воздуховодов на сегменты заданной длины с установкой соединительных муфт.",
                    LargeImage = getIcon("mep_align_icon", false),
                    Image = getIcon("mep_align_icon", true)
                };
                modelPanel.AddItem(ductSplitterButtonData);

                PushButtonData openingsButtonData = new PushButtonData("BccOpeningsButton", "Задание на\nотверстия", thisAssemblyPath, typeof(OpeningsCommand).FullName)
                {
                    ToolTip = "Автоматическая расстановка отверстий в стенах и перекрытиях на пересечении с инженерными сетями.",
                    LargeImage = getIcon("openings_icon", false),
                    Image = getIcon("openings_icon", true)
                };
                modelPanel.AddItem(openingsButtonData);



                PushButtonData levelingButtonData = new PushButtonData("BccLevelingButton", "Привязка к\nуровням", thisAssemblyPath, typeof(LevelingCommand).FullName)
                {
                    ToolTip = "Автоматическая привязка элементов к ближайшим уровням по высоте.",
                    LargeImage = getIcon("leveling_icon", false),
                    Image = getIcon("leveling_icon", true)
                };
                modelPanel.AddItem(levelingButtonData);

                PushButtonData heatLossButtonData = new PushButtonData("BccHeatLossButton", "Тепло-\nпотери", thisAssemblyPath, typeof(HeatLossCommand).FullName)
                {
                    ToolTip = "Расстановка кубиков теплопотерь по ограждающим конструкциям помещений и создание спецификации.",
                    LargeImage = getIcon("heat_loss_icon", false),
                    Image = getIcon("heat_loss_icon", true)
                };
                modelPanel.AddItem(heatLossButtonData);

                // ----------------------------------------------------
                // 3. Panel "Параметры"
                // ----------------------------------------------------
                string paramPanelName = "Параметры";
                RibbonPanel paramPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == paramPanelName)
                                      ?? application.CreateRibbonPanel(tabName, paramPanelName);

                PushButtonData paramRulesButtonData = new PushButtonData("BccParamRulesButton", "Редактор\nправил", thisAssemblyPath, typeof(ParamRulesCommand).FullName)
                {
                    ToolTip = "Редактор правил LTools: фильтрация элементов, целевой параметр и конструктор значений по формулам.",
                    LargeImage = getIcon("rules_editor_icon", false),
                    Image = getIcon("rules_editor_icon", true)
                };
                paramPanel.AddItem(paramRulesButtonData);

                PushButtonData batchParamsButtonData = new PushButtonData("BccBatchParamsButton", "Пакетные\nпараметры", thisAssemblyPath, typeof(BatchParamsCommand).FullName)
                {
                    ToolTip = "Пакетное добавление общих параметров из файла ФОП в категории проекта Revit (аналог ModPlus и DiRoots).",
                    LargeImage = getIcon("batch_params_icon", false),
                    Image = getIcon("batch_params_icon", true)
                };
                paramPanel.AddItem(batchParamsButtonData);

                // ----------------------------------------------------
                // 4. Panel "Виды"
                // ----------------------------------------------------
                string viewsPanelName = "Виды";
                RibbonPanel viewsPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == viewsPanelName)
                                      ?? application.CreateRibbonPanel(tabName, viewsPanelName);

                PushButtonData filterCopyButtonData = new PushButtonData("BccFilterCopyButton", "Копирование\nфильтров", thisAssemblyPath, typeof(FilterCopyCommand).FullName)
                {
                    ToolTip = "Пакетное копирование фильтров видов и переопределений графики между видами и шаблонами видов.",
                    LargeImage = getIcon("filter_copy_icon", false),
                    Image = getIcon("filter_copy_icon", true)
                };
                viewsPanel.AddItem(filterCopyButtonData);

                PushButtonData viewIn3dButtonData = new PushButtonData("BccViewIn3DButton", "3D\nподрезка", thisAssemblyPath, typeof(ViewIn3DCommand).FullName)
                {
                    ToolTip = "Быстрое создание 3D-вида подрезкой по выделенным элементам или помещению.",
                    LargeImage = getIcon("view_in_3d_icon", false),
                    Image = getIcon("view_in_3d_icon", true)
                };
                viewsPanel.AddItem(viewIn3dButtonData);

                PushButtonData systemSchemesButton = new PushButtonData("BccSystemSchemesButton", "3D-схемы\nсистем", thisAssemblyPath, typeof(SystemSchemesCommand).FullName)
                {
                    ToolTip = "Создание 3D-видов вентиляции и трубопроводов со скрытыми связями, импортом и посторонними категориями.",
                    LargeImage = getIcon("view_in_3d_icon", false),
                    Image = getIcon("view_in_3d_icon", true)
                };
                viewsPanel.AddItem(systemSchemesButton);

                PushButtonData copyCropBoxButtonData = new PushButtonData("BccCopyCropBoxButton", "Копировать\nобрезку", thisAssemblyPath, typeof(CopyCropBoxCommand).FullName)
                {
                    ToolTip = "Копирование границ обрезки и секущего диапазона между видами.",
                    LargeImage = getIcon("copy_crop_box_icon", false),
                    Image = getIcon("copy_crop_box_icon", true)
                };
                viewsPanel.AddItem(copyCropBoxButtonData);

                // Add SumParameters, BaseLevel, WorldOrientation to Parameters panel
                PushButtonData sumParamsButtonData = new PushButtonData("BccSumParamsButton", "Сумма\nпараметров", thisAssemblyPath, typeof(SumParametersCommand).FullName)
                {
                    ToolTip = "Расчет суммы, среднего, мин/макс значений параметров для выбранных элементов.",
                    LargeImage = getIcon("sum_parameters_icon", false),
                    Image = getIcon("sum_parameters_icon", true)
                };
                paramPanel.AddItem(sumParamsButtonData);

                PushButtonData baseLevelButtonData = new PushButtonData("BccBaseLevelButton", "Базовый\nуровень", thisAssemblyPath, typeof(BaseLevelCommand).FullName)
                {
                    ToolTip = "Автоматический расчет и привязка базового уровня элементов к ближайшему нижележащему уровню.",
                    LargeImage = getIcon("base_level_icon", false),
                    Image = getIcon("base_level_icon", true)
                };
                paramPanel.AddItem(baseLevelButtonData);

                // ----------------------------------------------------
                // 4b. Panel "Аннотации"
                // ----------------------------------------------------
                string annotPanelName = "Аннотации";
                RibbonPanel annotPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == annotPanelName)
                                      ?? application.CreateRibbonPanel(tabName, annotPanelName);

                PushButtonData fontReplacerButtonData = new PushButtonData("BccFontReplacerButton", "Заменить\nшрифт", thisAssemblyPath, typeof(FontReplacerCommand).FullName)
                {
                    ToolTip = "Пакетная замена шрифта во всех текстовых и размерных стилях проекта.",
                    LargeImage = getIcon("font_replacer_icon", false),
                    Image = getIcon("font_replacer_icon", true)
                };
                annotPanel.AddItem(fontReplacerButtonData);

                PushButtonData taglessButtonData = new PushButtonData("BccTaglessButton", "Без\nмарок", thisAssemblyPath, typeof(TaglessCommand).FullName)
                {
                    ToolTip = "Поиск и выделение немаркированных элементов на активном виде.",
                    LargeImage = getIcon("tagless_icon", false),
                    Image = getIcon("tagless_icon", true)
                };
                annotPanel.AddItem(taglessButtonData);

                // ----------------------------------------------------
                // 4c. Panel "Выборка"
                // ----------------------------------------------------
                string selectPanelName = "Выборка";
                RibbonPanel selectPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == selectPanelName)
                                       ?? application.CreateRibbonPanel(tabName, selectPanelName);

                PushButtonData filterSelButtonData = new PushButtonData("BccFilterSelectionButton", "Выбор по\nфильтрам", thisAssemblyPath, typeof(FilterSelectionCommand).FullName)
                {
                    ToolTip = "Продвинутая выборка элементов по значениям параметров и условиям.",
                    LargeImage = getIcon("filter_selection_icon", false),
                    Image = getIcon("filter_selection_icon", true)
                };
                selectPanel.AddItem(filterSelButtonData);

                PushButtonData contextFilterButtonData = new PushButtonData("BccContextFilterButton", "Контекстный\nфильтр", thisAssemblyPath, typeof(ContextFilterCommand).FullName)
                {
                    ToolTip = "Быстрая выборка элементов с таким же типом и семейством.",
                    LargeImage = getIcon("context_filter_icon", false),
                    Image = getIcon("context_filter_icon", true)
                };
                selectPanel.AddItem(contextFilterButtonData);

                PushButtonData colorizerButtonData = new PushButtonData("BccColorizerButton", "Раскраска\nэлементов", thisAssemblyPath, typeof(ColorizerCommand).FullName)
                {
                    ToolTip = "Временная цветная подсвечивание элементов по значениям выбранного параметра.",
                    LargeImage = getIcon("colorizer_icon", false),
                    Image = getIcon("colorizer_icon", true)
                };
                selectPanel.AddItem(colorizerButtonData);

                // ----------------------------------------------------
                // 4d. Panel "Аудит"
                // ----------------------------------------------------
                string auditPanelName = "Аудит";
                RibbonPanel auditPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == auditPanelName)
                                      ?? application.CreateRibbonPanel(tabName, auditPanelName);

                PushButtonData cleanerButtonData = new PushButtonData("BccCleanerButton", "Очистка\nмодели", thisAssemblyPath, typeof(CleanerCommand).FullName)
                {
                    ToolTip = "Глубокая очистка неиспользуемых элементов, видов и помещений.",
                    LargeImage = getIcon("cleaner_icon", false),
                    Image = getIcon("cleaner_icon", true)
                };
                auditPanel.AddItem(cleanerButtonData);

                PushButtonData cadManagerButtonData = new PushButtonData("BccCADManagerButton", "CAD\nменеджер", thisAssemblyPath, typeof(CADManagerCommand).FullName)
                {
                    ToolTip = "Аудит и управление DWG/DXF подложками в модели.",
                    LargeImage = getIcon("cad_manager_icon", false),
                    Image = getIcon("cad_manager_icon", true)
                };
                auditPanel.AddItem(cadManagerButtonData);

                PushButtonData linksManagerButtonData = new PushButtonData("BccLinksManagerButton", "Менеджер\nсвязей", thisAssemblyPath, typeof(LinksManagerCommand).FullName)
                {
                    ToolTip = "Централизованный аудит и управление внешними RVT связями.",
                    LargeImage = getIcon("links_manager_icon", false),
                    Image = getIcon("links_manager_icon", true)
                };
                auditPanel.AddItem(linksManagerButtonData);

                PushButtonData materialManagerButtonData = new PushButtonData("BccMaterialManagerButton", "Менеджер\nматериалов", thisAssemblyPath, typeof(MaterialManagerCommand).FullName)
                {
                    ToolTip = "Просмотр и аудит материалов модели.",
                    LargeImage = getIcon("material_manager_icon", false),
                    Image = getIcon("material_manager_icon", true)
                };
                auditPanel.AddItem(materialManagerButtonData);

                // ----------------------------------------------------
                // 4e. Panel "Данные"
                // ----------------------------------------------------
                string dataPanelName = "Данные";
                RibbonPanel dataPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == dataPanelName)
                                     ?? application.CreateRibbonPanel(tabName, dataPanelName);

                PushButtonData excelImportButtonData = new PushButtonData("BccExcelImportButton", "Импорт из\nExcel", thisAssemblyPath, typeof(ExcelImportCommand).FullName)
                {
                    ToolTip = "Заполнение параметров элементов из таблиц Excel (.xlsx).",
                    LargeImage = getIcon("excel_import_icon", false),
                    Image = getIcon("excel_import_icon", true)
                };
                dataPanel.AddItem(excelImportButtonData);

                // ----------------------------------------------------
                // 4f. Panel "Отделка"
                // ----------------------------------------------------
                string finishPanelName = "Отделка";
                RibbonPanel finishPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == finishPanelName)
                                       ?? application.CreateRibbonPanel(tabName, finishPanelName);

                PushButtonData roomFinishingButtonData = new PushButtonData("BccRoomFinishingButton", "Отделка\nпомещений", thisAssemblyPath, typeof(RoomFinishingCommand).FullName)
                {
                    ToolTip = "Автоматический расчет и построение отделочных стен по контуру помещений.",
                    LargeImage = getIcon("room_finishing_icon", false),
                    Image = getIcon("room_finishing_icon", true)
                };
                finishPanel.AddItem(roomFinishingButtonData);

                PushButtonData roomFloorsButtonData = new PushButtonData("BccRoomFloorsButton", "Пол по\nпомещению", thisAssemblyPath, typeof(RoomFloorsCommand).FullName)
                {
                    ToolTip = "Автоматическое создание перекрытий чистых полов по контуру помещений.",
                    LargeImage = getIcon("room_floors_icon", false),
                    Image = getIcon("room_floors_icon", true)
                };
                finishPanel.AddItem(roomFloorsButtonData);

                // ----------------------------------------------------
                // 4g. Panel "MEP"
                // ----------------------------------------------------
                string mepPanelName = "MEP";
                RibbonPanel mepPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == mepPanelName)
                                    ?? application.CreateRibbonPanel(tabName, mepPanelName);

                PushButtonData mepBypassButtonData = new PushButtonData("BccMEPClashBypassButton", "Обход\nпересечений", thisAssemblyPath, typeof(MEPClashBypassCommand).FullName)
                {
                    ToolTip = "Автоматический обход пересечений инженерных сетей отводами.",
                    LargeImage = getIcon("mep_clash_bypass_icon", false),
                    Image = getIcon("mep_clash_bypass_icon", true)
                };
                mepPanel.AddItem(mepBypassButtonData);

                PushButtonData mepConnectButtonData = new PushButtonData("BccMEPConnectButton", "MEP\nсоединения", thisAssemblyPath, typeof(MEPConnectCommand).FullName)
                {
                    ToolTip = "Быстрое соединение коннекторов инженерных сетей.",
                    LargeImage = getIcon("mep_connect_icon", false),
                    Image = getIcon("mep_connect_icon", true)
                };
                mepPanel.AddItem(mepConnectButtonData);

                PushButtonData mepRotateButtonData = new PushButtonData("BccMEPRotateButton", "MEP\nвращение", thisAssemblyPath, typeof(MEPRotateCommand).FullName)
                {
                    ToolTip = "Вращение элементов MEP вокруг оси присоединения.",
                    LargeImage = getIcon("mep_rotate_icon", false),
                    Image = getIcon("mep_rotate_icon", true)
                };
                mepPanel.AddItem(mepRotateButtonData);

                PushButtonData mepAlignButtonData = new PushButtonData("BccMEPAlignButton", "MEP\nвыравнивание", thisAssemblyPath, typeof(MEPAlignCommand).FullName)
                {
                    ToolTip = "Выравнивание высотных отметок воздуховодов и труб.",
                    LargeImage = getIcon("mep_align_icon", false),
                    Image = getIcon("mep_align_icon", true)
                };
                mepPanel.AddItem(mepAlignButtonData);

                // ----------------------------------------------------
                // 4h. Panel "Размеры"
                // ----------------------------------------------------
                string dimPanelName = "Размеры";
                RibbonPanel dimPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == dimPanelName)
                                    ?? application.CreateRibbonPanel(tabName, dimPanelName);

                PushButtonData planDimsButtonData = new PushButtonData("BccPlanDimensionsButton", "Размеры на\nплане", thisAssemblyPath, typeof(PlanDimensionsCommand).FullName)
                {
                    ToolTip = "Автоматическая простановка размеров на планах по стенам и проемам.",
                    LargeImage = getIcon("plan_dimensions_icon", false),
                    Image = getIcon("plan_dimensions_icon", true)
                };
                dimPanel.AddItem(planDimsButtonData);

                PushButtonData lineDimsButtonData = new PushButtonData("BccLineDimensionsButton", "Размеры вдоль\nлинии", thisAssemblyPath, typeof(LineDimensionsCommand).FullName)
                {
                    ToolTip = "Простановка размеров вдоль выбранной опорной линии.",
                    LargeImage = getIcon("line_dimensions_icon", false),
                    Image = getIcon("line_dimensions_icon", true)
                };
                dimPanel.AddItem(lineDimsButtonData);

                PushButtonData dimOffsetButtonData = new PushButtonData("BccDimensionOffsetButton", "Смещение\nразмеров", thisAssemblyPath, typeof(DimensionOffsetCommand).FullName)
                {
                    ToolTip = "Автоматическое смещение текста размеров для устранения наложений.",
                    LargeImage = getIcon("dimension_offset_icon", false),
                    Image = getIcon("dimension_offset_icon", true)
                };
                dimPanel.AddItem(dimOffsetButtonData);

                // ----------------------------------------------------
                // 4i. Panel "Помещения"
                // ----------------------------------------------------
                string roomPanelName = "Помещения";
                RibbonPanel roomPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == roomPanelName)
                                     ?? application.CreateRibbonPanel(tabName, roomPanelName);

                PushButtonData roomVolumeButtonData = new PushButtonData("BccRoomVolumeButton", "Объем\nпомещений", thisAssemblyPath, typeof(RoomVolumeCommand).FullName)
                {
                    ToolTip = "Расчет и запись объема помещений в параметр.",
                    LargeImage = getIcon("room_volume_icon", false),
                    Image = getIcon("room_volume_icon", true)
                };
                roomPanel.AddItem(roomVolumeButtonData);

                PushButtonData wallElevationsButtonData = new PushButtonData("BccWallElevationsButton", "Развертки\nстен", thisAssemblyPath, typeof(WallElevationsCommand).FullName)
                {
                    ToolTip = "Автоматическое построение видов разверток стен в помещениях.",
                    LargeImage = getIcon("wall_elevations_icon", false),
                    Image = getIcon("wall_elevations_icon", true)
                };
                roomPanel.AddItem(wallElevationsButtonData);

                // ----------------------------------------------------
                // 4j. Panel "Геометрия"
                // ----------------------------------------------------
                string geomPanelName = "Геометрия";
                RibbonPanel geomPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == geomPanelName)
                                     ?? application.CreateRibbonPanel(tabName, geomPanelName);

                PushButtonData splitByHeightButtonData = new PushButtonData("BccSplitByHeightButton", "Разделить по\nвысоте", thisAssemblyPath, typeof(SplitByHeightCommand).FullName)
                {
                    ToolTip = "Разделение стен по заданной высоте.",
                    LargeImage = getIcon("split_by_height_icon", false),
                    Image = getIcon("split_by_height_icon", true)
                };
                geomPanel.AddItem(splitByHeightButtonData);

                PushButtonData copyElementsButtonData = new PushButtonData("BccCopyElementsButton", "Копировать\nэлементы", thisAssemblyPath, typeof(CopyElementsCommand).FullName)
                {
                    ToolTip = "Пакетное копирование элементов по уровням.",
                    LargeImage = getIcon("copy_elements_icon", false),
                    Image = getIcon("copy_elements_icon", true)
                };
                geomPanel.AddItem(copyElementsButtonData);

                // ----------------------------------------------------
                // 4k. Panel "Управление"
                // ----------------------------------------------------
                string managePanelName = "Управление";
                RibbonPanel managePanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == managePanelName)
                                       ?? application.CreateRibbonPanel(tabName, managePanelName);

                PushButtonData renumberingButtonData = new PushButtonData("BccRenumberingButton", "Нумерация", thisAssemblyPath, typeof(RenumberingCommand).FullName)
                {
                    ToolTip = "Быстрая нумерация помещений, дверей и оборудования.",
                    LargeImage = getIcon("renumbering_icon", false),
                    Image = getIcon("renumbering_icon", true)
                };
                managePanel.AddItem(renumberingButtonData);

                PushButtonData hatchManagerButtonData = new PushButtonData("BccHatchManagerButton", "Штриховки", thisAssemblyPath, typeof(HatchManagerCommand).FullName)
                {
                    ToolTip = "Менеджер образцов штриховок и закрасок.",
                    LargeImage = getIcon("hatch_manager_icon", false),
                    Image = getIcon("hatch_manager_icon", true)
                };
                managePanel.AddItem(hatchManagerButtonData);

                // ----------------------------------------------------
                // 5. Panel "Сервер"
                // ----------------------------------------------------
                string serverPanelName = "Сервер";
                RibbonPanel serverPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == serverPanelName)
                                       ?? application.CreateRibbonPanel(tabName, serverPanelName);

                PushButtonData serverButtonData = new PushButtonData("BccRevitServerButton", "Скачать\nмодели", thisAssemblyPath, typeof(RevitServerCommand).FullName)
                {
                    ToolTip = "Скачивание моделей с Revit Server в локальную папку.",
                    LargeImage = getIcon("revit_server_icon", false),
                    Image = getIcon("revit_server_icon", true)
                };
                serverPanel.AddItem(serverButtonData);

                // ----------------------------------------------------
                // 6. Panel "Инфо" (Версия установленного плагина)
                // ----------------------------------------------------
                string infoPanelName = "Инфо";
                RibbonPanel infoPanel = application.GetRibbonPanels(tabName).FirstOrDefault(p => p.Name == infoPanelName)
                                     ?? application.CreateRibbonPanel(tabName, infoPanelName);

                string currentVersion = GetPluginVersion();

                PushButtonData aboutButtonData = new PushButtonData("BccAboutButton", $"BIMBCC\n{currentVersion}", thisAssemblyPath, typeof(AboutCommand).FullName)
                {
                    ToolTip = $"BIMBCC PlugIn для Autodesk Revit\nТекущая установленная версия: {currentVersion}\n\nНажмите для просмотра информации о модулях и проверки обновлений на GitHub.",
                    LargeImage = getIcon("logo", false) ?? getIcon("rules_editor_icon", false),
                    Image = getIcon("logo", true) ?? getIcon("rules_editor_icon", true)
                };
                infoPanel.AddItem(aboutButtonData);

                // ----------------------------------------------------
                // 7. Custom Tab Logo Header (ModPlus style)
                // ----------------------------------------------------
                BitmapImage tabLogo = GetEmbeddedImage(assembly, "BCCPlugIn.Resources.logo.png");
                if (tabLogo != null)
                {
                    TrySetTabLogo(application, tabName, tabLogo);
                }

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("Ошибка инициализации BIMBCC PlugIn", ex.Message);
                return Result.Failed;
            }
        }

        public static string GetPluginVersion()
        {
            try
            {
                string asmLoc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(asmLoc))
                {
                    string dir = Path.GetDirectoryName(asmLoc);
                    string vFile = Path.Combine(dir, "version.txt");
                    if (File.Exists(vFile))
                    {
                        string txt = File.ReadAllText(vFile).Trim();
                        if (!string.IsNullOrEmpty(txt)) return txt;
                    }
                }
            }
            catch { }

            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) return $"v{v.Major}.{v.Minor}.{v.Build}";
            }
            catch { }

            return "v3.15.0";
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            return Result.Succeeded;
        }

        private void TrySetTabLogo(UIControlledApplication application, string tabName, BitmapImage logoImage)
        {
            if (logoImage == null) return;

            EventHandler<Autodesk.Revit.UI.Events.IdlingEventArgs> handler = null;
            handler = (s, e) =>
            {
                try
                {
                    application.Idling -= handler;
                }
                catch { }
                ApplyTabLogoWpf(tabName, logoImage);
            };

            try
            {
                application.Idling += handler;
            }
            catch { }

            ApplyTabLogoWpf(tabName, logoImage);
        }

        private void ApplyTabLogoWpf(string tabName, BitmapImage logoImage)
        {
            try
            {
                Assembly adWinAsm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "AdWindows");
                if (adWinAsm == null) return;

                Type compMgrType = adWinAsm.GetType("Autodesk.Windows.ComponentManager");
                if (compMgrType == null) return;

                PropertyInfo ribbonProp = compMgrType.GetProperty("Ribbon", BindingFlags.Public | BindingFlags.Static);
                if (ribbonProp == null) return;

                object ribbonControl = ribbonProp.GetValue(null);
                if (ribbonControl == null) return;

                if (ribbonControl is System.Windows.Threading.DispatcherObject dispatcherObj)
                {
                    dispatcherObj.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            PropertyInfo tabsProp = ribbonControl.GetType().GetProperty("Tabs");
                            if (tabsProp == null) return;

                            var tabs = tabsProp.GetValue(ribbonControl) as System.Collections.IEnumerable;
                            if (tabs == null) return;

                            object targetTab = null;
                            foreach (var tab in tabs)
                            {
                                PropertyInfo titleProp = tab.GetType().GetProperty("Title");
                                PropertyInfo idProp = tab.GetType().GetProperty("Id");
                                string title = titleProp?.GetValue(tab)?.ToString();
                                string id = idProp?.GetValue(tab)?.ToString();

                                if (title == tabName || id == tabName || (title != null && title.Contains("BIMBCC")))
                                {
                                    targetTab = tab;
                                    break;
                                }
                            }

                            if (targetTab == null) return;

                            var tabButtons = FindVisualChildren(ribbonControl as System.Windows.DependencyObject, "RibbonTabButton");
                            foreach (var btn in tabButtons)
                            {
                                PropertyInfo dataContextProp = btn.GetType().GetProperty("DataContext");
                                PropertyInfo contentProp = btn.GetType().GetProperty("Content");

                                object dc = dataContextProp?.GetValue(btn);
                                object contentVal = contentProp?.GetValue(btn);

                                if (dc == targetTab || (contentVal != null && contentVal.ToString().Contains("BIMBCC")))
                                {
                                    var stackPanel = new System.Windows.Controls.StackPanel
                                    {
                                        Orientation = System.Windows.Controls.Orientation.Horizontal,
                                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                                        Margin = new System.Windows.Thickness(0)
                                    };

                                    var redDot = new System.Windows.Shapes.Ellipse
                                    {
                                        Width = 7,
                                        Height = 7,
                                        Fill = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#C91414")),
                                        Margin = new System.Windows.Thickness(0, 0, 5, 0),
                                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                                        SnapsToDevicePixels = true
                                    };

                                    var textBlock = new System.Windows.Controls.TextBlock
                                    {
                                        Text = tabName,
                                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                                        FontWeight = System.Windows.FontWeights.SemiBold,
                                        FontSize = 11.5,
                                        Margin = new System.Windows.Thickness(0)
                                    };

                                    stackPanel.Children.Add(redDot);
                                    stackPanel.Children.Add(textBlock);

                                    contentProp?.SetValue(btn, stackPanel);
                                    break;
                                }
                            }
                        }
                        catch { }
                    }), System.Windows.Threading.DispatcherPriority.Background);
                }
            }
            catch { }
        }

        private static System.Collections.Generic.List<System.Windows.DependencyObject> FindVisualChildren(System.Windows.DependencyObject depObj, string typeName)
        {
            var results = new System.Collections.Generic.List<System.Windows.DependencyObject>();
            if (depObj == null) return results;

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(depObj);
            for (int i = 0; i < count; i++)
            {
                System.Windows.DependencyObject child = System.Windows.Media.VisualTreeHelper.GetChild(depObj, i);
                if (child != null)
                {
                    if (child.GetType().Name == typeName)
                    {
                        results.Add(child);
                    }
                    results.AddRange(FindVisualChildren(child, typeName));
                }
            }
            return results;
        }

        private BitmapImage GetEmbeddedImage(Assembly assembly, string resourcePath)
        {
            try
            {
                using (Stream stream = assembly.GetManifestResourceStream(resourcePath))
                {
                    if (stream == null) return null;

                    MemoryStream ms = new MemoryStream();
                    stream.CopyTo(ms);
                    ms.Position = 0;

                    BitmapImage image = new BitmapImage();
                    image.BeginInit();
                    image.StreamSource = ms;
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.EndInit();
                    image.Freeze();
                    return image;
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
