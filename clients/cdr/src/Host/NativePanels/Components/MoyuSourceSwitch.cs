using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    internal sealed class MoyuSourceSwitchItem
    {
        public MoyuSourceSwitchItem(string key, string text, string iconName)
        {
            Key = key;
            Text = text;
            IconName = iconName;
        }

        public string Key { get; }
        public string Text { get; }
        public string IconName { get; }
    }

    internal sealed class MoyuSourceSwitch
    {
        private readonly IReadOnlyList<MoyuSourceSwitchItem> _items;
        private readonly Action<string> _selected;
        private readonly List<Button> _buttons = new List<Button>();
        private string _selectedKey;

        public MoyuSourceSwitch(IReadOnlyList<MoyuSourceSwitchItem> items, string selectedKey, Action<string> selected)
        {
            _items = items;
            _selectedKey = selectedKey;
            _selected = selected;
            View = CreateView();
            Refresh(selectedKey);
        }

        public Border View { get; }

        public void Refresh(string selectedKey)
        {
            _selectedKey = selectedKey;
            foreach (var button in _buttons)
            {
                var active = string.Equals(button.Tag as string, _selectedKey, StringComparison.Ordinal);
                button.SetResourceReference(Control.BackgroundProperty, active ? "MoyuAccentPrimary" : "MoyuBgHover");
                button.SetResourceReference(Control.ForegroundProperty, active ? "MoyuTextOnAccent" : "MoyuTextTertiary");
                button.BorderThickness = new Thickness(0);
            }
        }

        private Border CreateView()
        {
            var grid = new Grid { Width = 176, Height = 28 };
            for (var index = 0; index < _items.Count; index++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            for (var index = 0; index < _items.Count; index++)
            {
                var item = _items[index];
                var button = CreateButton(item, index, _items.Count);
                button.Click += (sender, args) =>
                {
                    Refresh(item.Key);
                    _selected(item.Key);
                };
                _buttons.Add(button);
                Grid.SetColumn(button, index);
                grid.Children.Add(button);
            }

            return new Border
            {
                Child = grid,
                HorizontalAlignment = HorizontalAlignment.Right
            };
        }

        private static Button CreateButton(MoyuSourceSwitchItem item, int index, int count)
        {
            var button = new Button
            {
                Tag = item.Key,
                Content = CreateContent(item),
                Height = 28,
                MinWidth = 0,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Focusable = false
            };
            button.Tag = item.Key;
            button.Resources["MoyuRadiusSm"] = GetCornerRadius(index, count);
            button.SetResourceReference(FrameworkElement.StyleProperty, "MoyuSegmentTabButton");
            return button;
        }

        private static UIElement CreateContent(MoyuSourceSwitchItem item)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            panel.Children.Add(NativeIconPark.CreateBound(item.IconName, 12, new Thickness(0, 0, 5, 0)));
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

        private static CornerRadius GetCornerRadius(int index, int count)
        {
            if (count <= 1)
            {
                return new CornerRadius(4);
            }

            if (index == 0)
            {
                return new CornerRadius(4, 0, 0, 4);
            }

            if (index == count - 1)
            {
                return new CornerRadius(0, 4, 4, 0);
            }

            return new CornerRadius(0);
        }
    }
}
