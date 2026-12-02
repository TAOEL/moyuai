using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Globalization;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal abstract class NativeToolPanelBase : UserControl
    {
        private const double FieldBottomGap = 12;
        private const double SectionBottomGap = 12;
        private const double ActionTopGap = 16;
        private const double ButtonGap = 10;
        private Button? _primaryButton;
        private Button? _secondaryButton;

        protected NativeToolPanelBase()
        {
            NativePanelResourceLoader.MergeInto(this);
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
        }

        public event System.EventHandler? ExecuteRequested;

        public event System.EventHandler? CancelRequested;

        public virtual void SetExecuting(bool isExecuting)
        {
            if (_primaryButton != null)
            {
                _primaryButton.IsEnabled = !isExecuting && CanExecutePrimary;
            }

            if (_secondaryButton != null)
            {
                _secondaryButton.IsEnabled = isExecuting;
            }
        }

        protected StackPanel CreateRoot(string description)
        {
            var root = new StackPanel();
            return root;
        }

        protected TextBlock CreateDescription(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                Margin = new Thickness(0, 0, 0, SectionBottomGap)
            };
            block.SetResourceReference(StyleProperty, "MoyuDescriptionText");
            return block;
        }

        protected Grid CreateField(string label, UIElement editor)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, FieldBottomGap) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var labelBlock = new TextBlock { Text = label };
            labelBlock.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            Grid.SetRow(labelBlock, 0);
            grid.Children.Add(labelBlock);

            Grid.SetRow(editor, 1);
            grid.Children.Add(editor);
            return grid;
        }

        protected ComboBox CreateCombo(params string[] values)
        {
            var combo = new ComboBox { SelectedIndex = 0 };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");
            foreach (var value in values)
            {
                combo.Items.Add(value);
            }

            return combo;
        }

        protected TextBox CreateTextBox(string value)
        {
            var textBox = new TextBox { Text = value };
            textBox.SetResourceReference(StyleProperty, "MoyuTextBox");
            return textBox;
        }

        protected CheckBox CreateCheckBox(string text, bool isChecked = false)
        {
            var checkBox = new CheckBox
            {
                Content = text,
                IsChecked = isChecked,
                Margin = new Thickness(0, 0, 0, FieldBottomGap)
            };
            checkBox.SetResourceReference(StyleProperty, "MoyuCheckBox");
            return checkBox;
        }

        protected Border CreateNotice(string text)
        {
            var border = new Border { Margin = new Thickness(0, 4, 0, SectionBottomGap) };
            border.SetResourceReference(StyleProperty, "MoyuPanelCard");
            var block = CreateDescription(text);
            block.Margin = new Thickness(0);
            border.Child = block;
            return border;
        }

        protected StackPanel CreateActions(string primaryText, bool danger = false)
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, ActionTopGap, 0, 0)
            };

            var secondary = new Button
            {
                Content = "取消任务",
                IsEnabled = false,
                Width = 139,
                Margin = new Thickness(0, 0, ButtonGap, 0)
            };
            secondary.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            secondary.Click += (sender, args) => CancelRequested?.Invoke(this, System.EventArgs.Empty);
            _secondaryButton = secondary;
            actions.Children.Add(secondary);

            var primary = new Button
            {
                Content = primaryText,
                Width = 139
            };
            primary.SetResourceReference(StyleProperty, danger ? "MoyuDangerButton" : "MoyuPrimaryButton");
            primary.Click += (sender, args) => ExecuteRequested?.Invoke(this, System.EventArgs.Empty);
            _primaryButton = primary;
            RefreshActionState();
            actions.Children.Add(primary);
            return actions;
        }

        protected Button CreateCenteredPrimaryAction(string primaryText)
        {
            var primary = new Button
            {
                Content = primaryText,
                Width = 220,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, ActionTopGap, 0, 0)
            };
            primary.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            primary.Click += (sender, args) => ExecuteRequested?.Invoke(this, System.EventArgs.Empty);
            _primaryButton = primary;
            RefreshActionState();
            return primary;
        }

        protected virtual bool CanExecutePrimary => true;

        protected void RefreshActionState()
        {
            if (_primaryButton != null)
            {
                _primaryButton.IsEnabled = CanExecutePrimary;
            }
        }

        protected void RegisterPrimaryButton(Button button)
        {
            _primaryButton = button;
        }

        protected void RegisterSecondaryButton(Button button)
        {
            _secondaryButton = button;
        }

        protected void RequestExecute()
        {
            ExecuteRequested?.Invoke(this, System.EventArgs.Empty);
        }

        protected void RequestCancel()
        {
            CancelRequested?.Invoke(this, System.EventArgs.Empty);
        }

        protected static void ApplyComboIndex(ComboBox combo, IReadOnlyDictionary<string, string> settings, string key)
        {
            if (!settings.TryGetValue(key, out var rawValue))
            {
                return;
            }

            if (!int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            {
                return;
            }

            if (index < 0 || index >= combo.Items.Count)
            {
                return;
            }

            combo.SelectedIndex = index;
        }

        protected static void ApplyTextBox(TextBox textBox, IReadOnlyDictionary<string, string> settings, string key)
        {
            if (settings.TryGetValue(key, out var value))
            {
                textBox.Text = value;
            }
        }

        protected static void ApplyCheckBox(CheckBox checkBox, IReadOnlyDictionary<string, string> settings, string key)
        {
            if (!settings.TryGetValue(key, out var rawValue))
            {
                return;
            }

            if (bool.TryParse(rawValue, out var value))
            {
                checkBox.IsChecked = value;
            }
        }
    }
}
