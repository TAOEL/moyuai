using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Microsoft.Win32;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Host.NativePanels;
using Moyu.Cdr.Host.NativePanels.Components;
using Moyu.Cdr.Shared;
using ExcelReaderFactory = ExcelDataReader.ExcelReaderFactory;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class BatchLayoutPanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolCommandPanel, INativeToolRuntimeStatePanel, INativeToolResultPanel, INativeToolProgressPanel, INativeToolStatusPanel
    {
        private const double CardGap = 4;
        private const double CardPadding = 8;
        private const double HeaderGap = 4;
        private const double ControlHeight = 28;
        private const double SmallControlHeight = 24;
        private const double SourceLabelWidth = 48;
        private const double TableCheckSize = 12;
        private const double TableRowHeight = 20;
        private const double TableCellFontSize = 11;
        private const double TitleFontSize = 13;
        private const double TableSelectorColumnWidth = 32;
        private const double TableMinColumnWidth = 76;
        private const double TableMaxColumnWidth = 220;
        private const double BodyFontSize = 12;
        private const double MetaFontSize = 11;
        private const double MicroFontSize = 10;
        private static readonly Brush AccentButtonTextBrush = Brushes.White;
        private static readonly Brush ImageAccentBrush = new SolidColorBrush(Color.FromRgb(255, 195, 0));

        private readonly Dictionary<string, string> _headerRow = new Dictionary<string, string>();
        private readonly List<string> _headers = new List<string>();
        private readonly List<Dictionary<string, string>> _rows = new List<Dictionary<string, string>>();
        private readonly Dictionary<string, LayoutBindingState> _bindings = new Dictionary<string, LayoutBindingState>();
        private readonly HashSet<int> _selectedRows = new HashSet<int>();
        private readonly List<int> _templateShapeIds = new List<int>();
        private readonly TextBox _fileTextBox;
        private readonly TextBox _pasteTextBox;
        private readonly Grid _sourceContentHost;
        private readonly ContentControl _tableHeaderHost;
        private readonly StackPanel _tableHost;
        private readonly ScrollViewer _tableHeaderScrollViewer;
        private readonly ScrollViewer _tableBodyScrollViewer;
        private readonly TextBlock _summaryText;
        private readonly CheckBox _skipFirstRowCheckBox;
        private readonly TextBlock _templateInfoText;
        private readonly WrapPanel _bindingListHost;
        private readonly List<double> _tableColumnWidths = new List<double>();
        private readonly TextBox _perRowTextBox;
        private readonly TextBox _pageMarginTextBox;
        private readonly TextBox _hSpacingTextBox;
        private readonly TextBox _vSpacingTextBox;
        private readonly ComboBox _imageFitCombo;
        private readonly CheckBox _autoPageCheckBox;
        private readonly TextBox _autoPageStartPageTextBox;
        private readonly CheckBox _groupLayoutsCheckBox;
        private readonly Button _executeButton;
        private Action<int, int, int?>? _progressReporter;
        private MoyuSourceSwitch? _sourceSwitch;
        private string _dataSource = "excel";
        private bool _templateSet;
        private bool _isExecuting;

        public BatchLayoutPanel()
        {
            _fileTextBox = CreateTextBox(@"D:\工作\员工数据.xlsx");
            _pasteTextBox = CreateTextBox(string.Empty);
            _sourceContentHost = new Grid();
            _tableHeaderHost = new ContentControl();
            _tableHost = new StackPanel();
            _tableHeaderScrollViewer = new ScrollViewer();
            _tableBodyScrollViewer = new ScrollViewer();
            _summaryText = CreateMutedText(string.Empty);
            _skipFirstRowCheckBox = CreateSmallCheckBox("跳过首行", true);
            _templateInfoText = CreateMutedText(string.Empty);
            _bindingListHost = new WrapPanel();
            _perRowTextBox = CreateTextBox("3");
            _pageMarginTextBox = CreateTextBox("0");
            _hSpacingTextBox = CreateTextBox("0");
            _vSpacingTextBox = CreateTextBox("0");
            _imageFitCombo = CreateCombo("填充", "适应", "拉伸", "居中");
            _autoPageCheckBox = CreateSmallCheckBox("自动分页", false);
            _autoPageStartPageTextBox = CreateTextBox("2");
            _groupLayoutsCheckBox = CreateSmallCheckBox("群组", true);

            ResetDefaultHeaders();
            SeedData();
            ApplyCompactSizing();

            var root = CreateRoot(string.Empty);
            root.Children.Add(CreateCard(CreateDataSourceCard()));
            root.Children.Add(CreateCard(CreateDataPreviewCard(), new Thickness(CardPadding)));
            root.Children.Add(CreateCard(CreateTemplateCard(), new Thickness(CardPadding)));
            root.Children.Add(CreateCard(CreateLayoutParamsCard(), new Thickness(CardPadding)));

            _executeButton = CreatePrimaryActionButton("批量排版");
            RefreshPrimaryActionVisual();
            root.Children.Add(CreateActionRow());

            RefreshSourceTabs();
            RefreshSourceContent();
            RefreshTable();
            RefreshTemplateInfo();
            RefreshBindingList();
            RefreshAutoPageStartState();
            HookRuntimeRefresh();
            Content = root;
        }

        public string Action => Actions.BatchLayout;

        public event EventHandler? RuntimeStateRefreshRequested;

        public event Action<string, NativeToolStatusKind>? StatusRequested;

        public string RuntimeStateAction => Actions.DetectToolRuntime;

        protected override bool CanExecutePrimary => !_isExecuting;

        public override void SetExecuting(bool isExecuting)
        {
            _isExecuting = isExecuting;
            SetInteractiveChildrenEnabled(this, !isExecuting);
            base.SetExecuting(isExecuting);
            if (isExecuting)
            {
                ShowProgress(0, Math.Max(1, GetPayloadRowCount()), 0);
            }
            else
            {
                RefreshAutoPageStartState();
            }

            RefreshPrimaryActionVisual();
        }

        private void SetInteractiveChildrenEnabled(DependencyObject root, bool isEnabled)
        {
            var childCount = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < childCount; index++)
            {
                var child = VisualTreeHelper.GetChild(root, index);
                if (!ReferenceEquals(child, _executeButton))
                {
                    if (child is Button button)
                    {
                        button.IsEnabled = isEnabled;
                    }
                    else if (child is TextBox textBox)
                    {
                        textBox.IsEnabled = isEnabled;
                    }
                    else if (child is ComboBox comboBox)
                    {
                        comboBox.IsEnabled = isEnabled;
                    }
                    else if (child is CheckBox checkBox)
                    {
                        checkBox.IsEnabled = isEnabled;
                    }
                }

                SetInteractiveChildrenEnabled(child, isEnabled);
            }

            if (isEnabled)
            {
                RefreshAutoPageStartState();
            }
        }

        public void ApplyProgress(EventDto dto)
        {
            if (dto.Payload.Value<string>("action") != Actions.BatchLayout)
            {
                return;
            }

            var arranged = Math.Max(0, dto.Payload.Value<int?>("arranged") ?? 0);
            var rows = Math.Max(0, dto.Payload.Value<int?>("rows") ?? 0);
            var percent = dto.Payload.Value<int?>("percent");
            ShowProgress(arranged, rows, percent);
        }

        public void AttachProgressReporter(Action<int, int, int?> reporter)
        {
            _progressReporter = reporter;
        }

        public JObject CreateRuntimeStatePayload()
        {
            var payload = new JObject
            {
                ["dataSource"] = _dataSource,
                ["perRow"] = ReadInt(_perRowTextBox.Text, 3),
                ["pageMargin"] = ReadDouble(_pageMarginTextBox.Text, 2),
                ["horizontalSpacing"] = ReadDouble(_hSpacingTextBox.Text, 3),
                ["verticalSpacing"] = ReadDouble(_vSpacingTextBox.Text, 2),
                ["imageFit"] = GetImageFitValue(),
                ["autoPage"] = _autoPageCheckBox.IsChecked == true,
                ["autoPageStartPage"] = ReadInt(_autoPageStartPageTextBox.Text, 2),
                ["groupLayouts"] = _groupLayoutsCheckBox.IsChecked == true,
                ["skipFirstRow"] = _skipFirstRowCheckBox.IsChecked == true,
                ["hasTemplate"] = _templateShapeIds.Count > 0,
                ["templateShapeIds"] = new JArray(_templateShapeIds),
                ["bindings"] = CreateBindingPayload(),
                ["rowCount"] = GetPayloadRowCount()
            };
            payload["targetAction"] = Action;
            return payload;
        }

        public void ApplyCommandResult(Moyu.Cdr.Bridge.DTO.ResponseDto response)
        {
            if (response.Success)
            {
                var arranged = response.Payload.Value<int?>("arranged") ?? _selectedRows.Count;
                var rows = response.Payload.Value<int?>("rows") ?? Math.Max(arranged, GetPayloadRowCount());
                ShowProgress(arranged, rows, 100);
                RefreshPrimaryActionVisual();
                return;
            }

            _progressReporter?.Invoke(0, 0, null);
            RefreshPrimaryActionVisual();
        }

        public void SetRuntimeStateRefreshing(bool isRefreshing)
        {
            RefreshPrimaryActionVisual();
        }

        public void ApplyRuntimeState(RuntimeStateResult state, JObject payload)
        {
            if (payload["selectionCount"] != null || state.State == RuntimeState.NoSelection)
            {
                _templateSet = _templateShapeIds.Count > 0;
                RefreshTemplateInfo();
            }

            RefreshPrimaryActionVisual();
        }

        public void ApplySettings(IReadOnlyDictionary<string, string> settings)
        {
            if (settings.TryGetValue("dataSource", out var source) && IsKnownSource(source))
            {
                _dataSource = source;
            }

            ApplyTextBox(_fileTextBox, settings, "file");
            ApplyTextBox(_perRowTextBox, settings, "perRow");
            ApplyTextBox(_pageMarginTextBox, settings, "pageMargin");
            ApplyTextBox(_hSpacingTextBox, settings, "hSpacing");
            ApplyTextBox(_vSpacingTextBox, settings, "vSpacing");
            ApplyTextBox(_autoPageStartPageTextBox, settings, "autoPageStartPage");
            ApplyComboIndex(_imageFitCombo, settings, "imageFitIndex");
            ApplyCheckBox(_autoPageCheckBox, settings, "autoPage");
            ApplyCheckBox(_groupLayoutsCheckBox, settings, "groupLayouts");
            ApplyCheckBox(_skipFirstRowCheckBox, settings, "skipFirstRow");
            RefreshAutoPageStartState();
            _templateShapeIds.Clear();
            _templateSet = false;

            RefreshSourceTabs();
            RefreshSourceContent();
            RefreshTemplateInfo();
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["dataSource"] = _dataSource,
                ["file"] = _fileTextBox.Text,
                ["perRow"] = _perRowTextBox.Text,
                ["pageMargin"] = _pageMarginTextBox.Text,
                ["hSpacing"] = _hSpacingTextBox.Text,
                ["vSpacing"] = _vSpacingTextBox.Text,
                ["autoPageStartPage"] = _autoPageStartPageTextBox.Text,
                ["imageFitIndex"] = _imageFitCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["autoPage"] = (_autoPageCheckBox.IsChecked == true).ToString(),
                ["groupLayouts"] = (_groupLayoutsCheckBox.IsChecked == true).ToString(),
                ["skipFirstRow"] = (_skipFirstRowCheckBox.IsChecked == true).ToString(),
                ["templateSet"] = _templateSet.ToString()
            };
        }

        public void ResetSettings()
        {
            _dataSource = "excel";
            _fileTextBox.Text = string.Empty;
            _pasteTextBox.Text = string.Empty;
            _perRowTextBox.Text = "3";
            _pageMarginTextBox.Text = "0";
            _hSpacingTextBox.Text = "0";
            _vSpacingTextBox.Text = "0";
            _autoPageStartPageTextBox.Text = "2";
            _imageFitCombo.SelectedIndex = 0;
            _autoPageCheckBox.IsChecked = false;
            _groupLayoutsCheckBox.IsChecked = true;
            _skipFirstRowCheckBox.IsChecked = true;
            _templateShapeIds.Clear();
            _bindings.Clear();
            _templateSet = false;
            SeedData();
            RefreshSourceTabs();
            RefreshSourceContent();
            RefreshAutoPageStartState();
            RefreshTable();
            RefreshTemplateInfo();
            RefreshBindingList();
            RefreshPrimaryActionVisual();
            RequestRuntimeRefresh();
        }

        public JObject CreatePayload()
        {
            return new JObject
            {
                ["dataSource"] = _dataSource,
                ["perRow"] = ReadInt(_perRowTextBox.Text, 3),
                ["pageMargin"] = ReadDouble(_pageMarginTextBox.Text, 2),
                ["horizontalSpacing"] = ReadDouble(_hSpacingTextBox.Text, 3),
                ["verticalSpacing"] = ReadDouble(_vSpacingTextBox.Text, 2),
                ["imageFit"] = GetImageFitValue(),
                ["autoPage"] = _autoPageCheckBox.IsChecked == true,
                ["autoPageStartPage"] = ReadInt(_autoPageStartPageTextBox.Text, 2),
                ["groupLayouts"] = _groupLayoutsCheckBox.IsChecked == true,
                ["skipFirstRow"] = _skipFirstRowCheckBox.IsChecked == true,
                ["hasTemplate"] = _templateShapeIds.Count > 0,
                ["templateShapeIds"] = new JArray(_templateShapeIds),
                ["bindings"] = CreateBindingPayload(),
                ["rows"] = CreateRowsPayload()
            };
        }

        private void ApplyCompactSizing()
        {
            foreach (var textBox in new[] { _fileTextBox, _pasteTextBox, _perRowTextBox, _pageMarginTextBox, _hSpacingTextBox, _vSpacingTextBox, _autoPageStartPageTextBox })
            {
                textBox.Height = ControlHeight;
                textBox.FontSize = BodyFontSize;
            }

            foreach (var textBox in new[] { _perRowTextBox, _pageMarginTextBox, _hSpacingTextBox, _vSpacingTextBox, _autoPageStartPageTextBox })
            {
                textBox.Width = 40;
                textBox.Height = SmallControlHeight;
                textBox.Padding = new Thickness(5, 0, 5, 0);
                textBox.TextAlignment = TextAlignment.Center;
            }

            _imageFitCombo.Height = SmallControlHeight;
            _imageFitCombo.Width = 92;
            _imageFitCombo.FontSize = BodyFontSize;
        }

        private void HookRuntimeRefresh()
        {
            foreach (var textBox in new[] { _perRowTextBox, _pageMarginTextBox, _hSpacingTextBox, _vSpacingTextBox, _autoPageStartPageTextBox })
            {
                textBox.TextChanged += (sender, args) => RequestRuntimeRefresh();
            }

            _imageFitCombo.SelectionChanged += (sender, args) => RequestRuntimeRefresh();
            _autoPageCheckBox.Checked += (sender, args) =>
            {
                RefreshAutoPageStartState();
                RequestRuntimeRefresh();
            };
            _autoPageCheckBox.Unchecked += (sender, args) =>
            {
                RefreshAutoPageStartState();
                RequestRuntimeRefresh();
            };
            _groupLayoutsCheckBox.Checked += (sender, args) => RequestRuntimeRefresh();
            _groupLayoutsCheckBox.Unchecked += (sender, args) => RequestRuntimeRefresh();
            _skipFirstRowCheckBox.Checked += (sender, args) => RequestRuntimeRefresh();
            _skipFirstRowCheckBox.Unchecked += (sender, args) => RequestRuntimeRefresh();
        }

        private void RequestRuntimeRefresh()
        {
            RuntimeStateRefreshRequested?.Invoke(this, EventArgs.Empty);
        }

        private void RefreshAutoPageStartState()
        {
            _autoPageStartPageTextBox.IsEnabled = _autoPageCheckBox.IsChecked == true;
        }

        private Grid CreateActionRow()
        {
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _executeButton.HorizontalAlignment = HorizontalAlignment.Center;
            grid.Children.Add(_executeButton);
            return grid;
        }

        private Button CreatePrimaryActionButton(string text)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinHeight = 0,
                MinWidth = 0,
                Margin = new Thickness(0),
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal,
                Foreground = AccentButtonTextBrush,
                Width = 220,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            button.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            button.Click += (sender, args) => RequestExecute();
            RegisterPrimaryButton(button);
            button.IsEnabled = true;
            return button;
        }

        private void RefreshPrimaryActionVisual()
        {
            _executeButton.Content = _isExecuting ? "排版任务中..." : "批量排版";
            _executeButton.Width = 220;
            _executeButton.Height = 40;
            _executeButton.Padding = new Thickness(8, 0, 8, 0);
            _executeButton.FontSize = 14;
            _executeButton.Foreground = AccentButtonTextBrush;
            _executeButton.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            _executeButton.Resources["MoyuRadiusMd"] = new CornerRadius(4);
            _executeButton.IsEnabled = !_isExecuting;
        }

        private void ShowProgress(int arranged, int rows, int? percent)
        {
            _progressReporter?.Invoke(arranged, rows, percent);
        }

        private UIElement CreateDataSourceCard()
        {
            var stack = new StackPanel();
            var head = CreateCardHead("数据源");
            _sourceSwitch = new MoyuSourceSwitch(
                new[]
                {
                    new MoyuSourceSwitchItem("excel", "表格", "Table"),
                    new MoyuSourceSwitchItem("paste", "粘贴", "Clipboard")
                },
                _dataSource,
                key =>
                {
                    _dataSource = key;
                    RefreshSourceContent();
                    RequestRuntimeRefresh();
                });
            Grid.SetColumn(_sourceSwitch.View, 1);
            head.Children.Add(_sourceSwitch.View);
            stack.Children.Add(head);
            stack.Children.Add(_sourceContentHost);
            return stack;
        }

        private void RefreshSourceTabs()
        {
            _sourceSwitch?.Refresh(_dataSource);
        }

        private void RefreshSourceContent()
        {
            _sourceContentHost.Children.Clear();
            if (_dataSource == "manual")
            {
                _dataSource = "paste";
                RefreshSourceTabs();
            }

            if (_dataSource == "paste")
            {
                _sourceContentHost.Children.Add(CreateSourceRow("粘贴数据", _pasteTextBox, CreateSmallButton("粘贴", PasteClipboardData), CreateSourcePrimaryButton("添加", AddTypedPasteRow)));
                return;
            }

                _sourceContentHost.Children.Add(CreateSourceRow("表格文件", _fileTextBox, CreateSmallButton("浏览", BrowseFile), CreateSourcePrimaryButton("读取", LoadDataFile)));
        }

        private UIElement CreateSourceRow(string label, UIElement editor, params UIElement[] buttons)
        {
            DetachFromParent(editor);
            foreach (var button in buttons)
            {
                DetachFromParent(button);
            }

            var grid = new Grid { Margin = new Thickness(0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SourceLabelWidth) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            for (var index = 0; index < buttons.Length; index++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            var labelBlock = CreateInlineLabel(label);
            Grid.SetColumn(labelBlock, 0);
            grid.Children.Add(labelBlock);

            Grid.SetColumn(editor, 2);
            grid.Children.Add(editor);

            for (var index = 0; index < buttons.Length; index++)
            {
                Grid.SetColumn(buttons[index], 4 + index * 2);
                grid.Children.Add(buttons[index]);
            }

            return grid;
        }

        private static void DetachFromParent(UIElement element)
        {
            var frameworkElement = element as FrameworkElement;
            var parent = frameworkElement?.Parent;
            if (parent is Panel panel)
            {
                panel.Children.Remove(element);
                return;
            }

            if (parent is ContentControl contentControl && ReferenceEquals(contentControl.Content, element))
            {
                contentControl.Content = null;
                return;
            }

            if (parent is Decorator decorator && ReferenceEquals(decorator.Child, element))
            {
                decorator.Child = null;
            }
        }

        private UIElement CreateDataPreviewCard()
        {
            var stack = new StackPanel();
            var head = CreateCardHead("数据预览");
            var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            actions.Children.Add(CreateSmallButton("全选", SelectAllRows));
            actions.Children.Add(CreateSmallButton("取消全选", ClearSelection));
            actions.Children.Add(CreateDangerButton("删除", DeleteSelectedRows));
            Grid.SetColumn(actions, 1);
            head.Children.Add(actions);
            stack.Children.Add(head);

            _tableHeaderScrollViewer.Content = _tableHeaderHost;
            _tableHeaderScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _tableHeaderScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            _tableHeaderScrollViewer.CanContentScroll = false;

            _tableBodyScrollViewer.Content = _tableHost;
            _tableBodyScrollViewer.MaxHeight = 120;
            _tableBodyScrollViewer.MinHeight = 100;
            _tableBodyScrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _tableBodyScrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            _tableBodyScrollViewer.CanContentScroll = false;
            _tableBodyScrollViewer.SetResourceReference(StyleProperty, "MoyuTableScrollViewer");
            _tableBodyScrollViewer.ScrollChanged += OnTableBodyScrollChanged;

            var tableStack = new StackPanel();
            tableStack.Children.Add(_tableHeaderScrollViewer);
            tableStack.Children.Add(_tableBodyScrollViewer);
            var tableShell = new Border
            {
                Margin = new Thickness(0, HeaderGap, 0, 4),
                Padding = new Thickness(0),
                Child = tableStack
            };
            tableShell.SetResourceReference(BackgroundProperty, "MoyuBgSurface");
            tableShell.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            tableShell.BorderThickness = new Thickness(1);
            tableShell.CornerRadius = new CornerRadius(8);
            stack.Children.Add(tableShell);

            var foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.Children.Add(_summaryText);
            Grid.SetColumn(_skipFirstRowCheckBox, 1);
            foot.Children.Add(_skipFirstRowCheckBox);
            stack.Children.Add(foot);
            return stack;
        }

        private void OnTableBodyScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (Math.Abs(e.HorizontalChange) > 0.01)
            {
                _tableHeaderScrollViewer.ScrollToHorizontalOffset(e.HorizontalOffset);
            }
        }

        private void RecalculateTableColumnWidths()
        {
            _tableColumnWidths.Clear();
            foreach (var header in _headers)
            {
                var width = EstimateTableTextWidth(header) + 54;
                foreach (var row in _rows)
                {
                    if (row.TryGetValue(header, out var value))
                    {
                        width = Math.Max(width, EstimateTableTextWidth(value) + 18);
                    }
                }

                _tableColumnWidths.Add(Math.Min(TableMaxColumnWidth, Math.Max(TableMinColumnWidth, width)));
            }
        }

        private static double EstimateTableTextWidth(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return 0;
            }

            var width = 0.0;
            var value = text!;
            foreach (var ch in value)
            {
                width += ch > 127 ? 12 : 7;
            }

            return width;
        }

        private UIElement CreateTemplateCard()
        {
            var stack = new StackPanel();
            var head = CreateCardHead("模板与绑定");
            var templateButton = CreatePrimarySmallButton("设为模板");
            templateButton.Click += (sender, args) => _ = CaptureTemplateSelectionAsync();
            Grid.SetColumn(templateButton, 1);
            head.Children.Add(templateButton);
            stack.Children.Add(head);
            stack.Children.Add(_templateInfoText);

            var divider = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 4) };
            divider.SetResourceReference(BackgroundProperty, "MoyuBorderDefault");
            stack.Children.Add(divider);
            stack.Children.Add(_bindingListHost);
            return stack;
        }

        private UIElement CreateLayoutParamsCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(CreateTitleContent("排版参数"));

            var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            for (var index = 0; index < 4; index++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (index < 3)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                }
            }

            AddTinyNumber(grid, 0, "每行排", _perRowTextBox, "个", "每行排多少个");
            AddTinyNumber(grid, 2, "页边距", _pageMarginTextBox, "mm", "版面到页面之间的间距");
            AddTinyNumber(grid, 4, "水平间距", _hSpacingTextBox, "mm", "每个版面到每个版面之间的水平间距");
            AddTinyNumber(grid, 6, "垂直间距", _vSpacingTextBox, "mm", "每个版面到每个版面之间的垂直间距");
            stack.Children.Add(grid);

            var divider = new Border { Height = 1, Margin = new Thickness(0, 0, 0, 4) };
            divider.SetResourceReference(BackgroundProperty, "MoyuBorderDefault");
            stack.Children.Add(divider);

            var options = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            options.Children.Add(CreateImageFitOption());
            options.Children.Add(CreateGroupLayoutsOption());
            options.Children.Add(CreateAutoPageOption());
            stack.Children.Add(options);
            return stack;
        }

        private static Grid CreateFourColumnGrid()
        {
            var grid = new Grid();
            for (var index = 0; index < 4; index++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (index < 3)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                }
            }

            return grid;
        }

        private UIElement CreateImageFitOption()
        {
            var group = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 24, 0)
            };

            group.Children.Add(CreateInlineLabel("图片适配"));
            _imageFitCombo.Margin = new Thickness(4, 0, 0, 0);
            group.Children.Add(_imageFitCombo);
            return group;
        }

        private UIElement CreateGroupLayoutsOption()
        {
            var group = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 24, 0)
            };

            _groupLayoutsCheckBox.Content = null;
            _groupLayoutsCheckBox.Margin = new Thickness(0, 0, 4, 0);
            group.Children.Add(_groupLayoutsCheckBox);
            group.Children.Add(CreateInlineLabel("群组"));
            return group;
        }

        private UIElement CreateAutoPageOption()
        {
            var group = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };

            group.Children.Add(_autoPageCheckBox);
            var fromLabel = CreateInlineLabel("从");
            ((FrameworkElement)fromLabel).Margin = new Thickness(8, 0, 0, 0);
            group.Children.Add(fromLabel);
            _autoPageStartPageTextBox.Margin = new Thickness(4, 0, 4, 0);
            group.Children.Add(_autoPageStartPageTextBox);
            group.Children.Add(CreateInlineLabel("页"));
            return group;
        }

        private void RefreshTable()
        {
            RecalculateTableColumnWidths();
            _tableHost.Children.Clear();
            _tableHeaderHost.Content = CreateTableRow(isHeader: true, -1);
            for (var index = 0; index < _rows.Count; index++)
            {
                _tableHost.Children.Add(CreateTableRow(isHeader: false, index));
            }

            _summaryText.Text = "共 " + _rows.Count.ToString(CultureInfo.InvariantCulture) + " 行 · 已选 " + _selectedRows.Count.ToString(CultureInfo.InvariantCulture) + " 行";
        }

        private UIElement CreateTableRow(bool isHeader, int rowIndex)
        {
            var isSelected = !isHeader && _selectedRows.Contains(rowIndex);
            var grid = new Grid { MinHeight = TableRowHeight };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TableSelectorColumnWidth) });
            for (var index = 0; index < _headers.Count; index++)
            {
                var width = index < _tableColumnWidths.Count ? _tableColumnWidths[index] : TableMinColumnWidth;
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
            }

            grid.SetResourceReference(BackgroundProperty, isHeader ? "MoyuBgInset" : isSelected ? "MoyuBgActive" : "MoyuBgSurface");
            var selector = isHeader
                ? CreateRowCheck(_rows.Count > 0 && _selectedRows.Count == _rows.Count, ToggleAllRows)
                : CreateRowCheck(_selectedRows.Contains(rowIndex), () => ToggleRow(rowIndex));
            Grid.SetColumn(selector, 0);
            grid.Children.Add(selector);

            for (var index = 0; index < _headers.Count; index++)
            {
                var header = _headers[index];
                UIElement content = isHeader ? CreateHeaderCell(header) : CreateCell(_rows[rowIndex].TryGetValue(header, out var value) ? value : string.Empty);
                Grid.SetColumn(content, index + 1);
                grid.Children.Add(content);
            }

            if (!isHeader)
            {
                grid.MouseLeftButtonDown += (sender, args) => ToggleRow(rowIndex);
            }

            var border = new Border
            {
                Child = grid,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            border.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            return border;
        }

        private UIElement CreateHeaderCell(string header)
        {
            var displayText = GetHeaderDisplayText(header);
            if (string.IsNullOrEmpty(displayText))
            {
                return new Border { HorizontalAlignment = HorizontalAlignment.Stretch };
            }

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 0)
            };
            stack.Children.Add(CreateCellText(displayText));
            var bindButton = CreateBindButton(header);
            stack.Children.Add(bindButton);
            return new Border
            {
                Child = stack,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
        }

        private string GetHeaderDisplayText(string header)
        {
            return _rows.Count == 0 && _headerRow.Count > 0 ? string.Empty : header;
        }

        private Button CreateBindButton(string header)
        {
            var button = new Button
            {
                Height = 16,
                MinHeight = 0,
                MinWidth = 28,
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = MicroFontSize,
                FontWeight = FontWeights.Normal,
                Focusable = false
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            ApplyBindButtonContent(button, header);
            button.Click += (sender, args) => OpenBindingMenu(button, header);
            return button;
        }

        private void ApplyBindButtonContent(Button button, string header)
        {
            if (!_bindings.TryGetValue(header, out var binding))
            {
                button.Content = "绑定";
                return;
            }

            button.Content = CreateBindTypeMark(binding.TargetType, compact: true);
        }

        private void OpenBindingMenu(Button target, string header)
        {
            var popup = new Popup
            {
                Placement = PlacementMode.Bottom,
                PlacementTarget = target,
                VerticalOffset = 4,
                Width = 120,
                StaysOpen = false,
                AllowsTransparency = true,
                PopupAnimation = PopupAnimation.None
            };

            var stack = new StackPanel();
            var hint = new Border
            {
                Padding = new Thickness(6, 4, 6, 2),
                Margin = new Thickness(0, 0, 0, 2),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = new TextBlock
                {
                    Text = "绑定为",
                    FontSize = MetaFontSize,
                    FontWeight = FontWeights.Normal
                }
            };
            hint.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            ((TextBlock)hint.Child).SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            stack.Children.Add(hint);
            stack.Children.Add(CreateBindingPopupItem("text", "文本", () =>
            {
                _ = BindSelectionFromHeaderAsync(header, "text");
                popup.IsOpen = false;
            }));
            stack.Children.Add(CreateBindingPopupItem("image", "图片", () =>
            {
                _ = BindSelectionFromHeaderAsync(header, "image");
                popup.IsOpen = false;
            }));

            var shell = new Border
            {
                Width = 120,
                Padding = new Thickness(4),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Child = stack,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 6,
                    Opacity = 0.28,
                    Color = Color.FromRgb(0, 0, 0)
                }
            };
            shell.SetResourceReference(BackgroundProperty, "MoyuBgElevated");
            shell.SetResourceReference(BorderBrushProperty, "MoyuBorderStrong");
            popup.Child = shell;
            popup.IsOpen = true;
        }

        private UIElement CreateBindingPopupItem(string type, string text, Action action)
        {
            var item = new Border
            {
                Height = 30,
                Padding = new Thickness(8, 0, 8, 0),
                CornerRadius = new CornerRadius(4),
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Arrow
            };

            var grid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var badge = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(4),
                Child = CreateBindTypeIcon(type, 12)
            };
            badge.SetResourceReference(BackgroundProperty, "MoyuBgHover");
            grid.Children.Add(badge);

            var label = new TextBlock
            {
                Text = text,
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            Grid.SetColumn(label, 2);
            grid.Children.Add(label);
            item.Child = grid;

            item.MouseEnter += (sender, args) =>
            {
                item.SetResourceReference(BackgroundProperty, "MoyuBgHover");
                label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            };
            item.MouseLeave += (sender, args) =>
            {
                item.Background = Brushes.Transparent;
                label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            };
            item.MouseLeftButtonDown += (sender, args) =>
            {
                args.Handled = true;
                action();
            };
            return item;
        }

        private async Task BindSelectionFromHeaderAsync(string header, string type)
        {
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.BatchLayoutBindSelection,
                    new JObject
                    {
                        ["field"] = header,
                        ["targetType"] = type
                    },
                    CancellationToken.None);
                if (!response.Success)
                {
                    NativePromptDialog.Show(
                        this,
                        "批量排版",
                        FormatBindFailurePrompt(response),
                        NativePromptKind.Info);
                    return;
                }

                var shapeIds = ReadIntArray(response.Payload["shapeIds"]);
                if (shapeIds.Count == 0)
                {
                    NativePromptDialog.Show(this, "批量排版", "请选择对象。", NativePromptKind.Info);
                    return;
                }

                SetBinding(header, type, shapeIds);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                NativePromptDialog.Show(
                    this,
                    "批量排版",
                    "绑定失败。",
                    NativePromptKind.Warning);
            }
        }

        private static string FormatBindFailurePrompt(ResponseDto response)
        {
            var message = response.Message ?? string.Empty;
            if (string.Equals(response.ErrorCode, ErrorCodes.EmptySelection, StringComparison.Ordinal)
                || ContainsOrdinal(message, "选中")
                || ContainsOrdinal(message, "选区")
                || ContainsOrdinal(message, "文本对象")
                || ContainsOrdinal(message, "图片占位对象"))
            {
                return "请选择对象。";
            }

            if (ContainsOrdinal(message, "单个"))
            {
                return "请选择单个对象。";
            }

            if (ContainsOrdinal(message, "不支持"))
            {
                return "不支持该对象。";
            }

            return "绑定失败。";
        }

        private static bool ContainsOrdinal(string value, string fragment)
        {
            return value.IndexOf(fragment, StringComparison.Ordinal) >= 0;
        }

        private void SetBinding(string header, string type, IReadOnlyList<int> shapeIds)
        {
            RemoveBindingsUsingShapeIds(header, shapeIds);
            _bindings[header] = new LayoutBindingState(header, type, shapeIds);
            EnsureRowsSelectedForGeneration();
            RefreshTable();
            RefreshBindingList();
            RequestStatus("绑定完成。", NativeToolStatusKind.Success);
            RequestRuntimeRefresh();
        }

        private void RemoveBindingsUsingShapeIds(string keepField, IReadOnlyList<int> shapeIds)
        {
            if (shapeIds.Count == 0 || _bindings.Count == 0)
            {
                return;
            }

            var shapeIdSet = new HashSet<int>(shapeIds);
            foreach (var binding in _bindings.Values.ToList())
            {
                if (!string.Equals(binding.Field, keepField, StringComparison.Ordinal)
                    && binding.ShapeIds.Any(shapeIdSet.Contains))
                {
                    _bindings.Remove(binding.Field);
                }
            }
        }

        private static IReadOnlyList<int> ReadIntArray(JToken? token)
        {
            var result = new List<int>();
            if (token is not JArray array)
            {
                return result;
            }

            foreach (var item in array)
            {
                var value = item.Value<int?>();
                if (value != null && value.Value > 0)
                {
                    result.Add(value.Value);
                }
            }

            return result;
        }

        private void RefreshBindingList()
        {
            _bindingListHost.Children.Clear();
            if (_bindings.Count == 0)
            {
                _bindingListHost.Children.Add(CreateMutedText("暂无绑定，请先在 CDR 选中对象，再点击表头绑定。"));
                return;
            }

            foreach (var binding in _bindings.ToList())
            {
                _bindingListHost.Children.Add(CreateBindingChip(binding.Value));
            }
        }

        private UIElement CreateBindingChip(LayoutBindingState binding)
        {
            var chip = new Border
            {
                Margin = new Thickness(0, 0, 6, 0),
                Height = 24,
                Padding = new Thickness(7, 0, 7, 0),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Cursor = System.Windows.Input.Cursors.Arrow,
                VerticalAlignment = VerticalAlignment.Center
            };
            chip.SetResourceReference(BackgroundProperty, "MoyuBgSurface");
            chip.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(CreateChipText(binding.Field + " → "));
            stack.Children.Add(CreateBindTypeMark(binding.TargetType, compact: false));
            stack.Children.Add(CreateChipText(" ×"));
            chip.Child = stack;
            chip.MouseEnter += (sender, args) => chip.SetResourceReference(BackgroundProperty, "MoyuBgHover");
            chip.MouseLeave += (sender, args) => chip.SetResourceReference(BackgroundProperty, "MoyuBgSurface");
            chip.MouseLeftButtonDown += (sender, args) =>
            {
                args.Handled = true;
                _bindings.Remove(binding.Field);
                EnsureRowsSelectedForGeneration();
                RefreshTable();
                RefreshBindingList();
                RequestRuntimeRefresh();
            };
            return chip;
        }

        private async Task CaptureTemplateSelectionAsync()
        {
            _templateInfoText.Text = "正在捕获模板选区...";
            _templateInfoText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");

            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.BatchLayoutCaptureTemplate,
                    new JObject(),
                    CancellationToken.None);
                if (!response.Success)
                {
                    _templateShapeIds.Clear();
                    _templateSet = false;
                    _templateInfoText.Text = string.IsNullOrWhiteSpace(response.Message) ? "模板捕获失败。" : response.Message;
                    _templateInfoText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuAccentDanger");
                    RefreshPrimaryActionVisual();
                    RequestRuntimeRefresh();
                    return;
                }

                _templateShapeIds.Clear();
                if (response.Payload["templateShapeIds"] is JArray ids)
                {
                    foreach (var id in ids)
                    {
                        var value = id.Value<int?>();
                        if (value != null && value.Value > 0)
                        {
                            _templateShapeIds.Add(value.Value);
                        }
                    }
                }

                _templateSet = _templateShapeIds.Count > 0;
                RemoveBindingsOutsideTemplate();
                EnsureRowsSelectedForGeneration();
                RefreshTemplateInfo();
                RefreshTable();
                RefreshBindingList();
                RefreshPrimaryActionVisual();
                if (_templateSet)
                {
                    RequestStatus("模板已设置。", NativeToolStatusKind.Success);
                }

                RequestRuntimeRefresh();
            }
            catch (Exception ex)
            {
                _templateShapeIds.Clear();
                _templateSet = false;
                _templateInfoText.Text = "模板捕获失败：" + ex.Message;
                _templateInfoText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuAccentDanger");
                RefreshPrimaryActionVisual();
                RequestRuntimeRefresh();
            }
        }

        private void RefreshTemplateInfo()
        {
            _templateSet = _templateShapeIds.Count > 0;
            _templateInfoText.Text = _templateSet
                ? "已设为模板 · " + _templateShapeIds.Count.ToString(CultureInfo.InvariantCulture) + " 个对象"
                : "未设置模板 · 请在 CDR 中框选母版对象后点击设为模板。";
            _templateInfoText.SetResourceReference(TextBlock.ForegroundProperty, _templateSet ? "MoyuAccentPrimary" : "MoyuTextSecondary");
        }

        private void BrowseFile()
        {
            var dialog = new OpenFileDialog
            {
                Filter = "表格文件|*.xlsx;*.xls|文本数据|*.csv;*.tsv;*.txt|所有文件|*.*",
                Title = "选择表格文件"
            };
            if (dialog.ShowDialog() == true)
            {
                _fileTextBox.Text = dialog.FileName;
                _fileTextBox.ToolTip = dialog.FileName;
                LoadDataFile();
            }
        }

        private void LoadDataFile()
        {
            var path = _fileTextBox.Text;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                RequestStatus("导入失败 · 文件路径无效", NativeToolStatusKind.Error);
                return;
            }

            var extension = System.IO.Path.GetExtension(path);
            try
            {
                IReadOnlyList<Dictionary<string, string>> rows;
                if (IsExcelFile(extension))
                {
                    rows = ParseExcelRows(path, updateHeadersFromFirstRow: true);
                }
                else
                {
                    var text = ReadTextFileWithEncodingDetection(path);
                    rows = ParseDelimitedRows(text, updateHeadersFromFirstRow: true);
                }

                if (rows.Count == 0)
                {
                    NativePromptDialog.Show(this, "批量排版", "未读取到可用数据，请确认文件内容不为空。", NativePromptKind.Info);
                    return;
                }

                ReplaceRows(rows);
                RequestStatus("导入成功 · 共导入 " + rows.Count.ToString(CultureInfo.InvariantCulture) + " 行", NativeToolStatusKind.Success);
            }
            catch (Exception ex)
            {
                NativePromptDialog.Show(this, "批量排版", "读取表格失败：" + ex.Message, NativePromptKind.Warning);
            }
        }

        private void RequestStatus(string message, NativeToolStatusKind kind)
        {
            StatusRequested?.Invoke(message, kind);
        }

        private void ImportPastedText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            if (HasMultipleDelimitedLines(text))
            {
                ReplaceRows(ParseDelimitedRows(text, updateHeadersFromFirstRow: true));
                return;
            }

            AppendSinglePasteRow(text, clearInput: false);
        }

        private void PasteClipboardData()
        {
            if (Clipboard.ContainsText())
            {
                ImportPastedText(Clipboard.GetText());
            }
        }

        private void AddTypedPasteRow()
        {
            AppendSinglePasteRow(_pasteTextBox.Text, clearInput: true);
        }

        private void AppendSinglePasteRow(string text, bool clearInput)
        {
            var values = SplitDelimitedLine(text ?? string.Empty);
            if (values.All(string.IsNullOrWhiteSpace))
            {
                return;
            }

            _rows.Add(CreateRow(values));
            _selectedRows.Add(_rows.Count - 1);
            if (clearInput)
            {
                _pasteTextBox.Clear();
            }

            RefreshTable();
            RequestRuntimeRefresh();
        }

        private static bool HasMultipleDelimitedLines(string text)
        {
            return text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).Length > 1;
        }

        private IReadOnlyList<Dictionary<string, string>> ParseDelimitedRows(string text, bool updateHeadersFromFirstRow)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return new List<Dictionary<string, string>>();
            }

            var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            return CreateRowsFromValues(lines.Select(SplitDelimitedLine), updateHeadersFromFirstRow);
        }

        private static string ReadTextFileWithEncodingDetection(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            }

            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
            }

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return GetChineseTextFallbackEncoding().GetString(bytes);
            }
        }

        private static Encoding GetChineseTextFallbackEncoding()
        {
            try
            {
                return Encoding.GetEncoding("GB18030");
            }
            catch (ArgumentException)
            {
                return Encoding.Default;
            }
        }

        private IReadOnlyList<Dictionary<string, string>> ParseExcelRows(string path, bool updateHeadersFromFirstRow)
        {
            var valueRows = new List<string[]>();
            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = ExcelReaderFactory.CreateReader(stream))
            {
                while (reader.Read())
                {
                    var values = new string[reader.FieldCount];
                    var hasValue = false;
                    for (var index = 0; index < reader.FieldCount; index++)
                    {
                        values[index] = FormatExcelCellValue(reader.GetValue(index));
                        if (!string.IsNullOrWhiteSpace(values[index]))
                        {
                            hasValue = true;
                        }
                    }

                    if (hasValue)
                    {
                        valueRows.Add(TrimTrailingEmptyValues(values));
                    }
                }
            }

            return CreateRowsFromValues(valueRows, updateHeadersFromFirstRow);
        }

        private IReadOnlyList<Dictionary<string, string>> CreateRowsFromValues(IEnumerable<string[]> valueRows, bool updateHeadersFromFirstRow)
        {
            var rows = valueRows.ToList();
            var parsed = new List<Dictionary<string, string>>();
            var startIndex = 0;
            if (updateHeadersFromFirstRow && rows.Count > 0)
            {
                var importedHeaders = rows[0].Select((value, index) =>
                    string.IsNullOrWhiteSpace(value) ? "列" + (index + 1).ToString(CultureInfo.InvariantCulture) : value.Trim()).ToList();
                if (importedHeaders.Count > 0)
                {
                    _headers.Clear();
                    _headers.AddRange(importedHeaders);
                    CaptureHeaderRow(importedHeaders);
                    RemoveOrphanBindings();
                    startIndex = 1;
                }
            }

            for (var rowIndex = startIndex; rowIndex < rows.Count; rowIndex++)
            {
                parsed.Add(CreateRow(rows[rowIndex]));
            }

            return parsed;
        }

        private static bool IsExcelFile(string extension)
        {
            return string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".xls", StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatExcelCellValue(object? value)
        {
            if (value == null)
            {
                return string.Empty;
            }

            if (value is DateTime date)
            {
                return date.TimeOfDay == TimeSpan.Zero
                    ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            }

            if (value is IFormattable formattable)
            {
                return formattable.ToString(null, CultureInfo.CurrentCulture) ?? string.Empty;
            }

            return value.ToString() ?? string.Empty;
        }

        private static string[] TrimTrailingEmptyValues(string[] values)
        {
            var lastIndex = values.Length - 1;
            while (lastIndex >= 0 && string.IsNullOrWhiteSpace(values[lastIndex]))
            {
                lastIndex--;
            }

            if (lastIndex < 0)
            {
                return Array.Empty<string>();
            }

            var trimmed = new string[lastIndex + 1];
            Array.Copy(values, trimmed, trimmed.Length);
            return trimmed;
        }

        private static string[] SplitDelimitedLine(string line)
        {
            var delimiter = line.Contains('\t') ? '\t' : ',';
            var values = new List<string>();
            var current = new System.Text.StringBuilder();
            var inQuotes = false;
            for (var index = 0; index < line.Length; index++)
            {
                var ch = line[index];
                if (ch == '"')
                {
                    if (inQuotes && index + 1 < line.Length && line[index + 1] == '"')
                    {
                        current.Append('"');
                        index++;
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }

                    continue;
                }

                if (ch == delimiter && !inQuotes)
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

        private void ReplaceRows(IReadOnlyList<Dictionary<string, string>> rows)
        {
            if (rows.Count == 0)
            {
                return;
            }

            _rows.Clear();
            _rows.AddRange(rows);
            _selectedRows.Clear();
            for (var index = 0; index < _rows.Count; index++)
            {
                _selectedRows.Add(index);
            }

            RefreshTable();
            RefreshBindingList();
            RequestRuntimeRefresh();
        }

        private void SelectAllRows()
        {
            _selectedRows.Clear();
            for (var index = 0; index < _rows.Count; index++)
            {
                _selectedRows.Add(index);
            }

            RefreshTable();
            RequestRuntimeRefresh();
        }

        private void ClearSelection()
        {
            _selectedRows.Clear();
            RefreshTable();
            RequestRuntimeRefresh();
        }

        private void DeleteSelectedRows()
        {
            if (_selectedRows.Count == 0)
            {
                return;
            }

            var remaining = _rows.Where((_, index) => !_selectedRows.Contains(index)).ToList();
            _rows.Clear();
            _rows.AddRange(remaining);
            _selectedRows.Clear();
            RefreshTable();
            RequestRuntimeRefresh();
        }

        private void ClearRows()
        {
            _rows.Clear();
            _bindings.Clear();
            _selectedRows.Clear();
            RefreshTable();
            RefreshBindingList();
            RequestRuntimeRefresh();
        }

        private void ToggleAllRows()
        {
            if (_rows.Count > 0 && _selectedRows.Count == _rows.Count)
            {
                _selectedRows.Clear();
            }
            else
            {
                SelectAllRows();
                return;
            }

            RefreshTable();
            RequestRuntimeRefresh();
        }

        private void ToggleRow(int index)
        {
            if (!_selectedRows.Add(index))
            {
                _selectedRows.Remove(index);
            }

            RefreshTable();
            RequestRuntimeRefresh();
        }

        private void EnsureRowsSelectedForGeneration()
        {
            if (_rows.Count == 0 || _selectedRows.Count > 0)
            {
                return;
            }

            for (var index = 0; index < _rows.Count; index++)
            {
                _selectedRows.Add(index);
            }
        }

        private void SeedData()
        {
            ResetDefaultHeaders();
            _rows.Clear();
            _selectedRows.Clear();
        }

        private void ResetDefaultHeaders()
        {
            _headers.Clear();
            _headers.AddRange(new[] { "列1", "列2", "列3", "列4", "列5" });
            CaptureHeaderRow(_headers);
            RemoveOrphanBindings();
        }

        private void CaptureHeaderRow(IEnumerable<string> values)
        {
            _headerRow.Clear();
            var list = values.ToList();
            for (var index = 0; index < _headers.Count; index++)
            {
                _headerRow[_headers[index]] = index < list.Count ? list[index] : _headers[index];
            }
        }

        private void RemoveOrphanBindings()
        {
            foreach (var key in _bindings.Keys.ToList())
            {
                if (!_headers.Contains(key))
                {
                    _bindings.Remove(key);
                }
            }
        }

        private void RemoveBindingsOutsideTemplate()
        {
            if (_templateShapeIds.Count == 0 || _bindings.Count == 0)
            {
                return;
            }

            var templateIds = new HashSet<int>(_templateShapeIds);
            foreach (var binding in _bindings.Values.ToList())
            {
                if (binding.ShapeIds.Count == 0
                    || (!string.Equals(binding.TargetType, "image", StringComparison.OrdinalIgnoreCase)
                        && binding.ShapeIds.Any(id => !templateIds.Contains(id))))
                {
                    _bindings.Remove(binding.Field);
                }
            }
        }

        private Dictionary<string, string> CreateRow(params string[] values)
        {
            var row = new Dictionary<string, string>();
            for (var index = 0; index < _headers.Count; index++)
            {
                row[_headers[index]] = index < values.Length ? values[index].Trim() : string.Empty;
            }

            return row;
        }

        private JArray CreateRowsPayload()
        {
            var rows = new JArray();
            if (_skipFirstRowCheckBox.IsChecked != true && _rows.Count > 0)
            {
                rows.Add(CreatePayloadRow(_headerRow.Count > 0 ? _headerRow : _headers.ToDictionary(header => header, header => header)));
            }

            foreach (var rowIndex in _selectedRows.OrderBy(index => index))
            {
                if (rowIndex < 0 || rowIndex >= _rows.Count)
                {
                    continue;
                }

                rows.Add(CreatePayloadRow(_rows[rowIndex]));
            }

            return rows;
        }

        private int GetPayloadRowCount()
        {
            return _selectedRows.Count + (_skipFirstRowCheckBox.IsChecked == true || _rows.Count == 0 ? 0 : 1);
        }

        private JObject CreatePayloadRow(IReadOnlyDictionary<string, string> row)
        {
            var item = new JObject();
            foreach (var header in _headers)
            {
                item[header] = row.TryGetValue(header, out var value) ? value : string.Empty;
            }

            return item;
        }

        private JArray CreateBindingPayload()
        {
            var bindings = new JArray();
            foreach (var binding in _bindings)
            {
                bindings.Add(new JObject
                {
                    ["field"] = binding.Value.Field,
                    ["targetType"] = binding.Value.TargetType,
                    ["shapeIds"] = new JArray(binding.Value.ShapeIds)
                });
            }

            return bindings;
        }

        private static Grid CreateCardHead(string title)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, HeaderGap) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(CreateTitleContent(title));
            return grid;
        }

        private static TextBlock CreateTitleText(string text)
        {
            var block = new TextBlock { Text = text, Margin = new Thickness(0), FontSize = TitleFontSize, FontWeight = FontWeights.Normal };
            block.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return block;
        }

        private static UIElement CreateTitleContent(string text)
        {
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0)
            };
            content.Children.Add(CreateTitleIcon(text));
            content.Children.Add(CreateTitleText(text));
            return content;
        }

        private static UIElement CreateTitleIcon(string text)
        {
            return NativeIconPark.Create(GetTitleIconName(text), 14, "MoyuTextPrimary", new Thickness(0, 0, 4, 0));
        }

        private static string GetTitleIconName(string text)
        {
            switch (text)
            {
                case "数据预览":
                    return "Table";
                case "模板与绑定":
                    return "Group";
                case "排版参数":
                    return "SettingConfig";
                default:
                    return "Data";
            }
        }

        private static TextBlock CreateInlineLabel(string text)
        {
            var block = new TextBlock { Text = text, Margin = new Thickness(0), FontSize = BodyFontSize, FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            block.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            return block;
        }

        private static TextBlock CreateMutedText(string text)
        {
            var block = new TextBlock { Text = text, Margin = new Thickness(0), FontSize = BodyFontSize, FontWeight = FontWeights.Normal, LineHeight = 16, VerticalAlignment = VerticalAlignment.Center };
            block.SetResourceReference(StyleProperty, "MoyuDescriptionText");
            return block;
        }

        private static TextBlock CreateCellText(string text)
        {
            var block = new TextBlock { Text = text, FontSize = TableCellFontSize, FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            return block;
        }

        private static UIElement CreateCell(string text)
        {
            var border = new Border { Padding = new Thickness(4, 0, 4, 0), Child = CreateCellText(text) };
            return border;
        }

        private UIElement CreateRowCheck(bool isChecked, Action onClick)
        {
            var mark = NativeIconPark.Create("Check", 7, "MoyuTextOnAccent");
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Center;
            mark.Visibility = isChecked ? Visibility.Visible : Visibility.Collapsed;

            var box = new Border
            {
                Width = TableCheckSize,
                Height = TableCheckSize,
                Margin = new Thickness(4, 0, 4, 0),
                CornerRadius = new CornerRadius(3),
                BorderThickness = new Thickness(1),
                Child = mark,
                Cursor = System.Windows.Input.Cursors.Arrow,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            box.SetResourceReference(BackgroundProperty, isChecked ? "MoyuAccentPrimary" : "MoyuControlBg");
            box.SetResourceReference(BorderBrushProperty, isChecked ? "MoyuAccentPrimary" : "MoyuControlBorderStrong");
            box.MouseLeftButtonDown += (sender, args) =>
            {
                args.Handled = true;
                onClick();
            };
            return box;
        }

        private static Button CreateSmallButton(string text, Action action)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinHeight = 0,
                MinWidth = 0,
                Margin = new Thickness(4, 0, 0, 0),
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private static Button CreateDangerButton(string text, Action action)
        {
            var button = CreateSmallButton(text, action);
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.SetResourceReference(ForegroundProperty, "MoyuAccentDanger");
            return button;
        }

        private static Button CreateSourcePrimaryButton(string text, Action action)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinHeight = 0,
                MinWidth = 0,
                Margin = new Thickness(4, 0, 0, 0),
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal,
                Foreground = AccentButtonTextBrush
            };
            button.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private static Button CreatePrimarySmallButton(string text)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinHeight = 0,
                MinWidth = 0,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal
            };
            button.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            button.Foreground = AccentButtonTextBrush;
            return button;
        }

        private CheckBox CreateSmallCheckBox(string text, bool isChecked)
        {
            var checkBox = new CheckBox
            {
                Content = text,
                IsChecked = isChecked,
                Margin = new Thickness(0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal
            };
            checkBox.SetResourceReference(StyleProperty, "MoyuCheckBox");
            return checkBox;
        }

        private static Border CreateCard(UIElement content)
        {
            return CreateCard(content, new Thickness(CardPadding));
        }

        private static Border CreateCard(UIElement content, Thickness padding)
        {
            var card = new Border
            {
                Margin = new Thickness(0, 0, 0, CardGap),
                Padding = padding,
                Child = content
            };
            card.SetResourceReference(StyleProperty, "MoyuPanelCard");
            return card;
        }

        private void AddTinyNumber(Grid grid, int column, string label, TextBox input, string suffix, string description)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, ToolTip = description };
            row.Children.Add(CreateInlineLabel(label));
            input.ToolTip = description;
            input.Margin = new Thickness(4, 0, 4, 0);
            row.Children.Add(input);
            var suffixText = CreateMutedText(suffix);
            suffixText.FontSize = MetaFontSize;
            row.Children.Add(suffixText);
            Grid.SetColumn(row, column);
            grid.Children.Add(row);
        }

        private TextBlock CreateChipText(string text)
        {
            var block = new TextBlock { Text = text, FontSize = MetaFontSize, FontWeight = FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            return block;
        }

        private UIElement CreateBindTypeMark(string type, bool compact)
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var isImage = string.Equals(type, "image", StringComparison.OrdinalIgnoreCase);
            stack.Children.Add(CreateBindTypeIcon(type, compact ? 9 : 12));
            stack.Children.Add(new TextBlock
            {
                Text = isImage ? "图片" : "文本",
                Margin = new Thickness(compact ? 2 : 4, 0, 0, 0),
                FontSize = compact ? MicroFontSize : MetaFontSize,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = isImage ? ImageAccentBrush : ReadBrush("MoyuAccentPrimary")
            });
            return stack;
        }

        private UIElement CreateBindTypeIcon(string type, double size)
        {
            var isImage = string.Equals(type, "image", StringComparison.OrdinalIgnoreCase);
            var icon = NativeIconPark.Create(isImage ? "ImageFiles" : "Text", size, isImage ? "MoyuStatusBusyText" : "MoyuAccentPrimary");
            return icon;
        }

        private Brush ReadBrush(string key)
        {
            return TryFindResource(key) as Brush ?? Brushes.White;
        }

        private static bool IsKnownSource(string source)
        {
            return source == "excel" || source == "paste" || source == "manual";
        }

        private string GetImageFitValue()
        {
            switch (_imageFitCombo.SelectedIndex)
            {
                case 1:
                    return "fit";
                case 2:
                    return "stretch";
                case 3:
                    return "center";
                default:
                    return "fill";
            }
        }

        private static int ReadInt(string value, int fallback)
        {
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;
        }

        private static double ReadDouble(string value, double fallback)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;
        }

        private sealed class LayoutBindingState
        {
            public LayoutBindingState(string field, string targetType, IReadOnlyList<int> shapeIds)
            {
                Field = field;
                TargetType = targetType;
                ShapeIds = shapeIds.Where(id => id > 0).Distinct().ToList().AsReadOnly();
            }

            public string Field { get; }
            public string TargetType { get; }
            public IReadOnlyList<int> ShapeIds { get; }
        }
    }
}

