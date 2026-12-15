using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;

namespace BCCPlugIn
{
    public enum LandXmlImportType
    {
        Toposolid,
        DirectShapeMesh
    }

    public enum LandXmlCoordinateMode
    {
        InternalOrigin,
        ProjectBasePoint,
        SurveyPoint
    }

    public enum LandXmlUnitMode
    {
        Auto,
        Meters,
        Millimeters,
        Feet
    }

    public enum LandXmlCoordinateOrder
    {
        EastingNorthing, // X=Easting, Y=Northing
        NorthingEasting  // X=Northing, Y=Easting
    }

    public class LandXmlSurfaceItem : INotifyPropertyChanged
    {
        private bool _isSelected = true;

        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(); }
        }

        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public int PointCount { get; set; }
        public int FaceCount { get; set; }
        public double MinElevation { get; set; }
        public double MaxElevation { get; set; }

        public string DisplayElevationRange => $"{MinElevation:F2} ... {MaxElevation:F2} м";

        // Raw coordinates parsed from LandXML (in file units)
        public Dictionary<string, double[]> RawPoints { get; set; } = new Dictionary<string, double[]>();
        public List<string[]> RawFaces { get; set; } = new List<string[]>();
        public List<List<double[]>> RawBoundaries { get; set; } = new List<List<double[]>>();

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string propName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }

    public class LandXmlImportOptions
    {
        public string FilePath { get; set; } = "";
        public LandXmlImportType ImportType { get; set; } = LandXmlImportType.Toposolid;
        public ElementId ToposolidTypeId { get; set; } = ElementId.InvalidElementId;
        public ElementId LevelId { get; set; } = ElementId.InvalidElementId;
        public LandXmlCoordinateMode CoordMode { get; set; } = LandXmlCoordinateMode.InternalOrigin;
        public LandXmlUnitMode UnitMode { get; set; } = LandXmlUnitMode.Auto;
        public LandXmlCoordinateOrder CoordOrder { get; set; } = LandXmlCoordinateOrder.EastingNorthing;
        public double ElevationOffsetMeters { get; set; } = 0.0;
        public bool SimplifyPoints { get; set; } = false;
    }
}
