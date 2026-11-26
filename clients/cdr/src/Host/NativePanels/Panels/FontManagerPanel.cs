using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Host.NativePanels.Components;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class FontManagerPanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolStatusPanel
    {
        private const double PanelHeight = 700;
        private const double SectionGap = 10;
        private const double CompactControlSize = 28;
        private const double PreviewAreaHeight = 80;
        private const double PreviewFontSizeMin = 16;
        private const double PreviewFontSizeMax = 64;
        private const double PreviewFontSizeDefault = 32;
        private const int PreviewFontSizeDefaultStep = 4;
        private const double PreviewEditorFontSize = 16;
        private const double FontListRowHeight = 34;
        private const double DocumentListRowHeight = 28;
        private const int PreviewVisualTextLimit = 96;
        private const int RecentListLimit = 12;
        private const string DefaultPreviewText = "字体助手 ABC 0123";
        private static readonly double[] PreviewFontSizeSteps = { 16, 18.6666666667, 21.3333333333, 24, 32, 48, 64 };

        private readonly JsonPluginConfigStore _configStore = new JsonPluginConfigStore();
        private readonly PluginConfig _config;
        private readonly TextBox _searchTextBox;
        private readonly TextBox _previewTextBox;
        private readonly ListBox _fontListBox;
        private readonly WrapPanel _filterChipPanel;
        private readonly TextBlock _largePreviewText;
        private readonly TextBlock _fontMetaText;
        private readonly Slider _previewFontSizeSlider;
        private readonly TextBlock _fontCountText;
        private readonly TextBlock _documentCountText;
        private readonly Button _searchClearButton;
        private readonly Button _refreshFontButton;
        private readonly Button _previewEditButton;
        private readonly Button _previewSelectionButton;
        private readonly Button _applySelectionButton;
        private readonly Button _deleteFilterButton;
        private readonly Button[] _sourceSegmentButtons;
        private readonly Button _plainFontListModeButton;
        private readonly Button _styledFontListModeButton;
        private readonly DataTemplate _fontItemTemplate;
        private readonly DataTemplate _documentFontItemTemplate;
        private readonly DispatcherTimer _searchRefreshTimer;
        private readonly List<FontItem> _allFonts = new List<FontItem>();
        private readonly List<DocumentFontItem> _documentFonts = new List<DocumentFontItem>();
        private readonly HashSet<string> _favoriteFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _recentFonts = new List<string>();
        private readonly List<string> _filterTags = new List<string>();
        private int _sourceIndex;
        private string _activeFilterTag = "全部";
        private bool _deleteFilterMode;
        private bool _isApplyingFilterTag;
        private bool _fontLoadStarted;
        private bool _useFontPreviewStyle = true;
        private bool _isPreviewEditMode;
        private bool _isUpdatingPreviewTextBox;
        private bool _isReadingSelectionPreview;
        private string _manualPreviewText = DefaultPreviewText;
        private string? _selectionPreviewText;
        private FontItem? _hoverPreviewFont;
        private DocumentFontItem? _hoverPreviewDocumentFont;
        private FontItem? _selectedFont;
        private DocumentFontItem? _selectedDocumentFont;

        private event Action? FontListStyleModeChanged;

        public FontManagerPanel()
        {
            _config = _configStore.Load();
            LoadLocalFontState();
            _manualPreviewText = NormalizeManualPreviewText(_config.FontManager.PreviewText);
            _searchRefreshTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(140)
            };
            _searchRefreshTimer.Tick += (sender, args) =>
            {
                _searchRefreshTimer.Stop();
                RefreshFontList();
            };
            _searchTextBox = CreateSearchTextBox();
            _searchClearButton = CreateBareIconActionButton("清空搜索", "Close", ClearSearch);
            _previewTextBox = CreatePreviewEditorTextBox(_manualPreviewText);
            _previewTextBox.Margin = new Thickness(0);
            _previewTextBox.TextChanged += (sender, args) =>
            {
                if (_isUpdatingPreviewTextBox)
                {
                    return;
                }

                _manualPreviewText = NormalizeManualPreviewText(_previewTextBox.Text);
                _config.FontManager.PreviewText = _manualPreviewText;
                SaveLocalFontState();
                RefreshPreview();
            };

            _filterChipPanel = new WrapPanel
            {
                Margin = new Thickness(0, 8, 0, 0)
            };

            _fontItemTemplate = CreateFontItemTemplate();
            _documentFontItemTemplate = CreateDocumentFontItemTemplate();
            _fontListBox = CreateFontListBox();
            _largePreviewText = CreatePreviewText();
            _fontMetaText = CreateMutedText("选择字体后预览");
            _previewFontSizeSlider = CreatePreviewFontSizeSlider();
            ApplyPreviewFontSizeStep(PreviewFontSizeDefaultStep, false);
            _fontCountText = CreateMutedText(string.Empty);
            _documentCountText = CreateMutedText(string.Empty);
            _previewEditButton = CreateBareIconActionButton("编辑预览文本", "Repair", TogglePreviewEditMode);
            _previewSelectionButton = CreateBareIconActionButton("取选中对象", "TablerArrowsMove", ReadSelectionTextOnce, true);
            _refreshFontButton = CreateToolbarIconActionButton("刷新字体", "Refresh", RefreshCurrentFontSource);
            _applySelectionButton = CreateActionButton("应用到选中", ApplySelectedFontToSelectionAsync, true);
            _deleteFilterButton = CreateBareIconActionButton("删除快捷筛选", "TablerBookmarkMinus", ToggleDeleteFilterMode);
            _sourceSegmentButtons = new[]
            {
                CreateSourceSegmentButton("本机", 0),
                CreateSourceSegmentButton("收藏", 1),
                CreateSourceSegmentButton("最近", 2),
                CreateSourceSegmentButton("文档", 3)
            };
            _plainFontListModeButton = CreateListModeSegmentButton("仅显示字体名称", "TitleLevel", () => SetFontListStyleMode(false));
            _styledFontListModeButton = CreateListModeSegmentButton("显示字型样式", "TextStyleOne", () => SetFontListStyleMode(true));

            Content = CreatePanelLayout();
            RefreshFilterChips();
            RefreshFontList();
            RefreshPreviewActionState();
            RefreshSourceSegmentButtons();
            RefreshFontListStyleModeButtons();
            Unloaded += OnPanelUnloaded;
            Loaded += (sender, args) =>
            {
                BeginLoadSystemFonts();
            };
        }

        public event Action<string, NativeToolStatusKind>? StatusRequested;

        private bool UseFontPreviewStyle => _useFontPreviewStyle;

        public void ApplySettings(IReadOnlyDictionary<string, string> settings)
        {
            if (settings.TryGetValue("sourceIndex", out var rawIndex)
                && int.TryParse(rawIndex, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            {
                _sourceIndex = Math.Max(0, Math.Min(2, index));
                RefreshSourceSegmentButtons();
            }

            if (settings.TryGetValue("activeFilterTag", out var activeTag)
                && _filterTags.Any(item => string.Equals(item, activeTag, StringComparison.OrdinalIgnoreCase)))
            {
                _activeFilterTag = activeTag;
            }

            ApplyTextBox(_previewTextBox, settings, "previewText");
            _config.FontManager.PreviewText = NormalizeManualPreviewText(_manualPreviewText);
            RefreshFilterChips();
            RefreshFontList();
            RefreshPreview();
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["sourceIndex"] = (_sourceIndex == 3 ? 0 : _sourceIndex).ToString(CultureInfo.InvariantCulture),
                ["activeFilterTag"] = _activeFilterTag,
                ["previewText"] = NormalizeManualPreviewText(_manualPreviewText)
            };
        }

        public void ResetSettings()
        {
            _sourceIndex = 0;
            RefreshSourceSegmentButtons();
            _activeFilterTag = "全部";
            _deleteFilterMode = false;
            _isPreviewEditMode = false;
            _selectionPreviewText = null;
            _manualPreviewText = DefaultPreviewText;
            SetPreviewEditorText(DefaultPreviewText);
            _previewFontSizeSlider.Value = PreviewFontSizeDefaultStep;
            ApplyPreviewFontSizeStep(PreviewFontSizeDefaultStep, false);
            ClearSearch();
            RefreshFilterChips();
            RefreshFontList();
            RefreshPreviewActionState();
            RefreshPreview();
            SaveLocalFontState();
        }

        private UIElement CreatePanelLayout()
        {
            var root = new Grid
            {
                Height = PanelHeight,
                MinHeight = PanelHeight,
                MaxHeight = PanelHeight
            };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var inspector = CreateInspectorContentSection();
            Grid.SetRow(inspector, 0);
            root.Children.Add(inspector);

            var footer = CreateFontListFooter();
            Grid.SetRow(footer, 1);
            root.Children.Add(footer);

            return root;
        }

        private UIElement CreateFontListFooter()
        {
            var footer = new Grid
            {
                Margin = new Thickness(2, 5, 0, 5)
            };
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _fontCountText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_fontCountText, 0);
            footer.Children.Add(_fontCountText);

            var modeSwitch = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _plainFontListModeButton.Width = 32;
            _plainFontListModeButton.Height = 20;
            _plainFontListModeButton.Margin = new Thickness(0);
            _styledFontListModeButton.Width = 32;
            _styledFontListModeButton.Height = 20;
            _styledFontListModeButton.Margin = new Thickness(1, 0, 0, 0);
            modeSwitch.Children.Add(_plainFontListModeButton);
            modeSwitch.Children.Add(_styledFontListModeButton);

            var modeSwitchFrame = new Border
            {
                Height = 24,
                Padding = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                SnapsToDevicePixels = true,
                Child = modeSwitch
            };
            modeSwitchFrame.SetResourceReference(Border.BackgroundProperty, "MoyuControlBg");
            modeSwitchFrame.SetResourceReference(Border.BorderBrushProperty, "MoyuControlBorder");
            modeSwitchFrame.BorderThickness = new Thickness(1);
            Grid.SetColumn(modeSwitchFrame, 1);
            footer.Children.Add(modeSwitchFrame);

            return footer;
        }

        private UIElement CreateSourceSegmentSwitch()
        {
            var switchContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            for (var index = 0; index < _sourceSegmentButtons.Length; index++)
            {
                var button = _sourceSegmentButtons[index];
                button.Width = 40;
                button.Height = 24;
                button.Margin = index == 0 ? new Thickness(0) : new Thickness(1, 0, 0, 0);
                switchContent.Children.Add(button);
            }

            var frame = new Border
            {
                Height = CompactControlSize,
                Padding = new Thickness(1),
                Margin = new Thickness(8, 0, 8, 0),
                CornerRadius = new CornerRadius(4),
                SnapsToDevicePixels = true,
                Child = switchContent
            };
            frame.SetResourceReference(Border.BackgroundProperty, "MoyuControlBg");
            frame.SetResourceReference(Border.BorderBrushProperty, "MoyuControlBorder");
            frame.BorderThickness = new Thickness(1);
            return frame;
        }

        private FrameworkElement CreateSearchSection()
        {
            var grid = new Grid { Height = CompactControlSize };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var searchShell = new Grid();
            searchShell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchShell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchShell.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchShell.Children.Add(NativeIconPark.Create("Search", 14, "MoyuTextTertiary", new Thickness(8, 0, 6, 0)));
            Grid.SetColumn(_searchTextBox, 1);
            searchShell.Children.Add(_searchTextBox);
            var placeholder = new TextBlock
            {
                Text = "搜索",
                FontSize = 13,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center
            };
            placeholder.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            Grid.SetColumn(placeholder, 1);
            searchShell.Children.Add(placeholder);
            void RefreshSearchPlaceholder()
            {
                var hasSearch = !string.IsNullOrWhiteSpace(_searchTextBox.Text);
                var shouldShowPlaceholder = !hasSearch && !_searchTextBox.IsKeyboardFocusWithin;
                placeholder.Visibility = shouldShowPlaceholder ? Visibility.Visible : Visibility.Collapsed;
                _searchClearButton.Visibility = hasSearch ? Visibility.Visible : Visibility.Collapsed;
            }

            _searchTextBox.TextChanged += (sender, args) => RefreshSearchPlaceholder();
            _searchTextBox.GotKeyboardFocus += (sender, args) => RefreshSearchPlaceholder();
            _searchTextBox.LostKeyboardFocus += (sender, args) => RefreshSearchPlaceholder();
            RefreshSearchPlaceholder();
            _searchClearButton.Width = CompactControlSize;
            _searchClearButton.Height = CompactControlSize;
            _searchClearButton.Margin = new Thickness(0);
            Grid.SetColumn(_searchClearButton, 2);
            searchShell.Children.Add(_searchClearButton);

            var frame = new Border
            {
                Height = CompactControlSize,
                Child = searchShell
            };
            frame.SetResourceReference(BackgroundProperty, "MoyuControlBg");
            frame.SetResourceReference(BorderBrushProperty, "MoyuControlBorder");
            frame.BorderThickness = new Thickness(1);
            frame.CornerRadius = new CornerRadius(4);
            frame.MouseLeftButtonDown += (sender, args) =>
            {
                if (!_searchTextBox.IsKeyboardFocusWithin)
                {
                    _searchTextBox.Focus();
                    Keyboard.Focus(_searchTextBox);
                }
            };
            Grid.SetColumn(frame, 0);
            grid.Children.Add(frame);

            var sourceSwitch = CreateSourceSegmentSwitch();
            Grid.SetColumn(sourceSwitch, 1);
            grid.Children.Add(sourceSwitch);

            Grid.SetColumn(_refreshFontButton, 2);
            grid.Children.Add(_refreshFontButton);
            return grid;
        }

        private FrameworkElement CreateInspectorContentSection()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var filterHeader = CreateInspectorHeader("快捷筛选", null);
            var add = CreateBareIconActionButton("添加快捷筛选", "TablerBookmarkPlus", ShowAddFilterDialog);
            add.Width = 24;
            add.Height = 24;
            Grid.SetColumn(add, 1);
            filterHeader.Children.Add(add);

            _deleteFilterButton.Margin = new Thickness(4, 0, 0, 0);
            Grid.SetColumn(_deleteFilterButton, 2);
            filterHeader.Children.Add(_deleteFilterButton);
            Grid.SetRow(filterHeader, 0);
            root.Children.Add(filterHeader);

            _filterChipPanel.Margin = new Thickness(0, 6, 0, 0);
            Grid.SetRow(_filterChipPanel, 1);
            root.Children.Add(_filterChipPanel);

            var filterDivider = CreateInspectorDivider();
            filterDivider.Margin = new Thickness(0, 9, 0, 8);
            Grid.SetRow(filterDivider, 2);
            root.Children.Add(filterDivider);

            var previewHeader = CreateInspectorHeader("字体预览", null);
            Grid.SetColumn(_previewEditButton, 1);
            Grid.SetColumn(_previewSelectionButton, 2);
            previewHeader.Children.Add(_previewEditButton);
            previewHeader.Children.Add(_previewSelectionButton);
            Grid.SetRow(previewHeader, 3);
            root.Children.Add(previewHeader);

            var previewHost = CreatePreviewHost();
            Grid.SetRow(previewHost, 4);
            root.Children.Add(previewHost);

            var previewMetaRow = CreatePreviewMetaRow();
            Grid.SetRow(previewMetaRow, 5);
            root.Children.Add(previewMetaRow);

            var previewDivider = CreateInspectorDivider();
            previewDivider.Margin = new Thickness(0, 9, 0, 8);
            Grid.SetRow(previewDivider, 6);
            root.Children.Add(previewDivider);

            var listSection = CreateFontListSection();
            Grid.SetRow(listSection, 7);
            root.Children.Add(listSection);

            return CreateInspectorSurface(root, new Thickness(10, 9, 10, 10));
        }

        private FrameworkElement CreateFontListSection()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = CreateInspectorHeader("字体列表", null);
            header.Margin = new Thickness(2, 0, 2, 6);
            root.Children.Add(header);

            var searchRow = CreateSearchSection();
            searchRow.Margin = new Thickness(0, 6, 0, 0);
            Grid.SetRow(searchRow, 1);
            root.Children.Add(searchRow);

            Grid.SetRow(_fontListBox, 2);
            _fontListBox.Margin = new Thickness(0, 8, 0, 0);
            root.Children.Add(_fontListBox);

            return root;
        }

        private UIElement CreateFilterSection()
        {
            var root = new StackPanel();

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            header.Children.Add(CreateTitleContent("快捷筛选", null));

            var add = CreateIconActionButton("添加快捷筛选", "TablerBookmarkPlus", ShowAddFilterDialog);
            add.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(add, 1);
            header.Children.Add(add);

            _deleteFilterButton.Margin = new Thickness(6, 0, 0, 0);
            Grid.SetColumn(_deleteFilterButton, 2);
            header.Children.Add(_deleteFilterButton);

            root.Children.Add(header);
            root.Children.Add(_filterChipPanel);
            return root;
        }

        private UIElement CreateActionSection()
        {
            var root = new Grid { Margin = new Thickness(0, SectionGap, 0, 0) };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _applySelectionButton.Margin = new Thickness(0);
            _applySelectionButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(_applySelectionButton, 0);
            root.Children.Add(_applySelectionButton);
            return root;
        }

        private TextBox CreateSearchTextBox()
        {
            var textBox = new TextBox
            {
                Height = CompactControlSize,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                ToolTip = null,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            textBox.SetResourceReference(Control.ForegroundProperty, "MoyuTextPrimary");
            textBox.SetResourceReference(Control.FontSizeProperty, "MoyuFontBase");
            textBox.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            MoyuRoundedCaret.SetIsEnabled(textBox, true);
            MoyuRoundedCaret.SetWidth(textBox, 2);
            textBox.TextChanged += (sender, args) => OnSearchTextChanged();
            return textBox;
        }

        private ComboBox CreateFontCombo()
        {
            var combo = CreateCombo();
            combo.Height = 28;
            combo.MinHeight = 0;
            combo.IsTextSearchEnabled = true;
            combo.MaxDropDownHeight = 220;
            return combo;
        }

        private ListBox CreateFontListBox()
        {
            var list = CreateThemedListBox();
            list.SelectionChanged += (sender, args) =>
            {
                var selectedFont = GetSelectedFontItem();
                if (selectedFont != null)
                {
                    _selectedFont = selectedFont;
                    _selectedDocumentFont = null;
                }

                var selectedDocumentFont = GetSelectedDocumentFontItem();
                if (selectedDocumentFont != null)
                {
                    _selectedDocumentFont = selectedDocumentFont;
                    _selectedFont = null;
                }

                RefreshPreview();
                RefreshFontActionState();
            };
            list.MouseDoubleClick += (sender, args) =>
            {
                var item = FindAncestor<ListBoxItem>(args.OriginalSource as DependencyObject);
                if (item?.DataContext is FontItem font)
                {
                    item.IsSelected = true;
                    _selectedFont = font;
                    _selectedDocumentFont = null;
                    RefreshPreview();
                    RefreshFontActionState();
                    _ = ApplyFontItemToSelectionAsync(font);
                }
            };
            list.PreviewMouseRightButtonDown += OnFontListPreviewMouseRightButtonDown;
            list.MouseMove += OnFontListMouseMove;
            list.MouseLeave += (sender, args) =>
            {
                ClearHoverPreview();
            };
            return list;
        }

        private void OnFontListMouseMove(object sender, MouseEventArgs args)
        {
            var item = FindAncestor<ListBoxItem>(args.OriginalSource as DependencyObject);
            if (item?.DataContext is FontItem font)
            {
                SetHoverPreview(font, null);
                return;
            }

            if (item?.DataContext is DocumentFontItem documentFont)
            {
                SetHoverPreview(ResolveFontItemOrNull(documentFont.Family), documentFont);
                return;
            }

            ClearHoverPreview();
        }

        private void SetHoverPreview(FontItem? font, DocumentFontItem? documentFont)
        {
            if (ReferenceEquals(_hoverPreviewFont, font) && ReferenceEquals(_hoverPreviewDocumentFont, documentFont))
            {
                return;
            }

            _hoverPreviewFont = font;
            _hoverPreviewDocumentFont = font == null ? documentFont : null;
            RefreshPreview();
        }

        private void ClearHoverPreview()
        {
            if (_hoverPreviewFont == null && _hoverPreviewDocumentFont == null)
            {
                return;
            }

            _hoverPreviewFont = null;
            _hoverPreviewDocumentFont = null;
            RefreshPreview();
        }

        private void OnFontListPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs args)
        {
            var item = FindAncestor<ListBoxItem>(args.OriginalSource as DependencyObject);
            if (item?.DataContext is FontItem font)
            {
                if (!item.IsSelected)
                {
                    _fontListBox.SelectedItems.Clear();
                    item.IsSelected = true;
                }

                _selectedFont = font;
                _selectedDocumentFont = null;
                RefreshPreview();
                RefreshFontActionState();
                _fontListBox.ContextMenu = CreateFontContextMenu(font);
                return;
            }

            if (item?.DataContext is DocumentFontItem documentFont)
            {
                if (!item.IsSelected)
                {
                    _fontListBox.SelectedItems.Clear();
                    item.IsSelected = true;
                }

                _selectedDocumentFont = documentFont;
                _selectedFont = null;
                RefreshPreview();
                RefreshFontActionState();
                _fontListBox.ContextMenu = CreateDocumentFontContextMenu(documentFont);
                return;
            }

            _fontListBox.ContextMenu = null;
        }

        private static DataTemplate CreateFontItemTemplate()
        {
            var template = new DataTemplate(typeof(FontItem));
            template.VisualTree = new FrameworkElementFactory(typeof(FontListRow));
            return template;
        }

        private static DataTemplate CreateDocumentFontItemTemplate()
        {
            var template = new DataTemplate(typeof(DocumentFontItem));
            template.VisualTree = new FrameworkElementFactory(typeof(DocumentFontRow));
            return template;
        }

        private static ListBox CreateThemedListBox()
        {
            var list = new ListBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                SelectionMode = SelectionMode.Extended
            };
            list.SetResourceReference(Control.ForegroundProperty, "MoyuTextSecondary");
            list.SetValue(VirtualizingStackPanel.IsVirtualizingProperty, true);
            list.SetValue(VirtualizingStackPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
            ScrollViewer.SetCanContentScroll(list, true);
            ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.SetResourceReference(StyleProperty, "MoyuOverlayListBox");
            return list;
        }

        private async Task ReadAvailableFontsAsync(bool announce)
        {
            _searchRefreshTimer.Stop();
            SetStatus("正在读取 CorelDRAW 可用字体", NativeToolStatusKind.Busy);
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.FontManagerReadAvailableFonts,
                    new JObject(),
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    _allFonts.Clear();
                    RefreshFontList();
                    SetStatus(string.IsNullOrWhiteSpace(response.Message) ? "读取 CorelDRAW 可用字体失败" : response.Message, NativeToolStatusKind.Error);
                    return;
                }

                var parsedFonts = await Task.Run(
                    () => ParseAvailableFonts(response.Payload["fonts"]),
                    CancellationToken.None).ConfigureAwait(true);
                _allFonts.Clear();
                _allFonts.AddRange(parsedFonts);

                RefreshFontList();
                if (announce)
                {
                    SetStatus("已读取 CorelDRAW 可用字体", NativeToolStatusKind.Success);
                }
            }
            catch (Exception)
            {
                _allFonts.Clear();
                RefreshFontList();
                SetStatus("读取 CorelDRAW 可用字体失败", NativeToolStatusKind.Error);
            }
        }

        private void RefreshCurrentFontSource()
        {
            AnimateRefreshButton();
            if (_sourceIndex == 3)
            {
                _ = ReadDocumentFontsAsync();
                return;
            }

            _fontLoadStarted = true;
            _ = ReadAvailableFontsAsync(true);
        }

        private void AnimateRefreshButton()
        {
            if (!(_refreshFontButton.Content is FrameworkElement icon))
            {
                return;
            }

            icon.RenderTransformOrigin = new Point(0.5, 0.5);
            var rotate = icon.RenderTransform as RotateTransform;
            if (rotate == null)
            {
                rotate = new RotateTransform(0);
                icon.RenderTransform = rotate;
            }

            var animation = new DoubleAnimation
            {
                From = 0,
                To = 360,
                Duration = TimeSpan.FromMilliseconds(520),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            rotate.BeginAnimation(RotateTransform.AngleProperty, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private void BeginLoadSystemFonts()
        {
            if (_fontLoadStarted)
            {
                return;
            }

            _fontLoadStarted = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _ = ReadAvailableFontsAsync(false);
            }), DispatcherPriority.ContextIdle);
        }

        private void SetSourceIndex(int index)
        {
            if (index < 0 || index > 3 || _sourceIndex == index)
            {
                RefreshSourceSegmentButtons();
                return;
            }

            _sourceIndex = index;
            RefreshSourceSegmentButtons();
            if (_sourceIndex == 3)
            {
                _ = ReadDocumentFontsAsync();
                return;
            }

            RefreshFontList();
        }

        private static void RefillCombo(ComboBox comboBox, IEnumerable<string> values, string? selectedValue, bool selectFirst = true)
        {
            comboBox.Items.Clear();
            foreach (var value in values.Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                comboBox.Items.Add(value);
            }

            SelectComboItem(comboBox, selectedValue, selectFirst);
            if (comboBox.SelectedIndex < 0 && comboBox.Items.Count > 0)
            {
                comboBox.SelectedIndex = selectFirst ? 0 : -1;
            }
        }

        private static string GetComboText(ComboBox comboBox)
        {
            return (comboBox.SelectedItem as string ?? comboBox.Text ?? string.Empty).Trim();
        }

        private static void SelectComboItem(ComboBox comboBox, string? value, bool selectFirst = true)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                comboBox.SelectedIndex = selectFirst && comboBox.Items.Count > 0 ? 0 : -1;
                return;
            }

            foreach (var item in comboBox.Items)
            {
                if (item is string text && string.Equals(text, value, StringComparison.OrdinalIgnoreCase))
                {
                    comboBox.SelectedItem = item;
                    return;
                }
            }

            comboBox.SelectedIndex = selectFirst && comboBox.Items.Count > 0 ? 0 : -1;
        }

        private async Task ReadDocumentFontsAsync()
        {
            SetStatus("正在读取当前文档字体", NativeToolStatusKind.Busy);
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.FontManagerReadDocumentFonts,
                    new JObject(),
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    _documentFonts.Clear();
                    RefreshDocumentFontList();
                    SetStatus(string.IsNullOrWhiteSpace(response.Message) ? "当前文档字体不可读取" : response.Message, NativeToolStatusKind.Neutral);
                    RefreshFontList();
                    return;
                }

                _documentFonts.Clear();
                foreach (var token in response.Payload["fonts"] as JArray ?? new JArray())
                {
                    var family = token.Value<string>("family") ?? string.Empty;
                    var pages = string.Join(", ", (token["pageNumbers"] as JArray ?? new JArray()).Values<int>());
                    _documentFonts.Add(new DocumentFontItem(family, token.Value<int>("count"), pages));
                }

                RefreshDocumentFontList();
                RefreshFontList();
                SetStatus(_documentFonts.Count == 0 ? "当前文档未读取到文本字体" : "已读取当前文档字体", NativeToolStatusKind.Success);
            }
            catch (Exception)
            {
                SetStatus("读取当前文档字体失败", NativeToolStatusKind.Error);
            }
        }

        private async Task ReadSelectionTextAsync(bool silent = false)
        {
            if (_isReadingSelectionPreview)
            {
                return;
            }

            _isReadingSelectionPreview = true;
            RefreshPreviewActionState();
            if (!silent)
            {
                SetStatus("正在读取选中文本", NativeToolStatusKind.Busy);
            }

            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.FontManagerReadSelectionText,
                    new JObject(),
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    if (!silent)
                    {
                        SetStatus(string.IsNullOrWhiteSpace(response.Message) ? "选区中没有可读取文本" : response.Message, NativeToolStatusKind.Neutral);
                    }

                    _selectionPreviewText = null;
                    RefreshPreview();
                    return;
                }

                var text = response.Payload.Value<string>("text") ?? string.Empty;
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (!silent)
                    {
                        SetStatus("选区中没有可读取文本", NativeToolStatusKind.Neutral);
                    }

                    _selectionPreviewText = null;
                    RefreshPreview();
                    return;
                }

                _selectionPreviewText = text.Trim();
                RefreshPreview();
                if (!silent)
                {
                    SetStatus("已读取选中文本", NativeToolStatusKind.Success);
                }
            }
            catch (Exception)
            {
                if (!silent)
                {
                    SetStatus("读取选中文本失败", NativeToolStatusKind.Error);
                }
            }
            finally
            {
                _isReadingSelectionPreview = false;
                RefreshPreviewActionState();
            }
        }

        private async Task ApplySelectedFontToSelectionAsync()
        {
            if (_selectedFont == null)
            {
                SetStatus("请先选择目标字体", NativeToolStatusKind.Neutral);
                return;
            }

            await ApplyFontItemToSelectionAsync(_selectedFont).ConfigureAwait(true);
        }

        private async Task ApplyFontItemToSelectionAsync(FontItem font)
        {
            _selectedFont = font;
            _selectedDocumentFont = null;
            await ExecuteApplyAsync("Selection", null, font.TargetFont).ConfigureAwait(true);
        }

        private async Task ExecuteApplyAsync(string range, string? sourceFont, string targetFont)
        {
            SetStatus("正在应用字体", NativeToolStatusKind.Busy);
            SetButtonsEnabled(false);
            try
            {
                var payload = new JObject
                {
                    ["range"] = range,
                    ["targetFont"] = targetFont
                };
                if (!string.IsNullOrWhiteSpace(sourceFont))
                {
                    payload["sourceFont"] = sourceFont;
                }

                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.FontManagerApplyFont,
                    payload,
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    SetStatus(string.IsNullOrWhiteSpace(response.Message) ? "应用字体失败" : response.Message, NativeToolStatusKind.Error);
                    return;
                }

                RememberRecentFont(_selectedFont?.Family ?? targetFont);
                SetStatus("字体已应用", NativeToolStatusKind.Success);
                if (string.Equals(range, "Document", StringComparison.Ordinal))
                {
                    await ReadDocumentFontsAsync().ConfigureAwait(true);
                }
            }
            catch (Exception)
            {
                SetStatus("应用字体失败", NativeToolStatusKind.Error);
            }
            finally
            {
                SetButtonsEnabled(true);
                RefreshFontActionState();
            }
        }

        private void RefreshFilterChips()
        {
            _filterChipPanel.Children.Clear();
            foreach (var tag in _filterTags)
            {
                _filterChipPanel.Children.Add(CreateFilterChip(tag));
            }
        }

        private Button CreateFilterChip(string tag)
        {
            var active = string.Equals(tag, _activeFilterTag, StringComparison.OrdinalIgnoreCase);
            var deleting = _deleteFilterMode && !IsAllFilterTag(tag);
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var label = new TextBlock
            {
                Text = tag,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, active ? "MoyuTextOnAccent" : "MoyuTextSecondary");
            content.Children.Add(label);
            if (deleting)
            {
                var deleteIcon = NativeIconPark.Create("Close", 10, active ? "MoyuTextOnAccent" : "MoyuAccentDanger", new Thickness(6, 0, 0, 0));
                deleteIcon.IsHitTestVisible = false;
                content.Children.Add(deleteIcon);
            }

            var button = new Button
            {
                Content = content,
                Height = 28,
                MinWidth = 0,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 6, 6),
                Focusable = false,
                Tag = active ? new CornerRadius(4) : new CornerRadius(4)
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            button.SetResourceReference(Control.BackgroundProperty, active ? "MoyuAccentPrimary" : "MoyuBgHover");
            button.SetResourceReference(Control.ForegroundProperty, active ? "MoyuTextOnAccent" : "MoyuTextSecondary");
            button.Click += (sender, args) =>
            {
                if (_deleteFilterMode && !IsAllFilterTag(tag))
                {
                    RemoveFilterTag(tag);
                    return;
                }

                ApplyFilterTagToSearch(tag);
                SaveLocalFontState();
            };
            return button;
        }

        private void ApplyFilterTagToSearch(string tag)
        {
            _activeFilterTag = IsAllFilterTag(tag) ? "全部" : tag;
            RefreshFilterChips();
            var searchText = IsAllFilterTag(tag) ? string.Empty : tag;
            if (string.Equals(_searchTextBox.Text, searchText, StringComparison.Ordinal))
            {
                _searchRefreshTimer.Stop();
                RefreshFontList();
                return;
            }

            _isApplyingFilterTag = true;
            try
            {
                _searchTextBox.Text = searchText;
            }
            finally
            {
                _isApplyingFilterTag = false;
            }

            RefreshFontList();
        }

        private void OnSearchTextChanged()
        {
            if (_isApplyingFilterTag)
            {
                return;
            }

            var query = (_searchTextBox.Text ?? string.Empty).Trim();
            var nextActiveTag = string.IsNullOrWhiteSpace(query)
                ? "全部"
                : _filterTags.FirstOrDefault(item => string.Equals(item, query, StringComparison.OrdinalIgnoreCase)) ?? "全部";
            if (!string.Equals(_activeFilterTag, nextActiveTag, StringComparison.OrdinalIgnoreCase))
            {
                _activeFilterTag = nextActiveTag;
                RefreshFilterChips();
            }

            ScheduleFontListRefresh();
        }

        private void ScheduleFontListRefresh()
        {
            _searchRefreshTimer.Stop();
            _searchRefreshTimer.Start();
        }

        private void ShowAddFilterDialog()
        {
            if (!NativeInputDialog.TryShow(
                    Window.GetWindow(this),
                    "添加快捷筛选",
                    "输入要保存为快捷筛选的字体关键词",
                    "例如：黑体、宋体、标题、Arial",
                    out var tag))
            {
                return;
            }

            tag = tag.Trim();
            if (string.IsNullOrWhiteSpace(tag))
            {
                SetStatus("快捷筛选不能为空", NativeToolStatusKind.Neutral);
                return;
            }

            if (_filterTags.Any(item => string.Equals(item, tag, StringComparison.OrdinalIgnoreCase)))
            {
                ApplyFilterTagToSearch(tag);
                SetStatus("快捷筛选已存在", NativeToolStatusKind.Neutral);
                return;
            }

            _filterTags.Add(tag);
            SaveLocalFontState();
            ApplyFilterTagToSearch(tag);
            SetStatus("已添加快捷筛选", NativeToolStatusKind.Success);
        }

        private void RemoveFilterTag(string tag)
        {
            _filterTags.RemoveAll(item => string.Equals(item, tag, StringComparison.OrdinalIgnoreCase));
            if (string.Equals(_activeFilterTag, tag, StringComparison.OrdinalIgnoreCase))
            {
                _activeFilterTag = "全部";
            }

            SaveLocalFontState();
            RefreshFilterChips();
            RefreshFontList();
            SetStatus("已删除快捷筛选", NativeToolStatusKind.Success);
        }

        private void ToggleDeleteFilterMode()
        {
            _deleteFilterMode = !_deleteFilterMode;
            _deleteFilterButton.SetResourceReference(Control.ForegroundProperty, _deleteFilterMode ? "MoyuAccentDanger" : "MoyuTextPrimary");
            RefreshFilterChips();
            SetStatus(_deleteFilterMode ? "点击快捷筛选可删除" : "已退出删除模式", NativeToolStatusKind.Neutral);
        }

        private void ClearSearch()
        {
            if (string.IsNullOrEmpty(_searchTextBox.Text))
            {
                return;
            }

            _searchTextBox.Clear();
            _searchRefreshTimer.Stop();
            RefreshFontList();
        }

        private void RefreshFontList()
        {
            ClearHoverPreview();
            var query = (_searchTextBox.Text ?? string.Empty).Trim();
            if (_sourceIndex == 3)
            {
                RefreshDocumentSourceList();
                return;
            }

            IEnumerable<FontItem> fonts = _allFonts;
            if (_sourceIndex == 1)
            {
                fonts = fonts.Where(item => _favoriteFonts.Contains(item.Family));
            }
            else if (_sourceIndex == 2)
            {
                fonts = _recentFonts
                    .Select(family => _allFonts.FirstOrDefault(item => string.Equals(item.Family, family, StringComparison.OrdinalIgnoreCase)))
                    .Where(item => item != null)!;
            }
            if (!string.IsNullOrWhiteSpace(query))
            {
                var needles = BuildQueryNeedles(query).ToArray();
                fonts = fonts.Where(item => MatchesFontQuery(item, needles));
            }

            var selectedKey = _selectedFont?.Key;
            var materialized = fonts.ToList();
            foreach (var item in materialized)
            {
                item.IsFavorite = _favoriteFonts.Contains(item.Family);
            }

            _fontListBox.ItemTemplate = _fontItemTemplate;
            _fontListBox.ItemsSource = materialized;

            UpdateFontCount(materialized.Count);
            SelectFontByKey(selectedKey);
            if (_fontListBox.SelectedItem == null && _fontListBox.Items.Count > 0)
            {
                _fontListBox.SelectedIndex = 0;
            }

            RefreshPreview();
            RefreshFontActionState();
        }

        private void RefreshDocumentSourceList()
        {
            ClearHoverPreview();
            var selectedFamily = _selectedDocumentFont?.Family;
            var fonts = _documentFonts
                .OrderBy(item => item.DisplayFamily, StringComparer.CurrentCultureIgnoreCase)
                .AsEnumerable();

            var materialized = fonts.ToList();
            _fontListBox.ItemTemplate = _documentFontItemTemplate;
            _fontListBox.ItemsSource = materialized;

            UpdateFontCount(materialized.Count);
            SelectDocumentFont(selectedFamily);
            if (_fontListBox.SelectedItem == null && _fontListBox.Items.Count > 0)
            {
                _fontListBox.SelectedIndex = 0;
            }

            RefreshPreview();
            RefreshFontActionState();
        }

        private void UpdateFontCount(int visibleCount)
        {
            var total = _sourceIndex == 1
                ? _favoriteFonts.Count
                : _sourceIndex == 2
                    ? _recentFonts.Count
                    : _sourceIndex == 3
                        ? _documentFonts.Count
                        : _allFonts.Count;
            var label = _sourceIndex == 1 ? "收藏" : _sourceIndex == 2 ? "最近" : _sourceIndex == 3 ? "文档" : "本机";
            _fontCountText.Text = label + " (" + visibleCount.ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture) + ")";
        }

        private void RefreshDocumentFontList()
        {
            _documentCountText.Text = _documentFonts.Count == 0
                ? "未读取到文档字体"
                : _documentFonts.Count.ToString(CultureInfo.InvariantCulture) + " 组字体";
            if (_sourceIndex == 3)
            {
                RefreshFontList();
            }
        }

        private void RefreshPreview()
        {
            var previewFont = _hoverPreviewFont ?? _selectedFont;
            var previewDocumentFont = _hoverPreviewDocumentFont ?? _selectedDocumentFont;
            _largePreviewText.Text = GetPreviewRenderText();
            if (previewFont != null)
            {
                _largePreviewText.FontFamily = previewFont.FontFamily;
                _largePreviewText.FontWeight = previewFont.Weight;
                _largePreviewText.FontStyle = previewFont.Style;
                _largePreviewText.FontStretch = previewFont.Stretch;
                _previewTextBox.FontFamily = previewFont.FontFamily;
                _previewTextBox.FontWeight = previewFont.Weight;
                _previewTextBox.FontStyle = previewFont.Style;
                _previewTextBox.FontStretch = previewFont.Stretch;
                _fontMetaText.Text = previewFont.DisplayName;
            }
            else
            {
                _largePreviewText.FontFamily = new FontFamily("Microsoft YaHei UI");
                _largePreviewText.FontWeight = FontWeights.Normal;
                _largePreviewText.FontStyle = FontStyles.Normal;
                _largePreviewText.FontStretch = FontStretches.Normal;
                _previewTextBox.FontFamily = new FontFamily("Microsoft YaHei UI");
                _previewTextBox.FontWeight = FontWeights.Normal;
                _previewTextBox.FontStyle = FontStyles.Normal;
                _previewTextBox.FontStretch = FontStretches.Normal;
                _fontMetaText.Text = previewDocumentFont == null
                    ? "选择字体后预览"
                    : previewDocumentFont.DisplayFamily;
            }

            RefreshPreviewEditorVisibility();
        }

        private void RefreshFontActionState()
        {
            _applySelectionButton.IsEnabled = _selectedFont != null;
            RefreshPreviewActionState();
        }

        private void RefreshPreviewActionState()
        {
            _previewEditButton.SetResourceReference(Control.ForegroundProperty, _isPreviewEditMode ? "MoyuAccentPrimary" : "MoyuTextTertiary");
            if (_isReadingSelectionPreview)
            {
                _previewSelectionButton.SetResourceReference(Control.BackgroundProperty, "MoyuAccentPrimarySoft");
                _previewSelectionButton.SetResourceReference(Control.ForegroundProperty, "MoyuAccentPrimary");
            }
            else
            {
                _previewSelectionButton.ClearValue(Control.BackgroundProperty);
                _previewSelectionButton.ClearValue(Control.ForegroundProperty);
            }

            RefreshPreviewEditorVisibility();
        }

        private void RefreshSourceSegmentButtons()
        {
            for (var index = 0; index < _sourceSegmentButtons.Length; index++)
            {
                ApplySourceSegmentButtonState(_sourceSegmentButtons[index], index == _sourceIndex);
            }
        }

        private static void ApplySourceSegmentButtonState(Button button, bool active)
        {
            button.SetResourceReference(Control.ForegroundProperty, active ? "MoyuTextPrimary" : "MoyuTextTertiary");
            button.SetResourceReference(Control.BackgroundProperty, active ? "MoyuBgElevated" : "MoyuTransparentBrush");
        }

        private void SetFontListStyleMode(bool useFontPreviewStyle)
        {
            if (_useFontPreviewStyle == useFontPreviewStyle)
            {
                return;
            }

            _useFontPreviewStyle = useFontPreviewStyle;
            RefreshFontListStyleModeButtons();
            FontListStyleModeChanged?.Invoke();
        }

        private void RefreshFontListStyleModeButtons()
        {
            ApplyFontListStyleModeButtonState(_plainFontListModeButton, !_useFontPreviewStyle);
            ApplyFontListStyleModeButtonState(_styledFontListModeButton, _useFontPreviewStyle);
        }

        private static void ApplyFontListStyleModeButtonState(Button button, bool active)
        {
            button.SetResourceReference(Control.ForegroundProperty, active ? "MoyuTextPrimary" : "MoyuTextTertiary");
            button.SetResourceReference(Control.BackgroundProperty, active ? "MoyuBgElevated" : "MoyuTransparentBrush");
        }

        private void RefreshPreviewEditorVisibility()
        {
            _previewTextBox.Visibility = _isPreviewEditMode ? Visibility.Visible : Visibility.Collapsed;
            _largePreviewText.Visibility = _isPreviewEditMode ? Visibility.Collapsed : Visibility.Visible;
            _previewTextBox.IsReadOnly = !_isPreviewEditMode;
            _previewTextBox.IsEnabled = true;
            if (_isPreviewEditMode)
            {
                _previewTextBox.Background = Brushes.Transparent;
                _previewTextBox.BorderBrush = Brushes.Transparent;
            }
            else
            {
                _previewTextBox.Background = Brushes.Transparent;
                _previewTextBox.BorderBrush = Brushes.Transparent;
            }
        }

        private void TogglePreviewEditMode()
        {
            _isPreviewEditMode = !_isPreviewEditMode;
            if (_isPreviewEditMode)
            {
                _selectionPreviewText = null;
                SetPreviewEditorText(_manualPreviewText);
            }

            RefreshPreviewActionState();
            RefreshPreview();
            if (_isPreviewEditMode)
            {
                _previewTextBox.Focus();
                Keyboard.Focus(_previewTextBox);
                _previewTextBox.CaretIndex = _previewTextBox.Text.Length;
            }
        }

        private void ReadSelectionTextOnce()
        {
            _isPreviewEditMode = false;
            RefreshPreviewActionState();
            _ = ReadSelectionTextAsync();
        }

        private void OnPanelUnloaded(object sender, RoutedEventArgs e)
        {
            Unloaded -= OnPanelUnloaded;
        }

        private string GetPreviewRenderText()
        {
            var text = GetPreviewText().Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (text.Length <= PreviewVisualTextLimit)
            {
                return text;
            }

            return text.Substring(0, PreviewVisualTextLimit);
        }

        private void SelectFontByKey(string? key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            foreach (var item in _fontListBox.Items.OfType<FontItem>())
            {
                if (string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    _fontListBox.SelectedItem = item;
                    break;
                }
            }
        }

        private void SelectDocumentFont(string? family)
        {
            if (string.IsNullOrWhiteSpace(family))
            {
                return;
            }

            foreach (var item in _fontListBox.Items.OfType<DocumentFontItem>())
            {
                if (string.Equals(item.Family, family, StringComparison.OrdinalIgnoreCase))
                {
                    _fontListBox.SelectedItem = item;
                    break;
                }
            }
        }

        private FontItem? GetSelectedFontItem()
        {
            return _fontListBox.SelectedItem as FontItem;
        }

        private IReadOnlyList<FontItem> GetSelectedFontItems()
        {
            return _fontListBox.SelectedItems
                .OfType<FontItem>()
                .GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
        }

        private IReadOnlyList<FontItem> GetFontMenuSelection(FontItem fallback)
        {
            var selected = GetSelectedFontItems();
            return selected.Count == 0 ? new[] { fallback } : selected;
        }

        private DocumentFontItem? GetSelectedDocumentFontItem()
        {
            return _fontListBox.SelectedItem as DocumentFontItem;
        }

        private IReadOnlyList<DocumentFontItem> GetSelectedDocumentFontItems()
        {
            return _fontListBox.SelectedItems
                .OfType<DocumentFontItem>()
                .GroupBy(item => item.Family, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
        }

        private IReadOnlyList<DocumentFontItem> GetDocumentFontMenuSelection(DocumentFontItem fallback)
        {
            var selected = GetSelectedDocumentFontItems();
            return selected.Count == 0 ? new[] { fallback } : selected;
        }

        private FontItem ResolveFontItem(string family)
        {
            var displayFamily = ToDisplayFontName(family);
            return _allFonts.FirstOrDefault(item =>
                    string.Equals(item.Family, family, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Family, displayFamily, StringComparison.OrdinalIgnoreCase))
                ?? new FontItem(displayFamily, displayFamily, displayFamily, BuildFontSearchText(displayFamily, displayFamily));
        }

        private FontItem? ResolveFontItemOrNull(string family)
        {
            var displayFamily = ToDisplayFontName(family);
            return _allFonts.FirstOrDefault(item =>
                string.Equals(item.Family, family, StringComparison.OrdinalIgnoreCase)
                || string.Equals(item.Family, displayFamily, StringComparison.OrdinalIgnoreCase));
        }

        private void ToggleFavorite(string family)
        {
            if (!_favoriteFonts.Add(family))
            {
                _favoriteFonts.Remove(family);
            }

            SaveLocalFontState();
            RefreshFontList();
            RefreshPreview();
        }

        private void ToggleFavorite(IReadOnlyList<FontItem> fonts)
        {
            var families = fonts
                .Select(item => item.Family)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (families.Count == 0)
            {
                return;
            }

            var removeAll = families.All(family => _favoriteFonts.Contains(family));
            foreach (var family in families)
            {
                if (removeAll)
                {
                    _favoriteFonts.Remove(family);
                }
                else
                {
                    _favoriteFonts.Add(family);
                }
            }

            SaveLocalFontState();
            RefreshFontList();
            RefreshPreview();
        }

        private string GetFavoriteMenuText(FontItem font)
        {
            var fonts = GetFontMenuSelection(font);
            return fonts.All(item => _favoriteFonts.Contains(item.Family)) ? "取消收藏" : "添加收藏";
        }

        private void RememberRecentFont(string family)
        {
            _recentFonts.RemoveAll(item => string.Equals(item, family, StringComparison.OrdinalIgnoreCase));
            _recentFonts.Insert(0, family);
            if (_recentFonts.Count > RecentListLimit)
            {
                _recentFonts.RemoveRange(RecentListLimit, _recentFonts.Count - RecentListLimit);
            }

            SaveLocalFontState();
            RefreshFontList();
        }

        private void LoadLocalFontState()
        {
            foreach (var family in _config.FontManager.FavoriteFontFamilies.Where(item => !string.IsNullOrWhiteSpace(item)))
            {
                _favoriteFonts.Add(family);
            }

            _recentFonts.Clear();
            _recentFonts.AddRange(_config.FontManager.RecentFontFamilies.Where(item => !string.IsNullOrWhiteSpace(item)));
            _filterTags.Clear();
            _filterTags.AddRange(_config.FontManager.FilterTags.Where(item => !string.IsNullOrWhiteSpace(item)));
            if (_filterTags.Count == 0)
            {
                _filterTags.Add("全部");
            }
        }

        private void SaveLocalFontState()
        {
            _config.FontManager.FavoriteFontFamilies = _favoriteFonts.OrderBy(item => item, StringComparer.CurrentCultureIgnoreCase).ToList();
            _config.FontManager.RecentFontFamilies = _recentFonts.ToList();
            _config.FontManager.FilterTags = _filterTags
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _config.FontManager.PreviewText = NormalizeManualPreviewText(_manualPreviewText);
            _configStore.Save(_config);
        }

        private void SetStatus(string message, NativeToolStatusKind kind)
        {
            StatusRequested?.Invoke(message, kind);
        }

        private void SetButtonsEnabled(bool enabled)
        {
            _fontListBox.IsEnabled = enabled;
            _applySelectionButton.IsEnabled = enabled;
        }

        private string GetPreviewText()
        {
            var selectionText = _selectionPreviewText;
            if (selectionText != null && !string.IsNullOrWhiteSpace(selectionText))
            {
                return selectionText.Trim();
            }

            return NormalizeManualPreviewText(_manualPreviewText);
        }

        private static string NormalizeManualPreviewText(string value)
        {
            var text = (value ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text)
                || string.Equals(text, "Moyu.Cdr 字体预览123 ABC", StringComparison.Ordinal)
                || string.Equals(text, "Moyu.Cdr 字体预览 123 ABC", StringComparison.Ordinal)
                || text.IndexOf("瀛椾綋", StringComparison.Ordinal) >= 0
                || text.IndexOf("棰勮", StringComparison.Ordinal) >= 0)
            {
                return DefaultPreviewText;
            }

            return text;
        }

        private void SetPreviewEditorText(string text)
        {
            _isUpdatingPreviewTextBox = true;
            try
            {
                _previewTextBox.Text = NormalizeManualPreviewText(text);
            }
            finally
            {
                _isUpdatingPreviewTextBox = false;
            }
        }

        private static bool MatchesFontQuery(FontItem item, string query)
        {
            return MatchesSearchText(item.SearchText, query);
        }

        private static bool MatchesFontQuery(FontItem item, IReadOnlyCollection<string> needles)
        {
            if (needles.Count == 0)
            {
                return true;
            }

            return needles.Any(needle => item.SearchTokens.Any(token => token.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static bool MatchesSearchText(string searchText, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return true;
            }

            var searchTokens = SplitSearchTokens(searchText);
            return BuildQueryNeedles(query)
                .Any(needle => searchTokens.Any(token => token.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        private static IEnumerable<string> BuildQueryNeedles(string query)
        {
            var normalized = NormalizeSearchText(query);
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                yield return normalized;
            }

            foreach (var alias in GetChineseFontAliases(normalized))
            {
                var normalizedAlias = NormalizeSearchText(alias);
                if (!string.IsNullOrWhiteSpace(normalizedAlias))
                {
                    yield return normalizedAlias;
                }
            }
        }

        private static string BuildFontSearchText(string family, string displayName, string styleName = "")
        {
            var parts = new List<string>
            {
                family,
                displayName,
                styleName
            };
            parts.AddRange(GetChineseFontAliases(family));
            parts.AddRange(GetChineseFontAliases(displayName));
            parts.AddRange(GetChineseFontAliases(styleName));
            parts.AddRange(BuildChineseCharacterSearchParts(family));
            parts.AddRange(BuildChineseCharacterSearchParts(displayName));
            parts.AddRange(BuildChineseCharacterSearchParts(styleName));
            parts.AddRange(BuildPinyinSearchParts(family));
            parts.AddRange(BuildPinyinSearchParts(displayName));
            parts.AddRange(BuildPinyinSearchParts(styleName));
            return string.Join(
                "|",
                parts
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Select(NormalizeSearchText)
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Distinct(StringComparer.OrdinalIgnoreCase));
        }

        private static IReadOnlyList<string> SplitSearchTokens(string searchText)
        {
            return (searchText ?? string.Empty)
                .Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(NormalizeSearchText)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .ToArray();
        }

        private static string NormalizeSearchText(string value)
        {
            return new string((value ?? string.Empty)
                .Trim()
                .ToLower(CultureInfo.CurrentCulture)
                .Where(ch => !char.IsWhiteSpace(ch) && ch != '-' && ch != '_' && ch != '.')
                .ToArray());
        }

        private static IEnumerable<string> GetChineseFontAliases(string value)
        {
            yield break;
        }

        private static IEnumerable<string> BuildChineseCharacterSearchParts(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                yield break;
            }

            foreach (var ch in value)
            {
                if (!IsChineseCharacter(ch))
                {
                    continue;
                }

                yield return ch.ToString();
                var pinyin = GetCommonPinyin(ch);
                if (!string.IsNullOrWhiteSpace(pinyin))
                {
                    yield return pinyin;
                    yield return pinyin[0].ToString();
                }
            }
        }

        private static bool IsChineseCharacter(char ch)
        {
            return ch >= '\u4e00' && ch <= '\u9fff';
        }

        private static IReadOnlyList<FontItem> ParseAvailableFonts(JToken? fontsPayload)
        {
            var fonts = new List<FontItem>();
            foreach (var token in fontsPayload as JArray ?? new JArray())
            {
                var family = (token.Value<string>("family") ?? string.Empty).Trim();
                var displayName = (token.Value<string>("displayName") ?? family).Trim();
                var styleName = (token.Value<string>("styleName") ?? string.Empty).Trim();
                var targetFont = string.IsNullOrWhiteSpace(displayName) ? family : displayName;
                if (string.IsNullOrWhiteSpace(targetFont))
                {
                    continue;
                }

                fonts.Add(new FontItem(
                    string.IsNullOrWhiteSpace(family) ? targetFont : family,
                    targetFont,
                    targetFont,
                    BuildFontSearchText(family, targetFont, styleName),
                    targetFont,
                    FontWeights.Normal,
                    FontStyles.Normal,
                    FontStretches.Normal,
                    "cdr|" + NormalizeSearchText(targetFont),
                    styleName));
            }

            return fonts;
        }

        private static IEnumerable<string> BuildPinyinSearchParts(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                yield break;
            }

            var full = new List<string>();
            var initials = new List<char>();
            foreach (var ch in value)
            {
                var pinyin = GetCommonPinyin(ch);
                if (string.IsNullOrWhiteSpace(pinyin))
                {
                    continue;
                }

                full.Add(pinyin);
                initials.Add(pinyin[0]);
            }

            if (full.Count == 0)
            {
                yield break;
            }

            yield return string.Concat(full);
            yield return new string(initials.ToArray());
        }

        private static string GetCommonPinyin(char ch)
        {
            switch (ch)
            {
                case '微': return "wei";
                case '软': return "ruan";
                case '雅': return "ya";
                case '黑': return "hei";
                case '宋': return "song";
                case '体': return "ti";
                case '飞': return "fei";
                case '岩': return "yan";
                case '楷': return "kai";
                case '仿': return "fang";
                case '圆': return "yuan";
                case '幼': return "you";
                case '等': return "deng";
                case '线': return "xian";
                case '隶': return "li";
                case '书': return "shu";
                case '行': return "xing";
                case '手': return "shou";
                case '写': return "xie";
                case '法': return "fa";
                case '标': return "biao";
                case '题': return "ti";
                case '方': return "fang";
                case '正': return "zheng";
                case '兰': return "lan";
                case '亭': return "ting";
                case '清': return "qing";
                case '刻': return "ke";
                case '本': return "ben";
                case '末': return "mo";
                case '简': return "jian";
                case '繁': return "fan";
                case '华': return "hua";
                case '文': return "wen";
                case '新': return "xin";
                case '魏': return "wei";
                case '启': return "qi";
                case '明': return "ming";
                case '思': return "si";
                case '源': return "yuan";
                case '苹': return "ping";
                case '平': return "ping";
                case '汉': return "han";
                case '仪': return "yi";
                case '造': return "zao";
                case '字': return "zi";
                case '库': return "ku";
                case '粗': return "cu";
                case '细': return "xi";
                case '中': return "zhong";
                case '轻': return "qing";
                case '重': return "zhong";
                case '斜': return "xie";
                case '窄': return "zhai";
                case '宽': return "kuan";
                case '常': return "chang";
                case '规': return "gui";
                default: return string.Empty;
            }
        }

        private static string GetLocalizedFamilyName(FontFamily family)
        {
            return GetLocalizedName(family.FamilyNames, family.Source);
        }

        private static string GetLocalizedName(LanguageSpecificStringDictionary names, string fallback)
        {
            foreach (var language in new[] { "zh-cn", "zh-hans", "zh", CultureInfo.CurrentUICulture.IetfLanguageTag, "en-us", "en" })
            {
                if (names.TryGetValue(XmlLanguage.GetLanguage(language), out var value) && !string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            foreach (var value in names.Values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            return fallback;
        }

        private static string GetLocalizedName(IDictionary<CultureInfo, string> names, string fallback)
        {
            foreach (var culture in new[]
                     {
                         new CultureInfo("zh-CN"),
                         new CultureInfo("zh-Hans"),
                         new CultureInfo("zh"),
                         CultureInfo.CurrentUICulture,
                         new CultureInfo("en-US"),
                         new CultureInfo("en")
                     })
            {
                if (names.TryGetValue(culture, out var value) && !string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            foreach (var value in names.Values)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }
            }

            return fallback;
        }

        private static bool IsAllFilterTag(string tag)
        {
            return string.IsNullOrWhiteSpace(tag) || string.Equals(tag, "全部", StringComparison.OrdinalIgnoreCase);
        }

        private static string CreateFontItemKey(
            string family,
            string targetFont,
            FontWeight weight,
            FontStyle style,
            FontStretch stretch)
        {
            return string.Join(
                "|",
                NormalizeSearchText(family),
                NormalizeSearchText(targetFont),
                weight.ToOpenTypeWeight().ToString(CultureInfo.InvariantCulture),
                style.ToString(),
                stretch.ToString());
        }

        private ContextMenu CreateFontContextMenu(FontItem font)
        {
            var menu = MoyuContextMenu.Create();
            void Rebuild()
            {
                menu.Items.Clear();
                var selectedFonts = GetFontMenuSelection(font);
                if (selectedFonts.Count <= 1)
                {
                    menu.Items.Add(CreateMenuItem("应用到选中", "Text", () =>
                    {
                        _selectedFont = font;
                        SelectFontByKey(font.Key);
                        _ = ApplyFontItemToSelectionAsync(font);
                    }));
                }

                menu.Items.Add(MoyuContextMenu.CreateMenuItem("复制字体名称", "Copy", () => CopyFontNames(font)));
                menu.Items.Add(MoyuContextMenu.CreateMenuItem(GetFavoriteMenuText(font), "Favorite", () => ToggleFavorite(selectedFonts)));
            }

            Rebuild();
            menu.Opened += (sender, args) => Rebuild();
            return menu;
        }

        private ContextMenu CreateDocumentFontContextMenu(DocumentFontItem font)
        {
            var menu = MoyuContextMenu.Create();
            menu.Items.Add(MoyuContextMenu.CreateMenuItem("复制字体名称", "Copy", () => CopyDocumentFontNames(font)));
            return menu;
        }

        private static MenuItem CreateMenuItem(string text, string iconName, Action action)
        {
            return MoyuContextMenu.CreateMenuItem(text, iconName, action);
        }

        private static void CopyFontName(FontItem font)
        {
            var name = GetClipboardFontName(font);
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            Clipboard.SetText(name);
        }

        private void CopyFontNames(FontItem font)
        {
            var names = GetFontMenuSelection(font)
                .Select(GetClipboardFontName)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (names.Count == 0)
            {
                return;
            }

            if (names.Count == 1)
            {
                Clipboard.SetText(names[0]);
                return;
            }

            Clipboard.SetText(string.Join(System.Environment.NewLine, names));
        }

        private void CopyDocumentFontNames(DocumentFontItem font)
        {
            var names = GetDocumentFontMenuSelection(font)
                .Select(item => item.DisplayFamily)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (names.Count == 0)
            {
                return;
            }

            Clipboard.SetText(names.Count == 1 ? names[0] : string.Join(System.Environment.NewLine, names));
        }

        private static string GetClipboardFontName(FontItem font)
        {
            return string.IsNullOrWhiteSpace(font.DisplayName) ? font.TargetFont : font.DisplayName;
        }

        private static Border CreateCard(UIElement content, Thickness padding)
        {
            var card = new Border
            {
                Padding = padding,
                Child = content
            };
            card.SetResourceReference(StyleProperty, "MoyuPanelCard");
            return card;
        }

        private static Border CreateInspectorSurface(UIElement content, Thickness padding)
        {
            return CreateCard(content, padding);
        }

        private static Grid CreateInspectorHeader(string text, string? iconName)
        {
            var header = new Grid { Height = 24 };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(CreateTitleContent(text, iconName));
            return header;
        }

        private static Border CreateInspectorDivider()
        {
            var divider = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 9, 0, 8),
                Opacity = 0.72
            };
            divider.SetResourceReference(BackgroundProperty, "MoyuBorderDefault");
            return divider;
        }

        private static UIElement CreateTitleContent(string text, string? iconName)
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var resolvedIconName = iconName;
            if (!string.IsNullOrWhiteSpace(resolvedIconName))
            {
                stack.Children.Add(NativeIconPark.Create(resolvedIconName!, 14, "MoyuTextPrimary", new Thickness(0, 0, 6, 0)));
            }

            var title = new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            stack.Children.Add(title);
            return stack;
        }

        private Grid CreatePreviewMetaRow()
        {
            var row = new Grid
            {
                Height = 22,
                Margin = new Thickness(2, 5, 0, 0)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _fontMetaText.Margin = new Thickness(0);
            _fontMetaText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_fontMetaText, 0);
            row.Children.Add(_fontMetaText);

            var smaller = CreateFontSizeEndpointLabel("A-");
            Grid.SetColumn(smaller, 1);
            row.Children.Add(smaller);

            _previewFontSizeSlider.Margin = new Thickness(6, 0, 6, 0);
            Grid.SetColumn(_previewFontSizeSlider, 2);
            row.Children.Add(_previewFontSizeSlider);

            var larger = CreateFontSizeEndpointLabel("A+");
            Grid.SetColumn(larger, 3);
            row.Children.Add(larger);

            return row;
        }

        private static TextBlock CreateFontSizeEndpointLabel(string text)
        {
            var label = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (string.Equals(text, "A+", StringComparison.Ordinal))
            {
                label.Inlines.Add(new Run("A") { FontSize = 13 });
                label.Inlines.Add(new Run("+") { FontSize = 11 });
            }
            else
            {
                label.Inlines.Add(new Run("A") { FontSize = 11 });
                label.Inlines.Add(new Run("-") { FontSize = 11 });
            }

            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            return label;
        }

        private Slider CreatePreviewFontSizeSlider()
        {
            var slider = new Slider
            {
                Minimum = 0,
                Maximum = PreviewFontSizeSteps.Length - 1,
                Value = PreviewFontSizeDefaultStep,
                Width = 106,
                Height = 18,
                SmallChange = 1,
                LargeChange = 1,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                TickPlacement = System.Windows.Controls.Primitives.TickPlacement.TopLeft,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Arrow
            };
            slider.SetResourceReference(FrameworkElement.StyleProperty, "MoyuCompactSlider");
            slider.ValueChanged += (sender, args) => ApplyPreviewFontSizeStep(args.NewValue);
            return slider;
        }

        private void ApplyPreviewFontSizeStep(double value, bool animate = true)
        {
            var step = Math.Max(0, Math.Min(PreviewFontSizeSteps.Length - 1, (int)Math.Round(value, MidpointRounding.AwayFromZero)));
            var fontSize = PreviewFontSizeSteps[step];
            var lineHeight = Math.Min(PreviewAreaHeight, Math.Round(fontSize + 8, MidpointRounding.AwayFromZero));
            if (!animate)
            {
                _largePreviewText.FontSize = fontSize;
                _largePreviewText.LineHeight = lineHeight;
                _previewTextBox.FontSize = fontSize;
                return;
            }

            AnimateDouble(_largePreviewText, TextElement.FontSizeProperty, fontSize);
            AnimateDouble(_largePreviewText, TextBlock.LineHeightProperty, lineHeight);
        }

        private static void AnimateDouble(FrameworkElement target, DependencyProperty property, double value)
        {
            var animation = new DoubleAnimation
            {
                To = value,
                Duration = TimeSpan.FromMilliseconds(120),
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            };
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private static TextBlock CreatePreviewText()
        {
            var text = new TextBlock
            {
                MaxHeight = PreviewAreaHeight,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontSize = PreviewFontSizeDefault,
                LineHeight = PreviewFontSizeDefault + 8,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return text;
        }

        private Grid CreatePreviewHost()
        {
            var host = new Grid
            {
                Margin = new Thickness(0, 6, 0, 0),
                Height = PreviewAreaHeight,
                MinHeight = PreviewAreaHeight
            };
            var background = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 0, 8, 0),
                SnapsToDevicePixels = true
            };
            background.SetResourceReference(Border.BackgroundProperty, "MoyuControlBg");
            host.Children.Add(background);

            var outline = new Rectangle
            {
                RadiusX = 8,
                RadiusY = 8,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 3, 3 },
                StrokeDashCap = PenLineCap.Round,
                SnapsToDevicePixels = true,
                IsHitTestVisible = false
            };
            outline.SetResourceReference(Shape.StrokeProperty, "MoyuBorderDefault");
            host.Children.Add(outline);

            var content = new Grid
            {
                Margin = new Thickness(8, 0, 8, 0)
            };
            content.Children.Add(_largePreviewText);
            content.Children.Add(_previewTextBox);
            host.Children.Add(content);
            RefreshPreviewEditorVisibility();
            return host;
        }

        private static TextBox CreatePreviewEditorTextBox(string text)
        {
            var editor = new TextBox
            {
                Text = text,
                Height = PreviewAreaHeight,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                FontSize = PreviewEditorFontSize,
                AcceptsReturn = false,
                AcceptsTab = false
            };
            editor.SetResourceReference(Control.ForegroundProperty, "MoyuTextPrimary");
            editor.SetResourceReference(Control.BorderBrushProperty, "MoyuControlBorder");
            editor.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            MoyuRoundedCaret.SetIsEnabled(editor, true);
            MoyuRoundedCaret.SetWidth(editor, 2);
            return editor;
        }

        private static TextBlock CreateMutedText(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            return block;
        }

        private static Button CreateActionButton(string text, Func<Task> action, bool primary)
        {
            var button = new Button
            {
                Content = text,
                Height = CompactControlSize,
                MinWidth = 86,
                Margin = new Thickness(8, 0, 0, 0)
            };
            button.SetResourceReference(StyleProperty, primary ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
            button.Click += async (sender, args) => await action().ConfigureAwait(true);
            return button;
        }

        private static Button CreateIconActionButton(string tooltip, string iconName, Action action)
        {
            var icon = NativeIconPark.CreateBound(iconName, 14);
            icon.IsHitTestVisible = false;
            var button = new Button
            {
                Content = icon,
                Width = CompactControlSize,
                Height = CompactControlSize,
                ToolTip = tooltip,
                Focusable = false
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private static Button CreateListModeSegmentButton(string tooltip, string iconName, Action action)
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

        private Button CreateSourceSegmentButton(string text, int index)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var button = new Button
            {
                Content = label,
                Width = 42,
                Height = 24,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                ToolTip = text,
                Focusable = false
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            button.Click += (sender, args) => SetSourceIndex(index);
            return button;
        }

        private static Button CreateBareIconActionButton(string tooltip, string iconName, Action action, bool accentHover = false)
        {
            var icon = NativeIconPark.CreateBound(iconName, 15);
            icon.IsHitTestVisible = false;
            var button = new Button
            {
                Content = icon,
                Width = 24,
                Height = 24,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                ToolTip = tooltip,
                Focusable = false
            };
            button.Style = CreateBareIconButtonStyle(accentHover);
            button.Click += (sender, args) => action();
            return button;
        }

        private static Button CreateToolbarIconActionButton(string tooltip, string iconName, Action action)
        {
            var icon = NativeIconPark.CreateBound(iconName, 15);
            icon.IsHitTestVisible = false;
            var button = new Button
            {
                Content = icon,
                Width = CompactControlSize,
                Height = CompactControlSize,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(1),
                ToolTip = tooltip,
                Focusable = false
            };
            button.Style = CreateToolbarIconButtonStyle();
            button.Click += (sender, args) => action();
            return button;
        }

        private static Style CreateToolbarIconButtonStyle()
        {
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("MoyuControlBg")));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("MoyuControlBorder")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("MoyuTextTertiary")));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateToolbarIconButtonTemplate()));

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("MoyuBgHover")));
            hover.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("MoyuBorderHover")));
            style.Triggers.Add(hover);

            var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("MoyuBgInset")));
            pressed.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("MoyuInputBorderFocus")));
            style.Triggers.Add(pressed);
            return style;
        }

        private static ControlTemplate CreateToolbarIconButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            root.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            root.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            root.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            root.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(presenter);
            template.VisualTree = root;
            return template;
        }

        private static Style CreateBareIconButtonStyle(bool accentHover)
        {
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("MoyuTextTertiary")));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateBareIconButtonTemplate()));

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(
                Control.BackgroundProperty,
                new DynamicResourceExtension("MoyuBgHover")));
            style.Triggers.Add(hover);

            var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(
                Control.BackgroundProperty,
                new DynamicResourceExtension(accentHover ? "MoyuAccentPrimarySoft" : "MoyuBgHover")));
            if (accentHover)
            {
                pressed.Setters.Add(new Setter(
                    Control.ForegroundProperty,
                    new DynamicResourceExtension("MoyuAccentPrimary")));
            }

            style.Triggers.Add(pressed);
            return style;
        }

        private static ControlTemplate CreateBareIconButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            root.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            root.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(presenter);
            template.VisualTree = root;
            return template;
        }

        private static Button CreateTextIconButton(string text, string iconName, Action action)
        {
            var icon = NativeIconPark.CreateBound(iconName, 13, new Thickness(0, 0, 5, 0));
            icon.IsHitTestVisible = false;
            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(icon);
            var label = new TextBlock
            {
                Text = text,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(label);

            var button = new Button
            {
                Content = stack,
                Height = CompactControlSize,
                Padding = new Thickness(10, 0, 10, 0),
                Focusable = false
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private static T? FindAncestor<T>(DependencyObject? source)
            where T : DependencyObject
        {
            while (source != null)
            {
                if (source is T target)
                {
                    return target;
                }

                var parent = VisualTreeHelper.GetParent(source);
                if (parent == null && source is FrameworkElement element)
                {
                    parent = element.Parent;
                }

                source = parent;
            }

            return null;
        }

        private sealed class FontListRow : Grid
        {
            private readonly TextBlock _familyText;
            private readonly Button _favoriteButton;
            private FontManagerPanel? _panel;

            public FontListRow()
            {
                Height = FontListRowHeight;
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                _familyText = new TextBlock
                {
                    FontSize = 15,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                _familyText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
                Children.Add(_familyText);

                _favoriteButton = CreateBareIconActionButton("收藏", "Favorite", ToggleFavoriteFromRow);
                _favoriteButton.Width = 24;
                _favoriteButton.Height = 24;
                Grid.SetColumn(_favoriteButton, 1);
                Children.Add(_favoriteButton);

                DataContextChanged += (sender, args) => Refresh();
                Loaded += OnLoaded;
                Unloaded += OnUnloaded;
            }

            private void OnLoaded(object sender, RoutedEventArgs args)
            {
                OnUnloaded(sender, args);
                _panel = FindAncestor<FontManagerPanel>(this);
                if (_panel != null)
                {
                    _panel.FontListStyleModeChanged += Refresh;
                }

                Refresh();
            }

            private void OnUnloaded(object sender, RoutedEventArgs args)
            {
                if (_panel != null)
                {
                    _panel.FontListStyleModeChanged -= Refresh;
                    _panel = null;
                }
            }

            private void Refresh()
            {
                if (DataContext is not FontItem font)
                {
                    _familyText.Text = string.Empty;
                    _favoriteButton.IsEnabled = false;
                    return;
                }

                _familyText.Text = font.DisplayName;
                if ((_panel?.UseFontPreviewStyle ?? true))
                {
                    _familyText.FontFamily = font.FontFamily;
                    _familyText.FontWeight = font.Weight;
                    _familyText.FontStyle = font.Style;
                    _familyText.FontStretch = font.Stretch;
                }
                else
                {
                    _familyText.FontFamily = new FontFamily("Microsoft YaHei UI");
                    _familyText.FontWeight = FontWeights.Normal;
                    _familyText.FontStyle = FontStyles.Normal;
                    _familyText.FontStretch = FontStretches.Normal;
                }

                _favoriteButton.IsEnabled = true;
                _favoriteButton.ToolTip = font.IsFavorite ? "取消收藏" : "收藏";
                _favoriteButton.SetResourceReference(
                    Control.ForegroundProperty,
                    font.IsFavorite ? "MoyuAccentPrimary" : "MoyuTextTertiary");
            }

            private void ToggleFavoriteFromRow()
            {
                if (DataContext is not FontItem font)
                {
                    return;
                }

                FindAncestor<FontManagerPanel>(this)?.ToggleFavorite(font.Family);
            }
        }

        private sealed class DocumentFontRow : Grid
        {
            private readonly TextBlock _familyText;
            private readonly TextBlock _metaText;
            private FontManagerPanel? _panel;

            public DocumentFontRow()
            {
                Height = DocumentListRowHeight;
                ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                _familyText = new TextBlock
                {
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                _familyText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
                Children.Add(_familyText);

                _metaText = new TextBlock
                {
                    FontSize = 12,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                _metaText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
                Grid.SetColumn(_metaText, 1);
                Children.Add(_metaText);

                DataContextChanged += (sender, args) => Refresh();
                Loaded += OnLoaded;
                Unloaded += OnUnloaded;
            }

            private void OnLoaded(object sender, RoutedEventArgs args)
            {
                OnUnloaded(sender, args);
                _panel = FindAncestor<FontManagerPanel>(this);
                if (_panel != null)
                {
                    _panel.FontListStyleModeChanged += Refresh;
                }

                Refresh();
            }

            private void OnUnloaded(object sender, RoutedEventArgs args)
            {
                if (_panel != null)
                {
                    _panel.FontListStyleModeChanged -= Refresh;
                    _panel = null;
                }
            }

            private void Refresh()
            {
                if (DataContext is not DocumentFontItem item)
                {
                    _familyText.Text = string.Empty;
                    _metaText.Text = string.Empty;
                    return;
                }

                _familyText.Text = item.DisplayFamily;
                var previewFont = (_panel?.UseFontPreviewStyle ?? true)
                    ? _panel?.ResolveFontItemOrNull(item.Family)
                    : null;
                if (previewFont != null)
                {
                    _familyText.FontFamily = previewFont.FontFamily;
                    _familyText.FontWeight = previewFont.Weight;
                    _familyText.FontStyle = previewFont.Style;
                    _familyText.FontStretch = previewFont.Stretch;
                }
                else
                {
                    _familyText.FontFamily = new FontFamily("Microsoft YaHei UI");
                    _familyText.FontWeight = FontWeights.Normal;
                    _familyText.FontStyle = FontStyles.Normal;
                    _familyText.FontStretch = FontStretches.Normal;
                }

                _metaText.Text = item.Count.ToString(CultureInfo.InvariantCulture) + "处";
            }
        }

        private sealed class FontItem
        {
            private FontFamily? _fontFamily;

            public FontItem(string family, string displayName, string fontFamilyName, string searchText)
                : this(
                    family,
                    displayName,
                    fontFamilyName,
                    searchText,
                    family,
                    FontWeights.Normal,
                    FontStyles.Normal,
                    FontStretches.Normal,
                    CreateFontItemKey(family, family, FontWeights.Normal, FontStyles.Normal, FontStretches.Normal),
                    string.Empty)
            {
            }

            public FontItem(
                string family,
                string displayName,
                string fontFamilyName,
                string searchText,
                string targetFont,
                FontWeight weight,
                FontStyle style,
                FontStretch stretch)
                : this(
                    family,
                    displayName,
                    fontFamilyName,
                    searchText,
                    targetFont,
                    weight,
                    style,
                    stretch,
                    CreateFontItemKey(family, targetFont, weight, style, stretch),
                    string.Empty)
            {
            }

            public FontItem(
                string family,
                string displayName,
                string fontFamilyName,
                string searchText,
                string targetFont,
                FontWeight weight,
                FontStyle style,
                FontStretch stretch,
                string key,
                string styleName = "")
            {
                Family = family;
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? family : displayName;
                FontFamilyName = string.IsNullOrWhiteSpace(fontFamilyName) ? DisplayName : fontFamilyName;
                SearchText = searchText;
                SearchTokens = SplitSearchTokens(searchText);
                TargetFont = string.IsNullOrWhiteSpace(targetFont) ? family : targetFont;
                StyleName = styleName ?? string.Empty;
                Weight = weight;
                Style = style;
                Stretch = stretch;
                Key = string.IsNullOrWhiteSpace(key)
                    ? CreateFontItemKey(Family, TargetFont, Weight, Style, Stretch)
                    : key;
            }

            public string Key { get; }

            public string Family { get; }

            public string DisplayName { get; }

            public string FontFamilyName { get; }

            public FontFamily FontFamily => _fontFamily ??= new FontFamily(FontFamilyName);

            public string SearchText { get; }

            public IReadOnlyList<string> SearchTokens { get; }

            public string TargetFont { get; }

            public string StyleName { get; }

            public FontWeight Weight { get; }

            public FontStyle Style { get; }

            public FontStretch Stretch { get; }

            public bool IsFavorite { get; set; }
        }

        private sealed class DocumentFontItem
        {
            public DocumentFontItem(string family, int count, string pages)
            {
                Family = family;
                DisplayFamily = ToDisplayFontName(family);
                Count = count;
                Pages = pages;
            }

            public string Family { get; }
            public string DisplayFamily { get; }
            public int Count { get; }
            public string Pages { get; }
        }

        private static string ToDisplayFontName(string family)
        {
            var value = (family ?? string.Empty).Trim();
            return value.StartsWith("@", StringComparison.Ordinal) && value.Length > 1
                ? value.Substring(1)
                : value;
        }
    }
}
