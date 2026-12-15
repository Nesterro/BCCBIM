using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace BCCPlugIn
{
    public static class LandXmlParser
    {
        public static (List<LandXmlSurfaceItem> Surfaces, LandXmlUnitMode DetectedUnit) Parse(string filePath)
        {
            var surfaces = new List<LandXmlSurfaceItem>();
            LandXmlUnitMode detectedUnit = LandXmlUnitMode.Meters;

            if (!File.Exists(filePath))
                return (surfaces, detectedUnit);

            XDocument doc;
            using (var stream = File.OpenRead(filePath))
            {
                doc = XDocument.Load(stream);
            }

            var root = doc.Root;
            if (root == null)
                return (surfaces, detectedUnit);

            XNamespace ns = root.GetDefaultNamespace();

            // 1. Detect Units
            var unitsElem = root.Element(ns + "Units") ?? root.Element("Units");
            if (unitsElem != null)
            {
                var metricElem = unitsElem.Element(ns + "Metric") ?? unitsElem.Element("Metric");
                var imperialElem = unitsElem.Element(ns + "Imperial") ?? unitsElem.Element("Imperial");

                if (metricElem != null)
                {
                    string linearUnit = (metricElem.Attribute("linearUnit")?.Value ?? "meter").ToLowerInvariant();
                    if (linearUnit.Contains("milli")) detectedUnit = LandXmlUnitMode.Millimeters;
                    else detectedUnit = LandXmlUnitMode.Meters;
                }
                else if (imperialElem != null)
                {
                    detectedUnit = LandXmlUnitMode.Feet;
                }
            }

            // 2. Parse Surfaces
            var surfacesElem = root.Element(ns + "Surfaces") ?? root.Element("Surfaces");
            if (surfacesElem == null)
            {
                // Try finding Surfaces anywhere
                surfacesElem = root.Descendants(ns + "Surfaces").FirstOrDefault()
                            ?? root.Descendants("Surfaces").FirstOrDefault();
            }

            if (surfacesElem != null)
            {
                var surfaceNodes = surfacesElem.Elements(ns + "Surface").Concat(surfacesElem.Elements("Surface"));
                int unnamedIndex = 1;

                foreach (var sNode in surfaceNodes)
                {
                    string name = sNode.Attribute("name")?.Value ?? $"Поверхность {unnamedIndex++}";
                    string desc = sNode.Attribute("desc")?.Value ?? "";

                    var item = new LandXmlSurfaceItem
                    {
                        Name = name,
                        Description = desc
                    };

                    var defNode = sNode.Element(ns + "Definition") ?? sNode.Element("Definition")
                               ?? sNode.Descendants(ns + "Definition").FirstOrDefault()
                               ?? sNode.Descendants("Definition").FirstOrDefault();

                    if (defNode != null)
                    {
                        double minZ = double.MaxValue;
                        double maxZ = double.MinValue;

                        // Parse Points
                        var pntsNode = defNode.Element(ns + "Pnts") ?? defNode.Element("Pnts");
                        if (pntsNode != null)
                        {
                            var pNodes = pntsNode.Elements(ns + "P").Concat(pntsNode.Elements("P"));
                            foreach (var p in pNodes)
                            {
                                string id = p.Attribute("id")?.Value;
                                string text = p.Value?.Trim();
                                if (string.IsNullOrEmpty(text)) continue;

                                if (string.IsNullOrEmpty(id))
                                {
                                    id = (item.RawPoints.Count + 1).ToString();
                                }

                                string[] parts = text.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                                if (parts.Length >= 2)
                                {
                                    if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double c1) &&
                                        double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double c2))
                                    {
                                        double c3 = 0.0;
                                        if (parts.Length >= 3)
                                        {
                                            double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out c3);
                                        }

                                        item.RawPoints[id] = new double[] { c1, c2, c3 };

                                        if (c3 < minZ) minZ = c3;
                                        if (c3 > maxZ) maxZ = c3;
                                    }
                                }
                            }
                        }

                        // Parse Faces (Triangles)
                        var facesNode = defNode.Element(ns + "Faces") ?? defNode.Element("Faces");
                        if (facesNode != null)
                        {
                            var fNodes = facesNode.Elements(ns + "F").Concat(facesNode.Elements("F"));
                            foreach (var f in fNodes)
                            {
                                string text = f.Value?.Trim();
                                if (string.IsNullOrEmpty(text)) continue;

                                string[] parts = text.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                                if (parts.Length >= 3)
                                {
                                    item.RawFaces.Add(new string[] { parts[0], parts[1], parts[2] });
                                }
                            }
                        }

                        // Parse Boundaries
                        var bndsNode = defNode.Element(ns + "Boundaries") ?? defNode.Element("Boundaries");
                        if (bndsNode != null)
                        {
                            var bList = bndsNode.Elements(ns + "Boundary").Concat(bndsNode.Elements("Boundary"));
                            foreach (var b in bList)
                            {
                                var pntList2D = b.Element(ns + "PntList2D") ?? b.Element("PntList2D");
                                var pntList3D = b.Element(ns + "PntList3D") ?? b.Element("PntList3D");

                                string bText = pntList2D?.Value ?? pntList3D?.Value;
                                if (!string.IsNullOrEmpty(bText))
                                {
                                    string[] parts = bText.Trim().Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                                    int step = pntList3D != null ? 3 : 2;
                                    var poly = new List<double[]>();

                                    for (int i = 0; i + (step - 1) < parts.Length; i += step)
                                    {
                                        if (double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double bx) &&
                                            double.TryParse(parts[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double by))
                                        {
                                            double bz = 0.0;
                                            if (step == 3 && double.TryParse(parts[i + 2], NumberStyles.Float, CultureInfo.InvariantCulture, out double bzParsed))
                                            {
                                                bz = bzParsed;
                                            }
                                            poly.Add(new double[] { bx, by, bz });
                                        }
                                    }
                                    if (poly.Count >= 3) item.RawBoundaries.Add(poly);
                                }
                            }
                        }

                        item.PointCount = item.RawPoints.Count;
                        item.FaceCount = item.RawFaces.Count;
                        item.MinElevation = minZ == double.MaxValue ? 0.0 : minZ;
                        item.MaxElevation = maxZ == double.MinValue ? 0.0 : maxZ;
                    }

                    if (item.PointCount > 0)
                    {
                        surfaces.Add(item);
                    }
                }
            }

            return (surfaces, detectedUnit);
        }
    }
}
