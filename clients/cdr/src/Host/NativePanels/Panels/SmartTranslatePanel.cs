using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Moyu.Cdr.Bridge.DTO;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Host.NativePanels.Components;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Shared;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingBrushes = System.Drawing.Brushes;
using DrawingGraphics = System.Drawing.Graphics;
using DrawingRectangle = System.Drawing.Rectangle;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class SmartTranslatePanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolStatusPanel, INativeToolFooterPanel
    {
        private enum SmartTranslateBusyArea
        {
            None,
            Recognition,
            Translation
        }

        private const double PanelHeight = 500;
        private const double TypographyExpandedPanelHeight = 630;
        private const double CompactControlHeight = 28;
        private const int MaxInputLength = 12000;
        private static readonly LanguageItem[] Languages =
        {
            new LanguageItem("auto", "自动识别"),
            new LanguageItem("zh-Hans", "简体中文"),
            new LanguageItem("zh-Hant", "繁体中文"),
            new LanguageItem("en", "英文"),
            new LanguageItem("ja", "日语"),
            new LanguageItem("ko", "韩语"),
            new LanguageItem("ru", "俄语"),
            new LanguageItem("fr", "法语"),
            new LanguageItem("de", "德语"),
            new LanguageItem("th", "泰语"),
            new LanguageItem("id", "印尼语"),
            new LanguageItem("es", "西班牙语"),
            new LanguageItem("ar", "阿拉伯语"),
            new LanguageItem("pt", "葡萄牙语"),
            new LanguageItem("vi", "越南语"),
            new LanguageItem("ms", "马来语"),
            new LanguageItem("it", "意大利语"),
            new LanguageItem("tr", "土耳其语")
        };

        private readonly JsonPluginConfigStore _configStore = new JsonPluginConfigStore();
        private readonly PluginConfig _config;
        private readonly Button _quickModeButton;
        private readonly Button _polishModeButton;
        private readonly TextBlock _pointsText;
        private readonly TextBox _quickOutputTextBox;
        private readonly TextBox _quickSourceTextBox;
        private readonly TextBox _polishSourceTextBox;
        private readonly TextBox _followUpTextBox;
        private readonly StackPanel _polishResultStack;
        private readonly Button _sourceLanguageButton;
        private readonly Button _targetLanguageButton;
        private readonly Button _polishTargetLanguageButton;
        private readonly Button _quickSendButton;
        private readonly Button _sendButton;
        private readonly Button _captureButton;
        private readonly Border _writebackTargetButton;
        private readonly StackPanel _quickOutputActions;
        private readonly Grid _quickCardGrid;
        private readonly StackPanel _typographyPanel;
        private readonly Button _typographyToggleButton;
        private readonly TextBox _offsetXTextBox;
        private readonly TextBox _offsetYTextBox;
        private readonly Button _offsetXStepDownButton;
        private readonly Button _offsetXStepUpButton;
        private readonly Button _offsetYStepDownButton;
        private readonly Button _offsetYStepUpButton;
        private Border? _quickSourceLoadingOverlay;
        private Border? _quickTranslationLoadingOverlay;
        private Border? _ocrProgressOverlay;
        private Grid? _panelRoot;
        private Button? _typographyAiLayoutButton;
        private MoyuSegmentControl? _captureSegment;
        private MoyuSegmentControl? _writebackModeSegment;
        private ComboBox? _ocrFontCombo;
        private Button? _ocrRunButton;
        private bool _ocrFontLoadStarted;
        private FrameworkElement? _quickSourceBlock;
        private FrameworkElement? _quickOutputBlock;
        private Border? _quickDividerHost;
        private readonly Grid _quickInputGrid;
        private readonly Grid _polishInputGrid;
        private readonly UIElement _quickContentView;
        private readonly UIElement _polishContentView;
        private readonly List<TranslateCard> _cards = new List<TranslateCard>();
        private string _mode = "QuickTranslate";
        private string _quickViewMode = "Original";
        private string _sourceLanguage = "auto";
        private string _targetLanguage = "en";
        private bool _writebackUsesTranslation;
        private TextBlock? _writebackTargetLabel;
        private bool _typographyExpanded;
        private bool _typographyAiLayout = true;
        private int _writebackOffsetX;
        private int _writebackOffsetY;
        private bool _writebackDeleteOriginal;
        private string _typographyFontName = "Arial";
        private string _typographyFontSize = "12pt";
        private string _typographyColor = "#191919";
        private int _pointsUsed;
        private int _pointsTotal = 10;
        private bool _isExecuting;
        private bool _isRecognizing;
        private bool _isTranslating;
        private string _lastOcrLayoutText = string.Empty;
        private JArray? _lastOcrLayoutLines;
        private JObject? _lastOcrLayoutBounds;

        private TextBox ActiveSourceTextBox => _mode == "Polish" ? _polishSourceTextBox : _quickSourceTextBox;

        public SmartTranslatePanel()
        {
            _config = _configStore.Load();
            _mode = "QuickTranslate";
            _sourceLanguage = _config.SmartTranslate.SourceLanguage;
            _targetLanguage = _config.SmartTranslate.TargetLanguage;
            _typographyFontName = _config.SmartTranslate.OcrFontName;
            _typographyColor = _config.SmartTranslate.OcrTextColor;
            _writebackOffsetX = _config.SmartTranslate.OcrOffsetX;
            _writebackOffsetY = _config.SmartTranslate.OcrOffsetY;
            _writebackDeleteOriginal = _config.SmartTranslate.OcrDeleteOriginal;

            _quickModeButton = CreateModeButton("快速翻译", "QuickTranslate");
            _polishModeButton = CreateModeButton("AI润色", "Polish");
            _pointsText = CreateMutedText("积分: 0/10");
            _quickOutputTextBox = CreateReadOnlyOutputTextBox();
            _quickSourceTextBox = CreateLargeTextBox("输入需要翻译的内容...");
            _quickSourceTextBox.FontSize = 13;
            _quickSourceTextBox.TextChanged += (sender, args) => RefreshQuickOutputActions();
            _polishSourceTextBox = CreateLargeTextBox("输入需要润色的内容...");
            _followUpTextBox = CreateLargeTextBox("继续提问，输入修改意见");
            _polishResultStack = new StackPanel();
            _sourceLanguageButton = CreateLanguageButton(true);
            _targetLanguageButton = CreateLanguageButton(false);
            _polishTargetLanguageButton = CreateLanguageButton(false);
            _quickSendButton = CreateRoundIconButton("翻译", "Right", RunTranslateAsync);
            _sendButton = CreateRoundIconButton("发送", "Right", RunTranslateAsync);
            _captureButton = CreateInlineIconButton("截图获取", "ImageFiles", () => _ = CaptureSelectionAsync());
            _writebackTargetButton = CreateWritebackTargetButton();
            _quickOutputActions = CreateQuickOutputActions();
            _quickCardGrid = new Grid();
            _typographyPanel = new StackPanel();
            _typographyToggleButton = CreateTypographyToggleButton();
            _offsetXTextBox = CreateOffsetTextBox();
            _offsetYTextBox = CreateOffsetTextBox();
            _offsetXStepDownButton = CreateOffsetStepButton(false, () => StepOffsetValue(_offsetXTextBox, value => _writebackOffsetX = value, -1));
            _offsetXStepUpButton = CreateOffsetStepButton(true, () => StepOffsetValue(_offsetXTextBox, value => _writebackOffsetX = value, 1));
            _offsetYStepDownButton = CreateOffsetStepButton(false, () => StepOffsetValue(_offsetYTextBox, value => _writebackOffsetY = value, -1));
            _offsetYStepUpButton = CreateOffsetStepButton(true, () => StepOffsetValue(_offsetYTextBox, value => _writebackOffsetY = value, 1));
            _offsetXTextBox.Text = _writebackOffsetX.ToString(CultureInfo.InvariantCulture);
            _offsetYTextBox.Text = _writebackOffsetY.ToString(CultureInfo.InvariantCulture);
            _quickInputGrid = new Grid();
            _polishInputGrid = new Grid();
            _quickContentView = new Grid();
            _polishContentView = new Grid();

            Content = CreateOcrOnlyPanelLayout();
            RefreshPoints();
        }

        public event Action<string, NativeToolStatusKind>? StatusRequested;

        public void ApplySettings(IReadOnlyDictionary<string, string> settings)
        {
            _mode = "QuickTranslate";

            if (settings.TryGetValue("sourceLanguage", out var source))
            {
                _sourceLanguage = NormalizeLanguage(source, "auto");
            }

            if (settings.TryGetValue("targetLanguage", out var target))
            {
                _targetLanguage = NormalizeLanguage(target, "en");
            }

            RefreshModeButtons();
            RefreshLanguageButtons();
            RefreshModeLayout();
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["mode"] = _mode,
                ["sourceLanguage"] = _sourceLanguage,
                ["targetLanguage"] = _targetLanguage
            };
        }

        public void ResetSettings()
        {
            _mode = "QuickTranslate";
            _sourceLanguage = "auto";
            _targetLanguage = "en";
            _quickSourceTextBox.Clear();
            _quickOutputTextBox.Clear();
            RefreshQuickOutputActions();
            SetQuickViewMode("Original");
            RefreshTypographyBar();
            _polishSourceTextBox.Clear();
            _followUpTextBox.Clear();
            _cards.Clear();
            _polishResultStack.Children.Clear();
            SaveConfig();
            RefreshModeButtons();
            RefreshLanguageButtons();
            RefreshModeLayout();
            RequestStatus("已重置", NativeToolStatusKind.Neutral);
        }

        private UIElement CreatePanelLayout()
        {
            var root = new Grid
            {
                Height = PanelHeight,
                MinHeight = PanelHeight,
                MaxHeight = PanelHeight
            };
            _panelRoot = root;
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var toolbar = CreateToolbar();
            Grid.SetRow(toolbar, 0);
            root.Children.Add(toolbar);

            var contentHost = new Grid
            {
                Margin = new Thickness(0, 16, 0, 0)
            };
            contentHost.Children.Add(_quickContentView);
            contentHost.Children.Add(_polishContentView);
            Grid.SetRow(contentHost, 1);
            root.Children.Add(contentHost);

            return root;
        }

        private UIElement CreateOcrOnlyPanelLayout()
        {
            var root = new Grid
            {
                Height = 392,
                MinHeight = 392,
                MaxHeight = 392
            };
            _panelRoot = root;
            var content = new Grid();
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Children.Add(content);

            var toolbar = CreateToolbar();
            Grid.SetRow(toolbar, 0);
            content.Children.Add(toolbar);

            var writebackMode = CreateOcrWritebackModeControl();
            writebackMode.Margin = new Thickness(0, 14, 0, 0);
            Grid.SetRow(writebackMode, 1);
            content.Children.Add(writebackMode);

            var divider = CreateOcrSectionDivider(new Thickness(0, 12, 0, 10));
            Grid.SetRow(divider, 2);
            content.Children.Add(divider);

            var options = new StackPanel();
            options.Children.Add(CreateOcrSwitchRow(
                "自动矫正",
                "识别前自动校正文字方向",
                _config.SmartTranslate.OcrAutoCorrect,
                value =>
                {
                    _config.SmartTranslate.OcrAutoCorrect = value;
                    SaveConfig();
                }));
            options.Children.Add(CreateOcrTypographyRow());
            options.Children.Add(CreateOcrWritebackRow());
            Grid.SetRow(options, 3);
            content.Children.Add(options);

            var actionDivider = CreateOcrSectionDivider(new Thickness(0, 12, 0, 10));
            Grid.SetRow(actionDivider, 4);
            content.Children.Add(actionDivider);

            _ocrRunButton = new Button
            {
                Height = 40,
                Cursor = Cursors.Arrow
            };
            _ocrRunButton.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            _ocrRunButton.Click += async (sender, args) => await RunOcrAsync().ConfigureAwait(true);
            RefreshOcrRunButton();
            Grid.SetRow(_ocrRunButton, 5);
            content.Children.Add(_ocrRunButton);

            var foot = new Grid
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var capsule = new Border
            {
                Height = 28,
                Padding = new Thickness(10, 0, 12, 0),
                CornerRadius = new CornerRadius(14),
                Child = CreatePointsCapsuleContent()
            };
            capsule.SetResourceReference(Border.BackgroundProperty, "MoyuBgElevated");
            foot.Children.Add(capsule);
            Grid.SetRow(foot, 6);
            content.Children.Add(foot);

            _ocrProgressOverlay = CreateOcrProgressOverlay();
            root.Children.Add(_ocrProgressOverlay);
            root.Loaded += async (sender, args) => await LoadOcrFontsAsync().ConfigureAwait(true);
            return root;
        }

        private FrameworkElement CreateOcrWritebackModeControl()
        {
            var section = new StackPanel();
            section.Children.Add(CreateSectionTitle("写回方式"));
            _writebackModeSegment = new MoyuSegmentControl(
                new[]
                {
                    new MoyuSegmentItem("美术字", "Text"),
                    new MoyuSegmentItem("段落文本", "Paragraph"),
                    new MoyuSegmentItem("表格", "Table")
                },
                0,
                index =>
                {
                    _config.SmartTranslate.OcrWritebackMode = "artistic";
                    _writebackModeSegment?.Refresh(0);
                    SaveConfig();
                },
                new MoyuSegmentControlOptions
                {
                    Height = CompactControlHeight,
                    IconSize = 12,
                    Gap = 1,
                    ShellPadding = new Thickness(1),
                    ShellMargin = new Thickness(0),
                    ButtonPadding = new Thickness(10, 0, 10, 0),
                    UseShellBorder = true,
                    ActiveBackgroundKey = "MoyuBgElevated",
                    ActiveForegroundKey = "MoyuTextPrimary",
                    InactiveBackgroundKey = "MoyuTransparentBrush",
                    InactiveForegroundKey = "MoyuTextTertiary"
                });
            _writebackModeSegment.View.Height = 30;
            _writebackModeSegment.Buttons[1].IsEnabled = false;
            _writebackModeSegment.Buttons[1].ToolTip = "待结构化 OCR 接入";
            _writebackModeSegment.Buttons[2].IsEnabled = false;
            _writebackModeSegment.Buttons[2].ToolTip = "待结构化 OCR 接入";
            section.Children.Add(_writebackModeSegment.View);
            return section;
        }

        private UIElement CreateOcrTypographyRow()
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _ocrFontCombo = CreateTypographyCombo(new[] { _typographyFontName }, _typographyFontName);
            _ocrFontCombo.SelectionChanged += OnOcrFontSelectionChanged;
            var font = CreateTypographyFormatCell("字体", _ocrFontCombo);
            Grid.SetColumn(font, 0);
            grid.Children.Add(font);

            var color = CreateTypographyFormatCell("文字颜色", CreateColorSwatch());
            Grid.SetColumn(color, 2);
            grid.Children.Add(color);
            return grid;
        }

        private UIElement CreateOcrWritebackRow()
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var x = CreateOffsetGroup("X 偏移", _offsetXTextBox, _offsetXStepUpButton, _offsetXStepDownButton);
            Grid.SetColumn(x, 0);
            grid.Children.Add(x);

            var y = CreateOffsetGroup("Y 偏移", _offsetYTextBox, _offsetYStepUpButton, _offsetYStepDownButton);
            Grid.SetColumn(y, 2);
            grid.Children.Add(y);

            var keepOriginal = CreateOcrSwitchRow(
                "保留原图",
                string.Empty,
                !_writebackDeleteOriginal,
                value =>
                {
                    _writebackDeleteOriginal = !value;
                    SaveConfig();
                });
            keepOriginal.HorizontalAlignment = HorizontalAlignment.Right;
            keepOriginal.VerticalAlignment = VerticalAlignment.Bottom;
            Grid.SetColumn(keepOriginal, 4);
            grid.Children.Add(keepOriginal);
            return grid;
        }

        private FrameworkElement CreateOcrSwitchRow(string title, string description, bool isChecked, Action<bool> changed)
        {
            var row = new Grid
            {
                MinHeight = 28
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var labels = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            var titleText = new TextBlock
            {
                Text = title,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            labels.Children.Add(titleText);
            if (!string.IsNullOrWhiteSpace(description))
            {
                var descriptionText = new TextBlock
                {
                    Text = description,
                    FontSize = 10,
                    Margin = new Thickness(0, 1, 0, 0)
                };
                descriptionText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
                labels.Children.Add(descriptionText);
            }

            row.Children.Add(labels);
            var toggle = new CheckBox
            {
                IsChecked = isChecked,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Arrow
            };
            toggle.SetResourceReference(StyleProperty, "MoyuSwitch");
            toggle.Click += (sender, args) => changed(toggle.IsChecked == true);
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);
            return row;
        }

        private Border CreateOcrSectionDivider(Thickness margin)
        {
            var divider = new Border
            {
                Height = 1,
                Margin = margin
            };
            divider.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            return divider;
        }

        private UIElement CreateSectionTitle(string text)
        {
            var title = new TextBlock
            {
                Text = text,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return title;
        }

        private Border CreateOcrProgressOverlay()
        {
            var overlay = new Border
            {
                Visibility = Visibility.Collapsed,
                Padding = new Thickness(24)
            };
            overlay.SetResourceReference(Border.BackgroundProperty, "MoyuBgSurface");
            var content = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var spinner = NativeIconPark.Create("Refresh", 24, "MoyuAccentPrimary");
            spinner.RenderTransformOrigin = new Point(0.5, 0.5);
            spinner.RenderTransform = new RotateTransform();
            content.Children.Add(spinner);
            var text = new TextBlock
            {
                Text = "正在识别并原位生成",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 12, 0, 4),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            content.Children.Add(text);
            var hint = new TextBlock
            {
                Text = "处理中，请稍候",
                FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            content.Children.Add(hint);
            var cancel = new Button
            {
                Height = 28,
                MinWidth = 76,
                Margin = new Thickness(0, 14, 0, 0),
                Content = "取消",
                Cursor = Cursors.Arrow
            };
            cancel.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            cancel.Click += async (sender, args) => await CancelOcrAsync().ConfigureAwait(true);
            content.Children.Add(cancel);
            overlay.Child = content;
            overlay.Tag = spinner;
            return overlay;
        }

        private UIElement CreateQuickTranslateContentCard()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            card.SetResourceReference(Border.BackgroundProperty, "MoyuBgInset");
            card.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderDefault");

            _quickCardGrid.RowDefinitions.Clear();
            _quickCardGrid.Children.Clear();
            _quickCardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _quickCardGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _quickCardGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _quickSourceBlock = CreateQuickTextBlock("识别内容", _quickSourceTextBox, CreateQuickSourceControls(), out _quickSourceLoadingOverlay);
            Grid.SetRow(_quickSourceBlock, 0);
            _quickCardGrid.Children.Add(_quickSourceBlock);

            _quickDividerHost = new Border
            {
                ClipToBounds = false
            };
            Grid.SetRow(_quickDividerHost, 1);
            _quickCardGrid.Children.Add(_quickDividerHost);

            _quickOutputBlock = CreateQuickTextBlock("翻译", _quickOutputTextBox, CreateQuickTranslationControls(), out _quickTranslationLoadingOverlay);
            Grid.SetRow(_quickOutputBlock, 2);
            _quickCardGrid.Children.Add(_quickOutputBlock);

            card.Child = _quickCardGrid;
            Grid.SetRow(card, 0);
            root.Children.Add(card);

            var writeback = CreateQuickWritebackBar();
            writeback.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(writeback, 1);
            root.Children.Add(writeback);

            var typography = CreateTypographyBar();
            typography.Margin = new Thickness(0, 8, 0, 0);
            Grid.SetRow(typography, 2);
            root.Children.Add(typography);
            RefreshQuickViewLayout();
            return root;
        }

        private UIElement CreatePolishContentView()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var sourceCard = CreatePolishSourceCard();
            Grid.SetRow(sourceCard, 0);
            root.Children.Add(sourceCard);

            var results = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 16, 0, 16),
                Content = _polishResultStack
            };
            results.SetResourceReference(StyleProperty, "MoyuOverlayScrollViewer");
            Grid.SetRow(results, 1);
            root.Children.Add(results);

            var footer = CreatePolishFooter();
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);
            return root;
        }

        private FrameworkElement CreateQuickTextBlock(string label, TextBox textBox, UIElement controls, out Border loadingOverlay)
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = new Grid
            {
                Margin = new Thickness(10, 0, 8, 0)
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = new TextBlock
            {
                Text = label,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            Grid.SetColumn(title, 0);
            header.Children.Add(title);

            Grid.SetColumn(controls, 1);
            header.Children.Add(controls);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var contentHost = new Grid
            {
                Margin = new Thickness(10, 0, 10, 10),
                ClipToBounds = true
            };
            textBox.Margin = new Thickness(0);
            contentHost.Children.Add(textBox);

            loadingOverlay = CreateTextBlockLoadingOverlay(label == "翻译" ? "翻译中..." : "识别中...");
            contentHost.Children.Add(loadingOverlay);

            Grid.SetRow(contentHost, 1);
            root.Children.Add(contentHost);
            return root;
        }

        private Border CreateTextBlockLoadingOverlay(string text)
        {
            var overlay = new Border
            {
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                IsHitTestVisible = false
            };

            var capsule = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MinHeight = 30,
                Padding = new Thickness(10, 0, 12, 0),
                CornerRadius = new CornerRadius(15),
                BorderThickness = new Thickness(1)
            };
            capsule.SetResourceReference(Border.BackgroundProperty, "MoyuBgElevated");
            capsule.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderDefault");

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var spinner = NativeIconPark.Create("Refresh", 13, "MoyuAccentPrimary", new Thickness(0, 0, 7, 0));
            spinner.RenderTransformOrigin = new Point(0.5, 0.5);
            spinner.RenderTransform = new RotateTransform(0);
            content.Children.Add(spinner);

            var label = new TextBlock
            {
                Text = text,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            content.Children.Add(label);

            capsule.Child = content;
            overlay.Child = capsule;
            overlay.Tag = spinner;
            return overlay;
        }

        private void SetQuickViewMode(string mode)
        {
            _quickViewMode = mode;
            RefreshQuickViewLayout();
        }

        private void RefreshQuickViewLayout()
        {
            if (_quickCardGrid.RowDefinitions.Count < 3 || _quickDividerHost == null)
            {
                return;
            }

            var mode = _quickViewMode;
            if (mode != "Original" && mode != "Split" && mode != "Translation")
            {
                mode = "Original";
            }

            if (_quickSourceBlock != null)
            {
                _quickSourceBlock.Visibility = mode == "Translation" ? Visibility.Collapsed : Visibility.Visible;
            }

            if (_quickOutputBlock != null)
            {
                _quickOutputBlock.Visibility = mode == "Original" ? Visibility.Collapsed : Visibility.Visible;
            }

            _quickCardGrid.RowDefinitions[0].Height = mode == "Translation"
                ? new GridLength(0)
                : new GridLength(1, GridUnitType.Star);
            _quickCardGrid.RowDefinitions[1].Height = GridLength.Auto;
            _quickCardGrid.RowDefinitions[2].Height = mode == "Original"
                ? new GridLength(0)
                : new GridLength(1, GridUnitType.Star);

            if (mode == "Original")
            {
                _quickDividerHost.Child = CreateExpandBar("展开翻译 · " + GetLanguageLabel(_targetLanguage), "Down", () => SetQuickViewMode("Split"), false);
            }
            else if (mode == "Translation")
            {
                _quickDividerHost.Child = CreateExpandBar("展开识别", "Up", () => SetQuickViewMode("Split"), true);
            }
            else
            {
                _quickDividerHost.Child = CreateSplitDivider();
            }
        }

        private FrameworkElement CreateExpandBar(string text, string iconName, Action action, bool top)
        {
            var bar = new Border
            {
                Height = 28,
                BorderThickness = top ? new Thickness(0, 0, 0, 1) : new Thickness(0, 1, 0, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow
            };
            bar.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderSubtle");
            bar.MouseEnter += (sender, args) => bar.SetResourceReference(Border.BackgroundProperty, "MoyuBgHover");
            bar.MouseLeave += (sender, args) => bar.Background = Brushes.Transparent;
            bar.MouseLeftButtonUp += (sender, args) => action();

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (top)
            {
                content.Children.Add(NativeIconPark.Create(iconName, 11, "MoyuTextTertiary", new Thickness(0, 0, 5, 0)));
            }

            var label = CreateMutedText(text);
            label.FontSize = 11;
            content.Children.Add(label);

            if (!top)
            {
                content.Children.Add(NativeIconPark.Create(iconName, 11, "MoyuTextTertiary", new Thickness(5, 0, 0, 0)));
            }

            bar.Child = content;
            return bar;
        }

        private FrameworkElement CreateSplitDivider()
        {
            var root = new Grid
            {
                Height = 24,
                ClipToBounds = false
            };

            var line = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Center
            };
            line.SetResourceReference(Border.BackgroundProperty, "MoyuBorderDefault");
            root.Children.Add(line);

            var circle = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            circle.SetResourceReference(Border.BackgroundProperty, "MoyuBgInset");
            circle.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderDefault");

            var halves = new Grid();
            halves.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            halves.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            halves.Children.Add(CreateSplitDividerHalf("收起翻译", "Up", () => SetQuickViewMode("Original"), 0));
            halves.Children.Add(CreateSplitDividerHalf("收起识别", "Down", () => SetQuickViewMode("Translation"), 1));
            circle.Child = halves;
            root.Children.Add(circle);
            return root;
        }

        private FrameworkElement CreateSplitDividerHalf(string tooltip, string iconName, Action action, int row)
        {
            var half = new Border
            {
                ToolTip = tooltip,
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow
            };
            half.MouseLeftButtonUp += (sender, args) =>
            {
                args.Handled = true;
                action();
            };
            half.Child = NativeIconPark.Create(iconName, 8, "MoyuTextTertiary");
            Grid.SetRow(half, row);
            return half;
        }

        private UIElement CreateQuickSourceControls()
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            actions.Children.Add(CreateMiniActionButton("重新识别", "Refresh", () => _ = ReadSelectionTextAsync(), new Thickness(0)));
            actions.Children.Add(CreateMiniActionButton("智能纠正", "Magic", async () => await RunCorrectionAsync().ConfigureAwait(true), new Thickness(6, 0, 0, 0), true));
            return actions;
        }

        private UIElement CreateQuickTranslationControls()
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _targetLanguageButton.MinWidth = 84;
            _targetLanguageButton.Height = 28;
            _targetLanguageButton.MinHeight = 28;
            _targetLanguageButton.Padding = new Thickness(8, 0, 8, 0);
            actions.Children.Add(_targetLanguageButton);
            actions.Children.Add(CreateMiniActionButton("快速翻译", "Right", async () => await RunTranslateAsync().ConfigureAwait(true), new Thickness(6, 0, 0, 0), true));
            return actions;
        }

        private FrameworkElement CreateQuickWritebackBar()
        {
            var shell = new Border
            {
                MinHeight = 38,
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 4, 8, 4),
                ClipToBounds = true
            };
            shell.SetResourceReference(Border.BackgroundProperty, "MoyuBgInset");
            shell.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderDefault");

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(_writebackTargetButton, 0);
            root.Children.Add(_writebackTargetButton);

            _quickOutputActions.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(_quickOutputActions, 2);
            root.Children.Add(_quickOutputActions);

            shell.Child = root;
            return shell;
        }

        private Border CreateWritebackTargetButton()
        {
            return CreatePlainTextDropdownSelector(
                new[] { "识别", "翻译" },
                _writebackUsesTranslation ? "翻译" : "识别",
                value => SetWritebackTarget(string.Equals(value, "翻译", StringComparison.Ordinal)),
                out _writebackTargetLabel,
                54,
                new Thickness(0));
        }

        private void ShowWritebackTargetMenu(FrameworkElement owner)
        {
            ShowPlainTextDropdownMenu(owner, new[] { "识别", "翻译" }, value => SetWritebackTarget(string.Equals(value, "翻译", StringComparison.Ordinal)));
        }

        private void SetWritebackTarget(bool translation)
        {
            _writebackUsesTranslation = translation;
            RefreshQuickOutputActions();
            RefreshTypographyBar();
            RequestStatus(translation ? "写回目标：翻译" : "写回目标：识别", NativeToolStatusKind.Neutral);
        }

        private void ClearQuickTranslateText()
        {
            _quickSourceTextBox.Clear();
            _quickOutputTextBox.Clear();
            RefreshQuickOutputActions();
            RequestStatus("已清空", NativeToolStatusKind.Neutral);
        }

        private FrameworkElement CreateTypographyBar()
        {
            var shell = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            shell.SetResourceReference(Border.BackgroundProperty, "MoyuBgInset");
            shell.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderDefault");

            var root = new StackPanel();
            root.Children.Add(_typographyToggleButton);

            _typographyPanel.Margin = new Thickness(10, 0, 10, 8);
            _typographyPanel.Children.Add(CreateTypographySection("文本处理", "MoyuAccentPrimary", CreateTypographyToolGrid()));
            _typographyPanel.Children.Add(CreateTypographyDetailGrid());
            root.Children.Add(_typographyPanel);

            shell.Child = root;
            RefreshTypographyBar();
            return shell;
        }

        private Button CreateTypographyToggleButton()
        {
            var button = new Button
            {
                Height = 34,
                Padding = new Thickness(10, 0, 8, 0),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            button.Click += (sender, args) =>
            {
                _typographyExpanded = !_typographyExpanded;
                RefreshTypographyBar();
            };
            return button;
        }

        private UIElement CreateTypographyToggleContent()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var indicator = new Border
            {
                Width = 3,
                Height = 16,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            indicator.SetResourceReference(Border.BackgroundProperty, _writebackUsesTranslation ? "MoyuAccentInfo" : "MoyuAccentPrimary");
            Grid.SetColumn(indicator, 0);
            grid.Children.Add(indicator);

            var label = new TextBlock
            {
                Text = "排版微调",
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            var tags = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            tags.Children.Add(CreateTypographyTag(CreateTypographyTagText(_writebackUsesTranslation ? "翻译" : "识别"), _writebackUsesTranslation ? "MoyuAccentInfo" : "MoyuAccentPrimary"));
            tags.Children.Add(CreateTypographyTag(CreateTypographyTagText(_typographyFontName), "MoyuTextTertiary", new Thickness(6, 0, 0, 0)));
            tags.Children.Add(CreateTypographyTag(CreateTypographyTagText(_typographyFontSize), "MoyuTextTertiary", new Thickness(6, 0, 0, 0)));
            Grid.SetColumn(tags, 2);
            grid.Children.Add(tags);

            var icon = NativeIconPark.Create(_typographyExpanded ? "Up" : "Down", 9, "MoyuTextTertiary");
            Grid.SetColumn(icon, 4);
            grid.Children.Add(icon);
            return grid;
        }

        private static TextBlock CreateTypographyTagText(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            return block;
        }

        private UIElement CreateTypographyTag(TextBlock text, string markerResourceKey, Thickness? margin = null)
        {
            var tag = new Border
            {
                Height = 20,
                Padding = new Thickness(6, 0, 6, 0),
                Margin = margin ?? new Thickness(0),
                CornerRadius = new CornerRadius(4)
            };
            tag.SetResourceReference(Border.BackgroundProperty, "MoyuBgHover");

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var dot = new Border
            {
                Width = 5,
                Height = 5,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            dot.SetResourceReference(Border.BackgroundProperty, markerResourceKey);
            stack.Children.Add(dot);
            stack.Children.Add(text);
            tag.Child = stack;
            return tag;
        }

        private UIElement CreateTypographySection(string title, string markerResourceKey, UIElement content)
        {
            var section = new StackPanel
            {
                Margin = new Thickness(0)
            };

            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 6)
            };
            var marker = new Border
            {
                Width = 5,
                Height = 5,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(1, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            marker.SetResourceReference(Border.BackgroundProperty, markerResourceKey);
            header.Children.Add(marker);

            var label = new TextBlock
            {
                Text = title,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            header.Children.Add(label);
            section.Children.Add(header);
            section.Children.Add(content);
            return section;
        }

        private UIElement CreateTypographyDetailGrid()
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 8, 0, 0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var format = CreateTypographySection("格式调整", "MoyuAccentInfo", CreateTypographyFormatRow());
            Grid.SetColumn(format, 0);
            grid.Children.Add(format);

            var parameters = CreateTypographySection("原位生成参数", "MoyuStatusBusyText", CreateTypographyParamsRow());
            Grid.SetColumn(parameters, 2);
            grid.Children.Add(parameters);
            return grid;
        }

        private UIElement CreateTypographyToolGrid()
        {
            var grid = new UniformGrid
            {
                Columns = 4
            };
            grid.Children.Add(CreateTypographyToolButton("大小写", "Text", ToggleSelectedTextCase));
            grid.Children.Add(CreateTypographyToolButton("去换行", "Right", RemoveSelectedTextNewLines));
            grid.Children.Add(CreateTypographyToolButton("去空格", "Delete", RemoveSelectedTextExtraSpaces));
            _typographyAiLayoutButton = CreateTypographyToolButton("AI版式", "Magic", ToggleTypographyAiLayout);
            grid.Children.Add(_typographyAiLayoutButton);
            return grid;
        }

        private Button CreateTypographyToolButton(string text, string iconName, Action action)
        {
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(NativeIconPark.CreateBound(iconName, 12, new Thickness(0, 0, 4, 0)));
            content.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });

            var button = new Button
            {
                Height = 30,
                Margin = new Thickness(3, 0, 3, 0),
                Padding = new Thickness(6, 0, 6, 0),
                Content = content,
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private UIElement CreateTypographyFormatRow()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var colorCell = CreateTypographyFormatCell("颜色", CreateColorSwatch());
            Grid.SetColumn(colorCell, 0);
            grid.Children.Add(colorCell);

            var fontCombo = CreateTypographyCombo(new[] { "Arial", "Microsoft YaHei", "PingFang SC", "SimSun", "Times New Roman" }, _typographyFontName);
            fontCombo.SelectionChanged += (sender, args) =>
            {
                _typographyFontName = fontCombo.SelectedItem as string ?? _typographyFontName;
                RefreshTypographyBar();
            };
            var fontCell = CreateTypographyFormatCell("字体", fontCombo, new Thickness(8, 0, 0, 0));
            Grid.SetColumn(fontCell, 1);
            grid.Children.Add(fontCell);

            var sizeCombo = CreateTypographyCombo(new[] { "8pt", "9pt", "10pt", "11pt", "12pt", "14pt", "16pt", "18pt", "24pt" }, _typographyFontSize);
            sizeCombo.SelectionChanged += (sender, args) =>
            {
                _typographyFontSize = sizeCombo.SelectedItem as string ?? _typographyFontSize;
                RefreshTypographyBar();
            };
            var sizeCell = CreateTypographyFormatCell("字号", sizeCombo, new Thickness(0, 6, 0, 0));
            Grid.SetRow(sizeCell, 1);
            Grid.SetColumnSpan(sizeCell, 2);
            grid.Children.Add(sizeCell);
            return grid;
        }

        private ComboBox CreateTypographyCombo(IEnumerable<string> items, string selected)
        {
            var combo = new ComboBox
            {
                Height = 28,
                IsEditable = false
            };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");
            foreach (var item in items)
            {
                combo.Items.Add(item);
            }

            combo.SelectedItem = selected;
            return combo;
        }

        private UIElement CreateColorSwatch()
        {
            var swatch = new Border
            {
                Height = 28,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 0, 8, 0)
            };
            swatch.SetResourceReference(Border.BackgroundProperty, "MoyuControlBg");
            swatch.SetResourceReference(Border.BorderBrushProperty, "MoyuControlBorder");
            swatch.Cursor = Cursors.Arrow;
            swatch.Child = CreateColorSwatchContent();
            swatch.MouseLeftButtonUp += (sender, args) =>
            {
                CycleOcrTextColor();
                swatch.Child = CreateColorSwatchContent();
            };
            return swatch;
        }

        private UIElement CreateColorSwatchContent()
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var dot = new Border
            {
                Width = 8,
                Height = 8,
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 0, 6, 0),
                Background = new SolidColorBrush(ParseHexColor(_typographyColor))
            };
            stack.Children.Add(dot);
            stack.Children.Add(CreateMutedText(_typographyColor));
            return stack;
        }

        private void CycleOcrTextColor()
        {
            var colors = new[] { "#191919", "#E53935", "#1E88E5", "#FFFFFF", "#F9A825" };
            var index = Array.FindIndex(colors, item => string.Equals(item, _typographyColor, StringComparison.OrdinalIgnoreCase));
            _typographyColor = colors[(index + 1 + colors.Length) % colors.Length];
            SaveConfig();
        }

        private static Color ParseHexColor(string color)
        {
            try
            {
                return (Color)ColorConverter.ConvertFromString(color)!;
            }
            catch
            {
                return Color.FromRgb(25, 25, 25);
            }
        }

        private UIElement CreateTypographyFormatCell(string label, UIElement control, Thickness? margin = null)
        {
            var cell = new StackPanel
            {
                Margin = margin ?? new Thickness(0)
            };
            var title = new TextBlock
            {
                Text = label,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 4)
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            cell.Children.Add(title);
            cell.Children.Add(control);
            return cell;
        }

        private UIElement CreateTypographyParamsRow()
        {
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var x = CreateOffsetGroup("X 偏移", _offsetXTextBox, _offsetXStepUpButton, _offsetXStepDownButton);
            Grid.SetColumn(x, 0);
            grid.Children.Add(x);

            var y = CreateOffsetGroup("Y 偏移", _offsetYTextBox, _offsetYStepUpButton, _offsetYStepDownButton);
            Grid.SetColumn(y, 2);
            grid.Children.Add(y);

            var delete = CreateDeleteOriginalToggle();
            delete.Margin = new Thickness(0, 8, 0, 0);
            delete.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetRow(delete, 1);
            Grid.SetColumnSpan(delete, 3);
            grid.Children.Add(delete);
            return grid;
        }

        private FrameworkElement CreateOffsetGroup(string label, TextBox textBox, Button upButton, Button downButton)
        {
            var group = new StackPanel();
            var title = new TextBlock
            {
                Text = label,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 4)
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            group.Children.Add(title);

            group.Children.Add(MoyuInputStepper.Create(textBox, upButton, downButton, CompactControlHeight));
            return group;
        }

        private TextBox CreateOffsetTextBox()
        {
            var box = new TextBox
            {
                Text = "0",
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            box.SetResourceReference(StyleProperty, "MoyuTextBox");
            box.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            MoyuRoundedCaret.SetIsEnabled(box, true);
            MoyuRoundedCaret.SetWidth(box, 2);
            box.PreviewTextInput += (sender, args) => args.Handled = !IsOffsetInputText(args.Text);
            DataObject.AddPastingHandler(box, OnOffsetTextBoxPaste);
            box.TextChanged += (sender, args) => NormalizeOffsetTextBox(box);
            return box;
        }

        private Button CreateOffsetStepButton(bool increase, Action action)
        {
            return MoyuInputStepper.CreateStepButton(increase, action);
        }

        private void StepOffsetValue(TextBox textBox, Action<int> setValue, int direction)
        {
            var next = ReadOffsetValue(textBox) + direction;
            textBox.Text = next.ToString(CultureInfo.InvariantCulture);
            textBox.CaretIndex = textBox.Text.Length;
            setValue(next);
        }

        private static int ReadOffsetValue(TextBox textBox)
        {
            return int.TryParse((textBox.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                ? value
                : 0;
        }

        private void NormalizeOffsetTextBox(TextBox textBox)
        {
            var raw = textBox.Text ?? string.Empty;
            var sanitized = SanitizeOffsetText(raw);
            if (!string.Equals(raw, sanitized, StringComparison.Ordinal))
            {
                var caretIndex = textBox.CaretIndex;
                textBox.Text = sanitized;
                textBox.CaretIndex = System.Math.Min(sanitized.Length, caretIndex);
                return;
            }

            var value = ReadOffsetValue(textBox);
            if (ReferenceEquals(textBox, _offsetXTextBox))
            {
                _writebackOffsetX = value;
                return;
            }

            if (ReferenceEquals(textBox, _offsetYTextBox))
            {
                _writebackOffsetY = value;
            }
        }

        private static void OnOffsetTextBoxPaste(object sender, DataObjectPastingEventArgs args)
        {
            if (!args.DataObject.GetDataPresent(DataFormats.Text))
            {
                args.CancelCommand();
                return;
            }

            var text = args.DataObject.GetData(DataFormats.Text) as string ?? string.Empty;
            var sanitized = SanitizeOffsetText(text);
            if (!string.Equals(text, sanitized, StringComparison.Ordinal))
            {
                args.DataObject = new DataObject(DataFormats.Text, sanitized);
            }
        }

        private static bool IsOffsetInputText(string text)
        {
            return text.All(ch => char.IsDigit(ch) || ch == '-');
        }

        private static string SanitizeOffsetText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var chars = text.Where(char.IsDigit).ToList();
            if (text[0] == '-')
            {
                chars.Insert(0, '-');
            }

            return new string(chars.ToArray());
        }

        private FrameworkElement CreateDeleteOriginalToggle()
        {
            var button = new Button
            {
                Height = 28,
                MinWidth = 74,
                Padding = new Thickness(8, 0, 8, 0),
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, _writebackDeleteOriginal ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
            button.Content = _writebackDeleteOriginal ? "删除原图" : "保留原图";
            button.Click += (sender, args) =>
            {
                _writebackDeleteOriginal = !_writebackDeleteOriginal;
                button.SetResourceReference(StyleProperty, _writebackDeleteOriginal ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
                button.Content = _writebackDeleteOriginal ? "删除原图" : "保留原图";
            };
            return button;
        }

        private void RefreshTypographyBar()
        {
            _typographyPanel.Visibility = _typographyExpanded ? Visibility.Visible : Visibility.Collapsed;
            UpdatePanelHeight();
            _typographyToggleButton.Content = CreateTypographyToggleContent();
            if (_typographyAiLayoutButton != null)
            {
                _typographyAiLayoutButton.SetResourceReference(StyleProperty, _typographyAiLayout ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
            }
        }

        private void UpdatePanelHeight()
        {
            if (_panelRoot == null)
            {
                return;
            }

            var height = _typographyExpanded ? TypographyExpandedPanelHeight : PanelHeight;
            _panelRoot.Height = height;
            _panelRoot.MinHeight = height;
            _panelRoot.MaxHeight = height;
        }

        private void ToggleSelectedTextCase()
        {
            var text = GetSelectedWritebackText();
            if (string.IsNullOrWhiteSpace(text))
            {
                RequestStatus("暂无可处理文本", NativeToolStatusKind.Neutral);
                return;
            }

            var hasLower = text.Any(char.IsLower);
            SetSelectedWritebackText(hasLower ? text.ToUpperInvariant() : text.ToLowerInvariant());
            RequestStatus("已切换大小写", NativeToolStatusKind.Success);
        }

        private void RemoveSelectedTextNewLines()
        {
            var text = GetSelectedWritebackText();
            if (string.IsNullOrWhiteSpace(text))
            {
                RequestStatus("暂无可处理文本", NativeToolStatusKind.Neutral);
                return;
            }

            SetSelectedWritebackText(text.Replace("\r\n", " ").Replace("\n", " ").Replace("\r", " "));
            RequestStatus("已去除换行", NativeToolStatusKind.Success);
        }

        private void RemoveSelectedTextExtraSpaces()
        {
            var text = GetSelectedWritebackText();
            if (string.IsNullOrWhiteSpace(text))
            {
                RequestStatus("暂无可处理文本", NativeToolStatusKind.Neutral);
                return;
            }

            SetSelectedWritebackText(string.Join(" ", text.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)));
            RequestStatus("已压缩空格", NativeToolStatusKind.Success);
        }

        private void ToggleTypographyAiLayout()
        {
            _typographyAiLayout = !_typographyAiLayout;
            RefreshTypographyBar();
            RequestStatus(_typographyAiLayout ? "AI版式自适应：开" : "AI版式自适应：关", NativeToolStatusKind.Neutral);
        }

        private void SetSelectedWritebackText(string text)
        {
            if (_writebackUsesTranslation)
            {
                _quickOutputTextBox.Text = text;
            }
            else
            {
                _quickSourceTextBox.Text = text;
            }

            RefreshQuickOutputActions();
        }

        private UIElement CreatePolishSourceCard()
        {
            var card = new Border
            {
                Height = 172,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16),
                ClipToBounds = true
            };
            card.SetResourceReference(Border.BackgroundProperty, "MoyuBgElevated");

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _polishSourceTextBox.Margin = new Thickness(0);
            Grid.SetRow(_polishSourceTextBox, 0);
            root.Children.Add(_polishSourceTextBox);

            var bottom = new Grid();
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(CreateInlineIconButton("选中获取", "TablerArrowsMove", () => _ = ReadSelectionTextAsync()));
            left.Children.Add(CreateDivider());
            left.Children.Add(CreateInlineIconButton("截图获取", "ImageFiles", () => _ = CaptureSelectionAsync()));
            Grid.SetColumn(left, 0);
            bottom.Children.Add(left);

            Grid.SetColumn(_polishTargetLanguageButton, 2);
            bottom.Children.Add(_polishTargetLanguageButton);

            Grid.SetRow(bottom, 1);
            root.Children.Add(bottom);
            card.Child = root;
            return card;
        }

        private UIElement CreateToolbar()
        {
            var root = new Grid();

            _captureSegment = new MoyuSegmentControl(
                new[]
                {
                    new MoyuSegmentItem("选中识别", "TablerArrowsMove"),
                    new MoyuSegmentItem("区域识别", "ImageFiles")
                },
                string.Equals(_config.SmartTranslate.OcrInputMode, "capture", StringComparison.OrdinalIgnoreCase) ? 1 : 0,
                index =>
                {
                    _config.SmartTranslate.OcrInputMode = index == 0 ? "selection" : "capture";
                    SaveConfig();
                    RefreshOcrRunButton();
                },
                new MoyuSegmentControlOptions
                {
                    Height = CompactControlHeight,
                    IconSize = 12,
                    Gap = 1,
                    ShellPadding = new Thickness(1),
                    ShellMargin = new Thickness(0),
                    ButtonPadding = new Thickness(10, 0, 10, 0),
                    UseShellBorder = true,
                    ActiveBackgroundKey = "MoyuBgElevated",
                    ActiveForegroundKey = "MoyuTextPrimary",
                    InactiveBackgroundKey = "MoyuTransparentBrush",
                    InactiveForegroundKey = "MoyuTextTertiary"
                });
            _captureSegment.View.Height = 32;
            _captureSegment.View.MinWidth = 190;
            root.Children.Add(_captureSegment.View);
            return root;
        }

        private void RefreshOcrRunButton()
        {
            if (_ocrRunButton == null)
            {
                return;
            }

            var captureMode = string.Equals(_config.SmartTranslate.OcrInputMode, "capture", StringComparison.OrdinalIgnoreCase);
            _ocrRunButton.Content = captureMode ? "开始区域识别" : "开始识别并原位生成";
            _ocrRunButton.ToolTip = captureMode
                ? "区域识别仅提取文字；原位写回需要文档坐标支持。"
                : "选中位图、转曲或图形后识别，并按原位置生成可编辑美术字。";
        }

        private UIElement CreatePointsCapsuleContent()
        {
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(NativeIconPark.Create("Favorite", 12, "MoyuAccentPrimary", new Thickness(0, 0, 6, 0)));
            content.Children.Add(_pointsText);
            return content;
        }

        public UIElement CreateFooterActions(Action<string, UIElement> openDrawer)
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            actions.Children.Add(CreateFooterNavButton("设置", "SettingConfig", () => openDrawer("设置", CreateSettingsDrawerContentV2())));
            return actions;

        }

        private Button CreateFooterNavButton(string text, string iconName, Action action, Thickness? margin = null)
        {
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(NativeIconPark.CreateBound(iconName, 12));
            content.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 11,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var button = new Button
            {
                Height = 24,
                MinWidth = 48,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = margin ?? new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Content = content,
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            button.SetResourceReference(Control.ForegroundProperty, "MoyuTextSecondary");
            button.Click += (sender, args) => action();
            return button;
        }

        private UIElement CreateSettingsDrawerContentV2()
        {
            var sections = new StackPanel();
            sections.Children.Add(CreateDrawerGroup("OCR 设置", new[]
            {
                CreateDrawerSettingRow("OCR 引擎", "仅显示 AI 模型页中已启用且带视觉 OCR 能力的模型", CreateOcrEngineCombo())
            }));
            sections.Children.Add(CreateDrawerGroup("说明", new[]
            {
                CreateDrawerInfoRow("模型来源", "当前工具只使用视觉 OCR 能力模型，不显示翻译引擎。")
            }));
            return CreateDrawerScrollContent(sections);
        }

        private UIElement CreateHistoryDrawerContentV2()
        {
            var body = new ContentControl();
            var selectedPage = "识别";
            var selector = CreateDrawerPageSelector(new[] { "识别", "翻译" }, page =>
            {
                selectedPage = page;
                body.Content = CreateHistoryDrawerPage(page);
            });

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(selector);

            var clear = new Button
            {
                Content = "清空",
                Height = 24,
                MinWidth = 52,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 11,
                Cursor = Cursors.Arrow,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0)
            };
            clear.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            clear.Click += (sender, args) =>
            {
                ClearDrawerHistoryPage(selectedPage);
                body.Content = CreateHistoryDrawerPage(selectedPage);
            };
            Grid.SetColumn(clear, 2);
            header.Children.Add(clear);

            var root = new Grid
            {
                Margin = new Thickness(16, 0, 8, 16),
                Tag = header
            };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            body.Content = CreateHistoryDrawerPage("识别");
            root.Children.Add(body);
            return root;
        }

        private FrameworkElement CreateDrawerPageSelector(IEnumerable<string> items, Action<string> selected)
        {
            return CreatePlainTextDropdownSelector(
                items,
                items.FirstOrDefault() ?? string.Empty,
                selected,
                out _,
                54,
                new Thickness(16, 0, 0, 0));
        }

        private Border CreatePlainTextDropdownSelector(
            IEnumerable<string> items,
            string initialValue,
            Action<string> selected,
            out TextBlock label,
            double minWidth,
            Thickness margin)
        {
            var values = items.ToList();
            var selectorLabel = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(initialValue) ? values.FirstOrDefault() ?? string.Empty : initialValue,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            selectorLabel.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            label = selectorLabel;

            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(selectorLabel);
            var arrows = new StackPanel
            {
                Width = 10,
                Height = 15,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            arrows.Children.Add(NativeIconPark.Create("Up", 9, "MoyuTextTertiary"));
            arrows.Children.Add(NativeIconPark.Create("Down", 9, "MoyuTextTertiary", new Thickness(0, -4, 0, 0)));
            content.Children.Add(arrows);

            var selector = new Border
            {
                Height = 28,
                MinWidth = minWidth,
                Margin = margin,
                Background = Brushes.Transparent,
                Child = content,
                Cursor = Cursors.Arrow,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left
            };

            selector.MouseLeftButtonUp += (sender, args) =>
            {
                args.Handled = true;
                ShowPlainTextDropdownMenu(selector, values, value =>
                {
                    selectorLabel.Text = value;
                    selected(value);
                });
            };
            return selector;
        }

        private static void ShowPlainTextDropdownMenu(FrameworkElement owner, IEnumerable<string> items, Action<string> selected)
        {
            var menu = MoyuContextMenu.Create();
            menu.PlacementTarget = owner;
            menu.Placement = PlacementMode.Bottom;
            menu.VerticalOffset = 2;
            menu.MinWidth = Math.Max(owner.ActualWidth, owner.MinWidth);
            foreach (var value in items)
            {
                var text = new TextBlock
                {
                    Text = value,
                    FontSize = 13,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Margin = new Thickness(8, 0, 8, 0)
                };
                text.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
                var item = new MenuItem
                {
                    Header = text,
                    Height = 28,
                    Padding = new Thickness(0),
                    Cursor = Cursors.Arrow
                };
                item.Click += (sender, args) => selected(value);
                menu.Items.Add(item);
            }

            menu.IsOpen = true;
        }

        private UIElement CreateSettingsDrawerPage(string page)
        {
            if (string.Equals(page, "高级", StringComparison.Ordinal))
            {
                return CreateAdvancedSettingsDrawerPageV3();
            }

            if (string.Equals(page, "关于", StringComparison.Ordinal))
            {
                return CreateAboutSettingsDrawerPageV3();
            }

            return CreateGeneralSettingsDrawerPageV3();
        }

        private UIElement CreateGeneralSettingsDrawerPageV3()
        {
            var sections = new StackPanel();
            sections.Children.Add(CreateDrawerGroup("引擎配置", new[]
            {
                CreateDrawerSettingRow("OCR 引擎", "文字识别核心引擎，影响识别精度与速度", CreateOcrEngineCombo()),
                CreateDrawerSettingRow("翻译引擎", "翻译功能后端引擎", CreateTranslationEngineCombo())
            }));
            sections.Children.Add(CreateDrawerGroup("识别设置", new[]
            {
                CreateDrawerSettingRow("自动检测语言", "自动识别原文语种", CreatePersistentSwitch(_config.SmartTranslate.AutoDetectLanguage, value =>
                {
                    _config.SmartTranslate.AutoDetectLanguage = value;
                    _sourceLanguage = value ? "auto" : _sourceLanguage;
                    SaveConfig();
                })),
                CreateDrawerSettingRow("保留排版格式", "识别时保留原文的字体、字号、颜色", CreatePersistentSwitch(_config.SmartTranslate.PreserveLayoutFormat, value =>
                {
                    _config.SmartTranslate.PreserveLayoutFormat = value;
                    SaveConfig();
                }))
            }));
            sections.Children.Add(CreateDrawerGroup("翻译设置", new[]
            {
                CreateDrawerSettingRow("默认目标语言", "手动翻译时的目标语言", CreateTargetLanguageCombo()),
                CreateDrawerSettingRow("自动翻译", "识别后自动翻译，默认关闭，避免浪费算力/积分", CreatePersistentSwitch(_config.SmartTranslate.AutoTranslateAfterOcr, value =>
                {
                    _config.SmartTranslate.AutoTranslateAfterOcr = value;
                    SaveConfig();
                }))
            }));
            return CreateDrawerScrollContent(sections);
        }

        private UIElement CreateAdvancedSettingsDrawerPageV3()
        {
            var sections = new StackPanel();
            sections.Children.Add(CreateDrawerGroup("智能纠正", new[]
            {
                CreateDrawerSettingRow("智能纠正", "识别后自动修正错别字、标点、断句错误", CreatePersistentSwitch(_config.SmartTranslate.SmartCorrectionEnabled, value =>
                {
                    _config.SmartTranslate.SmartCorrectionEnabled = value;
                    SaveConfig();
                })),
                CreateDrawerSettingRow("纠错力度", "控制智能纠正的干预程度", CreateMappedDrawerCombo(new[]
                {
                    new DrawerOption("standard", "标准 · 错字+标点+断句"),
                    new DrawerOption("light", "轻量 · 仅明显错字"),
                    new DrawerOption("strict", "严格 · 语义与格式")
                }, _config.SmartTranslate.CorrectionLevel, 160, value =>
                {
                    _config.SmartTranslate.CorrectionLevel = value;
                    SaveConfig();
                }))
            }));
            sections.Children.Add(CreateDrawerGroup("翻译风格", new[]
            {
                CreateDrawerSettingRow("翻译风格", "翻译结果的语言风格偏好", CreateMappedDrawerCombo(new[]
                {
                    new DrawerOption("natural", "自然流畅"),
                    new DrawerOption("literal", "忠实原文"),
                    new DrawerOption("business", "商务正式"),
                    new DrawerOption("concise", "简洁口语")
                }, _config.SmartTranslate.TranslationStyle, 112, value =>
                {
                    _config.SmartTranslate.TranslationStyle = value;
                    SaveConfig();
                }))
            }));
            sections.Children.Add(CreateDrawerGroup("外观", new[]
            {
                CreateDrawerSettingRow("主题", "浅色 / 深色模式", CreateMappedDrawerCombo(new[]
                {
                    new DrawerOption("light", "浅色"),
                    new DrawerOption("dark", "深色"),
                    new DrawerOption("system", "跟随系统")
                }, _config.SmartTranslate.ThemePreference, 84, value =>
                {
                    _config.SmartTranslate.ThemePreference = value;
                    SaveConfig();
                }))
            }));
            return CreateDrawerScrollContent(sections);
        }

        private UIElement CreateAboutSettingsDrawerPageV3()
        {
            var sections = new StackPanel();
            sections.Children.Add(CreateDrawerGroup("关于", new[]
            {
                CreateDrawerInfoRow("AI 智能文字识别", "用于 CorelDRAW 画布文字识别、截图识别和文字翻译。"),
                CreateDrawerInfoRow("OCR", "仅显示 AI 模型页中已启用且带视觉 OCR 能力的自定义模型。"),
                CreateDrawerInfoRow("翻译", "仅显示 AI 模型页中已启用且带文字翻译能力的自定义模型。"),
                CreateDrawerInfoRow("写回", "识别或翻译结果可复制、原位生成或插入到当前 CDR 页面。")
            }));
            return CreateDrawerScrollContent(sections);
        }

        private UIElement CreateDrawerGroup(string title, IEnumerable<UIElement> rows)
        {
            var group = new StackPanel();
            group.Children.Add(CreateDrawerSectionLabel(title));
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 10)
            };
            card.SetResourceReference(Border.BackgroundProperty, "MoyuBgElevated");
            var stack = new StackPanel();
            var index = 0;
            foreach (var row in rows)
            {
                if (index > 0)
                {
                    stack.Children.Add(CreateDrawerInnerSeparator());
                }

                stack.Children.Add(row);
                index++;
            }

            card.Child = stack;
            group.Children.Add(card);
            return group;
        }

        private ComboBox CreateOcrEngineCombo()
        {
            var combo = new ComboBox
            {
                Width = 160,
                Height = 28,
                IsEditable = false,
                Cursor = Cursors.Arrow
            };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");

            var localItem = new ComboBoxItem
            {
                Content = "本地 OCR",
                Tag = OcrEngineOptions.RapidOcr
            };
            combo.Items.Add(localItem);

            var choices = CreateSmartTranslateModelChoices(AiModelCapabilities.VisionOcr);
            foreach (var choice in choices)
            {
                combo.Items.Add(new ComboBoxItem
                {
                    Content = choice.Label,
                    Tag = choice
                });
            }

            if (string.Equals(_config.SmartTranslate.OcrEngine, OcrEngineOptions.RapidOcr, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = localItem;
            }
            else
            {
                var selectedChoice = choices.FirstOrDefault(item =>
                    string.Equals(item.Model.Id, _config.SmartTranslate.SelectedOcrCustomModelId, StringComparison.OrdinalIgnoreCase))
                    ?? choices.FirstOrDefault();
                combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => ReferenceEquals(item.Tag, selectedChoice))
                    ?? localItem;
            }

            combo.SelectionChanged += (sender, args) =>
            {
                if (combo.SelectedItem is not ComboBoxItem item)
                {
                    return;
                }

                if (item.Tag is string engine && string.Equals(engine, OcrEngineOptions.RapidOcr, StringComparison.OrdinalIgnoreCase))
                {
                    _config.SmartTranslate.OcrEngine = OcrEngineOptions.RapidOcr;
                }
                else if (item.Tag is SmartTranslateModelChoice choice)
                {
                    ApplySmartTranslateModelChoice(choice, true);
                }

                SaveConfig();
                RequestStatus("设置已保存", NativeToolStatusKind.Success);
            };

            return combo;
        }

        private ComboBox CreateTranslationEngineCombo()
        {
            return CreateCapabilityModelCombo(
                AiModelCapabilities.TextTranslate,
                _config.SmartTranslate.SelectedTranslationCustomModelId,
                160,
                choice => ApplySmartTranslateModelChoice(choice, false));
        }

        private ComboBox CreateCapabilityModelCombo(string capability, string selectedId, double width, Action<SmartTranslateModelChoice> apply)
        {
            var combo = new ComboBox
            {
                Width = width,
                Height = 28,
                IsEditable = false,
                Cursor = Cursors.Arrow
            };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");

            var choices = CreateSmartTranslateModelChoices(capability);
            if (choices.Count == 0)
            {
                combo.Items.Add(new ComboBoxItem
                {
                    Content = "暂无可用模型",
                    Tag = null
                });
                combo.SelectedIndex = 0;
                combo.IsEnabled = false;
                return combo;
            }

            foreach (var choice in choices)
            {
                combo.Items.Add(new ComboBoxItem
                {
                    Content = choice.Label,
                    Tag = choice
                });
            }

            var selectedChoice = choices.FirstOrDefault(item => string.Equals(item.Model.Id, selectedId, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => ReferenceEquals(item.Tag, selectedChoice)) ?? combo.Items[0];
            combo.SelectionChanged += (sender, args) =>
            {
                if (combo.SelectedItem is ComboBoxItem { Tag: SmartTranslateModelChoice model })
                {
                    apply(model);
                    SaveConfig();
                    RequestStatus("设置已保存", NativeToolStatusKind.Success);
                }
            };
            return combo;
        }
        private ComboBox CreateTargetLanguageCombo()
        {
            var combo = new ComboBox
            {
                Width = 84,
                Height = 28,
                IsEditable = false,
                Cursor = Cursors.Arrow
            };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");
            foreach (var language in Languages.Where(item => item.Code != "auto"))
            {
                combo.Items.Add(new ComboBoxItem
                {
                    Content = language.Label,
                    Tag = language.Code
                });
            }

            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag as string, _targetLanguage, StringComparison.OrdinalIgnoreCase))
                ?? combo.Items.OfType<ComboBoxItem>().FirstOrDefault();
            combo.SelectionChanged += (sender, args) =>
            {
                if (combo.SelectedItem is ComboBoxItem item && item.Tag is string code)
                {
                    _targetLanguage = code;
                    RefreshLanguageButtons();
                    SaveConfig();
                    RequestStatus("设置已保存", NativeToolStatusKind.Success);
                }
            };
            return combo;
        }

        private ComboBox CreateMappedDrawerCombo(IEnumerable<DrawerOption> options, string selectedValue, double width, Action<string> changed)
        {
            var combo = new ComboBox
            {
                Width = width,
                Height = 28,
                IsEditable = false,
                Cursor = Cursors.Arrow
            };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");
            foreach (var option in options)
            {
                combo.Items.Add(new ComboBoxItem
                {
                    Content = option.Label,
                    Tag = option.Value
                });
            }

            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>()
                .FirstOrDefault(item => string.Equals(item.Tag as string, selectedValue, StringComparison.OrdinalIgnoreCase))
                ?? combo.Items.OfType<ComboBoxItem>().FirstOrDefault();
            combo.SelectionChanged += (sender, args) =>
            {
                if (combo.SelectedItem is ComboBoxItem item && item.Tag is string value)
                {
                    changed(value);
                    RequestStatus("设置已保存", NativeToolStatusKind.Success);
                }
            };
            return combo;
        }

        private CheckBox CreatePersistentSwitch(bool isChecked, Action<bool> changed)
        {
            var checkBox = CreateDrawerSwitch(isChecked);
            checkBox.Click += (sender, args) =>
            {
                changed(checkBox.IsChecked == true);
                RequestStatus("设置已保存", NativeToolStatusKind.Success);
            };
            return checkBox;
        }

        private UIElement CreateGeneralSettingsDrawerPage()
        {
            var sections = new StackPanel();
            sections.Children.Add(CreateDrawerSectionLabel("引擎配置"));
            sections.Children.Add(CreateDrawerSettingRow("OCR 引擎", "文字识别核心引擎，影响识别精度与速度", CreateOcrEngineCombo()));
            sections.Children.Add(CreateDrawerSettingRow("翻译引擎", "翻译功能后端引擎", CreateTranslationEngineCombo()));
            sections.Children.Add(CreateDrawerSeparator());
            sections.Children.Add(CreateDrawerSectionLabel("识别设置"));
            sections.Children.Add(CreateDrawerSettingRow("自动检测语言", "自动识别原文语种", CreateDrawerSwitch(true)));
            sections.Children.Add(CreateDrawerSettingRow("保留排版格式", "识别时保留原文的字体、字号、颜色", CreateDrawerSwitch(true)));
            sections.Children.Add(CreateDrawerSeparator());
            sections.Children.Add(CreateDrawerSectionLabel("翻译设置"));
            sections.Children.Add(CreateDrawerSettingRow("默认目标语言", "手动翻译时的目标语言", CreateDrawerCombo(Languages.Where(item => item.Code != "auto").Select(item => item.Label), GetLanguageLabel(_targetLanguage), 84)));
            sections.Children.Add(CreateDrawerSettingRow("自动翻译", "识别后自动翻译，默认关闭，避免浪费算力/积分", CreateDrawerSwitch(false)));
            return CreateDrawerScrollContent(sections);
        }

        private UIElement CreateAdvancedSettingsDrawerPage()
        {
            var sections = new StackPanel();
            sections.Children.Add(CreateDrawerSectionLabel("智能纠正"));
            sections.Children.Add(CreateDrawerSettingRow("智能纠正", "识别后自动修正错别字、标点、断句错误", CreateDrawerSwitch(true)));
            sections.Children.Add(CreateDrawerSettingRow("纠错力度", "控制智能纠正的干预程度", CreateDrawerCombo(new[] { "标准 · 错字+标点+断句", "轻量 · 仅明显错字", "严格 · 语义与格式" }, "标准 · 错字+标点+断句", 160)));
            sections.Children.Add(CreateDrawerSeparator());
            sections.Children.Add(CreateDrawerSectionLabel("翻译风格"));
            sections.Children.Add(CreateDrawerSettingRow("翻译风格", "翻译结果的语言风格偏好", CreateDrawerCombo(new[] { "自然流畅", "忠实原文", "商务正式", "简洁口语" }, "自然流畅", 112)));
            sections.Children.Add(CreateDrawerSeparator());
            sections.Children.Add(CreateDrawerSectionLabel("外观"));
            sections.Children.Add(CreateDrawerSettingRow("主题", "浅色 / 深色模式", CreateDrawerCombo(new[] { "浅色", "深色", "跟随系统" }, "浅色", 84)));
            return CreateDrawerScrollContent(sections);
        }

        private UIElement CreateAboutSettingsDrawerPage()
        {
            var sections = new StackPanel();
            sections.Children.Add(CreateDrawerSectionLabel("关于"));
            sections.Children.Add(CreateDrawerInfoRow("AI 智能文字识别", "用于 CorelDRAW 画布文字识别、截图识别和文字翻译。"));
            sections.Children.Add(CreateDrawerInfoRow("OCR", "仅显示 AI 模型页中已启用且带视觉 OCR 能力的自定义模型。"));
            sections.Children.Add(CreateDrawerInfoRow("翻译", "仅显示 AI 模型页中已启用且带文字翻译能力的自定义模型。"));
            sections.Children.Add(CreateDrawerInfoRow("写回", "识别或翻译结果可复制、原位生成或插入到当前 CDR 页面。"));
            return CreateDrawerScrollContent(sections);
        }

        private UIElement CreateHistoryDrawerPage(string page)
        {
            var sections = new StackPanel();
            if (string.Equals(page, "翻译", StringComparison.Ordinal))
            {
                var currentRows = new List<UIElement>();
                if (!string.IsNullOrWhiteSpace(_quickOutputTextBox.Text))
                {
                    currentRows.Add(CreateDrawerActionRow("当前翻译", TrimPreview(_quickOutputTextBox.Text), "Copy", () => Clipboard.SetText(_quickOutputTextBox.Text.Trim())));
                }

                var historyRows = new List<UIElement>();
                foreach (var card in _cards.Take(8))
                {
                    historyRows.Add(CreateDrawerActionRow("历史译文", TrimPreview(card.Text), "Text", () =>
                    {
                        _quickOutputTextBox.Text = card.Text;
                        SetQuickViewMode("Translation");
                        RefreshQuickOutputActions();
                    }));
                }

                if (currentRows.Count > 0)
                {
                    sections.Children.Add(CreateDrawerGroup("当前内容", currentRows));
                }

                if (historyRows.Count > 0)
                {
                    sections.Children.Add(CreateDrawerGroup("历史记录", historyRows));
                }

                if (sections.Children.Count == 0)
                {
                    sections.Children.Add(CreateDrawerEmptyState("暂无翻译历史"));
                }

                return CreateDrawerScrollContent(sections);
            }

            var recognitionRows = new List<UIElement>();
            if (!string.IsNullOrWhiteSpace(_quickSourceTextBox.Text))
            {
                recognitionRows.Add(CreateDrawerActionRow("当前识别", TrimPreview(_quickSourceTextBox.Text), "Copy", () => Clipboard.SetText(_quickSourceTextBox.Text.Trim())));
            }

            if (recognitionRows.Count > 0)
            {
                sections.Children.Add(CreateDrawerGroup("当前内容", recognitionRows));
            }

            if (sections.Children.Count == 0)
            {
                sections.Children.Add(CreateDrawerEmptyState("暂无识别历史"));
            }

            return CreateDrawerScrollContent(sections);
        }

        private void ClearDrawerHistoryPage(string page)
        {
            if (string.Equals(page, "翻译", StringComparison.Ordinal))
            {
                _quickOutputTextBox.Clear();
                _cards.Clear();
                RefreshCards();
                RefreshQuickOutputActions();
                RequestStatus("翻译历史已清空", NativeToolStatusKind.Neutral);
                return;
            }

            _quickSourceTextBox.Clear();
            RefreshQuickOutputActions();
            RequestStatus("识别历史已清空", NativeToolStatusKind.Neutral);
        }

        private UIElement CreateDrawerScrollContent(UIElement content)
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false,
                Content = content
            };
            scroll.SetResourceReference(StyleProperty, "MoyuOverlayScrollViewer");
            return scroll;
        }

        private UIElement CreateDrawerSectionLabel(string text)
        {
            var block = CreateMutedText(text);
            block.FontSize = 11;
            block.Margin = new Thickness(0, 12, 0, 8);
            return block;
        }

        private UIElement CreateDrawerSettingRow(string title, string description, UIElement editor)
        {
            var row = new Grid
            {
                MinHeight = 54,
                Margin = new Thickness(0, 0, 8, 0)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            text.Children.Add(titleBlock);
            var desc = CreateMutedText(description);
            desc.FontSize = 11;
            desc.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(desc);
            row.Children.Add(text);

            if (editor is FrameworkElement element)
            {
                element.VerticalAlignment = VerticalAlignment.Center;
            }

            Grid.SetColumn(editor, 1);
            row.Children.Add(editor);
            return row;
        }

        private UIElement CreateDrawerInfoRow(string title, string description)
        {
            var text = new StackPanel
            {
                MinHeight = 48,
                Margin = new Thickness(0, 0, 8, 8)
            };
            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            text.Children.Add(titleBlock);
            var desc = CreateMutedText(description);
            desc.FontSize = 11;
            desc.TextWrapping = TextWrapping.Wrap;
            desc.Margin = new Thickness(0, 4, 0, 0);
            text.Children.Add(desc);
            return text;
        }

        private ComboBox CreateDrawerCombo(IEnumerable<string> items, string selected, double width)
        {
            var combo = new ComboBox
            {
                Width = width,
                Height = 28,
                IsEditable = false,
                Cursor = Cursors.Arrow
            };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");
            foreach (var item in items)
            {
                combo.Items.Add(item);
            }

            combo.SelectedItem = selected;
            if (combo.SelectedIndex < 0 && combo.Items.Count > 0)
            {
                combo.SelectedIndex = 0;
            }

            return combo;
        }

        private CheckBox CreateDrawerSwitch(bool isChecked)
        {
            var checkBox = new CheckBox
            {
                IsChecked = isChecked,
                VerticalAlignment = VerticalAlignment.Center
            };
            checkBox.SetResourceReference(StyleProperty, "MoyuSwitch");
            return checkBox;
        }

        private UIElement CreateDrawerSeparator()
        {
            var line = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 4, 8, 4)
            };
            line.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            return line;
        }

        private UIElement CreateDrawerInnerSeparator()
        {
            var line = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 2, 0, 2)
            };
            line.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            return line;
        }

        private UIElement CreateSettingsDrawerContent()
        {
            var root = new StackPanel();
            root.Children.Add(CreateDrawerActionRow("智能翻译设置", "选择识别引擎和翻译引擎", "SettingConfig", ShowModelConfigDialog));
            root.Children.Add(CreateDrawerActionRow("清空当前内容", "清空识别与翻译文本", "Delete", ClearQuickTranslateText));
            return root;
        }

        private UIElement CreateHistoryDrawerContent()
        {
            var root = new StackPanel();
            if (!string.IsNullOrWhiteSpace(_quickSourceTextBox.Text))
            {
                root.Children.Add(CreateDrawerActionRow("复制识别内容", TrimPreview(_quickSourceTextBox.Text), "Copy", () => Clipboard.SetText(_quickSourceTextBox.Text.Trim())));
            }

            if (!string.IsNullOrWhiteSpace(_quickOutputTextBox.Text))
            {
                root.Children.Add(CreateDrawerActionRow("复制翻译内容", TrimPreview(_quickOutputTextBox.Text), "Copy", () => Clipboard.SetText(_quickOutputTextBox.Text.Trim())));
            }

            if (_cards.Count == 0)
            {
                root.Children.Add(CreateDrawerEmptyState("暂无历史记录"));
            }
            else
            {
                foreach (var card in _cards.Take(6))
                {
                    root.Children.Add(CreateDrawerActionRow("恢复历史译文", TrimPreview(card.Text), "Text", () =>
                    {
                        _quickOutputTextBox.Text = card.Text;
                        SetQuickViewMode("Translation");
                        RefreshQuickOutputActions();
                    }));
                }

                root.Children.Add(CreateDrawerActionRow("清空全部记录", "删除当前会话历史", "Delete", () =>
                {
                    _cards.Clear();
                    RefreshCards();
                    RequestStatus("历史已清空", NativeToolStatusKind.Neutral);
                }, true));
            }

            return root;
        }

        private UIElement CreateDrawerActionRow(string title, string description, string iconName, Action action, bool danger = false)
        {
            var button = new Button
            {
                MinHeight = 42,
                Padding = new Thickness(8, 4, 8, 4),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            button.SetResourceReference(Control.ForegroundProperty, danger ? "MoyuAccentDanger" : "MoyuTextPrimary");
            button.Click += (sender, args) => action();

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(NativeIconPark.CreateBound(iconName, 14, new Thickness(0, 0, 8, 0)));

            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis });
            var desc = CreateMutedText(description);
            desc.FontSize = 11;
            desc.Margin = new Thickness(0, 3, 0, 0);
            text.Children.Add(desc);
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            button.Content = row;
            return button;
        }

        private UIElement CreateDrawerEmptyState(string text)
        {
            var block = CreateMutedText(text);
            block.Margin = new Thickness(8, 6, 0, 6);
            return block;
        }

        private static string TrimPreview(string text)
        {
            var value = (text ?? string.Empty).Trim().Replace("\r", " ").Replace("\n", " ");
            return value.Length > 34 ? value.Substring(0, 34) + "..." : value;
        }

        private Grid CreateInputArea(bool polish)
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var input = polish ? (UIElement)_polishSourceTextBox : _quickSourceTextBox;
            if (input is FrameworkElement inputElement)
            {
                inputElement.Margin = new Thickness(16, 12, 16, 0);
            }
            Grid.SetRow(input, 0);
            root.Children.Add(input);

            var footer = polish ? CreatePolishFooter() : CreateQuickFooter();
            footer.Margin = new Thickness(16, 8, 16, 16);
            Grid.SetRow(footer, 1);
            root.Children.Add(footer);
            return root;
        }

        private UIElement CreateQuickInputStack()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetRow(_quickSourceTextBox, 0);
            root.Children.Add(_quickSourceTextBox);

            var line = new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8) };
            line.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            Grid.SetRow(line, 1);
            root.Children.Add(line);
            return root;
        }

        private FrameworkElement CreateQuickFooter()
        {
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(CreateInlineIconButton("选中获取", "TablerArrowsMove", () => _ = ReadSelectionTextAsync()));
            left.Children.Add(CreateDivider());
            left.Children.Add(_captureButton);
            Grid.SetColumn(left, 0);
            root.Children.Add(left);

            var lang = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            lang.Children.Add(_sourceLanguageButton);
            lang.Children.Add(NativeIconPark.Create("Right", 13, "MoyuTextTertiary", new Thickness(8, 0, 8, 0)));
            lang.Children.Add(_targetLanguageButton);
            _quickSendButton.Margin = new Thickness(8, 0, 0, 0);
            lang.Children.Add(_quickSendButton);
            Grid.SetColumn(lang, 2);
            root.Children.Add(lang);
            return root;
        }

        private StackPanel CreateQuickOutputActions()
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
            actions.Children.Add(CreateMiniActionButton("原位生成", "Export", async () => await GenerateSelectedWritebackTextAsync().ConfigureAwait(true), new Thickness(0), true));
            actions.Children.Add(CreateMiniActionButton("复制", "Copy", CopySelectedWritebackText, new Thickness(6, 0, 0, 0)));
            return actions;
        }

        private void CopySelectedWritebackText()
        {
            var text = GetSelectedWritebackText();
            if (!string.IsNullOrWhiteSpace(text))
            {
                Clipboard.SetText(text);
                RequestStatus("已复制", NativeToolStatusKind.Success);
                return;
            }

            RequestStatus(_writebackUsesTranslation ? "暂无可复制的翻译内容" : "暂无可复制的识别内容", NativeToolStatusKind.Neutral);
        }

        private async Task GenerateSelectedWritebackTextAsync()
        {
            var text = GetSelectedWritebackText();
            if (string.IsNullOrWhiteSpace(text))
            {
                RequestStatus(_writebackUsesTranslation ? "暂无可生成的翻译内容" : "暂无可生成的识别内容", NativeToolStatusKind.Neutral);
                return;
            }

            await ExecutePanelCommandAsync(Actions.SmartTranslateInsertText, CreateWritebackInsertPayload(text, true), response =>
            {
                RequestStatus(response.Message ?? "文本已生成", NativeToolStatusKind.Success);
            }).ConfigureAwait(true);
        }

        private async Task InsertRecognizedSelectionTextAsync(string text)
        {
            await ExecutePanelCommandAsync(Actions.SmartTranslateInsertText, CreateWritebackInsertPayload(text, true), response =>
            {
                RequestStatus(response.Message ?? "\u5df2\u539f\u4f4d\u751f\u6210\u8bc6\u522b\u6587\u5b57", NativeToolStatusKind.Success);
            }).ConfigureAwait(true);
        }

        private JObject CreateWritebackInsertPayload(string text, bool useSelectionOrigin)
        {
            var payload = new JObject
            {
                ["text"] = text,
                ["useSelectionOrigin"] = useSelectionOrigin,
                ["offsetX"] = _writebackOffsetX,
                ["offsetY"] = _writebackOffsetY,
                ["deleteOriginal"] = _writebackDeleteOriginal,
                ["fontName"] = _typographyFontName,
                ["textColor"] = _typographyColor
            };

            if (useSelectionOrigin
                && !_writebackUsesTranslation
                && string.Equals(text.Trim(), _lastOcrLayoutText, StringComparison.Ordinal)
                && _lastOcrLayoutLines != null
                && _lastOcrLayoutBounds != null)
            {
                payload["ocrLayoutLines"] = new JArray(_lastOcrLayoutLines.Select(item => item.DeepClone()));
                foreach (var property in _lastOcrLayoutBounds.Properties())
                {
                    payload[property.Name] = property.Value.DeepClone();
                }
            }

            return payload;
        }

        private void RefreshQuickOutputActions()
        {
            if (_writebackTargetLabel != null)
            {
                _writebackTargetLabel.Text = _writebackUsesTranslation ? "翻译" : "识别";
            }

            var hasText = !string.IsNullOrWhiteSpace(GetSelectedWritebackText());
            foreach (Button button in _quickOutputActions.Children.OfType<Button>())
            {
                button.IsEnabled = hasText;
            }
        }

        private string GetSelectedWritebackText()
        {
            return (_writebackUsesTranslation ? _quickOutputTextBox.Text : _quickSourceTextBox.Text).Trim();
        }

        private FrameworkElement CreatePolishFooter()
        {
            var shell = new Border
            {
                Height = 70,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 0, 16, 0),
                ClipToBounds = true
            };
            shell.SetResourceReference(Border.BackgroundProperty, "MoyuBgElevated");

            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _followUpTextBox.Height = 36;
            _followUpTextBox.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_followUpTextBox, 0);
            root.Children.Add(_followUpTextBox);

            _sendButton.Margin = new Thickness(8, 0, 0, 0);
            _sendButton.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_sendButton, 1);
            root.Children.Add(_sendButton);
            shell.Child = root;
            return shell;
        }

        private TextBox CreateLargeTextBox(string placeholder)
        {
            var box = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                FontSize = 13,
                MinHeight = 72,
                Tag = placeholder,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            box.SetResourceReference(StyleProperty, "MoyuTextArea");
            box.SetResourceReference(Control.ForegroundProperty, "MoyuTextPrimary");
            box.SetResourceReference(Control.BorderBrushProperty, "MoyuBorderDefault");
            box.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            MoyuRoundedCaret.SetIsEnabled(box, true);
            MoyuRoundedCaret.SetWidth(box, 2);
            return box;
        }

        private TextBox CreateReadOnlyOutputTextBox()
        {
            var box = CreateLargeTextBox(string.Empty);
            box.IsReadOnly = true;
            box.FontSize = 20;
            box.MinHeight = 96;
            box.Cursor = Cursors.Arrow;
            box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            return box;
        }

        private Button CreateModeButton(string text, string mode)
        {
            var button = new Button
            {
                Content = text,
                Height = 24,
                MinWidth = 74,
                Padding = new Thickness(12, 0, 12, 0),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Arrow
            };
            button.Click += (sender, args) =>
            {
                _mode = mode;
                SaveConfig();
                RefreshModeButtons();
                RefreshModeLayout();
            };
            button.SetResourceReference(Control.ForegroundProperty, "MoyuTextSecondary");
            button.Background = Brushes.Transparent;
            return button;
        }

        private Button CreateMiniActionButton(string text, string iconName, Action action, Thickness? margin = null, bool primary = false)
        {
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(NativeIconPark.CreateBound(iconName, 12));
            content.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 11,
                Margin = new Thickness(4, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            var button = new Button
            {
                Height = 28,
                MinHeight = 28,
                MinWidth = 0,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = margin ?? new Thickness(0),
                Content = content,
                BorderThickness = primary ? new Thickness(0) : new Thickness(1),
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, primary ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private Button CreateLanguageButton(bool source)
        {
            var button = new Button
            {
                Height = CompactControlHeight,
                MinHeight = CompactControlHeight,
                MinWidth = 96,
                Padding = new Thickness(10, 0, 10, 0),
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => ShowLanguagePopup(button, source);
            return button;
        }

        private Button CreateInlineIconButton(string tooltip, string iconName, Action action, Thickness? margin = null)
        {
            var button = new Button
            {
                Width = CompactControlHeight,
                Height = CompactControlHeight,
                MinWidth = CompactControlHeight,
                MinHeight = CompactControlHeight,
                Padding = new Thickness(0),
                Margin = margin ?? new Thickness(0),
                ToolTip = tooltip,
                Content = NativeIconPark.CreateBound(iconName, 14),
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Click += (sender, args) => action();
            return button;
        }

        private Button CreateRoundIconButton(string tooltip, string iconName, Func<Task> action)
        {
            var button = new Button
            {
                Width = 38,
                Height = 38,
                Padding = new Thickness(0),
                ToolTip = tooltip,
                Content = NativeIconPark.CreateBound(iconName, 15),
                Cursor = Cursors.Arrow
            };
            button.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            button.Click += async (sender, args) => await action().ConfigureAwait(true);
            return button;
        }

        private static TextBlock CreateMutedText(string text)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            return block;
        }

        private Border CreateFooterStatusDot()
        {
            var dot = new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                VerticalAlignment = VerticalAlignment.Center
            };
            dot.SetResourceReference(Border.BackgroundProperty, "MoyuTextTertiary");
            return dot;
        }

        private Border CreateDivider()
        {
            var divider = new Border
            {
                Width = 1,
                Height = 18,
                Margin = new Thickness(8, 5, 8, 5)
            };
            divider.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            return divider;
        }

        private async Task ReadSelectionTextAsync()
        {
            if (_isExecuting)
            {
                return;
            }

            var recognizedText = string.Empty;
            var recognitionMode = string.Empty;
            _captureSegment?.Refresh(0);
            await ExecutePanelCommandAsync(Actions.SmartTranslateReadSelectionText, new JObject
            {
                ["autoCorrect"] = _config.SmartTranslate.OcrAutoCorrect
            }, response =>
            {
                var text = response.Payload.Value<string>("text") ?? string.Empty;
                recognizedText = text.Trim();
                recognitionMode = response.Payload.Value<string>("recognitionMode") ?? string.Empty;
                if (string.Equals(recognitionMode, "alreadyText", StringComparison.OrdinalIgnoreCase))
                {
                    ClearOcrLayout();
                    RequestStatus(response.Message ?? "当前选区已是可编辑文字，无需 OCR。", NativeToolStatusKind.Neutral);
                    return;
                }

                StoreOcrLayout(response.Payload, recognizedText);
                RequestStatus(response.Message ?? "已识别选中对象", NativeToolStatusKind.Success);
            }, SmartTranslateBusyArea.Recognition).ConfigureAwait(true);

            if (string.Equals(recognitionMode, "selectionImage", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(recognizedText))
            {
                await InsertRecognizedSelectionTextAsync(recognizedText).ConfigureAwait(true);
            }
        }

        private async Task CaptureSelectionAsync()
        {
            var screenshot = await CaptureScreenRegionAsync().ConfigureAwait(true);
            if (screenshot == null)
            {
                RequestStatus("已取消截图", NativeToolStatusKind.Neutral);
                return;
            }

            _captureSegment?.Refresh(1);
            await ExecutePanelCommandAsync(Actions.SmartTranslateCaptureSelectionImage, new JObject
            {
                ["imageData"] = screenshot.ImageData,
                ["mimeType"] = screenshot.MimeType,
                ["autoCorrect"] = _config.SmartTranslate.OcrAutoCorrect
            }, response =>
            {
                var text = response.Payload.Value<string>("text") ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(text))
                {
                    StoreOcrLayout(response.Payload, text.Trim());
                    RequestStatus(response.Message ?? "已识别区域文本；该模式暂不支持原位写回。", NativeToolStatusKind.Success);
                    return;
                }

                RequestStatus(response.Message ?? "已获取截图，请先完成模型配置", NativeToolStatusKind.Neutral);
            }, SmartTranslateBusyArea.Recognition).ConfigureAwait(true);
        }

        private async Task RunOcrAsync()
        {
            if (_isExecuting)
            {
                return;
            }

            if (string.Equals(_config.SmartTranslate.OcrInputMode, "capture", StringComparison.OrdinalIgnoreCase))
            {
                await CaptureSelectionAsync().ConfigureAwait(true);
                return;
            }

            await ReadSelectionTextAsync().ConfigureAwait(true);
        }

        private async Task CancelOcrAsync()
        {
            if (!_isExecuting)
            {
                return;
            }

            try
            {
                var response = await NativeToolCommandExecutor.CancelCurrentTaskAsync(CancellationToken.None).ConfigureAwait(true);
                RequestStatus(
                    response.Success ? "正在取消识别任务" : response.Message ?? "取消识别任务失败",
                    response.Success ? NativeToolStatusKind.Neutral : NativeToolStatusKind.Error);
            }
            catch (Exception ex)
            {
                RequestStatus(ex.Message, NativeToolStatusKind.Error);
            }
        }

        private void StoreOcrLayout(JObject payload, string text)
        {
            var lines = payload["ocrLayoutLines"] as JArray;
            if (lines == null || lines.Count == 0)
            {
                ClearOcrLayout();
                return;
            }

            _lastOcrLayoutText = text.Trim();
            _lastOcrLayoutLines = new JArray(lines.Select(item => item.DeepClone()));
            _lastOcrLayoutBounds = new JObject
            {
                ["ocrImageWidth"] = payload["ocrImageWidth"]?.DeepClone(),
                ["ocrImageHeight"] = payload["ocrImageHeight"]?.DeepClone(),
                ["ocrSelectionLeft"] = payload["ocrSelectionLeft"]?.DeepClone(),
                ["ocrSelectionTop"] = payload["ocrSelectionTop"]?.DeepClone(),
                ["ocrSelectionWidth"] = payload["ocrSelectionWidth"]?.DeepClone(),
                ["ocrSelectionHeight"] = payload["ocrSelectionHeight"]?.DeepClone()
            };
        }

        private void ClearOcrLayout()
        {
            _lastOcrLayoutText = string.Empty;
            _lastOcrLayoutLines = null;
            _lastOcrLayoutBounds = null;
        }

        private async Task<ScreenCaptureResult?> CaptureScreenRegionAsync()
        {
            var owner = Window.GetWindow(this);
            var previousVisibility = owner?.Visibility;
            try
            {
                if (owner != null)
                {
                    owner.Visibility = Visibility.Hidden;
                    await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    await Task.Delay(120).ConfigureAwait(true);
                }

                var overlay = new SmartTranslateScreenshotOverlayWindow();
                var accepted = overlay.ShowDialog() == true;
                return accepted ? overlay.Result : null;
            }
            finally
            {
                if (owner != null && previousVisibility.HasValue)
                {
                    owner.Visibility = previousVisibility.Value;
                    owner.Activate();
                }
            }
        }

        private async Task RunTranslateAsync()
        {
            if (_isExecuting)
            {
                return;
            }

            var sourceText = ActiveSourceTextBox.Text.Trim();
            var followUpText = _followUpTextBox.Text.Trim();
            var text = (_mode == "Polish" && !string.IsNullOrWhiteSpace(followUpText))
                ? followUpText
                : sourceText;
            if (string.IsNullOrWhiteSpace(text))
            {
                RequestStatus("请输入要处理的内容", NativeToolStatusKind.Neutral);
                return;
            }

            if (text.Length > MaxInputLength)
            {
                RequestStatus("文本过长，请分段处理", NativeToolStatusKind.Neutral);
                return;
            }

            var payload = new JObject
            {
                ["mode"] = _mode,
                ["sourceLanguage"] = _sourceLanguage,
                ["targetLanguage"] = _targetLanguage,
                ["inputText"] = text,
                ["provider"] = _config.SmartTranslate.Provider,
                ["endpoint"] = _config.SmartTranslate.Endpoint,
                ["model"] = _config.SmartTranslate.Model,
                ["apiFormat"] = "OpenAI"
            };

            if (_mode == "Polish"
                && !string.IsNullOrWhiteSpace(sourceText)
                && (!string.IsNullOrWhiteSpace(followUpText) || _cards.Count > 0))
            {
                var messages = new JArray
                {
                    new JObject
                    {
                        ["role"] = "user",
                        ["content"] = sourceText
                    }
                };

                foreach (var card in _cards)
                {
                    if (!string.IsNullOrWhiteSpace(card.Text))
                    {
                        messages.Add(new JObject
                        {
                            ["role"] = "assistant",
                            ["content"] = card.Text
                        });
                    }
                }

                payload["messages"] = messages;
            }

            await ExecutePanelCommandAsync(Actions.SmartTranslateRun, payload, response =>
            {
                var output = response.Payload.Value<string>("outputText") ?? string.Empty;
                var provider = response.Payload.Value<string>("provider") ?? _config.SmartTranslate.Provider;
                var model = response.Payload.Value<string>("model") ?? _config.SmartTranslate.Model;
                _pointsUsed = response.Payload.Value<int?>("pointsUsed") ?? _pointsUsed;
                _pointsTotal = response.Payload.Value<int?>("pointsTotal") ?? _pointsTotal;
                if (_mode == "QuickTranslate")
                {
                    _quickOutputTextBox.Text = output;
                    RefreshQuickOutputActions();
                    SetQuickViewMode("Split");
                }
                else
                {
                    AddResultCard(output, provider, model);
                }

                RefreshPoints();
                RequestStatus("翻译完成", NativeToolStatusKind.Success);
            }, _mode == "QuickTranslate" ? SmartTranslateBusyArea.Translation : SmartTranslateBusyArea.None).ConfigureAwait(true);
        }

        private async Task RunCorrectionAsync()
        {
            if (_isExecuting)
            {
                return;
            }

            var text = _quickSourceTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                RequestStatus("暂无可纠正的识别内容", NativeToolStatusKind.Neutral);
                return;
            }

            if (text.Length > MaxInputLength)
            {
                RequestStatus("文本过长，请分段处理", NativeToolStatusKind.Neutral);
                return;
            }

            var payload = new JObject
            {
                ["mode"] = "Polish",
                ["sourceLanguage"] = _sourceLanguage,
                ["targetLanguage"] = _targetLanguage,
                ["inputText"] = text,
                ["provider"] = _config.SmartTranslate.Provider,
                ["endpoint"] = _config.SmartTranslate.Endpoint,
                ["model"] = _config.SmartTranslate.Model,
                ["apiFormat"] = "OpenAI"
            };

            await ExecutePanelCommandAsync(Actions.SmartTranslateRun, payload, response =>
            {
                var output = response.Payload.Value<string>("outputText") ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(output))
                {
                    _quickSourceTextBox.Text = output;
                    SetQuickViewMode("Original");
                    RefreshQuickOutputActions();
                }

                RefreshPoints();
                RequestStatus("智能纠正完成", NativeToolStatusKind.Success);
            }, SmartTranslateBusyArea.Recognition).ConfigureAwait(true);
        }

        private async Task ExecutePanelCommandAsync(
            string action,
            JObject payload,
            Action<ResponseDto> onSuccess,
            SmartTranslateBusyArea busyArea = SmartTranslateBusyArea.None)
        {
            _isExecuting = true;
            _isRecognizing = busyArea == SmartTranslateBusyArea.Recognition;
            _isTranslating = busyArea == SmartTranslateBusyArea.Translation;
            RefreshExecutingState();
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(action, payload, CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    RequestStatus(response.Message ?? "操作失败", NativeToolStatusKind.Error);
                    return;
                }

                onSuccess(response);
            }
            catch (Exception ex)
            {
                RequestStatus(ex.Message, NativeToolStatusKind.Error);
            }
            finally
            {
                _isExecuting = false;
                _isRecognizing = false;
                _isTranslating = false;
                RefreshExecutingState();
            }
        }

        private void AddResultCard(string text, string provider, string model)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var card = new TranslateCard(text, provider, model);
            _cards.Add(card);
            while (_cards.Count > _config.SmartTranslate.HistoryLimit)
            {
                _cards.RemoveAt(0);
            }

            RefreshCards();
        }

        private void RefreshCards()
        {
            _polishResultStack.Children.Clear();
            if (_cards.Count == 0)
            {
                _polishResultStack.Children.Add(CreateEmptyState());
                return;
            }

            foreach (var card in _cards)
            {
                _polishResultStack.Children.Add(CreateResultCard(card));
            }
        }

        private UIElement CreateEmptyState()
        {
            var block = CreateMutedText("结果会显示在这里");
            block.Margin = new Thickness(16, 12, 0, 0);
            return block;
        }

        private UIElement CreateResultCard(TranslateCard card)
        {
            var border = new Border
            {
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(8),
                ContextMenu = CreateCardContextMenu(card)
            };
            border.SetResourceReference(Border.BackgroundProperty, "MoyuBgElevated");

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var meta = CreateMutedText("内容由 " + (string.IsNullOrWhiteSpace(card.Model) ? "AI" : card.Model) + " 输出");
            meta.Margin = new Thickness(0, 0, 0, 0);
            Grid.SetRow(meta, 0);
            root.Children.Add(meta);

            var body = new TextBlock
            {
                Text = card.Text,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Margin = new Thickness(0, 10, 0, 10)
            };
            body.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0)
            };
            actions.Children.Add(CreateInlineIconButton("复制译文", "Copy", () => Clipboard.SetText(card.Text)));
            actions.Children.Add(CreateDivider());
            actions.Children.Add(CreateInlineIconButton("替换原文", "Magic", async () => await ApplyCardAsync(card).ConfigureAwait(true)));
            actions.Children.Add(CreateInlineIconButton("插入到画布", "Export", async () => await InsertCardAsync(card).ConfigureAwait(true), new Thickness(4, 0, 0, 0)));
            Grid.SetRow(actions, 2);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Children.Add(actions);

            border.Child = root;
            return border;
        }

        private ContextMenu CreateCardContextMenu(TranslateCard card)
        {
            var menu = MoyuContextMenu.Create();
            menu.Items.Add(MoyuContextMenu.CreateMenuItem("删除", "Delete", () =>
            {
                _cards.Remove(card);
                RefreshCards();
            }, true));
            menu.Items.Add(MoyuContextMenu.CreateMenuItem("清空全部记录", "Delete", () =>
            {
                _cards.Clear();
                RefreshCards();
            }, true));
            return menu;
        }

        private async Task ApplyCardAsync(TranslateCard card)
        {
            await ExecutePanelCommandAsync(Actions.SmartTranslateApplyText, new JObject { ["text"] = card.Text }, response =>
            {
                RequestStatus(response.Message ?? "译文已替换", NativeToolStatusKind.Success);
            }).ConfigureAwait(true);
        }

        private async Task InsertCardAsync(TranslateCard card)
        {
            await ExecutePanelCommandAsync(Actions.SmartTranslateInsertText, new JObject { ["text"] = card.Text }, response =>
            {
                RequestStatus(response.Message ?? "译文已插入", NativeToolStatusKind.Success);
            }).ConfigureAwait(true);
        }

        private void ShowLanguagePopup(Button target, bool source)
        {
            var popup = new Popup
            {
                PlacementTarget = target,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                AllowsTransparency = true,
                VerticalOffset = 6
            };
            var panel = new UniformGrid
            {
                Columns = 5,
                Margin = new Thickness(8)
            };
            foreach (var language in Languages)
            {
                if (!source && language.Code == "auto")
                {
                    continue;
                }

                var button = new Button
                {
                    Content = language.Label,
                    MinWidth = 72,
                    Height = 28,
                    Margin = new Thickness(2),
                    Cursor = Cursors.Arrow
                };
                button.SetResourceReference(StyleProperty, language.Code == (source ? _sourceLanguage : _targetLanguage) ? "MoyuPrimaryButton" : "MoyuSecondaryButton");
                button.Click += (sender, args) =>
                {
                    if (source)
                    {
                        _sourceLanguage = language.Code;
                    }
                    else
                    {
                        _targetLanguage = language.Code;
                    }

                    SaveConfig();
                    RefreshLanguageButtons();
                    popup.IsOpen = false;
                };
                panel.Children.Add(button);
            }

            var shell = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(4),
                Child = panel
            };
            shell.SetResourceReference(Border.BackgroundProperty, "MoyuBgSurface");
            shell.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderDefault");
            shell.BorderThickness = new Thickness(1);
            NativePanelResourceLoader.MergeInto(shell);
            popup.Child = shell;
            popup.IsOpen = true;
        }

        private void ShowModelConfigDialog()
        {
            var dialog = new Window
            {
                Title = "AI 智能文字识别设置",
                Width = 384,
                Height = 460,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                WindowStyle = WindowStyle.None,
                Background = Brushes.Transparent,
                AllowsTransparency = true,
                ShowInTaskbar = false
            };
            NativePanelResourceLoader.MergeInto(dialog);

            var shell = new Border
            {
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true
            };
            shell.SetResourceReference(Border.BackgroundProperty, "MoyuBgSurface");
            shell.SetResourceReference(Border.BorderBrushProperty, "MoyuBorderDefault");
            shell.BorderThickness = new Thickness(1);
            void ApplyClip()
            {
                shell.Clip = new RectangleGeometry(new Rect(0, 0, shell.ActualWidth, shell.ActualHeight), 8, 8);
            }
            shell.Loaded += (sender, args) => ApplyClip();
            shell.SizeChanged += (sender, args) => ApplyClip();

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            var title = new TextBlock
            {
                Text = "AI 智能文字识别设置",
                FontSize = 16,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            Grid.SetColumn(title, 1);
            header.Children.Add(title);

            var close = new Button
            {
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Content = NativeIconPark.CreateBound("Close", 12),
                ToolTip = "关闭",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Arrow
            };
            close.SetResourceReference(StyleProperty, "MoyuWindowIconButton");
            close.Click += (sender, args) => dialog.Close();
            Grid.SetColumn(close, 2);
            header.Children.Add(close);
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var visualModelOptions = new List<SmartTranslateEngineOption>
            {
                SmartTranslateEngineOption.FromLocalOcr()
            };
            visualModelOptions.AddRange(
                CreateSmartTranslateModelChoices(AiModelCapabilities.VisionOcr)
                    .Select(SmartTranslateEngineOption.FromModel));
            var translationModelOptions = CreateSmartTranslateModelChoices(AiModelCapabilities.TextTranslate)
                .Select(SmartTranslateEngineOption.FromModel)
                .ToList();
            SmartTranslateEngineOption? selectedOcrOption = ResolveInitialOcrEngineOption(
                _config.SmartTranslate.OcrEngine,
                _config.SmartTranslate.SelectedOcrCustomModelId,
                visualModelOptions);
            SmartTranslateEngineOption? selectedTranslationOption = ResolveInitialEngineOption(_config.SmartTranslate.SelectedTranslationCustomModelId, translationModelOptions);
            var ocrButtons = new List<Button>();
            var translationButtons = new List<Button>();

            var sections = new StackPanel
            {
                Margin = new Thickness(16, 0, 16, 0)
            };
            sections.Children.Add(CreateSmartTranslateEngineSection(
                "识别引擎",
                visualModelOptions,
                "请先在 AI 模型页添加并勾选视觉 OCR 能力的模型",
                ocrButtons,
                () => selectedOcrOption,
                option =>
                {
                    selectedOcrOption = option;
                    if (option.IsLocalOcr)
                    {
                        _config.SmartTranslate.OcrEngine = OcrEngineOptions.RapidOcr;
                    }
                    else if (option.Model != null)
                    {
                        ApplySmartTranslateModelChoice(option.Model, true);
                    }
                    SaveConfig();
                    RefreshSmartTranslateEngineButtons(ocrButtons, selectedOcrOption);
                    RequestStatus("设置已保存", NativeToolStatusKind.Success);
                }));
            sections.Children.Add(CreateSmartTranslateEngineSection(
                "翻译引擎",
                translationModelOptions,
                "请先在 AI 模型页添加并勾选文字翻译能力的模型",
                translationButtons,
                () => selectedTranslationOption,
                option =>
                {
                    selectedTranslationOption = option;
                    ApplySmartTranslateModelChoice(option.Model!, false);
                    SaveConfig();
                    RefreshSmartTranslateEngineButtons(translationButtons, selectedTranslationOption);
                    RequestStatus("设置已保存", NativeToolStatusKind.Success);
                }));
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false,
                Content = sections
            };
            scroll.SetResourceReference(StyleProperty, "MoyuOverlayScrollViewer");
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            var footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var line = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Top
            };
            line.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            Grid.SetColumnSpan(line, 2);
            footer.Children.Add(line);

            var cancel = new Button
            {
                Content = "取消",
                Height = 28,
                Width = 72,
                FontSize = 12,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 14, 8, 0),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            cancel.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            cancel.Click += (sender, args) => dialog.Close();
            Grid.SetColumn(cancel, 0);
            footer.Children.Add(cancel);

            var ok = new Button
            {
                Content = "确定",
                Height = 28,
                Width = 72,
                FontSize = 12,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 14, 16, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            ok.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            ok.Click += (sender, args) =>
            {
                if (selectedTranslationOption?.Model != null)
                {
                    ApplySmartTranslateModelChoice(selectedTranslationOption.Model, false);
                }
                else
                {
                    _config.SmartTranslate.SelectedTranslationCustomModelId = string.Empty;
                }

                if (selectedOcrOption?.IsLocalOcr == true)
                {
                    _config.SmartTranslate.OcrEngine = OcrEngineOptions.RapidOcr;
                }
                else if (selectedOcrOption?.Model != null)
                {
                    ApplySmartTranslateModelChoice(selectedOcrOption.Model, true);
                }
                else
                {
                    _config.SmartTranslate.SelectedOcrCustomModelId = string.Empty;
                }

                SaveConfig();
                dialog.Close();
                RequestStatus("AI 智能文字识别设置已保存", NativeToolStatusKind.Success);
            };            Grid.SetColumn(ok, 1);
            footer.Children.Add(ok);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            shell.Child = root;
            dialog.Content = shell;
            dialog.ShowDialog();
        }

        private IReadOnlyList<SmartTranslateModelChoice> CreateSmartTranslateModelChoices()
        {
            return CreateSmartTranslateModelChoices(string.Empty);
        }

        private IReadOnlyList<SmartTranslateModelChoice> CreateSmartTranslateModelChoices(string capability)
        {
            _config.AiModels.Normalize(_config.SmartTranslate);
            return _config.AiModels.CustomModels
                .Where(item => item.Enabled
                    && !string.IsNullOrWhiteSpace(item.Endpoint)
                    && !string.IsNullOrWhiteSpace(item.ModelId)
                    && !string.IsNullOrWhiteSpace(item.GetApiKey())
                    && (string.IsNullOrWhiteSpace(capability) || item.HasCapability(capability)))
                .Select(item => new SmartTranslateModelChoice(item))
                .ToList();
        }

        private UIElement CreateSmartTranslateEngineSection(
            string title,
            IReadOnlyList<SmartTranslateEngineOption> addedOptions,
            string emptyText,
            List<Button> buttons,
            Func<SmartTranslateEngineOption?> getSelected,
            Action<SmartTranslateEngineOption> select)
        {
            var section = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 18)
            };

            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 8),
                VerticalAlignment = VerticalAlignment.Center
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            section.Children.Add(titleBlock);

            if (addedOptions.Count == 0)
            {
                var empty = CreateMutedText(emptyText);
                empty.Height = 28;
                empty.Margin = new Thickness(10, 0, 0, 0);
                section.Children.Add(empty);
                return section;
            }

            foreach (var option in addedOptions)
            {
                var button = CreateSmartTranslateEngineOptionButton(option, () => getSelected(), select);
                buttons.Add(button);
                section.Children.Add(button);
            }

            RefreshSmartTranslateEngineButtons(buttons, getSelected());
            return section;
        }

        private Button CreateSmartTranslateEngineOptionButton(
            SmartTranslateEngineOption option,
            Func<SmartTranslateEngineOption?> getSelected,
            Action<SmartTranslateEngineOption> select)
        {
            var button = new Button
            {
                Height = 40,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 0, 6),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Arrow,
                Tag = option
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            button.Content = CreateSmartTranslateEngineOptionContent(option);
            button.Click += (sender, args) =>
            {
                select(option);
                RefreshSmartTranslateEngineButtons(new[] { button }, getSelected());
            };
            ApplySmartTranslateEngineButtonState(button, ReferenceEquals(getSelected(), option));
            return button;
        }

        private UIElement CreateSmartTranslateEngineOptionContent(SmartTranslateEngineOption option)
        {
            var grid = new Grid
            {
                Width = 328
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });

            var name = new TextBlock
            {
                Text = option.Title,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            name.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            Grid.SetColumn(name, 0);
            grid.Children.Add(name);

            var meta = new TextBlock
            {
                Text = option.Meta,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            meta.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            Grid.SetColumn(meta, 1);
            grid.Children.Add(meta);

            var check = NativeIconPark.CreateBound("Check", 13);
            check.Visibility = Visibility.Collapsed;
            check.SetValue(FrameworkElement.NameProperty, "SelectedIcon");
            Grid.SetColumn(check, 2);
            grid.Children.Add(check);
            return grid;
        }

        private Border CreateSmartTranslateEngineSeparator()
        {
            var line = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 2, 0, 8)
            };
            line.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            return line;
        }

        private void RefreshSmartTranslateEngineButtons(IEnumerable<Button> buttons, SmartTranslateEngineOption? selected)
        {
            foreach (var button in buttons)
            {
                ApplySmartTranslateEngineButtonState(button, selected != null && ReferenceEquals(button.Tag, selected));
            }
        }

        private void ApplySmartTranslateEngineButtonState(Button button, bool active)
        {
            button.SetResourceReference(Control.BackgroundProperty, active ? "MoyuAccentPrimarySoft" : "MoyuBgElevated");
            button.SetResourceReference(Control.ForegroundProperty, active ? "MoyuAccentPrimary" : "MoyuTextPrimary");
            if (button.Content is Grid grid)
            {
                foreach (var child in grid.Children.OfType<FrameworkElement>())
                {
                    if (string.Equals(child.Name, "SelectedIcon", StringComparison.Ordinal))
                    {
                        child.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                    }
                }
            }
        }

        private static SmartTranslateEngineOption? ResolveInitialEngineOption(
            string selectedId,
            IReadOnlyList<SmartTranslateEngineOption> modelOptions)
        {
            return modelOptions.FirstOrDefault(item => item.Model != null
                    && string.Equals(item.Model.Model.Id, selectedId, StringComparison.OrdinalIgnoreCase))
                ?? modelOptions.FirstOrDefault();
        }

        private static SmartTranslateEngineOption? ResolveInitialOcrEngineOption(
            string engine,
            string selectedId,
            IReadOnlyList<SmartTranslateEngineOption> options)
        {
            if (string.Equals(engine, OcrEngineOptions.RapidOcr, StringComparison.OrdinalIgnoreCase))
            {
                return options.FirstOrDefault(item => item.IsLocalOcr)
                    ?? ResolveInitialEngineOption(selectedId, options);
            }

            return ResolveInitialEngineOption(
                       selectedId,
                       options.Where(item => !item.IsLocalOcr).ToList())
                   ?? options.FirstOrDefault(item => item.IsLocalOcr);
        }
        private ComboBox CreateSmartTranslateModelComboBox(IReadOnlyList<SmartTranslateModelChoice> choices, SmartTranslateModelChoice? selected)
        {
            var items = choices.Count == 0
                ? new[] { "暂无可用模型" }
                : choices.Select(item => item.Label).ToArray();
            return CreateDialogComboBox(items, selected?.Label ?? items[0], false);
        }

        private UIElement CreateSmartTranslateModelEmptyState(bool visible)
        {
            var block = CreateMutedText("请先在主面板 AI 模型页添加并启用模型");
            block.Margin = new Thickness(0, 0, 0, 12);
            block.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            return block;
        }

        private FrameworkElement CreateSmartTranslateSettingRow(string label, ComboBox combo)
        {
            var row = new Grid
            {
                Height = 50,
                Margin = new Thickness(0, 0, 0, 10)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var text = CreateDialogFieldLabel(label);
            text.FontSize = 12;
            text.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(text, 0);
            row.Children.Add(text);

            combo.Width = 232;
            combo.Height = 34;
            var shell = CreateDialogInputShell(232, 34);
            shell.VerticalAlignment = VerticalAlignment.Center;
            shell.HorizontalAlignment = HorizontalAlignment.Right;
            shell.Child = combo;
            Grid.SetColumn(shell, 1);
            row.Children.Add(shell);
            return row;
        }

        private SmartTranslateModelChoice? ResolveInitialSmartTranslateModelChoice(IReadOnlyList<SmartTranslateModelChoice> choices, string endpoint, string model)
        {
            if (choices.Count == 0)
            {
                return null;
            }

            var selected = choices.FirstOrDefault(item =>
                string.Equals(item.Model.Endpoint, endpoint, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.Model.ModelId, model, StringComparison.OrdinalIgnoreCase));
            if (selected != null)
            {
                return selected;
            }

            selected = choices.FirstOrDefault(item => string.Equals(item.Model.Id, _config.AiModels.DefaultCustomModelId, StringComparison.OrdinalIgnoreCase));
            return selected ?? choices[0];
        }

        private static SmartTranslateModelChoice? ResolveSelectedSmartTranslateModel(ComboBox combo, IReadOnlyList<SmartTranslateModelChoice> choices)
        {
            var selected = ((combo.SelectedItem as string) ?? combo.Text ?? string.Empty).Trim();
            return choices.FirstOrDefault(item => string.Equals(item.Label, selected, StringComparison.Ordinal))
                ?? choices.FirstOrDefault();
        }

        private void ApplySmartTranslateModelChoice(SmartTranslateModelChoice choice, bool vision)
        {
            var model = choice.Model;
            if (vision)
            {
                _config.SmartTranslate.OcrEngine = OcrEngineOptions.AiVision;
                _config.SmartTranslate.SelectedOcrCustomModelId = model.Id;
                _config.SmartTranslate.VisionProvider = model.Provider;
                _config.SmartTranslate.VisionEndpoint = model.Endpoint;
                _config.SmartTranslate.VisionModel = model.ModelId;
                _config.SmartTranslate.VisionApiFormat = "OpenAI";
                _config.SmartTranslate.VisionApiKeyProtected = model.ApiKeyProtected;
                return;
            }

            _config.SmartTranslate.SelectedTranslationCustomModelId = model.Id;
            _config.SmartTranslate.Provider = model.Provider;
            _config.SmartTranslate.Endpoint = model.Endpoint;
            _config.SmartTranslate.Model = model.ModelId;
            _config.SmartTranslate.ApiFormat = "OpenAI";
            _config.SmartTranslate.ApiKeyProtected = model.ApiKeyProtected;
        }

        private UIElement CreateModelConfigSection(
            string title,
            string providerLabel,
            ComboBox providerCombo,
            PasswordBox apiKey,
            TextBox apiKeyPlain,
            string modelLabel,
            ComboBox modelCombo,
            Func<string> resolveDocsUrl,
            Action refreshModels)
        {
            var card = CreateModelConfigCardShell(false, 236, 352);
            card.Margin = new Thickness(0, 0, 0, 12);
            card.Padding = new Thickness(12, 10, 12, 12);

            var root = new StackPanel();
            root.Children.Add(CreateModelSectionTitle(title));
            root.Children.Add(CreateDialogFieldLabel(providerLabel));

            providerCombo.Width = 328;
            providerCombo.Height = 36;
            var providerShell = CreateDialogInputShell(328, 36);
            providerShell.Margin = new Thickness(0, 6, 0, 10);
            providerShell.Child = providerCombo;
            root.Children.Add(providerShell);

            var apiHeader = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            apiHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            apiHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var apiLabel = CreateDialogFieldLabel("API KEY");
            Grid.SetColumn(apiLabel, 0);
            apiHeader.Children.Add(apiLabel);
            var link = new Button
            {
                Content = "获取 API key",
                Height = 18,
                Width = 86,
                FontSize = 8,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Arrow
            };
            link.SetResourceReference(Control.ForegroundProperty, "MoyuAccentPrimary");
            link.Click += (sender, args) => OpenExternalLink(resolveDocsUrl());
            Grid.SetColumn(link, 1);
            apiHeader.Children.Add(link);
            root.Children.Add(apiHeader);

            var apiShell = CreateDialogInputShell(328, 36);
            apiShell.Margin = new Thickness(0, 0, 0, 10);
            var apiGrid = new Grid();
            apiGrid.Children.Add(apiKey);
            apiGrid.Children.Add(apiKeyPlain);
            var toggle = CreateApiKeyVisibilityButton(apiKey, apiKeyPlain);
            toggle.HorizontalAlignment = HorizontalAlignment.Right;
            toggle.VerticalAlignment = VerticalAlignment.Center;
            toggle.Margin = new Thickness(0, 0, 7, 0);
            apiGrid.Children.Add(toggle);
            apiShell.Child = apiGrid;
            root.Children.Add(apiShell);

            root.Children.Add(CreateDialogFieldLabel(modelLabel));
            var modelRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            modelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            modelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            modelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            modelCombo.Width = 284;
            modelCombo.Height = 36;
            var modelShell = CreateDialogInputShell(284, 36);
            modelShell.Child = modelCombo;
            Grid.SetColumn(modelShell, 0);
            modelRow.Children.Add(modelShell);

            var refresh = new Button
            {
                Width = 36,
                Height = 36,
                Padding = new Thickness(0),
                Content = NativeIconPark.CreateBound("Refresh", 18),
                Cursor = Cursors.Arrow
            };
            refresh.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            refresh.Click += (sender, args) => refreshModels();
            Grid.SetColumn(refresh, 2);
            modelRow.Children.Add(refresh);
            root.Children.Add(modelRow);

            card.Child = root;
            return card;
        }

        private UIElement CreateOcrConfigSection(ComboBox engineCombo, ComboBox deviceCombo)
        {
            var card = CreateModelConfigCardShell(false, 112, 352);
            card.Margin = new Thickness(0, 0, 0, 12);
            card.Padding = new Thickness(12, 10, 12, 12);

            var root = new StackPanel();
            root.Children.Add(CreateModelSectionTitle("OCR \u8bc6\u522b\u5f15\u64ce"));

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });

            var engineStack = new StackPanel();
            engineStack.Children.Add(CreateDialogFieldLabel("\u8bc6\u522b\u5f15\u64ce"));
            engineCombo.Width = 232;
            engineCombo.Height = 36;
            var engineShell = CreateDialogInputShell(232, 36);
            engineShell.Margin = new Thickness(0, 6, 0, 0);
            engineShell.Child = engineCombo;
            engineStack.Children.Add(engineShell);
            Grid.SetColumn(engineStack, 0);
            row.Children.Add(engineStack);

            var deviceStack = new StackPanel();
            deviceStack.Children.Add(CreateDialogFieldLabel("\u8bbe\u5907"));
            deviceCombo.Width = 92;
            deviceCombo.Height = 36;
            var deviceShell = CreateDialogInputShell(92, 36);
            deviceShell.Margin = new Thickness(0, 6, 0, 0);
            deviceShell.Child = deviceCombo;
            deviceStack.Children.Add(deviceShell);
            Grid.SetColumn(deviceStack, 2);
            row.Children.Add(deviceStack);

            root.Children.Add(row);
            card.Child = root;
            return card;
        }

        private PasswordBox CreateDialogPasswordBox(string password)
        {
            var box = new PasswordBox
            {
                Password = password,
                PasswordChar = '\u25CF',
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(8, 0, 34, 0),
                FontSize = 12,
                Height = 36,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            box.SetResourceReference(Control.ForegroundProperty, "MoyuTextPrimary");
            return box;
        }

        private TextBlock CreateModelSectionTitle(string text)
        {
            var title = new TextBlock
            {
                Text = text,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10)
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return title;
        }

        private TextBlock CreateDialogFieldLabel(string text)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            return label;
        }
        private TextBox CreateDialogTextBox(string text)
        {
            var box = new TextBox
            {
                Text = text,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Padding = new Thickness(6, 0, 24, 0),
                FontSize = 10,
                Height = 22,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            box.SetResourceReference(Control.ForegroundProperty, "MoyuTextPrimary");
            box.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            return box;
        }

        private ComboBox CreateDialogComboBox(IEnumerable<string> items, string text, bool editable)
        {
            var combo = new ComboBox
            {
                ItemsSource = items.ToArray(),
                Text = text,
                IsEditable = editable,
                Height = 36,
                FontSize = 12,
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                MaxDropDownHeight = 180,
                Cursor = Cursors.Arrow
            };
            combo.SetResourceReference(StyleProperty, "MoyuComboBox");
            combo.SetResourceReference(Control.ForegroundProperty, "MoyuTextPrimary");
            return combo;
        }

        private UIElement CreateProviderConfigCard(ComboBox providerCombo)
        {
            var card = CreateModelConfigCardShell(false, 80);
            var root = new Canvas
            {
                Width = 352,
                Height = 80
            };

            root.Children.Add(CreateDialogLabel("模型供应商", 15, 8));
            var inputShell = CreateDialogInputShell(320, 36);
            inputShell.Child = providerCombo;
            Canvas.SetLeft(inputShell, 16);
            Canvas.SetTop(inputShell, 28);
            root.Children.Add(inputShell);
            card.Child = root;
            return card;
        }

        private UIElement CreateApiKeyConfigCard(PasswordBox apiKey, TextBox apiKeyPlain, Func<string> resolveDocsUrl)
        {
            var card = CreateModelConfigCardShell(true, 136);
            var root = new Canvas
            {
                Width = 352,
                Height = 136
            };

            root.Children.Add(CreateDialogLabel("API KEY", 15, 8));
            var link = new Button
            {
                Content = "获取 API key",
                Height = 18,
                Width = 86,
                FontSize = 8,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Arrow
            };
            link.SetResourceReference(Control.ForegroundProperty, "MoyuAccentPrimary");
            link.Click += (sender, args) => OpenExternalLink(resolveDocsUrl());
            Canvas.SetLeft(link, 250);
            Canvas.SetTop(link, 7);
            root.Children.Add(link);

            var inputShell = CreateDialogInputShell(320, 36);
            var inputGrid = new Grid();
            inputGrid.Children.Add(apiKey);
            inputGrid.Children.Add(apiKeyPlain);
            var toggle = CreateApiKeyVisibilityButton(apiKey, apiKeyPlain);
            toggle.HorizontalAlignment = HorizontalAlignment.Right;
            toggle.VerticalAlignment = VerticalAlignment.Center;
            toggle.Margin = new Thickness(0, 0, 7, 0);
            inputGrid.Children.Add(toggle);
            inputShell.Child = inputGrid;
            Canvas.SetLeft(inputShell, 16);
            Canvas.SetTop(inputShell, 32);
            root.Children.Add(inputShell);

            var divider = new Border
            {
                Width = 320,
                Height = 1
            };
            divider.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            Canvas.SetLeft(divider, 16);
            Canvas.SetTop(divider, 81);
            root.Children.Add(divider);

            var privacyIcon = NativeIconPark.Create("Info", 16, "MoyuAccentPrimary");
            Canvas.SetLeft(privacyIcon, 16);
            Canvas.SetTop(privacyIcon, 97);
            root.Children.Add(privacyIcon);

            var privacyTitle = CreateDialogCaption("隐私与安全承诺", 12, "MoyuTextPrimary");
            Canvas.SetLeft(privacyTitle, 39);
            Canvas.SetTop(privacyTitle, 96);
            root.Children.Add(privacyTitle);

            var privacy = CreateDialogCaption("API密钥存本地沙箱，请求直连无中转，您的数据安全有保障！", 8, "MoyuTextTertiary");
            Canvas.SetLeft(privacy, 39);
            Canvas.SetTop(privacy, 114);
            root.Children.Add(privacy);

            card.Child = root;
            return card;
        }

        private UIElement CreateDefaultModelConfigCard(ComboBox modelCombo, Action refreshModels)
        {
            var card = CreateModelConfigCardShell(false, 80);
            var root = new Canvas
            {
                Width = 352,
                Height = 80
            };

            root.Children.Add(CreateDialogLabel("默认模型", 15, 8));
            var inputShell = CreateDialogInputShell(277, 36);
            inputShell.Child = modelCombo;
            Canvas.SetLeft(inputShell, 16);
            Canvas.SetTop(inputShell, 32);
            root.Children.Add(inputShell);

            var refresh = new Button
            {
                Width = 36,
                Height = 36,
                Padding = new Thickness(0),
                Content = NativeIconPark.CreateBound("Refresh", 18),
                Cursor = Cursors.Arrow
            };
            refresh.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            refresh.Click += (sender, args) => refreshModels();
            Canvas.SetLeft(refresh, 300);
            Canvas.SetTop(refresh, 32);
            root.Children.Add(refresh);

            card.Child = root;
            return card;
        }

        private Button CreateApiKeyVisibilityButton(PasswordBox passwordBox, TextBox plainTextBox)
        {
            var button = new Button
            {
                Width = 24,
                Height = 24,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Content = NativeIconPark.CreateBound("PreviewOpen", 14),
                Cursor = Cursors.Arrow,
                ToolTip = "显示 / 隐藏 API Key"
            };
            button.SetResourceReference(Control.ForegroundProperty, "MoyuTextTertiary");
            button.Click += (sender, args) =>
            {
                if (plainTextBox.Visibility == Visibility.Visible)
                {
                    passwordBox.Password = plainTextBox.Text;
                    plainTextBox.Visibility = Visibility.Collapsed;
                    passwordBox.Visibility = Visibility.Visible;
                    button.Content = NativeIconPark.CreateBound("PreviewOpen", 14);
                }
                else
                {
                    plainTextBox.Text = passwordBox.Password;
                    passwordBox.Visibility = Visibility.Collapsed;
                    plainTextBox.Visibility = Visibility.Visible;
                    button.Content = NativeIconPark.CreateBound("PreviewClose", 14);
                }
            };
            return button;
        }

        private static void OpenExternalLink(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                // Opening docs is a convenience action; do not let shell failures affect CorelDRAW.
            }
        }

        private UIElement CreateModelConfigSelectorCard(string label, TextBox editor)
        {
            var card = CreateModelConfigCardShell(false);
            var root = new Canvas
            {
                Width = 222,
                Height = 61
            };

            root.Children.Add(CreateDialogLabel(label, 17, 7));
            var inputShell = CreateDialogInputShell();
            inputShell.Child = editor;
            Canvas.SetLeft(inputShell, 8);
            Canvas.SetTop(inputShell, 28);
            root.Children.Add(inputShell);

            var icon = NativeIconPark.Create("Down", 10, "MoyuTextTertiary");
            Canvas.SetLeft(icon, 195);
            Canvas.SetTop(icon, 36);
            root.Children.Add(icon);

            card.Child = root;
            return card;
        }

        private UIElement CreateApiKeyCard(PasswordBox apiKey)
        {
            var card = CreateModelConfigCardShell(true);
            var root = new Canvas
            {
                Width = 222,
                Height = 61
            };

            root.Children.Add(CreateDialogLabel("API KEY", 17, 7));
            var link = CreateDialogCaption("获取 API key", 7, "MoyuTextTertiary");
            Canvas.SetLeft(link, 162);
            Canvas.SetTop(link, 9);
            root.Children.Add(link);

            var inputShell = CreateDialogInputShell();
            inputShell.Child = apiKey;
            Canvas.SetLeft(inputShell, 8);
            Canvas.SetTop(inputShell, 28);
            root.Children.Add(inputShell);

            var clear = new Button
            {
                Width = 18,
                Height = 18,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Content = NativeIconPark.CreateBound("Close", 10),
                Cursor = Cursors.Arrow
            };
            clear.Click += (sender, args) => apiKey.Password = string.Empty;
            Canvas.SetLeft(clear, 194);
            Canvas.SetTop(clear, 31);
            root.Children.Add(clear);

            card.Child = root;
            return card;
        }

        private Border CreateModelConfigCardShell(bool accent)
        {
            return CreateModelConfigCardShell(accent, 61, 222);
        }

        private Border CreateModelConfigCardShell(bool accent, double height)
        {
            return CreateModelConfigCardShell(accent, height, 352);
        }

        private Border CreateModelConfigCardShell(bool accent, double height, double width)
        {
            var card = new Border
            {
                Width = width,
                Height = height,
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true
            };
            card.SetResourceReference(Border.BackgroundProperty, accent ? "MoyuAccentPrimarySoft" : "MoyuBgElevated");
            return card;
        }

        private Border CreateDialogInputShell()
        {
            return CreateDialogInputShell(206, 23);
        }

        private Border CreateDialogInputShell(double width, double height)
        {
            var shell = new Border
            {
                Width = width,
                Height = height,
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true
            };
            shell.SetResourceReference(Border.BackgroundProperty, "MoyuBgBase");
            return shell;
        }

        private UIElement CreateDialogLabel(string text, double left, double top)
        {
            var label = CreateDialogCaption(text, 10, "MoyuTextPrimary");
            Canvas.SetLeft(label, left);
            Canvas.SetTop(label, top);
            return label;
        }

        private TextBlock CreateDialogCaption(string text, double fontSize, string foregroundKey)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, foregroundKey);
            return block;
        }

        private void RefreshModeButtons()
        {
            ApplyModeButtonState(_quickModeButton, _mode == "QuickTranslate");
            ApplyModeButtonState(_polishModeButton, _mode == "Polish");
        }

        private static void ApplyModeButtonState(Button button, bool active)
        {
            if (active)
            {
                button.SetResourceReference(Control.BackgroundProperty, "MoyuAccentPrimary");
            }
            else
            {
                button.Background = Brushes.Transparent;
            }
            button.SetResourceReference(Control.ForegroundProperty, active ? "MoyuTextOnAccent" : "MoyuTextSecondary");
        }

        private void RefreshModeLayout()
        {
            _quickContentView.Visibility = _mode == "QuickTranslate" ? Visibility.Visible : Visibility.Collapsed;
            _polishContentView.Visibility = _mode == "Polish" ? Visibility.Visible : Visibility.Collapsed;
            RefreshCards();
        }

        private void RefreshLanguageButtons()
        {
            _sourceLanguageButton.Content = CreateLanguageButtonContent(GetLanguageLabel(_sourceLanguage));
            _targetLanguageButton.Content = CreateLanguageButtonContent(GetLanguageLabel(_targetLanguage));
            _polishTargetLanguageButton.Content = CreateLanguageButtonContent(GetLanguageLabel(_targetLanguage));
        }

        private UIElement CreateLanguageButtonContent(string text)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock
            {
                Text = text,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 0);
            grid.Children.Add(label);
            var icon = NativeIconPark.Create("Down", 10, "MoyuTextTertiary", new Thickness(8, 0, 0, 0));
            Grid.SetColumn(icon, 1);
            grid.Children.Add(icon);
            return grid;
        }

        private void RefreshPoints()
        {
            _pointsText.Text = "自定义模型";
        }

        private void RefreshExecutingState()
        {
            _sendButton.IsEnabled = !_isExecuting;
            _quickSendButton.IsEnabled = !_isExecuting;
            _captureButton.IsEnabled = !_isExecuting;
            if (_ocrRunButton != null)
            {
                _ocrRunButton.IsEnabled = !_isExecuting;
            }

            if (_captureSegment != null)
            {
                foreach (var button in _captureSegment.Buttons)
                {
                    button.IsEnabled = !_isExecuting;
                }
            }

            SetLoadingOverlay(_quickSourceLoadingOverlay, _isRecognizing);
            SetLoadingOverlay(_quickTranslationLoadingOverlay, _isTranslating);
            SetLoadingOverlay(_ocrProgressOverlay, _isExecuting);
            if (!_isExecuting)
            {
                RefreshQuickOutputActions();
                return;
            }

            foreach (Button button in _quickOutputActions.Children.OfType<Button>())
            {
                button.IsEnabled = false;
            }
        }

        private static void SetLoadingOverlay(Border? overlay, bool visible)
        {
            if (overlay == null)
            {
                return;
            }

            overlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            var spinner = overlay.Tag as FrameworkElement;
            var rotate = spinner?.RenderTransform as RotateTransform;
            if (rotate == null)
            {
                return;
            }

            if (!visible)
            {
                rotate.BeginAnimation(RotateTransform.AngleProperty, null);
                rotate.Angle = 0;
                return;
            }

            var animation = new DoubleAnimation
            {
                From = 0,
                To = 360,
                Duration = TimeSpan.FromMilliseconds(720),
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
            };
            rotate.BeginAnimation(RotateTransform.AngleProperty, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private void SaveConfig()
        {
            _config.SmartTranslate.Mode = _mode;
            _config.SmartTranslate.SourceLanguage = _sourceLanguage;
            _config.SmartTranslate.TargetLanguage = _targetLanguage;
            _config.SmartTranslate.OcrFontName = _typographyFontName;
            _config.SmartTranslate.OcrTextColor = _typographyColor;
            _config.SmartTranslate.OcrOffsetX = _writebackOffsetX;
            _config.SmartTranslate.OcrOffsetY = _writebackOffsetY;
            _config.SmartTranslate.OcrDeleteOriginal = _writebackDeleteOriginal;
            _configStore.Save(_config);
            NativeToolCommandExecutor.UpdateSmartTranslateConfig(_config.SmartTranslate);
        }

        private async Task LoadOcrFontsAsync()
        {
            if (_ocrFontLoadStarted || _ocrFontCombo == null)
            {
                return;
            }

            _ocrFontLoadStarted = true;
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.FontManagerReadAvailableFonts,
                    new JObject(),
                    CancellationToken.None).ConfigureAwait(true);
                if (!response.Success)
                {
                    RequestStatus(response.Message ?? "读取 CorelDRAW 可用字体失败", NativeToolStatusKind.Error);
                    return;
                }

                var fonts = (response.Payload["fonts"] as JArray ?? new JArray())
                    .Select(item => (item.Value<string>("displayName") ?? item.Value<string>("family") ?? string.Empty).Trim())
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Distinct(StringComparer.CurrentCultureIgnoreCase)
                    .OrderBy(item => item, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                if (fonts.Count == 0)
                {
                    return;
                }

                if (!fonts.Contains(_typographyFontName, StringComparer.CurrentCultureIgnoreCase))
                {
                    fonts.Insert(0, _typographyFontName);
                }

                _ocrFontCombo.SelectionChanged -= OnOcrFontSelectionChanged;
                _ocrFontCombo.Items.Clear();
                foreach (var font in fonts)
                {
                    _ocrFontCombo.Items.Add(font);
                }

                _ocrFontCombo.SelectedItem = fonts.First(item => string.Equals(item, _typographyFontName, StringComparison.CurrentCultureIgnoreCase));
                _ocrFontCombo.SelectionChanged += OnOcrFontSelectionChanged;
            }
            catch (Exception)
            {
                RequestStatus("读取 CorelDRAW 可用字体失败", NativeToolStatusKind.Error);
            }
        }

        private void OnOcrFontSelectionChanged(object? sender, SelectionChangedEventArgs args)
        {
            if (_ocrFontCombo?.SelectedItem is string fontName && !string.IsNullOrWhiteSpace(fontName))
            {
                _typographyFontName = fontName;
                SaveConfig();
            }
        }

        private void RequestStatus(string message, NativeToolStatusKind kind)
        {
            StatusRequested?.Invoke(message, kind);
        }

        private static string NormalizeLanguage(string value, string fallback)
        {
            return Languages.Any(item => string.Equals(item.Code, value, StringComparison.OrdinalIgnoreCase))
                ? value
                : fallback;
        }

        private static string GetLanguageLabel(string code)
        {
            var item = Languages.FirstOrDefault(language => string.Equals(language.Code, code, StringComparison.OrdinalIgnoreCase));
            return item == null ? code : item.Label;
        }

        private sealed class LanguageItem
        {
            public LanguageItem(string code, string label)
            {
                Code = code;
                Label = label;
            }

            public string Code { get; }
            public string Label { get; }
        }

        private sealed class ScreenCaptureResult
        {
            public ScreenCaptureResult(string imageData, string mimeType)
            {
                ImageData = imageData ?? string.Empty;
                MimeType = mimeType ?? string.Empty;
            }

            public string ImageData { get; }
            public string MimeType { get; }
        }

        private sealed class SmartTranslateScreenshotOverlayWindow : Window
        {
            private const double MinimumCaptureSize = 12;

            private readonly Canvas _canvas = new Canvas();
            private readonly Border _selection = new Border();
            private readonly DrawingBitmap _screenBitmap;
            private Point _startPoint;
            private bool _isDragging;

            public SmartTranslateScreenshotOverlayWindow()
            {
                WindowStyle = WindowStyle.None;
                ResizeMode = ResizeMode.NoResize;
                AllowsTransparency = true;
                ShowInTaskbar = false;
                Topmost = true;
                Background = new SolidColorBrush(Color.FromArgb(88, 0, 0, 0));
                Cursor = Cursors.Cross;
                Left = SystemParameters.VirtualScreenLeft;
                Top = SystemParameters.VirtualScreenTop;
                Width = SystemParameters.VirtualScreenWidth;
                Height = SystemParameters.VirtualScreenHeight;
                WindowStartupLocation = WindowStartupLocation.Manual;
                UseLayoutRounding = true;
                SnapsToDevicePixels = true;

                _screenBitmap = CaptureVirtualScreenBitmap();
                Content = CreateOverlayContent();

                MouseLeftButtonDown += OnMouseLeftButtonDown;
                MouseMove += OnMouseMove;
                MouseLeftButtonUp += OnMouseLeftButtonUp;
                KeyDown += OnKeyDown;
                Closed += (sender, args) => _screenBitmap.Dispose();
                Loaded += (sender, args) => Focus();
            }

            public ScreenCaptureResult? Result { get; private set; }

            private UIElement CreateOverlayContent()
            {
                var root = new Grid();
                root.Children.Add(_canvas);

                _selection.BorderThickness = new Thickness(1);
                _selection.CornerRadius = new CornerRadius(4);
                _selection.Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
                _selection.BorderBrush = Brushes.White;
                _selection.Visibility = Visibility.Collapsed;
                _canvas.Children.Add(_selection);

                var hint = new Border
                {
                    Padding = new Thickness(12, 8, 12, 8),
                    CornerRadius = new CornerRadius(6),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 28, 0, 0),
                    Child = new TextBlock
                    {
                        Text = "拖拽框选要识别的区域，按 Esc 取消",
                        FontSize = 13,
                        Foreground = Brushes.White
                    }
                };
                hint.Background = new SolidColorBrush(Color.FromArgb(168, 20, 20, 20));
                root.Children.Add(hint);
                return root;
            }

            private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs args)
            {
                _isDragging = true;
                _startPoint = args.GetPosition(this);
                _selection.Width = 0;
                _selection.Height = 0;
                Canvas.SetLeft(_selection, _startPoint.X);
                Canvas.SetTop(_selection, _startPoint.Y);
                _selection.Visibility = Visibility.Visible;
                CaptureMouse();
            }

            private void OnMouseMove(object sender, MouseEventArgs args)
            {
                if (_isDragging)
                {
                    UpdateSelection(args.GetPosition(this));
                }
            }

            private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs args)
            {
                if (!_isDragging)
                {
                    return;
                }

                _isDragging = false;
                ReleaseMouseCapture();
                var current = args.GetPosition(this);
                UpdateSelection(current);
                var rect = NormalizeRect(_startPoint, current);
                if (rect.Width < MinimumCaptureSize || rect.Height < MinimumCaptureSize)
                {
                    DialogResult = false;
                    Close();
                    return;
                }

                Result = CropSelection(rect);
                DialogResult = Result != null;
                Close();
            }

            private void OnKeyDown(object sender, KeyEventArgs args)
            {
                if (args.Key == Key.Escape)
                {
                    DialogResult = false;
                    Close();
                }
            }

            private void UpdateSelection(Point current)
            {
                var rect = NormalizeRect(_startPoint, current);
                Canvas.SetLeft(_selection, rect.X);
                Canvas.SetTop(_selection, rect.Y);
                _selection.Width = rect.Width;
                _selection.Height = rect.Height;
            }

            private ScreenCaptureResult? CropSelection(Rect rect)
            {
                if (ActualWidth <= 0 || ActualHeight <= 0)
                {
                    return null;
                }

                var scaleX = _screenBitmap.Width / ActualWidth;
                var scaleY = _screenBitmap.Height / ActualHeight;
                var crop = DrawingRectangle.FromLTRB(
                    ClampToInt(rect.Left * scaleX, 0, _screenBitmap.Width - 1),
                    ClampToInt(rect.Top * scaleY, 0, _screenBitmap.Height - 1),
                    ClampToInt(rect.Right * scaleX, 1, _screenBitmap.Width),
                    ClampToInt(rect.Bottom * scaleY, 1, _screenBitmap.Height));
                if (crop.Width <= 0 || crop.Height <= 0)
                {
                    return null;
                }

                using (var bitmap = _screenBitmap.Clone(crop, _screenBitmap.PixelFormat))
                using (var stream = new MemoryStream())
                {
                    bitmap.Save(stream, ImageFormat.Png);
                    return new ScreenCaptureResult(Convert.ToBase64String(stream.ToArray()), "image/png");
                }
            }

            private static Rect NormalizeRect(Point start, Point end)
            {
                var x = Math.Min(start.X, end.X);
                var y = Math.Min(start.Y, end.Y);
                return new Rect(x, y, Math.Abs(start.X - end.X), Math.Abs(start.Y - end.Y));
            }

            private static int ClampToInt(double value, int min, int max)
            {
                return Math.Max(min, Math.Min(max, (int)Math.Round(value)));
            }

            private static DrawingBitmap CaptureVirtualScreenBitmap()
            {
                var x = (int)Math.Round(SystemParameters.VirtualScreenLeft);
                var y = (int)Math.Round(SystemParameters.VirtualScreenTop);
                var width = Math.Max(1, (int)Math.Round(SystemParameters.VirtualScreenWidth));
                var height = Math.Max(1, (int)Math.Round(SystemParameters.VirtualScreenHeight));
                var bitmap = new DrawingBitmap(width, height);
                using (var graphics = DrawingGraphics.FromImage(bitmap))
                {
                    graphics.CopyFromScreen(x, y, 0, 0, bitmap.Size);
                }

                return bitmap;
            }
        }

        private sealed class SmartTranslateModelChoice
        {
            public SmartTranslateModelChoice(CustomAiModelConfig model)
            {
                Model = model;
                Label = string.IsNullOrWhiteSpace(model.DisplayName)
                    ? model.ModelId
                    : model.DisplayName;
                if (!string.IsNullOrWhiteSpace(model.Provider) && Label.IndexOf(model.Provider, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    Label += " · " + model.Provider;
                }
            }

            public CustomAiModelConfig Model { get; }
            public string Label { get; }
        }

        private sealed class SmartTranslateEngineOption
        {
            private SmartTranslateEngineOption(string title, string meta, string key, SmartTranslateModelChoice? model, bool isLocalOcr)
            {
                Title = title;
                Meta = meta;
                Key = key;
                Model = model;
                IsLocalOcr = isLocalOcr;
            }

            public string Title { get; }
            public string Meta { get; }
            public string Key { get; }
            public SmartTranslateModelChoice? Model { get; }
            public bool IsLocalOcr { get; }

            public static SmartTranslateEngineOption FromModel(SmartTranslateModelChoice choice)
            {
                var provider = string.IsNullOrWhiteSpace(choice.Model.Provider) ? "已添加" : choice.Model.Provider.Trim();
                return new SmartTranslateEngineOption(choice.Label, "已添加 · " + provider, choice.Model.Id, choice, false);
            }

            public static SmartTranslateEngineOption FromLocalOcr()
            {
                return new SmartTranslateEngineOption("本地 OCR", "内置 · RapidOCR", OcrEngineOptions.RapidOcr, null, true);
            }
        }

        private sealed class DrawerOption
        {
            public DrawerOption(string value, string label)
            {
                Value = value;
                Label = label;
            }

            public string Value { get; }
            public string Label { get; }
        }

        private sealed class TranslateCard
        {
            public TranslateCard(string text, string provider, string model)
            {
                Text = text;
                Provider = provider;
                Model = model;
            }

            public string Text { get; }
            public string Provider { get; }
            public string Model { get; }
        }
    }
}
