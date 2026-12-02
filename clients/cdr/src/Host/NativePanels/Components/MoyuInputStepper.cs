using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    internal static class MoyuInputStepper
    {
        public static UIElement Create(TextBox textBox, Button upButton, Button downButton, double height = 28)
        {
            textBox.BorderThickness = new Thickness(0);
            textBox.Background = Brushes.Transparent;
            textBox.Padding = new Thickness(7, 0, 4, 0);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });

            Grid.SetColumn(textBox, 0);
            grid.Children.Add(textBox);

            var stepper = CreateStepper(upButton, downButton);
            Grid.SetColumn(stepper, 1);
            grid.Children.Add(stepper);

            var border = new Border
            {
                Height = height,
                Child = grid,
                ClipToBounds = true,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4)
            };
            border.SetResourceReference(Border.BackgroundProperty, "MoyuBgSurface");
            border.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderStrong");
            return border;
        }

        public static UIElement CreateStepper(Button upButton, Button downButton)
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            grid.Children.Add(upButton);
            Grid.SetRow(downButton, 1);
            grid.Children.Add(downButton);
            return grid;
        }

        public static Button CreateStepButton(bool increase, Action onClick)
        {
            var button = new Button
            {
                Content = CreateStepIcon(increase),
                Height = 13,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                BorderThickness = increase ? new Thickness(1, 0, 0, 0) : new Thickness(1, 1, 0, 0),
                Background = Brushes.Transparent,
                Focusable = false,
                Template = CreateStepButtonTemplate()
            };
            button.SetResourceReference(Control.ForegroundProperty, "MoyuTextSecondary");
            button.SetResourceReference(Control.BorderBrushProperty, "MoyuBorderDefault");
            button.Click += (sender, args) => onClick();
            return button;
        }

        private static ControlTemplate CreateStepButtonTemplate()
        {
            var root = new FrameworkElementFactory(typeof(Border));
            root.Name = "Root";
            root.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
            root.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
            root.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(presenter);

            var template = new ControlTemplate(typeof(Button)) { VisualTree = root };
            var disabledTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "Root"));
            template.Triggers.Add(disabledTrigger);
            return template;
        }

        private static UIElement CreateStepIcon(bool increase)
        {
            var icon = new Path
            {
                Width = 7,
                Height = 5,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Data = Geometry.Parse(increase ? "M1 4L3.5 1.5L6 4" : "M1 1L3.5 3.5L6 1")
            };
            icon.SetResourceReference(Shape.StrokeProperty, "MoyuTextSecondary");
            return icon;
        }
    }
}
