using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Host.NativePanels.Components;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class BatchReplaceFontPanel : NativeToolPanelBase, INativeToolStatusPanel
    {
        private const double PanelHeight = 492;
        private const double CompactControlSize = 28;
        private const double PickerWidth = 290;
        private const double PickerHeight = 350;
        private const double PickerVerticalGap = 6;
        private const double SourceBoxWidth = 116;
        private const double ArrowColumnWidth = 28;
        private const double MappingStyleRowGap = 8;
        private const double MappingFamilyBottomGap = 14;
        private const double MappingListOuterRightOffset = 12;
        private const double PickerFilterWidth = 112;

        private readonly ComboBox _rangeCombo;
        private readonly Button _refreshButton;
        private readonly ListBox _mappingListBox;
        private readonly Button _replaceButton;
        private readonly Popup _fontPickerPopup;
        private readonly TextBox _fontPickerSearchBox;
        private readonly Button _fontPickerClearButton;
        private readonly ComboBox _fontPickerFilterCombo;
        private readonly Button _plainFontPickerModeButton;
        private readonly Button _styledFontPickerModeButton;
        private readonly ListBox _fontPickerListBox;
        private readonly JsonPluginConfigStore _configStore = new JsonPluginConfigStore();
        private readonly PluginConfig _config;
        private readonly HashSet<string> _favoriteFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<AvailableFontItem> _availableFonts = new List<AvailableFontItem>();
        private readonly List<DocumentFontItem> _documentFonts = new List<DocumentFontItem>();
        private readonly Dictionary<string, string> _targetFontBySource = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private MappingRowView? _activePickerRow;
        private bool _useFontPreviewStyle = true;
        private bool _isRefreshing;

        public BatchReplaceFontPanel()
        {
            _config = _configStore.Load();
            LoadFavoriteFonts();
            _rangeCombo = CreateRangeCombo();
            _rangeCombo.SelectionChanged += (sender, args) => _ = ReadDocumentFontsAsync();
            _refreshButton = CreateRefreshButton();
            _mappingListBox = CreateMappingListBox();
            _replaceButton = CreatePrimaryActionButton();
            _fontPickerSearchBox = CreatePickerSearchBox();
            _fontPickerSearchBox.TextChanged += (sender, args) =>
            {
                RefreshPickerSearchState();
                RefreshFontPickerList();
            };
            _fontPickerClearButton = CreatePickerClearButton();
            _fontPickerFilterCombo = CreatePickerFilterCombo();
            _fontPickerFilterCombo.SelectionChanged += (sender, args) => RefreshFontPickerList();
            _plainFontPickerModeButton = CreatePickerListModeSegmentButton("仅显示字体名称", "TitleLevel", () => SetFontPickerListStyleMode(false));
            _styledFontPickerModeButton = CreatePickerListModeSegmentButton("显示字型样式", "TextStyleOne", () => SetFontPickerListStyleMode(true));
            _fontPickerListBox = CreateFontPickerListBox();
            _fontPickerPopup = CreateFontPickerPopup();

            Content = CreatePanelLayout();
            RefreshFontPickerListStyleModeButtons();
            RefreshMappingRows();
            _ = ReadAvailableFontsAsync();
            _ = ReadDocumentFontsAsync();
        }

        public event Action<string, NativeToolStatusKind>? StatusRequested;

        private UIElement CreatePanelLayout()
        {
            var root = new Grid
            {
                Height = PanelHeight,
                MinHeight = PanelHeight,
                MaxHeight = PanelHeight
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var range = CreateRangeSection();
            Grid.SetRow(range, 0);
            root.Children.Add(range);

            var header = CreateMappingHeader();
            header.Margin = new Thickness(0, 24, 0, 8);
            Grid.SetRow(header, 1);
            root.Children.Add(header);

            var listHost = new Grid
            {
                Margin = new Thickness(0, 0, -MappingListOuterRightOffset, 0)
            };
            listHost.Children.Add(_mappingListBox);
            Grid.SetRow(listHost, 2);
            root.Children.Add(listHost);

            _replaceButton.Margin = new Thickness(0, 14, 0, 0);
            Grid.SetRow(_replaceButton, 3);
            root.Children.Add(_replaceButton);
            return root;
        }

        private UIElement CreateRangeSection()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = CreateSectionTitle("替换范围");
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            Grid.SetRow(_refreshButton, 0);
            Grid.SetColumn(_refreshButton, 1);
            root.Children.Add(_refreshButton);

            _rangeCombo.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(_rangeCombo, 1);
            Grid.SetColumnSpan(_rangeCombo, 2);
            root.Children.Add(_rangeCombo);
            return root;
        }

        private FrameworkElement CreateMappingHeader()
        {
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SourceBoxWidth) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ArrowColumnWidth) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var source = CreateSectionTitle("源字体");
            Grid.SetColumn(source, 0);
            root.Children.Add(source);

            var target = CreateSectionTitle("替换为");
            Grid.SetColumn(target, 2);
            root.Children.Add(target);
            return root;
        }

        private ComboBox CreateRangeCombo()
        {
            var combo = CreateCombo("仅选中", "当前页面", "整个文档");
            combo.Height = CompactControlSize;
            combo.SelectedIndex = 1;
            combo.DropDownOpened += (sender, args) => ApplyComboPopupGap(combo);
            return combo;
        }

        private static void ApplyComboPopupGap(ComboBox combo)
        {
            combo.ApplyTemplate();
            if (combo.Template.FindName("PART_Popup", combo) is Popup popup)
            {
                popup.VerticalOffset = PickerVerticalGap;
            }
        }

        private Button CreateRefreshButton()
        {
            var button = new Button
            {
                Width = CompactControlSize,
                MinWidth = CompactControlSize,
                MaxWidth = CompactControlSize,
                Height = CompactControlSize,
                MinHeight = CompactControlSize,
                MaxHeight = CompactControlSize,
                Padding = new Thickness(0),
                Focusable = false,
                ToolTip = "刷新",
                Content = NativeIconPark.CreateBound("Refresh", 14)
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => _ = RefreshAllAsync();
            return button;
        }

        private Button CreatePrimaryActionButton()
        {
            var button = new Button
            {
                Content = "替换字体",
                Height = 34,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            button.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            button.Click += async (sender, args) => await ReplaceMappedFontsAsync().ConfigureAwait(true);
            return button;
        }

        private static ListBox CreateMappingListBox()
        {
            var list = new ListBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                SelectionMode = SelectionMode.Single,
                Focusable = false,
                ItemContainerStyle = CreateMappingListBoxItemStyle()
            };
            list.SetValue(VirtualizingStackPanel.IsVirtualizingProperty, true);
            list.SetValue(VirtualizingStackPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(list, true);
            ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.SetResourceReference(StyleProperty, "MoyuOverlayListBox");
            return list;
        }

        private static Style CreateMappingListBoxItemStyle()
        {
            var style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));

            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.PaddingProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(ListBoxItem)) { VisualTree = border }));
            return style;
        }

        private TextBox CreatePickerSearchBox()
        {
            var textBox = new TextBox
            {
                Height = CompactControlSize,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                FontSize = 12
            };
            textBox.SetResourceReference(TextBox.ForegroundProperty, "MoyuTextPrimary");
            textBox.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            MoyuRoundedCaret.SetIsEnabled(textBox, true);
            MoyuRoundedCaret.SetWidth(textBox, 2);
            return textBox;
        }

        private Button CreatePickerClearButton()
        {
            var button = new Button
            {
                Width = 22,
                Height = CompactControlSize,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Focusable = false,
                Visibility = Visibility.Collapsed,
                ToolTip = "清空",
                Content = NativeIconPark.CreateBound("Close", 11)
            };
            button.Style = CreateInlineDropDownIconButtonStyle();
            button.Click += (sender, args) =>
            {
                _fontPickerSearchBox.Clear();
                _fontPickerSearchBox.Focus();
            };
            return button;
        }

        private ComboBox CreatePickerFilterCombo()
        {
            var combo = CreateCombo("全部字体", "已使用", "收藏");
            combo.Width = PickerFilterWidth;
            combo.MinWidth = PickerFilterWidth;
            combo.Height = CompactControlSize;
            combo.SelectedIndex = 0;
            combo.DropDownOpened += (sender, args) => ApplyComboPopupGap(combo);
            return combo;
        }

        private static Button CreatePickerListModeSegmentButton(string tooltip, string iconName, Action action)
        {
            var icon = NativeIconPark.CreateBound(iconName, 14);
            icon.IsHitTestVisible = false;
            var button = new Button
            {
                Content = icon,
                Width = 32,
                Height = 20,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                ToolTip = tooltip,
                Focusable = false
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private static ListBox CreateFontPickerListBox()
        {
            var list = new ListBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                SelectionMode = SelectionMode.Single
            };
            list.SetValue(VirtualizingStackPanel.IsVirtualizingProperty, true);
            list.SetValue(VirtualizingStackPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(list, true);
            ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.SetResourceReference(StyleProperty, "MoyuOverlayListBox");
            return list;
        }

        private Popup CreateFontPickerPopup()
        {
            return new Popup
            {
                AllowsTransparency = true,
                Focusable = false,
                Placement = PlacementMode.Bottom,
                PopupAnimation = PopupAnimation.None,
                StaysOpen = false,
                Child = CreateFontPickerFrame()
            };
        }

        private Border CreateFontPickerFrame()
        {
            var root = new Border
            {
                Width = PickerWidth,
                Height = PickerHeight,
                Padding = new Thickness(10),
                SnapsToDevicePixels = true,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1)
            };
            root.SetResourceReference(Border.BackgroundProperty, "MoyuBgSurface");
            root.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderHover");

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var searchFrame = new Border
            {
                Height = CompactControlSize,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 0, 8),
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1)
            };
            searchFrame.SetResourceReference(Border.BackgroundProperty, "MoyuControlBg");
            searchFrame.SetResourceReference(Border.BorderBrushProperty, "MoyuControlBorder");

            var searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.Children.Add(NativeIconPark.Create("Search", 14, "MoyuTextTertiary", new Thickness(0, 0, 7, 0)));

            var placeholder = new TextBlock
            {
                Text = "搜索",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            placeholder.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");

            Grid.SetColumn(_fontPickerSearchBox, 1);
            searchGrid.Children.Add(_fontPickerSearchBox);
            Grid.SetColumn(placeholder, 1);
            searchGrid.Children.Add(placeholder);
            _fontPickerSearchBox.TextChanged += (sender, args) =>
            {
                placeholder.Visibility = string.IsNullOrEmpty(_fontPickerSearchBox.Text)
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            };

            Grid.SetColumn(_fontPickerClearButton, 2);
            searchGrid.Children.Add(_fontPickerClearButton);
            searchFrame.Child = searchGrid;
            Grid.SetRow(searchFrame, 0);
            grid.Children.Add(searchFrame);

            Grid.SetRow(_fontPickerListBox, 1);
            grid.Children.Add(_fontPickerListBox);

            var footer = CreateFontPickerFooter();
            Grid.SetRow(footer, 2);
            grid.Children.Add(footer);
            root.Child = grid;
            return root;
        }

        private UIElement CreateFontPickerFooter()
        {
            var footer = new Grid
            {
                Margin = new Thickness(0, 8, 0, 0)
            };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(_fontPickerFilterCombo, 0);
            footer.Children.Add(_fontPickerFilterCombo);

            var modeSwitchFrame = new Border
            {
                Height = 24,
                MinHeight = 0,
                Padding = new Thickness(2, 1, 2, 1),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = true
            };
            modeSwitchFrame.SetResourceReference(Border.BackgroundProperty, "MoyuControlBg");
            modeSwitchFrame.SetResourceReference(Border.BorderBrushProperty, "MoyuControlBorder");

            var modeSwitch = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            modeSwitch.Children.Add(_plainFontPickerModeButton);
            modeSwitch.Children.Add(_styledFontPickerModeButton);
            modeSwitchFrame.Child = modeSwitch;
            Grid.SetColumn(modeSwitchFrame, 2);
            footer.Children.Add(modeSwitchFrame);

            return footer;
        }

        private async Task RefreshAllAsync()
        {
            await ReadAvailableFontsAsync().ConfigureAwait(true);
            await ReadDocumentFontsAsync().ConfigureAwait(true);
        }

        private async Task ReadAvailableFontsAsync()
        {
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.FontManagerReadAvailableFonts,
                    new JObject(),
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    _availableFonts.Clear();
                    RefreshFontPickerList();
                    SetStatus(string.IsNullOrWhiteSpace(response.Message) ? "读取 CorelDRAW 可用字体失败" : response.Message, NativeToolStatusKind.Error);
                    return;
                }

                _availableFonts.Clear();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var token in response.Payload["fonts"] as JArray ?? new JArray())
                {
                    var displayName = (token.Value<string>("displayName") ?? token.Value<string>("family") ?? string.Empty).Trim();
                    var family = (token.Value<string>("family") ?? displayName).Trim();
                    var styleName = (token.Value<string>("styleName") ?? string.Empty).Trim();
                    if (!string.IsNullOrWhiteSpace(displayName) && seen.Add(displayName))
                    {
                        _availableFonts.Add(new AvailableFontItem(family, displayName, styleName));
                    }
                }

                foreach (var item in _availableFonts)
                {
                    item.IsFavorite = IsFavoriteFont(item.Family) || IsFavoriteFont(item.DisplayName);
                }

                _availableFonts.Sort((left, right) => string.Compare(left.DisplayName, right.DisplayName, StringComparison.CurrentCultureIgnoreCase));
                RefreshFontPickerList();
                RefreshMappingRows();
            }
            catch (Exception)
            {
                _availableFonts.Clear();
                RefreshFontPickerList();
                SetStatus("读取 CorelDRAW 可用字体失败", NativeToolStatusKind.Error);
            }
        }

        private async Task ReadDocumentFontsAsync()
        {
            if (_isRefreshing)
            {
                return;
            }

            _isRefreshing = true;
            SetControlsEnabled(false);
            SetStatus("正在读取字体", NativeToolStatusKind.Busy);
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.FontManagerReadDocumentFonts,
                    new JObject { ["range"] = GetSelectedRange().ToString() },
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    _documentFonts.Clear();
                    _targetFontBySource.Clear();
                    RefreshMappingRows();
                    SetStatus(string.IsNullOrWhiteSpace(response.Message) ? "未读取到字体" : response.Message, NativeToolStatusKind.Neutral);
                    return;
                }

                _documentFonts.Clear();
                foreach (var token in response.Payload["fonts"] as JArray ?? new JArray())
                {
                    var family = (token.Value<string>("family") ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(family))
                    {
                        continue;
                    }

                    var pages = (token["pageNumbers"] as JArray ?? new JArray()).Values<int>().ToArray();
                    _documentFonts.Add(new DocumentFontItem(family, token.Value<int>("count"), pages.ToList()));
                }

                foreach (var source in _targetFontBySource.Keys
                    .Where(source => !_documentFonts.Any(font => string.Equals(font.Family, source, StringComparison.OrdinalIgnoreCase)))
                    .ToArray())
                {
                    _targetFontBySource.Remove(source);
                }

                RefreshMappingRows();
                SetStatus(_documentFonts.Count == 0 ? "未读取到字体" : "已刷新字体映射", _documentFonts.Count == 0 ? NativeToolStatusKind.Neutral : NativeToolStatusKind.Success);
            }
            catch (Exception)
            {
                SetStatus("读取字体失败", NativeToolStatusKind.Error);
            }
            finally
            {
                _isRefreshing = false;
                SetControlsEnabled(true);
                RefreshReplaceActionState();
            }
        }

        private void RefreshMappingRows()
        {
            _mappingListBox.Items.Clear();
            foreach (var group in CreateMappingGroups())
            {
                _mappingListBox.Items.Add(CreateMappingGroupRow(group));
            }

            RefreshReplaceActionState();
        }

        private IEnumerable<MappingFamilyGroup> CreateMappingGroups()
        {
            return _documentFonts
                .Select(item => new
                {
                    Item = item,
                    Family = ResolveSourceFamilyName(item.Family),
                    Style = ResolveSourceStyleName(item.Family)
                })
                .GroupBy(item => item.Family, StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(group => new MappingFamilyGroup(
                    group.Key,
                    group
                        .OrderBy(item => GetStyleSortIndex(item.Style))
                        .ThenBy(item => item.Style, StringComparer.CurrentCultureIgnoreCase)
                        .ThenBy(item => item.Item.Family, StringComparer.CurrentCultureIgnoreCase)
                        .Select(item => item.Item)
                        .ToArray()));
        }

        private ListBoxItem CreateMappingGroupRow(MappingFamilyGroup group)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, MappingListOuterRightOffset, MappingFamilyBottomGap) };

            var sourceName = new TextBlock
            {
                Text = group.Family,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 10)
            };
            sourceName.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            row.Children.Add(sourceName);

            foreach (var item in group.Items)
            {
                row.Children.Add(CreateMappingStyleRow(item));
            }

            return new ListBoxItem
            {
                Tag = group,
                Content = row,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Focusable = false
            };
        }

        private UIElement CreateMappingStyleRow(DocumentFontItem item)
        {
            var view = new MappingRowView(item, GetTargetFont(item.Family));
            var controls = new Grid
            {
                Height = CompactControlSize,
                Margin = new Thickness(0, 0, 0, MappingStyleRowGap)
            };
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SourceBoxWidth) });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ArrowColumnWidth) });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var source = CreateSourceMetaCell(item);
            Grid.SetColumn(source, 0);
            controls.Children.Add(source);

            var arrow = NativeIconPark.Create("Right", 14, "MoyuTextTertiary");
            arrow.HorizontalAlignment = HorizontalAlignment.Center;
            arrow.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(arrow, 1);
            controls.Children.Add(arrow);

            var picker = CreateTargetInput(view);
            Grid.SetColumn(picker, 2);
            controls.Children.Add(picker);
            return controls;
        }

        private UIElement CreateSourceMetaCell(DocumentFontItem item)
        {
            var meta = new Border
            {
                Height = CompactControlSize,
                Width = SourceBoxWidth,
                Padding = new Thickness(8, 0, 8, 0),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = ResolveSourceStyleName(item.Family),
                    FontSize = 12,
                    FontWeight = FontWeights.Normal,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            meta.SetResourceReference(Border.BackgroundProperty, "MoyuBgInset");
            meta.SetResourceReference(Border.BorderBrushProperty, "MoyuControlBorder");
            if (meta.Child is TextBlock block)
            {
                block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            }

            return meta;
        }

        private FrameworkElement CreateTargetInput(MappingRowView view)
        {
            var frame = new Border
            {
                Height = CompactControlSize,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 0, 4, 0),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            frame.SetResourceReference(Border.BackgroundProperty, "MoyuControlBg");
            frame.SetResourceReference(Border.BorderBrushProperty, "MoyuControlBorder");

            var grid = new Grid
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var placeholder = new TextBlock
            {
                Text = "选择字体",
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            placeholder.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            grid.Children.Add(placeholder);

            var downButton = new Button
            {
                Width = 24,
                Height = CompactControlSize,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Focusable = false,
                Content = NativeIconPark.CreateBound("Down", 12)
            };
            downButton.Style = CreateInlineDropDownIconButtonStyle();
            downButton.Click += (sender, args) =>
            {
                OpenFontPicker(frame, view, view.TargetFont ?? string.Empty, true);
                args.Handled = true;
            };
            Grid.SetColumn(downButton, 1);
            grid.Children.Add(downButton);

            frame.Child = grid;
            frame.PreviewMouseLeftButtonUp += (sender, args) =>
            {
                if (FindAncestor<Button>(args.OriginalSource as DependencyObject) != null)
                {
                    return;
                }

                OpenFontPicker(frame, view, view.TargetFont ?? string.Empty, true);
                args.Handled = true;
            };

            view.TargetFrame = frame;
            view.TargetTextBlock = placeholder;
            RefreshTargetPlaceholder(view);
            return frame;
        }

        private static Style CreateInlineDropDownIconButtonStyle()
        {
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("MoyuTextTertiary")));

            var template = new ControlTemplate(typeof(Button));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            root.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(presenter);
            template.VisualTree = root;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private void RefreshTargetPlaceholder(MappingRowView view)
        {
            if (view.TargetTextBlock != null)
            {
                var hasTarget = !string.IsNullOrWhiteSpace(view.TargetFont);
                view.TargetTextBlock.Text = hasTarget ? view.TargetFont : "选择字体";
                view.TargetTextBlock.SetResourceReference(TextBlock.ForegroundProperty, hasTarget ? "MoyuTextPrimary" : "MoyuTextTertiary");
            }
        }

        private void OpenFontPicker(FrameworkElement placementTarget, MappingRowView view, string query, bool focusSearch)
        {
            _activePickerRow = view;
            _fontPickerPopup.PlacementTarget = placementTarget;
            _fontPickerPopup.HorizontalOffset = placementTarget.ActualWidth - PickerWidth;
            _fontPickerPopup.VerticalOffset = PickerVerticalGap;
            _fontPickerSearchBox.Text = query ?? string.Empty;
            RefreshPickerSearchState();
            RefreshFontPickerList();
            _fontPickerPopup.IsOpen = true;
            if (focusSearch)
            {
                _fontPickerSearchBox.Dispatcher.BeginInvoke(new Action(() => _fontPickerSearchBox.Focus()), System.Windows.Threading.DispatcherPriority.Input);
            }
        }

        private void RefreshFontPickerList()
        {
            if (_fontPickerListBox == null)
            {
                return;
            }

            var query = (_fontPickerSearchBox?.Text ?? string.Empty).Trim();
            _fontPickerListBox.Items.Clear();

            foreach (var font in _availableFonts.Where(item => MatchesPickerFilter(item) && MatchesFontQuery(item, query)))
            {
                _fontPickerListBox.Items.Add(CreateFontPickerItem(font));
            }
        }

        private void RefreshPickerSearchState()
        {
            if (_fontPickerClearButton != null)
            {
                _fontPickerClearButton.Visibility = string.IsNullOrWhiteSpace(_fontPickerSearchBox?.Text)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
        }

        private ListBoxItem CreateFontPickerItem(AvailableFontItem font)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var block = new TextBlock
            {
                Text = font.DisplayName,
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (_useFontPreviewStyle)
            {
                block.FontFamily = new FontFamily(font.DisplayName);
            }

            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            row.Children.Add(block);

            var favoriteButton = CreatePickerFavoriteButton(font);
            Grid.SetColumn(favoriteButton, 1);
            row.Children.Add(favoriteButton);

            var item = new ListBoxItem
            {
                Tag = font,
                Content = row,
                Height = 28,
                Padding = new Thickness(8, 0, 8, 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            item.PreviewMouseLeftButtonUp += (sender, args) =>
            {
                if (FindAncestor<Button>(args.OriginalSource as DependencyObject) != null)
                {
                    return;
                }

                SelectPickerItem(font);
            };
            return item;
        }

        private Button CreatePickerFavoriteButton(AvailableFontItem font)
        {
            var button = new Button
            {
                Width = 24,
                Height = 24,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Focusable = false,
                ToolTip = font.IsFavorite ? "取消收藏" : "收藏",
                Content = NativeIconPark.CreateBound("Favorite", 12)
            };
            button.Style = CreateInlineDropDownIconButtonStyle();
            button.SetResourceReference(Control.ForegroundProperty, font.IsFavorite ? "MoyuAccentPrimary" : "MoyuTextTertiary");
            button.Click += (sender, args) =>
            {
                ToggleFavoriteFont(font);
                args.Handled = true;
            };
            return button;
        }

        private void SelectPickerItem(AvailableFontItem? font)
        {
            if (_activePickerRow == null)
            {
                return;
            }

            var source = _activePickerRow.Source.Family;
            if (font == null)
            {
                _targetFontBySource.Remove(source);
                _activePickerRow.TargetFont = null;
            }
            else
            {
                _targetFontBySource[source] = font.DisplayName;
                _activePickerRow.TargetFont = font.DisplayName;
            }

            RefreshTargetPlaceholder(_activePickerRow);
            _fontPickerPopup.IsOpen = false;
            RefreshReplaceActionState();
        }

        private async Task ReplaceMappedFontsAsync()
        {
            var mappings = _documentFonts
                .Select(source => new
                {
                    Source = source.Family,
                    Target = GetTargetFont(source.Family)
                })
                .Where(item => !string.IsNullOrWhiteSpace(item.Target)
                    && !string.Equals(item.Source, item.Target, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (mappings.Length == 0)
            {
                SetStatus("请先选择要替换的目标字体", NativeToolStatusKind.Neutral);
                return;
            }

            SetControlsEnabled(false);
            SetStatus("正在替换字体", NativeToolStatusKind.Busy);
            try
            {
                var updatedTotal = 0;
                foreach (var mapping in mappings)
                {
                    var response = await NativeToolCommandExecutor.ExecuteAsync(
                        Actions.FontManagerApplyFont,
                        new JObject
                        {
                            ["range"] = GetSelectedRange().ToString(),
                            ["sourceFont"] = mapping.Source,
                            ["targetFont"] = mapping.Target
                        },
                        CancellationToken.None).ConfigureAwait(true);
                    if (!response.Success)
                    {
                        SetStatus(string.IsNullOrWhiteSpace(response.Message) ? "替换字体失败" : response.Message, NativeToolStatusKind.Error);
                        return;
                    }

                    updatedTotal += response.Payload.Value<int?>("updatedTextCount") ?? 0;
                }

                SetStatus("已替换 " + updatedTotal.ToString(CultureInfo.InvariantCulture) + " 个文本对象", NativeToolStatusKind.Success);
                await ReadDocumentFontsAsync().ConfigureAwait(true);
            }
            catch (Exception)
            {
                SetStatus("替换字体失败", NativeToolStatusKind.Error);
            }
            finally
            {
                SetControlsEnabled(true);
                RefreshReplaceActionState();
            }
        }

        private static bool MatchesFontQuery(AvailableFontItem font, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return true;
            }

            return font.DisplayName.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0
                || font.Family.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0
                || font.StyleName.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private bool MatchesPickerFilter(AvailableFontItem font)
        {
            switch (_fontPickerFilterCombo?.SelectedIndex ?? 0)
            {
                case 1:
                    return _documentFonts.Any(item =>
                    {
                        var source = ToDisplayFontName(item.Family);
                        return string.Equals(font.Family, item.Family, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(font.Family, source, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(font.DisplayName, item.Family, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(font.DisplayName, source, StringComparison.OrdinalIgnoreCase)
                            || font.DisplayName.StartsWith(source + " - ", StringComparison.OrdinalIgnoreCase);
                    });
                case 2:
                    return font.IsFavorite || IsFavoriteFont(font.Family) || IsFavoriteFont(font.DisplayName);
                default:
                    return true;
            }
        }

        private bool IsFavoriteFont(string family)
        {
            var displayFamily = ToDisplayFontName(family);
            return _favoriteFonts.Contains(family) || _favoriteFonts.Contains(displayFamily);
        }

        private void ToggleFavoriteFont(AvailableFontItem font)
        {
            var family = string.IsNullOrWhiteSpace(font.Family) ? font.DisplayName : font.Family;
            if (font.IsFavorite || IsFavoriteFont(family) || IsFavoriteFont(font.DisplayName))
            {
                _favoriteFonts.Remove(family);
                _favoriteFonts.Remove(font.DisplayName);
                _favoriteFonts.Remove(ToDisplayFontName(family));
                _favoriteFonts.Remove(ToDisplayFontName(font.DisplayName));
            }
            else
            {
                _favoriteFonts.Add(family);
            }

            foreach (var item in _availableFonts.Where(item =>
                string.Equals(item.Family, family, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.DisplayName, family, StringComparison.OrdinalIgnoreCase)))
            {
                item.IsFavorite = IsFavoriteFont(item.Family) || IsFavoriteFont(item.DisplayName);
            }

            SaveFavoriteFonts();
            RefreshFontPickerList();
        }

        private void LoadFavoriteFonts()
        {
            _favoriteFonts.Clear();
            foreach (var family in _config.FontManager.FavoriteFontFamilies.Where(item => !string.IsNullOrWhiteSpace(item)))
            {
                _favoriteFonts.Add(family.Trim());
            }
        }

        private void SaveFavoriteFonts()
        {
            _config.FontManager.FavoriteFontFamilies = _favoriteFonts
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .OrderBy(item => item, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _configStore.Save(_config);
        }

        private string ResolveSourceStyleName(string family)
        {
            var match = FindAvailableFontForSource(family);
            if (match == null)
            {
                return "Regular";
            }

            if (!string.IsNullOrWhiteSpace(match.StyleName))
            {
                return match.StyleName;
            }

            var dashIndex = match.DisplayName.LastIndexOf(" - ", StringComparison.Ordinal);
            return dashIndex >= 0 && dashIndex + 3 < match.DisplayName.Length
                ? match.DisplayName.Substring(dashIndex + 3)
                : "Regular";
        }

        private string ResolveSourceFamilyName(string source)
        {
            var match = FindAvailableFontForSource(source);
            return match == null || string.IsNullOrWhiteSpace(match.Family)
                ? ToDisplayFontName(source)
                : ToDisplayFontName(match.Family);
        }

        private AvailableFontItem? FindAvailableFontForSource(string source)
        {
            var displaySource = ToDisplayFontName(source);
            var exactDisplayName = _availableFonts.FirstOrDefault(font =>
                string.Equals(font.DisplayName, source, StringComparison.OrdinalIgnoreCase)
                || string.Equals(font.DisplayName, displaySource, StringComparison.OrdinalIgnoreCase));
            if (exactDisplayName != null)
            {
                return exactDisplayName;
            }

            var familyMatches = _availableFonts
                .Where(font => string.Equals(font.Family, source, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(font.Family, displaySource, StringComparison.OrdinalIgnoreCase)
                    || font.DisplayName.StartsWith(source + " - ", StringComparison.OrdinalIgnoreCase)
                    || font.DisplayName.StartsWith(displaySource + " - ", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            return familyMatches.FirstOrDefault(font =>
                    string.Equals(font.StyleName, "Regular", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(font.StyleName, "Normal", StringComparison.OrdinalIgnoreCase)
                    || font.DisplayName.EndsWith(" Regular", StringComparison.OrdinalIgnoreCase)
                    || font.DisplayName.EndsWith(" Normal", StringComparison.OrdinalIgnoreCase))
                ?? familyMatches.FirstOrDefault();
        }

        private static string ToDisplayFontName(string family)
        {
            var value = (family ?? string.Empty).Trim();
            return value.StartsWith("@", StringComparison.Ordinal) && value.Length > 1
                ? value.Substring(1)
                : value;
        }

        private static int GetStyleSortIndex(string styleName)
        {
            if (string.IsNullOrWhiteSpace(styleName))
            {
                return KnownStyleSortOrder.Length;
            }

            for (var index = 0; index < KnownStyleSortOrder.Length; index++)
            {
                if (string.Equals(KnownStyleSortOrder[index], styleName, StringComparison.OrdinalIgnoreCase))
                {
                    return index;
                }
            }

            return KnownStyleSortOrder.Length;
        }

        private static readonly string[] KnownStyleSortOrder =
        {
            "Thin",
            "ExtraLight",
            "Light",
            "Regular",
            "Normal",
            "Medium",
            "SemiBold",
            "DemiBold",
            "Bold",
            "ExtraBold",
            "Black",
            "Heavy",
            "Italic",
            "Bold Italic"
        };

        private ToolRange GetSelectedRange()
        {
            switch (_rangeCombo.SelectedIndex)
            {
                case 0:
                    return ToolRange.Selection;
                case 1:
                    return ToolRange.CurrentPage;
                default:
                    return ToolRange.Document;
            }
        }

        private string? GetTargetFont(string source)
        {
            return _targetFontBySource.TryGetValue(source, out var target) ? target : null;
        }

        private void SetControlsEnabled(bool enabled)
        {
            _rangeCombo.IsEnabled = enabled;
            _refreshButton.IsEnabled = enabled;
            _mappingListBox.IsEnabled = enabled;
            _replaceButton.IsEnabled = enabled && HasValidMapping();
        }

        private void RefreshReplaceActionState()
        {
            _replaceButton.IsEnabled = !_isRefreshing && HasValidMapping();
        }

        private void SetFontPickerListStyleMode(bool useFontPreviewStyle)
        {
            if (_useFontPreviewStyle == useFontPreviewStyle)
            {
                return;
            }

            _useFontPreviewStyle = useFontPreviewStyle;
            RefreshFontPickerListStyleModeButtons();
            RefreshFontPickerList();
        }

        private void RefreshFontPickerListStyleModeButtons()
        {
            ApplyFontPickerListStyleModeButtonState(_plainFontPickerModeButton, !_useFontPreviewStyle);
            ApplyFontPickerListStyleModeButtonState(_styledFontPickerModeButton, _useFontPreviewStyle);
        }

        private static void ApplyFontPickerListStyleModeButtonState(Button button, bool active)
        {
            button.SetResourceReference(Control.ForegroundProperty, active ? "MoyuTextPrimary" : "MoyuTextTertiary");
            button.SetResourceReference(Control.BackgroundProperty, active ? "MoyuBgElevated" : "MoyuTransparentBrush");
        }

        private bool HasValidMapping()
        {
            return _documentFonts.Any(source =>
                !string.IsNullOrWhiteSpace(GetTargetFont(source.Family))
                && !string.Equals(source.Family, GetTargetFont(source.Family), StringComparison.OrdinalIgnoreCase));
        }

        private void SetStatus(string message, NativeToolStatusKind kind)
        {
            StatusRequested?.Invoke(message, kind);
        }

        private static T? FindAncestor<T>(DependencyObject? element)
            where T : DependencyObject
        {
            while (element != null)
            {
                if (element is T match)
                {
                    return match;
                }

                element = VisualTreeHelper.GetParent(element);
            }

            return null;
        }

        private static TextBlock CreateSectionTitle(string text)
        {
            var title = new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return title;
        }

        private sealed class DocumentFontItem
        {
            public DocumentFontItem(string family, int count, IReadOnlyList<int> pageNumbers)
            {
                Family = family;
                Count = count;
                PageNumbers = pageNumbers;
            }

            public string Family { get; }
            public int Count { get; }
            public IReadOnlyList<int> PageNumbers { get; }
        }

        private sealed class MappingFamilyGroup
        {
            public MappingFamilyGroup(string family, IReadOnlyList<DocumentFontItem> items)
            {
                Family = family;
                Items = items;
            }

            public string Family { get; }
            public IReadOnlyList<DocumentFontItem> Items { get; }
        }

        private sealed class AvailableFontItem
        {
            public AvailableFontItem(string family, string displayName, string styleName)
            {
                Family = family;
                DisplayName = displayName;
                StyleName = styleName;
            }

            public string Family { get; }
            public string DisplayName { get; }
            public string StyleName { get; }
            public bool IsFavorite { get; set; }
        }

        private sealed class MappingRowView
        {
            public MappingRowView(DocumentFontItem source, string? targetFont)
            {
                Source = source;
                TargetFont = targetFont;
            }

            public DocumentFontItem Source { get; }
            public string? TargetFont { get; set; }
            public Border? TargetFrame { get; set; }
            public TextBlock? TargetTextBlock { get; set; }
        }
    }
}
