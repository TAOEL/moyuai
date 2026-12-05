using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    /// <summary>
    /// 面板顶部的实时快照卡片：文档名、选区数量、对象类型、刷新时间。
    /// 只展示 detectToolRuntime 返回的字段，不自行缓存或推断旧值。
    /// </summary>
    public sealed class SnapshotPreviewView : Border
    {
        private readonly TextBlock _documentValue;
        private readonly TextBlock _selectionValue;
        private readonly TextBlock _typeValue;
        private readonly Border _statusDot;
        private readonly TextBlock _statusText;
        private readonly TextBlock _updatedText;

        public SnapshotPreviewView()
        {
            Height = 160;
            Margin = new Thickness(0, 0, 0, 16);
            Padding = new Thickness(14, 12, 14, 10);
            SetResourceReference(StyleProperty, "MoyuToolPreviewPanel");

            _documentValue = CreateValueText(13, FontWeights.SemiBold, "MoyuTextPrimary");
            _selectionValue = CreateValueText(14, FontWeights.SemiBold, "MoyuAccentPrimary");
            _typeValue = CreateValueText(11, FontWeights.Normal, "MoyuTextSecondary");
            _statusText = CreateValueText(11, FontWeights.Normal, "MoyuTextSecondary");
            _updatedText = CreateValueText(10, FontWeights.Normal, "MoyuTextTertiary");
            _updatedText.HorizontalAlignment = HorizontalAlignment.Right;

            _statusDot = new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            _statusDot.SetResourceReference(BackgroundProperty, "MoyuTextTertiary");

            Child = BuildContent();
            Apply(SnapshotPreviewState.Waiting());
        }

        public void Apply(SnapshotPreviewState state)
        {
            var value = state ?? SnapshotPreviewState.Waiting();
            _documentValue.Text = value.DocumentText;
            _documentValue.ToolTip = value.DocumentText;
            _selectionValue.Text = value.SelectionText;
            _typeValue.Text = value.TypeText;
            _typeValue.ToolTip = value.TypeText;
            _statusText.Text = value.StatusText;
            _statusText.ToolTip = value.StatusText;
            _updatedText.Text = value.UpdatedText;

            var brushKey = ResolveToneBrush(value.Tone);
            _statusDot.SetResourceReference(BackgroundProperty, brushKey);
            _statusText.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            _documentValue.SetResourceReference(
                TextBlock.ForegroundProperty,
                value.IsFailure ? "MoyuTextTertiary" : "MoyuTextPrimary");
        }

        private UIElement BuildContent()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var documentRow = CreateLabeledRow("文档", _documentValue);
            Grid.SetRow(documentRow, 0);
            grid.Children.Add(documentRow);

            var selectionRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            selectionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            selectionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var selectionLabel = CreateLabel("选区");
            Grid.SetColumn(selectionLabel, 0);
            selectionRow.Children.Add(selectionLabel);

            var selectionValue = new Grid();
            selectionValue.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            selectionValue.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(_selectionValue, 0);
            selectionValue.Children.Add(_selectionValue);
            _typeValue.Margin = new Thickness(10, 0, 0, 0);
            _typeValue.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_typeValue, 1);
            selectionValue.Children.Add(_typeValue);
            Grid.SetColumn(selectionValue, 1);
            selectionRow.Children.Add(selectionValue);

            Grid.SetRow(selectionRow, 1);
            grid.Children.Add(selectionRow);

            var statusRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var statusValue = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusValue.Children.Add(_statusDot);
            statusValue.Children.Add(_statusText);
            Grid.SetColumn(statusValue, 0);
            statusRow.Children.Add(statusValue);
            Grid.SetColumn(_updatedText, 1);
            statusRow.Children.Add(_updatedText);

            Grid.SetRow(statusRow, 2);
            grid.Children.Add(statusRow);

            return grid;
        }

        private static Grid CreateLabeledRow(string label, TextBlock value)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var labelText = CreateLabel(label);
            Grid.SetColumn(labelText, 0);
            row.Children.Add(labelText);

            value.TextTrimming = TextTrimming.CharacterEllipsis;
            Grid.SetColumn(value, 1);
            row.Children.Add(value);
            return row;
        }

        private static TextBlock CreateLabel(string text)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            return label;
        }

        private static TextBlock CreateValueText(double fontSize, FontWeight fontWeight, string brushKey)
        {
            var text = new TextBlock
            {
                FontSize = fontSize,
                FontWeight = fontWeight,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return text;
        }

        private static string ResolveToneBrush(SnapshotPreviewTone tone)
        {
            switch (tone)
            {
                case SnapshotPreviewTone.Ready:
                    return "MoyuStatusSuccessText";
                case SnapshotPreviewTone.Busy:
                    return "MoyuStatusBusyText";
                case SnapshotPreviewTone.Error:
                    return "MoyuStatusErrorText";
                case SnapshotPreviewTone.Warning:
                    return "MoyuTextSecondary";
                default:
                    return "MoyuTextTertiary";
            }
        }
    }
}
