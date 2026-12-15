using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Autodesk.Revit.DB;

namespace BCCPlugIn
{
    public class SheetExportItem : INotifyPropertyChanged
    {
        private bool _isSelected = true;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected != value)
                {
                    _isSelected = value;
                    OnPropertyChanged(nameof(IsSelected));
                }
            }
        }

        public ElementId SheetId { get; set; }
        public string SheetNumber { get; set; } = string.Empty;
        public string SheetName { get; set; } = string.Empty;
        public string Discipline { get; set; } = string.Empty;
        public string CurrentRevision { get; set; } = string.Empty;
        public string PaperSizeName { get; set; } = "A3";
        public double WidthMm { get; set; } = 420;
        public double HeightMm { get; set; } = 297;
        public string Orientation { get; set; } = "Альбомная";

        private string _previewFileName = string.Empty;
        public string PreviewFileName
        {
            get => _previewFileName;
            set
            {
                if (_previewFileName != value)
                {
                    _previewFileName = value;
                    OnPropertyChanged(nameof(PreviewFileName));
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }

    public enum NamingParameterType
    {
        SheetNumber,
        SheetName,
        Discipline,
        CurrentRevision,
        ProjectName,
        Date,
        CustomText
    }

    public class NamingRuleSegment
    {
        public NamingParameterType ParameterType { get; set; }
        public string CustomValue { get; set; } = string.Empty;
        public string Prefix { get; set; } = string.Empty;
        public string Suffix { get; set; } = string.Empty;
    }

    public class PdfExportSettings
    {
        public bool IsEnabled { get; set; } = true;
        public bool CombineSheets { get; set; } = false;
        public string CombinedFileName { get; set; } = "Комплект чертежей";
        public bool UseNativeEngine { get; set; } = true;
        public string SelectedPrinterName { get; set; } = string.Empty;
        public ColorDepthType ColorDepth { get; set; } = ColorDepthType.Color;
        public bool AlwaysUseRaster { get; set; } = false;
        public PDFExportQualityType ExportQuality { get; set; } = PDFExportQualityType.DPI600;
        public bool HideReferencePlane { get; set; } = true;
        public bool HideUnreferencedViewTags { get; set; } = true;
        public bool HideScopeBoxes { get; set; } = true;
        public bool HideCropBoundaries { get; set; } = true;
        public bool MaskCoincidentLines { get; set; } = true;
        public bool SanitizeQuotesAndSymbols { get; set; } = true;
    }

    public class DwgExportSettings
    {
        public bool IsEnabled { get; set; } = false;
        public string ExportSetupName { get; set; } = "По умолчанию";
        public string AutoCADVersion { get; set; } = "AutoCAD 2018";
        public bool MergeViewsAndXrefs { get; set; } = true;
        public bool ExportViewsOnSheets { get; set; } = true;
        public bool ExportScopeBoxes { get; set; } = false;
        public bool ExportReferencePlanes { get; set; } = false;
        public bool ExportUnreferencedTags { get; set; } = false;
    }

    public class DwfExportSettings
    {
        public bool IsEnabled { get; set; } = false;
        public bool UseDwfX { get; set; } = true;
        public bool ExportElementData { get; set; } = true;
        public bool ExportTextures { get; set; } = true;
    }

    public class IfcExportSettings
    {
        public bool IsEnabled { get; set; } = false;
        public string IFCVersion { get; set; } = "IFC 2x3 Coordination View 2.0";
        public bool ExportCommonPropertySets { get; set; } = true;
        public bool SplitWallsAndColumnsByLevel { get; set; } = true;
        public bool ExportBaseQuantities { get; set; } = true;
    }

    public class NwcExportSettings
    {
        public bool IsEnabled { get; set; } = false;
        public bool ExportElementIds { get; set; } = true;
        public bool ExportParameters { get; set; } = true;
        public bool ExportLinks { get; set; } = false;
        public bool ConvertRoomGeometry { get; set; } = true;
    }

    public class ImageExportSettings
    {
        public bool IsEnabled { get; set; } = false;
        public string ImageFormat { get; set; } = "PNG";
        public int DPI { get; set; } = 300;
        public bool Zoom100 { get; set; } = true;
    }

    public class UnifiedExportProfile
    {
        public string OutputDirectory { get; set; } = string.Empty;
        public string NamingSeparator { get; set; } = " - ";
        public List<NamingRuleSegment> NamingSegments { get; set; } = new List<NamingRuleSegment>
        {
            new NamingRuleSegment { ParameterType = NamingParameterType.SheetNumber },
            new NamingRuleSegment { ParameterType = NamingParameterType.SheetName }
        };

        public PdfExportSettings Pdf { get; set; } = new PdfExportSettings();
        public DwgExportSettings Dwg { get; set; } = new DwgExportSettings();
        public DwfExportSettings Dwf { get; set; } = new DwfExportSettings();
        public IfcExportSettings Ifc { get; set; } = new IfcExportSettings();
        public NwcExportSettings Nwc { get; set; } = new NwcExportSettings();
        public ImageExportSettings Img { get; set; } = new ImageExportSettings();
    }
}
