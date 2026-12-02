using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class ConvertTextPanel :
        NativeToolPanelBase,
        INativeToolSettingsPanel,
        INativeToolResettablePanel,
        INativeToolCommandPanel,
        INativeToolResultPanel
    {
        private readonly ComboBox _rangeCombo;
        private readonly CheckBox _textCheckBox;
        private readonly CheckBox _outlineCheckBox;
        private readonly CheckBox _shapeCheckBox;

        public ConvertTextPanel()
        {
            var root = CreateRoot(string.Empty);

            _rangeCombo = CreateCombo("仅选中", "当前页", "全文档");
            _rangeCombo.SelectionChanged += (sender, args) => RefreshActionState();
            root.Children.Add(CreateHorizontalField("处理范围", _rangeCombo));

            _textCheckBox = CreateInlineCheckBox("文字", true);
            _outlineCheckBox = CreateInlineCheckBox("轮廓", true);
            _shapeCheckBox = CreateInlineCheckBox("形状");
            root.Children.Add(CreateTypeRow());

            var executeButton = CreateCenteredPrimaryAction("执行转曲");
            executeButton.Height = 40;
            root.Children.Add(executeButton);

            Content = root;
        }

        public string Action => Actions.ConvertText;

        protected override bool CanExecutePrimary =>
            (_textCheckBox.IsChecked == true
                || _outlineCheckBox.IsChecked == true
                || _shapeCheckBox.IsChecked == true);

        public void ApplySettings(IReadOnlyDictionary<string, string> settings)
        {
            ApplyComboIndex(_rangeCombo, settings, "rangeIndex");
            ApplyCheckBox(_textCheckBox, settings, "includeText");
            ApplyCheckBox(_outlineCheckBox, settings, "includeOutline");
            ApplyCheckBox(_shapeCheckBox, settings, "includeShape");
            RefreshActionState();
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["rangeIndex"] = _rangeCombo.SelectedIndex.ToString(),
                ["includeText"] = (_textCheckBox.IsChecked == true).ToString(),
                ["includeOutline"] = (_outlineCheckBox.IsChecked == true).ToString(),
                ["includeShape"] = (_shapeCheckBox.IsChecked == true).ToString()
            };
        }

        public void ResetSettings()
        {
            _rangeCombo.SelectedIndex = 0;
            _textCheckBox.IsChecked = true;
            _outlineCheckBox.IsChecked = true;
            _shapeCheckBox.IsChecked = false;
            RefreshActionState();
        }

        public JObject CreatePayload()
        {
            return new JObject
            {
                ["range"] = GetRangeValue(),
                ["includeHidden"] = false,
                ["includeText"] = _textCheckBox.IsChecked == true,
                ["includeOutline"] = _outlineCheckBox.IsChecked == true,
                ["includeShape"] = _shapeCheckBox.IsChecked == true
            };
        }

        public void ApplyCommandResult(ResponseDto response)
        {
            RefreshActionState();
        }

        private Grid CreateHorizontalField(string label, UIElement editor)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var labelBlock = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center
            };
            labelBlock.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            labelBlock.Margin = new Thickness(0);
            Grid.SetColumn(labelBlock, 0);
            grid.Children.Add(labelBlock);

            Grid.SetColumn(editor, 2);
            grid.Children.Add(editor);
            return grid;
        }

        private Grid CreateTypeRow()
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var labelBlock = new TextBlock
            {
                Text = "处理类型",
                VerticalAlignment = VerticalAlignment.Center
            };
            labelBlock.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            labelBlock.Margin = new Thickness(0);
            Grid.SetColumn(labelBlock, 0);
            row.Children.Add(labelBlock);

            var checks = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            checks.Children.Add(_textCheckBox);
            checks.Children.Add(_outlineCheckBox);
            checks.Children.Add(_shapeCheckBox);
            Grid.SetColumn(checks, 2);
            row.Children.Add(checks);
            return row;
        }

        private CheckBox CreateInlineCheckBox(string text, bool isChecked = false)
        {
            var checkBox = CreateCheckBox(text, isChecked);
            checkBox.Margin = new Thickness(0, 0, 10, 0);
            checkBox.Checked += (sender, args) => RefreshActionState();
            checkBox.Unchecked += (sender, args) => RefreshActionState();
            return checkBox;
        }

        private string GetRangeValue()
        {
            switch (_rangeCombo.SelectedIndex)
            {
                case 1:
                    return ToolRange.CurrentPage.ToString();
                case 2:
                    return ToolRange.Document.ToString();
                default:
                    return ToolRange.Selection.ToString();
            }
        }
    }
}
