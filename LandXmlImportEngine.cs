using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BCCPlugIn
{
    public static class LandXmlImportEngine
    {
        public static List<ToposolidType> GetToposolidTypes(Document doc)
        {
            try
            {
                return new FilteredElementCollector(doc)
                    .OfClass(typeof(ToposolidType))
                    .Cast<ToposolidType>()
                    .OrderBy(t => t.Name)
                    .ToList();
            }
            catch
            {
                // Fallback for types
                return new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_Toposolid)
                    .WhereElementIsElementType()
                    .Cast<ToposolidType>()
                    .OrderBy(t => t.Name)
                    .ToList();
            }
        }

        public static List<Level> GetLevels(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();
        }

        public static double GetScaleFactor(LandXmlUnitMode unitMode, LandXmlUnitMode detectedUnit)
        {
            var effectiveUnit = unitMode == LandXmlUnitMode.Auto ? detectedUnit : unitMode;
            switch (effectiveUnit)
            {
                case LandXmlUnitMode.Meters:
                    return 1.0 / 0.3048; // Meters to Feet
                case LandXmlUnitMode.Millimeters:
                    return 0.001 / 0.3048; // Millimeters to Feet
                case LandXmlUnitMode.Feet:
                default:
                    return 1.0;
            }
        }

        public static XYZ GetCoordinateShift(Document doc, LandXmlCoordinateMode mode)
        {
            if (mode == LandXmlCoordinateMode.InternalOrigin)
                return XYZ.Zero;

            try
            {
                if (mode == LandXmlCoordinateMode.ProjectBasePoint)
                {
                    var pbp = new FilteredElementCollector(doc)
                        .OfCategory(BuiltInCategory.OST_ProjectBasePoint)
                        .FirstOrDefault();

                    if (pbp != null)
                    {
                        double ew = pbp.get_Parameter(BuiltInParameter.BASEPOINT_EASTWEST_PARAM)?.AsDouble() ?? 0.0;
                        double ns = pbp.get_Parameter(BuiltInParameter.BASEPOINT_NORTHSOUTH_PARAM)?.AsDouble() ?? 0.0;
                        double elev = pbp.get_Parameter(BuiltInParameter.BASEPOINT_ELEVATION_PARAM)?.AsDouble() ?? 0.0;
                        return new XYZ(ew, ns, elev);
                    }
                }
                else if (mode == LandXmlCoordinateMode.SurveyPoint)
                {
                    var sp = new FilteredElementCollector(doc)
                        .OfCategory(BuiltInCategory.OST_SharedBasePoint)
                        .FirstOrDefault();

                    if (sp != null)
                    {
                        double ew = sp.get_Parameter(BuiltInParameter.BASEPOINT_EASTWEST_PARAM)?.AsDouble() ?? 0.0;
                        double ns = sp.get_Parameter(BuiltInParameter.BASEPOINT_NORTHSOUTH_PARAM)?.AsDouble() ?? 0.0;
                        double elev = sp.get_Parameter(BuiltInParameter.BASEPOINT_ELEVATION_PARAM)?.AsDouble() ?? 0.0;
                        return new XYZ(ew, ns, elev);
                    }
                }
            }
            catch { }

            return XYZ.Zero;
        }

        public static (int SuccessCount, List<string> Errors) ImportSurfaces(
            Document doc,
            List<LandXmlSurfaceItem> surfacesToImport,
            LandXmlImportOptions options,
            LandXmlUnitMode detectedUnit)
        {
            var errors = new List<string>();
            int successCount = 0;

            double scale = GetScaleFactor(options.UnitMode, detectedUnit);
            XYZ coordShift = GetCoordinateShift(doc, options.CoordMode);
            double elevOffsetFeet = options.ElevationOffsetMeters / 0.3048;

            ElementId earthMatId = ElementId.InvalidElementId;
            var earthMat = new FilteredElementCollector(doc).OfClass(typeof(Material)).Cast<Material>()
                .FirstOrDefault(m => m.Name.IndexOf("земля", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     m.Name.IndexOf("грунт", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     m.Name.IndexOf("earth", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     m.Name.IndexOf("site", StringComparison.OrdinalIgnoreCase) >= 0);
            if (earthMat != null) earthMatId = earthMat.Id;

            foreach (var surf in surfacesToImport)
            {
                if (surf.RawPoints.Count < 3)
                {
                    errors.Add($"Поверхность '{surf.Name}' содержит менее 3 точек и пропущена.");
                    continue;
                }

                // 1. Transform raw points to Revit XYZ coordinates
                var transformedPointsDict = new Dictionary<string, XYZ>();
                var pointsList = new List<XYZ>();

                foreach (var kvp in surf.RawPoints)
                {
                    double c1 = kvp.Value[0];
                    double c2 = kvp.Value[1];
                    double c3 = kvp.Value.Length > 2 ? kvp.Value[2] : 0.0;

                    double xFeet, yFeet;
                    if (options.CoordOrder == LandXmlCoordinateOrder.EastingNorthing)
                    {
                        xFeet = (c1 * scale) - coordShift.X;
                        yFeet = (c2 * scale) - coordShift.Y;
                    }
                    else
                    {
                        // Northing Easting
                        xFeet = (c2 * scale) - coordShift.X;
                        yFeet = (c1 * scale) - coordShift.Y;
                    }

                    double zFeet = ((c3 * scale) + elevOffsetFeet) - coordShift.Z;

                    var xyz = new XYZ(xFeet, yFeet, zFeet);
                    transformedPointsDict[kvp.Key] = xyz;
                    pointsList.Add(xyz);
                }

                // Optional simplification / deduplication
                if (options.SimplifyPoints && pointsList.Count > 1000)
                {
                    // Filter duplicate/very close points
                    var filtered = new List<XYZ>();
                    var set = new HashSet<string>();
                    foreach (var pt in pointsList)
                    {
                        string key = $"{Math.Round(pt.X, 1)}_{Math.Round(pt.Y, 1)}_{Math.Round(pt.Z, 1)}";
                        if (set.Add(key))
                        {
                            filtered.Add(pt);
                        }
                    }
                    if (filtered.Count >= 3) pointsList = filtered;
                }

                try
                {
                    if (options.ImportType == LandXmlImportType.Toposolid)
                    {
                        // Create Toposolid in Revit 2024
                        Element toposolid = null;

                        if (options.ToposolidTypeId != ElementId.InvalidElementId && options.LevelId != ElementId.InvalidElementId)
                        {
                            toposolid = Toposolid.Create(doc, pointsList, options.ToposolidTypeId, options.LevelId);
                        }
                        else
                        {
                            // Auto fallback to first available type and level
                            var firstType = GetToposolidTypes(doc).FirstOrDefault();
                            var firstLevel = GetLevels(doc).FirstOrDefault();

                            if (firstType != null && firstLevel != null)
                            {
                                toposolid = Toposolid.Create(doc, pointsList, firstType.Id, firstLevel.Id);
                            }
                            else
                            {
                                throw new InvalidOperationException("В проекте не найден типоразмер Toposolid или уровень.");
                            }
                        }

                        if (toposolid != null)
                        {
                            toposolid.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set($"Импортировано из LandXML: {surf.Name}");
                            toposolid.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.Set(surf.Name);
                            successCount++;
                        }
                    }
                    else
                    {
                        // Create DirectShape 3D TIN Mesh
                        if (surf.RawFaces.Count == 0)
                        {
                            // If faces are missing, build Toposolid instead
                            var firstType = GetToposolidTypes(doc).FirstOrDefault();
                            var firstLevel = GetLevels(doc).FirstOrDefault();
                            if (firstType != null && firstLevel != null)
                            {
                                var ts = Toposolid.Create(doc, pointsList, firstType.Id, firstLevel.Id);
                                if (ts != null)
                                {
                                    ts.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set($"Импортировано из LandXML (точки): {surf.Name}");
                                    successCount++;
                                    continue;
                                }
                            }
                        }

                        TessellatedShapeBuilder builder = new TessellatedShapeBuilder();
                        builder.OpenConnectedFaceSet(true);

                        foreach (var face in surf.RawFaces)
                        {
                            if (face.Length >= 3 &&
                                transformedPointsDict.TryGetValue(face[0], out XYZ p1) &&
                                transformedPointsDict.TryGetValue(face[1], out XYZ p2) &&
                                transformedPointsDict.TryGetValue(face[2], out XYZ p3))
                            {
                                // Check for non-collinear valid triangle
                                if (p1.DistanceTo(p2) > 0.001 && p2.DistanceTo(p3) > 0.001 && p3.DistanceTo(p1) > 0.001)
                                {
                                    builder.AddFace(new TessellatedFace(new List<XYZ> { p1, p2, p3 }, earthMatId));
                                }
                            }
                        }

                        builder.CloseConnectedFaceSet();
                        builder.Target = TessellatedShapeBuilderTarget.AnyGeometry;
                        builder.Fallback = TessellatedShapeBuilderFallback.Mesh;
                        builder.Build();

                        TessellatedShapeBuilderResult result = builder.GetBuildResult();
                        DirectShape ds = DirectShape.CreateElement(doc, new ElementId(BuiltInCategory.OST_Topography));
                        ds.SetShape(result.GetGeometricalObjects());
                        ds.Name = surf.Name;
                        ds.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set($"TIN Рельеф из LandXML: {surf.Name}");
                        successCount++;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add($"Ошибка импорта поверхности '{surf.Name}': {ex.Message}");
                }
            }

            return (successCount, errors);
        }
    }
}
