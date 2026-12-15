using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;

namespace BCCPlugIn
{
    public partial class SystemSchemesWindow : Window
    {
        public SystemSchemesWindow(IEnumerable<MEPSystem> systems)
        {
            InitializeComponent();
            SystemsList.ItemsSource = systems.Select(system => new SystemRow(system)).ToList();
        }

        public IReadOnlyList<MEPSystem> SelectedSystems =>
            SystemsList.SelectedItems.Cast<SystemRow>().Select(row => row.System).ToList();

        private void SystemsSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CreateButton.IsEnabled = SystemsList.SelectedItems.Count != 0;
        }

        private void CreateSchemes(object sender, RoutedEventArgs e) => DialogResult = true;

        private sealed class SystemRow
        {
            public SystemRow(MEPSystem system)
            {
                System = system;
                string kind = system is MechanicalSystem ? "Вентиляция" : "Трубопровод";
                Label = $"{system.Name}  ·  {kind}";
            }

            public MEPSystem System { get; }
            public string Label { get; }
        }
    }
}
