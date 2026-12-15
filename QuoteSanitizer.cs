using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BCCPlugIn
{
    public static class QuoteSanitizer
    {
        public static string SanitizeGostString(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return input;
            }

            return input
                .Replace("«", "\"")
                .Replace("»", "\"")
                .Replace("“", "\"")
                .Replace("”", "\"")
                .Replace("„", "\"")
                .Replace("‟", "\"")
                .Replace("’", "'")
                .Replace("‘", "'")
                .Replace("¼", "\"")
                .Replace("½", "\"")
                .Replace("¾", "\"")
                .Replace("°", "\u02da")
                .Replace("Ø", "⌀")
                .Replace("∅", "⌀")
                .Replace("%%c", "⌀")
                .Replace("%%C", "⌀")
                .Replace("%c", "⌀");
        }

        public static bool ContainsQuotesOrSpecial(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return false;
            }

            return input.Contains("«") || input.Contains("»") ||
                   input.Contains("“") || input.Contains("”") ||
                   input.Contains("„") || input.Contains("‟") ||
                   input.Contains("’") || input.Contains("‘") ||
                   input.Contains("¼") || input.Contains("½") || input.Contains("¾") ||
                   input.Contains("°") || input.Contains("Ø") || input.Contains("∅") ||
                   input.Contains("%%c") || input.Contains("%%C") || input.Contains("%c");
        }

        public static void SanitizeDocument(Document doc, IEnumerable<ElementId> sheetOrViewIds)
        {
            if (doc == null) return;

            try
            {
                // 1. Sanitize ALL Element Types in document (FamilySymbols, PipeTypes, DuctTypes, ViewFamilyTypes, etc.)
                // This covers all schedule type parameters (Поставщик, Марка, Наименование, Описание, etc.)
                var elementTypes = new FilteredElementCollector(doc)
                    .WhereElementIsElementType()
                    .ToList();

                foreach (var et in elementTypes)
                {
                    SanitizeElementParameters(et);
                }

                // 2. Sanitize ALL Element Instances in document (FamilyInstances, Pipes, Ducts, CableTrays, Viewports, Sheets, Views)
                var elementInstances = new FilteredElementCollector(doc)
                    .WhereElementIsNotElementType()
                    .ToList();

                foreach (var ei in elementInstances)
                {
                    SanitizeElementParameters(ei);
                }

                // 3. TextNotes
                var textNotes = new FilteredElementCollector(doc)
                    .OfClass(typeof(TextNote))
                    .Cast<TextNote>()
                    .ToList();

                foreach (var tn in textNotes)
                {
                    try
                    {
                        string text = tn.Text;
                        if (ContainsQuotesOrSpecial(text))
                        {
                            tn.Text = SanitizeGostString(text);
                        }
                    }
                    catch { }
                }

                // 4. Dimensions
                var dimensions = new FilteredElementCollector(doc)
                    .OfClass(typeof(Dimension))
                    .Cast<Dimension>()
                    .ToList();

                foreach (var dim in dimensions)
                {
                    try
                    {
                        if (ContainsQuotesOrSpecial(dim.ValueOverride)) dim.ValueOverride = SanitizeGostString(dim.ValueOverride);
                        if (ContainsQuotesOrSpecial(dim.Prefix)) dim.Prefix = SanitizeGostString(dim.Prefix);
                        if (ContainsQuotesOrSpecial(dim.Suffix)) dim.Suffix = SanitizeGostString(dim.Suffix);
                        if (ContainsQuotesOrSpecial(dim.Above)) dim.Above = SanitizeGostString(dim.Above);
                        if (ContainsQuotesOrSpecial(dim.Below)) dim.Below = SanitizeGostString(dim.Below);
                    }
                    catch { }
                }

                // 5. Schedules (ViewSchedule headers and parameters)
                var schedules = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSchedule))
                    .Cast<ViewSchedule>()
                    .ToList();

                foreach (var sch in schedules)
                {
                    SanitizeElementParameters(sch);
                    try
                    {
                        TableData td = sch.GetTableData();
                        if (td != null)
                        {
                            TableSectionData headerSection = td.GetSectionData(SectionType.Header);
                            if (headerSection != null)
                            {
                                for (int r = 0; r < headerSection.NumberOfRows; r++)
                                {
                                    for (int c = 0; c < headerSection.NumberOfColumns; c++)
                                    {
                                        string cellText = headerSection.GetCellText(r, c);
                                        if (ContainsQuotesOrSpecial(cellText))
                                        {
                                            try { headerSection.SetCellText(r, c, SanitizeGostString(cellText)); } catch { }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }

                // 6. Project Information
                if (doc.ProjectInformation != null)
                {
                    SanitizeElementParameters(doc.ProjectInformation);
                }
            }
            catch { }
        }

        private static void SanitizeElementParameters(Element el)
        {
            if (el == null) return;

            try
            {
                foreach (Parameter p in el.Parameters)
                {
                    if (p.IsReadOnly || p.StorageType != StorageType.String) continue;

                    string val = p.AsString();
                    if (ContainsQuotesOrSpecial(val))
                    {
                        try
                        {
                            p.Set(SanitizeGostString(val));
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }
    }
}
