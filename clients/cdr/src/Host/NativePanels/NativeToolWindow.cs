using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Host.NativePanels.Components;
using Moyu.Cdr.Host.NativePanels.Panels;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels
{
    internal sealed class NativeToolWindow : Window
    {
        private const string DisplayVersion = "1.0.0";
        private const double WindowCornerRadius = 8;

        private readonly string _toolKey;
        private readonly string _title;
        private readonly PluginConfig _config;
        private readonly IPluginConfigStore? _configStore;
        private Border? _bodyHost;
        private Border? _statusBar;
        private Button? _pinButton;
        private Button? _resetButton;
        private Button? _collapseButton;
        private NativeToolPopupWindow? _activePopup;
        private INativeToolSettingsPanel? _settingsPanel;
        private INativeToolResettablePanel? _resettablePanel;
        private INativeToolCommandPanel? _commandPanel;
        private INativeToolResultPanel? _resultPanel;
        private INativeToolRuntimeStatePanel? _runtimeStatePanel;
        private INativeToolProgressPanel? _progressPanel;
        private INativeToolStatusPanel? _statusPanel;
        private INativeToolFooterPanel? _footerPanel;
        private Border? _footerDrawerHost;
        private ContentControl? _footerDrawerHeaderContentHost;
        private ContentControl? _footerDrawerContentHost;
        private TextBlock? _footerDrawerTitleBlock;
        private DispatcherTimer? _runtimeStateRefreshTimer;
        private DispatcherTimer? _runtimeStateHeartbeatTimer;
        private MoyuStatusPresenter? _statusPresenter;
        private Border? _statusDot;
        private Button? _cloudAccountActionButton;
        private TextBlock? _statusTextBlock;
        private Border? _statusProgressTrack;
        private Border? _statusProgressFill;
        private DispatcherTimer? _statusProgressHideTimer;
        private Border? _titleProgressCapsule;
        private Border? _titleProgressDot;
        private TextBlock? _titleProgressTextBlock;
        private DispatcherTimer? _titleProgressHideTimer;
        private bool _isExecuting;
        private bool _isCollapsed;
        private bool _isBackgroundRuntimeRefresh;
        private bool _statusTextUsesSplitBrush;
        private bool _titleProgressHasValue;
        private int _titleProgressArranged;
        private int _titleProgressRows;
        private int _titleProgressPercent;
        private double _expandedHeight;
        private int _runtimeStateRefreshVersion;
        private StatusVisualState _statusVisualState = StatusVisualState.Neutral;

        internal bool UsesSavedStartupPosition { get; private set; }

        internal string ToolKey => _toolKey;

        private enum StatusVisualState
        {
            Neutral,
            Busy,
            Success,
            Error
        }

        public NativeToolWindow(
            string toolKey,
            string title,
            UIElement content,
            string statusText,
            PluginConfig? config = null,
            IPluginConfigStore? configStore = null)
        {
            _toolKey = toolKey;
            _title = title;
            _config = config ?? new PluginConfig();
            _config.Normalize();
            _configStore = configStore;
            Title = title + " - Moyu.Cdr";
            var initialWidth = GetInitialWindowWidth(toolKey);
            Width = initialWidth;
            MinWidth = initialWidth;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            NativePanelResourceLoader.MergeInto(this);
            Background = Brushes.Transparent;
            ApplyConfigBeforeShow();
            InitializeToolPanel(content);
            statusText = NormalizeInitialStatusText(statusText);
            Content = CreateLayout(title, content, statusText);
        }

        private static string NormalizeInitialStatusText(string statusText)
        {
            if (statusText.IndexOf("WPF", StringComparison.OrdinalIgnoreCase) >= 0
                && statusText.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "就绪";
            }

            return string.IsNullOrWhiteSpace(statusText) ? "就绪" : statusText;
        }

        public void RefreshTheme(NativePanelThemeMode theme)
        {
            NativePanelResourceLoader.RefreshThemeTree(this, theme);

            if (_activePopup != null)
            {
                _activePopup.RefreshTheme(theme);
            }

            ApplyStatusVisualState(_statusVisualState);
        }

        private UIElement CreateLayout(string title, UIElement content, string statusText)
        {
            var outer = new Border();
            outer.SetResourceReference(StyleProperty, "MoyuToolWindowOuterBorder");

            var root = new Grid { ClipToBounds = true };
            root.SizeChanged += (sender, args) =>
            {
                root.Clip = new RectangleGeometry(
                    new Rect(0, 0, root.ActualWidth, root.ActualHeight),
                    WindowCornerRadius,
                    WindowCornerRadius);
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var titleBar = CreateTitleBar(title);
            Grid.SetRow(titleBar, 0);
            root.Children.Add(titleBar);

            var bodyStack = new StackPanel();
            if (ShouldShowPreviewBlock())
            {
                bodyStack.Children.Add(CreatePreviewBlock());
            }

            bodyStack.Children.Add(content);

            _bodyHost = new Border
            {
                Padding = GetBodyPadding(_toolKey),
                Child = bodyStack
            };
            _bodyHost.SetResourceReference(BackgroundProperty, "MoyuBgBase");
            Grid.SetRow(_bodyHost, 1);
            root.Children.Add(_bodyHost);

            if (_footerPanel != null)
            {
                _footerDrawerHost = CreateFooterDrawerHost();
                Grid.SetRow(_footerDrawerHost, 1);
                root.Children.Add(_footerDrawerHost);
            }

            _statusBar = CreateStatusBar(statusText);
            _statusBar.Visibility = Visibility.Visible;
            Grid.SetRow(_statusBar, 2);
            root.Children.Add(_statusBar);

            outer.Child = root;

            var chromeRoot = new Grid
            {
                Background = Brushes.Transparent,
                Margin = new Thickness(8)
            };
            chromeRoot.Children.Add(outer);

            return chromeRoot;
        }

        private static double GetInitialWindowWidth(string toolKey)
        {
            if (string.Equals(toolKey, NativeToolWindowManager.BatchLayout, StringComparison.Ordinal)
                || string.Equals(toolKey, NativeToolWindowManager.BannerBatchMaker, StringComparison.Ordinal))
            {
                return 680;
            }

            if (string.Equals(toolKey, NativeToolWindowManager.FontManagement, StringComparison.Ordinal))
            {
                return 420;
            }

            if (string.Equals(toolKey, NativeToolWindowManager.BatchReplaceFont, StringComparison.Ordinal))
            {
                return 360;
            }

            if (string.Equals(toolKey, NativeToolWindowManager.SmartTranslate, StringComparison.Ordinal))
            {
                return 496;
            }

            if (string.Equals(toolKey, NativeToolWindowManager.Account, StringComparison.Ordinal))
            {
                return 380;
            }

            return string.Equals(toolKey, NativeToolWindowManager.BatchExport, StringComparison.Ordinal) ? 520 : 336;
        }

        private bool ShouldShowPreviewBlock()
        {
            return !string.Equals(_toolKey, NativeToolWindowManager.ConvertText, StringComparison.Ordinal)
                && !IsWideToolPanel(_toolKey);
        }

        private static bool IsWideToolPanel(string toolKey)
        {
            return string.Equals(toolKey, NativeToolWindowManager.BatchExport, StringComparison.Ordinal)
                || string.Equals(toolKey, NativeToolWindowManager.BatchLayout, StringComparison.Ordinal)
                || string.Equals(toolKey, NativeToolWindowManager.BannerBatchMaker, StringComparison.Ordinal)
                || string.Equals(toolKey, NativeToolWindowManager.FontManagement, StringComparison.Ordinal)
                || string.Equals(toolKey, NativeToolWindowManager.BatchReplaceFont, StringComparison.Ordinal)
                || string.Equals(toolKey, NativeToolWindowManager.SmartTranslate, StringComparison.Ordinal)
                || string.Equals(toolKey, NativeToolWindowManager.Account, StringComparison.Ordinal);
        }

        private static Thickness GetBodyPadding(string toolKey)
        {
            if (string.Equals(toolKey, NativeToolWindowManager.SmartTranslate, StringComparison.Ordinal))
            {
                return new Thickness(16);
            }

            return IsWideToolPanel(toolKey)
                ? new Thickness(12)
                : new Thickness(16);
        }

        private UIElement CreateTitleBar(string title)
        {
            var titleBar = new Border();
            titleBar.SetResourceReference(StyleProperty, "MoyuToolWindowTitleBar");
            titleBar.MouseLeftButtonDown += OnTitleBarMouseLeftButtonDown;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            titleStack.Children.Add(CreateTitleIcon());

            var titleBlock = new TextBlock
            {
                Text = title
            };
            titleBlock.SetResourceReference(StyleProperty, "MoyuToolWindowTitle");
            titleStack.Children.Add(titleBlock);

            _titleProgressCapsule = CreateTitleProgressCapsule();
            titleStack.Children.Add(_titleProgressCapsule);

            Grid.SetColumn(titleStack, 0);
            titleStack.Margin = new Thickness(0);
            grid.Children.Add(titleStack);

            var controls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            Grid.SetColumn(controls, 1);
            grid.Children.Add(controls);

            _pinButton = CreateIconButton("置顶", CreatePinIcon());
            _pinButton.Click += OnPinClicked;
            controls.Children.Add(_pinButton);
            ApplyPinButtonState();

            _resetButton = CreateIconButton("重置", CreateResetIcon());
            _resetButton.Click += OnResetClicked;
            controls.Children.Add(_resetButton);

            _collapseButton = CreateIconButton("收起", CreateCollapseIcon(false));
            _collapseButton.Click += OnCollapseClicked;
            controls.Children.Add(_collapseButton);

            var close = CreateIconButton("关闭", CreateCloseIcon());
            close.SetResourceReference(StyleProperty, "MoyuWindowCloseButton");
            close.Click += (sender, args) => Close();
            controls.Children.Add(close);

            titleBar.Child = grid;
            return titleBar;
        }

        private Border CreateTitleProgressCapsule()
        {
            var capsule = new Border
            {
                Height = 24,
                MinWidth = 104,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(12, 0, 8, 0),
                CornerRadius = new CornerRadius(12),
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            capsule.SetResourceReference(BackgroundProperty, "MoyuStatusBusyBg");
            capsule.SetResourceReference(BorderBrushProperty, "MoyuStatusBusyBorder");
            capsule.BorderThickness = new Thickness(1);

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _titleProgressDot = new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            _titleProgressDot.SetResourceReference(BackgroundProperty, "MoyuStatusBusyText");
            stack.Children.Add(_titleProgressDot);

            _titleProgressTextBlock = new TextBlock
            {
                Text = "正在生成...",
                FontSize = 11,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _titleProgressTextBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuStatusBusyText");
            stack.Children.Add(_titleProgressTextBlock);

            capsule.Child = stack;
            _titleProgressHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            _titleProgressHideTimer.Tick += (sender, args) =>
            {
                _titleProgressHideTimer.Stop();
                _titleProgressHasValue = false;
                UpdateTitleProgressCapsuleVisibility();
            };
            return capsule;
        }

        private UIElement CreateTitleIcon()
        {
            return NativeIconPark.Create(GetToolIconName(_toolKey), 13, "MoyuAccentPrimary", new Thickness(0, 0, 8, 0));
        }

        private UIElement CreatePreviewBlock()
        {
            var preview = new Border
            {
                Height = 160,
                Margin = new Thickness(0, 0, 0, 16)
            };
            preview.SetResourceReference(StyleProperty, "MoyuToolPreviewPanel");

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            stack.Children.Add(NativeIconPark.Create("LayoutFour", 40, "MoyuTextTertiary", opacity: 0.45));

            var text = new TextBlock
            {
                Text = "实时预览区域",
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            stack.Children.Add(text);

            preview.Child = stack;
            return preview;
        }

        private Button CreateIconButton(string tooltip, UIElement icon)
        {
            var button = new Button
            {
                Content = icon,
                ToolTip = tooltip
            };
            button.SetResourceReference(StyleProperty, "MoyuWindowIconButton");
            return button;
        }

        private UIElement CreatePinIcon()
        {
            return NativeIconPark.CreateBound("Pin", 13);
        }

        private UIElement CreateSettingsIcon()
        {
            return CreateSettingsVectorIcon();
        }

        private UIElement CreateResetIcon()
        {
            return NativeIconPark.CreateBound("Refresh", 13);
        }

        private UIElement CreateSettingsVectorIcon()
        {
            return NativeIconPark.CreateBound("SettingConfig", 13);
        }

        private UIElement CreateCollapseIcon(bool expanded)
        {
            return NativeIconPark.CreateBound(expanded ? "Up" : "Down", 10);
        }

        private UIElement CreateCloseIcon()
        {
            return NativeIconPark.CreateBound("Close", 10);
        }

        private static string GetToolIconName(string toolKey)
        {
            switch (toolKey)
            {
                case NativeToolWindowManager.ConvertText:
                    return "Magic";
                case NativeToolWindowManager.CenterObjects:
                    return "CenterAlignment";
                case NativeToolWindowManager.CleanupRedundant:
                    return "Delete";
                case NativeToolWindowManager.NormalizeSize:
                    return "Ruler";
                case NativeToolWindowManager.BatchExport:
                    return "Export";
                case NativeToolWindowManager.BatchLayout:
                    return "LayoutFour";
                case NativeToolWindowManager.BannerBatchMaker:
                    return "LayoutFour";
                case NativeToolWindowManager.BatchReplaceFont:
                    return "Text";
                case NativeToolWindowManager.SmartTranslate:
                    return "Magic";
                default:
                    return "AllApplication";
            }
        }

        private static void BindIconStroke(Shape icon)
        {
            icon.SetBinding(Shape.StrokeProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1)
            });
        }

        private Border CreateStatusBar(string statusText)
        {
            _statusPresenter = new MoyuStatusPresenter(statusText);
            _statusBar = _statusPresenter.View;
            _statusDot = _statusPresenter.Dot;
            _statusTextBlock = _statusPresenter.TextBlock;
            _statusProgressTrack = _statusPresenter.ProgressTrack;
            _statusProgressFill = _statusPresenter.ProgressFill;
            if (_footerPanel != null)
            {
                _statusPresenter.SetLeadingContent(_footerPanel.CreateFooterActions(ShowFooterDrawer));
            }

            if (_statusProgressTrack != null)
            {
                _statusProgressTrack.SizeChanged += (sender, args) => UpdateStatusProgressFill(ReadStatusProgressPercent());
            }
            _statusProgressHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
            _statusProgressHideTimer.Tick += (sender, args) =>
            {
                _statusProgressHideTimer.Stop();
                HideStatusProgress();
            };
            ApplyStatusVisualState(StatusVisualState.Neutral);
            return _statusBar;
        }

        private void ApplyConfigBeforeShow()
        {
            Topmost = false;

            if (!_config.NativePanel.SaveWindowPosition)
            {
                return;
            }

            if (!_config.NativePanel.ToolWindowPositions.TryGetValue(_toolKey, out var position))
            {
                return;
            }

            if (!IsUsablePosition(position.Left, position.Top))
            {
                return;
            }

            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = position.Left;
            Top = position.Top;
            UsesSavedStartupPosition = true;
        }

        private void OnPinClicked(object sender, RoutedEventArgs e)
        {
            SetTopmost(!Topmost);
        }

        private void SetTopmost(bool value)
        {
            _config.NativePanel.WindowTopmost = value;
            SaveConfig();
            Topmost = value;

            if (_activePopup != null)
            {
                _activePopup.Topmost = value;
            }

            ApplyPinButtonState();

            if (value)
            {
                Activate();
            }
        }

        private void ApplyPinButtonState()
        {
            if (_pinButton == null)
            {
                return;
            }

            _pinButton.ToolTip = Topmost ? "取消置顶" : "置顶";
            _pinButton.SetResourceReference(ForegroundProperty, Topmost ? "MoyuAccentPrimary" : "MoyuTextSecondary");
        }

        private void OnSettingsClicked(object sender, RoutedEventArgs e)
        {
            ShowPopup("设置", CreateSettingsOverlayContent());
        }

        private void OnVersionClicked(object sender, RoutedEventArgs e)
        {
            ShowPopup("版本信息", CreateVersionOverlayContent());
        }

        private void ShowPopup(string title, UIElement content)
        {
            CloseActivePopup();

            _activePopup = new NativeToolPopupWindow(
                this,
                title,
                content,
                LoadPopupPosition,
                SavePopupPosition)
            {
                Topmost = false
            };
            _activePopup.Closed += (sender, args) =>
            {
                if (ReferenceEquals(sender, _activePopup))
                {
                    _activePopup = null;
                }
            };
            _activePopup.PositionNearOwner();
            _activePopup.Show();
        }

        private Border CreateFooterDrawerHost()
        {
            var host = new Border
            {
                Visibility = Visibility.Collapsed,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(0),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0)
            };
            host.SetResourceReference(BackgroundProperty, "MoyuBgSurface");
            host.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = new Grid
            {
                Margin = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Stretch
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            _footerDrawerTitleBlock = new TextBlock
            {
                FontSize = 13,
                Margin = new Thickness(16, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _footerDrawerTitleBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            _footerDrawerHeaderContentHost = new ContentControl
            {
                Content = _footerDrawerTitleBlock,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_footerDrawerHeaderContentHost, 0);
            header.Children.Add(_footerDrawerHeaderContentHost);

            var close = CreateIconButton("关闭", NativeIconPark.CreateBound("Close", 10));
            close.Width = 24;
            close.Height = 24;
            close.Margin = new Thickness(0, 0, 8, 0);
            close.Click += (sender, args) => CloseFooterDrawer();
            Grid.SetColumn(close, 1);
            header.Children.Add(close);
            root.Children.Add(header);

            var line = new Border
            {
                Height = 1,
                VerticalAlignment = VerticalAlignment.Bottom
            };
            line.SetResourceReference(Border.BackgroundProperty, "MoyuBorderSubtle");
            root.Children.Add(line);

            _footerDrawerContentHost = new ContentControl();
            Grid.SetRow(_footerDrawerContentHost, 1);
            root.Children.Add(_footerDrawerContentHost);
            host.Child = root;
            return host;
        }

        private void ShowFooterDrawer(string title, UIElement content)
        {
            if (_footerDrawerHost == null || _footerDrawerContentHost == null || _footerDrawerTitleBlock == null || _footerDrawerHeaderContentHost == null)
            {
                return;
            }

            _footerDrawerTitleBlock.Text = title;
            if (content is FrameworkElement element && element.Tag is UIElement headerContent)
            {
                _footerDrawerHeaderContentHost.Content = headerContent;
                element.Tag = null;
            }
            else
            {
                _footerDrawerHeaderContentHost.Content = _footerDrawerTitleBlock;
            }

            _footerDrawerContentHost.Content = content;
            _footerDrawerHost.Visibility = Visibility.Visible;
        }

        private void CloseFooterDrawer()
        {
            if (_footerDrawerHost == null)
            {
                return;
            }

            _footerDrawerHost.Visibility = Visibility.Collapsed;
            if (_footerDrawerContentHost != null)
            {
                _footerDrawerContentHost.Content = null;
            }

            if (_footerDrawerHeaderContentHost != null && _footerDrawerTitleBlock != null)
            {
                _footerDrawerHeaderContentHost.Content = _footerDrawerTitleBlock;
            }
        }

        private UIElement CreateVersionOverlayContent()
        {
            var list = new StackPanel();

            AddVersionItem(
                list,
                "V1.0.0",
                "2026-05-27",
                "新增独立 WPF 小窗口标题栏控件、版本信息入口和设置入口。",
                "统一 420px 视觉宽度、32px 标题栏、6px 圆角和 4px 网格体系。",
                "继续保持单 WebView2 原则，独立小窗口不创建 WebView2。");
            AddVersionItem(
                list,
                "V0.9.6",
                "2026-05-26",
                "完善工具条一级菜单和二级菜单结构。",
                "支持二级工具打开独立 WPF 功能窗口。",
                "增加浏览器 Web 预览，用于不启动 CorelDRAW 时快速检查主界面视觉。");
            AddVersionItem(
                list,
                "V0.9.2",
                "2026-05-25",
                "完成 Bridge Echo、状态机、日志、配置和基础工具链路。",
                "落地批量转曲、一键居中、冗余清理和尺寸规整的架构骨架。");
            AddVersionItem(
                list,
                "V0.8.0",
                "2026-05-24",
                "建立 Moyu.Cdr 工程目录、Native First 架构和基础文档。",
                "确认 CorelDRAW 宿主稳定性优先的开发红线。");

            return CreateOverlayScrollViewer(list);
        }

        private void AddVersionItem(StackPanel list, string version, string date, params string[] lines)
        {
            var item = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 12)
            };

            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var versionText = new TextBlock
            {
                Text = version,
                FontSize = 13,
                FontWeight = FontWeights.Normal
            };
            versionText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            Grid.SetColumn(versionText, 0);
            header.Children.Add(versionText);

            var dateText = new TextBlock
            {
                Text = date,
                FontSize = 13,
                FontWeight = FontWeights.Normal
            };
            dateText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            Grid.SetColumn(dateText, 1);
            header.Children.Add(dateText);

            item.Children.Add(header);

            foreach (var line in lines)
            {
                var lineText = new TextBlock
                {
                    Text = "- " + line,
                    Margin = new Thickness(0, 6, 0, 0),
                    FontSize = 13,
                    FontWeight = FontWeights.Normal,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 18
                };
                lineText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
                item.Children.Add(lineText);
            }

            var divider = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 12, 0, 0)
            };
            divider.SetResourceReference(BackgroundProperty, "MoyuBorderDefault");
            item.Children.Add(divider);

            list.Children.Add(item);
        }

        private UIElement CreateSettingsOverlayContent()
        {
            var stack = new StackPanel();

            stack.Children.Add(CreateSettingsSwitchRow("窗口置顶", Topmost, SetTopmost));
            stack.Children.Add(CreateSettingsSwitchRow("保存窗口位置", _config.NativePanel.SaveWindowPosition, SetSaveWindowPosition));
            stack.Children.Add(CreateSettingsSwitchRow("保存配置参数", _config.NativePanel.SaveToolSettings, value =>
            {
                _config.NativePanel.SaveToolSettings = value;
                if (value)
                {
                    SaveToolSettings();
                }

                SaveConfig();
            }));
            stack.Children.Add(CreateSettingsSwitchRow("自动备份原文件", _config.NativePanel.AutoBackupOriginalFile, value =>
            {
                _config.NativePanel.AutoBackupOriginalFile = value;
                SaveConfig();
            }));
            return CreateOverlayScrollViewer(stack);
        }

        private UIElement CreateSettingsSwitchRow(string title, bool isChecked, Action<bool> onChanged)
        {
            var row = new Grid
            {
                MinHeight = 38,
                Margin = new Thickness(0, 0, 0, 8),
                VerticalAlignment = VerticalAlignment.Center
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            Grid.SetColumn(titleBlock, 0);
            row.Children.Add(titleBlock);

            var toggle = new CheckBox
            {
                IsChecked = isChecked,
                Margin = new Thickness(16, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            toggle.SetResourceReference(StyleProperty, "MoyuSwitch");
            toggle.Checked += (sender, args) => onChanged(true);
            toggle.Unchecked += (sender, args) => onChanged(false);
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);

            return row;
        }

        private UIElement CreateOverlayScrollViewer(UIElement content)
        {
            var scroll = new ScrollViewer
            {
                MaxHeight = 236,
                Margin = new Thickness(20, 12, 0, 18),
                Padding = new Thickness(0, 0, 20, 0),
                Content = content
            };
            scroll.SetResourceReference(StyleProperty, "MoyuOverlayScrollViewer");
            return scroll;
        }

        private void CloseActivePopup()
        {
            if (_activePopup == null)
            {
                return;
            }

            var popup = _activePopup;
            _activePopup = null;
            popup.Close();
        }

        private void SetSaveWindowPosition(bool value)
        {
            _config.NativePanel.SaveWindowPosition = value;
            if (value)
            {
                SaveToolWindowPosition();
            }

            SaveConfig();
        }

        private void InitializeToolPanel(UIElement content)
        {
            ApplyToolSettings(content);
            if (content is INativeToolResettablePanel resettablePanel)
            {
                _resettablePanel = resettablePanel;
            }

            if (content is INativeToolCommandPanel commandPanel)
            {
                _commandPanel = commandPanel;
                _commandPanel.ExecuteRequested += OnExecuteRequested;
                _commandPanel.CancelRequested += OnCancelRequested;
            }

            if (content is INativeToolResultPanel resultPanel)
            {
                _resultPanel = resultPanel;
            }

            if (content is INativeToolProgressPanel progressPanel)
            {
                _progressPanel = progressPanel;
                _progressPanel.AttachProgressReporter(ShowStatusProgress);
            }

            if (content is INativeToolStatusPanel statusPanel)
            {
                _statusPanel = statusPanel;
                _statusPanel.StatusRequested += OnToolStatusRequested;
            }

            if (content is INativeToolFooterPanel footerPanel)
            {
                _footerPanel = footerPanel;
            }

            if (content is INativeToolRuntimeStatePanel runtimeStatePanel)
            {
                _runtimeStatePanel = runtimeStatePanel;
                _runtimeStatePanel.RuntimeStateRefreshRequested += OnRuntimeStateRefreshRequested;
                _runtimeStateRefreshTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(250)
                };
                _runtimeStateRefreshTimer.Tick += OnRuntimeStateRefreshTimerTick;
                _runtimeStateHeartbeatTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(1000)
                };
                _runtimeStateHeartbeatTimer.Tick += OnRuntimeStateHeartbeatTimerTick;
                NativeToolCommandExecutor.HostEventPublished += OnHostEventPublished;
                Activated += OnWindowActivated;
                IsVisibleChanged += OnWindowIsVisibleChanged;
                Dispatcher.BeginInvoke(new Action(() => ScheduleRuntimeStateRefresh(0)));
                StartRuntimeStateHeartbeat();
            }
        }

        private void OnWindowActivated(object? sender, EventArgs e)
        {
            ScheduleRuntimeStateRefresh(250);
        }

        private void OnHostEventPublished(object? sender, EventDto dto)
        {
            if (dto.Event == EventTypes.TaskProgress)
            {
                Dispatcher.BeginInvoke(new Action(() => _progressPanel?.ApplyProgress(dto)));
                return;
            }

            if (dto.Event != EventTypes.DocumentChanged && dto.Event != EventTypes.SelectionChanged)
            {
                return;
            }

            Dispatcher.BeginInvoke(new Action(() => ScheduleRuntimeStateRefresh(250, true)));
        }

        private void OnRuntimeStateRefreshTimerTick(object? sender, EventArgs e)
        {
            _runtimeStateRefreshTimer?.Stop();
            if (_runtimeStatePanel == null)
            {
                return;
            }

            OnRuntimeStateRefreshRequested(_runtimeStatePanel, EventArgs.Empty);
        }

        private void OnRuntimeStateHeartbeatTimerTick(object? sender, EventArgs e)
        {
            if (!CanRunRuntimeStateRefresh())
            {
                StopRuntimeStateHeartbeat();
                return;
            }

            ScheduleRuntimeStateRefresh(0, false);
            ApplyRuntimeStateHeartbeatInterval();
        }

        private void OnWindowIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                StartRuntimeStateHeartbeat();
                ScheduleRuntimeStateRefresh(250, true);
            }
            else
            {
                StopRuntimeStateHeartbeat();
            }
        }

        private void ScheduleRuntimeStateRefresh(int delayMilliseconds)
        {
            ScheduleRuntimeStateRefresh(delayMilliseconds, true);
        }

        private void ScheduleRuntimeStateRefresh(int delayMilliseconds, bool showBusy)
        {
            if (!CanRunRuntimeStateRefresh())
            {
                return;
            }

            if (_runtimeStateRefreshTimer == null)
            {
                _isBackgroundRuntimeRefresh = !showBusy;
                OnRuntimeStateRefreshRequested(_runtimeStatePanel, EventArgs.Empty);
                return;
            }

            _isBackgroundRuntimeRefresh = !showBusy;
            _runtimeStateRefreshTimer.Stop();
            _runtimeStateRefreshTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, delayMilliseconds));
            _runtimeStateRefreshTimer.Start();
        }

        private bool CanRunRuntimeStateRefresh()
        {
            return _runtimeStatePanel != null && !_isExecuting && !_isCollapsed && IsVisible;
        }

        private void StartRuntimeStateHeartbeat()
        {
            if (!CanRunRuntimeStateRefresh() || _runtimeStateHeartbeatTimer == null)
            {
                return;
            }

            ApplyRuntimeStateHeartbeatInterval();
            _runtimeStateHeartbeatTimer.Start();
        }

        private void StopRuntimeStateHeartbeat()
        {
            _runtimeStateHeartbeatTimer?.Stop();
        }

        private void ApplyRuntimeStateHeartbeatInterval()
        {
            if (_runtimeStateHeartbeatTimer == null || _runtimeStatePanel == null)
            {
                return;
            }

            var payload = _runtimeStatePanel.CreateRuntimeStatePayload();
            var targetAction = payload.Value<string>("targetAction");
            if (string.Equals(targetAction, Actions.BatchLayout, StringComparison.OrdinalIgnoreCase))
            {
                _runtimeStateHeartbeatTimer.Interval = TimeSpan.FromMilliseconds(4000);
                return;
            }

            var range = payload.Value<string>("range");
            var milliseconds = 1200;
            if (string.Equals(range, ToolRange.Selection.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                milliseconds = 700;
            }
            else if (string.Equals(range, ToolRange.Document.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                milliseconds = 2200;
            }

            _runtimeStateHeartbeatTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        }

        private async void OnRuntimeStateRefreshRequested(object? sender, EventArgs e)
        {
            if (_runtimeStatePanel == null || _isExecuting)
            {
                return;
            }

            var version = ++_runtimeStateRefreshVersion;
            var showBusy = !_isBackgroundRuntimeRefresh;
            _isBackgroundRuntimeRefresh = false;
            _runtimeStatePanel.SetRuntimeStateRefreshing(showBusy);

            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    _runtimeStatePanel.RuntimeStateAction,
                    _runtimeStatePanel.CreateRuntimeStatePayload(),
                    System.Threading.CancellationToken.None).ConfigureAwait(true);

                if (version != _runtimeStateRefreshVersion)
                {
                    return;
                }

                var state = ParseRuntimeStateResponse(response);
                _runtimeStatePanel.ApplyRuntimeState(state, response.Payload);
                if (ShouldShowRuntimeStateRefresh(state, showBusy))
                {
                    SetRuntimeState(state.State, state.Message, state.ErrorCode);
                }
            }
            catch (Exception ex)
            {
                if (version != _runtimeStateRefreshVersion)
                {
                    return;
                }

                _runtimeStatePanel.SetRuntimeStateRefreshing(false);
                SetRuntimeState(RuntimeState.Error, "检测失败：本地状态检测入口异常。", ErrorCodes.Unknown);
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private bool ShouldShowRuntimeStateRefresh(RuntimeStateResult state, bool showBusy)
        {
            if (state.State == RuntimeState.Detecting)
            {
                return false;
            }

            if (state.State == RuntimeState.Ready)
            {
                return _statusVisualState == StatusVisualState.Error;
            }

            if (_statusVisualState == StatusVisualState.Success && !showBusy)
            {
                return false;
            }

            return false;
        }

        private void ApplyToolSettings(UIElement content)
        {
            if (content is not INativeToolSettingsPanel settingsPanel)
            {
                return;
            }

            _settingsPanel = settingsPanel;
            if (!_config.NativePanel.SaveToolSettings)
            {
                return;
            }

            if (!_config.NativePanel.ToolSettings.TryGetValue(_toolKey, out var settings))
            {
                return;
            }

            settingsPanel.ApplySettings(settings);
        }

        private void OnResetClicked(object sender, RoutedEventArgs e)
        {
            if (_resettablePanel == null)
            {
                return;
            }

            if (_isExecuting)
            {
                return;
            }

            _resettablePanel.ResetSettings();
            _config.NativePanel.ToolSettings.Remove(_toolKey);
            SaveConfig();
            SetStatus("参数已重置", StatusVisualState.Success);
            ScheduleRuntimeStateRefresh(250);
        }

        private async void OnExecuteRequested(object? sender, EventArgs e)
        {
            if (_commandPanel == null)
            {
                return;
            }

            if (_isExecuting)
            {
                return;
            }

            _isExecuting = true;
            if (_resetButton != null)
            {
                _resetButton.IsEnabled = false;
            }

            _titleProgressHasValue = false;
            UpdateTitleProgressCapsuleVisibility();
            StopRuntimeStateHeartbeat();
            _runtimeStateRefreshTimer?.Stop();
            SaveToolSettings();
            _commandPanel.SetExecuting(true);
            if (string.Equals(_toolKey, NativeToolWindowManager.ConvertText, StringComparison.Ordinal))
            {
                SetRuntimeState(RuntimeState.Processing, "正在转曲...");
            }
            else if (string.Equals(_toolKey, NativeToolWindowManager.BatchExport, StringComparison.Ordinal))
            {
                SetRuntimeState(RuntimeState.Processing, "正在导出...");
            }
            else if (string.Equals(_toolKey, NativeToolWindowManager.BatchLayout, StringComparison.Ordinal))
            {
                SetRuntimeState(RuntimeState.Processing, "排版中...");
            }
            else if (string.Equals(_toolKey, NativeToolWindowManager.BannerBatchMaker, StringComparison.Ordinal))
            {
                SetRuntimeState(RuntimeState.Processing, "正在生成横幅...");
            }
            else
            {
                SetRuntimeState(RuntimeState.Processing);
            }

            await Dispatcher.Yield(DispatcherPriority.Background);

            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    _commandPanel.Action,
                    _commandPanel.CreatePayload(),
                    System.Threading.CancellationToken.None).ConfigureAwait(true);
                ApplyExecutionResponse(response);
            }
            catch (Exception ex)
            {
                if (string.Equals(_toolKey, NativeToolWindowManager.ConvertText, StringComparison.Ordinal))
                {
                    SetRuntimeState(RuntimeState.Error, "转曲失败", ErrorCodes.Unknown);
                }
                else
                {
                    SetRuntimeState(RuntimeState.Error, "执行失败：本地命令入口异常，已阻止异常继续向宿主扩散。", ErrorCodes.Unknown);
                }

                System.Diagnostics.Debug.WriteLine(ex);
            }
            finally
            {
                _isExecuting = false;
                if (_resetButton != null)
                {
                    _resetButton.IsEnabled = true;
                }

                _commandPanel.SetExecuting(false);
                if (!_titleProgressHasValue)
                {
                    UpdateTitleProgressCapsuleVisibility();
                }

                ScheduleRuntimeStateRefresh(800);
                StartRuntimeStateHeartbeat();
            }
        }

        private async void OnCancelRequested(object? sender, EventArgs e)
        {
            if (!_isExecuting)
            {
                SetRuntimeState(RuntimeState.Ready, "当前没有正在执行的任务。");
                return;
            }

            SetRuntimeState(RuntimeState.Processing, "正在发送取消请求...");

            try
            {
                var response = await NativeToolCommandExecutor.CancelCurrentTaskAsync(
                    System.Threading.CancellationToken.None).ConfigureAwait(true);
                if (response.Success)
                {
                    SetRuntimeState(RuntimeState.Ready, "取消请求已发送。");
                }
                else
                {
                    var state = RuntimeStateMapper.FromExecutionResult(false, response.ErrorCode, response.Message);
                    SetRuntimeState(state.State, "取消请求失败：" + state.Message, state.ErrorCode);
                }
            }
            catch (Exception ex)
            {
                SetRuntimeState(RuntimeState.Error, "取消请求失败：本地取消入口异常。", ErrorCodes.Unknown);
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }

        private void ApplyExecutionResponse(ResponseDto response)
        {
            _resultPanel?.ApplyCommandResult(response);

            if (!response.Success && IsCloudAuthorizationFailure(response.ErrorCode))
            {
                ShowCloudAuthorizationAction();
                var authState = RuntimeStateMapper.FromExecutionResult(false, response.ErrorCode, response.Message);
                SetRuntimeState(authState.State, FormatFailureStatus(authState, _toolKey), authState.ErrorCode);
                ShakeForBlockingStatus(authState);
                return;
            }

            ClearCloudAuthorizationAction();

            if (string.Equals(_toolKey, NativeToolWindowManager.ConvertText, StringComparison.Ordinal))
            {
                ApplyConvertTextExecutionResponse(response);
                return;
            }

            if (response.Success)
            {
                SetRuntimeState(RuntimeState.Success, FormatSuccessStatus(response));
                return;
            }

            var state = RuntimeStateMapper.FromExecutionResult(false, response.ErrorCode, response.Message);
            SetRuntimeState(state.State, FormatFailureStatus(state, _toolKey), state.ErrorCode);
            ShakeForBlockingStatus(state);
        }

        private void ApplyConvertTextExecutionResponse(ResponseDto response)
        {
            if (response.Success)
            {
                SetRuntimeState(RuntimeState.Success, "转曲完成");
                return;
            }

            if (string.Equals(response.ErrorCode, ErrorCodes.NoDocument, StringComparison.Ordinal))
            {
                SetRuntimeState(RuntimeState.NoDocument, "未打开文档", ErrorCodes.NoDocument);
                ShakeForBlockingStatus(new RuntimeStateResult(RuntimeState.NoDocument, "未打开文档", ErrorCodes.NoDocument));
                return;
            }

            if (string.Equals(response.ErrorCode, ErrorCodes.EmptyDocument, StringComparison.Ordinal))
            {
                SetRuntimeState(RuntimeState.EmptyDocument, "当前文档为空", ErrorCodes.EmptyDocument);
                ShakeForBlockingStatus(new RuntimeStateResult(RuntimeState.EmptyDocument, "当前文档为空", ErrorCodes.EmptyDocument));
                return;
            }

            var state = RuntimeStateMapper.FromExecutionResult(false, response.ErrorCode, response.Message);
            SetRuntimeState(state.State, FormatFailureStatus(state, NativeToolWindowManager.ConvertText), state.ErrorCode);
            ShakeForBlockingStatus(state);
        }

        private static RuntimeStateResult ParseRuntimeStateResponse(ResponseDto response)
        {
            var stateText = response.Payload.Value<string>("runtimeState");
            if (!Enum.TryParse(stateText, true, out RuntimeState state))
            {
                state = response.Success
                    ? RuntimeState.Ready
                    : RuntimeStateMapper.ToState(false, response.ErrorCode);
            }

            var message = response.Payload.Value<string>("runtimeMessage");
            var errorCode = response.Payload.Value<string>("errorCode") ?? response.ErrorCode;
            return new RuntimeStateResult(
                state,
                string.IsNullOrWhiteSpace(message) ? RuntimeStateMapper.FormatMessage(state, errorCode, response.Message) : message!,
                errorCode);
        }

        private static bool IsCloudAuthorizationFailure(string? errorCode)
        {
            return string.Equals(errorCode, ErrorCodes.CloudNotConfigured, StringComparison.Ordinal)
                || string.Equals(errorCode, ErrorCodes.OnlineRequired, StringComparison.Ordinal)
                || string.Equals(errorCode, ErrorCodes.EntitlementRequired, StringComparison.Ordinal);
        }

        private void ShowCloudAuthorizationAction()
        {
            if (_statusPresenter == null)
            {
                return;
            }

            if (_cloudAccountActionButton == null)
            {
                var button = new Button
                {
                    Content = "去登录",
                    Height = 20,
                    MinWidth = 56,
                    Padding = new Thickness(8, 0, 8, 0),
                    FontSize = 11
                };
                button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
                button.Click += (sender, args) =>
                    NativeToolWindowManager.OpenTool(
                        NativeToolWindowManager.Account,
                        "我的账号",
                        this,
                        false);
                _cloudAccountActionButton = button;
            }

            _statusPresenter.SetInlineAction(_cloudAccountActionButton);
        }

        private void ClearCloudAuthorizationAction()
        {
            _statusPresenter?.SetInlineAction(null);
        }

        private static string FormatSuccessStatus(ResponseDto response)
        {
            var payload = response.Payload;
            if (payload.ContainsKey("converted")
                || payload.ContainsKey("skipped")
                || payload.ContainsKey("total"))
            {
                return "转曲完成";
            }

            if (payload.ContainsKey("centered"))
            {
                return "居中完成";
            }

            if (payload.ContainsKey("removed"))
            {
                return "清理完成";
            }

            if (payload.ContainsKey("normalized"))
            {
                return "规整完成";
            }

            if (payload.ContainsKey("exported"))
            {
                return "导出完成";
            }

            if (payload.ContainsKey("arranged") && payload.ContainsKey("pages"))
            {
                var arranged = GetInt(payload, "arranged");
                var pages = GetInt(payload, "pages");
                return "排版完成 · 共生成 " + arranged + " 版 · 共 " + pages + " 页";
            }

            return "完成";
        }

        private static int GetInt(Newtonsoft.Json.Linq.JObject payload, string key)
        {
            return payload.Value<int?>(key) ?? 0;
        }

        private static string FormatFailureStatus(RuntimeStateResult state)
        {
            return FormatFailureStatus(state, null);
        }

        private static string FormatFailureStatus(RuntimeStateResult state, string? toolKey)
        {
            if (state.State == RuntimeState.Ready && state.ErrorCode == ErrorCodes.TaskCancelled)
            {
                return state.Message;
            }

            if (state.State == RuntimeState.NoDocument || string.Equals(state.ErrorCode, ErrorCodes.NoDocument, StringComparison.Ordinal))
            {
                return "未打开文档";
            }

            if (state.State == RuntimeState.EmptyDocument || string.Equals(state.ErrorCode, ErrorCodes.EmptyDocument, StringComparison.Ordinal))
            {
                return "当前文档为空";
            }

            var message = state.Message ?? string.Empty;
            if (ContainsAny(message, "导入数据"))
            {
                return "请先导入数据。";
            }

            if (ContainsAny(message, "绑定"))
            {
                return "请先绑定对象。";
            }

            if (ContainsAny(message, "模板", "母版"))
            {
                return "请先设为模板。";
            }

            if (ContainsAny(message, "图片路径"))
            {
                return "图片路径不存在。";
            }

            if (string.Equals(state.ErrorCode, ErrorCodes.InvalidPayload, StringComparison.Ordinal))
            {
                if (string.Equals(toolKey, NativeToolWindowManager.BatchLayout, StringComparison.Ordinal))
                {
                    return "请检查排版参数。";
                }

                return "参数无效。";
            }

            return string.IsNullOrWhiteSpace(message) ? "执行失败。" : message;
        }

        private static bool ContainsAny(string value, params string[] fragments)
        {
            foreach (var fragment in fragments)
            {
                if (value.IndexOf(fragment, StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        private void ShakeForBlockingStatus(RuntimeStateResult state)
        {
            if (state.State != RuntimeState.NoDocument
                && state.State != RuntimeState.EmptyDocument
                && state.State != RuntimeState.NoSelection
                && state.State != RuntimeState.NoTargetObject
                && state.State != RuntimeState.Error)
            {
                return;
            }

            ShakeWindow();
        }

        private void ShakeWindow()
        {
            var baseLeft = Left;
            if (double.IsNaN(baseLeft))
            {
                return;
            }

            BeginAnimation(LeftProperty, null);
            var frames = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(180),
                FillBehavior = FillBehavior.Stop
            };
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(baseLeft, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft - 6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft + 6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft - 3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(135))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
            frames.Completed += (sender, args) => Left = baseLeft;
            BeginAnimation(LeftProperty, frames, HandoffBehavior.SnapshotAndReplace);
        }

        private void SetStatus(string message)
        {
            SetStatus(message, StatusVisualState.Neutral);
        }

        private void SetStatus(string message, StatusVisualState state)
        {
            if (_statusPresenter != null)
            {
                _statusPresenter.SetStatus(message, ToPresenterStatusKind(state));
                _statusTextUsesSplitBrush = _statusPresenter.TextUsesSplitBrush;
            }
            else if (_statusTextBlock != null)
            {
                _statusTextUsesSplitBrush = SetStatusText(_statusTextBlock, NormalizeStatusText(message), state);
            }

            ApplyStatusVisualState(state);
        }

        private static bool SetStatusText(TextBlock textBlock, string text, StatusVisualState state)
        {
            return MoyuStatusPresenter.SetStatusText(textBlock, text, ToPresenterStatusKind(state));
        }

        private static string NormalizeStatusText(string message)
        {
            return MoyuStatusPresenter.NormalizeStatusText(message);
        }

        private void ShowStatusProgress(int arranged, int rows, int? percent)
        {
            _statusProgressHideTimer?.Stop();
            _titleProgressHideTimer?.Stop();
            var safeRows = Math.Max(0, rows);
            var safeArranged = Math.Max(0, Math.Min(arranged, safeRows == 0 ? arranged : safeRows));
            var resolvedPercent = percent ?? (safeRows <= 0 ? 0 : (int)Math.Round(safeArranged * 100.0 / safeRows));
            resolvedPercent = Math.Max(0, Math.Min(100, resolvedPercent));
            UpdateTitleProgressCapsule(safeArranged, safeRows, resolvedPercent, resolvedPercent >= 100);

            if (_statusProgressTrack != null)
            {
                _statusProgressTrack.Tag = resolvedPercent;
                _statusProgressTrack.Visibility = Visibility.Visible;
            }

            SetStatus(
                "正在生成...",
                StatusVisualState.Busy);
            UpdateStatusProgressFill(resolvedPercent);

            if (resolvedPercent >= 100)
            {
                SetStatus(
                    safeRows > 0
                        ? "生成完成 " + safeArranged.ToString(System.Globalization.CultureInfo.InvariantCulture) + " / " + safeRows.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : "生成完成",
                    StatusVisualState.Success);
                _statusProgressHideTimer?.Start();
                _titleProgressHideTimer?.Start();
            }
        }

        private void UpdateTitleProgressCapsule(int arranged, int rows, int percent, bool completed)
        {
            _titleProgressHasValue = true;
            _titleProgressArranged = Math.Max(0, arranged);
            _titleProgressRows = Math.Max(0, rows);
            _titleProgressPercent = Math.Max(0, Math.Min(100, percent));

            if (_titleProgressTextBlock != null)
            {
                _titleProgressTextBlock.Text = completed
                    ? "生成完成"
                    : FormatTitleProgressText(_titleProgressArranged, _titleProgressRows, _titleProgressPercent);
            }

            if (_titleProgressCapsule != null)
            {
                _titleProgressCapsule.SetResourceReference(BackgroundProperty, completed ? "MoyuStatusSuccessBg" : "MoyuStatusBusyBg");
                _titleProgressCapsule.SetResourceReference(BorderBrushProperty, completed ? "MoyuStatusSuccessBorder" : "MoyuStatusBusyBorder");
            }

            if (_titleProgressDot != null)
            {
                _titleProgressDot.SetResourceReference(BackgroundProperty, completed ? "MoyuStatusSuccessText" : "MoyuStatusBusyText");
            }

            if (_titleProgressTextBlock != null)
            {
                _titleProgressTextBlock.SetResourceReference(TextBlock.ForegroundProperty, completed ? "MoyuStatusSuccessText" : "MoyuStatusBusyText");
            }

            UpdateTitleProgressCapsuleVisibility();
        }

        private static string FormatTitleProgressText(int arranged, int rows, int percent)
        {
            if (rows > 0)
            {
                return "正在生成 " + Math.Max(0, arranged).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "/" + rows.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return "正在生成 " + Math.Max(0, Math.Min(100, percent)).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
        }

        private void UpdateTitleProgressCapsuleVisibility()
        {
            if (_titleProgressCapsule == null)
            {
                return;
            }

            _titleProgressCapsule.Visibility = _isCollapsed && _titleProgressHasValue
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void OnToolStatusRequested(string message, NativeToolStatusKind kind)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            SetStatus(message, ToStatusVisualState(kind));
        }

        private int ReadStatusProgressPercent()
        {
            return _statusProgressTrack?.Tag is int value ? value : 0;
        }

        private void UpdateStatusProgressFill(int percent)
        {
            if (_statusProgressTrack == null || _statusProgressFill == null)
            {
                return;
            }

            var width = Math.Max(0, _statusProgressTrack.ActualWidth);
            _statusProgressFill.Width = width * Math.Max(0, Math.Min(100, percent)) / 100.0;
        }

        private void HideStatusProgress()
        {
            if (_statusProgressTrack != null)
            {
                _statusProgressTrack.Tag = 0;
                _statusProgressTrack.Visibility = Visibility.Collapsed;
            }

            if (_statusProgressFill != null)
            {
                _statusProgressFill.Width = 0;
            }

            _titleProgressHasValue = false;
            UpdateTitleProgressCapsuleVisibility();
        }

        private void SetRuntimeState(RuntimeState state, string? message = null, string? errorCode = null)
        {
            var result = new RuntimeStateResult(
                state,
                string.IsNullOrWhiteSpace(message) ? RuntimeStateMapper.FormatMessage(state, errorCode) : message!,
                errorCode);
            SetStatus(result.Message, ToStatusVisualState(result.State));
        }

        private static StatusVisualState ToStatusVisualState(RuntimeState state)
        {
            switch (state)
            {
                case RuntimeState.Detecting:
                case RuntimeState.Processing:
                    return StatusVisualState.Busy;
                case RuntimeState.Success:
                    return StatusVisualState.Success;
                case RuntimeState.Error:
                case RuntimeState.NoDocument:
                case RuntimeState.EmptyDocument:
                case RuntimeState.NoSelection:
                case RuntimeState.NoTargetObject:
                    return StatusVisualState.Error;
                default:
                    return StatusVisualState.Neutral;
            }
        }

        private static StatusVisualState ToStatusVisualState(NativeToolStatusKind kind)
        {
            switch (kind)
            {
                case NativeToolStatusKind.Busy:
                    return StatusVisualState.Busy;
                case NativeToolStatusKind.Success:
                    return StatusVisualState.Success;
                case NativeToolStatusKind.Error:
                    return StatusVisualState.Error;
                default:
                    return StatusVisualState.Neutral;
            }
        }

        private static MoyuStatusKind ToPresenterStatusKind(StatusVisualState state)
        {
            switch (state)
            {
                case StatusVisualState.Busy:
                    return MoyuStatusKind.Busy;
                case StatusVisualState.Success:
                    return MoyuStatusKind.Success;
                case StatusVisualState.Error:
                    return MoyuStatusKind.Error;
                default:
                    return MoyuStatusKind.Neutral;
            }
        }

        private void ApplyStatusVisualState(StatusVisualState state)
        {
            _statusVisualState = state;

            if (_statusBar == null)
            {
                return;
            }

            switch (state)
            {
                case StatusVisualState.Busy:
                    ApplyStatusResources("MoyuStatusBusyBg", "MoyuStatusBusyBorder", "MoyuStatusBusyText");
                    break;
                case StatusVisualState.Success:
                    ApplyStatusResources("MoyuStatusSuccessBg", "MoyuStatusSuccessBorder", "MoyuStatusSuccessText");
                    break;
                case StatusVisualState.Error:
                    ApplyStatusResources("MoyuStatusErrorBg", "MoyuStatusErrorBorder", "MoyuStatusErrorText");
                    break;
                default:
                    ApplyStatusResources("MoyuStatusNeutralBg", "MoyuStatusNeutralBorder", "MoyuStatusNeutralText");
                    break;
            }
        }

        private void ApplyStatusResources(string backgroundKey, string borderKey, string textKey)
        {
            if (_statusBar != null)
            {
                _statusBar.SetResourceReference(BackgroundProperty, backgroundKey);
                _statusBar.SetResourceReference(BorderBrushProperty, borderKey);
            }

            if (_statusTextBlock != null)
            {
                if (!_statusTextUsesSplitBrush)
                {
                    _statusTextBlock.SetResourceReference(TextBlock.ForegroundProperty, textKey);
                }
            }

            if (_statusDot != null)
            {
                _statusDot.SetResourceReference(BackgroundProperty, textKey);
            }
        }

        private void SaveToolSettings()
        {
            if (!_config.NativePanel.SaveToolSettings || _settingsPanel == null)
            {
                return;
            }

            _config.NativePanel.ToolSettings[_toolKey] = _settingsPanel.CaptureSettings();
        }

        private Point? LoadPopupPosition(string key)
        {
            if (!_config.NativePanel.SaveWindowPosition)
            {
                return null;
            }

            if (!_config.NativePanel.PopupWindowPositions.TryGetValue(key, out var position))
            {
                return null;
            }

            if (!IsUsablePosition(position.Left, position.Top))
            {
                return null;
            }

            return new Point(position.Left, position.Top);
        }

        private void SavePopupPosition(string key, Point position)
        {
            if (!_config.NativePanel.SaveWindowPosition || !IsUsablePosition(position.X, position.Y))
            {
                return;
            }

            _config.NativePanel.PopupWindowPositions[key] = new WindowPositionConfig
            {
                Left = position.X,
                Top = position.Y
            };
            SaveConfig();
        }

        private void SaveToolWindowPosition()
        {
            if (!_config.NativePanel.SaveWindowPosition || !IsUsablePosition(Left, Top))
            {
                return;
            }

            _config.NativePanel.ToolWindowPositions[_toolKey] = new WindowPositionConfig
            {
                Left = Left,
                Top = Top
            };
        }

        private void SaveConfig()
        {
            _config.Normalize();
            _configStore?.Save(_config);
        }

        private static bool IsUsablePosition(double left, double top)
        {
            return !double.IsNaN(left)
                && !double.IsNaN(top)
                && !double.IsInfinity(left)
                && !double.IsInfinity(top)
                && left > -32000
                && top > -32000;
        }

        private void OnCollapseClicked(object sender, RoutedEventArgs e)
        {
            _isCollapsed = !_isCollapsed;

            if (_isCollapsed)
            {
                StopRuntimeStateHeartbeat();
                _expandedHeight = ActualHeight;
                if (_bodyHost != null)
                {
                    _bodyHost.Visibility = Visibility.Collapsed;
                }

                if (_statusBar != null)
                {
                    _statusBar.Visibility = Visibility.Collapsed;
                }

                UpdateTitleProgressCapsuleVisibility();
                SizeToContent = SizeToContent.Height;
            }
            else
            {
                UpdateTitleProgressCapsuleVisibility();
                if (_bodyHost != null)
                {
                    _bodyHost.Visibility = Visibility.Visible;
                }

                if (_statusBar != null)
                {
                    _statusBar.Visibility = Visibility.Visible;
                }

                SizeToContent = SizeToContent.Height;
                if (_expandedHeight > 0)
                {
                    ClearValue(HeightProperty);
                }

                StartRuntimeStateHeartbeat();
                ScheduleRuntimeStateRefresh(250);
            }

            if (_collapseButton != null)
            {
                _collapseButton.Content = CreateCollapseIcon(_isCollapsed);
                _collapseButton.ToolTip = _isCollapsed ? "展开" : "收起";
            }
        }

        private void OnTitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            if (_commandPanel != null)
            {
                _commandPanel.ExecuteRequested -= OnExecuteRequested;
                _commandPanel.CancelRequested -= OnCancelRequested;
            }

            if (_runtimeStatePanel != null)
            {
                _runtimeStatePanel.RuntimeStateRefreshRequested -= OnRuntimeStateRefreshRequested;
            }

            if (_statusPanel != null)
            {
                _statusPanel.StatusRequested -= OnToolStatusRequested;
            }

            if (_runtimeStateRefreshTimer != null)
            {
                _runtimeStateRefreshTimer.Tick -= OnRuntimeStateRefreshTimerTick;
                _runtimeStateRefreshTimer.Stop();
                _runtimeStateRefreshTimer = null;
            }

            if (_runtimeStateHeartbeatTimer != null)
            {
                _runtimeStateHeartbeatTimer.Tick -= OnRuntimeStateHeartbeatTimerTick;
                _runtimeStateHeartbeatTimer.Stop();
                _runtimeStateHeartbeatTimer = null;
            }

            NativeToolCommandExecutor.HostEventPublished -= OnHostEventPublished;
            Activated -= OnWindowActivated;
            IsVisibleChanged -= OnWindowIsVisibleChanged;

            SaveToolSettings();
            SaveToolWindowPosition();
            SaveConfig();
            CloseActivePopup();
            base.OnClosed(e);
        }
    }
}
