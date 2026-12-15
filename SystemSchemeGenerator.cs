using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.DB.Mechanical;

namespace BCCPlugIn
{
    internal sealed class SystemSchemeGenerator
    {
        private static readonly Guid SchemeSchemaId = new Guid("64a74f84-c23c-4e33-9a7e-2e0b0c68da30");
        private static readonly ElementId SystemNameParameter = new ElementId(BuiltInParameter.RBS_SYSTEM_NAME_PARAM);
        private static readonly char[] InvalidViewNameCharacters = { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' };
        private static readonly char[] SystemNameSeparators = { ',', ';', '\r', '\n' };

        private static readonly BuiltInCategory[] VentilationCategories =
        {
            BuiltInCategory.OST_DuctCurves,
            BuiltInCategory.OST_PlaceHolderDucts,
            BuiltInCategory.OST_DuctFitting,
            BuiltInCategory.OST_DuctAccessory,
            BuiltInCategory.OST_DuctTerminal,
            BuiltInCategory.OST_FlexDuctCurves,
            BuiltInCategory.OST_DuctInsulations,
            BuiltInCategory.OST_DuctLinings,
            BuiltInCategory.OST_DuctSystem,
            BuiltInCategory.OST_FabricationDuctwork
        };

        private static readonly BuiltInCategory[] PipingCategories =
        {
            BuiltInCategory.OST_PipeCurves,
            BuiltInCategory.OST_PlaceHolderPipes,
            BuiltInCategory.OST_PipeFitting,
            BuiltInCategory.OST_PipeAccessory,
            BuiltInCategory.OST_FlexPipeCurves,
            BuiltInCategory.OST_PipeInsulations,
            BuiltInCategory.OST_PipingSystem,
            BuiltInCategory.OST_FabricationPipework,
            BuiltInCategory.OST_PlumbingEquipment,
            BuiltInCategory.OST_PlumbingFixtures,
            BuiltInCategory.OST_Sprinklers
        };

        private readonly Document document;
        private readonly Schema schemeSchema;
        private readonly Field systemField;
        private readonly HashSet<ElementId> filterableCategories;

        public SystemSchemeGenerator(Document document)
        {
            this.document = document;
            schemeSchema = Schema.Lookup(SchemeSchemaId) ?? CreateSchemeSchema();
            systemField = schemeSchema.GetField("SystemUniqueId");
            filterableCategories = new HashSet<ElementId>(ParameterFilterUtilities.GetAllFilterableCategories());
        }

        public View3D Generate(MEPSystem system)
        {
            bool ventilation = system is MechanicalSystem;
            var engineeringCategories = (ventilation ? VentilationCategories : PipingCategories)
                .Concat(new[] { BuiltInCategory.OST_MechanicalEquipment })
                .Select(category => new ElementId(category)).ToList();
            var view = GetOrCreateView(system);
            ApplySystemFilter(view, system, engineeringCategories);
            ApplyDefaultVisibility(view, engineeringCategories);
            if (!view.IsLocked)
                view.SaveOrientationAndLock();
            return view;
        }

        private static Schema CreateSchemeSchema()
        {
            var builder = new SchemaBuilder(SchemeSchemaId);
            builder.SetSchemaName("BimbccSystemScheme");
            builder.SetReadAccessLevel(AccessLevel.Public);
            builder.SetWriteAccessLevel(AccessLevel.Public);
            builder.AddSimpleField("SystemUniqueId", typeof(string));
            return builder.Finish();
        }

        private View3D GetOrCreateView(MEPSystem system)
        {
            var existing = new FilteredElementCollector(document).OfClass(typeof(View3D))
                .Cast<View3D>().Where(view => !view.IsTemplate && !view.IsPerspective).ToList();
            foreach (var view in existing)
            {
                var marker = view.GetEntity(schemeSchema);
                if (marker.IsValid() && marker.Get<string>(systemField) == system.UniqueId)
                    return view;
            }

            var familyType = new FilteredElementCollector(document).OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>().FirstOrDefault(type => type.ViewFamily == ViewFamily.ThreeDimensional);
            if (familyType == null)
                throw new InvalidOperationException("В проекте отсутствует тип 3D-вида.");

            string title = "3D_" + string.Concat(system.Name.Where(c => !InvalidViewNameCharacters.Contains(c)));
            if (title.Length > 220)
                title = title.Substring(0, 220);
            var names = new HashSet<string>(existing.Select(view => view.Name), StringComparer.OrdinalIgnoreCase);
            string availableName = title;
            for (int index = 2; names.Contains(availableName); index++)
                availableName = $"{title} ({index})";

            var created = View3D.CreateIsometric(document, familyType.Id);
            created.Name = availableName;
            if (created.get_Parameter(BuiltInParameter.VIEW_DISCIPLINE)?.IsReadOnly == false)
                created.Discipline = ViewDiscipline.Mechanical;
            var entity = new Entity(schemeSchema);
            entity.Set(systemField, system.UniqueId);
            created.SetEntity(entity);
            return created;
        }

        private void ApplySystemFilter(View3D view, MEPSystem system, IEnumerable<ElementId> engineeringCategories)
        {
            var categories = engineeringCategories.Where(category => filterableCategories.Contains(category)
                && ParameterFilterUtilities.GetFilterableParametersInCommon(document, new[] { category })
                    .Contains(SystemNameParameter)).ToList();
            if (categories.Count == 0)
                throw new InvalidOperationException("Не удалось определить категории для фильтра по имени системы.");

            // Shared equipment may be connected to several systems. Match complete names.
            var accepted = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { system.Name };
            var values = new FilteredElementCollector(document).WherePasses(new ElementMulticategoryFilter(categories))
                .WhereElementIsNotElementType()
                .Select(element => element.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString());
            foreach (string value in values)
            {
                if (!string.IsNullOrWhiteSpace(value) && (string.Equals(value.Trim(), system.Name, StringComparison.OrdinalIgnoreCase)
                    || value.Split(SystemNameSeparators, StringSplitOptions.RemoveEmptyEntries)
                        .Any(name => string.Equals(name.Trim(), system.Name, StringComparison.OrdinalIgnoreCase))))
                    accepted.Add(value);
            }

            var rules = accepted.Select(value => ParameterFilterRuleFactory.CreateNotEqualsRule(SystemNameParameter, value)).ToList();
            var mismatches = new ElementParameterFilter(rules);
            string filterName = $"BIMBCC_Система_{system.Id.Value}";
            var filter = new FilteredElementCollector(document).OfClass(typeof(ParameterFilterElement))
                .Cast<ParameterFilterElement>().FirstOrDefault(item => item.Name == filterName);
            if (filter == null)
                filter = ParameterFilterElement.Create(document, filterName, categories, mismatches);
            else
            {
                if (!new HashSet<ElementId>(filter.GetCategories()).SetEquals(categories))
                    filter.SetCategories(categories);
                filter.SetElementFilter(mismatches);
            }
            if (!view.IsFilterApplied(filter.Id))
                view.AddFilter(filter.Id);
            view.SetIsFilterEnabled(filter.Id, true);
            view.SetFilterVisibility(filter.Id, false);
        }

        private void ApplyDefaultVisibility(View3D view, IEnumerable<ElementId> engineeringCategories)
        {
            var allowed = new HashSet<ElementId>(engineeringCategories);
            view.AreImportCategoriesHidden = true;
            var nonEngineering = document.Settings.Categories.Cast<Category>()
                .Where(category => category.CategoryType == CategoryType.Model && !allowed.Contains(category.Id));
            var additional = new[] { BuiltInCategory.OST_Grids, BuiltInCategory.OST_Levels, BuiltInCategory.OST_Coordination_Model }
                .Select(category => Category.GetCategory(document, category));

            var template = document.GetElement(view.ViewTemplateId) as View;
            var templateControlled = new HashSet<ElementId>();
            foreach (var category in nonEngineering.Concat(additional))
            {
                if (category != null && !HideCategory(view, category) && template != null
                    && template.CanCategoryBeHidden(category.Id))
                    templateControlled.Add(category.Id);
            }
            if (templateControlled.Count != 0)
            {
                HideInstances(view, new FilteredElementCollector(document, view.Id)
                    .WherePasses(new ElementMulticategoryFilter(templateControlled)).WhereElementIsNotElementType());
            }
            if (!HideCategory(view, Category.GetCategory(document, BuiltInCategory.OST_RvtLinks)))
                HideInstances(view, new FilteredElementCollector(document).OfClass(typeof(RevitLinkInstance)));
        }

        private static bool HideCategory(View view, Category category)
        {
            if (category == null || !view.CanCategoryBeHidden(category.Id))
                return false;
            if (!view.GetCategoryHidden(category.Id))
                view.SetCategoryHidden(category.Id, true);
            return true;
        }

        private static void HideInstances(View view, IEnumerable<Element> elements)
        {
            var hideable = elements.Where(element => !element.IsHidden(view) && element.CanBeHidden(view))
                .Select(element => element.Id).ToList();
            if (hideable.Count != 0)
                view.HideElements(hideable);
        }
    }
}
