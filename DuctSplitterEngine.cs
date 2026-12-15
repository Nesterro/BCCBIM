using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.UI;

namespace BCCPlugIn
{
    public class DuctSplitResult
    {
        public int ProcessedDuctsCount { get; set; }
        public int TotalCutsCount { get; set; }
        public List<string> Errors { get; set; } = new List<string>();
    }

    public static class DuctSplitterEngine
    {
        public static List<string> GetMechanicalSystemNames(Document doc)
        {
            var systemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var systems = new FilteredElementCollector(doc)
                    .OfClass(typeof(MEPSystem))
                    .Cast<MEPSystem>();

                foreach (var s in systems)
                {
                    if (!string.IsNullOrEmpty(s.Name))
                        systemNames.Add(s.Name);
                }
            }
            catch { }

            var list = systemNames.OrderBy(s => s).ToList();
            list.Insert(0, "Все системы");
            return list;
        }

        public static List<Duct> GetDucts(Document doc, UIDocument uidoc, DuctSplitterOptions options)
        {
            var ducts = new List<Duct>();

            if (options.Scope == DuctSplitScope.Selection && uidoc != null)
            {
                var selIds = uidoc.Selection.GetElementIds();
                foreach (var id in selIds)
                {
                    if (doc.GetElement(id) is Duct duct && MatchesFilter(duct, options))
                    {
                        ducts.Add(duct);
                    }
                }
            }
            else if (options.Scope == DuctSplitScope.ActiveView && doc.ActiveView != null)
            {
                var collector = new FilteredElementCollector(doc, doc.ActiveView.Id)
                    .OfClass(typeof(Duct))
                    .WhereElementIsNotElementType();

                foreach (Duct duct in collector)
                {
                    if (MatchesFilter(duct, options))
                        ducts.Add(duct);
                }
            }
            else
            {
                var collector = new FilteredElementCollector(doc)
                    .OfClass(typeof(Duct))
                    .WhereElementIsNotElementType();

                foreach (Duct duct in collector)
                {
                    if (MatchesFilter(duct, options))
                        ducts.Add(duct);
                }
            }

            return ducts;
        }

        private static bool MatchesFilter(Duct duct, DuctSplitterOptions options)
        {
            // 1. Shape filter
            try
            {
                var ductType = duct.DuctType;
                if (ductType != null)
                {
                    var shape = ductType.Shape;
                    if (shape == ConnectorProfileType.Rectangular && !options.IncludeRectangular) return false;
                    if (shape == ConnectorProfileType.Round && !options.IncludeRound) return false;
                    if (shape == ConnectorProfileType.Oval && !options.IncludeOval) return false;
                }
            }
            catch { }

            // 2. System filter
            if (!string.IsNullOrEmpty(options.SystemFilter) && options.SystemFilter != "Все системы")
            {
                string sysName = duct.MEPSystem?.Name
                    ?? duct.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString()
                    ?? "";

                if (!sysName.Equals(options.SystemFilter, StringComparison.OrdinalIgnoreCase) &&
                    !sysName.Contains(options.SystemFilter))
                {
                    return false;
                }
            }

            return true;
        }

        public static DuctSplitResult SplitDucts(Document doc, List<Duct> ducts, DuctSplitterOptions options)
        {
            var result = new DuctSplitResult();

            double segmentLenFeet = options.SegmentLengthMm / 304.8;
            double minLastSegFeet = options.MinLastSegmentMm / 304.8;

            foreach (var duct in ducts)
            {
                if (!duct.IsValidObject) continue;

                var locCurve = duct.Location as LocationCurve;
                if (locCurve == null || !(locCurve.Curve is Line line)) continue;

                double totalLength = line.Length;
                if (totalLength <= segmentLenFeet + 0.001) continue;

                var cutDistances = CalculateCutDistances(totalLength, segmentLenFeet, minLastSegFeet, options.SplitMode);
                if (cutDistances.Count == 0) continue;

                // Sort descending so we cut from end to start, keeping duct.Id stable
                cutDistances.Sort((a, b) => b.CompareTo(a));

                XYZ p0 = line.GetEndPoint(0);
                XYZ dir = (line.GetEndPoint(1) - p0).Normalize();

                int cutsOnThisDuct = 0;
                foreach (double d in cutDistances)
                {
                    XYZ cutPt = p0 + dir * d;
                    try
                    {
                        ElementId unionId = MechanicalUtils.BreakCurve(doc, duct.Id, cutPt);
                        if (unionId != ElementId.InvalidElementId)
                        {
                            cutsOnThisDuct++;
                            result.TotalCutsCount++;
                        }
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add($"Воздуховод ID {duct.Id.IntegerValue}: не удалось выполнить разрез на расстоянии {Math.Round(d * 304.8)} мм: {ex.Message}");
                    }
                }

                if (cutsOnThisDuct > 0)
                {
                    result.ProcessedDuctsCount++;
                }
            }

            return result;
        }

        private static List<double> CalculateCutDistances(double totalLength, double segmentLen, double minLastSeg, DuctSplitMode mode)
        {
            var distances = new List<double>();

            if (mode == DuctSplitMode.FixedLength)
            {
                int numCuts = (int)Math.Floor(totalLength / segmentLen);
                double remainder = totalLength - (numCuts * segmentLen);

                // If the last remaining piece is smaller than min threshold, avoid cutting the last segment
                if (remainder < minLastSeg && numCuts > 1)
                {
                    numCuts--;
                }

                for (int i = 1; i <= numCuts; i++)
                {
                    double d = i * segmentLen;
                    if (d < totalLength - 0.05)
                    {
                        distances.Add(d);
                    }
                }
            }
            else if (mode == DuctSplitMode.EvenSegments)
            {
                int segmentCount = (int)Math.Ceiling(totalLength / segmentLen);
                if (segmentCount > 1)
                {
                    double step = totalLength / segmentCount;
                    for (int i = 1; i < segmentCount; i++)
                    {
                        distances.Add(i * step);
                    }
                }
            }
            else if (mode == DuctSplitMode.BothEnds)
            {
                // Cut standard lengths from both ends towards center
                int numFromEachSide = (int)Math.Floor(totalLength / (2.0 * segmentLen));
                if (numFromEachSide < 1)
                {
                    // Fallback to single center split if length allows
                    if (totalLength > 2.0 * minLastSeg)
                    {
                        distances.Add(totalLength / 2.0);
                    }
                }
                else
                {
                    for (int i = 1; i <= numFromEachSide; i++)
                    {
                        double fromStart = i * segmentLen;
                        double fromEnd = totalLength - (i * segmentLen);

                        if (fromStart < fromEnd - minLastSeg)
                        {
                            distances.Add(fromStart);
                            distances.Add(fromEnd);
                        }
                    }
                }
            }

            return distances.Distinct().OrderBy(d => d).ToList();
        }
    }
}
