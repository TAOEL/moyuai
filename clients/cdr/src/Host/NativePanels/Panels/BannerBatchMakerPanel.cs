using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class BannerBatchMakerPanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolCommandPanel, INativeToolStatusPanel
    {
        private const double HeaderGap = 4;
        private const double CardGap = 6;
        private const double ControlHeight = 28;
        private const double RowHeight = 36;
        private const double TableSelectorWidth = 42;
        private const double TableActionWidth = 54;
        private const double TableMinHeight = 168;
        private const double TableMaxHeight = 360;

        private static readonly BannerColumn[] Columns =
        {
            new BannerColumn("content", "内容", 220),
            new BannerColumn("direction", "方向", 72),
            new BannerColumn("clothColor", "布料色", 78),
            new BannerColumn("textColor", "字色", 78),
            new BannerColumn("lengthMm", "长度(mm)", 86),
            new BannerColumn("widthMm", "布宽(mm)", 86),
            new BannerColumn("ribbonWidthMm", "色带宽(mm)", 96),
            new BannerColumn("quantity", "数量", 72),
            new BannerColumn("signature", "落款", 150),
            new BannerColumn("signaturePosition", "落款位置", 92),
            new BannerColumn("style", "样式", 82)
        };

        private static readonly string[] Directions = { "横", "竖" };
        private static readonly string[] Colors = { "红", "黄", "蓝", "白", "黑", "绿", "橙" };
        private static readonly string[] SignaturePositions = { "左", "居中", "右" };
        private static readonly string[] Styles = { "默认", "单行", "双行" };

        private readonly List<Dictionary<string, string>> _rows = new List<Dictionary<string, string>>();
        private readonly CheckBox _convertToCurvesCheckBox;
        private readonly CheckBox _showNoteCheckBox;
        private readonly TextBox _cutMarkTextBox;
        private readonly CheckBox _exportAfterMakeCheckBox;
        private readonly TextBox _exportFolderTextBox;
        private readonly StackPanel _tableHost;
        private readonly Grid _tableHeaderHost;
        private readonly ScrollViewer _tableHeaderScrollViewer;
        private readonly ScrollViewer _tableBodyScrollViewer;
        private readonly TextBlock _summaryText;

        public BannerBatchMakerPanel()
        {
            _convertToCurvesCheckBox = CreateCheckBox("默认转曲", true);
            _convertToCurvesCheckBox.Margin = new Thickness(0);
            _showNoteCheckBox = CreateCheckBox("印规格备注", false);
            _showNoteCheckBox.Margin = new Thickness(0);
            _cutMarkTextBox = CreateTextBox("10");
            _exportAfterMakeCheckBox = CreateCheckBox("制作后导出", false);
            _exportAfterMakeCheckBox.Margin = new Thickness(0);
            _exportFolderTextBox = CreateTextBox(string.Empty);
            _summaryText = CreateMutedText(string.Empty);
            _tableHost = new StackPanel();
            _tableHeaderHost = new Grid();
            _tableHeaderScrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                CanContentScroll = false
            };
            _tableBodyScrollViewer = new ScrollViewer
            {
                MinHeight = TableMinHeight,
                MaxHeight = TableMaxHeight,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                CanContentScroll = false
            };

            var root = CreateRoot(string.Empty);
            root.Children.Add(CreateSettingsCard());
            root.Children.Add(CreateToolbar());
            root.Children.Add(CreateTableCard());
            root.Children.Add(CreateCenteredPrimaryAction("开始制作"));

            RefreshTable();
            Content = root;
            RefreshActionState();
        }

        public event Action<string, NativeToolStatusKind>? StatusRequested;

        public string Action => Actions.BannerBatchMake;

        protected override bool CanExecutePrimary => IsRowsValid();

        public void ApplySettings(IReadOnlyDictionary<string, string> settings)
        {
            if (settings.TryGetValue("table", out var table) && !string.IsNullOrWhiteSpace(table))
            {
                ReplaceRows(ParseRows(table));
            }

            ApplyCheckBox(_convertToCurvesCheckBox, settings, "convertToCurves");
            ApplyCheckBox(_showNoteCheckBox, settings, "showNote");
            ApplyCheckBox(_exportAfterMakeCheckBox, settings, "exportAfterMake");
            if (settings.TryGetValue("exportFolder", out var exportFolder))
            {
                _exportFolderTextBox.Text = exportFolder;
            }
            if (settings.TryGetValue("cutMarkMm", out var cutMark) && !string.IsNullOrWhiteSpace(cutMark))
            {
                _cutMarkTextBox.Text = cutMark;
            }

            RefreshActionState();
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["table"] = SerializeRows(),
                ["convertToCurves"] = (_convertToCurvesCheckBox.IsChecked == true).ToString(),
                ["showNote"] = (_showNoteCheckBox.IsChecked == true).ToString(),
                ["cutMarkMm"] = _cutMarkTextBox.Text,
                ["exportAfterMake"] = (_exportAfterMakeCheckBox.IsChecked == true).ToString(),
                ["exportFolder"] = _exportFolderTextBox.Text
            };
        }

        public void ResetSettings()
        {
            _rows.Clear();
            _convertToCurvesCheckBox.IsChecked = true;
            _showNoteCheckBox.IsChecked = false;
            _cutMarkTextBox.Text = "10";
            _exportAfterMakeCheckBox.IsChecked = false;
            _exportFolderTextBox.Text = string.Empty;
            RefreshTable();
        }

        public JObject CreatePayload()
        {
            var rows = new JArray();
            foreach (var row in _rows)
            {
                rows.Add(new JObject
                {
                    ["content"] = ReadValue(row, "content"),
                    ["direction"] = ReadValue(row, "direction"),
                    ["clothColor"] = ReadValue(row, "clothColor"),
                    ["textColor"] = ReadValue(row, "textColor"),
                    ["lengthMm"] = ReadValue(row, "lengthMm"),
                    ["widthMm"] = ReadValue(row, "widthMm"),
                    ["ribbonWidthMm"] = ReadValue(row, "ribbonWidthMm"),
                    ["quantity"] = ReadValue(row, "quantity"),
                    ["signature"] = ReadValue(row, "signature"),
                    ["signaturePosition"] = ReadValue(row, "signaturePosition"),
                    ["style"] = ReadValue(row, "style")
                });
            }

            return new JObject
            {
                ["rows"] = rows,
                ["convertToCurves"] = _convertToCurvesCheckBox.IsChecked == true,
                ["showNote"] = _showNoteCheckBox.IsChecked == true,
                ["cutMarkMm"] = ReadCutMarkMm(),
                ["exportAfterMake"] = _exportAfterMakeCheckBox.IsChecked == true,
                ["exportFolder"] = _exportFolderTextBox.Text.Trim(),
                ["exportFormat"] = "PNG"
            };
        }

        private UIElement CreateSettingsCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(CreateSectionTitle("制作参数"));

            var grid = new Grid { Margin = new Thickness(0, HeaderGap, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddSetting(grid, 0, "默认单位", "毫米（mm）");
            AddSetting(grid, 2, "生成方式", "每行一条横幅 · 每份一页");
            Grid.SetColumn(_convertToCurvesCheckBox, 4);
            grid.Children.Add(_convertToCurvesCheckBox);
            stack.Children.Add(grid);

            var optionGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            optionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            optionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            optionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            optionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            optionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            optionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _showNoteCheckBox.Margin = new Thickness(0, 0, 0, 0);
            Grid.SetColumn(_showNoteCheckBox, 0);
            optionGrid.Children.Add(_showNoteCheckBox);
            var cutMarkLabel = CreateMutedText("裁切线(mm)");
            cutMarkLabel.Margin = new Thickness(0, 0, 0, 0);
            Grid.SetColumn(cutMarkLabel, 2);
            optionGrid.Children.Add(cutMarkLabel);
            _cutMarkTextBox.Height = 32;
            Grid.SetColumn(_cutMarkTextBox, 4);
            optionGrid.Children.Add(_cutMarkTextBox);
            stack.Children.Add(optionGrid);

            var exportGrid = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            exportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            exportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            exportGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(_exportAfterMakeCheckBox, 0);
            exportGrid.Children.Add(_exportAfterMakeCheckBox);
            _exportFolderTextBox.Height = 32;
            _exportFolderTextBox.ToolTip = "留空则导出到当前文档所在目录";
            Grid.SetColumn(_exportFolderTextBox, 2);
            exportGrid.Children.Add(_exportFolderTextBox);
            stack.Children.Add(exportGrid);

            var notice = CreateMutedText("在下方表格逐行填写横幅参数；长度、布宽和色带宽均按毫米填写。");
            notice.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(notice);
            return CreateCard(stack);
        }

        private double ReadCutMarkMm()
        {
            return double.TryParse(_cutMarkTextBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? Math.Max(0, Math.Min(100, value))
                : 10;
        }

        private UIElement CreateToolbar()
        {
            var grid = new Grid { Margin = new Thickness(0, CardGap, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(CreateSmallButton("添加行", AddRow));
            actions.Children.Add(CreateSmallButton("从剪贴板粘贴", PasteClipboardRows));
            actions.Children.Add(CreateSmallButton("示例", LoadExample));
            actions.Children.Add(CreateDangerButton("清空", ClearRows));
            Grid.SetColumn(actions, 0);
            grid.Children.Add(actions);

            Grid.SetColumn(_summaryText, 1);
            grid.Children.Add(_summaryText);
            return grid;
        }

        private UIElement CreateTableCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(CreateSectionTitle("横幅内容表"));

            _tableHeaderScrollViewer.Content = _tableHeaderHost;
            _tableBodyScrollViewer.Content = _tableHost;
            _tableBodyScrollViewer.SetResourceReference(StyleProperty, "MoyuTableScrollViewer");
            _tableBodyScrollViewer.ScrollChanged += OnTableBodyScrollChanged;

            var tableStack = new StackPanel();
            tableStack.Children.Add(_tableHeaderScrollViewer);
            tableStack.Children.Add(_tableBodyScrollViewer);

            var tableShell = new Border
            {
                Margin = new Thickness(0, HeaderGap, 0, 0),
                Padding = new Thickness(0),
                Child = tableStack,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1)
            };
            tableShell.SetResourceReference(BackgroundProperty, "MoyuBgSurface");
            tableShell.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            stack.Children.Add(tableShell);

            var hint = CreateMutedText("支持直接编辑，也支持从 Excel 复制后粘贴。");
            hint.Margin = new Thickness(0, 5, 0, 0);
            stack.Children.Add(hint);
            return CreateCard(stack);
        }

        private void OnTableBodyScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (Math.Abs(e.HorizontalChange) > 0.01)
            {
                _tableHeaderScrollViewer.ScrollToHorizontalOffset(e.HorizontalOffset);
            }
        }

        private void RefreshTable()
        {
            _tableHost.Children.Clear();
            _tableHeaderHost.Children.Clear();

            var width = TableSelectorWidth + TableActionWidth + Columns.Sum(column => column.Width);
            _tableHeaderHost.Width = width;
            _tableHeaderHost.Children.Add(CreateTableRow(isHeader: true, rowIndex: -1));

            for (var index = 0; index < _rows.Count; index++)
            {
                _tableHost.Children.Add(CreateTableRow(isHeader: false, rowIndex: index));
            }

            _summaryText.Text = "共 " + _rows.Count.ToString(CultureInfo.InvariantCulture) + " 行";
            RefreshActionState();
            RequestStatus(_rows.Count == 0 ? "请添加横幅数据" : "已准备 " + _rows.Count.ToString(CultureInfo.InvariantCulture) + " 行", _rows.Count == 0 ? NativeToolStatusKind.Neutral : NativeToolStatusKind.Success);
        }

        private Grid CreateTableRow(bool isHeader, int rowIndex)
        {
            var grid = new Grid
            {
                Width = TableSelectorWidth + TableActionWidth + Columns.Sum(column => column.Width),
                MinHeight = isHeader ? 32 : RowHeight
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TableSelectorWidth) });
            foreach (var column in Columns)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(column.Width) });
            }
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TableActionWidth) });
            grid.SetResourceReference(BackgroundProperty, isHeader ? "MoyuBgInset" : "MoyuBgSurface");

            AddTableCell(grid, 0, isHeader ? "序号" : (rowIndex + 1).ToString(CultureInfo.InvariantCulture), isHeader);

            for (var index = 0; index < Columns.Length; index++)
            {
                var column = Columns[index];
                var content = isHeader
                    ? (UIElement)CreateHeaderCell(column.Header)
                    : CreateEditorCell(rowIndex, column);
                AddTableCell(grid, index + 1, content, isHeader);
            }

            if (isHeader)
            {
                AddTableCell(grid, Columns.Length + 1, "操作", true);
            }
            else
            {
                AddTableCell(grid, Columns.Length + 1, CreateTableButton("删除", () => RemoveRow(rowIndex), true), false);
            }

            return grid;
        }

        private UIElement CreateEditorCell(int rowIndex, BannerColumn column)
        {
            var row = _rows[rowIndex];
            var value = ReadValue(row, column.Key);
            switch (column.Key)
            {
                case "direction":
                    return CreateComboEditor(rowIndex, column.Key, Directions, value);
                case "clothColor":
                case "textColor":
                    return CreateComboEditor(rowIndex, column.Key, Colors, value);
                case "signaturePosition":
                    return CreateComboEditor(rowIndex, column.Key, SignaturePositions, value);
                case "style":
                    return CreateComboEditor(rowIndex, column.Key, Styles, value);
                default:
                    return CreateTextEditor(rowIndex, column.Key, value);
            }
        }

        private TextBox CreateTextEditor(int rowIndex, string key, string value)
        {
            var editor = CreateTextBox(value);
            editor.Height = ControlHeight;
            editor.Margin = new Thickness(2);
            editor.VerticalContentAlignment = VerticalAlignment.Center;
            editor.TextChanged += (sender, args) =>
            {
                _rows[rowIndex][key] = editor.Text.Trim();
                RefreshActionState();
                RequestParameterStatus();
            };
            return editor;
        }

        private ComboBox CreateComboEditor(int rowIndex, string key, IEnumerable<string> values, string value)
        {
            var list = values.ToArray();
            var combo = CreateCombo(list);
            combo.Height = ControlHeight;
            combo.Margin = new Thickness(2);
            combo.SelectedItem = list.FirstOrDefault(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase)) ?? list[0];
            combo.SelectionChanged += (sender, args) =>
            {
                _rows[rowIndex][key] = combo.SelectedItem?.ToString() ?? string.Empty;
                RefreshActionState();
                RequestParameterStatus();
            };
            return combo;
        }

        private static void AddTableCell(Grid grid, int column, string text, bool isHeader)
        {
            AddTableCell(grid, column, isHeader ? CreateHeaderCell(text) : CreateCellText(text), isHeader);
        }

        private static void AddTableCell(Grid grid, int column, UIElement content, bool isHeader)
        {
            var border = new Border
            {
                Child = content,
                Padding = new Thickness(4, 0, 4, 0),
                BorderThickness = new Thickness(0, 0, 1, 1)
            };
            border.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            Grid.SetColumn(border, column);
            grid.Children.Add(border);
        }

        private static TextBlock CreateHeaderCell(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return block;
        }

        private static TextBlock CreateCellText(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 11
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            return block;
        }

        private static Button CreateTableButton(string text, Action action, bool danger)
        {
            var button = new Button
            {
                Content = text,
                Height = 24,
                MinHeight = 0,
                MinWidth = 0,
                Padding = new Thickness(6, 0, 6, 0),
                Margin = new Thickness(2, 0, 2, 0),
                FontSize = 11
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            if (danger)
            {
                button.SetResourceReference(ForegroundProperty, "MoyuAccentDanger");
            }

            button.Click += (sender, args) => action();
            return button;
        }

        private static Border CreateCard(UIElement content)
        {
            var card = new Border
            {
                Margin = new Thickness(0, 0, 0, CardGap),
                Padding = new Thickness(8),
                Child = content
            };
            card.SetResourceReference(StyleProperty, "MoyuPanelCard");
            return card;
        }

        private static TextBlock CreateSectionTitle(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return block;
        }

        private static TextBlock CreateMutedText(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 11,
                LineHeight = 16,
                VerticalAlignment = VerticalAlignment.Center
            };
            block.SetResourceReference(StyleProperty, "MoyuDescriptionText");
            return block;
        }

        private static Button CreateSmallButton(string text, Action action)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinHeight = 0,
                MinWidth = 0,
                Margin = new Thickness(0, 0, 6, 0),
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 12
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private static Button CreateDangerButton(string text, Action action)
        {
            var button = CreateSmallButton(text, action);
            button.SetResourceReference(ForegroundProperty, "MoyuAccentDanger");
            return button;
        }

        private void AddSetting(Grid grid, int column, string label, string value)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var labelBlock = CreateMutedText(label + "：");
            labelBlock.Margin = new Thickness(0, 0, 4, 0);
            row.Children.Add(labelBlock);
            var valueBlock = CreateMutedText(value);
            valueBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            row.Children.Add(valueBlock);
            Grid.SetColumn(row, column);
            grid.Children.Add(row);
        }

        private static Dictionary<string, string> CreateDefaultRow()
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["content"] = string.Empty,
                ["direction"] = "横",
                ["clothColor"] = "红",
                ["textColor"] = "白",
                ["lengthMm"] = "3000",
                ["widthMm"] = "700",
                ["ribbonWidthMm"] = "0",
                ["quantity"] = "1",
                ["signature"] = string.Empty,
                ["signaturePosition"] = "右",
                ["style"] = "默认"
            };
        }

        private void AddRow()
        {
            _rows.Add(CreateDefaultRow());
            RefreshTable();
        }

        private void RemoveRow(int index)
        {
            if (index < 0 || index >= _rows.Count)
            {
                return;
            }

            _rows.RemoveAt(index);
            RefreshTable();
        }

        private void ClearRows()
        {
            _rows.Clear();
            RefreshTable();
        }

        private void LoadExample()
        {
            _rows.Clear();
            _rows.Add(CreateRow("开业大吉", "横", "红", "黄", "5000", "700", "80", "1", "幸福门店", "右", "默认"));
            _rows.Add(CreateRow("招聘启事", "横", "蓝", "白", "3000", "600", "0", "2", "联系电话", "居中", "默认"));
            _rows.Add(CreateRow("活动入口", "竖", "白", "红", "1200", "800", "50", "1", "现场报名", "左", "默认"));
            RefreshTable();
        }

        private void PasteClipboardRows()
        {
            if (!ClipboardRetry.TryGetText(out var clipboardText))
            {
                RequestStatus("剪贴板没有可用文本", NativeToolStatusKind.Neutral);
                return;
            }

            var rows = ParseRows(clipboardText);
            if (rows.Count == 0)
            {
                RequestStatus("没有读取到可用数据", NativeToolStatusKind.Neutral);
                return;
            }

            ReplaceRows(rows);
            var pastedMessage = "已粘贴 " + rows.Count.ToString(CultureInfo.InvariantCulture) + " 行";
            var firstInvalid = FindFirstInvalidRowNumber();
            RequestStatus(
                firstInvalid > 0
                    ? pastedMessage + " · 第 " + firstInvalid.ToString(CultureInfo.InvariantCulture) + " 行需要检查"
                    : pastedMessage,
                firstInvalid > 0 ? NativeToolStatusKind.Error : NativeToolStatusKind.Success);
        }

        private void ReplaceRows(IReadOnlyList<Dictionary<string, string>> rows)
        {
            _rows.Clear();
            _rows.AddRange(rows);
            RefreshTable();
        }

        private IReadOnlyList<Dictionary<string, string>> ParseRows(string text)
        {
            var source = text ?? string.Empty;
            var lines = source.Replace("\r\n", "\n").Replace('\r', '\n').Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0)
            {
                return Array.Empty<Dictionary<string, string>>();
            }

            var delimiter = source.IndexOf('\t') >= 0 ? '\t' : ',';
            var first = SplitLine(lines[0], delimiter);
            var hasHeader = HasKnownHeader(first);
            var headers = hasHeader ? NormalizeHeaders(first) : DefaultHeaders();
            var start = hasHeader ? 1 : 0;
            var rows = new List<Dictionary<string, string>>();
            for (var i = start; i < lines.Length; i++)
            {
                var values = SplitLine(lines[i], delimiter);
                var row = CreateDefaultRow();
                for (var j = 0; j < headers.Length && j < values.Length; j++)
                {
                    if (row.ContainsKey(headers[j]))
                    {
                        row[headers[j]] = values[j].Trim();
                    }
                }

                if (!string.IsNullOrWhiteSpace(ReadValue(row, "content")))
                {
                    rows.Add(row);
                }
            }

            return rows;
        }

        private static string[] SplitLine(string line, char delimiter)
        {
            var values = new List<string>();
            var current = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (ch == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        quoted = !quoted;
                    }

                    continue;
                }

                if (ch == delimiter && !quoted)
                {
                    values.Add(current.ToString());
                    current.Clear();
                    continue;
                }

                current.Append(ch);
            }

            values.Add(current.ToString());
            return values.ToArray();
        }

        private static Dictionary<string, string> CreateRow(params string[] values)
        {
            var row = CreateDefaultRow();
            for (var i = 0; i < Columns.Length && i < values.Length; i++)
            {
                row[Columns[i].Key] = values[i];
            }

            return row;
        }

        private static bool HasKnownHeader(IEnumerable<string> cells)
        {
            return cells.Any(cell => string.Equals(NormalizeHeader(cell), "content", StringComparison.OrdinalIgnoreCase));
        }

        private static string[] NormalizeHeaders(IEnumerable<string> headers)
        {
            return headers.Select(NormalizeHeader).ToArray();
        }

        private static string NormalizeHeader(string header)
        {
            switch ((header ?? string.Empty).Trim())
            {
                case "内容":
                case "content":
                    return "content";
                case "方向":
                case "direction":
                    return "direction";
                case "布料色":
                case "clothColor":
                    return "clothColor";
                case "字色":
                case "textColor":
                    return "textColor";
                case "长度":
                case "lengthMm":
                    return "lengthMm";
                case "布宽":
                case "widthMm":
                    return "widthMm";
                case "色带宽":
                case "ribbonWidthMm":
                    return "ribbonWidthMm";
                case "数量":
                case "quantity":
                    return "quantity";
                case "落款":
                case "signature":
                    return "signature";
                case "落款位置":
                case "signaturePosition":
                    return "signaturePosition";
                case "样式":
                case "style":
                    return "style";
                default:
                    return (header ?? string.Empty).Trim();
            }
        }

        private static string[] DefaultHeaders()
        {
            return Columns.Select(column => column.Key).ToArray();
        }

        private static string ReadValue(IReadOnlyDictionary<string, string> row, string key)
        {
            return row.TryGetValue(key, out var value) ? value : string.Empty;
        }

        private bool IsRowsValid()
        {
            if (_rows.Count == 0)
            {
                return false;
            }

            foreach (var row in _rows)
            {
                if (string.IsNullOrWhiteSpace(ReadValue(row, "content"))
                    || !IsKnownColor(ReadValue(row, "clothColor"))
                    || !IsKnownColor(ReadValue(row, "textColor"))
                    || ReadPositiveDouble(row, "lengthMm") <= 0
                    || ReadPositiveDouble(row, "widthMm") <= 0
                    || ReadNonNegativeDouble(row, "ribbonWidthMm") < 0
                    || ReadPositiveInt(row, "quantity") < 1)
                {
                    return false;
                }
            }

            return true;
        }

        private int FindFirstInvalidRowNumber()
        {
            for (var index = 0; index < _rows.Count; index++)
            {
                var row = _rows[index];
                if (string.IsNullOrWhiteSpace(ReadValue(row, "content"))
                    || !IsKnownColor(ReadValue(row, "clothColor"))
                    || !IsKnownColor(ReadValue(row, "textColor"))
                    || ReadPositiveDouble(row, "lengthMm") <= 0
                    || ReadPositiveDouble(row, "widthMm") <= 0
                    || ReadNonNegativeDouble(row, "ribbonWidthMm") < 0
                    || ReadPositiveInt(row, "quantity") < 1)
                {
                    return index + 1;
                }
            }

            return 0;
        }

        private static double ReadPositiveDouble(IReadOnlyDictionary<string, string> row, string key)
        {
            return double.TryParse(ReadValue(row, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0;
        }

        private static double ReadNonNegativeDouble(IReadOnlyDictionary<string, string> row, string key)
        {
            var raw = ReadValue(row, key);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return 0;
            }

            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : -1;
        }

        private static int ReadPositiveInt(IReadOnlyDictionary<string, string> row, string key)
        {
            var raw = ReadValue(row, key);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return 1;
            }

            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;
        }

        private static bool IsKnownColor(string value)
        {
            var text = (value ?? string.Empty).Trim();
            if (Colors.Any(color => string.Equals(color, text, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                text = text.Substring(1);
            }

            return text.Length == 6 && int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
        }

        private string SerializeRows()
        {
            var lines = new List<string>
            {
                string.Join("\t", new[] { "内容", "方向", "布料色", "字色", "长度", "布宽", "色带宽", "数量", "落款", "落款位置", "样式" })
            };
            lines.AddRange(_rows.Select(row => string.Join("\t", Columns.Select(column => EscapeCell(ReadValue(row, column.Key))))));
            return string.Join(System.Environment.NewLine, lines);
        }

        private static string EscapeCell(string value)
        {
            var text = value ?? string.Empty;
            return text.IndexOfAny(new[] { '\t', '\r', '\n', '"' }) >= 0
                ? "\"" + text.Replace("\"", "\"\"") + "\""
                : text;
        }

        private void RequestParameterStatus()
        {
            if (!IsRowsValid())
            {
                RequestStatus("请检查内容、颜色、尺寸和数量", NativeToolStatusKind.Error);
                return;
            }

            var warning = FindProductionWarning();
            if (warning.Length > 0)
            {
                RequestStatus(warning, NativeToolStatusKind.Neutral);
                return;
            }

            RequestStatus("参数有效 · 可开始制作", NativeToolStatusKind.Neutral);
        }

        /// <summary>
        /// 量产前预检：色带盖满整页、字数明显超出可分栏、单条过大等会直接印坏的情况提前提示，
        /// 避免整批出图后才发现问题。
        /// </summary>
        private string FindProductionWarning()
        {
            for (var index = 0; index < _rows.Count; index++)
            {
                var row = _rows[index];
                var rowNumber = index + 1;
                var length = ReadPositiveDouble(row, "lengthMm");
                var width = ReadPositiveDouble(row, "widthMm");
                var ribbon = ReadNonNegativeDouble(row, "ribbonWidthMm");
                if (length <= 0 || width <= 0)
                {
                    continue;
                }

                var pageWidth = string.Equals(ReadValue(row, "direction"), "竖", StringComparison.OrdinalIgnoreCase) ? width : length;
                var pageHeight = string.Equals(ReadValue(row, "direction"), "竖", StringComparison.OrdinalIgnoreCase) ? length : width;

                if (ribbon >= pageHeight / 2 && ribbon > 0)
                {
                    return "第 " + rowNumber.ToString(CultureInfo.InvariantCulture) + " 行色带已达布宽一半，会盖住主文字";
                }

                if (pageHeight > 0 && pageWidth / pageHeight > 30)
                {
                    return "第 " + rowNumber.ToString(CultureInfo.InvariantCulture) + " 行长宽比超过 30:1，文字会过扁";
                }
            }

            return string.Empty;
        }

        private void RequestStatus(string message, NativeToolStatusKind kind)
        {
            StatusRequested?.Invoke(message, kind);
        }

        private sealed class BannerColumn
        {
            public BannerColumn(string key, string header, double width)
            {
                Key = key;
                Header = header;
                Width = width;
            }

            public string Key { get; }
            public string Header { get; }
            public double Width { get; }
        }
    }
}
