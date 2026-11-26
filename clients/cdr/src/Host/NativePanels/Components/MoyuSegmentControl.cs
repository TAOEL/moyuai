using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    internal sealed class MoyuSegmentItem
    {
        public MoyuSegmentItem(string text, string? iconName = null)
        {
            Text = text;
            IconName = iconName;
        }

        public string Text { get; }
        public string? IconName { get; }
    }

    internal sealed class MoyuSegmentControlOptions
    {
        public string ButtonStyleKey { get; set; } = "MoyuSegmentTabButton";
        public double Height { get; set; } = 28;
        public double IconSize { get; set; } = 12;
        public double Gap { get; set; } = 4;
        public Thickness ButtonPadding { get; set; } = new Thickness(8, 0, 8, 0);
        public Thickness ShellPadding { get; set; } = new Thickness(0);
        public Thickness ShellMargin { get; set; } = new Thickness(0, 0, 0, 8);
        public bool UseShellBorder { get; set; }
        public bool UseModeCornerRadius { get; set; }
        public string ActiveBackgroundKey { get; set; } = "MoyuAccentPrimary";
        public string InactiveBackgroundKey { get; set; } = "MoyuBgHover";
        public string ActiveForegroundKey { get; set; } = "MoyuTextOnAccent";
        public string InactiveForegroundKey { get; set; } = "MoyuTextTertiary";
    }

    internal sealed class MoyuSegmentControl
    {
        private readonly IReadOnlyList<MoyuSegmentItem> _items;
        private readonly MoyuSegmentControlOptions _options;
        private readonly Action<int> _selected;
        private readonly List<Button> _buttons = new List<Button>();
        private int _selectedIndex;

        public MoyuSegmentControl(
            IReadOnlyList<MoyuSegmentItem> items,
            int selectedIndex,
            Action<int> selected,
            MoyuSegmentControlOptions? options = null)
        {
            _items = items;
            _selectedIndex = Math.Max(0, Math.Min(items.Count - 1, selectedIndex));
            _selected = selected;
            _options = options ?? new MoyuSegmentControlOptions();
            View = CreateView();
            Refresh(_selectedIndex);
        }

        public Border View { get; }

        public IReadOnlyList<Button> Buttons => _buttons;

        public void Refresh(int selectedIndex)
        {
            _selectedIndex = Math.Max(0, Math.Min(_buttons.Count - 1, selectedIndex));
            for (var index = 0; index < _buttons.Count; index++)
            {
                var button = _buttons[index];
                var active = index == _selectedIndex;
                button.SetResourceReference(Control.BackgroundProperty, active ? _options.ActiveBackgroundKey : _options.InactiveBackgroundKey);
                button.SetResourceReference(Control.ForegroundProperty, active ? _options.ActiveForegroundKey : _options.InactiveForegroundKey);
                button.BorderThickness = new Thickness(0);
            }
        }

        private Border CreateView()
        {
            var grid = new Grid();
            grid.Background = Brushes.Transparent;

            for (var index = 0; index < _items.Count; index++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (index > 0)
                {
                    grid.ColumnDefinitions.Insert(grid.ColumnDefinitions.Count - 1, new ColumnDefinition { Width = new GridLength(_options.Gap) });
                }
            }

            for (var index = 0; index < _items.Count; index++)
            {
                var buttonIndex = index;
                var item = _items[index];
                var button = CreateButton(item, index);
                button.Click += (sender, args) =>
                {
                    Refresh(buttonIndex);
                    _selected(buttonIndex);
                };
                _buttons.Add(button);
                Grid.SetColumn(button, index * 2);
                grid.Children.Add(button);
            }

            var shell = new Border
            {
                Padding = _options.ShellPadding,
                Margin = _options.ShellMargin,
                Child = grid,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            if (_options.UseShellBorder)
            {
                shell.CornerRadius = new CornerRadius(4);
                shell.BorderThickness = new Thickness(1);
                shell.SetResourceReference(Control.BackgroundProperty, "MoyuBgSurface");
                shell.SetResourceReference(Control.BorderBrushProperty, "MoyuBorderDefault");
            }
            else
            {
                shell.Background = Brushes.Transparent;
                shell.BorderThickness = new Thickness(0);
            }

            return shell;
        }

        private Button CreateButton(MoyuSegmentItem item, int index)
        {
            var button = new Button
            {
                Content = CreateContent(item),
                Height = _options.Height,
                MinWidth = 0,
                Padding = _options.ButtonPadding,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Focusable = false
            };
            if (_options.UseModeCornerRadius)
            {
                button.Tag = GetModeCornerRadius(index, _items.Count);
            }

            button.SetResourceReference(FrameworkElement.StyleProperty, _options.ButtonStyleKey);
            return button;
        }

        private UIElement CreateContent(MoyuSegmentItem item)
        {
            if (string.IsNullOrWhiteSpace(item.IconName))
            {
                var text = new TextBlock
                {
                    Text = item.Text,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = FontWeights.Normal
                };
                text.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground")
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
                });
                return text;
            }

            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            panel.Children.Add(NativeIconPark.CreateBound(item.IconName!, _options.IconSize, new Thickness(0, 0, 6, 0)));

            var label = new TextBlock
            {
                Text = item.Text,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.Normal
            };
            label.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
            panel.Children.Add(label);
            return panel;
        }

        private static CornerRadius GetModeCornerRadius(int index, int count)
        {
            if (count <= 1)
            {
                return new CornerRadius(0, 0, 4, 4);
            }

            if (index == 0)
            {
                return new CornerRadius(0, 0, 0, 4);
            }

            if (index == count - 1)
            {
                return new CornerRadius(0, 0, 4, 0);
            }

            return new CornerRadius(0);
        }
    }
}
