using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using Moyu.Cdr.Host.NativePanels;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    internal static class MoyuContextMenu
    {
        public static ContextMenu Create()
        {
            var menu = new ContextMenu
            {
                Padding = new Thickness(6),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Arrow
            };
            NativePanelResourceLoader.MergeInto(menu);
            menu.SetResourceReference(Control.BackgroundProperty, "MoyuBgSurface");
            menu.SetResourceReference(Control.BorderBrushProperty, "MoyuBorderDefault");
            menu.SetResourceReference(Control.ForegroundProperty, "MoyuTextPrimary");
            menu.Template = CreateContextMenuTemplate();
            menu.Resources.Add(typeof(MenuItem), CreateMenuItemStyle());
            menu.Resources.Add(typeof(Separator), CreateSeparatorStyle());
            menu.Opened += (sender, args) =>
            {
                NativePanelResourceLoader.RefreshThemeTree(menu, NativePanelResourceLoader.CurrentTheme);
            };
            return menu;
        }

        public static MenuItem CreateMenuItem(string text, string iconName, Action action, bool danger = false)
        {
            var item = new MenuItem
            {
                Header = CreateMenuHeader(text, iconName, danger),
                FontSize = 13,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Arrow,
                Tag = danger ? "danger" : null
            };
            item.SetResourceReference(Control.ForegroundProperty, danger ? "MoyuAccentDanger" : "MoyuTextPrimary");
            item.Click += (sender, args) => action();
            return item;
        }

        public static Separator CreateSeparator()
        {
            return new Separator();
        }

        private static UIElement CreateMenuHeader(string text, string iconName, bool danger)
        {
            var grid = new Grid
            {
                Width = 158,
                Height = 30,
                Margin = new Thickness(0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var icon = NativeIconPark.Create(iconName, 16, danger ? "MoyuAccentDanger" : "MoyuTextSecondary");
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var label = new TextBlock
            {
                Text = text,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 0, 8, 0)
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, danger ? "MoyuAccentDanger" : "MoyuTextPrimary");
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
            return grid;
        }

        private static Style CreateMenuItemStyle()
        {
            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(FrameworkElement.OverridesDefaultStyleProperty, true));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 1, 0, 1)));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Arrow));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateMenuItemTemplate()));
            return style;
        }

        private static ControlTemplate CreateContextMenuTemplate()
        {
            var template = new ControlTemplate(typeof(ContextMenu));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("MoyuBgSurface"));
            border.SetValue(Border.BorderBrushProperty, new DynamicResourceExtension("MoyuBorderDefault"));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            items.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            border.AppendChild(items);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateMenuItemTemplate()
        {
            var template = new ControlTemplate(typeof(MenuItem));
            var grid = new FrameworkElementFactory(typeof(Grid));

            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "MoyuContextMenuItemBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            border.SetValue(Border.PaddingProperty, new Thickness(6, 0, 6, 0));

            var dock = new FrameworkElementFactory(typeof(DockPanel));
            var arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.Name = "MoyuContextMenuArrow";
            arrow.SetValue(TextBlock.TextProperty, "›");
            arrow.SetValue(TextBlock.FontSizeProperty, 16.0);
            arrow.SetValue(TextBlock.WidthProperty, 10.0);
            arrow.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(TextBlock.ForegroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            arrow.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            arrow.SetValue(DockPanel.DockProperty, Dock.Right);
            dock.AppendChild(arrow);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            dock.AppendChild(presenter);

            border.AppendChild(dock);
            grid.AppendChild(border);

            var popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Right);
            popup.SetValue(Popup.IsOpenProperty, new TemplateBindingExtension(MenuItem.IsSubmenuOpenProperty));
            popup.SetValue(Popup.FocusableProperty, false);

            var submenuBorder = new FrameworkElementFactory(typeof(Border));
            submenuBorder.SetValue(Border.PaddingProperty, new Thickness(6));
            submenuBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            submenuBorder.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("MoyuBgSurface"));
            submenuBorder.SetValue(Border.BorderBrushProperty, new DynamicResourceExtension("MoyuBorderDefault"));
            submenuBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            submenuBorder.AppendChild(items);
            popup.AppendChild(submenuBorder);
            grid.AppendChild(popup);

            template.VisualTree = grid;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(
                Border.BackgroundProperty,
                new SolidColorBrush(Color.FromArgb(26, 7, 193, 96)),
                "MoyuContextMenuItemBorder"));
            template.Triggers.Add(hover);

            var hasItems = new Trigger { Property = ItemsControl.HasItemsProperty, Value = true };
            hasItems.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "MoyuContextMenuArrow"));
            template.Triggers.Add(hasItems);

            return template;
        }

        private static Style CreateSeparatorStyle()
        {
            var style = new Style(typeof(Separator));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateSeparatorTemplate()));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(6, 5, 6, 5)));
            return style;
        }

        private static ControlTemplate CreateSeparatorTemplate()
        {
            var template = new ControlTemplate(typeof(Separator));
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(FrameworkElement.HeightProperty, 1.0);
            line.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("MoyuMenuSeparator"));
            template.VisualTree = line;
            return template;
        }
    }
}
