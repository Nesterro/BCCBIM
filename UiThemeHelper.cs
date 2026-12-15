using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BCCPlugIn
{
    public static class UiThemeHelper
    {
        public static void ApplyDarkTheme(Window window)
        {
            if (window == null) return;

            SolidColorBrush bg = new SolidColorBrush(Color.FromRgb(38, 38, 44));
            SolidColorBrush popupBg = new SolidColorBrush(Color.FromRgb(30, 30, 36));
            SolidColorBrush borderBrush = new SolidColorBrush(Color.FromRgb(60, 60, 70));
            SolidColorBrush accentRed = new SolidColorBrush(Color.FromRgb(179, 14, 45));
            SolidColorBrush hoverBrush = new SolidColorBrush(Color.FromRgb(56, 56, 75));

            window.Resources[SystemColors.WindowBrushKey] = popupBg;
            window.Resources[SystemColors.WindowTextBrushKey] = Brushes.White;
            window.Resources[SystemColors.ControlBrushKey] = bg;
            window.Resources[SystemColors.ControlTextBrushKey] = Brushes.White;
            window.Resources[SystemColors.HighlightBrushKey] = accentRed;
            window.Resources[SystemColors.HighlightTextBrushKey] = Brushes.White;

            window.Resources[typeof(ComboBoxItem)] = CreateDarkComboBoxItemStyle(popupBg, accentRed);
            window.Resources[typeof(ComboBox)] = CreateDarkComboBoxStyle(bg, popupBg, borderBrush, accentRed);
        }

        public static Style CreateDarkComboBoxItemStyle(SolidColorBrush popupBg, SolidColorBrush accentColor)
        {
            Style style = new Style(typeof(ComboBoxItem));
            style.Setters.Add(new Setter(Control.BackgroundProperty, popupBg));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 6, 8, 6)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Left));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));

            ControlTemplate template = new ControlTemplate(typeof(ComboBoxItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Bd";
            border.SetValue(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetValue(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            border.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
            border.SetValue(Border.PaddingProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            border.AppendChild(presenter);
            template.VisualTree = border;

            // Selected trigger
            Trigger selectedTrigger = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selectedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, accentColor ?? new SolidColorBrush(Color.FromRgb(179, 14, 45)), "Bd"));
            selectedTrigger.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            template.Triggers.Add(selectedTrigger);

            // Highlighted / Hover trigger
            Trigger highlightTrigger = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            highlightTrigger.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(56, 56, 75)), "Bd"));
            highlightTrigger.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(Color.FromRgb(255, 215, 0)))); // High contrast Gold text on dark hover
            template.Triggers.Add(highlightTrigger);

            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        public static Style CreateDarkComboBoxStyle(SolidColorBrush bg, SolidColorBrush popupBg, SolidColorBrush borderBrush, SolidColorBrush accentRed)
        {
            Style style = new Style(typeof(ComboBox));
            style.Setters.Add(new Setter(Control.BackgroundProperty, bg));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, borderBrush));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 4, 8, 4)));
            style.Setters.Add(new Setter(ItemsControl.ItemContainerStyleProperty, CreateDarkComboBoxItemStyle(popupBg, accentRed)));

            // ToggleButton Template
            ControlTemplate btnTemplate = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory btnGrid = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory btnBorder = new FrameworkElementFactory(typeof(Border));
            btnBorder.Name = "Border";
            btnBorder.SetValue(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            btnBorder.SetValue(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            btnBorder.SetValue(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
            btnBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            btnGrid.AppendChild(btnBorder);

            FrameworkElementFactory arrow = new FrameworkElementFactory(typeof(Path));
            arrow.SetValue(Path.DataProperty, Geometry.Parse("M 0 0 L 4 4 L 8 0 Z"));
            arrow.SetValue(Shape.FillProperty, new SolidColorBrush(Color.FromRgb(200, 200, 220)));
            arrow.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrow.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            btnGrid.AppendChild(arrow);
            btnTemplate.VisualTree = btnGrid;

            // ComboBox Template
            ControlTemplate cbTemplate = new ControlTemplate(typeof(ComboBox));
            FrameworkElementFactory cbGrid = new FrameworkElementFactory(typeof(Grid));

            FrameworkElementFactory toggleBtn = new FrameworkElementFactory(typeof(ToggleButton));
            toggleBtn.Name = "ToggleButton";
            toggleBtn.SetValue(Control.TemplateProperty, btnTemplate);
            toggleBtn.SetValue(Control.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            toggleBtn.SetValue(Control.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            toggleBtn.SetValue(UIElement.FocusableProperty, false);
            toggleBtn.SetValue(ToggleButton.IsCheckedProperty, new Binding("IsDropDownOpen") { Mode = BindingMode.TwoWay, RelativeSource = RelativeSource.TemplatedParent });
            cbGrid.AppendChild(toggleBtn);

            FrameworkElementFactory contentSite = new FrameworkElementFactory(typeof(ContentPresenter));
            contentSite.Name = "ContentSite";
            contentSite.SetValue(UIElement.IsHitTestVisibleProperty, false);
            contentSite.SetValue(ContentPresenter.ContentProperty, new Binding("SelectionBoxItem") { RelativeSource = RelativeSource.TemplatedParent });
            contentSite.SetValue(ContentPresenter.ContentTemplateProperty, new Binding("SelectionBoxItemTemplate") { RelativeSource = RelativeSource.TemplatedParent });
            contentSite.SetValue(ContentPresenter.ContentTemplateSelectorProperty, new Binding("ItemTemplateSelector") { RelativeSource = RelativeSource.TemplatedParent });
            contentSite.SetValue(FrameworkElement.MarginProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
            contentSite.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            contentSite.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            cbGrid.AppendChild(contentSite);

            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.IsOpenProperty, new Binding("IsDropDownOpen") { RelativeSource = RelativeSource.TemplatedParent });
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(UIElement.FocusableProperty, false);
            popup.SetValue(Popup.PopupAnimationProperty, PopupAnimation.Slide);

            FrameworkElementFactory dropDownBorder = new FrameworkElementFactory(typeof(Border));
            dropDownBorder.Name = "DropDownBorder";
            dropDownBorder.SetValue(Border.BackgroundProperty, popupBg);
            dropDownBorder.SetValue(Border.BorderBrushProperty, borderBrush);
            dropDownBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            dropDownBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            dropDownBorder.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 0));

            FrameworkElementFactory scrollViewer = new FrameworkElementFactory(typeof(ScrollViewer));
            scrollViewer.SetValue(FrameworkElement.MarginProperty, new Thickness(1));
            scrollViewer.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            scrollViewer.SetValue(ScrollViewer.CanContentScrollProperty, true);

            FrameworkElementFactory stackPanel = new FrameworkElementFactory(typeof(StackPanel));
            stackPanel.SetValue(Panel.IsItemsHostProperty, true);
            stackPanel.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Contained);
            scrollViewer.AppendChild(stackPanel);
            dropDownBorder.AppendChild(scrollViewer);
            popup.AppendChild(dropDownBorder);
            cbGrid.AppendChild(popup);

            cbTemplate.VisualTree = cbGrid;
            style.Setters.Add(new Setter(Control.TemplateProperty, cbTemplate));
            return style;
        }

        public static void StyleComboBoxDark(ComboBox cb, SolidColorBrush bg, SolidColorBrush borderBrush)
        {
            if (cb != null)
            {
                SolidColorBrush popupBg = new SolidColorBrush(Color.FromRgb(30, 30, 40));
                SolidColorBrush accentRed = new SolidColorBrush(Color.FromRgb(179, 14, 45));
                SolidColorBrush borderBrush2 = borderBrush ?? new SolidColorBrush(Color.FromRgb(60, 60, 75));
                SolidColorBrush bg2 = bg ?? new SolidColorBrush(Color.FromRgb(38, 38, 48));
                cb.Style = CreateDarkComboBoxStyle(bg2, popupBg, borderBrush2, accentRed);
            }
        }
    }
}
